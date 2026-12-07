---
name: warp-toolstrip-icons
description: >-
  Gives WARP ToolStrip/MenuStrip/StatusStrip command items crisp, font- and
  DPI-tracking glyph icons through either (preferred) SVG-designed, custom
  drawings or via SymbolToolStrip hosts and FontSymbol items,
  with the ConfigureItem legacy path, image ownership, regeneration triggers and
  the icon-required policy for command strips.
metadata:
  source: "WARP src\\WarpToolkit.WinForms\\ToolStrips (SymbolToolStrip*, SymbolToolStripItemState, SymbolToolStripSupport); Symbols\\FontSymbol.cs; src\\WarpToolkit.WinForms.Extensions\\UI\\ToolStripExtensions.cs"
  versions: "../warp-api-decision-guide/references/versions.md"
  verified: "installed package 0.9.852-preview (WarpToolkit.WinForms, WarpToolkit.WinForms.Extensions) and source a586853b"
---

# SVG-first WARP ToolStrip icons

**Prefer individually authored `SvgSymbol` assets over symbol fonts for new
commands.** SVG does not depend on installed PUA fonts and lets an LLM create
the exact semantic artwork. Font glyphs remain a compatibility fallback, not
the default. Do not generate a PNG when WARP can render the SVG directly.

For package selection see [warp-api-decision-guide](../warp-api-decision-guide/SKILL.md);
for legacy glyph catalogs see [warptoolkit-symbols](../warptoolkit-symbols/SKILL.md).

## Canonical path: SVG assets and symbol hosts

Reference `WarpToolkit.WinForms` for `WarpToolkit.WinForms.ToolStrips` and
`WarpToolkit.WinForms.Drawing` for `WarpToolkit.WinForms.Drawing.Symbols`.
Use the project's compatible package versions; do not copy a stale preview pin.

Use `SymbolToolStrip` / `SymbolMenuStrip` / `SymbolStatusStrip` with
`SymbolToolStripButton`, `SymbolToolStripMenuItem` or `SymbolStatusStripCommand`.
Plain buttons do not acquire symbol support merely by being in a symbol host.
Declare static controls/items in the Designer partial; assign assets and handlers
after `InitializeComponent`, never inside it.

```csharp
private static readonly SvgSymbol s_save = SvgSymbol.FromMarkup("""
    <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24">
      <title>Save</title><desc>Save the current document</desc>
      <g fill="none" stroke="currentColor" stroke-width="1.25"
         stroke-linecap="round" stroke-linejoin="round">
        <path d="M5 3.5h12l3.5 3.5v13H3.5V3.5Z"/>
        <path d="M7 3.5v6h10v-6M7 20v-7h10v7"/>
      </g>
    </svg>
    """);

private void SetupCommands()
{
    _commands.SymbolScalingMode = ToolStripSymbolScalingMode.ImageScalingSize;
    ApplyIconSize();
    _save.Symbol = s_save;
    _save.DisplayStyle = ToolStripItemDisplayStyle.ImageAndText;
    _save.ToolTipText = _save.AccessibleName = "Save";
}

private void ApplyIconSize()
{
    int pixels = Math.Max(1, (int)Math.Round(_logicalIconSize * _commands.DeviceDpi / 96f));
    _commands.ImageScalingSize = new Size(pixels, pixels);
}
```

`SvgSymbol.FromMarkup`, `FromFile` and `FromStream` validate **WARP Symbol SVG
Profile 1.0**, not arbitrary browser SVG. Invalid markup throws
`SvgSymbolException`; `SvgSymbolValidator.Validate` exposes diagnostics.
`<title>`/`<desc>` supply accessibility fallbacks; explicit host metadata wins.
Keep reusable assets in a shared catalog. `ISymbol` describes the asset;
the shared WinForms symbol cache rasterizes it without a Direct2D dependency.
Symbol items own their generated bitmap clones and dispose replacements.
Never dispose or mutate a borrowed cache bitmap.

### SVG geometry quality

- Use a consistent `viewBox` (normally `0 0 24 24`), consistent optical bounds
  and about 2 units of edge clearance, including half the stroke.
- Prefer cubic/quadratic Bezier curves or arcs with sufficient well-positioned
  control points. Keep tangents continuous; do not approximate curves with a
  handful of straight segments or pile on noisy points.
- Start around 1.25-1.5 units of stroke at a 24-unit viewBox; round joins/caps.
  Avoid thick, bulky strokes and fine detail that disappears at Small.
- Use `currentColor` for themed monochrome artwork. Inspect Small/Medium/Large
  at 96/144/192 DPI in both themes; similar canvases must have similar visual weight.

### Fixed logical size, DPI once, never font autoscaling twice

Store Small/Medium/Large as logical pixels (for example 24/36/48).
Set `SymbolScalingMode.ImageScalingSize`; its target is **device pixels**.
Compute each target from the stored logical preference times `DeviceDpi/96`,
not from `Font.Height`, a previous image size or a previously scaled strip size.
A 36-logical-pixel icon remains 36 pixels at 96 DPI when the Form font goes
from 9 to 12 pt; it becomes 54 pixels at 144 DPI.

Current WARP source also exposes `SymbolToolStrip.LogicalImageScalingSize`.
With the `ImageScalingSize` mode selected, set that property to the unscaled
`new Size(36, 36)`: the host owns DPI/handle/layout/autoscale reapplication,
including nested symbol menu items. `Size.Empty` disables this opt-in and
preserves the older device-pixel `ImageScalingSize` contract. Check package API
availability; for older packages use the explicit lifecycle recipe below.

Apply the target after parenting/handle creation and after the Form's font
autoscale transaction has completed; reapply on `DpiChangedAfterParent` and
preference changes. WinForms can rescale `ImageScalingSize` during autoscaling,
so do not assume setting it once in the constructor is sufficient.
Symbol items rerender for owner DPI/layout, font/color and theme changes, and
force `ImageScaling.None`; do not then scale their generated bitmaps again.
`Default`, `FontSizeSquare` and `FontSizePreserveAspect` are deliberately
font-relative policies and are wrong for a fixed-size preference.

### Command policy

Every command button/drop-down has an icon: primary bars normally use
`ImageAndText`, dense editor/diff/diagnostic bars may use `Image` with a tooltip
and accessible name. Labels, inputs, separators, and top-level File/Edit/View
menus are not command-icon requirements. Text-only command bars require an
explicit user text-domain exemption.

## Legacy glyph fallback: `ConfigureItem`

The following Enum helpers are one-off font renders, **not SVG overloads**.
Prefer the symbol-host path above for new code.

| Need | Package |
|------|---------|
| `ConfigureItem` / `GetSymbolImage` | `WarpToolkit.WinForms.Extensions` |
| A symbol enum (e.g. `FluentSymbols.AllSymbols`) | `WarpToolkit.WinForms` (namespace `WarpToolkit.WinForms.Symbols`) |

```csharp
using WarpToolkit.WinForms.Extensions.UI; // ConfigureItem, GetSymbolImage
using WarpToolkit.WinForms.Symbols;       // FluentSymbols, etc.
```

## The signature you target

```csharp
public static void ConfigureItem(
    this ToolStripItem toolStripItem,
    Enum symbol,
    (EventHandler clickHandler, bool removeBeforeAdd)? eventHandler = null,
    string? tooltipText = default,
    int size = 0,
    Color? foreColor = null,
    Color? backColor = null);
```

Key behaviors:

- `symbol` is **any enum** whose declaring type carries a
  `[SourceFontName(...)]` attribute. The enum value's integer is treated as
  a Unicode code point and rendered with that font. `FluentSymbols.AllSymbols`
  (Segoe Fluent Icons) is the WARP default.
- `eventHandler` is an **optional tuple**. Set `removeBeforeAdd: true` if
  `ConfigureItem` may run more than once for the same item (e.g. a "rebuild
  commands" routine) — it prevents the handler from being subscribed twice.
- `tooltipText` is assigned straight to `ToolTipText`.
- `size = 0` means: use the owning ToolStrip's `ImageScalingSize.Width`.
  Leave it at `0` in the common case so DPI scaling stays consistent.
- `foreColor = null` defaults to the owner's `ForeColor` (so dark-mode
  themed strips get light glyphs automatically).
- `backColor = null` defaults to `Color.Transparent` inside `ConfigureItem`
  (note: `GetSymbolImage` itself would default to the owner's `BackColor`,
  but `ConfigureItem` overrides that to transparent so the strip's
  background paints through).

## Preconditions (will throw otherwise)

`ConfigureItem` requires the item's `Owner` to be set — i.e. the item must
already be added to its parent `ToolStrip`/`MenuStrip`/`ContextMenuStrip`.

- ✅ Call `ConfigureItem` from `Form.Load`, a `SetupCommands()` method
  invoked from the constructor **after** `InitializeComponent()`, or any
  later moment.
- ❌ Do **not** call it from inside `InitializeComponent` or from a
  control's constructor before it is parented — `toolStripItem.Owner` will
  be `null` and the method throws `NullReferenceException`.

## Legacy usage

The Chatty sample's `FrmMain_Commands.cs` is the reference pattern:

```csharp
public partial class FrmMain : Form
{
    private void SetupCommands()
    {
        _tsmStartNewChat.ConfigureItem(
            symbol: FluentSymbols.AllSymbols.NewWindow,
            eventHandler: (clickHandler: StartNewChatCommand, removeBeforeAdd: true),
            tooltipText: "Begin new chat");

        _tsmDeleteChat.ConfigureItem(
            symbol: FluentSymbols.AllSymbols.DeleteWord,
            eventHandler: (clickHandler: DeleteChatCommand, removeBeforeAdd: true),
            tooltipText: "Delete chat");

        // …repeat per command.
    }

    private void StartNewChatCommand(object? sender, EventArgs e) { /* … */ }
    private void DeleteChatCommand(object? sender, EventArgs e) { /* … */ }
}
```

Call `SetupCommands()` once after `InitializeComponent()` (e.g. from the
constructor or `OnLoad`).

## Recipe: icon only, no click handler

If the click is already wired in the Designer (`Click += …` in
`InitializeComponent`), pass only what you need:

```csharp
_tsbSave.ConfigureItem(
    symbol: FluentSymbols.AllSymbols.Save,
    tooltipText: "Save");
```

## Recipe: re-skinning on theme change

`ConfigureItem` rebuilds the glyph bitmap on each call. Dispose the previously
assigned image yourself. To re-tint icons
after a theme switch, simply call `ConfigureItem` again with
`removeBeforeAdd: true` so the click handler is not duplicated:

```csharp
private void ApplyTheme()
{
    Color fg = Application.IsDarkModeEnabled ? Color.Gainsboro : Color.Black;

    _tsmStartNewChat.ConfigureItem(
        symbol: FluentSymbols.AllSymbols.NewWindow,
        eventHandler: (StartNewChatCommand, removeBeforeAdd: true),
        tooltipText: "Begin new chat",
        foreColor: fg);
}
```

> In most apps you don't need to pass `foreColor` at all — let it default
> to the owner's `ForeColor` and let the ToolStrip renderer handle it.

## Using your own symbol font

`ConfigureItem` works with any enum whose declaring type is annotated with
`[SourceFontName("Your Font Name")]` (from `WarpToolkit.WinForms.Symbols`).
The enum values must be the Unicode code points of the desired glyphs:

```csharp
[SourceFontName("Segoe MDL2 Assets")]
public enum MyIcons
{
    Play  = 0xE768,
    Pause = 0xE769,
    Stop  = 0xE71A,
}

_tsbPlay.ConfigureItem(symbol: MyIcons.Play, tooltipText: "Play");
```

If the attribute is missing, `Generic.GetFont` throws
`InvalidOperationException` ("…does not have a SourceFontNameAttribute").

## Legacy one-off sizing (DPI)

- Prefer `size: 0` (the default). The icon is drawn at
  `toolStrip.ImageScalingSize.Width` and font size is `80%` of that —
  tuned to look right in the standard ToolStrip metrics.
- Only override `size` when you have a non-standard `ImageScalingSize` or
  want oversized glyphs (e.g. a launcher tile). The bitmap is created from
  the owning ToolStrip's HDC, so it picks up the correct DPI automatically.

## Lower-level alternative: `GetSymbolImage`

If you need just the `Image` (e.g. to feed an `ImageList`, a
`NotifyIcon`, or a custom-drawn cell), call `GetSymbolImage` on the
`ToolStrip` directly:

```csharp
Image img = _myToolStrip.GetSymbolImage(
    FluentSymbols.AllSymbols.Save,
    size: 24,
    foreColor: SystemColors.ControlText);
```

`ConfigureItem` is a thin wrapper over this plus event/tooltip wiring.

## Anti-patterns

- **Do not** call `ConfigureItem` before the item is added to a
  ToolStrip — `Owner` will be `null` and it throws.
- **Do not** call it from `InitializeComponent` (Designer code must stay
  serializer-friendly; see the WinForms Designer rules).
- **Do not** subscribe the same handler twice. Either set
  `removeBeforeAdd: true` or guarantee `ConfigureItem` runs exactly once
  per item.
- **Do not** pass a non-transparent `backColor` unless you really want a
  colored tile behind the glyph — it will visually clash with the
  ToolStrip renderer's own background.
- **Do not** invent integer values for a symbol enum that don't correspond
  to real code points in the declared font — you'll get "tofu" boxes.

## Hand-off

- For broader package selection: [warp-api-decision-guide](../warp-api-decision-guide/SKILL.md).
- For ToolStrip layout/design rules: the WinForms design guidelines in the
  repo's `.github` instructions.
