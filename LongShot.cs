using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace LongShot
{
    internal static class NativeMethods
    {
        public const int WM_HOTKEY = 0x0312;
        public const int WM_MOUSEWHEEL = 0x020A;
        public const int WM_MOUSEHWHEEL = 0x020E;
        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_NOREPEAT = 0x4000;
        public const int WH_MOUSE_LL = 14;
        public const uint WINEVENT_OUTOFCONTEXT = 0x0000;

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MSLLHOOKSTRUCT
        {
            public POINT pt;
            public uint mouseData;
            public uint flags;
            public uint time;
            public UIntPtr dwExtraInfo;
        }

        public delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);
        public delegate void WinEventDelegate(IntPtr hook, uint eventType, IntPtr hwnd,
            int idObject, int idChild, uint eventThread, uint eventTime);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint virtualKey);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc callback,
            IntPtr moduleHandle, uint threadId);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnhookWindowsHookEx(IntPtr hook);

        [DllImport("user32.dll")]
        public static extern IntPtr CallNextHookEx(IntPtr hook, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax,
            IntPtr moduleHandle, WinEventDelegate callback, uint processId, uint threadId, uint flags);

        [DllImport("user32.dll")]
        public static extern bool UnhookWinEvent(IntPtr hook);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

        [DllImport("kernel32.dll")]
        public static extern IntPtr GetModuleHandle(string moduleName);
    }

    internal sealed class FrameAnalysis
    {
        public int Width;
        public int Height;
        public int BinCount;
        public int SkipLeft;
        public int SkipRight;
        public float[] RowBins;
        public float[] RowEnergy;
    }

    internal struct ShiftMatch
    {
        public bool Valid;
        public int Delta;
        public float Score;
        public float GoodRatio;
        public float CloseRatio;
        public float AverageError;
        public int Pairs;
    }

    internal sealed class ShiftCandidate
    {
        public int Delta;
        public int Pairs;
        public float GoodRatio;
        public float CloseRatio;
        public float AverageError;
        public float Score;
    }

    internal sealed class CaptureSession : IDisposable
    {
        private const int RowBins = 48;

        private readonly Rectangle captureRect;
        private readonly int frameWidth;
        private readonly int frameHeight;
        private readonly int rowBytes;
        private readonly object imageLock = new object();
        private readonly Bitmap captureBitmap;
        private readonly Graphics captureGraphics;
        private Thread worker;
        private volatile bool running;
        private int lastActivityTick;

        private byte[] anchorPixels;
        private byte[] currentPixels;
        private FrameAnalysis anchorAnalysis;
        private bool hasAnchor;

        private byte[] longPixels;
        private int longWidth;
        private int longHeight;
        private int longCapacityRows;
        private int viewportTop;
        private string lastCaptureError;
        private int captureErrorLogged;

        public CaptureSession(Rectangle rect)
        {
            captureRect = rect;
            frameWidth = rect.Width;
            frameHeight = rect.Height;
            rowBytes = frameWidth * 4;

            anchorPixels = new byte[rowBytes * frameHeight];
            currentPixels = new byte[rowBytes * frameHeight];
            captureBitmap = new Bitmap(frameWidth, frameHeight, PixelFormat.Format32bppRgb);
            captureGraphics = Graphics.FromImage(captureBitmap);
        }

        public Rectangle CaptureRect
        {
            get { return captureRect; }
        }

        public bool Contains(Point point)
        {
            return captureRect.Contains(point);
        }

        public void SignalActivity()
        {
            Interlocked.Exchange(ref lastActivityTick, Environment.TickCount);
        }

        public void Start()
        {
            running = true;
            // Capture the starting viewport synchronously before the user can
            // scroll, so the top of the long image is always complete.
            CaptureOnce();
            worker = new Thread(WorkerLoop);
            worker.IsBackground = true;
            worker.Name = "LongShotCapture";
            worker.Start();
        }

        public void Stop()
        {
            running = false;
            if (worker != null && worker.IsAlive)
            {
                worker.Join();
            }
            worker = null;
        }

        public bool HasImage
        {
            get
            {
                lock (imageLock)
                {
                    return longPixels != null && longWidth > 0 && longHeight > 0;
                }
            }
        }

        public int ImageWidth
        {
            get { lock (imageLock) { return longWidth; } }
        }

        public int ImageHeight
        {
            get { lock (imageLock) { return longHeight; } }
        }

        public string LastCaptureError
        {
            get { return lastCaptureError; }
        }

        public Bitmap CreateBitmapSnapshot()
        {
            lock (imageLock)
            {
                if (longPixels == null || longWidth <= 0 || longHeight <= 0) return null;

                Bitmap result = new Bitmap(longWidth, longHeight, PixelFormat.Format32bppArgb);
                BitmapData data = null;
                try
                {
                    Rectangle bounds = new Rectangle(0, 0, longWidth, longHeight);
                    data = result.LockBits(bounds, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                    byte[] row = new byte[longWidth * 4];
                    for (int y = 0; y < longHeight; y++)
                    {
                        Buffer.BlockCopy(longPixels, y * longWidth * 4, row, 0, row.Length);
                        for (int i = 3; i < row.Length; i += 4) row[i] = 255;
                        Marshal.Copy(row, 0, IntPtr.Add(data.Scan0, y * data.Stride), row.Length);
                    }
                    result.UnlockBits(data);
                    data = null;
                    return result;
                }
                catch
                {
                    if (data != null)
                    {
                        try { result.UnlockBits(data); } catch { }
                    }
                    result.Dispose();
                    throw;
                }
            }
        }

        private void WorkerLoop()
        {
            int lastIdleCapture = 0;
            while (running)
            {
                int now = Environment.TickCount;
                int activity = Volatile.Read(ref lastActivityTick);
                int sinceActivity = unchecked(now - activity);
                bool recentlyScrolling = activity != 0 && sinceActivity >= 0 && sinceActivity < 300;
                int sinceIdle = unchecked(now - lastIdleCapture);
                bool idleDue = lastIdleCapture == 0 || sinceIdle < 0 || sinceIdle >= 120;

                if (!recentlyScrolling && !idleDue)
                {
                    Thread.Sleep(1);
                    continue;
                }

                CaptureOnce();
                if (!recentlyScrolling)
                {
                    lastIdleCapture = Environment.TickCount;
                    Thread.Sleep(1);
                }
            }
        }

        private void CaptureOnce()
        {
            try
            {
                captureGraphics.CopyFromScreen(captureRect.Left, captureRect.Top, 0, 0,
                    new Size(frameWidth, frameHeight), CopyPixelOperation.SourceCopy);

                Rectangle bounds = new Rectangle(0, 0, frameWidth, frameHeight);
                BitmapData data = captureBitmap.LockBits(bounds, ImageLockMode.ReadOnly,
                    PixelFormat.Format32bppRgb);
                try
                {
                    for (int y = 0; y < frameHeight; y++)
                    {
                        Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), currentPixels,
                            y * rowBytes, rowBytes);
                    }
                }
                finally
                {
                    captureBitmap.UnlockBits(data);
                }
                StitchCurrent();
            }
            catch (Exception ex)
            {
                // A transient desktop switch or secure-desktop transition can
                // make one grab fail.  The next continuous frame will retry.
                lastCaptureError = ex.Message;
                if (Interlocked.Exchange(ref captureErrorLogged, 1) == 0)
                {
                    try
                    {
                        File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "LongShot.log"),
                            DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " Screen capture failed: " + ex + Environment.NewLine);
                    }
                    catch { }
                }
            }
        }

        private static bool BytesEqual(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i]) return false;
            }
            return true;
        }

        private void SwapAnchor()
        {
            byte[] oldAnchor = anchorPixels;
            anchorPixels = currentPixels;
            currentPixels = oldAnchor;
            hasAnchor = true;
        }

        private void EnsureLongCapacity(int neededRows)
        {
            if (neededRows <= longCapacityRows) return;
            int newCapacity = longCapacityRows > 0 ? longCapacityRows * 2 : 1024;
            if (newCapacity < neededRows) newCapacity = neededRows;
            if (newCapacity < 1024) newCapacity = 1024;

            byte[] replacement = new byte[newCapacity * rowBytes];
            if (longPixels != null && longHeight > 0)
            {
                Buffer.BlockCopy(longPixels, 0, replacement, 0, longHeight * rowBytes);
            }
            longPixels = replacement;
            longCapacityRows = newCapacity;
        }

        private void StitchCurrent()
        {
            lock (imageLock)
            {
                if (hasAnchor && BytesEqual(anchorPixels, currentPixels)) return;

                FrameAnalysis currentAnalysis = AnalyzeFrame(currentPixels, frameWidth, frameHeight);
                if (currentAnalysis.BinCount <= 0) return;

                if (longPixels == null || longWidth != frameWidth || !hasAnchor)
                {
                    EnsureLongCapacity(Math.Max(frameHeight, 1024));
                    Buffer.BlockCopy(currentPixels, 0, longPixels, 0, rowBytes * frameHeight);
                    longWidth = frameWidth;
                    longHeight = frameHeight;
                    viewportTop = 0;
                    SwapAnchor();
                    anchorAnalysis = currentAnalysis;
                    return;
                }

                ShiftMatch match = DetectFrameShift(anchorAnalysis, currentAnalysis);
                if (!match.Valid) return;
                if (!VerifyPixelShift(anchorPixels, anchorAnalysis, currentPixels,
                    currentAnalysis, match.Delta)) return;

                int delta = match.Delta;
                // Keep the anchored frame during stationary or sub-pixel
                // movement so small steps accumulate instead of being lost.
                if (delta == 0) return;

                if (delta > 0)
                {
                    int newTop = viewportTop + delta;
                    int neededBottom = newTop + frameHeight;
                    if (neededBottom > longHeight)
                    {
                        int addRows = neededBottom - longHeight;
                        int sourceStart = frameHeight - addRows;
                        if (addRows <= 0 || addRows > frameHeight || sourceStart < 0) return;
                        EnsureLongCapacity(longHeight + addRows);
                        Buffer.BlockCopy(currentPixels, sourceStart * rowBytes, longPixels,
                            longHeight * rowBytes, addRows * rowBytes);
                        longHeight += addRows;
                    }
                    viewportTop = newTop;
                }
                else
                {
                    viewportTop = Math.Max(0, viewportTop + delta);
                }

                SwapAnchor();
                anchorAnalysis = currentAnalysis;
            }
        }

        private static FrameAnalysis AnalyzeFrame(byte[] pixels, int width, int height)
        {
            FrameAnalysis result = new FrameAnalysis();
            result.Width = width;
            result.Height = height;

            if (width >= 240)
            {
                result.SkipLeft = 20;
                result.SkipRight = 60;
            }
            else if (width >= 120)
            {
                result.SkipLeft = 8;
                result.SkipRight = 24;
            }

            int compareWidth = width - result.SkipLeft - result.SkipRight;
            if (compareWidth < 24)
            {
                result.SkipLeft = 0;
                result.SkipRight = 0;
                compareWidth = width;
            }
            if (compareWidth <= 0) return result;

            result.BinCount = Math.Min(RowBins, compareWidth);
            result.RowBins = new float[height * result.BinCount * 3];
            result.RowEnergy = new float[height];

            int pixelStride = width * 4;
            for (int y = 0; y < height; y++)
            {
                int rowStart = y * pixelStride;
                for (int b = 0; b < result.BinCount; b++)
                {
                    int xBegin = result.SkipLeft + b * compareWidth / result.BinCount;
                    int xEnd = result.SkipLeft + (b + 1) * compareWidth / result.BinCount;
                    if (xEnd <= xBegin) xEnd = xBegin + 1;

                    int sumB = 0, sumG = 0, sumR = 0;
                    for (int x = xBegin; x < xEnd; x++)
                    {
                        int p = rowStart + x * 4;
                        sumB += pixels[p];
                        sumG += pixels[p + 1];
                        sumR += pixels[p + 2];
                    }
                    int count = Math.Max(1, xEnd - xBegin);
                    int dst = (y * result.BinCount + b) * 3;
                    result.RowBins[dst] = (float)sumB / count;
                    result.RowBins[dst + 1] = (float)sumG / count;
                    result.RowBins[dst + 2] = (float)sumR / count;
                }
            }

            for (int y = 0; y < height; y++)
            {
                int current = y * result.BinCount * 3;
                float horizontal = 0.0f;
                for (int b = 1; b < result.BinCount; b++)
                {
                    int a = current + (b - 1) * 3;
                    int c = current + b * 3;
                    horizontal += Math.Abs(result.RowBins[a] - result.RowBins[c]);
                    horizontal += Math.Abs(result.RowBins[a + 1] - result.RowBins[c + 1]);
                    horizontal += Math.Abs(result.RowBins[a + 2] - result.RowBins[c + 2]);
                }
                if (result.BinCount > 1)
                {
                    horizontal /= (float)((result.BinCount - 1) * 3);
                }

                float vertical = 0.0f;
                if (y > 0)
                {
                    int previous = (y - 1) * result.BinCount * 3;
                    for (int i = 0; i < result.BinCount * 3; i++)
                    {
                        vertical += Math.Abs(result.RowBins[current + i] - result.RowBins[previous + i]);
                    }
                    vertical /= (float)(result.BinCount * 3);
                }
                result.RowEnergy[y] = horizontal + vertical;
            }
            return result;
        }

        private static float RowError(FrameAnalysis candidate, int candidateRow,
            FrameAnalysis reference, int referenceRow)
        {
            if (candidate.BinCount != reference.BinCount) return 255.0f;
            int a = candidateRow * candidate.BinCount * 3;
            int b = referenceRow * reference.BinCount * 3;
            int count = candidate.BinCount * 3;
            double sumSquares = 0.0;
            for (int i = 0; i < count; i++)
            {
                double difference = candidate.RowBins[a + i] - reference.RowBins[b + i];
                sumSquares += difference * difference;
            }
            return (float)Math.Sqrt(sumSquares / count);
        }

        private static List<int> SelectAnchors(FrameAnalysis frame)
        {
            List<int> informative = new List<int>();
            for (int y = 1; y + 1 < frame.Height; y++)
            {
                if (frame.RowEnergy[y] >= 1.8f) informative.Add(y);
            }

            List<int> source = informative;
            if (source.Count < 4)
            {
                source = new List<int>();
                int count = Math.Min(48, Math.Max(4, frame.Height / 8));
                for (int i = 0; i < count; i++)
                {
                    source.Add(Math.Min(frame.Height - 2,
                        Math.Max(1, (int)((long)i * (frame.Height - 3) / Math.Max(1, count - 1)))));
                }
            }

            List<int> anchors = new List<int>();
            if (source.Count == 0) return anchors;
            int anchorCount = Math.Min(48, source.Count);
            for (int i = 0; i < anchorCount; i++)
            {
                int index = anchorCount == 1 ? 0
                    : (int)((long)i * (source.Count - 1) / (anchorCount - 1));
                int row = source[index];
                if (anchors.Count == 0 || anchors[anchors.Count - 1] != row) anchors.Add(row);
            }
            return anchors;
        }

        private static ShiftMatch FindPositiveShift(FrameAnalysis reference, FrameAnalysis candidate)
        {
            ShiftMatch result = new ShiftMatch();
            result.AverageError = 255.0f;
            if (reference.Height != candidate.Height ||
                reference.BinCount != candidate.BinCount || reference.Height < 12) return result;

            int height = candidate.Height;
            List<int> anchors = SelectAnchors(candidate);
            if (anchors.Count < 3) return result;

            int minOverlap = height >= 160
                ? Math.Max(48, Math.Min(128, height / 5))
                : Math.Max(4, height / 4);
            int maxShift = height - minOverlap;
            if (maxShift < 0) return result;

            int minPairs = Math.Max(3, Math.Min(5, anchors.Count / 4));
            List<ShiftCandidate> candidates = new List<ShiftCandidate>();
            List<float> errors = new List<float>();

            for (int d = 0; d <= maxShift; d++)
            {
                int overlap = height - d;
                int good = 0, close = 0;
                errors.Clear();

                for (int i = 0; i < anchors.Count; i++)
                {
                    int row = anchors[i];
                    if (row >= overlap) break;
                    int referenceRow = row + d;

                    float error = RowError(candidate, row, reference, referenceRow);
                    if (row > 0 && row + 1 < overlap)
                    {
                        error += RowError(candidate, row - 1, reference, referenceRow - 1);
                        error += RowError(candidate, row + 1, reference, referenceRow + 1);
                        error /= 3.0f;
                    }
                    errors.Add(error);
                    if (error <= 4.5f) good++;
                    if (error <= 20.0f) close++;
                }

                int pairs = errors.Count;
                if (pairs < minPairs) continue;
                errors.Sort();
                int keep = Math.Max(1, (pairs * 3 + 3) / 4);
                float total = 0.0f;
                for (int i = 0; i < keep; i++) total += errors[i];
                float averageError = total / keep;
                float goodRatio = (float)good / pairs;
                float closeRatio = (float)close / pairs;

                ShiftCandidate current = new ShiftCandidate();
                current.Delta = d;
                current.Pairs = pairs;
                current.GoodRatio = goodRatio;
                current.CloseRatio = closeRatio;
                current.AverageError = averageError;
                current.Score = goodRatio * 2.2f + closeRatio * 0.8f - averageError * 0.015f;
                candidates.Add(current);
            }

            if (candidates.Count == 0) return result;
            candidates.Sort(delegate(ShiftCandidate a, ShiftCandidate b)
            {
                if (Math.Abs(a.Score - b.Score) > 1e-5f) return b.Score.CompareTo(a.Score);
                if (Math.Abs(a.AverageError - b.AverageError) > 1e-5f) return a.AverageError.CompareTo(b.AverageError);
                return a.Delta.CompareTo(b.Delta);
            });

            ShiftCandidate best = candidates[0];
            bool confident = (best.GoodRatio >= 0.42f && best.AverageError <= 8.0f) ||
                (best.CloseRatio >= 0.72f && best.AverageError <= 10.0f) ||
                (best.GoodRatio >= 0.20f && best.CloseRatio >= 0.55f && best.AverageError <= 8.0f);

            if (best.Delta == 0)
            {
                confident = confident && (best.GoodRatio >= 0.55f || best.CloseRatio >= 0.78f);
            }

            if (confident && best.Delta != 0)
            {
                float secondScore = -1e9f;
                for (int i = 0; i < candidates.Count; i++)
                {
                    ShiftCandidate current = candidates[i];
                    if (Math.Abs(current.Delta - best.Delta) > 2)
                    {
                        secondScore = Math.Max(secondScore, current.Score);
                    }
                }
                bool exactMatch = best.AverageError <= 0.5f && best.GoodRatio >= 0.90f;
                if (secondScore > -1e8f && best.Score - secondScore < 0.10f && !exactMatch)
                {
                    confident = false;
                }
            }

            if (!confident) return result;
            result.Valid = true;
            result.Delta = best.Delta;
            result.Score = best.Score;
            result.GoodRatio = best.GoodRatio;
            result.CloseRatio = best.CloseRatio;
            result.AverageError = best.AverageError;
            result.Pairs = best.Pairs;
            return result;
        }

        private static ShiftMatch DetectFrameShift(FrameAnalysis previous, FrameAnalysis current)
        {
            ShiftMatch down = FindPositiveShift(previous, current);
            if (down.Valid) return down;

            ShiftMatch up = FindPositiveShift(current, previous);
            if (up.Valid && up.Delta > 0)
            {
                up.Delta = -up.Delta;
                return up;
            }
            return new ShiftMatch();
        }

        private static bool VerifyPixelShift(byte[] previousPixels, FrameAnalysis previous,
            byte[] currentPixels, FrameAnalysis current, int delta)
        {
            if (previous.Width != current.Width || previous.Height != current.Height) return false;
            int absDelta = Math.Abs(delta);
            int overlap = current.Height - absDelta;
            if (overlap <= 0) return false;

            int xBegin = Math.Max(previous.SkipLeft, current.SkipLeft);
            int xEnd = current.Width - Math.Max(previous.SkipRight, current.SkipRight);
            if (xEnd - xBegin < 16)
            {
                xBegin = 0;
                xEnd = current.Width;
            }
            if (xEnd <= xBegin) return false;

            List<int> anchors = delta >= 0 ? SelectAnchors(current) : SelectAnchors(previous);
            int pairs = 0, good = 0, close = 0;
            int pixelStride = current.Width * 4;
            int channels = (xEnd - xBegin) * 3;

            for (int i = 0; i < anchors.Count; i++)
            {
                int row = anchors[i];
                if (row >= overlap) break;
                int previousRow = delta >= 0 ? row + delta : row;
                int currentRow = delta >= 0 ? row : row + absDelta;
                if (previousRow < 0 || previousRow >= current.Height ||
                    currentRow < 0 || currentRow >= current.Height) continue;

                int a = currentRow * pixelStride;
                int b = previousRow * pixelStride;
                double sumSquares = 0.0;
                for (int x = xBegin; x < xEnd; x++)
                {
                    int pa = a + x * 4;
                    int pb = b + x * 4;
                    double db = currentPixels[pa] - previousPixels[pb];
                    double dg = currentPixels[pa + 1] - previousPixels[pb + 1];
                    double dr = currentPixels[pa + 2] - previousPixels[pb + 2];
                    sumSquares += db * db + dg * dg + dr * dr;
                }
                float rms = (float)Math.Sqrt(sumSquares / Math.Max(1, channels));
                pairs++;
                if (rms <= 8.0f) good++;
                if (rms <= 28.0f) close++;
            }

            if (pairs < 2) return false;
            return ((float)good / pairs >= 0.40f) || ((float)close / pairs >= 0.62f);
        }

        public void Dispose()
        {
            Stop();
            captureGraphics.Dispose();
            captureBitmap.Dispose();
        }
    }

    internal sealed class SelectionOverlay : Form
    {
        private const int HotkeySave = 1001;
        private const int HotkeyEscape = 1003;
        private readonly AppController controller;
        private bool dragging;
        private bool selectionDone;
        private Point startPoint;
        private Rectangle selectionRect;

        public SelectionOverlay(AppController owner)
        {
            controller = owner;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = SystemInformation.VirtualScreen;
            TopMost = true;
            ShowInTaskbar = false;
            BackColor = Color.Black;
            Opacity = 0.35;
            Cursor = Cursors.Cross;
            DoubleBuffered = true;
            Text = "LongShot Selection";
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            NativeMethods.RegisterHotKey(Handle, HotkeySave, NativeMethods.MOD_CONTROL | NativeMethods.MOD_NOREPEAT, (uint)Keys.S);
            NativeMethods.RegisterHotKey(Handle, HotkeyEscape, NativeMethods.MOD_NOREPEAT, (uint)Keys.Escape);
            Activate();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            NativeMethods.UnregisterHotKey(Handle, HotkeySave);
            NativeMethods.UnregisterHotKey(Handle, HotkeyEscape);
            base.OnHandleDestroyed(e);
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == NativeMethods.WM_HOTKEY)
            {
                int id = message.WParam.ToInt32();
                if (id == HotkeySave)
                {
                    BeginInvoke(new MethodInvoker(controller.SaveAndFinish));
                    return;
                }
                if (id == HotkeyEscape)
                {
                    BeginInvoke(new MethodInvoker(controller.CancelCapture));
                    return;
                }
            }
            base.WndProc(ref message);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (selectionDone || e.Button != MouseButtons.Left) return;
            dragging = true;
            startPoint = e.Location;
            selectionRect = new Rectangle(startPoint, Size.Empty);
            Capture = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!dragging) return;
            int left = Math.Min(startPoint.X, e.X);
            int top = Math.Min(startPoint.Y, e.Y);
            int right = Math.Max(startPoint.X, e.X);
            int bottom = Math.Max(startPoint.Y, e.Y);
            selectionRect = Rectangle.FromLTRB(left, top, right, bottom);
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!dragging) return;
            dragging = false;
            Capture = false;

            if (selectionRect.Width > 10 && selectionRect.Height > 10)
            {
                selectionDone = true;
                ApplyCaptureHole();
                Rectangle screenRect = new Rectangle(Left + selectionRect.Left,
                    Top + selectionRect.Top, selectionRect.Width, selectionRect.Height);
                controller.StartCapture(screenRect);
            }
            else
            {
                selectionRect = Rectangle.Empty;
                Invalidate();
            }
        }

        private void ApplyCaptureHole()
        {
            Region old = Region;
            Region replacement = new Region(new Rectangle(0, 0, ClientSize.Width, ClientSize.Height));
            replacement.Exclude(selectionRect);
            Region = replacement;
            if (old != null) old.Dispose();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics graphics = e.Graphics;
            if (selectionRect.Width > 0 && selectionRect.Height > 0)
            {
                Rectangle borderRect = selectionDone
                    ? new Rectangle(selectionRect.Left - 1, selectionRect.Top - 1,
                        selectionRect.Width + 1, selectionRect.Height + 1)
                    : selectionRect;
                using (Pen pen = new Pen(Color.White, 1.0f))
                {
                    pen.DashStyle = DashStyle.Dash;
                    graphics.DrawRectangle(pen, borderRect);
                }
            }
            if (!selectionDone)
            {
                Rectangle prompt = new Rectangle(0, 18, ClientSize.Width, 46);
                using (Font font = new Font("Microsoft YaHei", 13.0f, FontStyle.Bold))
                {
                    TextRenderer.DrawText(graphics,
                        "Drag to select an area. Release, scroll, then press Ctrl+S. Press Esc to cancel.",
                        font, prompt, Color.White,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                }
            }
        }
    }

    internal sealed class HotkeyNativeWindow : NativeWindow
    {
        private readonly AppController controller;

        public HotkeyNativeWindow(AppController owner)
        {
            controller = owner;
            CreateHandle(new CreateParams());
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == NativeMethods.WM_HOTKEY && message.WParam.ToInt32() == 1002)
            {
                controller.BeginSelection();
                return;
            }
            base.WndProc(ref message);
        }
    }

    internal sealed class AppController : IDisposable
    {
        private const int HotkeyNewSelection = 1002;
        private readonly HotkeyNativeWindow hotkeyWindow;
        private readonly NotifyIcon trayIcon;
        private readonly NativeMethods.LowLevelMouseProc mouseProc;
        private readonly NativeMethods.WinEventDelegate winEventProc;
        private volatile CaptureSession activeSession;
        private SelectionOverlay overlay;
        private IntPtr mouseHook = IntPtr.Zero;
        private IntPtr winEventHook = IntPtr.Zero;
        private bool disposed;

        public AppController()
        {
            mouseProc = LowLevelMouseCallback;
            winEventProc = WinEventCallback;

            hotkeyWindow = new HotkeyNativeWindow(this);
            if (!NativeMethods.RegisterHotKey(hotkeyWindow.Handle, HotkeyNewSelection,
                NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, (uint)Keys.N))
            {
                MessageBox.Show("Could not register Ctrl+Alt+N. Another application may be using it.",
                    "LongShot", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

            ContextMenu menu = new ContextMenu();
            menu.MenuItems.Add("New Capture (Ctrl+Alt+N)", delegate { BeginSelection(); });
            menu.MenuItems.Add("-");
            menu.MenuItems.Add("Exit", delegate { ExitApplication(); });

            trayIcon = new NotifyIcon();
            trayIcon.Icon = SystemIcons.Application;
            trayIcon.Text = "LongShot - Ctrl+Alt+N";
            trayIcon.ContextMenu = menu;
            trayIcon.Visible = true;
            trayIcon.DoubleClick += delegate { BeginSelection(); };
            trayIcon.ShowBalloonTip(3000, "LongShot is running",
                "Press Ctrl+Alt+N to capture. Press Ctrl+S to copy the long image.", ToolTipIcon.Info);
        }

        public void BeginSelection()
        {
            if (disposed) return;
            if (overlay != null && !overlay.IsDisposed)
            {
                overlay.Activate();
                return;
            }
            overlay = new SelectionOverlay(this);
            overlay.FormClosed += OverlayClosed;
            overlay.Show();
        }

        private void OverlayClosed(object sender, FormClosedEventArgs e)
        {
            if (ReferenceEquals(sender, overlay))
            {
                overlay = null;
                if (activeSession != null) CancelCapture();
            }
        }

        public void StartCapture(Rectangle rect)
        {
            if (activeSession != null) DiscardActiveSession();
            CaptureSession session = new CaptureSession(rect);
            activeSession = session;
            InstallHooks();
            session.Start();
        }

        public void SaveAndFinish()
        {
            CaptureSession session = activeSession;
            if (session == null) return;

            UninstallHooks();
            session.Stop();

            bool copied = false;
            int width = 0, height = 0;
            if (session.HasImage)
            {
                try
                {
                    using (Bitmap image = session.CreateBitmapSnapshot())
                    {
                        width = image.Width;
                        height = image.Height;
                        Clipboard.SetDataObject(image, true);
                        copied = true;
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Could not copy to the clipboard: " + ex.Message, "LongShot",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }

            activeSession = null;
            string captureError = session.LastCaptureError;
            session.Dispose();
            CloseOverlay();
            if (copied)
            {
                trayIcon.ShowBalloonTip(2500, "Long image copied",
                    width + " x " + height + " - press Ctrl+V to paste.", ToolTipIcon.Info);
            }
            else if (!string.IsNullOrEmpty(captureError))
            {
                MessageBox.Show("Screen capture failed: " + captureError +
                    "\r\nRun LongShot on a signed-in, visible desktop.", "LongShot",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        public void CancelCapture()
        {
            if (activeSession == null && overlay == null) return;
            DiscardActiveSession();
            CloseOverlay();
        }

        private void DiscardActiveSession()
        {
            CaptureSession session = activeSession;
            UninstallHooks();
            if (session != null)
            {
                session.Stop();
                session.Dispose();
            }
            activeSession = null;
        }

        private void CloseOverlay()
        {
            SelectionOverlay current = overlay;
            overlay = null;
            if (current != null && !current.IsDisposed)
            {
                current.FormClosed -= OverlayClosed;
                current.Close();
            }
        }

        private void InstallHooks()
        {
            UninstallHooks();
            mouseHook = NativeMethods.SetWindowsHookEx(NativeMethods.WH_MOUSE_LL,
                mouseProc, NativeMethods.GetModuleHandle(null), 0);
            winEventHook = NativeMethods.SetWinEventHook(0x800A, 0x80FF, IntPtr.Zero,
                winEventProc, 0, 0, NativeMethods.WINEVENT_OUTOFCONTEXT);
        }

        private void UninstallHooks()
        {
            if (mouseHook != IntPtr.Zero)
            {
                NativeMethods.UnhookWindowsHookEx(mouseHook);
                mouseHook = IntPtr.Zero;
            }
            if (winEventHook != IntPtr.Zero)
            {
                NativeMethods.UnhookWinEvent(winEventHook);
                winEventHook = IntPtr.Zero;
            }
        }

        private IntPtr LowLevelMouseCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            CaptureSession session = activeSession;
            if (nCode >= 0 && session != null)
            {
                int message = wParam.ToInt32();
                if (message == NativeMethods.WM_MOUSEWHEEL || message == NativeMethods.WM_MOUSEHWHEEL)
                {
                    NativeMethods.MSLLHOOKSTRUCT info = (NativeMethods.MSLLHOOKSTRUCT)
                        Marshal.PtrToStructure(lParam, typeof(NativeMethods.MSLLHOOKSTRUCT));
                    if (session.Contains(new Point(info.pt.X, info.pt.Y))) session.SignalActivity();
                }
            }
            return NativeMethods.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
        }

        private void WinEventCallback(IntPtr hook, uint eventType, IntPtr hwnd,
            int idObject, int idChild, uint eventThread, uint eventTime)
        {
            CaptureSession session = activeSession;
            if (session == null || hwnd == IntPtr.Zero) return;
            NativeMethods.RECT rect;
            if (!NativeMethods.GetWindowRect(hwnd, out rect)) return;
            Rectangle windowRect = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
            if (windowRect.IntersectsWith(session.CaptureRect)) session.SignalActivity();
        }

        private void ExitApplication()
        {
            if (disposed) return;
            disposed = true;
            DiscardActiveSession();
            CloseOverlay();
            NativeMethods.UnregisterHotKey(hotkeyWindow.Handle, HotkeyNewSelection);
            hotkeyWindow.DestroyHandle();
            trayIcon.Visible = false;
            trayIcon.Dispose();
            Application.ExitThread();
        }

        public void Dispose()
        {
            if (!disposed)
            {
                disposed = true;
                DiscardActiveSession();
                CloseOverlay();
                NativeMethods.UnregisterHotKey(hotkeyWindow.Handle, HotkeyNewSelection);
                hotkeyWindow.DestroyHandle();
                trayIcon.Visible = false;
                trayIcon.Dispose();
            }
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            bool createdNew;
            using (Mutex mutex = new Mutex(true, "LongShot_SingleInstance_20261223", out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show("LongShot is already running.", "LongShot",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                try
                {
                    using (AppController controller = new AppController())
                    {
                        Application.Run(new ApplicationContext());
                    }
                }
                catch (Exception ex)
                {
                    try
                    {
                        File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "LongShot.log"),
                            DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + ex + Environment.NewLine);
                    }
                    catch { }
                    MessageBox.Show("LongShot encountered an error: " + ex.Message + "\r\n" +
                        "See LongShot.log in the application folder.", "LongShot",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }
    }
}
