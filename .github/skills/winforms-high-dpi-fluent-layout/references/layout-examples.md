# Declarative adaptive layouts

## Canonical modal footer

Use the same shell for initially content-sized and resizable modals. The Form
does not autosize or scroll. Only the content viewport scrolls. A fixed footer
contributes its preferred width, height, padding and right inset to measurement.
The Percent row below is the viewport, not an empty spring.

```csharp
// InputDialog.cs
public partial class InputDialog : Form
{
    public InputDialog()
    {
        InitializeComponent();
        Sensored.UiSupport.DialogLayout.Attach(
            this, _content, _footer, sizeToContent: true);
    }

    public InputDialog(string prompt) : this()
    {
        _prompt.Text = prompt;
    }

    public string InputValue => _input.Text;
}
```

```csharp
// InputDialog.Designer.cs
#nullable disable
partial class InputDialog
{
    private System.ComponentModel.IContainer components;

    private void InitializeComponent()
    {
        _root = new TableLayoutPanel();
        _viewport = new Panel();
        _content = new TableLayoutPanel();
        _prompt = new Label();
        _input = new TextBox();
        _footer = new TableLayoutPanel();
        _buttons = new TableLayoutPanel();
        _ok = new Button();
        _cancel = new Button();
        SuspendLayout();
        _root.SuspendLayout();
        _viewport.SuspendLayout();
        _content.SuspendLayout();
        _footer.SuspendLayout();
        _buttons.SuspendLayout();
        _root.ColumnCount = 1;
        _root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        _root.RowCount = 2;
        _root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        _root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _root.Dock = DockStyle.Fill;
        _root.Controls.Add(_viewport, 0, 0);
        _root.Controls.Add(_footer, 0, 1);
        _viewport.Dock = DockStyle.Fill;
        _viewport.AutoScroll = true;
        _content.Padding = new Padding(12);
        _viewport.Controls.Add(_content);
        _content.AutoSize = true;
        _content.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _content.Dock = DockStyle.Top;
        _content.ColumnCount = 1;
        _content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        _content.RowCount = 2;
        _content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _content.Controls.Add(_prompt, 0, 0);
        _content.Controls.Add(_input, 0, 1);
        _prompt.AutoSize = true;
        _prompt.Dock = DockStyle.Fill;
        _prompt.Margin = new Padding(3, 3, 3, 12);
        _prompt.Text = "Enter the name to use\nfor this recording:";
        _input.Dock = DockStyle.Fill;
        _input.AccessibleName = "Recording name";
        _input.TabIndex = 0;
        _footer.AutoSize = true;
        _footer.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _footer.Dock = DockStyle.Fill;
        _footer.Padding = new Padding(12);
        _footer.ColumnCount = 2;
        _footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        _footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _footer.RowCount = 1;
        _footer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _footer.Controls.Add(_buttons, 1, 0);
        _buttons.AutoSize = true;
        _buttons.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _buttons.Dock = DockStyle.Fill;
        _buttons.ColumnCount = 2;
        _buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        _buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        _buttons.RowCount = 1;
        _buttons.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _buttons.Controls.Add(_ok, 0, 0);
        _buttons.Controls.Add(_cancel, 1, 0);
        _ok.AutoSize = true;
        _ok.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _ok.Dock = DockStyle.Fill;
        _ok.Padding = new Padding(12, 4, 12, 4);
        _ok.Text = "OK";
        _ok.DialogResult = DialogResult.OK;
        _ok.TabIndex = 0;
        _cancel.AutoSize = true;
        _cancel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _cancel.Dock = DockStyle.Fill;
        _cancel.Padding = new Padding(12, 4, 12, 4);
        _cancel.Text = "Cancel";
        _cancel.DialogResult = DialogResult.Cancel;
        _cancel.TabIndex = 1;
        AcceptButton = _ok;
        CancelButton = _cancel;
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        AutoScroll = false;
        AutoSize = false;
        ClientSize = new Size(420, 220);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        Controls.Add(_root);
        _buttons.ResumeLayout(false);
        _buttons.PerformLayout();
        _footer.ResumeLayout(false);
        _footer.PerformLayout();
        _content.ResumeLayout(false);
        _content.PerformLayout();
        _viewport.ResumeLayout(false);
        _root.ResumeLayout(false);
        ResumeLayout(false);
        PerformLayout();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && (components != null))
        {
            components.Dispose();
        }

        base.Dispose(disposing);
    }

    private TableLayoutPanel _root;
    private Panel _viewport;
    private TableLayoutPanel _content;
    private Label _prompt;
    private TextBox _input;
    private TableLayoutPanel _footer;
    private TableLayoutPanel _buttons;
    private Button _ok;
    private Button _cancel;
}
```

This repository's helper is not a framework API. In another app reuse an
equivalent existing service or implement the measurement contract described in
[layout-rules.md](layout-rules.md). Static composition must stay in the Designer.

## Resizable viewport

A working view can occupy a Percent row and stretch with all-side anchors.
Declare its minimum useful client area first: rows/columns for a list or tree,
several lines for a multiline editor, or a domain-specific document canvas.
With no demand, a passively stretched view can collapse when measured.

Do not put the footer into that inner layout. Its AutoSize row belongs to the
outer shell. On small screens the content scrolls while actions remain visible.
If actions cannot fit across, use a measured multi-row footer outside scrolling.

## Runtime minima

`src\Shared\DialogLayout.cs` is linked into both applications. It measures after
the app font and DPI settle, replacing previous computed minima from a captured
design baseline rather than adding to them:

- NumericUpDown: call preferred sizing but compensate for the .NET 11 regression
  with both formatted range endpoints, sign, separators, decimals, spin buttons
  and PreferredHeight. DomainUpDown uses its longest item.
- Treat native editors as leaves. UpDownBase is a ContainerControl, but its
  private text edit must not acquire an independent application minimum.
- Empty single-line text fields need a chosen text capacity; masked fields must
  also fit their mask. ComboBoxes need room for choices and drop-down chrome.
- Multiline editors, lists, trees, grids and custom document controls must request
  a minimum working area and still expand when extra room is available.
- Measure nested content tables bottom-up, independently of the constrained
  viewport. Preserve the resulting minimum inside scrolling, not on the Form.
- Put insets on the inner table and maintain AutoScrollMinSize for Dock=Fill
  working views. Confirm edge controls actually scroll fully into view.
- Measure the footer separately, include insets/margins and nonclient chrome
  exactly once, reserve other pinned rows, then clamp outer bounds to the owner's
  WorkingArea.

Repeat after font/DPI/content changes and monitor moves. Preserve valid restored
resizable bounds rather than overriding user sizing. Test actual geometry and
client readability at 10/18/24/36 pt, all options pages, small viewports and after
scrolling. Checking AutoScroll or AutoSize properties alone is not validation.
