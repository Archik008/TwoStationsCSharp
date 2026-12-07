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
//  [ИЗМЕНЕНО 07.12.2026] Как светофорная ячейка БИЛ-В: огни КВАДРАТНЫЕ (было — круглые), сверху — ещё два зелёных
//  АЛС-ЕН (З2, З1), отделены от основных: «жёлтый и один зелёный» (y1) — свободны два блок-участка, «жёлтый и два
//  зелёных» (y2) — три. Сверху вниз: З2, З1 | З, Ж, КЖ, К, Б. Подписи огней — буквами сбоку на корпусе.
// =====================================================================

public class AlsLight : Control
{
    /// <summary>Огни сверху вниз (G2, G1 — зелёные АЛС-ЕН).</summary>
    static readonly string[] Order = { "G2", "G1", "g", "y", "ry", "r", "w" };
    static readonly Color Green = Color.FromArgb(40, 210, 90), Yellow = Color.FromArgb(255, 196, 0),
                          Red = Color.FromArgb(235, 45, 35), White = Color.FromArgb(245, 245, 240);
    string code = "";

    public AlsLight()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Size = new Size(44, 200);   // [ИЗМЕНЕНО 07.12.2026] 7 огней (было 40 × 156 — 5 огней)
        Margin = new Padding(3, 4, 6, 4);
    }

    /// <summary>Показание: g, y, ry, r, w; [ДОБАВЛЕНО 07.12.2026] y1 — жёлтый и зелёный, y2 — жёлтый и два
    /// зелёных; пусто — выключен.</summary>
    public string Code
    {
        get => code;
        set { value ??= ""; if (value == code) return; code = value; Invalidate(); }
    }

    /// <summary>[ДОБАВЛЕНО 07.12.2026] Горит ли огонь при показании code.</summary>
    static bool Lit(string lamp, string code) => lamp switch
    {
        "G2" => code == "y2",
        "G1" => code is "y1" or "y2",
        "y" => code is "y" or "y1" or "y2",
        _ => lamp == code,
    };

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float w = Width - 1, h = Height - 1;
        float rad = Math.Min(w * 0.22f, 10f);
        using (var body = Rounded(new RectangleF(0, 0, w, h), rad))
        {
            using var fill = new SolidBrush(Color.FromArgb(28, 30, 34));
            g.FillPath(fill, body);
            using var edge = new Pen(Color.FromArgb(90, 95, 105), Math.Max(1f, w * 0.04f));
            g.DrawPath(edge, body);
        }
        // [ДОБАВЛЕНО 03.12.2026, шестая правка] надпись блока «КЛУБ-У» — сверху на корпусе
        float head = h * 0.08f;
        using (var tf = new Font("Segoe UI", Math.Max(6f, Math.Min(head * 0.62f, w * 0.20f)), FontStyle.Bold, GraphicsUnit.Pixel))
        using (var tb = new SolidBrush(Color.FromArgb(210, 215, 225)))
        {
            const string title = "КЛУБ-У";
            var ts = g.MeasureString(title, tf);
            g.DrawString(title, tf, tb, (w - ts.Width) / 2, (head - ts.Height) / 2 + h * 0.01f);
        }
        // [ИЗМЕНЕНО 07.12.2026] 7 квадратных огней; между зелёными АЛС-ЕН и основными — зазор с полоской
        float gap = h * 0.03f;
        float cell = (h - head - gap - h * 0.015f) / Order.Length;
        float d = Math.Min(w * 0.62f, cell * 0.80f);
        float lx = (w - d) / 2 + w * 0.06f;                   // огни чуть правее — слева место под букву
        using var letterFont = new Font("Segoe UI", Math.Max(5f, Math.Min(d * 0.30f, w * 0.17f)), FontStyle.Bold, GraphicsUnit.Pixel);
        using var letterBrush = new SolidBrush(Color.FromArgb(150, 155, 165));
        for (int i = 0; i < Order.Length; i++)
        {
            float y = head + cell * i + (i >= 2 ? gap : 0) + (cell - d) / 2;
            var c = new RectangleF(lx, y, d, d);
            bool on = Lit(Order[i], code);
            float r = d * 0.14f;   // квадрат со слегка скруглёнными углами
            // козырёк — тёмная рамка вокруг линзы
            using (var frame = Rounded(RectangleF.Inflate(c, d * 0.08f, d * 0.08f), r * 1.3f))
            using (var fb = new SolidBrush(Color.FromArgb(12, 12, 14)))
                g.FillPath(fb, frame);
            using (var lens = Rounded(c, r))
            {
                if (Order[i] == "ry")
                {
                    // красный с жёлтым: одна ячейка, верх — красный, низ — жёлтый
                    var clip = g.Clip;
                    g.SetClip(lens);
                    using (var top = new SolidBrush(Lens(Red, on))) g.FillRectangle(top, c.X, c.Y, c.Width, c.Height / 2);
                    using (var bottom = new SolidBrush(Lens(Yellow, on))) g.FillRectangle(bottom, c.X, c.Y + c.Height / 2, c.Width, c.Height / 2);
                    g.Clip = clip;
                }
                else
                {
                    var col = Order[i] switch { "g" or "G1" or "G2" => Green, "y" => Yellow, "r" => Red, _ => White };
                    using var b = new SolidBrush(Lens(col, on));
                    g.FillPath(b, lens);
                }
            }
            if (on)   // блик — горит
            {
                using var hl = new SolidBrush(Color.FromArgb(110, 255, 255, 255));
                g.FillRectangle(hl, c.X + d * 0.14f, c.Y + d * 0.12f, d * 0.34f, d * 0.12f);
            }
            // буква огня слева: З, Ж, КЖ, К, Б (зелёные АЛС-ЕН — З)
            string letter = Order[i] switch { "y" => "Ж", "ry" => "КЖ", "r" => "К", "w" => "Б", _ => "З" };
            var ls = g.MeasureString(letter, letterFont);
            float lw = Math.Max(1, lx - d * 0.08f);
            g.DrawString(letter, letterFont, letterBrush, Math.Max(0, (lw - ls.Width) / 2), y + (d - ls.Height) / 2);
        }
        // полоска между зелёными АЛС-ЕН и основными огнями
        using (var sep = new Pen(Color.FromArgb(70, 75, 85), Math.Max(1f, h * 0.004f)))
        {
            float sy = head + cell * 2 + gap / 2;
            g.DrawLine(sep, w * 0.18f, sy, w * 0.82f, sy);
        }
    }

    /// <summary>Горит — яркий цвет; не горит — тёмное стекло того же цвета.</summary>
    static Color Lens(Color c, bool on) => on ? c : Color.FromArgb(255, 30 + c.R / 7, 30 + c.G / 7, 32 + c.B / 7);

    static GraphicsPath Rounded(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        float d = Math.Max(0.5f, Math.Min(rad * 2, Math.Min(r.Width, r.Height)));
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}
