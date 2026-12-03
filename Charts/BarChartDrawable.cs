using Microsoft.Maui.Graphics;

namespace AppTimeTracker_Chronos_.Charts;

/// <summary>Один столбец графика: подпись под осью и значение.</summary>
public sealed record ChartBar(string Label, long Milliseconds);

/// <summary>
/// Столбчатый график по дням или часам. Рисуется на GraphicsView одним проходом,
/// поэтому обновление не порождает мерцания, как при пересоздании вёрстки.
/// </summary>
public sealed class BarChartDrawable : IDrawable
{
    private const float LabelHeight = 18f;
    private const float BarCornerRadius = 3f;

    private static readonly Color SelectedColor = Color.FromArgb("#512BD4");
    private static readonly Color IdleColor = SelectedColor.WithAlpha(0.35f);
    private static readonly Color AxisColor = Color.FromArgb("#C8C8C8");
    private static readonly Color LabelColor = Color.FromArgb("#919191");

    public IReadOnlyList<ChartBar> Bars { get; set; } = [];

    public int SelectedIndex { get; set; } = -1;

    /// <summary>Ширина, использованная в последней отрисовке: нужна для попадания по тапу до первого layout.</summary>
    public float DrawnWidth { get; private set; }

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        DrawnWidth = dirtyRect.Width;

        var plotTop = dirtyRect.Top;
        var plotBottom = dirtyRect.Bottom - LabelHeight;
        var plotHeight = plotBottom - plotTop;
        if (plotHeight <= 0 || dirtyRect.Width <= 0)
        {
            return;
        }

        canvas.StrokeColor = AxisColor;
        canvas.StrokeSize = 1;
        canvas.DrawLine(dirtyRect.Left, plotBottom, dirtyRect.Right, plotBottom);

        if (Bars.Count == 0)
        {
            return;
        }

        var max = 0L;
        foreach (var bar in Bars)
        {
            if (bar.Milliseconds > max)
            {
                max = bar.Milliseconds;
            }
        }

        var slot = dirtyRect.Width / Bars.Count;
        var gap = Math.Min(4f, slot * 0.3f);
        var barWidth = Math.Max(1f, slot - gap);
        var labelStep = Bars.Count > 10 ? Math.Max(1, (int)Math.Ceiling(Bars.Count / 6.0)) : 1;

        canvas.FontColor = LabelColor;
        canvas.FontSize = 10;

        for (var i = 0; i < Bars.Count; i++)
        {
            var ratio = max > 0 ? (float)((double)Bars[i].Milliseconds / max) : 0f;
            var height = plotHeight * ratio;
            var x = dirtyRect.Left + (i * slot) + (gap / 2f);

            canvas.FillColor = i == SelectedIndex ? SelectedColor : IdleColor;
            if (height >= 1f)
            {
                canvas.FillRoundedRectangle(x, plotBottom - height, barWidth, height, BarCornerRadius);
            }
            else
            {
                canvas.FillRectangle(x, plotBottom - 1f, barWidth, 1f);
            }

            if (i % labelStep == 0 || i == SelectedIndex)
            {
                canvas.DrawString(
                    Bars[i].Label,
                    x,
                    plotBottom + 2f,
                    barWidth,
                    LabelHeight - 2f,
                    HorizontalAlignment.Center,
                    VerticalAlignment.Top);
            }
        }
    }

    /// <summary>Возвращает индекс столбца под указанной координатой X или -1.</summary>
    public int HitTest(float x, float width)
    {
        if (Bars.Count == 0 || width <= 0)
        {
            return -1;
        }

        var slot = width / Bars.Count;
        var index = (int)(x / slot);
        return Math.Clamp(index, 0, Bars.Count - 1);
    }
}
