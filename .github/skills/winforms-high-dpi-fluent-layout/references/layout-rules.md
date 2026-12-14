# Layout rules

Companion to [../SKILL.md](../SKILL.md). Samples live in [layout-examples.md](layout-examples.md).

## Column and row modes

| Mode | Use |
|---|---|
| AutoSize | Captions, prompts, single-line content, the footer row |
| Percent | One spare-height spring, or spare width |
| Absolute | Fixed glyphs or a measured control that must not grow. Avoid for text |

AutoSize labels/checks/radios/buttons may Dock Fill in AutoSize cells to propagate
their demand; add strategic `\n` breaks to long captions. GrowAndShrink applies
only where exposed. A content table may Dock Top **inside a viewport**. The modal
shell is Fill and does not Form.AutoSize; never measure width by feeding a
top-docked child's already-shrunk width back into the Form.

`Padding` on a `TableLayoutPanel` does not create cell gaps. Child `Margin` does (at least 3). Nested tables that are not the footer schema still use `AutoSize` and `GrowAndShrink`, or preferred size never reaches the root.

Put scrolling-content insets on the inner content table, not the scrolling
host. Track AutoScrollMinSize explicitly for docked working views: WinForms may
ignore Dock=Fill children when deriving its scrolling extent. Recompute that
extent from content demand, not the already-expanded viewport dimensions.

## GroupBox

In a table cell the GroupBox is `Dock = Fill`, `AutoSize`, `GrowAndShrink`, and has one child: an inner `TableLayoutPanel` with those same settings, also `Dock = Fill`. Controls live in that inner table, not in the GroupBox.

## Command buttons

Do not place command buttons in a `FlowLayoutPanel`. Flow layout may wrap ordinary content. It does not make equal button widths.

Canonical horizontal footer. Both panels are `AutoSize` and `GrowAndShrink`:

- Inner: one AutoSize row, N Percent columns at `100F / N`. Each button is `Dock = Fill`, `AutoSize = true`, `AutoSizeMode = GrowAndShrink`. `Button.AutoSizeMode` defaults to `GrowOnly`. Set `GrowAndShrink`.
- Outer: two AutoSize rows, columns Percent 100 and AutoSize. An empty AutoSize `Label`, `Dock = Fill`, `Margin = new Padding(0, 5, 0, 5)`, is at row 0 column 1. The inner panel is `Dock = Fill` at row 1 column 1.
- The outer panel sits outside all scrolling content: in the shell's AutoSize
  footer row, or Dock Bottom as a sibling of the Fill viewport. It has container
  Padding for a right/bottom inset. Its own measured width contributes to the
  dialog's minimum, even when every input is empty.

Long captions get a strategic `\n` in the designer `Text`. Do not rely on wrapping.

Vertical top-aligned buttons keep the nesting. Transpose the inner panel to one Percent column and N AutoSize rows. Put that stack in the outer AutoSize cell at the top. The outer Percent row or column takes spare space below or beside the stack. Move the spacer's 5px margin to the outer edge.

`AcceptButton`, `CancelButton`, and `DialogResult` are declarative designer properties for an uncomplicated accept. Do not cancel every focus change. Validation ownership is [databinding](../../winforms-databinding/SKILL.md).

Equal percent columns can differ by a couple of pixels. That is acceptable. Do not set per-button `MaximumSize` on this footer. It fights `GrowAndShrink` and wrapped captions.

## Resizable spring

A resizable root has one Percent 100 row immediately before the AutoSize footer.

- Bounded inputs: AutoSize content rows, then an empty Percent 100 spring, then the footer. Actions stay reachable and captions do not stretch.
- A grid, tab host, or other viewport that must consume spare height is that single Percent row. Do not add a second Percent 100 spring beside it. Two 100% rows split the area and can halve the viewport. Do not change the viewport row to AutoSize to make room for an empty spring. An AutoSize grid collapses to preferred height and the spring takes the rest.
- If a design truly needs both a gap and a viewport, nest the viewport in one content region, or assign intentional unequal percentages. Do not silently insert another 100% row.

An empty Percent spring does not protect overflowing AutoSize content in a constrained root. Extra input rows can give that spring a negative height and overlap the footer. Do not raise the saved top-level bounds to hide that, and do not add a second Percent row. Put the overflowing inputs in one measured `AutoScroll` panel. That panel is the sole Percent 100 content row. Header and footer rows stay AutoSize. The nested footer is unchanged.

A content-sized modal has no **empty** spring. Its shell still has a Percent100
scrolling viewport and a fixed AutoSize footer. Inside the viewport, use AutoSize
input rows. A working view may occupy a Percent row only with an explicit minimum.

## Empty editors

Empty `TextBox`, `NumericUpDown`, `ComboBox`, and `MaskedTextBox` must not collapse when the row is AutoSize. After the font settles, one shared helper walks `Controls` and matches those types with patterns. Never use reflection.

Use the shared `src\Shared\DialogLayout.cs` measurement policy in this repository.
Call GetPreferredSize/PreferredHeight, but do not trust a regressed up/down's width
alone: externally enforce width for the formatted minimum and maximum, signs,
culture-specific separators, decimals and spin buttons. Treat UpDownBase as a
leaf despite its ContainerControl inheritance. Masked editors must fit their
mask; empty text editors need explicit font-based capacity. Lists, trees,
multiline and document editors require a task-appropriate minimum working client
area, then all-side anchors/docking for optional spare area. Measure after font
and DPI settle, replacing prior computed minima, not accumulating them.

`PreferredSize` is read-only. A specialized masked date, time, currency, or measurement control may override `GetPreferredSize` and `SetBoundsCore` when that is justified. Do not add a library base class only to hold a minimum width.

Avoid `DateTimePicker` and `MonthCalendar` by default. That is an accessibility and dark-mode preference, not a claim that the platform lacks those controls. See [options](../../winforms-options-dialog/SKILL.md).

## Text values never size the layout

`TextBox` (every `TextBoxBase`) reports the width of its entire `Text` from `GetPreferredSize` (a 300-character path measures about 1500 px). It is the value, not a design demand. Anything that measures preferred size therefore inflates with runtime data: an AutoSize column, an undocked AutoSize `TableLayoutPanel`/`GroupBox`, a content-sized dialog, and any helper that copies a table's preferred size into `MinimumSize` or `AutoScrollMinSize`. Symptom: an Options page or modal opens much wider than its content, with a horizontal scrollbar, only after a long folder, path, URL or note is loaded.

Design rules:

- Text editors live in a Percent column with `Anchor = Left|Right` (or `Dock = Fill`). Captions and `...` buttons take the AutoSize columns.
- Every container chain above an editor is width-constrained by docking or a Percent column. Width may be AutoSize only where no `TextBoxBase` is below it.
- The editor's width demand is its font-settled minimum (see Empty editors). Long values scroll inside the editor; show the full value in a tooltip or `AccessibleDescription` when it matters.

Repair in an existing dialog:

1. Reproduce: assign a long value to each text editor before `Show()`, then check `page.HorizontalScroll.Visible`, `page.AutoScrollMinSize.Width` and the dialog width.
2. Move editors out of AutoSize columns or undocked AutoSize containers into a Percent column.
3. If a layout helper measures `GetPreferredSize` of tables or pages, cap each `TextBoxBase` to its minimum only while measuring: save `MaximumSize`, set `MaximumSize = new Size(MinimumSize.Width, 0)` (WinForms clamps preferred size to it), measure, then restore `MaximumSize` and `PerformLayout()` the parents so the editor stretches again. Never leave a permanent `MaximumSize` on an anchored editor; it stops stretching. In Sensored this lives in `src\Shared\DialogLayout.cs` (`FitToWorkingArea`/`RestoreEditorWidths`).
4. Add a regression test with a long value; it must fail before the repair (see `LongTextBoxValuesDoNotWidenOptionsPagesOrCauseHorizontalScrolling`).

## Hosted views

A UserControl that is a tab, wizard, or complex-form view part uses `AutoScaleMode.Inherit`. The host owns scaling. Do not set `Font` on that view or make it a second DPI root. An explicit `Font` on a hosted `ContainerControl` is skipped by the parent's font scale and does not receive `OnFontChanged` when only the host font changes. An explicit `Font` on a non-container child can be bounds-scaled while its font stays. A top-level window or an intentional scaling-root custom control may set its own `AutoScaleMode`.

## Working-area cap

Measure content independently of the allocated viewport and footer, include
insets/margins and actual nonclient chrome once, and clamp outer bounds to the
owner's WorkingArea. Keep Form.AutoScroll and Form.AutoSize false. Only the
content viewport scrolls; the footer is **always visible**, not merely reachable
by scrolling. Keep content minima inside the viewport so they cannot force a
Form larger than the screen. Re-evaluate after font/DPI/monitor/content changes.
The minimum shell height must include all pinned toolbar/status/footer rows,
not only the buttons, plus a usable slice of the scrolling viewport.
Preserve valid restored resizable bounds. Do not apply main-window ratios to
small modals. Measurement runs in regular code, not InitializeComponent.

## Accessibility, construction, fullscreen

Set `AccessibleName` when the caption is not enough. Set `TabIndex` in the designer. Test Tab, Shift+Tab, Enter, and Escape. Prefer AutoSize and percent columns so longer translations fit.

For inherited controls, return constants from `CreateParams` and `DefaultSize`. Do not read instance fields the constructor has not assigned. Do not enter fullscreen, hide the form, or create a device there. Fullscreen and persisted bounds: [window-state.md](window-state.md).

Only `SystemColors` track dark mode automatically. Absolute colors need a runtime branch, not `InitializeComponent`.

Menu, status, tree, list, and toolbar images regenerate from a stable logical baseline. Do not multiply `Font.SizeInPoints` by `DeviceDpi / 96`. See [toolstrip icons](../../winforms-toolstrip-icons/SKILL.md).
