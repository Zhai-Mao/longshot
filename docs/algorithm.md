# Stitching Algorithm

LongShot does not guess where to cut a screenshot. It finds the vertical displacement between adjacent frames, verifies it, and appends only the rows that are genuinely new.

## 1. Frame Relation

Let `A` be the previous anchored frame, `B` the current frame, and `H` the viewport height. A downward scroll of `d` pixels produces:

```text
B[y] = A[y + d]       0 <= y < H - d
```

Rows `B[H - d ... H - 1]` are the only new content.

## 2. Continuous Capture

- Wheel and WinEvent hooks update an activity timestamp.
- A recent scroll tick enables a 300 ms high-rate capture burst.
- The worker captures the next frame immediately after stitching the previous one.
- Idle capture runs at a low rate to reduce CPU usage.

There is no fixed-size frame queue that can silently drop transition frames.

## 3. Row Signatures

Each row is divided into up to 48 horizontal bins. Every bin stores average B, G, and R values.

```text
signature[row][bin] = (meanB, meanG, meanR)
```

Scrollbar columns are trimmed when enough width is available. A row texture score combines horizontal and vertical variation. Up to 48 textured rows are selected as anchors across the full viewport.

Each anchor is compared with its two vertical neighbors to reduce false matches in tables and repeated lists.

## 4. Shift Search

For every candidate `d`, LongShot compares `candidate[row]` with `reference[row + d]`.

Normal windows keep at least 20% overlap, clamped between 48 and 128 rows. Smaller overlaps are too ambiguous for a reliable append.

Row errors use RMS instead of mean absolute error. RMS stays sensitive to sparse text strokes on mostly white pages.

Two match bands are counted:

```text
good  <= 4.5
close <= 20.0
```

Candidate score:

```text
score = 2.2 * goodRatio + 0.8 * closeRatio - 0.015 * trimmedAverageError
```

The worst 25% of anchors are ignored by `trimmedAverageError`, which tolerates fixed headers, cursors, and small animations.

A result is accepted only when its score and match ratios meet strict confidence thresholds. If two distant offsets look almost equally good, the match is rejected.

## 5. Pixel Verification

The chosen shift is checked again against original BGRA pixels on the anchor rows:

```text
RMS <= 8   -> good
RMS <= 28  -> close
```

The final shift must pass `goodRatio >= 0.40` or `closeRatio >= 0.62`. This rejects coincidental row-signature matches.

## 6. Viewport Tracking

The session stores:

- `longHeight`: current long-image height.
- `viewportTop`: top coordinate of the anchor frame in the long image.
- `anchorFrame`: last successfully aligned frame.

For a downward shift:

```text
newTop = viewportTop + d
neededBottom = newTop + H
```

If `neededBottom > longHeight`, the bottom `neededBottom - longHeight` rows of the current frame are appended.

For an upward shift, only `viewportTop` changes. No duplicate rows are appended.

## 7. Stationary and Sub-Pixel Motion

When `d == 0`, the current frame replaces nothing and the anchor remains unchanged. This lets several small sub-pixel steps accumulate until they pass one device pixel.

Updating the anchor on every stationary frame would round each small motion back to zero and stall slow smooth scrolling.

## 8. Failure Policy

- No confident shift: hold the anchor and capture again.
- No verified pixel match: append nothing.
- Reverse scroll: move the viewport without growing the image.
- A jump larger than the viewport overlap cannot be reconstructed from existing pixels; high-rate capture is used to avoid it.

