using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace DriverApp;

// =====================================================================
//  СПИДОМЕТР ЛОКОМОТИВА  [ДОБАВЛЕНО 02.12.2026]
//  Только показывает скорость (на движение не влияет): её считает панель машиниста (DriverPanel.TickSpeed) —
//  едет локомотив или стоит, с разгоном и торможением. Шкала 0…Max км/ч дугой, стрелка, крупное число, подпись
//  (куда едет). Размер — любой: всё рисуется от размера элемента (в кабине на втором мониторе — крупно).
// =====================================================================

public class SpeedGauge : Control
{
    float speed;
    string caption = "";
    public float Max = 80;   // [ИЗМЕНЕНО 03.12.2026, шестая правка] меняет панель: маневровый 80, поездной 120 (MaxOf)

    public SpeedGauge()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Size = new Size(262, 118);
        Margin = new Padding(3, 6, 3, 4);
    }

    /// <summary>Показать скорость и подпись; перерисовка — только если что-то поменялось.</summary>
    public void SetSpeed(float kmh, string text)
    {
        kmh = Math.Clamp(kmh, 0, Max);
        if (Math.Abs(kmh - speed) < 0.05f && text == caption) return;
        speed = kmh;
        caption = text;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.Clear(Color.FromArgb(34, 38, 46));
        float w = Width, h = Height;
        float r = Math.Min(w * 0.40f, h * 0.80f);
        var c = new PointF(w / 2, h * 0.90f);
        PointF At(float v, float rr)
        {
            double a = Math.PI * (1 + v / Max);
            return new PointF(c.X + rr * (float)Math.Cos(a), c.Y + rr * (float)Math.Sin(a));
        }

        using (var arc = new Pen(Color.FromArgb(85, 95, 110), Math.Max(2f, r * 0.06f)))
            g.DrawArc(arc, c.X - r, c.Y - r, 2 * r, 2 * r, 180, 180);
        using (var done = new Pen(Color.FromArgb(255, 170, 0), Math.Max(2f, r * 0.06f)))
            if (speed > 0.2f) g.DrawArc(done, c.X - r, c.Y - r, 2 * r, 2 * r, 180, 180 * speed / Max);

        using var tick = new Pen(Color.FromArgb(200, 205, 215), Math.Max(1f, r * 0.02f));
        using var small = new Font("Segoe UI", Math.Max(6f, r * 0.11f), FontStyle.Regular, GraphicsUnit.Pixel);
        using var light = new SolidBrush(Color.FromArgb(200, 205, 215));
        for (int v = 0; v <= Max; v += 10)
        {
            g.DrawLine(tick, At(v, r * 0.86f), At(v, r * 1.0f));
            if (v % 20 != 0) continue;
            var p = At(v, r * 0.70f);
            var s = v.ToString();
            var sz = g.MeasureString(s, small);
            g.DrawString(s, small, light, p.X - sz.Width / 2, p.Y - sz.Height / 2);
        }

        using (var needle = new Pen(Color.FromArgb(235, 80, 60), Math.Max(2f, r * 0.04f)) { EndCap = LineCap.Round, StartCap = LineCap.Round })
            g.DrawLine(needle, c, At(speed, r * 0.92f));
        float hub = Math.Max(3f, r * 0.06f);
        using (var hb = new SolidBrush(Color.FromArgb(235, 80, 60))) g.FillEllipse(hb, c.X - hub, c.Y - hub, 2 * hub, 2 * hub);

        using var big = new Font("Segoe UI", Math.Max(9f, r * 0.30f), FontStyle.Bold, GraphicsUnit.Pixel);
        var num = $"{speed:0}";
        var nsz = g.MeasureString(num, big);
        // число — ниже отметок шкалы (не наезжает на «40»), «км/ч» — справа от него
        float ny = c.Y - r * 0.36f - nsz.Height / 2;
        g.DrawString(num, big, Brushes.White, c.X - nsz.Width / 2, ny);
        var unit = StationApp.Core.L.T("км/ч");
        var usz = g.MeasureString(unit, small);
        g.DrawString(unit, small, light, c.X + nsz.Width / 2 - usz.Width * 0.15f, ny + nsz.Height - usz.Height * 1.35f);

        if (caption.Length > 0)
        {
            using var cf = new Font("Segoe UI", Math.Max(7f, h * 0.11f), FontStyle.Bold, GraphicsUnit.Pixel);
            g.DrawString(caption, cf, Brushes.White, 6, 4);
        }
    }
}
