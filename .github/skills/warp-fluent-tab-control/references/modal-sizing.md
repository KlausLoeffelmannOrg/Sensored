# FluentTabControl: modal sizing and font changes

- **Parent, then measure.** Add one UserControl per category. Load data, apply
  the effective fonts, and let WinForms finish autoscale/layout. Verify every
  view is attached to the host (including inactive tabs); read `PreferredSize`
  or `GetPreferredSize` at the proposed viewport width. If a fill-only page
  doesn't report a useful size, give its content a meaningful size contract.
- **Don't scale the result.** `PreferredSize` is already in current layout
  units. Never use `Font.Height / 15`, scale a cached Designer `Size`, read a
  docked `Size` as the preferred size, or feed a previous scroll extent back
  into measurement. `AutoScrollMinSize` sets an extent; it doesn't measure one.
- **Fit chrome and scroll content, not the whole dialog.** Take the largest
  required page width and height, add measured header/footer and padding, and
  cap outer bounds to the modal's monitor working area. Keep actions pinned.
  Size percentage columns to the available width; use a top-docked AutoSize
  content table in a page scroll host for vertical overflow. Reserve a genuine
  minimum for grid/preview content; allow horizontal scrolling only when that
  minimum can't fit. Test the entire editor including its drop-down button.
- **Separate causes.** Display DPI belongs to WinForms. Assign the Font-mode
  Form's font only when asking WinForms to change the geometry baseline.
  For accessibility/app text-only requests, set fonts on non-scaling content
  scopes and let layout reflow; handle strip fonts explicitly. Set hosted
  views to `Inherit` before parenting and don't toggle mode to undo scaling.
  Use either a font-driven icon policy or logical icon size through the
  symbol host; never both. `SuspendLayout` doesn't inhibit autoscale and
  suspending painting doesn't suspend layout.
- **Never read a preference back from a live Font.** Under PerMonitorV2,
  WinForms raises the Form/ambient `Font.SizeInPoints` on a DPI change (9 → 13.5
  pt at 144 → 216 DPI). Windows text scale may already be part of the default
  font. Keep logical point/icon sizes and re-resolve explicit fonts after
  `DpiChanged`/`DpiChangedAfterParent`.
- **Test** a narrow/tall viewport, larger text, inactive and late-added views,
  keyboard reachability, and real monitor moves. Don't reapply the first-show
  ideal size to a restored or DPI-transitioning window.

See [fundamentals and proposed toolkit APIs](../../../../../docs/winforms-font-dpi-layout.md).
