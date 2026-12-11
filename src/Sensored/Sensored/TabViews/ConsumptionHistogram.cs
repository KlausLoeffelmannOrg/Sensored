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
internal sealed class ConsumptionHistogram : Control
{
    private static readonly Color s_fuelColor = Color.FromArgb(70, 140, 220);
    private static readonly Color s_batteryDriveColor = Color.FromArgb(60, 180, 90);
    private static readonly Color s_sportinessColor = Color.FromArgb(235, 120, 40);
    private static readonly Color s_batteryColor = Color.Gold;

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

    /// <inheritdoc/>
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        int lineHeight = Font.Height;
        Rectangle plot = Rectangle.FromLTRB(
            ClientRectangle.Left + lineHeight * 3,
            ClientRectangle.Top + lineHeight * 2,
            ClientRectangle.Right - lineHeight * 3,
            ClientRectangle.Bottom - lineHeight * 2);
        using SolidBrush text = new(ForeColor);
        using Pen axis = new(Color.FromArgb(128, ForeColor));
        if (plot.Width < 20 || plot.Height < 20)
        {
            return;
        }

        string volumeSymbol = FuelUnits.VolumeSymbol(_unit);
        graphics.DrawString(
            string.Create(CultureInfo.CurrentCulture, $"Fuel per {_blockMinutes} min ({volumeSymbol})"),
            Font,
            text,
            ClientRectangle.Left + 2,
            ClientRectangle.Top + 2);
        DrawLegend(graphics, text, plot.Right, ClientRectangle.Top + 2);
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

    private void DrawLegend(Graphics graphics, Brush text, int right, int top)
    {
        (string Caption, Color Color)[] entries =
        [
            ("Fuel", s_fuelColor),
            ("Battery drive", s_batteryDriveColor),
            ("Sportiness", s_sportinessColor),
            ("Battery", s_batteryColor)
        ];
        float x = right;
        for (int index = entries.Length - 1; index >= 0; index--)
        {
            SizeF size = graphics.MeasureString(entries[index].Caption, Font);
            x -= size.Width;
            graphics.DrawString(entries[index].Caption, Font, text, x, top);
            using SolidBrush swatch = new(entries[index].Color);
            x -= Font.Height;
            graphics.FillRectangle(swatch, x, top + Font.Height / 4f, Font.Height * 0.7f, Font.Height / 2f);
            x -= Font.Height / 2f;
        }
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
