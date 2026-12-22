using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace DriverApp;

// =====================================================================
//  ПОЛЗУНОК СКОРОСТИ  [ДОБАВЛЕНО 03.12.2026]
//  Задаёт скорость, с которой поедет локомотив машиниста (0…80 км/ч, шаг 5): станция двигает его по участкам
//  быстрее или медленнее (Core/TrainSim.cs, DriveKmh). Тянуть мышью, щёлкнуть по шкале, колесо мыши, стрелки
//  клавиатуры. Значение уходит станции, когда ползунок отпустили (Changed). Крупная ручка — удобно и на сенсорном
//  экране. Размер любой: всё рисуется от размера элемента.
//  [ИЗМЕНЕНО 03.12.2026, четвёртая правка] От 0 (было — от 5): 0 — локомотив стоит, хотя ход включён (Инструкция по
//  сигнализации п. 2.24, 2.25 остановку не запрещает: «движение с готовностью остановиться»).
//  [ИЗМЕНЕНО 03.12.2026, шестая правка] Предел шкалы — по типу локомотива (Max): маневровый CKD6E — 80 км/ч,
//  поездной ТЭ33А — 120 км/ч. Было — всегда 80.
//  [ДОБАВЛЕНО 03.12.2026, третья правка] С пультом скорость задаёт ручка POT2, а ползунок — ПРЕДЕЛ: Actual — скорость
//  с ручки (не выше предела). Тогда крупно — скорость с ручки, дорожка закрашена до неё, ручка ползунка (с подписью
//  «предел») — сам предел, его по-прежнему двигают мышью.
// =====================================================================

public class SpeedSlider : Control
{
    public const int Min = 0, Step = 5;   // [ИЗМЕНЕНО 03.12.2026, четвёртая правка] Min было 5
    int max = 80;

    /// <summary>[ИЗМЕНЕНО 03.12.2026, шестая правка] Конец шкалы, км/ч — предельная скорость локомотива (80 / 120);
    /// было — постоянная 80. Значение больше нового предела опускается до него.</summary>
    public int Max
    {
        get => max;
        set
        {
            value = Math.Max(Step, value);
            if (value == max) return;
            max = value;
            this.value = Snap(this.value);
            Invalidate();
        }
    }
    int value = 40;
    bool drag;
    int actual = -1;

    /// <summary>[ДОБАВЛЕНО 03.12.2026, третья правка] Скорость с ручки пульта (не выше Value — предела); −1 — пульта нет,
    /// Value — сама скорость. [ИЗМЕНЕНО 03.12.2026, четвёртая правка] было «0 — пульта нет» (теперь 0 — скорость).</summary>
    public int Actual
    {
        get => actual;
        set { if (value == actual) return; actual = value; Invalidate(); }
    }

    /// <summary>[ДОБАВЛЕНО 10.12.2026] Пульт с рычагами (инерция): ручка ползунка — к какой скорости тянет позиция контроллера
    /// (подпись «скорость», до 17.12.2026 — «цель»), Actual — скорость сейчас, закрашено до неё (и выше ручки — при торможении). false — как раньше («предел»).</summary>
    public bool TargetMode
    {
        get => targetMode;
        set { if (value == targetMode) return; targetMode = value; Invalidate(); }
    }
    bool targetMode;

    /// <summary>Скорость выбрана (ползунок отпустили, колесо, клавиши).</summary>
    public event Action<int> Changed;

    public SpeedSlider()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Size = new Size(236, 50);
        Margin = new Padding(3, 4, 3, 4);
        Cursor = Cursors.Hand;
    }

    public int Value
    {
        get => value;
        set { value = Snap(value); if (value == this.value) return; this.value = value; Invalidate(); }
    }

    /// <summary>Пока тянут — значение со станции не подставляется.</summary>
    public bool Dragging => drag;

    int Snap(int v) => Math.Clamp((int)Math.Round(v / (double)Step) * Step, Min, Max);

    // шкала: слева — подпись значения, справа — дорожка
    RectangleF Track
    {
        get
        {
            float h = Height, lw = Width * 0.30f, r = h * 0.30f;
            return new RectangleF(lw + r, h * 0.42f, Width - lw - 2 * r - 2, h * 0.16f);
        }
    }

    float XOf(int v) => Track.Left + Track.Width * (v - Min) / (Max - Min);
    int ValueAt(float x) => Snap((int)Math.Round(Min + (x - Track.Left) / Math.Max(1, Track.Width) * (Max - Min)));

    void Set(int v, bool send)
    {
        int old = value;
        Value = v;
        if (send && (value != old || !drag)) Changed?.Invoke(value);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (!Enabled || e.Button != MouseButtons.Left) return;
        Focus();
        drag = true;
        Value = ValueAt(e.X);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (drag) Value = ValueAt(e.X);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (!drag) return;
        drag = false;
        Changed?.Invoke(value);
        Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (Enabled) Set(value + Math.Sign(e.Delta) * Step, true);
    }

    protected override bool IsInputKey(Keys k) => k is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(k);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (!Enabled) return;
        if (e.KeyCode is Keys.Right or Keys.Up) Set(value + Step, true);
        else if (e.KeyCode is Keys.Left or Keys.Down) Set(value - Step, true);
    }

    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.Clear(Parent?.BackColor ?? SystemColors.Control);
        float h = Height;
        var tr = Track;
        bool on = Enabled;
        var accent = on ? Color.FromArgb(255, 170, 0) : Color.Silver;

        // значение — крупно слева
        using (var big = new Font("Segoe UI", Math.Max(8f, h * 0.36f), FontStyle.Bold, GraphicsUnit.Pixel))
        using (var small = new Font("Segoe UI", Math.Max(6f, h * 0.20f), FontStyle.Regular, GraphicsUnit.Pixel))
        using (var fg = new SolidBrush(on ? Color.FromArgb(34, 38, 46) : Color.Gray))
        {
            var num = (actual >= 0 ? actual : value).ToString();   // [ИЗМЕНЕНО 03.12.2026, третья правка] с пультом — скорость с ручки
            var ns = g.MeasureString(num, big);
            g.DrawString(num, big, fg, 0, h * 0.5f - ns.Height / 2);
            g.DrawString(StationApp.Core.L.T("км/ч"), small, fg, ns.Width - h * 0.06f, h * 0.5f - ns.Height / 2 + ns.Height * 0.52f);
        }

        // дорожка: серая, до ручки — цветом спидометра
        float rr = tr.Height / 2;
        using (var bg = new SolidBrush(Color.FromArgb(200, 205, 212)))
        using (var path = Pill(tr)) g.FillPath(bg, path);
        float x = XOf(value);
        float xf = actual >= 0 ? XOf(targetMode ? Math.Min(actual, Max) : Math.Min(actual, value)) : x;   // [ДОБАВЛЕНО 03.12.2026, третья правка] закрашено — до скорости с ручки; [ДОБАВЛЕНО 10.12.2026] цель — до скорости сейчас
        using (var fill = new SolidBrush(accent))
        using (var path = Pill(new RectangleF(tr.Left, tr.Top, Math.Max(tr.Height, xf - tr.Left), tr.Height))) g.FillPath(fill, path);

        // деления 20 / 40 / 60 / 80
        using (var tick = new Pen(Color.FromArgb(120, 125, 135), Math.Max(1f, h * 0.03f)))
        using (var lab = new Font("Segoe UI", Math.Max(6f, h * 0.17f), GraphicsUnit.Pixel))
        using (var lb = new SolidBrush(Color.FromArgb(110, 115, 125)))
            for (int v = Max > 80 ? 40 : 20; v <= Max; v += Max > 80 ? 40 : 20)   // [ИЗМЕНЕНО 03.12.2026, шестая правка] до 120 — через 40
            {
                float tx = XOf(v);
                g.DrawLine(tick, tx, tr.Bottom + h * 0.05f, tx, tr.Bottom + h * 0.13f);
                var s = v.ToString();
                var sz = g.MeasureString(s, lab);
                g.DrawString(s, lab, lb, tx - sz.Width / 2, tr.Bottom + h * 0.12f);
            }

        // ручка — крупная
        float kr = h * 0.27f;
        using (var shadow = new SolidBrush(Color.FromArgb(60, 0, 0, 0))) g.FillEllipse(shadow, x - kr + 1, tr.Top + rr - kr + 2, 2 * kr, 2 * kr);
        using (var knob = new SolidBrush(Color.White)) g.FillEllipse(knob, x - kr, tr.Top + rr - kr, 2 * kr, 2 * kr);
        using (var edge = new Pen(Focused || drag ? Color.FromArgb(40, 110, 190) : accent, Math.Max(2f, h * 0.06f)))
            g.DrawEllipse(edge, x - kr, tr.Top + rr - kr, 2 * kr, 2 * kr);

        // [ДОБАВЛЕНО 03.12.2026, третья правка] с пультом ручка ползунка — предел: подпись над ней
        if (actual >= 0)
            using (var lab = new Font("Segoe UI", Math.Max(6f, h * 0.17f), FontStyle.Bold, GraphicsUnit.Pixel))
            using (var lb = new SolidBrush(Color.FromArgb(40, 110, 190)))
            {
                var s = StationApp.Core.L.T(targetMode ? "скорость" : "предел");   // [ДОБАВЛЕНО 10.12.2026]; [ИЗМЕНЕНО 17.12.2026] было «цель»
                var sz = g.MeasureString(s, lab);
                g.DrawString(s, lab, lb, Math.Clamp(x - sz.Width / 2, tr.Left - kr, Width - sz.Width), -h * 0.03f);
            }
    }

    static GraphicsPath Pill(RectangleF r)
    {
        var p = new GraphicsPath();
        float d = r.Height;
        p.AddArc(r.X, r.Y, d, d, 90, 180);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 180);
        p.CloseFigure();
        return p;
    }
}
