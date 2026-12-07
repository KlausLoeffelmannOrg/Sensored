---
name: warp-directx-internal-approaches
description: Use this skill when designing or implementing a WARP WinForms control or application that must choose among GDI+-compatible Direct2D rendering, shared or dedicated render threads, DirectComposition visuals, static retained scenes, game-like loops, media/camera surfaces, or complex interactive controls such as a modern list or popup. It explains WARP's architectural intent, public building blocks, threading contracts, capability boundaries, and the trade-offs to preserve when source code is unavailable.
metadata: Requires the WarpToolkit.WinForms.DirectX package and a Windows target.
---

# WARP DirectX, Direct2D, and DirectComposition: Internal Approaches

Use this skill to reason about the architecture before writing rendering code. It is
especially important when only the public NuGet package and generated API reference
are available.

For basic API syntax, also use `warp-directx-getting-started`. For detailed retained
visual examples, use `warp-directx-using-visuals`. For a DComp-exclusive top-level
window, use `warp-directx-dcomp-exclusive-tlw`.

## Highest principle: first pixels with zero friction

WARP's primary design goal is that a WinForms developer can get the first accelerated
result without first learning COM, DXGI, swap chains, Direct2D factories, DirectWrite,
or DirectComposition.

The public drawing surface, `ID2DGraphics`, intentionally resembles roughly 90 percent
of everyday `System.Drawing.Graphics` usage:

- familiar `Color`, `Point`, `Rectangle`, `Font`, `Pen`, `Brush`, and `Image` types;
- familiar verbs such as `Clear`, `DrawLine`, `DrawRectangle`, `FillRectangle`,
  `DrawEllipse`, `DrawString`, `MeasureString`, and `DrawImage`;
- a normal WinForms `Control`/`Panel`/`Form` hosting model;
- ordinary invalidation for the default mode.

The compatibility is conceptual and source-friendly, not a promise that
`ID2DGraphics` is a drop-in implementation of every GDI+ feature. Do not port COM,
swap-chain, or DirectComposition setup into application code. Start with a WARP host
and its render callback:

```csharp
using WarpToolkit.WinForms.DirectX.Controls;
using WarpToolkit.WinForms.DirectX.D2D;

internal sealed class StatusSurface : D2DControl
{
    public StatusSurface()
    {
        Render += RenderFrame;
    }

    private void RenderFrame(object? sender, D2DRenderEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        e.Graphics.FillRoundedRectangle(
            Color.DodgerBlue,
            new RectangleF(12, 12, Width - 24, Height - 24),
            new SizeF(8, 8));
        e.Graphics.DrawString(Text, Font, ForeColor, 24, 24);
    }
}
```

The framework owns `BeginDraw`, `EndDraw`, presentation, device creation, resize,
handle recreation, and device-loss recovery. The callback owns only frame content.
Do not retain `e.Graphics` after the callback returns.

## The architecture in one picture

```text
WinForms Control / Panel / Form (HWND, input, layout, accessibility)
        |
        v
WARP render host (lifetime, render policy, thread ownership)
        |
        +--> Direct3D/DXGI flip-model swap chain
        +--> Direct2D + DirectWrite drawing
        `--> DirectComposition target and visual tree
                    |
                    v
                 Windows DWM
```

Direct2D is the drawing API. DXGI supplies the presentation buffers.
DirectComposition attaches those buffers to HWNDs and composes retained visual layers.
The three technologies solve different parts of the problem; "just use DirectX" is
not an equivalent hosting architecture.

## Why DirectComposition, not just Direct2D/DirectX?

DirectComposition is what lets WARP integrate accelerated pixels into normal WinForms
windowing without asking customers to manage a custom presentation engine.

It provides:

- **HWND integration:** a flip-model swap chain becomes content of a WinForms window.
- **DWM composition:** presentation participates in the Windows compositor rather
  than copying a GDI bitmap into the window.
- **Retained layers:** independent visual surfaces can remain visible when no new
  drawing is issued.
- **Cheap scene changes:** bounds, visibility, z-order, and transforms can change
  without redrawing cached visual content.
- **Flicker resistance:** there is no GDI erase-then-paint cycle for D2D content.
- **Separation of concerns:** Direct2D draws pixels; DComp positions and combines
  surfaces; WinForms continues to own input, layout, focus, handles, and accessibility.

This distinction matters for static scenes and animation. A redraw is not required
merely because a retained visual moved or rotated; DComp can recompose its existing
content.

## The execution model: three Direct2D modes, plus fallback

WARP makes no compromise by forcing all workloads through one threading model.
Choose among three Direct2D execution modes. `RenderMode.GDIPlus` is an additional
non-Direct2D fallback and comparison mode.

| Mode | Thread and frame driver | Best fit | Non-negotiable constraint |
|---|---|---|---|
| `GDIPlus` | Normal WinForms/GDI+ painting; no D2D resources | Fallback, compatibility testing, A/B comparison | `ID2DGraphics` and retained D2D visuals are unavailable |
| `D2DWinFormsClassic` | UI thread, on demand through `WM_PAINT` | Default choice, static controls, straightforward GDI+ ports | Keep rendering short enough for UI responsiveness |
| `D2DSharedRenderThread` | One process-wide background render clock | Many lightweight animated or snapshot-driven surfaces | Render callbacks must not read live WinForms state |
| `D2DDedicatedRenderThread` | One background render thread per host | A small number of heavy, independently paced surfaces | Dedicated threads are process-budgeted; assignment can fail |

### Selection rule

1. Start with `D2DWinFormsClassic`.
2. Move to `D2DSharedRenderThread` when several controls need smooth background
   rendering or when snapshot-driven work should not occupy the UI thread.
3. Use `D2DDedicatedRenderThread` only for a demonstrably heavy surface that needs
   independent pacing. Treat it as scarce capacity, not the default for every control.

Setting dedicated mode is a hard request and may throw `InvalidOperationException`
when the process-wide budget is exhausted. Application code should be ready to use
shared mode instead. Do not create a farm of dedicated controls.

For any background mode:

- publish immutable render snapshots from the UI/model side;
- never read `Control.Handle`, `ClientSize`, `Text`, `Font`, child controls, or other
  live WinForms state from the render callback;
- create and use thread-affine drawing resources only inside the owning render path;
- marshal UI changes back to the UI thread.

## Hosts and which one to choose

| Public type | Purpose |
|---|---|
| `D2DControl` | Leaf accelerated custom control and common base |
| `D2DPanel` | Accelerated container that can host child WinForms HWNDs |
| `D2DForm` | Accelerated top-level window |
| `D2DButton`, `D2DLabel` | Ready-made simple D2D controls |
| `D2DTextBox`, `D2DCodeEditor`, `D2DConsole`, `D2DMarkdownPreview` | Ready-made snapshot-driven text/document controls |

`D2DPanel` deliberately keeps the redirection support needed by classic child HWNDs.
Its static background is cached. `D2DForm` can optionally become
DirectComposition-exclusive, but then every child must also be D2D/DComp content.

Do not override `OnPaint` to put GDI+ drawing on a `D2DControl` or `D2DPanel`. Use the
D2D render callback. `CreateGraphics()` for direct GDI drawing is intentionally not
the model.

## Why visuals?

There are three useful composition levels. Pick the least complex one that fits:

| Level | API | Use when |
|---|---|---|
| Immediate frame | `Render` / `RenderBackground` + `ID2DGraphics` | The whole small surface can be redrawn together |
| Hwnd-less interaction tree | `RootElement`, `D2DElement`, `D2DElementContainer` | Many interactive parts need hit testing, focus, keyboard, mouse, layout, and invalidation |
| Retained DComp layer | `Visuals`, `D2DVisual` | A layer must retain pixels and move, hide, reorder, scale, or rotate independently |

A `D2DVisual` is not merely a drawing helper. It owns retained pixel content and a
place in the DComp tree. Use visuals for independently composited layers: sprites,
overlays, a fixed background behind animation, selection adorners, or panels that
move without repainting their contents.

Do not create one DComp visual for every trivial row, glyph, or cell. Every retained
visual has presentation resources. For dense controls, render many logical items into
one host surface and reserve retained visuals for coarse independently moving layers.

## Static scene that must not be wiped away

For a static panel background, use `D2DPanel.RenderBackground`. The panel redraws it
only when dirty, and DirectComposition keeps presenting the last result:

```csharp
internal sealed class StaticScenePanel : D2DPanel
{
    private Color _accent = Color.CornflowerBlue;

    public StaticScenePanel()
    {
        RenderMode = RenderMode.D2DWinFormsClassic;
        PreserveLastFrame = true;
        RenderBackground += DrawStaticScene;
    }

    public Color Accent
    {
        get => _accent;
        set
        {
            if (_accent == value)
            {
                return;
            }

            _accent = value;
            InvalidateBackground();
        }
    }

    private void DrawStaticScene(object? sender, D2DRenderEventArgs e)
    {
        e.Graphics.FillRectangle(BackColor, ClientRectangle);
        e.Graphics.FillEllipse(_accent, new RectangleF(24, 24, 96, 96));
    }
}
```

Use `InvalidateBackground()` only when the static content changes. Keep dynamic
foreground content in a child D2D control or separate retained visual. Redrawing a
foreground into the panel's immediate swap chain every frame requires repainting the
whole frame because flip-discard back-buffer contents are not a general scene store.

For a static layer that must remain while other layers animate, create a
`D2DVisual`, draw its content in `PaintContent`, and invalidate that content only
when its appearance changes:

```csharp
D2DVisual background = Visuals.AddNew(ClientRectangle);
background.PaintContent += (_, e) =>
{
    e.Graphics.FillRectangle(Color.FromArgb(24, 24, 28),
        new RectangleF(PointF.Empty, e.ContentSize));
};
```

`PaintContent` is raised on the correct render thread and is the portable path for all
render modes. The framework re-requests it after creation, resize, mode changes, and
device loss. Call `background.InvalidateContent()` when the data it draws changes.

## Game-like or continuously animated loop

Use a background render mode and draw a complete frame from an immutable snapshot:

```csharp
internal sealed class GameSurface : D2DControl
{
    private SceneSnapshot _scene = SceneSnapshot.Empty;

    public GameSurface()
    {
        RenderMode = RenderMode.D2DSharedRenderThread;
        RenderBackgroundFramesOnDemand = false;
        PreserveLastFrame = false;
        VSyncEnabled = true;
        Render += DrawFrame;
    }

    public void Publish(SceneSnapshot scene)
        => Volatile.Write(ref _scene, scene);

    private void DrawFrame(object? sender, D2DRenderEventArgs e)
    {
        SceneSnapshot scene = Volatile.Read(ref _scene);
        e.Graphics.Clear(Color.Black);
        scene.Draw(e.Graphics, e.FrameDelta);
    }
}
```

Use `e.FrameDelta` or `D2DSharedRenderClock.Frame` for time-based simulation. The
shared clock event runs once before its hosts render, which is useful when several
surfaces must observe one consistent simulation step.

Choose loop settings deliberately:

- `PreserveLastFrame = false`: every tick begins from `BackColor`; appropriate for a
  full-frame game renderer.
- `PreserveLastFrame = true`: a frame with no drawing leaves the prior presentation
  visible.
- `RenderBackgroundFramesOnDemand = true`: background loops sleep until invalidated;
  ideal for snapshot-driven controls, not continuous games.
- `VSyncEnabled = true`: present at vblank.
- `VSyncEnabled = false` plus `TargetFrameRate`: timer-paced rendering.

For retained animation, update `D2DVisual.Bounds`, `Visible`, or `Transform`, then
batch with one `CommitVisualsAsync` per logical frame. Do not redraw content merely to
move or rotate it.

## Example 1: Approach to implement Camera/Playback controls: reuse the host, supply the media pipeline

You could implement camera preview or media playback without rebuilding the WinForms,
Direct2D, swap-chain, DComp, render-loop, resize, and device-loss infrastructure.
Derive from `D2DControl` and render decoded frames through `ID2DGraphics.DrawImage`.

The DirectX package does **not** currently provide a public camera-capture service,
media decoder, transport clock, audio pipeline, or ready-made camera/video control.
Those remain application or media-package responsibilities.

Recommended boundary:

1. Capture/decode frames outside the render callback.
2. Publish an immutable/latest-frame snapshot; drop obsolete frames rather than
   queueing unbounded latency.
3. Request a frame (`Invalidate` in classic mode, or use a background on-demand loop).
4. Draw only from the render callback.
5. Dispose frame/image resources deterministically.

`DrawImage(Image, ...)` is the zero-friction path but converts the GDI+ image for the
draw. For repeated frames, `e.Graphics.FromImage(image)` creates a reusable
`ID2DImage`, and `ID2DImage.BitmapBytes` plus `ApplyBitmapBytes()` can update pixel
data. These objects are tied to the active D2D resource domain: create, update, draw,
and dispose them on the owning render thread, and be prepared to recreate them after
a render-mode change or device loss. If the decoder produces native DXGI textures and
zero-copy interop is required, do not invent access to WARP internals; verify that the
installed public package exposes an interop API. Otherwise record that as a required
extension point.

## Example 2: Complex controls: ModernListView

There is no public `ModernListView` in this package. If you're tasks result into building
one. then do so from the existing control and element infrastructure rather than treating 
every item as a child HWND.

Recommended shape:

- derive the public control from `D2DControl`;
- assign a custom `D2DElementContainer` or `DocumentControlVisual` to `RootElement`;
- use `D2DVScrollbar` / `D2DHScrollbar` as composed hwnd-less elements;
- virtualize rows and columns: materialize and draw only the viewport plus a small
  overscan range;
- use `D2DElement` hit testing and input events for row/header interactions;
- keep selection, focus, keyboard navigation, edit state, and data binding in the
  control/model layer;
- publish an immutable render snapshot before using a background render mode;
- prefer `D2DSharedRenderThread` with
  `RenderBackgroundFramesOnDemand = true` for a large snapshot-driven list;
- use a retained `D2DVisual` only for coarse layers that move independently, such as
  a drag image or animated overlay—not for every cell;
- implement UI Automation/accessibility, DPI scaling, theming, keyboard conventions,
  and Designer behavior explicitly. Hwnd-less elements do not automatically become
  full WinForms accessible child controls.

`DocumentControlVisual` already supplies virtual surface extents, viewport transforms,
zoom, scroll offsets, and composed scrollbars. Reuse it when that document model fits;
do not copy its scrolling mechanics.

## Complex controls: PopupForm or PopupWindow

There is no public `D2DPopup`/`PopupWindow` abstraction in the package today. Choose
one of these supported compositions:

| Requirement | Approach |
|---|---|
| D2D popup with its own HWND | Owned, borderless `D2DForm` |
| Popup containing ordinary WinForms controls | Normal owned `Form` containing a `D2DPanel`/`D2DControl` where acceleration is needed |
| Overlay constrained to an existing D2D host | `D2DVisual` or `D2DElement` layer |
| All-DComp kiosk/fullscreen top-level | `D2DForm` with `UseDirectCompositionExclusiveRendering = true` |

Do not turn on DComp-exclusive form rendering when the popup contains classic child
HWNDs. They require a top-level redirection surface.

A production popup abstraction still owns concerns that rendering does not solve:
owner/activation behavior, focus restoration, keyboard dismissal, outside-click
dismissal, modality, monitor working-area placement, per-monitor DPI, shadows and
corners, topmost semantics, accessibility, and deterministic disposal. Keep these in
the window/control layer; keep drawing in the D2D render layer.

## Threading and resource rules

- A render callback is the only universally safe place to use its `ID2DGraphics`.
- Never cache a frame-scoped `ID2DGraphics`.
- `D2DVisual.PaintContent` is the correct content-drawing API in every mode.
- `D2DGraphics.FromVisual(visual)` / `visual.GetGraphics()` is render-thread-affine;
  use it only when already on the owning render thread. UI-thread calls are only
  naturally valid in `D2DWinFormsClassic`.
- Visual state (`Bounds`, `Visible`, `Transform`, z-order) may be changed independently;
  commit related changes once with `CommitVisualsAsync`.
- Do not read live WinForms state in a background render callback. Snapshot first.
- Do not share or manufacture D3D/D2D/DComp/DirectWrite COM objects across WARP hosts
  or render modes.
- A render-mode transition changes resource ownership. Assume application-created
  device resources must be rebuilt.

## Source-unavailable workflow

When WARP source code is unavailable:

1. Treat the installed package's public API and generated reference documentation as
   authoritative.
2. Use the public hosts, callbacks, elements, visuals, and image abstractions first.
3. Do not use reflection to reach internal render hosts, device managers, swap chains,
   DComp visuals, resource caches, or dedicated-thread budget controls.
4. Do not copy inferred internal COM setup into customer code.
5. If a required capability is absent—native video texture import, popup lifecycle,
   custom effects, or another interop seam—state the gap and design a narrow public
   extension request instead of depending on implementation details.
6. Keep fallback behavior explicit. A rejected dedicated-thread request should lead
   to shared rendering, not a silently broken control.

## Architecture guardrails

- Optimize first-use ergonomics, but do not erase threading distinctions.
- Default to classic UI-thread rendering; escalate only for a measured reason.
- Keep dedicated render threads few.
- Keep static content retained and invalidation-driven.
- Keep continuously changing scenes snapshot-driven and frame-rate independent.
- Use DComp visuals for independent composition, not as a replacement for every
  logical UI element.
- Keep code conflicts between WinForms state and render-thread state visible through
  explicit snapshots; never hide them behind unsafe cross-thread reads.
- Preserve the boundary: WinForms owns window semantics and input, Direct2D draws,
  DXGI presents, and DirectComposition composes.
