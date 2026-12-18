---
name: warp-fluent-tab-control
description: Use this skill when adding, sizing, or scoping tabbed UI around WARP's FluentTabControl, including the one-UserControl-per-tab pattern and scrolling rules.
metadata:
  source: "WARP src\\WarpToolkit.WinForms\\Containers\\FluentTabControl"
  versions: "../warp-api-decision-guide/references/versions.md"
---

# WARP FluentTabControl

## Designer invariant (applies to every WARP surface)

- The host Form and every tab view are Designer pairs: `partial` + `.Designer.*`,
  parameterless ctor owning `InitializeComponent()`, DI ctor `(IServiceProvider) : this()`.
- `InitializeComponent` places the `FluentTabControl` (Dock/Size/Anchor) and may
  instantiate tab UserControls as fields; `AddTab(...)` and service resolution
  happen in `OnLoad`, guarded for a null provider.
- Decide tab views (which UserControls, their static controls) *before* choosing
  this host — see `warp-api-decision-guide` Workflow 0.
- Tab views are `AutoScaleMode.Inherit` with no own `Font` or `AutoScaleMode.Dpi`;
  the host Form is the sole scaling root (`AutoScaleMode.Font`). An explicit Font
  on a tab view is a missed scale: the Form skips it during font auto-scale and
  the view's own `OnFontChanged` never runs.
- For sizing and overflow, follow [modal sizing](references/modal-sizing.md).
  Designer `Size` is an editing canvas, not a runtime viewport minimum.

`FluentTabControl` (namespace `WarpToolkit.WinForms.Containers`, package
`WarpToolkit.WinForms`) is WARP's modern,
dark-mode-aware tab control. Its API is intentionally small — but the
**right way to use it** is not derivable from the API alone, because the
control delegates layout, sizing and scrolling to whatever you put inside.


## API at a glance

`FluentTabControl : Panel` and exposes:

| Member | Signature / shape |
|--------|------------------|
| `AddTab` | `void AddTab(string tabPageTitle, ContainerControl tabContent)`; overload `(string, ContainerControl, ISymbol symbol)` |
| `CurrentTabIndex` | `int { get; set; }` |
| `CurrentTab` | `Control? { get; }` |
| `Tabs` | `IEnumerable<Panel>` (the page hosts) |
| `TabChanged` | `event EventHandler<TabChangeEventArgs>?` (`Details`, `TabIndex`, `OptionText`) |
| `OnFontChanged` | tab-header font tracks `Font + 1pt` |

Critical detail: `AddTab` takes a **`ContainerControl`**, not a `Control`.
The intended container is a **`UserControl`** — one per tab page.

```csharp
_fluentTab.AddTab("Chat",     _chatView);          // _chatView : UserControl
_fluentTab.AddTab("Settings", _settingsView);      // _settingsView : UserControl
_fluentTab.AddTab("Diagnostics", _diagnosticsView);
```

Internally `AddTab` wraps the supplied content in a `Panel` page,
`Dock = Fill`s the content, and adds a tool-strip menu item per tab.
There is no `TabPage` class — the page is just a panel.

## Mandatory pattern: one UserControl per tab page

A `FluentTabControl` is **not** like the classic `TabControl` where you
parent every child control directly to a TabPage. Designer-friendly use
requires each tab to be encapsulated as its own `UserControl`:

| Reason | Why it matters |
|--------|---------------|
| Designer compatibility | The Designer can open one UserControl at a time, with its own `InitializeComponent`. Cramming all tabs into the host form bloats `InitializeComponent` past Designer-parseable limits and makes layout tweaks per tab miserable. |
| Natural size signalling | Measure the parented UserControl after font and layout settle; the host can aggregate the largest required width and height. |
| DI / lifetime | UserControls can be obtained from DI (`serviceProvider.GetRequiredService<MyTabView>()`) which is the same path used by every other WARP service component. |
| Scoping | Each tab gets its own `ISupportInitialize` cycle, its own designer file, its own events and its own ViewModel. |

> **Rule:** Every visual tab corresponds to **exactly one `UserControl`
> type** in the project. Do not parent loose controls directly to a
> `FluentTabControl` page.

### Skeleton for a new tab

```csharp
// SettingsView.cs (regular code, modern C# allowed)
public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
    }

    // Optional DI ctor — same façade pattern used by Form. See the
    // warp-winforms-application-builder skill for details.
    public SettingsView(IServiceProvider serviceProvider) : this()
    {
        // store, but do NOT use services in the constructor.
        _serviceProvider = serviceProvider;
    }
}
```

```csharp
// SettingsView.Designer.cs (Designer rules — flat InitializeComponent,
// backing fields, no helpers, no lambdas, no NRT annotations).
// This is the editing canvas, not the preferred runtime size.
this.Size = new Size(720, 480);
```

## Sizing the host: derive, but cap
Modal dialogs: follow [modal sizing and font changes](references/modal-sizing.md).
Main windows: use the [first-run and restore policy](../winforms-high-dpi-fluent-layout/references/window-state.md#first-run-geometry).
An embedded host takes its available viewport from the parent layout.

## Adding tabs at runtime

When code paths add tabs after construction (typical: opening a code-block
viewer in Chatty), the same rule applies — instantiate a UserControl, then
add it. Get the UserControl from DI if it needs services:

```csharp
// Inside a Form that already has _serviceProvider set:
var view = _serviceProvider.GetRequiredService<RoslynDocumentView>();
view.LoadDocument(codeBlockInfo);

_mainTabControl.AddTab(
    tabPageTitle: codeBlockInfo.Filename ?? "Untitled",
    tabContent: view);

```

For ad-hoc constructions (no DI), use a parameterless constructor:

```csharp
var view = new RoslynDocumentView(codeBlockInfo);
_mainTabControl.AddTab(codeBlockInfo.Filename, view);
```

## Designer-vs-runtime split (recap)

`InitializeComponent` (Designer file) only:

- Instantiates the `FluentTabControl` field.
- Sets `Dock`, `Size`, `Anchor`, `Margin`, etc. on the control.
- Adds the control to the form's `Controls` collection.

**Never** call `AddTab` from `InitializeComponent`. `AddTab` adds runtime
state (selected tab, event handlers, child UserControls) that the
Designer parser cannot round-trip. Call `AddTab` from `OnLoad` or a
regular constructor body **after** `InitializeComponent` has returned.

## Anti-patterns

- **Do not** parent controls directly to a tab page's `Panel`. Wrap them
  in a `UserControl` first.
- **Do not** call `AddTab` inside `InitializeComponent`.
- **Do not** size the host form by adding fixed pixel constants — derive
  from the tab UserControls' sizes (with caps applied).
- **Do not** rely on a fill-only child to report overflow. Give the page
  measurable content and a separate scroll viewport.
- **Do not** set the FluentTabControl's `AutoScroll` itself to `true` —
  scrolling belongs at the UserControl level, not at the tab strip level.
- **Do not** assume the user's monitor is 1080p+. Always apply the screen
  cap before applying `ClientSize`.

## Where to look next

- Modern controls around the tab — `warp-messaging` (FluentMessageBox),
  `warp-wizard`, `warp-input-controls` (FilePathPicker, BindableComboBox),
  `warp-containers-layout`.
- Wiring a UserControl into DI so it can receive ViewModels / services —
  `warp-winforms-application-builder`.
- Adding an AI chat tab — `warp-winforms-ai` (`ChatView` is a
  designer-droppable UserControl that fits this pattern out of the box).

## Final checks

1. Host Form and each tab view are Designer pairs with a parameterless ctor; `AddTab` runs in `OnLoad`.
2. Screen caps are runtime clamps; the Designer `ClientSize`/`Size` is not a content floor.
3. Scrolling is owned by the tab UserControl, not the strip.
