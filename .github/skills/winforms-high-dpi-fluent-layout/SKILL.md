---
name: winforms-high-dpi-fluent-layout
description: >-
  USE FOR: responsive WinForms Form and UserControl layout, TableLayoutPanel,
  Per-Monitor V2, the nested command-button footer, first-run and persisted
  window geometry, and font-change bounds. DO NOT USE FOR: Designer
  serialization syntax, binding, or choosing a WARP tab host. FlowLayoutPanel
  is not for command buttons. Pair with winforms-designer-code.
---

# WinForms high-DPI layout

Decide the surface and its containers first. Then assign properties in `InitializeComponent`. Do not extract `CreateDetailsPanel` or `SetupLayout` helpers. Absolute `Point` leftovers are not a layout recipe.

## Designer baseline

- Every application Form, modal dialog, and UserControl is `partial` with `.Designer.cs` or `.Designer.vb`.
- The designer partial owns declarative instance `InitializeComponent` and the single generated `Dispose(bool)`.
- The parameterless constructor calls `InitializeComponent`. It may hook lightweight handlers. It must not take services, touch IO, start async work, create devices, or hide or restyle the static UI. Fullscreen and restored bounds run later, after design-time construction.
- Runtime constructors chain `: this()`.
- Serialization rules: [winforms-designer-code](../winforms-designer-code/SKILL.md).

## Layout rules that change the design

- Design new surfaces at 96 DPI. Set `AutoScaleMode = Font` on new forms. Leave an existing form's `AutoScaleMode` alone.
- Prefer nested `TableLayoutPanel` regions over one mega-grid. Two to four columns per grid.
- Size priority is a design preference, not the allocator's order: AutoSize, then Percent, then Absolute.
- Caption columns are AutoSize. Value columns are Percent. Absolute is for genuinely fixed content.
- Real content rows are AutoSize. A content-sized modal has no spring row. A resizable root has one Percent 100 row immediately before the footer. If a viewport already owns that row, do not add a second 100% row.
- Anchor preferred-size labels. Dock a value editor, an equal-size dialog button, or a nested fill container on purpose. Do not dock every child.
- A GroupBox in a cell is `Dock = Fill`, `AutoSize`, `GrowAndShrink`, and contains only an inner table with the same settings. Other nested tables use that AutoSize chain too.
- `Padding` does not space `TableLayoutPanel` cells. Set `Margin` on the children (at least 3).
- Radio groups are a single-column AutoSize grid inside an AutoSize GroupBox.
- Large pages scroll inside the content UserControl. Actions stay outside that viewport.
- Hosted tab, wizard, and complex-form UserControls use `AutoScaleMode.Inherit`. The host owns scaling. Do not set their `Font`. A top-level window or intentional scaling-root custom control is the exception.
- Empty `TextBox`, `NumericUpDown`, `ComboBox`, and `MaskedTextBox` controls keep a font-settled minimum width. The helper matches types directly. It does not use reflection.
- Separate a geometry baseline from text-only preferences. Apply the latter to non-scaling content roots and let text reflow. Restoring outer `Bounds` after Form-font autoscale preserves placement, not child geometry. `SuspendLayout` does not stop AutoScale. Honor the OS DPI suggested rect. See [font-change transaction](references/window-state.md#font-change-transaction).

## Canonical modal footer

The contract and the partial-pair sample live in [references/layout-examples.md](references/layout-examples.md#canonical-modal-footer). Rules:

- Non-resizable dialog: content-sized root, `Dock = Top` into an `AutoScroll` form. Do not `Dock = Fill` the root and do not treat `ClientSize` as a height cap.
- Command buttons are not placed in a `FlowLayoutPanel`. The footer is an outer 2x2 AutoSize table plus an inner equal-percent button table. Both are `GrowAndShrink`. The outer panel spans the top-level row. Captions longer than 30 characters get a strategic `\n`.
- `Button.AutoSizeMode` defaults to `GrowOnly`. The footer sets `GrowAndShrink`.
- Cap the outer window to the current monitor working area at runtime. Keep overflow reachable with `AutoScroll`. Do not apply the 75/80 main-window ratios to a small modal.

WARP skills that say "canonical modal footer" mean that heading. Do not copy older one-file Form samples or the retired single-grid footer.

## Where the rest lives

- Columns, GroupBox chain, spring-row exception, editor minima: [references/layout-rules.md](references/layout-rules.md)
- Footer and resizable-viewport samples: [references/layout-examples.md](references/layout-examples.md)
- First-run geometry, DIP schema, font transaction, DPI bounds: [references/window-state.md](references/window-state.md)

A non-MVVM modal may assign `Form.DataContext` as a draft on .NET 8+. That is [databinding](../winforms-databinding/SKILL.md) and [options](../winforms-options-dialog/SKILL.md), not a request for [MVVM](../winforms-mvvm/SKILL.md).

## Hosted-view size validator

**Rule.** A view hosted in a container, page, or dialog must never claim more width or height than the host's `ClientSize` unless the content truly needs it. Content truly needs it when it has an unbreakable caption word, a widest flow item, the minimum of an editor or list, or rows that are really required. Then the host scrolls. No other value may become a `MinimumSize` or an `AutoScrollMinSize`. A preferred size is a proposal, not a demand.

**Anti-pattern.** This shipped in Sensored `DialogLayout.Prepare` and inflated option pages to about 2x their page:

```csharp
// WRONG: echoes current stretched bounds and single-line captions back as a minimum.
table.MinimumSize = table.GetPreferredSize(Size.Empty);
viewport.AutoScrollMinSize = table.MinimumSize + table.Margin.Size;
```

`TableLayoutPanel.GetPreferredSize` uses the current `Bounds` of non-AutoSize children, such as Anchor Left|Right editors already stretched to the page. It also uses the unwrapped single-line width of AutoSize labels and wrapping `FlowLayoutPanel`s. The result becomes `MinimumSize`, and AutoScale multiplies `MinimumSize` on every font, DPI, or `Scale` change. The next fit then echoes the scaled value back again. The factor is applied repeatedly and never shrinks, so a 2x then 1x font round trip leaves views wider than before.

Checklist (review and test time):

1. Do not use `GetPreferredSize(Size.Empty)` or any unconstrained proposed size as a minimum. Measure a minimum from the children's `MinimumSize`, the editor minima, and the AutoSize leaves. Do not measure it from the stretched `Bounds`.
2. Measure wrapping content (AutoSize `Label`, `FlowLayoutPanel` with `WrapContents`) in a Percent column against the cell width that remains: `GetPreferredSize(new Size(cellWidth, 0))`. Its width demand is only the unbreakable part, `GetPreferredSize(new Size(2, 0))`. A proposed width of 1 means unconstrained for `Label`. Take its height from the wrapped measurement.
3. Apply exactly one DPI or font factor. A value read back from a control (`MinimumSize`, `Size`, `PreferredSize`) is already scaled. Rescale only captured logical demands (Designer value × `DeviceDpi / capturedDpi`).
4. A width that came from the current viewport must not persist as a minimum after the viewport narrows. Re-measure on the viewport's `Layout`.
5. Test a font or DPI round trip (for example 2x then 1x, or `Scale(2, 2)`). Hosted widths must return to within a few pixels of the start.

A debug and test validator that walks a host and flags any control that claims more than the host can show:

```csharp
internal static IEnumerable<string> FindOversizedViews(Control host, int tolerance = 2)
{
    Size client = host.ClientSize - host.Padding.Size;
    foreach (Control child in host.Controls)
    {
        if (!child.Visible)
        {
            continue;
        }

        Size preferred = child.GetPreferredSize(new Size(client.Width, 0));
        if (child.Width > client.Width + tolerance
            || child.MinimumSize.Width + child.Margin.Horizontal > client.Width + tolerance
            || preferred.Width > client.Width + tolerance)
        {
            yield return $"{host.Name}/{child.Name}: width {child.Width}, minimum {child.MinimumSize.Width}, "
                + $"preferred {preferred.Width} > client {client.Width}";
        }

        if (host is not ScrollableControl { AutoScroll: true }
            && child.MinimumSize.Height + child.Margin.Vertical > client.Height + tolerance)
        {
            yield return $"{host.Name}/{child.Name}: minimum height {child.MinimumSize.Height} "
                + $"> client {client.Height} without a scrolling host";
        }
    }

    if (host is ScrollableControl { AutoScroll: true } viewport
        && viewport.HorizontalScroll.Visible)
    {
        yield return $"{host.Name}: horizontal scrolling at {viewport.AutoScrollMinSize.Width} "
            + $"for client {viewport.ClientSize.Width}";
    }
}
```

Run it for every page or hosted view at 100% and at a doubled font or `Scale(2, 2)`. In tests, assert that it returns nothing. In debug builds, `Debug.Fail` on its output after the host's `Layout`. A hit is acceptable only when the flagged control has a real unbreakable demand and the host scrolls it.

## Validation

1. New forms and dialogs are partial pairs with a parameterless constructor. Designer fields follow the methods.
2. Resize, larger font, and DPI do not clip captions, editors, or the pinned footer. A font change does not grow top-level outer bounds. Overflow scrolls.
3. Fullscreen and bounds restore are not invoked from the design-time constructor. Saved geometry is monitor-local DIPs, not absolute pixels treated as DIPs.
4. Designer save/reopen is a separate check from the build. A posted `WM_DPICHANGED` is not a per-monitor DPI test.
5. The [hosted-view size validator](#hosted-view-size-validator) reports nothing at 100% or after a 2x font or DPI round trip. No `MinimumSize` or `AutoScrollMinSize` comes from an unconstrained `GetPreferredSize`, and no DPI factor is applied twice.
