using System.Drawing.Drawing2D;

namespace DriverApp;

// =====================================================================
//  ЛОКОМОТИВНЫЙ СВЕТОФОР  [ДОБАВЛЕНО 03.12.2026]
//  Пятизначный, вертикальный, огни сверху вниз: зелёный, жёлтый, красный с жёлтым, красный, белый
//  (Инструкция по сигнализации, п. 2.24). Какой огонь горит, решает станция (Core/Driver.cs, поле als списка
//  локомотивов): g — зелёный, y — жёлтый, ry — красный с жёлтым, r — красный, w — белый; пусто — выключен
//  (локомотив не выбран, нет связи). Размер любой: всё рисуется от размера элемента.
//  [ИЗМЕНЕНО 03.12.2026, шестая правка] Вместо «светофора АЛС» — блок индикации КЛУБ-У (комплексное локомотивное
//  устройство безопасности унифицированное: АЛСН / АЛС-ЕН и скоростемер; на локомотивах АО «НК «ҚТЖ»): сверху на
//  корпусе — надпись «КЛУБ-У», под ней — те же пять огней локомотивной сигнализации.
// =====================================================================

public class AlsLight : Control
{
    static readonly string[] Order = { "g", "y", "ry", "r", "w" };
    static readonly Color Green = Color.FromArgb(40, 210, 90), Yellow = Color.FromArgb(255, 196, 0),
                          Red = Color.FromArgb(235, 45, 35), White = Color.FromArgb(245, 245, 240);
    string code = "";

    public AlsLight()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Size = new Size(40, 156);   // [ИЗМЕНЕНО 03.12.2026, шестая правка] было 34 × 140 — место под «КЛУБ-У»
        Margin = new Padding(3, 4, 6, 4);
    }

    /// <summary>Огонь: g, y, ry, r, w; пусто — выключен.</summary>
    public string Code
    {
        get => code;
        set { value ??= ""; if (value == code) return; code = value; Invalidate(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float w = Width - 1, h = Height - 1;
        float rad = Math.Min(w * 0.35f, 14f);
        using (var body = Rounded(new RectangleF(0, 0, w, h), rad))
        {
            using var fill = new SolidBrush(Color.FromArgb(28, 30, 34));
            g.FillPath(fill, body);
            using var edge = new Pen(Color.FromArgb(90, 95, 105), Math.Max(1f, w * 0.04f));
            g.DrawPath(edge, body);
        }
        // [ДОБАВЛЕНО 03.12.2026, шестая правка] надпись блока «КЛУБ-У» — сверху на корпусе
        float head = h * 0.10f;
        using (var tf = new Font("Segoe UI", Math.Max(6f, Math.Min(head * 0.55f, w * 0.20f)), FontStyle.Bold, GraphicsUnit.Pixel))
        using (var tb = new SolidBrush(Color.FromArgb(210, 215, 225)))
        {
            const string title = "КЛУБ-У";
            var ts = g.MeasureString(title, tf);
            g.DrawString(title, tf, tb, (w - ts.Width) / 2, (head - ts.Height) / 2 + h * 0.01f);
        }
        float cell = (h - head) / Order.Length;
        float d = Math.Min(w * 0.72f, cell * 0.78f);
        for (int i = 0; i < Order.Length; i++)
        {
            var c = new RectangleF((w - d) / 2, head + cell * i + (cell - d) / 2, d, d);
            bool on = Order[i] == code;
            // козырёк — тёмное кольцо вокруг линзы
            using (var ring = new SolidBrush(Color.FromArgb(12, 12, 14)))
                g.FillEllipse(ring, c.X - d * 0.08f, c.Y - d * 0.08f, d * 1.16f, d * 1.16f);
            if (Order[i] == "ry")
            {
                // красный с жёлтым: одна линза, верх — красный, низ — жёлтый
                using var top = new SolidBrush(Lens(Red, on));
                using var bottom = new SolidBrush(Lens(Yellow, on));
                g.FillPie(top, c.X, c.Y, c.Width, c.Height, 180, 180);
                g.FillPie(bottom, c.X, c.Y, c.Width, c.Height, 0, 180);
            }
            else
            {
                using var b = new SolidBrush(Lens(Order[i] switch { "g" => Green, "y" => Yellow, "r" => Red, _ => White }, on));
                g.FillEllipse(b, c);
            }
            if (on)   // блик — горит
            {
                using var hl = new SolidBrush(Color.FromArgb(120, 255, 255, 255));
                g.FillEllipse(hl, c.X + d * 0.22f, c.Y + d * 0.14f, d * 0.28f, d * 0.2f);
            }
        }
    }

    /// <summary>Горит — яркий цвет; не горит — тёмное стекло того же цвета.</summary>
    static Color Lens(Color c, bool on) => on ? c : Color.FromArgb(255, 30 + c.R / 7, 30 + c.G / 7, 32 + c.B / 7);

    static GraphicsPath Rounded(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}
