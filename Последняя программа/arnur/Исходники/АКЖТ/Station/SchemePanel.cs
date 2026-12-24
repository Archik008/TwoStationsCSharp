using System.Drawing.Drawing2D;
using StationApp.Akzht;
using StationApp.Core;
using StationApp.Model;
using StationApp.Ui;

namespace StationApp;

// =====================================================================
//  ПАНЕЛЬ СХЕМЫ — одна на все станции (АКЖТ, путевой пост).
//  Рисует то, что описано в SchemeGeometry, в стиле пульта Алгабаса,
//  и принимает клики: выбор маршрута (светофор → светофор или путь),
//  перевод стрелок, занятость участков, контекстные меню.
// =====================================================================

class RailSchemePanel : Panel
{
    readonly StationView view;
    SchemeGeometry G => view.Geo;
    static Interlocking IL => ModelHost.Model.IL;

    public bool Simple;             // "железнодорожный" (упрощённый) интерфейс
    public Func<bool> ShuntMode = () => false;   // какая категория выбрана в окне (для поиска маршрута)
    bool Blink => ModelHost.BlinkPhase;

    RailSignal selected;
    string hoverText = "";

    /// <summary>[ДОБАВЛЕНО 28.10.2026] Студент показал на объект схемы: задержал мышь на нём (0,25 с) или кликнул.
    /// Объект — RailSignal, RailSwitch или TrackSection. Нужно ЖИ-помощнику («для чего этот светофор?»).</summary>
    public static event Action<object> Pointed;
    object hoverObj;
    DateTime hoverSince;

    void CommitPointed()
    {
        if (hoverObj != null && (DateTime.Now - hoverSince).TotalMilliseconds >= 250) Pointed?.Invoke(hoverObj);
        hoverObj = null;
    }
    float scale = 1;
    PointF off;

    // ---- цвета (как у пульта Алгабаса) ----
    // [ИЗМЕНЕНО 28.10.2026] цвета берутся из палитры режима интерфейса (Ui/SchemePalette.cs);
    // в инженерном и учебном режимах — прежние
    static SchemePalette Pal => SchemePalette.Current;
    public static Color Bg => Pal.Bg;
    static Color TrackColor => Pal.Track;
    static Color RouteColor => Pal.Route;
    // [ИЗМЕНЕНО 12.10.2026] маневровые маршруты — жёлтым, как поездные (было голубым)
    static Color ShuntRouteColor => RouteColor;
    static Color OccColor => Pal.Occ;
    static Color ReleasingColor => Pal.Releasing;
    static Color LampOff => Pal.LampOff;
    static Color LampOffSimple => Pal.LampOffSimple;
    static Color TextDark => Pal.Text;
    static Color Dimmed => Pal.Dimmed;

    // размеры подписей — в Ui/SchemeStyle.cs (и в scheme_style.ini рядом с программой)
    readonly Font fBig = new("Bahnschrift", 20f, FontStyle.Bold);
    readonly Font fSig = new("Bahnschrift", SchemeStyle.SignalLabelSize, FontStyle.Bold);
    readonly Font fSigSmall = new("Bahnschrift", SchemeStyle.SignalLabelSmallSize, FontStyle.Bold);
    readonly Font fSection = new("Bahnschrift", SchemeStyle.SectionLabelSize, SchemeStyle.SectionLabelBold ? FontStyle.Bold : FontStyle.Regular);
    readonly Font fSmallBold = new("Bahnschrift", 9.5f, FontStyle.Bold);
    readonly Font fSw = new("Bahnschrift", SchemeStyle.SwitchLabelSize, FontStyle.Bold);
    readonly Font fInfo = new("Bahnschrift", 10.5f);
    readonly Font fTiny = new("Bahnschrift", 7.5f);
    readonly Dictionary<(float, bool), Font> textFonts = new();
    readonly StringFormat center = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

    const float LampR = 7.5f, LampStep = 17f, StandH = 24f;
    const float SimpleLampR = LampR + 1, SimpleLampStep = SimpleLampR * 2 + 3;

    /// <summary>Панели, у которых пути должны быть на одном уровне (АКЖТ и пост рядом):
    /// у них общий масштаб и общая высота схемы, поэтому одинаковая проектная Y
    /// оказывается на одной высоте экрана. null — панель масштабируется сама по себе.</summary>
    public List<RailSchemePanel> LevelGroup;

    /// <summary>Куда прижать схему по горизонтали: Near — к левому краю, Far — к правому, Center — по центру.
    /// На двух мониторах АКЖТ прижата вправо, пост — влево: пути стыкуются ровно по границе мониторов.</summary>
    public StringAlignment HAlign = StringAlignment.Center;

    public RailSchemePanel(StationView v)
    {
        view = v;
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Bg;
    }

    // =================================================================
    //  МАСШТАБ
    // =================================================================
    /// <summary>[ДОБАВЛЕНО 22.12.2026] Невидимая копия схемы для ДНЦ и «Машиниста»: масштаб и сдвиг рисунка ровно такие, какие
    /// просят. Раньше их считала сама панель (у «Станции по схеме» — с полосами прокрутки на картинке, у всех — с
    /// округлением), и пути соседних станций не сходились.</summary>
    public (float k, float x, float y)? Fixed;

    void UpdateTransform()
    {
        if (Fixed is { } fx) { scale = fx.k; off = new PointF(fx.x, fx.y); return; }
        // [ИЗМЕНЕНО 08.10.2026] Общий масштаб с соседней схемой: пути I и II АКЖТ и поста —
        // на одном уровне. Скрытая (кнопкой «Вид») схема в расчёт не берётся.
        var group = LevelGroup?.Where(p => p.Width > 0 && p.Height > 30 && p.FindForm() != null).ToList();
        if (group == null || group.Count < 2 || !group.Contains(this)) group = new List<RailSchemePanel> { this };
        float designH = group.Max(p => p.G.DesignH);

        // [ИЗМЕНЕНО 09.11.2026] Раньше каждая схема центрировалась по высоте СВОЕЙ панели. В рабочем режиме полоса
        // пульта у поста на ряд выше, чем у АКЖТ, панель поста начинается ниже — и пути I и II на стыке расходились.
        // Теперь вся группа центрируется по общей полосе экрана (от нижнего из верхних краёв до верхнего из нижних).
        float bandTop = 0, bandH = Height;
        if (group.Count > 1)
        {
            int myTop = PointToScreen(Point.Empty).Y;
            int top = group.Max(p => p.PointToScreen(Point.Empty).Y);
            int bottom = group.Min(p => p.PointToScreen(Point.Empty).Y + p.Height);
            if (bottom - top > 60) { bandTop = top - myTop; bandH = bottom - top; }
        }
        float usableH = bandH - 30;
        scale = group.Min(p => Math.Min(p.Width / p.G.DesignW, usableH / designH));
        if (scale <= 0) scale = 1;
        float freeW = Width - G.DesignW * scale;
        float offX = HAlign switch { StringAlignment.Near => 0, StringAlignment.Far => freeW, _ => freeW / 2f };
        off = new PointF(offX, bandTop + (usableH - designH * scale) / 2f);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (LevelGroup == null) return;
        foreach (var p in LevelGroup)
            if (p != this) p.Invalidate();      // масштаб соседа зависит и от нашего размера
    }

    /// <summary>[ДОБАВЛЕНО 09.11.2026] Панель сдвинулась (поменялась высота полосы над ней) — общая полоса группы другая.</summary>
    protected override void OnLocationChanged(EventArgs e)
    {
        base.OnLocationChanged(e);
        Invalidate();
        if (LevelGroup == null) return;
        foreach (var p in LevelGroup)
            if (p != this) p.Invalidate();
    }

    PointF ToDesign(Point p) => new((p.X - off.X) / scale, (p.Y - off.Y) / scale);

    /// <summary>[ДОБАВЛЕНО 18.11.2026] Для программы «ДНЦ»: невидимая копия схемы рисуется как настоящая —
    /// с выбранным светофором начала маршрута и тем же видом (упрощённый).</summary>
    public void CopyLook(RailSchemePanel from)
    {
        selected = from.selected;
        Simple = from.Simple;
        ShuntMode = from.ShuntMode;
    }

    /// <summary>[ДОБАВЛЕНО 18.11.2026] Что на схеме в точке чертежа: светофор или участок (null — ничего) — для ДНЦ.</summary>
    public object HitDesign(float x, float y)
    {
        var p = new PointF(x, y);
        return (object)SignalAt(p) ?? SectionAt(p);
    }

    /// <summary>[ДОБАВЛЕНО 18.11.2026] Точка чертежа → точка на панели (клиентские координаты): ДНЦ кликает по чертежу.</summary>
    public Point DesignToClient(float x, float y)
    {
        UpdateTransform();
        return new Point((int)Math.Round(off.X + x * scale), (int)Math.Round(off.Y + y * scale));
    }

    /// <summary>[ДОБАВЛЕНО 18.11.2026] Где на панели нарисована схема (клиентские координаты) — для программы «ДНЦ».</summary>
    public RectangleF DrawnRect
    {
        get
        {
            UpdateTransform();
            return new RectangleF(off.X, off.Y, G.DesignW * scale, G.DesignH * scale);
        }
    }

    // =================================================================
    //  РИСОВАНИЕ
    // =================================================================
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        UpdateTransform();
        UpdateTargets();

        var st = g.Save();
        g.TranslateTransform(off.X, off.Y);
        g.ScaleTransform(scale, scale);

        DrawTexts(g);
        foreach (var c in G.Crossings) DrawCrossing(g, c);
        DrawTunnelsBack(g);
        DrawTracks(g);
        RadioUi.DrawRestrictions(g, G.Pieces.Select(p => (p.SectionId, p.Pts)), IL);   // [ДОБАВЛЕНО 23.10.2026, этап 4] предупреждения, «окна»
        ShuntUi.DrawPnp(g, G.Pieces.Select(p => (p.SectionId, p.Pts)), fSmallBold);   // [ДОБАВЛЕНО 23.10.2026, этап 7] ПНП и его лампы
        DrawJointsAndBuffers(g);
        DrawTunnelsFront(g);
        DrawSwitchLabels(g);
        DrawSectionLabels(g);       // и в упрощённом режиме: упрощаются только светофоры
        foreach (var sg in G.Signals) DrawSignal(g, sg);
        DrawTrains(g);
        foreach (var d in G.Directions) DrawDirection(g, d);

        g.Restore(st);

        if (!UiSettings.Show(UiSettings.Hint) && hoverText.Length == 0) return;   // [ДОБАВЛЕНО 28.10.2026] подсказка скрыта в «Параметрах»
        using var hb = new SolidBrush(TextDark);
        string line = hoverText.Length > 0
            ? hoverText
            : "ЛКМ: светофор начала → светофор конца или путь назначения = маршрут  |  ЛКМ по номеру стрелки — перевод  |  " +
              "ПКМ по пути, светофору, стрелке или поезду — меню  |  обе кнопки мыши — положение стрелок";
        g.DrawString(L.T(line), fInfo, hb, new RectangleF(8, Height - 26, Width - 16, 24));   // [ДОБАВЛЕНО 22.10.2026, этап 8] L.T — перевод
    }

    Font TextFont(float size, bool bold)
    {
        if (!textFonts.TryGetValue((size, bold), out var f))
            textFonts[(size, bold)] = f = new Font("Bahnschrift", size, bold ? FontStyle.Bold : FontStyle.Regular);
        return f;
    }

    void DrawTexts(Graphics g)
    {
        using var w = new SolidBrush(Color.White);
        using var d = new SolidBrush(TextDark);
        if (view.Caption.Length > 0) g.DrawString(view.Caption, fBig, w, G.DesignW / 2, 40, center);
        foreach (var t in G.Texts)
        {
            var sf = new StringFormat { Alignment = t.Align, LineAlignment = StringAlignment.Center };
            g.DrawString(L.T(t.Text), TextFont(t.Size, t.Bold), t.White ? w : d, t.Pos, sf);
        }
        foreach (var b in G.Boundaries) BoundarySign(g, b.X, b.Y);
    }

    void BoundarySign(Graphics g, float x, float y)
    {
        // [ИЗМЕНЕНО 09.11.2026] табличка всегда белая — текст и рамка всегда тёмные: в рабочем режиме цвет текста
        // схемы светлый (TextDark почти белый), и надпись на белом не была видна
        var ink = Color.FromArgb(25, 30, 30);
        using var p = new Pen(ink, 1.5f);
        using var b = new SolidBrush(Color.White);
        using var t = new SolidBrush(ink);
        var r = new RectangleF(x - 36, y, 72, 25);   // [ИЗМЕНЕНО 09.11.2026] было 22 — верх двух строк обрезался
        g.FillRectangle(b, r);
        g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height);
        g.DrawString(L.T("граница станции"), fTiny, t, r, center);
    }

    void DrawCrossing(Graphics g, CrossingGeom cg)
    {
        bool closed = cg.Crossing.Closed;
        var c = closed ? (Blink ? Color.FromArgb(230, 20, 20) : Color.FromArgb(120, 20, 20)) : Color.FromArgb(40, 150, 60);
        using var p = new Pen(c, 4f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        float x = cg.X, y1 = cg.Y1 - 38, y2 = cg.Y2 + 38;
        foreach (var dx in new[] { -16f, 16f })
        {
            float s = Math.Sign(dx);
            g.DrawLines(p, new[]
            {
                new PointF(x + dx + s * 12, y1 - 10), new PointF(x + dx, y1 + 4),
                new PointF(x + dx, y2 - 4), new PointF(x + dx + s * 12, y2 + 10)
            });
        }
        using var tb = new SolidBrush(closed ? Color.FromArgb(160, 0, 0) : TextDark);
        g.DrawString(L.T(closed ? "ПЕРЕЕЗД ЗАКРЫТ" : "Переезд"), fSmallBold, tb, x, y2 + 26, center);
    }

    // ---------------------- тоннели ----------------------
    void DrawTunnelsBack(Graphics g)
    {
        using var b = new SolidBrush(Color.FromArgb(90, 110, 100));
        foreach (var t in G.Tunnels)
        {
            float x1 = t.OpensRight ? t.Portal.X : t.Portal.X - t.Length;
            g.FillRectangle(b, x1, t.Portal.Y - 22, t.Length, 44);
        }
    }

    void DrawTunnelsFront(Graphics g)
    {
        using var pen = new Pen(Color.FromArgb(40, 40, 40), 5f);
        foreach (var t in G.Tunnels)
        {
            float x = t.Portal.X, y = t.Portal.Y;
            float dir = t.OpensRight ? 1 : -1;
            // портал: арка "[" у входа в тоннель
            g.DrawLines(pen, new[]
            {
                new PointF(x + dir * 10, y - 24), new PointF(x, y - 24), new PointF(x, y + 24), new PointF(x + dir * 10, y + 24)
            });
        }
    }

    // [ДОБАВЛЕНО 23.11.2026] Набор маршрута: нажат светофор начала — всё, куда можно кликнуть вторым (светофоры конца
    // и пути назначения маршрутов от него, поездных и маневровых), мигает зелёным, чтобы было заметно (просьба Мади)
    static readonly Color TargetColor = Color.FromArgb(40, 230, 90);
    RailSignal targetsOf;
    readonly HashSet<string> targetSecs = new();
    readonly HashSet<RailSignal> targetSigs = new();
    bool TargetBlink => selected != null && Blink;

    void UpdateTargets()
    {
        if (targetsOf == selected) return;
        targetsOf = selected;
        targetSecs.Clear();
        targetSigs.Clear();
        if (selected == null) return;
        foreach (var r in IL.Routes)
        {
            if (r.Start != selected) continue;
            if (r.End != null) targetSigs.Add(r.End);
            if (r.Dest != null) targetSecs.Add(r.Dest.Id);
        }
    }

    // ---------------------- пути ----------------------
    // [ИЗМЕНЕНО 20.10.2026] setting — маршрут устанавливается, светофор ещё не открылся: мигает (как в Python TrainSt)
    // [ИЗМЕНЕНО 27.11.2026] ignoreOcc — цвет без занятости (подсекции: свободная часть участка)
    Color PieceColor(TrackPiece p, out bool releasing, out bool setting, bool ignoreOcc = false)
    {
        releasing = false;
        setting = false;
        var sec = IL.Sections[p.SectionId];
        if (TargetBlink && targetSecs.Contains(p.SectionId)) return TargetColor;   // [23.11.2026] путь назначения — можно кликнуть
        if (sec.Occupied && !ignoreOcc) return OccColor;
        foreach (var r in IL.ActiveRoutes)
        {
            if (!r.Pieces.Contains(p.Id)) continue;
            if (r.Released.Contains(sec)) continue;
            if (r.Releasing) { releasing = true; return ReleasingColor; }
            setting = r.Setting;
            return r.Shunting ? ShuntRouteColor : RouteColor;
        }
        // [ДОБАВЛЕНО 12.10.2026] перегон в поездном маршруте на перегон (нашем или соседа) — до входного соседа
        if (sec.LineRoute) return RouteColor;
        return TrackColor;
    }

    void DrawTracks(Graphics g)
    {
        using (var dp = new Pen(TrackColor, 5f))
            foreach (var pts in G.Decor) g.DrawLines(dp, pts);

        // [ДОБАВЛЕНО 13.10.2026] хвост перегона за светофором соседа — жёлтый вместе с маршрутом на перегон
        foreach (var (pts, secId) in G.LineDecor)
        {
            var col = IL.Sections.TryGetValue(secId, out var ls) && ls.LineRoute ? RouteColor : TrackColor;
            using var lp = new Pen(col, 5f);
            g.DrawLines(lp, pts);
        }

        foreach (var p in G.Pieces)
        {
            var col = PieceColor(p, out bool releasing, out bool setting);
            if (releasing && !Blink) col = TrackColor;
            if (setting && !ModelHost.FastBlinkPhase) col = TrackColor;

            if (p.SwitchId == null)
            {
                // [ДОБАВЛЕНО 27.11.2026] подсекции: локомотив и вагоны заняли участок не целиком — красным только их часть
                if (col == OccColor && ShuntUi.DrawPartOccupied(g, G, p, IL.Sections[p.SectionId],
                                                               PieceColor(p, out _, out _, ignoreOcc: true), OccColor, 5f)) continue;
                using var pen = new Pen(col, 5f);
                g.DrawLines(pen, p.Pts);
                continue;
            }

            var sw = IL.Switches[p.SwitchId];
            bool activeBranch = sw.ShownPlus == p.StraightBranch;   // [ИЗМЕНЕНО 21.10.2026, этап 6] у стрелки на макете — макет
            if (activeBranch)
            {
                if (!sw.Controlled && !Blink) col = Color.FromArgb(190, 205, 200);   // без контроля — мигает
                using var pen = new Pen(col, 5f);
                g.DrawLines(pen, p.Pts);
            }
            else
            {
                // неактивная ветка: тоньше и с разрывом у остряка — видно, куда стоит стрелка
                var pts = CutAtPoint(p.Pts, p.PointAtStart, 18f);
                var faded = col == TrackColor ? Color.FromArgb(200, 222, 216) : Color.FromArgb(150, col);
                using var pen = new Pen(faded, 2.5f);
                if (pts.Length >= 2) g.DrawLines(pen, pts);
            }
        }
    }

    static PointF[] CutAtPoint(PointF[] pts, bool atStart, float cut)
    {
        var list = pts.ToList();
        if (!atStart) list.Reverse();
        var a = list[0];
        var b = list[1];
        float dx = b.X - a.X, dy = b.Y - a.Y;
        float len = MathF.Sqrt(dx * dx + dy * dy);
        if (len > cut) list[0] = new PointF(a.X + dx / len * cut, a.Y + dy / len * cut);
        else list.RemoveAt(0);
        if (!atStart) list.Reverse();
        return list.ToArray();
    }

    void DrawJointsAndBuffers(Graphics g)
    {
        using var bg = new SolidBrush(Bg);
        foreach (var j in G.Joints) g.FillRectangle(bg, j.X - 2f, j.Y - 4f, 4f, 8f);
        using var bp = new Pen(Color.Black, 6f);
        foreach (var b in G.Buffers) g.DrawLine(bp, b.X, b.Y - 16, b.X, b.Y + 16);
    }

    void DrawSwitchLabels(Graphics g)
    {
        foreach (var (label, (pt, swId)) in G.SwitchLabels)
        {
            var sw = IL.Switches[swId];
            // [ИЗМЕНЕНО 21.10.2026, этап 6] пометки пульта: К — колпачок, З — заслонка, Л — замок/скоба, В — выключена, М — макет
            string marks = PanelUi.Marks(sw);
            string txt = label + sw.PosText + (marks.Length > 0 ? " " + marks : "");
            var size = g.MeasureString(txt, fSw);
            var rect = new RectangleF(pt.X - size.Width / 2 - 2, pt.Y - size.Height / 2, size.Width + 4, size.Height);
            if (PanelUi.ShowSwitchPositions)           // Е13: контроль положения всех стрелок
                using (var pb = new SolidBrush(sw.ShownPlus ? Color.FromArgb(90, 210, 110) : Color.FromArgb(255, 220, 60))) g.FillRectangle(pb, rect);
            else if (sw.Cut)
                using (var cb = new SolidBrush(Blink ? Color.FromArgb(230, 40, 40) : Color.FromArgb(255, 190, 190))) g.FillRectangle(cb, rect);
            else if (sw.Locked)
                using (var lb = new SolidBrush(Color.FromArgb(255, 225, 90))) g.FillRectangle(lb, rect);
            if (sw.RedCap)
                using (var rp = new Pen(Color.FromArgb(220, 0, 0), 2.5f)) g.DrawRectangle(rp, rect.X, rect.Y, rect.Width, rect.Height);
            Color swText = Pal.SwitchLabel.IsEmpty ? TextDark : Pal.SwitchLabel;   // [ИЗМЕНЕНО 28.10.2026] цвет режима
            Color tc = !sw.Controlled ? (Blink ? Color.FromArgb(200, 0, 0) : swText)
                     : sw.ShownPlus ? swText : Color.FromArgb(150, 50, 0);
            using var tb = new SolidBrush(tc);
            g.DrawString(L.T(txt), fSw, tb, pt, center);
        }
    }

    void DrawSectionLabels(Graphics g)
    {
        using var b = new SolidBrush(Pal.SectionLabel.IsEmpty ? SchemeStyle.SectionLabelColor : Pal.SectionLabel);   // [ИЗМЕНЕНО 28.10.2026] цвет режима
        // половина высоты букв + половина толщины пути + зазор
        float need = fSection.Size * 96f / 72f / 2f + 2.5f + SchemeStyle.SectionLabelGap;
        foreach (var (id, pt) in G.SectionLabels)
            if (IL.Sections.TryGetValue(id, out var s))
                g.DrawString(s.Label, fSection, b, AwayFromTrack(pt, need), center);
    }

    /// <summary>Точки подписей заданы под старый мелкий шрифт (в 14–16 от пути). Крупную надпись
    /// отодвигаем от ближайшего горизонтального пути, чтобы она не наезжала на линию.</summary>
    PointF AwayFromTrack(PointF pt, float need)
    {
        float bestDy = float.MaxValue;
        foreach (var piece in G.Pieces)
            for (int i = 0; i < piece.Pts.Length - 1; i++)
            {
                var a = piece.Pts[i];
                var c = piece.Pts[i + 1];
                if (Math.Abs(a.Y - c.Y) > 0.5f) continue;
                if (pt.X < Math.Min(a.X, c.X) || pt.X > Math.Max(a.X, c.X)) continue;
                float dy = pt.Y - a.Y;
                if (Math.Abs(dy) < Math.Abs(bestDy)) bestDy = dy;
            }
        if (bestDy == float.MaxValue || Math.Abs(bestDy) >= need) return pt;
        float trackY = pt.Y - bestDy;
        return new PointF(pt.X, trackY + (bestDy < 0 ? -need : need));
    }

    // ---------------------- светофоры ----------------------
    (PointF lamp0, float dir, float lampY) LampBase(SignalGeom sg)
    {
        float dir = sg.LampsToLeft ? -1 : 1;
        float y = sg.Foot.Y + (sg.Above ? -StandH : StandH);
        return (new PointF(sg.Foot.X + dir * 14, y), dir, y);
    }

    /// <summary>Сколько ламп рисуется: в упрощённом режиме одна, у светофоров с 5+ огнями — две.</summary>
    int DrawnLamps(RailSignal s)
    {
        if (!Simple) return Math.Max(1, s.Lamps.Length);
        int min = SchemeStyle.SimpleSecondLampMinLamps;
        // [ИЗМЕНЕНО 12.10.2026] вторая лампа и у светофоров, отмеченных в схеме (SimpleSecondLamp), — например Н поста
        return min > 0 && (s.Lamps.Length >= min || s.SimpleSecondLamp) ? 2 : 1;
    }

    float Step => Simple ? SimpleLampStep : LampStep;

    RectangleF SignalRect(SignalGeom sg)
    {
        var s = IL.Signals[sg.SignalId];
        var (l0, dir, y) = LampBase(sg);
        int n = DrawnLamps(s);
        float r = Simple ? SimpleLampR : LampR;
        float x1 = l0.X - dir * r, x2 = l0.X + dir * ((n - 1) * Step + r);
        float left = Math.Min(x1, x2) - 4, right = Math.Max(x1, x2) + 4;
        float top = sg.Above ? y - 36 : y - LampR - 4;
        float bottom = sg.Above ? y + LampR + 4 : y + 36;
        return RectangleF.FromLTRB(left, top, right, bottom);
    }

    static Color LampColor(string lamp) => lamp switch
    {
        "yellow" or "yellow1" => Color.FromArgb(255, 215, 0),
        "green" => Color.FromArgb(0, 210, 80),
        "red" => Color.FromArgb(235, 25, 25),
        "white" => Color.FromArgb(235, 240, 255),
        "blue" => Color.FromArgb(40, 90, 255),
        _ => Color.Gray
    };

    void DrawSignal(Graphics g, SignalGeom sg)
    {
        var s = IL.Signals[sg.SignalId];
        var (l0, dir, y) = LampBase(sg);

        using (var sp = new Pen(Color.White, 2f))
        {
            float ty = sg.Foot.Y + (sg.Above ? -6 : 6);
            g.DrawLine(sp, sg.Foot.X, ty, sg.Foot.X, y);
            g.DrawLine(sp, sg.Foot.X, y, l0.X - dir * LampR, y);
        }

        if (Simple)
        {
            Color c = LampOffSimple;
            switch (s.Aspect)
            {
                case Aspect.Red: case Aspect.Invite: c = LampColor("red"); break;
                case Aspect.Green: c = LampColor("green"); break;
                case Aspect.Yellow: case Aspect.TwoYellow: c = LampColor("yellow"); break;
                case Aspect.YellowBlink: case Aspect.TwoYellowTopBlink: c = Blink ? LampColor("yellow") : LampOffSimple; break;
                case Aspect.White: c = LampColor("white"); break;
                case Aspect.Blue: c = LampColor("blue"); break;
            }
            if (IL.TestMode) c = Color.White;
            Lamp(g, l0, c, SimpleLampR);

            if (DrawnLamps(s) == 2)
            {
                // [ДОБАВЛЕНО 08.10.2026] вторая лампа у светофоров с 5+ огнями (входные):
                // нижний жёлтый при «двух жёлтых» и лунно-белый мигающий при пригласительном
                Color c2 = s.Aspect switch
                {
                    Aspect.TwoYellow or Aspect.TwoYellowTopBlink => LampColor("yellow"),
                    Aspect.Invite => Blink ? LampColor("white") : LampOffSimple,
                    _ => LampOffSimple
                };
                if (IL.TestMode) c2 = Color.White;
                Lamp(g, new PointF(l0.X + dir * SimpleLampStep, y), c2, SimpleLampR);
            }
            else if (s.Aspect == Aspect.Invite && Blink)
                Lamp(g, new PointF(l0.X + dir * SimpleLampStep, y), LampColor("white"), 5f);
        }
        else
        {
            // Lamps перечислены сверху вниз по мачте; на схеме нижняя лампа ближе всего к кронштейну
            for (int i = 0; i < s.Lamps.Length; i++)
            {
                var name = s.Lamps[s.Lamps.Length - 1 - i];
                bool on = IL.TestMode || s.IsLampOn(name, Blink);
                Lamp(g, new PointF(l0.X + dir * i * LampStep, y), on ? LampColor(name) : LampOff, LampR);
            }
        }

        var rect = SignalRect(sg);
        if (TargetBlink && targetSigs.Contains(s))   // [23.11.2026] светофор конца — можно кликнуть
        {
            using var tp = new Pen(TargetColor, 2.5f);
            g.DrawRectangle(tp, rect.X, rect.Y, rect.Width, rect.Height);
        }
        if (selected == s && Blink)
        {
            using var hp = new Pen(Color.White, 2f) { DashStyle = DashStyle.Dash };
            g.DrawRectangle(hp, rect.X, rect.Y, rect.Width, rect.Height);
        }

        int n = DrawnLamps(s);
        float cx = l0.X + dir * (n - 1) * Step / 2f;
        float ly = sg.Above ? y - 22 : y + 22;
        Color tc = Color.White;
        if (selected != null && selected != s)
            tc = targetSigs.Contains(s) ? (Blink ? TargetColor : Color.White) : Dimmed;   // [23.11.2026] мигает зелёным (было светло-жёлтым)
        // [ИЗМЕНЕНО 03.12.2026] погашенный проходной — тусклый, но не когда он конец набираемого маршрута: тогда мигает, как все
        if (s.Kind == SignalKind.Automatic && s.Aspect == Aspect.Dark && !(selected != null && targetSigs.Contains(s))) tc = Dimmed;
        using var tb = new SolidBrush(tc);
        var font = s.Kind == SignalKind.Automatic || s.IsShuntOnly ? fSigSmall : fSig;
        if (selected != null && s.Kind == SignalKind.Automatic && targetSigs.Contains(s)) font = fSig;   // [ДОБАВЛЕНО 03.12.2026] конец маршрута — как у выходных
        g.DrawString(s.Label + sg.Suffix, font, tb, cx, ly, center);
    }

    static void Lamp(Graphics g, PointF c, Color color, float r)
    {
        using var b = new SolidBrush(color);
        using var p = new Pen(Color.FromArgb(20, 20, 20), 1.2f);
        g.FillEllipse(b, c.X - r, c.Y - r, r * 2, r * 2);
        g.DrawEllipse(p, c.X - r, c.Y - r, r * 2, r * 2);
    }

    // ---------------------- поезда и направление ----------------------
    /// <summary>[ДОБАВЛЕНО 20.10.2026] Где нарисованы ярлыки поездов (в проектных координатах) — для ПКМ и подсказки.</summary>
    readonly List<(VirtualTrain train, RectangleF rect)> trainRects = new();
    /// <summary>[ДОБАВЛЕНО 26.11.2026] Подсказки «Прицепиться» / «Отцепиться…» у маневровых (Ui/ShuntUi.cs) — для клика.</summary>
    readonly List<ShuntUi.Hint> hintRects = new();

    void DrawTrains(Graphics g)
    {
        trainRects.Clear();
        hintRects.Clear();
        var stacked = new Dictionary<TrackSection, int>();   // [ДОБАВЛЕНО 26.11.2026] сколько ярлыков уже на участке
        // [ДОБАВЛЕНО 17.12.2026] ушедшие поезда — из запомненных путей ярлыков
        foreach (var gone in lastPath.Keys.Where(k => !ModelHost.Model.Trains.Trains.Contains(k)).ToList()) lastPath.Remove(gone);
        foreach (var t in ModelHost.Model.Trains.Trains)
        {
            var head = t.Head;
            if (head == null) continue;
            // [ИЗМЕНЕНО 17.12.2026] ярлык едет по всему пути поезда через участок (TrainPath), без скачков на стыках; было — по
            // одному куску участка (на стрелочных — по прямой ветке, даже когда поезд шёл по отклонению) и в пределах 10…90 % его длины
            var path = TrainPath(t, head);
            if (path == null) continue;           // поезд на другом экране
            // [ИЗМЕНЕНО 11.12.2026] ярлык — там, где голова поезда на участке (TrainSim.Progress): едет от входа к выходу; было — посередине
            var mid = AlongPath(path, ModelHost.Model.Trains.Progress(t));
            // [ИЗМЕНЕНО 20.10.2026] маневровый состав — с буквой «М» и другим цветом
            string txt = t.NoLoco ? $"ваг. {t.Consist.Count}{(t.Consist.Any(w => w.Shoe) ? " Б" : "")}"   // [ДОБАВЛЕНО 23.10.2026, этап 7] вагоны без локомотива
                                  : $"{(t.Shunting ? "М " : "")}№{t.Number} {(t.Dir == Dir.Right ? "→" : "←")}";
            var size = g.MeasureString(txt, fSmallBold);
            // [ИЗМЕНЕНО 26.11.2026] на одном участке несколько (локомотив и отцепленные вагоны) — ярлыки друг над другом
            stacked.TryGetValue(head, out int level);
            stacked[head] = level + 1;
            var r = new RectangleF(mid.X - size.Width / 2 - 4, mid.Y - 11 - 22 - level * 30, size.Width + 8, 22);
            // [ДОБАВЛЕНО 17.12.2026] поезд стоит (или встанет) у закрытого светофора в конце участка — ярлык перед светофором, а не
            // на нём: с 17.12.2026 ярлык доезжает до конца участка и ложился на огни. Отступает по пути поезда, пока не освободит
            // огни (на ходу, у открытого светофора — как было: ярлык проезжает светофор вместе с поездом)
            if (ModelHost.Model.Trains.SignalToStopAt(t) is { } stopSig && G.Signals.FirstOrDefault(x => IL.Signals.TryGetValue(x.SignalId, out var xs) && xs == stopSig) is { } sgeo)
            {
                var box = SignalRect(sgeo);
                box = RectangleF.Union(box, new RectangleF(sgeo.Foot.X - 3, r.Y - 4, 6, r.Height + 8));   // и мачта: ярлык целиком до светофора
                double f = ModelHost.Model.Trains.Progress(t);
                for (int i = 0; i < 100 && r.IntersectsWith(box) && f > 0; i++)
                {
                    f = Math.Max(0, f - 0.01);
                    var m = AlongPath(path, f);
                    r = new RectangleF(m.X - size.Width / 2 - 4, m.Y - 11 - 22 - level * 30, size.Width + 8, 22);
                }
            }
            trainRects.Add((t, r));
            using var bb = new SolidBrush(t.Waiting.Length > 0 ? Color.FromArgb(120, 40, 40)
                                         : t.Shunting ? Color.FromArgb(20, 110, 100) : Color.FromArgb(25, 60, 140));
            using var tb = new SolidBrush(Color.White);
            g.FillRectangle(bb, r);
            g.DrawString(L.T(txt), fSmallBold, tb, r, center);
            ShuntUi.DrawWagonStrip(g, t, r);                     // [ДОБАВЛЕНО 26.11.2026] вагоны сцепа и отцепленные
            ShuntUi.DrawHints(g, t, r, fSmallBold, hintRects);   // [ДОБАВЛЕНО 26.11.2026] «Прицепиться» / «Отцепиться…»
            ShuntUi.DrawMarks(g, t, r, fSmallBold);              // [ДОБАВЛЕНО 27.11.2026] ограждён, осмотр
        }
        // [ДОБАВЛЕНО 23.10.2026, этап 4] номер настоящего поезда на макете — на первом его участке
        foreach (var grp in IL.Sections.Values.Where(s => s.HwTrainNo > 0 && s.TrainCount == 0).GroupBy(s => s.HwTrainNo))
        {
            var piece = grp.Select(s => G.Pieces.FirstOrDefault(p => p.SectionId == s.Id)).FirstOrDefault(p => p != null);
            if (piece == null) continue;
            var mid = new PointF((piece.Pts[0].X + piece.Pts[^1].X) / 2, (piece.Pts[0].Y + piece.Pts[^1].Y) / 2);
            string txt = $"№{grp.Key} (макет)";
            var size = g.MeasureString(L.T(txt), fSmallBold);
            var r = new RectangleF(mid.X - size.Width / 2 - 4, mid.Y - 33, size.Width + 8, 22);
            using var bb = new SolidBrush(Color.FromArgb(90, 60, 130));
            using var tb = new SolidBrush(Color.White);
            g.FillRectangle(bb, r);
            g.DrawString(L.T(txt), fSmallBold, tb, r, center);
        }
    }

    // [ИЗМЕНЕНО 17.12.2026] Путь ярлыка через участок. Было (11.12.2026): один кусок участка (первый прямой) и 10…90 % его длины —
    // на стрелочном участке ярлык ехал по прямой ветке, хотя поезд шёл по отклонению, на участке из нескольких кусков — только по
    // первому, а на стыке участков перескакивал (90 % одного → 10 % другого). Теперь: куски участка, по которым поезд реально идёт
    // (простые и ветки стрелок по их положению), связываются в одну ломаную от входа (стык с участком позади поезда) к выходу,
    // и ярлык идёт по ней от 0 до 100 % — конец одного участка совпадает с началом следующего.
    static double Dist(PointF a, PointF b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    /// <summary>[ДОБАВЛЕНО 17.12.2026] Ломаная, по которой голова поезда идёт через участок head (по ходу поезда); null — участка нет на этой схеме.</summary>
    // [ДОБАВЛЕНО 17.12.2026] Путь ярлыка по поезду: пока поезд на том же участке и едет в ту же сторону. Остановился — хвост
    // «подтягивается» (TrainSim.Wait) и участок позади забывается; без него путь считался заново от любого свободного конца, и
    // ярлык стоящего поезда перескакивал на другую ветку участка (на Казыбек Бек, Аксенгере — до 590 точек: поезд встал на
    // продолжении отклонения, а стрелка стоит на прямую). Теперь без участка позади ярлык остаётся на прежнем пути.
    readonly Dictionary<VirtualTrain, (TrackSection Head, Dir Dir, PointF[] Path)> lastPath = new();

    PointF[] TrainPath(VirtualTrain t, TrackSection head)
    {
        var all = G.Pieces.Where(p => p.SectionId == head.Id && p.Pts.Length >= 2).ToList();
        if (all.Count == 0) return null;
        if (!t.Cells.Any(c => c != head) && lastPath.TryGetValue(t, out var last) && last.Head == head && last.Dir == t.Dir)
            return last.Path;   // [ДОБАВЛЕНО 17.12.2026] стоит, участок позади забыт — путь прежний
        // куски, по которым идёт поезд: простые и ветки стрелок, на которые стрелка переведена (как на схеме — ShownPlus)
        var act = all.Where(p => p.SwitchId == null || !IL.Switches.TryGetValue(p.SwitchId, out var sw) || sw.ShownPlus == p.StraightBranch).ToList();
        if (act.Count == 0) act = all;
        int sgn = t.Dir == Dir.Right ? 1 : -1;
        static PointF[] Ends(TrackPiece p) => new[] { p.Pts[0], p.Pts[^1] };
        List<PointF> EndsOf(TrackSection s) => s == null ? new() : G.Pieces.Where(p => p.SectionId == s.Id && p.Pts.Length >= 2).SelectMany(Ends).ToList();
        const double JointTol = 14;   // стык участков: концы совпадают или рядом (место под изолирующий стык)
        const double LinkTol = 2;     // куски одного участка стыкуются точно

        // участок позади поезда (откуда въехал) и впереди (куда поедет — TrainSim.Peek): путь — от стыка с первым к стыку со вторым
        var behindEnds = EndsOf(t.Cells.FirstOrDefault(c => c != head));
        TrackSection ahead = null;
        try { ahead = ModelHost.Model.Trains.Peek(head, t.Dir)?.Section; } catch { }
        var aheadEnds = ahead == head ? new List<PointF>() : EndsOf(ahead);

        // вход: конец куска у стыка с участком позади; участка позади нет (поезд поставили на этот участок, пришёл с другого
        // экрана) — любой свободный конец (не стыкуется с другим куском участка), подходящий выберет перебор ниже
        var ends = act.SelectMany(Ends).ToList();
        double BehindDist(PointF e) => behindEnds.Count == 0 ? double.MaxValue : behindEnds.Min(q => Dist(e, q));
        var starts = ends.Where(e => BehindDist(e) < JointTol).OrderBy(BehindDist).Take(1).ToList();
        if (starts.Count == 0) starts = ends.Where(e => ends.Count(o => Dist(o, e) < LinkTol) == 1).ToList();
        if (starts.Count == 0) starts = ends;

        // перебор путей по стыкующимся кускам по ходу (кусков у участка — единицы). Куски за ветками, на которые стрелка не
        // переведена (в схемах «Станции по схеме» продолжение отклонения — простые куски того же участка), не стыкуются и в путь
        // не попадают. Подпись пути в разрыве линии («——▶ 3П ◀——») — разрыв только на рисунке, кусок цельный.
        // Лучший путь: кончается у участка впереди, меньше веток «на отклонение», дальше уходит по ходу.
        PointF[] best = null;
        (int ahead, int div, double span) bestKey = (-1, 0, double.MinValue);
        int budget = 2000;
        void Walk(PointF start, List<PointF> pts, HashSet<TrackPiece> used, int div)
        {
            if (--budget < 0) return;
            var cur = pts[^1];
            bool more = false;
            foreach (var p in act)
            {
                if (used.Contains(p)) continue;
                double da = Dist(p.Pts[0], cur), db = Dist(p.Pts[^1], cur);
                if (Math.Min(da, db) >= LinkTol) continue;
                bool rev = db < da;
                var far = rev ? p.Pts[0] : p.Pts[^1];
                if ((far.X - cur.X) * sgn < -1) continue;   // назад, против хода
                more = true;
                var next = new List<PointF>(pts);
                foreach (var q in rev ? p.Pts.Reverse() : p.Pts)
                    if (Dist(q, next[^1]) > 0.01) next.Add(q);
                used.Add(p);
                Walk(start, next, used, div + (p.SwitchId != null && !p.StraightBranch ? 1 : 0));
                used.Remove(p);
            }
            if (more || pts.Count < 2) return;
            var key = (aheadEnds.Any(q => Dist(q, cur) < JointTol) ? 1 : 0, -div, (double)(cur.X - start.X) * sgn);
            if (key.CompareTo(bestKey) > 0) { bestKey = key; best = pts.ToArray(); }
        }
        foreach (var s in starts) Walk(s, new List<PointF> { s }, new HashSet<TrackPiece>(), 0);
        var res = best ?? act[0].Pts;
        lastPath[t] = (head, t.Dir, res);   // [ДОБАВЛЕНО 17.12.2026]
        return res;
    }

    /// <summary>[ДОБАВЛЕНО 17.12.2026] Точка на ломаной: f = 0 — первая точка, 1 — последняя (по длине).</summary>
    static PointF AlongPath(PointF[] p, double f)
    {
        if (p.Length == 0) return PointF.Empty;
        double total = 0;
        for (int i = 0; i + 1 < p.Length; i++) total += Dist(p[i], p[i + 1]);
        if (total <= 0) return p[0];
        double want = total * Math.Clamp(f, 0, 1);
        for (int i = 0; i + 1 < p.Length; i++)
        {
            double d = Dist(p[i], p[i + 1]);
            if (want <= d || i + 2 == p.Length)
            {
                float k = d > 0 ? (float)Math.Min(1, want / d) : 0;
                return new PointF(p[i].X + (p[i + 1].X - p[i].X) * k, p[i].Y + (p[i + 1].Y - p[i].Y) * k);
            }
            want -= d;
        }
        return p[^1];
    }

    void DrawDirection(Graphics g, DirectionGeom d)
    {
        var line = d.Line;
        using var tb = new SolidBrush(TextDark);
        string text = line.Title + ", " + (line.Current == Dir.Right ? d.RightText : d.LeftText);
        if (line.AuxRunning) text += $"  (ВСП смена: {Math.Ceiling(line.AuxTimer)} с)";
        g.DrawString(L.T(text), fSmallBold, tb, d.Pos, center);
        using var p = new Pen(TextDark, 3f) { CustomEndCap = new AdjustableArrowCap(5, 6) };
        if (line.Current == Dir.Right) g.DrawLine(p, d.ArrowX1, d.ArrowY, d.ArrowX2, d.ArrowY);
        else g.DrawLine(p, d.ArrowX2, d.ArrowY, d.ArrowX1, d.ArrowY);
    }

    // =================================================================
    //  ПОИСК ОБЪЕКТОВ ПОД МЫШЬЮ
    // =================================================================
    RailSignal SignalAt(PointF p)
    {
        foreach (var sg in G.Signals)
            if (SignalRect(sg).Contains(p)) return IL.Signals[sg.SignalId];
        return null;
    }

    RailSwitch SwitchAt(PointF p)
    {
        foreach (var (_, (pt, swId)) in G.SwitchLabels)
            if (Math.Abs(p.X - pt.X) < 18 && Math.Abs(p.Y - pt.Y) < 13)
                return IL.Switches[swId];
        return null;
    }

    TrackSection SectionAt(PointF p)
    {
        string best = null;
        float bestD = 10f;
        foreach (var piece in G.Pieces)
            for (int i = 0; i < piece.Pts.Length - 1; i++)
            {
                float d = DistToSeg(p, piece.Pts[i], piece.Pts[i + 1]);
                if (d < bestD) { bestD = d; best = piece.SectionId; }
            }
        return best == null ? null : IL.Sections[best];
    }

    static float DistToSeg(PointF p, PointF a, PointF b)
    {
        float dx = b.X - a.X, dy = b.Y - a.Y;
        float len2 = dx * dx + dy * dy;
        float t = len2 == 0 ? 0 : ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2;
        t = Math.Clamp(t, 0f, 1f);
        float cx = a.X + t * dx, cy = a.Y + t * dy;
        return MathF.Sqrt((p.X - cx) * (p.X - cx) + (p.Y - cy) * (p.Y - cy));
    }

    // =================================================================
    //  МЫШЬ
    // =================================================================
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var p = ToDesign(e.Location);
        string text = "";
        var sig = SignalAt(p);
        var sw = sig == null ? SwitchAt(p) : null;
        var sec = sig == null && sw == null ? SectionAt(p) : null;
        var train = sig == null && sw == null ? TrainAt(p, sec) : null;
        var hint = ShuntUi.HintAt(hintRects, p);   // [ДОБАВЛЕНО 26.11.2026]

        if (hint != null)
            text = ShuntUi.HintTip(hint.Value);
        else if (train != null)
            text = $"Поезд №{train.Number}, {train.ModeText}{RadioUi.TrainHint(train)}, едет {(train.Dir == Dir.Right ? "→" : "←")}" +
                   $"{(train.Waiting.Length > 0 ? ", " + train.Waiting : "")}. ПКМ — меню поезда (радиосвязь, номер, бланк)";
        else if (sig != null)
            text = $"{sig.Title}. Сейчас: {AspectInfo.Short(sig.Aspect)}. {AspectInfo.Meaning(sig.Aspect)}";
        else if (sw != null)
            text = $"Стрелка {sw.Label} ({sw.Title}): {(sw.ShownPlus ? "плюс (прямо)" : "минус (на отклонение)")}" +
                   $"{(sw.Controlled ? "" : sw.MoveTimer > 0 ? ", переводится" : ", нет контроля")}{(sw.Locked ? ", заперта" : "")}" +
                   (PanelUi.Marks(sw).Length > 0 ? $". Пометки: {PanelUi.Marks(sw)} (К — колпачок, З — заслонка, Л — замок, В — выключена, М — макет)" : "");
        else if (sec != null)
            text = $"{sec.Label} — {sec.Title}: {(sec.Occupied ? "ЗАНЯТ" : "свободен")}" +
                   $"{(sec.LockedBy != null ? $", замкнут в маршруте {sec.LockedBy.Name}" : "")}" +
                   RadioUi.SectionHint(sec);   // [ДОБАВЛЕНО 23.10.2026, этап 4]

        Cursor = hint != null || sig != null || sw != null || (selected != null && sec != null) ? Cursors.Hand : Cursors.Default;
        if (text != hoverText) { hoverText = text; Invalidate(); }
        object now = (object)sig ?? (object)sw ?? sec;      // [ДОБАВЛЕНО 28.10.2026] для ЖИ: на чём задержалась мышь
        if (!Equals(now, hoverObj)) { CommitPointed(); hoverObj = now; hoverSince = DateTime.Now; }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (PanelUi.ShowSwitchPositions && MouseButtons == MouseButtons.None) { PanelUi.ShowSwitchPositions = false; ModelHost.MarkDirty(); }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        CommitPointed();
        if (hoverText.Length > 0) { hoverText = ""; Invalidate(); }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        // [ДОБАВЛЕНО 21.10.2026, этап 6] Е13: обе кнопки мыши — контроль положения всех стрелок
        if (MouseButtons == (MouseButtons.Left | MouseButtons.Right))
        {
            PanelUi.ShowSwitchPositions = true;
            ModelHost.MarkDirty();
            return;
        }
        var p = ToDesign(e.Location);
        // [ДОБАВЛЕНО 26.11.2026] клик по подсказке «Прицепиться» / «Отцепиться…» у маневрового
        if (e.Button == MouseButtons.Left && ShuntUi.HintAt(hintRects, p) is { } hint) { ShuntUi.HintClick(hint, this, e.Location); return; }
        var sig = SignalAt(p);
        var sw = sig == null ? SwitchAt(p) : null;
        if (((object)sig ?? (object)sw ?? SectionAt(p)) is { } clicked) Pointed?.Invoke(clicked);   // [ДОБАВЛЕНО 28.10.2026] клик = «показал»

        if (e.Button == MouseButtons.Left)
        {
            if (sw != null) { IL.ToggleSwitch(sw); return; }
            if (sig != null) { SelectSignal(sig); return; }
            if (selected != null)
            {
                var sec = SectionAt(p);
                if (sec != null) SelectTarget(sec);
            }
        }
        else if (e.Button == MouseButtons.Right)
        {
            if (sig != null) { SignalMenu(sig).Show(this, e.Location); return; }
            if (sw != null) { SwitchMenu(sw).Show(this, e.Location); return; }
            var sec = SectionAt(p);
            var train = TrainAt(p, sec);
            if (train != null) { TrainMenu(train, sec).Show(this, e.Location); return; }
            if (sec != null) SectionMenu(sec).Show(this, e.Location);   // [ИЗМЕНЕНО 20.10.2026, этап 3] было: сразу занять / освободить
        }
    }

    /// <summary>Нажатый светофор начала (кнопочный пульт подсвечивает его кнопку).</summary>
    public RailSignal Selected => selected;

    // [ИЗМЕНЕНО 28.10.2026] public — кнопки светофоров кнопочного пульта (Ui/ClassicPanel.cs) работают как клик по схеме
    public void SelectSignal(RailSignal s)
    {
        if (selected == null)
        {
            if (!IL.Routes.Any(r => r.Start == s))
            {
                if (s.Remote != null)
                {
                    IL.Say($"{s.Label} — показание задаёт соседняя станция по сети (связь диспетчеров).", LogKind.Refuse);
                    return;
                }
                IL.Say(s.Kind switch
                {
                    SignalKind.Automatic => $"{s.Label} — проходной светофор автоблокировки, работает сам.",
                    SignalKind.Neighbor => $"{s.Label} — светофор соседней станции. Открыть его может только её дежурный (ПКМ → имитация).",
                    _ => $"От светофора {s.Label} маршрутов нет."
                }, LogKind.Refuse);
                return;
            }
            selected = s;
            bool shunt = ShuntMode();
            // [ИЗМЕНЕНО 09.11.2026] в рабочем режиме кнопок ПОЕЗДНЫЕ / МАНЕВРОВЫЕ нет — показываем маршруты обоих видов
            bool any = UiSettings.Mode == UiMode.Work;
            var ends = IL.Routes.Where(r => r.Start == s && (any || r.Shunting == shunt)).Select(r => r.Name).ToList();
            if (ends.Count == 0) ends = IL.Routes.Where(r => r.Start == s).Select(r => r.Name).ToList();
            IL.Say($"Выбран {s.Label}. Кликните светофор конца или путь назначения. Возможные маршруты: {string.Join("; ", ends)}");
            Invalidate();
            return;
        }
        if (selected == s)
        {
            selected = null;
            IL.Say("Выбор маршрута отменён");
            Invalidate();
            return;
        }
        SelectTarget(s);
    }

    /// <summary>Второй клик набора: светофор конца или путь назначения (public — для кнопочного пульта).</summary>
    public void SelectTarget(object target)
    {
        var from = selected;
        if (from == null) return;
        selected = null;
        var route = AkzhtLayout.Find(IL.Routes, from, target, ShuntMode());
        if (route == null)
        {
            string t = target is RailSignal sg ? sg.Label : ((TrackSection)target).Label;
            IL.Say($"Маршрута от {from.Label} до {t} нет", LogKind.Refuse);
            Invalidate();
            return;
        }
        if (route.Active) IL.CancelRoute(route);
        else IL.SetRoute(route);
        Invalidate();
    }

    /// <summary>[ДОБАВЛЕНО 20.10.2026] Кнопка «Отмена набора»: сбросить нажатый светофор начала (как на пульте ЭЦ).</summary>
    public void CancelSelection()
    {
        if (selected == null) { IL.Say("Набор маршрута не начат — отменять нечего", LogKind.Refuse); return; }
        IL.Say($"Отмена набора: светофор {selected.Label} сброшен");
        ClearSelection();
    }

    public void ClearSelection()
    {
        selected = null;
        Invalidate();
    }

    // ---------------------- контекстные меню ----------------------
    ContextMenuStrip SignalMenu(RailSignal s)
    {
        var m = new ContextMenuStrip();
        m.Items.Add(new ToolStripMenuItem($"{s.Label}: {AspectInfo.Short(s.Aspect)}") { Enabled = false });
        m.Items.Add(new ToolStripSeparator());

        if (s.Kind == SignalKind.Controlled)
        {
            foreach (var r in IL.Routes.Where(r => r.Start == s))
            {
                var route = r;
                string kind = route.Shunting ? "маневровый" : "поездной";
                if (route.Active) m.Items.Add($"Отменить: {route.Name} ({kind})", null, (_, _) => IL.CancelRoute(route));
                else m.Items.Add($"Задать: {route.Name} ({kind})", null, (_, _) => IL.SetRoute(route));
            }
            if (s.Has("white") && !s.IsShuntOnly && s.Lamps.Contains("yellow1"))
            {
                m.Items.Add(new ToolStripSeparator());
                if (s.InviteOn) m.Items.Add("Погасить пригласительный", null, (_, _) => IL.CancelInvite(s, "погашен дежурным"));
                else m.Items.Add("Пригласительный сигнал…", null, (_, _) => AskInvite(this, s));
            }
        }
        else if (s.Remote != null)
        {
            m.Items.Add(new ToolStripMenuItem("Показание приходит по сети от соседней станции") { Enabled = false });
        }
        else if (s.Kind == SignalKind.Neighbor)
        {
            m.Items.Add(s.NeighborOpen ? "Имитация: соседняя станция закрывает входной" : "Имитация: соседняя станция открывает входной (принимает поезд)",
                null, (_, _) =>
                {
                    s.NeighborOpen = !s.NeighborOpen;
                    IL.Say($"Имитация: соседняя станция {(s.NeighborOpen ? "открыла" : "закрыла")} входной {s.Label}");
                    IL.NotifyChanged();
                });
        }
        else
        {
            m.Items.Add(new ToolStripMenuItem("Проходной — работает автоматически по занятости") { Enabled = false });
        }
        AddFaultItem(m, "S:" + s.Id);
        return m;
    }

    /// <summary>[ДОБАВЛЕНО 20.10.2026, этап 3] «Неисправность…» — окно журнала осмотра ДУ-46 по объекту (как в тренажёре ДСП).</summary>
    static void AddFaultItem(ContextMenuStrip m, string obj)
    {
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add("Неисправность… (журнал ДУ-46)", null, (_, _) => Du46Ui.Open(obj));
    }

    /// <summary>[ДОБАВЛЕНО 20.10.2026, этап 3] ПКМ по участку: занятость вручную (имитация) и «Неисправность…».</summary>
    ContextMenuStrip SectionMenu(TrackSection sec)
    {
        var m = new ContextMenuStrip();
        m.Items.Add(new ToolStripMenuItem($"Участок {sec.Label}: {(sec.Occupied ? "занят" : "свободен")}") { Enabled = false });
        m.Items.Add(new ToolStripSeparator());
        // [ИЗМЕНЕНО 28.10.2026] ручная занятость — не во всех режимах интерфейса (освободить можно всегда)
        if (UiSettings.Show(UiSettings.ManualOcc) || sec.ManualOcc)
            m.Items.Add(sec.ManualOcc ? "Освободить вручную (имитация)" : "Занять вручную (имитация)", null, (_, _) =>
            {
                sec.ManualOcc = !sec.ManualOcc;
                IL.Say($"Участок {sec.Label} {(sec.ManualOcc ? "занят (вручную)" : "освобождён (вручную)")}");
                IL.NotifyChanged();
            });
        // [ДОБАВЛЕНО 18.11.2026] виртуальный поезд — в любом режиме интерфейса (и в рабочем, и в павлодарском)
        if (!sec.Occupied)
        {
            var put = new ToolStripMenuItem("Поставить виртуальный поезд");
            put.DropDownItems.Add("← головой влево", null, (_, _) => ModelHost.Model.Trains.Spawn(sec, Dir.Left));
            put.DropDownItems.Add("головой вправо →", null, (_, _) => ModelHost.Model.Trains.Spawn(sec, Dir.Right));
            put.DropDownItems.Add(new ToolStripSeparator());
            put.DropDownItems.Add("маневровый ←", null, (_, _) => ModelHost.Model.Trains.Spawn(sec, Dir.Left, true));
            put.DropDownItems.Add("маневровый →", null, (_, _) => ModelHost.Model.Trains.Spawn(sec, Dir.Right, true));
            m.Items.Add(put);
        }
        if (!sec.Occupied) ShuntUi.AddPlaceItems(m, sec);   // [ДОБАВЛЕНО 26.11.2026] локомотив, грузовой и пассажирский вагоны
        RadioUi.AddSectionItems(m, sec, this);   // [ДОБАВЛЕНО 23.10.2026, этап 4] предупреждение / окно, поезд на макете
        AddFaultItem(m, "P:" + sec.Id);
        return m;
    }

    /// <summary>Поезд под мышью: по его ярлыку или по участку, на котором он стоит.</summary>
    VirtualTrain TrainAt(PointF p, TrackSection sec)
    {
        foreach (var (t, r) in trainRects)
            if (r.Contains(p) && ModelHost.Model.Trains.Trains.Contains(t)) return t;
        return sec != null ? ModelHost.Model.Trains.At(sec) : null;
    }

    /// <summary>[ДОБАВЛЕНО 20.10.2026, правки преподавателя] ПКМ по поезду: развернуть, сменить режим.</summary>
    ContextMenuStrip TrainMenu(VirtualTrain t, TrackSection sec)
    {
        if (t.NoLoco) return ShuntUi.WagonGroupMenu(t, this);   // [ДОБАВЛЕНО 23.10.2026, этап 7] отцепленные вагоны
        var sim = ModelHost.Model.Trains;
        var m = new ContextMenuStrip();
        m.Items.Add(new ToolStripMenuItem($"Поезд №{t.Number}: {t.ModeText}, едет {(t.Dir == Dir.Right ? "→" : "←")}") { Enabled = false });
        m.Items.Add(new ToolStripSeparator());
        // [ИЗМЕНЕНО 18.11.2026] виртуальным поездом управляем в любом режиме; ручная занятость — по-прежнему по «Параметрам»
        bool virt = UiSettings.Show(UiSettings.ManualOcc);
        // [ИЗМЕНЕНО 26.11.2026, третья правка] «Развернуть» → «Сменить направление»: развернуть поезд физически нельзя,
        // меняется направление движения этого поезда (локомотив тянул — теперь толкает)
        m.Items.Add($"Сменить направление (ехать {(t.Dir == Dir.Right ? "←" : "→")})", null, (_, _) => sim.Reverse(t));
        m.Items.Add(t.Shunting ? "Сделать поездным" : "Сделать маневровым", null, (_, _) => sim.SetShunting(t, !t.Shunting));
        if (sec != null && (virt || sec.ManualOcc))
        {
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(sec.ManualOcc ? $"Освободить участок {sec.Label} (вручную)" : $"Занять участок {sec.Label} (вручную)", null, (_, _) =>
            {
                sec.ManualOcc = !sec.ManualOcc;
                IL.Say($"Участок {sec.Label} {(sec.ManualOcc ? "занят (вручную)" : "освобождён (вручную)")}");
                IL.NotifyChanged();
            });
        }
        ShuntUi.AddLocoItems(m, t, this);   // [ДОБАВЛЕНО 26.11.2026] ехать / остановиться, прицепиться, отцепиться
        RadioUi.AddTrainItems(m, t, this);   // [ДОБАВЛЕНО 23.10.2026, этап 4] номер и индекс, радиосвязь, предупреждение, бланк
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add("Неисправность… (журнал ДУ-46)", null, (_, _) => Du46Ui.Open("T:" + t.Number));
        m.Items.Add(new ToolStripSeparator());   // [ДОБАВЛЕНО 27.11.2026] убрать этот поезд со схемы
        m.Items.Add($"Убрать поезд №{t.Number} со схемы", null, (_, _) => sim.Remove(t));
        return m;
    }

    ContextMenuStrip SwitchMenu(RailSwitch sw)
    {
        var m = new ContextMenuStrip();
        m.Items.Add(new ToolStripMenuItem($"Стрелка {sw.Label}: {(sw.ShownPlus ? "плюс" : "минус")}") { Enabled = false });
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add("Перевести", null, (_, _) => IL.ToggleSwitch(sw));
        m.Items.Add("Вспомогательный перевод…", null, (_, _) => AskAuxSwitch(this, sw));
        PanelUi.AddSwitchItems(m, sw, this);          // [ДОБАВЛЕНО 21.10.2026, этап 6] колпачок, курбель, выключение, макет
        AddFaultItem(m, "W:" + sw.Id);
        return m;
    }

    // ---------------------- подтверждения (как у реального ДСП) ----------------------
    public static void AskInvite(IWin32Window owner, RailSignal s)
    {
        var res = MessageBox.Show(owner,
            $"Открыть ПРИГЛАСИТЕЛЬНЫЙ сигнал на светофоре {s.Label}?\n\n" +
            "Пригласительный открывают, когда обычный сигнал открыть нельзя (например, неисправна рельсовая цепь).\n" +
            "Дежурный обязан лично убедиться, что маршрут свободен и стрелки стоят правильно.\n" +
            "Поезд проследует со скоростью не более 20 км/ч.",
            "Ответственная команда", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning);
        if (res == DialogResult.OK) IL.SetInvite(s);
    }

    public static void AskAuxSwitch(IWin32Window owner, RailSwitch sw)
    {
        var res = MessageBox.Show(owner,
            $"ВСПОМОГАТЕЛЬНЫЙ перевод стрелки {sw.Label}?\n\n" +
            "Применяется только при ложной занятости стрелочного участка.\n" +
            "Дежурный обязан лично убедиться, что на стрелке нет подвижного состава.\n" +
            "Команда записывается в журнал.",
            "Ответственная команда", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning);
        if (res == DialogResult.OK) IL.ToggleSwitch(sw, aux: true);
    }
}
