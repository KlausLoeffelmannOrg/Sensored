using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Globalization;
using WarpToolkit.WinForms.DirectX.Gauges;

namespace Sensored.TabViews;

/// <summary>
///  Draws fuel used per block as bars, with sportiness and battery level as 0–100 % lines.
/// </summary>
/// <remarks>
///  Bars estimated from the fuel level are hatched; blocks with battery-only driving are green.
/// </remarks>
[ToolboxItem(true)]
public sealed class ConsumptionHistogram : Control
{
    private static readonly Color s_fuelColor = Color.FromArgb(70, 140, 220);
    private static readonly Color s_batteryDriveColor = Color.FromArgb(60, 180, 90);
    private static readonly Color s_sportinessColor = Color.FromArgb(235, 120, 40);
    private static readonly Color s_batteryColor = Color.Gold;

    private static readonly (string Caption, Color Color)[] s_legend =
    [
        ("Fuel", s_fuelColor),
        ("Battery drive", s_batteryDriveColor),
        ("Sportiness", s_sportinessColor),
        ("Battery", s_batteryColor)
    ];

    private IReadOnlyList<ConsumptionBlock> _blocks = [];
    private D2DFuelUnit _unit = D2DFuelUnit.Liters;
    private int _blockMinutes = 5;

    /// <summary>
    ///  Creates an empty histogram.
    /// </summary>
    public ConsumptionHistogram()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.UserPaint,
            true);
        AccessibleRole = AccessibleRole.Chart;
    }

    /// <summary>
    ///  Gets the number of blocks currently shown.
    /// </summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int BlockCount
        => _blocks.Count;

    /// <summary>
    ///  Replaces the displayed blocks.
    /// </summary>
    internal void SetBlocks(IReadOnlyList<ConsumptionBlock> blocks, D2DFuelUnit unit, int blockMinutes)
    {
        ArgumentNullException.ThrowIfNull(blocks);

        _blocks = blocks;
        _unit = unit;
        _blockMinutes = blockMinutes;
        AccessibleDescription = string.Create(
            CultureInfo.CurrentCulture,
            $"{blocks.Count} blocks of {blockMinutes} minutes; fuel used per block in {FuelUnits.VolumeSymbol(unit)}.");
        Invalidate();
    }

    /// <summary>
    ///  Reports the smallest size that keeps the axes, legend and bars readable; a chart has no
    ///  intrinsic size and stretches to whatever its host gives it.
    /// </summary>
    public override Size GetPreferredSize(Size proposedSize)
        => new(Font.Height * 12, Font.Height * 8);

    /// <inheritdoc/>
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        int lineHeight = Font.Height;
        string volumeSymbol = FuelUnits.VolumeSymbol(_unit);
        string title = string.Create(CultureInfo.CurrentCulture, $"Fuel per {_blockMinutes} min ({volumeSymbol})");
        float titleWidth = graphics.MeasureString(title, Font).Width;
        int contentWidth = Math.Max(1, ClientRectangle.Width - 4);
        float legendWidth = MeasureLegend(graphics);
        bool legendBesideTitle = titleWidth + lineHeight + legendWidth <= contentWidth;
        List<(int Index, PointF Location)> legend = LayoutLegend(
            graphics,
            left: legendBesideTitle
                ? ClientRectangle.Right - 2 - legendWidth
                : ClientRectangle.Left + 2,
            top: legendBesideTitle
                ? ClientRectangle.Top + 2
                : ClientRectangle.Top + 2 + lineHeight,
            right: ClientRectangle.Right - 2);
        int legendBottom = legend.Count == 0
            ? ClientRectangle.Top + 2 + lineHeight
            : (int)legend.Max(entry => entry.Location.Y) + lineHeight;
        Rectangle plot = Rectangle.FromLTRB(
            ClientRectangle.Left + lineHeight * 3,
            Math.Max(legendBottom, ClientRectangle.Top + 2 + lineHeight) + lineHeight,
            ClientRectangle.Right - lineHeight * 3,
            ClientRectangle.Bottom - lineHeight * 2);
        using SolidBrush text = new(ForeColor);
        using Pen axis = new(Color.FromArgb(128, ForeColor));
        if (plot.Width < 20 || plot.Height < 20)
        {
            return;
        }

        graphics.DrawString(
            title,
            Font,
            text,
            ClientRectangle.Left + 2,
            ClientRectangle.Top + 2);
        DrawLegend(graphics, text, legend);
        graphics.DrawRectangle(axis, plot);

        if (_blocks.Count == 0)
        {
            using StringFormat centered = new()
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center
            };
            graphics.DrawString("Waiting for OBD2 data…", Font, text, plot, centered);

            return;
        }

        double maximumVolume = Math.Max(
            0.1d,
            _blocks
                .Select(block => FuelUnits.FromLiters(block.Liters, _unit))
                .Where(double.IsFinite)
                .DefaultIfEmpty(0d)
                .Max());
        maximumVolume = NiceCeiling(maximumVolume);
        graphics.DrawString(FuelUnits.Format(maximumVolume), Font, text, ClientRectangle.Left + 2, plot.Top - lineHeight / 2f);
        graphics.DrawString("0", Font, text, ClientRectangle.Left + 2, plot.Bottom - lineHeight / 2f);
        graphics.DrawString("100%", Font, text, plot.Right + 2, plot.Top - lineHeight / 2f);
        graphics.DrawString("0%", Font, text, plot.Right + 2, plot.Bottom - lineHeight / 2f);

        float slot = plot.Width / (float)_blocks.Count;
        float barWidth = Math.Max(1f, slot * 0.7f);
        List<PointF> sportiness = [];
        List<PointF> battery = [];
        using SolidBrush fuel = new(s_fuelColor);
        using SolidBrush batteryDrive = new(s_batteryDriveColor);
        using HatchBrush estimated = new(HatchStyle.WideUpwardDiagonal, s_fuelColor, Color.FromArgb(40, s_fuelColor));
        for (int index = 0; index < _blocks.Count; index++)
        {
            ConsumptionBlock block = _blocks[index];
            float center = plot.Left + slot * (index + 0.5f);
            double volume = FuelUnits.FromLiters(block.Liters, _unit);
            if (double.IsFinite(volume))
            {
                float height = (float)(plot.Height * Math.Clamp(volume / maximumVolume, 0d, 1d));
                RectangleF bar = new(center - barWidth / 2f, plot.Bottom - height, barWidth, height);
                Brush brush = block.Source == ConsumptionSource.FuelLevel
                    ? estimated
                    : fuel;
                graphics.FillRectangle(brush, bar);
            }

            if (block.PureBatteryTime > TimeSpan.Zero)
            {
                float share = (float)Math.Clamp(block.PureBatteryTime / Max(block.Duration, block.PureBatteryTime), 0d, 1d);
                graphics.FillRectangle(
                    batteryDrive,
                    center - barWidth / 2f,
                    plot.Bottom - 4f,
                    barWidth * share,
                    4f);
            }

            if (double.IsFinite(block.SportinessPercent))
            {
                sportiness.Add(new(center, PercentY(plot, block.SportinessPercent)));
            }

            if (double.IsFinite(block.BatteryEndPercent))
            {
                battery.Add(new(center, PercentY(plot, block.BatteryEndPercent)));
            }
        }

        DrawSeries(graphics, battery, s_batteryColor);
        DrawSeries(graphics, sportiness, s_sportinessColor);
    }

    private void DrawLegend(Graphics graphics, Brush text, List<(int Index, PointF Location)> legend)
    {
        foreach ((int index, PointF location) in legend)
        {
            using SolidBrush swatch = new(s_legend[index].Color);
            graphics.FillRectangle(
                swatch,
                location.X,
                location.Y + Font.Height / 4f,
                Font.Height * 0.7f,
                Font.Height / 2f);
            graphics.DrawString(s_legend[index].Caption, Font, text, location.X + Font.Height, location.Y);
        }
    }

    /// <summary>
    ///  Flows the legend entries from <paramref name="left"/>, wrapping to a new row when an entry
    ///  would cross <paramref name="right"/>.
    /// </summary>
    private List<(int Index, PointF Location)> LayoutLegend(Graphics graphics, float left, float top, float right)
    {
        List<(int Index, PointF Location)> layout = [];
        float x = left;
        float y = top;
        for (int index = 0; index < s_legend.Length; index++)
        {
            float width = MeasureLegendEntry(graphics, index);
            if (x > left && x + width - Font.Height / 2f > right)
            {
                x = left;
                y += Font.Height;
            }

            layout.Add((index, new PointF(x, y)));
            x += width;
        }

        return layout;
    }

    private float MeasureLegendEntry(Graphics graphics, int index)
        => Font.Height + graphics.MeasureString(s_legend[index].Caption, Font).Width + Font.Height / 2f;

    private float MeasureLegend(Graphics graphics)
    {
        float width = 0f;
        for (int index = 0; index < s_legend.Length; index++)
        {
            width += MeasureLegendEntry(graphics, index);
        }

        return width - Font.Height / 2f;
    }

    private static void DrawSeries(Graphics graphics, List<PointF> points, Color color)
    {
        if (points.Count == 0)
        {
            return;
        }

        using Pen pen = new(color, 2f);
        using SolidBrush dot = new(color);
        if (points.Count > 1)
        {
            graphics.DrawLines(pen, points.ToArray());
        }

        foreach (PointF point in points)
        {
            graphics.FillEllipse(dot, point.X - 3f, point.Y - 3f, 6f, 6f);
        }
    }

    private static float PercentY(Rectangle plot, double percent)
        => plot.Bottom - (float)(plot.Height * Math.Clamp(percent, 0d, 100d) / 100d);

    private static TimeSpan Max(TimeSpan first, TimeSpan second)
        => first > second
            ? first
            : second;

    private static double NiceCeiling(double value)
    {
        double magnitude = Math.Pow(10d, Math.Floor(Math.Log10(value)));
        double normalized = value / magnitude;
        double nice = normalized <= 1d
            ? 1d
            : normalized <= 2d
                ? 2d
                : normalized <= 5d
                    ? 5d
                    : 10d;

        return nice * magnitude;
    }
}
