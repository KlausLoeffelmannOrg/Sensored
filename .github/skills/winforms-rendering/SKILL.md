---
name: winforms-rendering
description: >-
  Use for WinForms GDI/GDI+ custom or owner-drawn painting: OnPaint and
  Graphics work, shapes and text measurement/rendering, double buffering and
  flicker or artifact troubleshooting, performance optimization, DPI-aware and
  .NET 9+ dark-mode rendering, and correct disposal or caching of graphics,
  pens, brushes, fonts, images, and related resources.
---

# WinForms Custom Rendering Guide

Custom rendering in WinForms enables complete control over how controls paint themselves, from simple borders to complex visualizations using GDI+ (modern, object-oriented) and GDI (legacy, performance-optimized).

## Designer baseline

- A designed Form or UserControl follows [winforms-designer-code](../winforms-designer-code/SKILL.md).
- A non-composite `Control` may be one file with a parameterless constructor. `SetStyle` and `DoubleBuffered` in that constructor are design-safe. File, network, and GPU work are not.
- A designed UserControl has one `Dispose(bool)`, in the designer partial. Dispose cached pens there or on `Disposed`. Do not add a second override.
- Layout of the host belongs to [winforms-high-dpi-fluent-layout](../winforms-high-dpi-fluent-layout/SKILL.md).

## Rules that change the answer

- `TextRenderer` matches system UI text. `Graphics.DrawString` is for transformed, alpha, or mixed GDI+ drawing. Do not measure with one and draw with the other.
- Precise `MeasureString` uses the same `Graphics`, the same format (`StringFormat.GenericTypographic` when padding would accumulate), and the same quality modes as the draw.
- A pen stroke is centered on the coordinates. Inset by half the width to stay inside the bounds.
- Never dispose `e.Graphics`, `SystemBrushes`, `SystemPens`, or `SystemColors`.
- Dispose pens, brushes, fonts, images, and `Graphics` objects you create. Cache stable ones as fields. Do not allocate them on every paint.
- `DoubleBuffered = true` is the default flicker fix. `OptimizedDoubleBuffer | AllPaintingInWmPaint | UserPaint` is the owner-draw set. `ResizeRedraw` prevents smears.
- Never call `Invalidate` or `Refresh` from `OnPaint`.
- Crisp 1-pixel lines use `SmoothingMode.None` and integer coordinates. Anti-aliased strokes use `AntiAlias` and half-pixel offsets.
- Small UI text prefers `TextRenderingHint.ClearTypeGridFit` or `SystemDefault`. Large display text may use `AntiAlias`.
- Scale stroke width with `DeviceDpi`. Rebuild menu, status, tree, list, and toolbar bitmaps from a stable 16px at 10pt at 96 DPI baseline, once. After a Per-Monitor V2 move, `Font.SizeInPoints` is already DPI-scaled. Do not multiply it by `DeviceDpi / 96`. Use a stored logical point size, or measure the live font with no extra DPI factor. Never `Font.GetHeight(DeviceDpi)`. Do not stretch the previous bitmap. See [toolstrip icons](../winforms-toolstrip-icons/SKILL.md).
- Dark mode: prefer `SystemColors`. Named `ControlDark` is not unconditionally dark. Fixed palettes switch on `Application.IsDarkModeEnabled` at runtime, not in `InitializeComponent`.
- High Contrast must stay usable. Do not replace system colors with a fixed palette there.

**GDI (TextRenderer class):**
Quality-mode names, offscreen buffers, and cache disposal: [references/rendering-rules.md](references/rendering-rules.md). Matched measurement samples: [references/painting-examples.md](references/painting-examples.md).

- Legacy API, performance-optimized for text
- Matches system text rendering exactly
- Use for: Large amounts of text, UI consistency
## Validation

1. Scroll and resize without flicker or leftover pixels.
2. Measure and draw use the same API and format.
3. The Designer constructs the control without a device or file.
4. Cached GDI objects are disposed on the single cleanup path.
