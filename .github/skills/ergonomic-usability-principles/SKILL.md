---
name: ergonomic-usability-principles
description: >-
  Use when designing or optimizing Forms, UserControls, or domain-specific
  controls for task-specific usability, safe command context, remembered window
  placement and column widths, or ergonomic settings pages. Combine with
  winforms-designer-code and winforms-high-dpi-fluent-layout. Not a substitute
  for generic control implementation, painting, or data-binding guidance.
---

# Ergonomic usability principles

Optimize for the user's task, not only the individual widget. A generic
`DateTimeValueEntry` can serve many domains; a `TreatedTeethListView` encodes a
specific workflow and must make domain commands safe and discoverable.

## Establish command context before displaying a menu

Strong recommendation: right-clicking an item in a TreeView, ListView, or
DataGridView must select that item **before** the context menu opens and before
its availability is calculated. Never require a preliminary left click.
A command about a tooth must act on the tooth under the pointer, not a tooth
selected earlier elsewhere in the list.

- Hit-test on mouse down, not the later click or menu-item event.
- Synchronize selected item and current/focused item. For row-oriented grids,
  select the row, not just its individual cell.
- Preserve an existing multi-selection only when the clicked item belongs to
  it and commands explicitly operate on that selection. Otherwise replace it.
- Empty space, column headers, group headers, and placeholder rows must not
  leave stale item commands available. Clear item context or cancel the
  item-specific menu; global commands may remain available.
- Keyboard context-menu invocation (Apps key or Shift+F10) uses the current
  selection, not the mouse location. Do not re-hit-test in menu Opening.
- Recompute command availability after selecting. Async selection loading must
  not let commands act on a previous selection while the new one loads.
- Test right-click on another item, selected multi-selection, empty space,
  group/header rows, and keyboard invocation. Confirm actual command targets.

## Remember UI layout per lead screen

The **lead screen** is the monitor with the largest intersection area with the
application's main window at serialization/restoration time. Use the actual
on-screen main-window bounds, including while maximized, not a modal dialog,
active floating document, or the main window's normal RestoreBounds. Resolve
an owned window through its owner chain to the main application window.
Use a deterministic tie-breaker and nearest/main-screen fallback if there is
no intersection. Do not make the main window's startup position depend on an
as-yet-unrestored lead-screen profile.

### With WARP Toolkit

Use the toolkit's UI-settings and placement services and their default
lead-screen profiles. Do not add a competing application-level serializer.
Check the installed service API before wiring it. Ensure modal dialogs,
floating documents, ListView Details columns and DataGridView columns all use
that shared persistence path.

### Without WARP Toolkit

Implement a small, documented application-accessible service in a separate
class file under **ErgonomicUiSupport**. Keep the code concise; reuse the app's
existing settings store and error-reporting infrastructure rather than adding
a framework. Document its lifecycle, profile identity, legacy migration,
save/restore calls, and column identifiers with a short usage example.

Persist a collection of profiles per stable window/control key, indexed by
lead-monitor identity. Each window profile contains its normal rectangle,
saved monitor working area, DPI, and non-minimized window state. Each column
profile contains widths keyed by stable column name, not display order.

- Save normal Bounds, or RestoreBounds while minimized/maximized; separately
  determine the lead screen using the main window's actual display bounds.
- Preserve old single-value settings as migration input; do not discard them
  or overwrite profiles for other monitors when saving one profile.
- Convert DPI only once. Clamp restored bounds to a connected working area so
  the title bar and usable content remain reachable after monitor changes.
- If column widths have no current-lead profile but another profile exists,
  restore that profile and **immediately persist a copy** for the current lead
  screen. Subsequent edits must not mutate the source monitor's profile.
- Restore column widths after columns exist; account for fill/auto-size modes,
  minimum widths, newly added/removed columns, and display-order changes.
- Keep transient minimized state out of startup settings. Avoid saving an
  uninitialized layout or autoscale intermediate bounds over a valid profile.
- Test monitor choice with synthetic rectangles, independent profiles, legacy
  input, negative monitor coordinates, missing monitors, differing DPI, and
  immediate persistence of copied column-width profiles.

## Settings and document tooling

Use one Designer-compatible UserControl per options tab, with a declarative
Designer file. Prefer content-sized rows, aligned captions, sensible numeric
widths, auto-sized buttons, and consistent spacing. Constrain large dialogs to
the available working area and keep clipped content scrollable and keyboard
reachable. Modal actions are always visible in a non-scrolling sibling footer,
not merely reachable by scrolling. Measure content demand independently of the
viewport, including minimum working areas for lists/editors and externally
measured up/down minima. Follow the dedicated DPI/layout skill, not fixed
screenshot pixels or Form.AutoSize around a docked child.

When internal and external edit/diff tooling coexist, make the mode explicit.
Enable external paths only in external mode; a missing editor or diff path
falls back to the respective internal tool. If neither path is configured,
normalize to internal mode without an unnecessary warning. Keep new visual
effects on by default with discoverable persisted opt-outs, and apply options
to current as well as future document surfaces.
