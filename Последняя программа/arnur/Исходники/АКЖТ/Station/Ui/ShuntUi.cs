using StationApp.Core;
using StationApp.Model;

namespace StationApp.Ui;

// =====================================================================
//  ОКНА МАНЕВРОВОЙ РАБОТЫ, ПНП И ВОССТАНОВИТЕЛЬНОГО ПОЕЗДА  [ДОБАВЛЕНО 23.10.2026, этап 7]
//  Файл ОДИНАКОВЫЙ в программах АКЖТ и Алгабаса. Логика — Core/Shunting.cs, Core/Recovery.cs.
//   • «Маневровая работа» (рис. 17–21 части 3): вагоны состава, башмак, закреплён / не закреплён, осмотр,
//     расцеп / сцеп, формирование; «Натурный лист» — то же окно без кнопок;
//   • ПНП: «Положение на ПНП» (фронты), «Задание на маневровую работу» (к подаче / к уборке), журнал сообщений;
//   • «Вызов восстановительного поезда к поезду №…».
// =====================================================================

public static class ShuntUi
{
    static readonly Dictionary<string, Form> open = new();

    static void Show(Control owner, string key, Func<Form> make)
    {
        if (!open.TryGetValue(key, out var f) || f.IsDisposed)
        {
            open[key] = f = make();
            f.Show(owner.FindForm());
        }
        if (f.WindowState == FormWindowState.Minimized) f.WindowState = FormWindowState.Normal;
        f.BringToFront();
        f.Activate();
    }

    public static void OpenShunt(VirtualTrain t, Control owner, bool readOnly = false) =>
        Show(owner, $"shunt{t.Number}{readOnly}", () => new ShuntForm(t, readOnly));

    public static void OpenPnp(Pnp p, Control owner) => Show(owner, "pnp" + p.Name, () => new PnpWindow(p));
    public static void OpenPnpLog(Pnp p, Control owner) => Show(owner, "pnplog" + p.Name, () => new PnpLogWindow(p));

    public static void OpenPnpTask(Pnp p, Control owner)
    {
        if (p.Loco == null) { MessageBox.Show(owner.FindForm(), $"На ПНП «{p.Name}» нет локомотива. Подайте маневровый состав в тупик ПНП.", "ПНП"); return; }
        using var f = new PnpTaskForm(p);
        f.ShowDialog(owner.FindForm());
    }

    public static void AskRecovery(VirtualTrain victim, Control owner)
    {
        using var f = new RecoveryForm(victim);
        f.ShowDialog(owner.FindForm());
    }

    /// <summary>Меню ПНП (кнопка на пульте, ПКМ по тупику ПНП).</summary>
    public static void AddPnpItems(ToolStripItemCollection items, Pnp p, Control owner)
    {
        items.Add(p.Notified ? "Уведомление отправлено" : "Уведомление о маневровой работе", null, (_, _) =>
        {
            if (p.Notified) return;
            if (MessageBox.Show(owner.FindForm(), "Уведомить ПНП о предстоящей маневровой работе на их территории?", $"ПНП «{p.Name}»",
                                MessageBoxButtons.YesNo) == DialogResult.Yes) Shunting.Notify(p);
        });
        items.Add("Положение на ПНП…", null, (_, _) => OpenPnp(p, owner));
        items.Add(new ToolStripMenuItem("Маневровая работа на ПНП…", null, (_, _) => OpenPnpTask(p, owner)) { Enabled = p.Loco != null });
        items.Add("Журнал сообщений ПНП…", null, (_, _) => OpenPnpLog(p, owner));
    }

    /// <summary>ПКМ по отцепленным вагонам.</summary>
    public static ContextMenuStrip WagonGroupMenu(VirtualTrain g, Control owner)
    {
        var m = new ContextMenuStrip();
        int have = g.Consist.Count(w => w.Shoe), need = Shunting.ShoesNeeded(g.Consist.Count);
        m.Items.Add(new ToolStripMenuItem($"Вагоны без локомотива на {g.Head?.Label}: {g.Consist.Count}, башмаков {have} из {need}") { Enabled = false });
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add("Натурный лист, тормозные башмаки…", null, (_, _) => OpenShunt(g, owner));
        // [ДОБАВЛЕНО 26.11.2026] добавить вагон к этим, убрать поставленные вагоны
        if (g.Head is { } at)
        {
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Добавить грузовой вагон", null, (_, _) => Shunting.PlaceWagon(at, false));
            m.Items.Add("Добавить пассажирский вагон", null, (_, _) => Shunting.PlaceWagon(at, true));
            // [ДОБАВЛЕНО 26.11.2026, третья правка] подсекции: локомотив на этот же участок, если хватает длины
            if (ModelHost.Model.Trains.OnlyWagons(at) && ModelHost.Model.Trains.SlotsFree(at) >= ModelHost.Model.Trains.LocoSlots)
            {
                m.Items.Add("Поставить локомотив сюда ←", null, (_, _) => Shunting.PlaceLoco(at, Dir.Left));
                m.Items.Add("Поставить локомотив сюда →", null, (_, _) => Shunting.PlaceLoco(at, Dir.Right));
            }
            m.Items.Add("Убрать вагоны со схемы", null, (_, _) => Shunting.RemoveGroup(g));
        }
        return m;
    }

    // =================================================================
    //  [ДОБАВЛЕНО 26.11.2026] ЛОКОМОТИВЫ И ВАГОНЫ НА СХЕМЕ, ПОДСКАЗКИ «ПРИЦЕПИТЬСЯ» / «ОТЦЕПИТЬСЯ»
    //  Схема (Ui/SchemePanel.cs; у АКЖТ — свой SchemePanel.cs) зовёт отсюда: AddPlaceItems — ПКМ по свободному участку,
    //  AddLocoItems — ПКМ по маневровому, DrawWagonStrip и DrawHints — при рисовании поездов, HintAt и HintClick — мышь.
    // =================================================================

    /// <summary>Какая подсказка: прицепиться к вагонам, отцепиться, [ДОБАВЛЕНО 26.11.2026, вторая правка] прицепить вагоны к поезду.</summary>
    public enum HintKind { Couple, Uncouple, ToTrain }

    /// <summary>Подсказка на схеме у ярлыка локомотива и где она нарисована.</summary>
    public record struct Hint(VirtualTrain Train, HintKind Kind, RectangleF Rect);

    /// <summary>[ДОБАВЛЕНО 26.11.2026, третья правка] Длина подсекции (одна единица — локомотив или вагон) в точках схемы.
    /// [ИЗМЕНЕНО 27.11.2026] было 50 (тупик 6П АКЖТ — 2, путь II — 11), стало 20 — подобрано на макете АКЖТ:
    /// тупик 6П — 6, путь II — 29, стрелочные — 5–8; у Алгабаса пути станции — около 30, тупик М6Т — 5
    /// (у Алгабаса — с 30.11.2026). В «Станции по схеме» клетка редактора — 70 точек.</summary>
    public const float SlotLength = 20;

    /// <summary>Сколько подсекций в участке — по длине его кусков на схеме (стрелочный — по прямой ветке); 0 — участка нет на схеме.</summary>
    public static int SlotsByGeometry(TrackSection s, SchemeGeometry geo)
    {
        double straight = 0, all = 0;
        foreach (var p in geo.Pieces.Where(p => p.SectionId == s.Id))
        {
            double len = 0;
            for (int i = 0; i < p.Pts.Length - 1; i++)
                len += Math.Sqrt((p.Pts[i + 1].X - p.Pts[i].X) * (p.Pts[i + 1].X - p.Pts[i].X) + (p.Pts[i + 1].Y - p.Pts[i].Y) * (p.Pts[i + 1].Y - p.Pts[i].Y));
            all += len;
            if (p.SwitchId == null || p.StraightBranch) straight += len;
        }
        double l = straight > 0 ? straight : all;
        return l <= 0 ? 0 : Math.Clamp((int)Math.Round(l / SlotLength), 1, 40);
    }

    /// <summary>Для TrainSim.SectionSlots: подсекции по схемам программы (первая, где участок нарисован).</summary>
    public static Func<TrackSection, int> SlotsBy(params Func<SchemeGeometry>[] geos) =>
        s => geos.Select(g => g() is { } geo ? SlotsByGeometry(s, geo) : 0).FirstOrDefault(n => n > 0);

    // ---- [ДОБАВЛЕНО 27.11.2026] подсекции на схеме: красным — только занятая часть участка ----

    /// <summary>Участок занят только маневровыми и отцепленными вагонами (они стоят) и не целиком: какая доля занята
    /// (frac), с какого конца (from: упор тупика, иначе сторона вагонов, иначе голова локомотива), сколько подсекций.
    /// Поезд, ручная / ложная занятость, датчик, сосед, проход участка — участок целиком (false).</summary>
    public static bool PartOccupied(TrackSection s, out float frac, out Dir from, out int cap, TrainSim sim = null)
    {
        frac = 1; from = Dir.Right; cap = 0;
        sim ??= ModelHost.Model?.Trains;
        if (sim == null || s.TrainCount == 0 || s.ManualOcc || s.FaultOcc || s.HwOcc || s.RemoteOcc) return false;
        var here = sim.Trains.Where(t => t.Cells.Contains(s)).ToList();
        // [ИЗМЕНЕНО 27.11.2026] и локомотив, сделанный поездным (категория «локомотив»): его длина известна
        if (here.Count == 0 || here.Any(t => !t.NoLoco && (!(t.Shunting || t.Category == "локомотив") || t.Cells.Count > 1 || t.Leaving))) return false;
        cap = sim.Capacity(s);
        int used = sim.SlotsUsed(s);
        if (cap <= 1 || used >= cap) return false;
        frac = used / (float)cap;
        var g = here.FirstOrDefault(t => t.NoLoco && t.LeftBy != null);
        from = sim.Peek(s, Dir.Left)?.Buffer == true ? Dir.Left
             : sim.Peek(s, Dir.Right)?.Buffer == true ? Dir.Right
             : g != null ? g.LeftDir
             : here.FirstOrDefault(t => !t.NoLoco)?.Dir ?? Dir.Right;
        return true;
    }

    /// <summary>Нарисовать кусок участка с подсекциями: весь — цветом free, занятая часть — occ, деления подсекций.
    /// Только участок из одного куска без стрелки; false — не подходит, рисуйте как обычно.</summary>
    public static bool DrawPartOccupied(Graphics g, SchemeGeometry geo, TrackPiece p, TrackSection s, Color free, Color occ, float width)
    {
        if (p.SwitchId != null || p.Pts.Length < 2 || geo.Pieces.Count(x => x.SectionId == p.SectionId) != 1) return false;
        if (!PartOccupied(s, out float f, out var from, out int cap)) return false;
        bool startLeft = p.Pts[0].X <= p.Pts[^1].X;
        bool fromStart = (from == Dir.Left) == startLeft;
        using (var pen = new Pen(free, width)) g.DrawLines(pen, p.Pts);
        var part = fromStart ? LinePart(p.Pts, 0, f) : LinePart(p.Pts, 1 - f, 1);
        if (part.Length >= 2) using (var pen = new Pen(occ, width)) g.DrawLines(pen, part);
        using var tick = new Pen(Color.FromArgb(150, 40, 40, 40), 1.2f);
        for (int k = 1; k < cap; k++)
        {
            var seg = LinePart(p.Pts, k / (float)cap - 0.001f, k / (float)cap + 0.001f);
            if (seg.Length < 2) continue;
            float dx = seg[^1].X - seg[0].X, dy = seg[^1].Y - seg[0].Y, len = MathF.Sqrt(dx * dx + dy * dy);
            if (len <= 0) continue;
            float nx = -dy / len * (width / 2 + 2), ny = dx / len * (width / 2 + 2);
            g.DrawLine(tick, seg[0].X - nx, seg[0].Y - ny, seg[0].X + nx, seg[0].Y + ny);
        }
        return true;
    }

    /// <summary>Часть ломаной между долями её длины a и b (0 — начало, 1 — конец).</summary>
    public static PointF[] LinePart(PointF[] pts, float a, float b)
    {
        var lens = new float[pts.Length - 1];
        float total = 0;
        for (int i = 0; i < lens.Length; i++)
        {
            float dx = pts[i + 1].X - pts[i].X, dy = pts[i + 1].Y - pts[i].Y;
            lens[i] = MathF.Sqrt(dx * dx + dy * dy);
            total += lens[i];
        }
        if (total <= 0) return Array.Empty<PointF>();
        float da = Math.Clamp(a, 0, 1) * total, db = Math.Clamp(b, 0, 1) * total;
        var res = new List<PointF>();
        float acc = 0;
        for (int i = 0; i < lens.Length; i++)
        {
            float s0 = acc, s1 = acc + lens[i];
            acc = s1;
            if (s1 < da || s0 > db || lens[i] <= 0) continue;
            PointF At(float d) { float t = (d - s0) / lens[i]; return new PointF(pts[i].X + (pts[i + 1].X - pts[i].X) * t, pts[i].Y + (pts[i + 1].Y - pts[i].Y) * t); }
            if (res.Count == 0) res.Add(At(Math.Max(da, s0)));
            res.Add(At(Math.Min(db, s1)));
        }
        return res.ToArray();
    }

    /// <summary>ПКМ по свободному участку: «Поставить локомотив / вагон».</summary>
    public static void AddPlaceItems(ContextMenuStrip m, TrackSection sec)
    {
        var put = new ToolStripMenuItem("Поставить локомотив / вагон");
        put.DropDownItems.Add("локомотив ←", null, (_, _) => Shunting.PlaceLoco(sec, Dir.Left));
        put.DropDownItems.Add("локомотив →", null, (_, _) => Shunting.PlaceLoco(sec, Dir.Right));
        put.DropDownItems.Add(new ToolStripSeparator());
        put.DropDownItems.Add("грузовой вагон", null, (_, _) => Shunting.PlaceWagon(sec, false));
        put.DropDownItems.Add("пассажирский вагон", null, (_, _) => Shunting.PlaceWagon(sec, true));
        m.Items.Add(put);
    }

    /// <summary>ПКМ по маневровому: ехать / остановиться (по радиосвязи), прицепиться, отцепиться.</summary>
    public static void AddLocoItems(ContextMenuStrip m, VirtualTrain t, Control owner)
    {
        if (!Shunting.IsLoco(t)) return;   // [ИЗМЕНЕНО 30.11.2026] было !t.Shunting — и поездной локомотив
        m.Items.Add(new ToolStripSeparator());
        if (t.StopOrder) m.Items.Add("Ехать (по радиосвязи «Продолжайте движение»)", null, (_, _) => Radio.Go(t, t.Number));
        else m.Items.Add("Остановиться (по радиосвязи)", null, (_, _) => Radio.Stop(t, t.Number));
        // [ДОБАВЛЕНО 26.11.2026, третья правка] подсекции: вагон на участок к стоящему локомотиву, если хватает длины
        if (t.Head is { } at && t.Cells.Count == 1 && Shunting.Standing(t) && ModelHost.Model.Trains.SlotsFree(at) >= 1)
        {
            var put = new ToolStripMenuItem($"Поставить вагон на {at.Label} (рядом с локомотивом)");
            put.DropDownItems.Add("грузовой вагон", null, (_, _) => Shunting.PlaceWagon(at, false));
            put.DropDownItems.Add("пассажирский вагон", null, (_, _) => Shunting.PlaceWagon(at, true));
            m.Items.Add(put);
        }
        // [ДОБАВЛЕНО 02.12.2026] ручное управление: прицепку и отцепку вагонов делает только машинист (программа «Машинист»)
        if (ByDriver)
        {
            if (Shunting.CanCouple(t) || Shunting.CanAttach(t) || Shunting.CanUncouple(t))
                m.Items.Add(new ToolStripMenuItem("Прицепка и отцепка вагонов — у машиниста (ручное управление)") { Enabled = false });
            return;
        }
        if (Shunting.CanCouple(t)) m.Items.Add("Прицепиться к вагонам", null, (_, _) => Couple(t, owner));
        if (Shunting.CanAttach(t))   // [ДОБАВЛЕНО 26.11.2026, вторая правка]
            m.Items.Add($"Прицепить вагоны к поезду №{Shunting.TrainNear(t).Number}", null, (_, _) => Attach(t, owner));
        if (Shunting.CanUncouple(t))
        {
            var un = new ToolStripMenuItem("Отцепиться");
            FillUncouple(un.DropDownItems, t, owner);
            m.Items.Add(un);
        }
    }

    /// <summary>[ДОБАВЛЕНО 02.12.2026] Ручное управление включено (ДНЦ или «Параметры»): прицепка и отцепка вагонов —
    /// только у машиниста, у ДСП их нет (меню, подсказки на схеме, «Сцеп» / «Расцеп» в маневровых работах).</summary>
    public static bool ByDriver => StationApp.Core.Driver.Manual;
    public const string ByDriverWhy = "прицепку и отцепку вагонов выполняет машинист (ручное управление)";

    static void Couple(VirtualTrain t, Control owner)
    {
        var err = Shunting.Couple(t);
        if (err != null) { MessageBox.Show(owner.FindForm(), L.T("Нельзя: " + err), L.T("Маневровая работа")); return; }
        t.StopOrder = true;   // сцепились — стоит, ждёт указания «Ехать»
    }

    static void Attach(VirtualTrain t, Control owner)
    {
        var err = Shunting.AttachToTrain(t);
        if (err != null) MessageBox.Show(owner.FindForm(), L.T("Нельзя: " + err), L.T("Маневровая работа"));
    }

    /// <summary>Выбор вагона, с которого отцепить: вагоны от локомотива по порядку.</summary>
    static void FillUncouple(ToolStripItemCollection items, VirtualTrain t, Control owner)
    {
        items.Add(new ToolStripMenuItem($"Отцепить от №{t.Number} — с какого вагона (вагоны от локомотива):") { Enabled = false });
        items.Add(new ToolStripSeparator());
        for (int i = 0; i < t.Consist.Count; i++)
        {
            int idx = i;
            var w = t.Consist[i];
            int n = t.Consist.Count - i;
            items.Add($"с {i + 1}-го: {w.Number} ({Shunting.KindTitle(w.Kind)}) — отцепить {n} ваг.", null, (_, _) =>
            {
                var err = Shunting.Uncouple(t, idx);
                if (err != null) MessageBox.Show(owner.FindForm(), L.T("Нельзя: " + err), L.T("Маневровая работа"));
            });
        }
    }

    /// <summary>Полоска вагонов под ярлыком: коричневые — грузовые, зелёные — пассажирские (до 12, дальше «…»).
    /// [ИЗМЕНЕНО 26.11.2026, третья правка] у любого состава с натурным листом — и у поездного (было: только маневровый
    /// и отцепленные вагоны, и после «Сделать поездным» вагоны со схемы «пропадали», хотя оставались в составе).</summary>
    public static void DrawWagonStrip(Graphics g, VirtualTrain t, RectangleF label)
    {
        if (t.Consist.Count == 0) return;
        int n = Math.Min(t.Consist.Count, 12);
        const float w = 7, gap = 2, h = 5;
        float total = n * (w + gap) - gap + (t.Consist.Count > n ? 8 : 0);
        float x = label.X + label.Width / 2 - total / 2, y = label.Bottom + 1;
        using var fr = new SolidBrush(Color.FromArgb(150, 90, 40));
        using var ps = new SolidBrush(Color.FromArgb(30, 140, 60));
        using var pen = new Pen(Color.FromArgb(30, 30, 30), 1f);
        for (int i = 0; i < n; i++, x += w + gap)
        {
            g.FillRectangle(Shunting.IsPassenger(t.Consist[i]) ? ps : fr, x, y, w, h);
            g.DrawRectangle(pen, x, y, w, h);
        }
        if (t.Consist.Count > n)
            using (var db = new SolidBrush(Color.FromArgb(30, 30, 30))) g.FillRectangle(db, x, y + h - 2, 6, 2);
    }

    /// <summary>Подсказки справа от ярлыка маневрового: «Прицепиться» (стоит вплотную к вагонам), «Прицепить к поезду»
    /// (подал вагоны вплотную к поезду), «Отцепиться…» (стоит с вагонами).</summary>
    public static void DrawHints(Graphics g, VirtualTrain t, RectangleF label, Font font, List<Hint> into)
    {
        if (ByDriver) return;   // [ДОБАВЛЕНО 02.12.2026] прицепка / отцепка — у машиниста
        float x = label.Right + 4;
        foreach (var kind in new[] { HintKind.Couple, HintKind.ToTrain, HintKind.Uncouple })
        {
            if (!(kind switch { HintKind.Couple => Shunting.CanCouple(t), HintKind.ToTrain => Shunting.CanAttach(t), _ => Shunting.CanUncouple(t) })) continue;
            string text = L.T(kind switch { HintKind.Couple => "Прицепиться", HintKind.ToTrain => "Прицепить к поезду", _ => "Отцепиться…" });
            var size = g.MeasureString(text, font);
            var r = new RectangleF(x, label.Y, size.Width + 10, label.Height);
            using var back = new SolidBrush(kind == HintKind.Uncouple ? Color.FromArgb(255, 165, 70) : Color.FromArgb(255, 215, 0));
            using var pen = new Pen(Color.FromArgb(60, 40, 0), 1.5f);
            using var tb = new SolidBrush(Color.FromArgb(30, 20, 0));
            g.FillRectangle(back, r);
            g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
            g.DrawString(text, font, tb, r.X + 5, r.Y + (r.Height - size.Height) / 2);
            into.Add(new Hint(t, kind, r));
            x = r.Right + 4;
        }
    }

    /// <summary>[ДОБАВЛЕНО 27.11.2026] Метки слева от ярлыка поезда: «огр.» — ограждён, «ПТО» — осматривают, «осм.» — осмотрен.</summary>
    public static void DrawMarks(Graphics g, VirtualTrain t, RectangleF label, Font font)
    {
        if (t.NoLoco) return;
        var marks = new List<(string text, Color back)>();
        if (!t.Shunting && Shunting.IsLoco(t)) marks.Add(("лок.", Color.FromArgb(20, 110, 100)));   // [ДОБАВЛЕНО 30.11.2026] поездной локомотив
        if (t.Fenced) marks.Add(("огр.", Color.FromArgb(200, 30, 30)));
        if (t.InspectAsked && !t.Inspected) marks.Add(("ПТО", Color.FromArgb(40, 90, 200)));
        else if (t.Inspected) marks.Add(("осм.", Color.FromArgb(30, 130, 60)));
        float x = label.X - 4;
        using var tb = new SolidBrush(Color.White);
        foreach (var (text, back) in marks)
        {
            string s = L.T(text);
            var size = g.MeasureString(s, font);
            var r = new RectangleF(x - size.Width - 8, label.Y, size.Width + 8, label.Height);
            using var b = new SolidBrush(back);
            g.FillRectangle(b, r);
            g.DrawString(s, font, tb, r.X + 4, r.Y + (r.Height - size.Height) / 2);
            x = r.X - 3;
        }
    }

    public static Hint? HintAt(List<Hint> hints, PointF p)
    {
        foreach (var h in hints)
            if (h.Rect.Contains(p) && ModelHost.Model.Trains.Trains.Contains(h.Train)) return h;
        return null;
    }

    public static string HintTip(Hint h) => h.Kind switch
    {
        HintKind.Couple => $"Прицепить локомотив №{h.Train.Number} к вагонам рядом (локомотив стоит вплотную)",
        HintKind.ToTrain => $"Прицепить вагоны локомотива №{h.Train.Number} к хвосту поезда №{Shunting.TrainNear(h.Train)?.Number}: локомотив останется на пути поезда",
        _ => $"Отцепить вагоны от локомотива №{h.Train.Number}: выбрать вагон, с которого отцепить",
    };

    /// <summary>Клик по подсказке: прицепиться / прицепить к поезду сразу; отцепиться — меню выбора вагона у мыши.</summary>
    public static void HintClick(Hint h, Control owner, Point at)
    {
        if (ByDriver) return;   // [ДОБАВЛЕНО 02.12.2026] подсказка осталась с прошлой перерисовки
        if (h.Kind == HintKind.Couple) { Couple(h.Train, owner); return; }
        if (h.Kind == HintKind.ToTrain) { Attach(h.Train, owner); return; }
        var m = new ContextMenuStrip();
        FillUncouple(m.Items, h.Train, owner);
        m.Show(owner, at);
    }

    /// <summary>Надпись ПНП у тупика и две лампы: локомотив на ПНП (белая — стоит, синяя — работа), вагоны к уборке (жёлтая).</summary>
    public static void DrawPnp(Graphics g, IEnumerable<(string id, PointF[] pts)> pieces, Font font)
    {
        foreach (var p in Shunting.Pnps)
        {
            var pts = pieces.FirstOrDefault(x => x.id == p.Section.Id).pts;
            if (pts == null || pts.Length < 2) continue;
            var m = new PointF((pts[0].X + pts[^1].X) / 2, (pts[0].Y + pts[^1].Y) / 2);
            string text = L.T($"ПНП «{p.Name}»");
            var size = g.MeasureString(text, font);
            // [ИЗМЕНЕНО 09.11.2026] табличка ПНП — НАД путём (была под ним и наезжала на М10 и соседний путь), лампы — над табличкой
            // [ИЗМЕНЕНО 09.11.2026, вторая правка] ещё на высоту таблички выше — над тупиковым упором, не касаясь пути и упора
            var r = new RectangleF(m.X - size.Width / 2 - 6, m.Y - 12 - 2 * (size.Height + 4), size.Width + 12, size.Height + 4);
            using var pen = new Pen(Color.FromArgb(60, 60, 60), 1.5f);
            using var back = new SolidBrush(Color.FromArgb(245, 245, 235));
            using var tb = new SolidBrush(Color.FromArgb(40, 40, 40));
            g.FillRectangle(back, r);
            g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
            g.DrawString(text, font, tb, r.X + 6, r.Y + 2);
            var loco = p.Loco == null ? Color.FromArgb(90, 90, 90) : p.Working ? Color.FromArgb(60, 110, 255) : Color.White;
            var ready = p.HasReady ? Color.FromArgb(255, 210, 0) : Color.FromArgb(90, 90, 90);
            foreach (var (c, dx) in new[] { (loco, -10f), (ready, 10f) })
            {
                using var b = new SolidBrush(c);
                g.FillEllipse(b, r.X + r.Width / 2 + dx - 6, r.Y - 15, 12, 12);
                g.DrawEllipse(pen, r.X + r.Width / 2 + dx - 6, r.Y - 15, 12, 12);
            }
        }
    }

    internal static Button Btn(string text, int w = 0) => Du46Ui.Btn(text, w);
}

// ---------------------------------------------------------------------
//  Маневровая работа / натурный лист (рис. 16–21 части 3)
// ---------------------------------------------------------------------
class ShuntForm : Form
{
    readonly VirtualTrain train;
    readonly bool readOnly;
    readonly ListView list = new() { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = true, HideSelection = false };
    readonly Label info = new() { Dock = DockStyle.Top, Height = 46, Padding = new Padding(8, 4, 8, 0) };
    readonly Label status = new() { AutoSize = true, ForeColor = Color.DarkGreen, Margin = new Padding(8, 9, 0, 0) };
    readonly List<Button> actions = new();
    readonly System.Windows.Forms.Timer timer = new() { Interval = 700 };
    string last = "";

    public ShuntForm(VirtualTrain t, bool ro)
    {
        train = t;
        readOnly = ro;
        Text = ro ? $"Натурный лист: поезд №{t.Number}" : t.NoLoco ? $"Вагоны без локомотива на {t.Head?.Label}" : $"Маневровые работы для подвижной единицы №{t.Number}";
        Font = new Font("Segoe UI", 9.5f);
        Size = new Size(780, 600);
        MinimumSize = new Size(640, 420);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;

        foreach (var (c, w) in new[] { ("№", 40), ("Номер вагона", 110), ("Род", 100), ("Груз", 90), ("Назначение", 220), ("Башмак", 70) })
            list.Columns.Add(c, w);
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(4) };
        if (!ro)
        {
            Add(bar, "Башмак", () =>
            {
                var sel = Selected();
                if (sel.Count == 0) return "выберите вагон(ы)";
                foreach (var w in sel) Shunting.ToggleShoe(train, w);
                return null;
            });
            Add(bar, "Закреплён", () => Ok(Shunting.Report(train, true)));
            Add(bar, "Не закреплён", () => Ok(Shunting.Report(train, false)));
            if (!t.NoLoco)
            {
                Add(bar, "Осмотр", () => { Shunting.Inspect(train); return Ok("Состав предъявлен к осмотру — ждите сообщения осмотрщика (ПТО)"); });
                if (!ShuntUi.ByDriver)   // [ИЗМЕНЕНО 02.12.2026] в ручном управлении «Расцеп» и «Сцеп» — у машиниста
                Add(bar, "Расцеп (от выбранного)", () =>
                {
                    if (ShuntUi.ByDriver) return ShuntUi.ByDriverWhy;
                    int i = list.SelectedIndices.Count > 0 ? list.SelectedIndices[0] : -1;
                    if (i >= 0 && MessageBox.Show(this, $"Отцепить вагоны с {i + 1}-го по {train.Consist.Count}-й ({train.Consist.Count - i} ваг.)? Они останутся на {train.Cells[^1].Label}.",
                                                  Text, MessageBoxButtons.YesNo) != DialogResult.Yes) return "";
                    return Shunting.Uncouple(train, i);
                });
                if (!ShuntUi.ByDriver) Add(bar, "Сцеп", () => ShuntUi.ByDriver ? ShuntUi.ByDriverWhy : Shunting.Couple(train));
                Add(bar, "Формирование…", () =>
                {
                    using (var f = new TrainInfoForm(train)) if (f.ShowDialog(this) != DialogResult.OK) return "";
                    return Shunting.Form(train) ?? Ok($"Сформирован поезд №{train.Number}. Предъявите его к осмотру («Осмотр»).");
                });
            }
        }
        bar.Controls.Add(status);
        Controls.Add(list);
        Controls.Add(bar);
        Controls.Add(info);
        timer.Tick += (_, _) => Refill();
        timer.Start();
        FormClosed += (_, _) => timer.Dispose();
        Refill();
    }

    string Ok(string text) { status.ForeColor = Color.DarkGreen; status.Text = text; return null; }

    void Add(FlowLayoutPanel bar, string text, Func<string> act)
    {
        var b = ShuntUi.Btn(text);
        b.Click += (_, _) =>
        {
            var err = act();
            if (err == null) { Refill(true); return; }
            if (err.Length == 0) return;
            status.ForeColor = Color.DarkRed;
            status.Text = err;
        };
        actions.Add(b);
        bar.Controls.Add(b);
    }

    List<Wagon> Selected() => list.SelectedItems.Cast<ListViewItem>().Select(i => (Wagon)i.Tag).ToList();

    void Refill(bool force = false)
    {
        if (IsDisposed) return;
        bool gone = !ModelHost.Model.Trains.Trains.Contains(train);
        int have = train.Consist.Count(w => w.Shoe), need = Shunting.ShoesNeeded(train.Consist.Count);
        // каждый кусок — свой шаблон перевода (склеенная строка переводилась бы плохо)
        string who = train.NoLoco ? L.F("Вагоны без локомотива на {0}", train.Head?.Label)
                   : L.F(train.Shunting ? "Маневровый №{0} на {1}" : "Поезд №{0} на {1}", train.Number, train.Head?.Label);
        info.Text = gone ? L.T("Подвижной единицы больше нет на станции (уехала или сцеплена с локомотивом).")
            : who + (train.Waiting.Length > 0 ? " — " + L.T(train.Waiting) : "") + "\n" + Shunting.Summary(train.Consist, true) + ". " +
              L.F("Тормозных башмаков: {0}, норма {1} (1 на {2} ваг.)", have, need, Shunting.NormWagonsPerShoe) +
              (train.Inspected ? L.T(". Осмотрен ПТО") : train.InspectAsked ? L.T(". Предъявлен к осмотру") : "");
        foreach (var b in actions) b.Enabled = !gone;
        string sig = string.Join(",", train.Consist.Select(w => w.Number + w.Shoe + w.Done)) + info.Text;
        if (!force && sig == last) return;
        last = sig;
        var sel = Selected();
        list.BeginUpdate();
        list.Items.Clear();
        int i = 0;
        foreach (var w in train.Consist)
        {
            // [ИЗМЕНЕНО 26.11.2026] у пассажирского вагона графа «Груз» — прочерк
            var it = new ListViewItem(new[] { (++i).ToString(), w.Number, Shunting.KindTitle(w.Kind),
                                              Shunting.IsPassenger(w) ? "—" : w.Loaded ? "гружёный" : "порожний", w.State, w.Shoe ? "Б" : "" }) { Tag = w };
            if (w.Shoe) it.ForeColor = Color.DarkRed;
            else if (w.Dest.Length > 0 && !w.Done) it.ForeColor = Color.FromArgb(20, 60, 150);
            else if (w.Done) it.ForeColor = Color.DarkGreen;
            it.Selected = sel.Contains(w);
            list.Items.Add(it);
        }
        list.EndUpdate();
    }
}

// ---------------------------------------------------------------------
//  Положение на ПНП (рис. 4 и 11 части 3)
// ---------------------------------------------------------------------
class PnpWindow : Form
{
    readonly Pnp pnp;
    readonly ListView list = new() { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = true };
    readonly Label head = new() { Dock = DockStyle.Top, Height = 40, Padding = new Padding(8, 6, 8, 0), Font = new Font("Segoe UI", 10f, FontStyle.Bold) };
    readonly System.Windows.Forms.Timer timer = new() { Interval = 1000 };

    public PnpWindow(Pnp p)
    {
        pnp = p;
        Text = $"Положение на ПНП «{p.Name}» ст. {DispatchLink.StationName}";
        Font = new Font("Segoe UI", 9.5f);
        Size = new Size(820, 420);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        foreach (var (c, w) in new[] { ("Фронт", 110), ("Вместимость", 90), ("Выгрузка / погрузка", 230), ("Окончание операций", 130), ("К уборке", 220) })
            list.Columns.Add(c, w);
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(6) };
        var chk = new CheckBox { Text = "Сообщать по готовности вагонов к уборке", Checked = p.ReportReady, AutoSize = true, Margin = new Padding(3, 8, 12, 3) };
        chk.CheckedChanged += (_, _) => p.ReportReady = chk.Checked;
        var bNotice = ShuntUi.Btn("Уведомление");
        bNotice.Click += (_, _) => { if (!p.Notified) Shunting.Notify(p); };
        var bWork = ShuntUi.Btn("Маневровая работа…");
        bWork.Click += (_, _) => ShuntUi.OpenPnpTask(p, this);
        var bLog = ShuntUi.Btn("Журнал");
        bLog.Click += (_, _) => ShuntUi.OpenPnpLog(p, this);
        var bClose = ShuntUi.Btn("Закрыть");
        bClose.Click += (_, _) => Close();
        bottom.Controls.AddRange(new Control[] { chk, bNotice, bWork, bLog, bClose });
        Controls.Add(list);
        Controls.Add(head);
        Controls.Add(bottom);
        timer.Tick += (_, _) => { Refill(); bWork.Enabled = p.Loco != null; bNotice.Enabled = !p.Notified; };
        timer.Start();
        FormClosed += (_, _) => timer.Dispose();
        Refill();
        bWork.Enabled = p.Loco != null;
        bNotice.Enabled = !p.Notified;
    }

    void Refill()
    {
        if (IsDisposed) return;
        var p = pnp;
        head.Text = $"Локомотив на ПНП: {(p.Loco == null ? "нет" : $"№{p.Loco.Number}" + (p.Working ? $", маневровая работа до {Training.Fmt(p.WorkUntil)[..5]}" : ""))}" +
                    $"    Уведомление: {(p.Notified ? "отправлено" : "нет")}    Подано {p.Supplied}, убрано {p.Removed}";
        list.BeginUpdate();
        list.Items.Clear();
        foreach (var f in p.Fronts)
        {
            var under = f.Wagons.Where(w => !w.Done).ToList();
            var ready = f.Ready.ToList();
            list.Items.Add(new ListViewItem(new[]
            {
                f.Title, $"{f.Wagons.Count} из {PnpFront.Capacity}",
                under.Count == 0 ? "—" : $"{under.Count} ваг.: {string.Join(", ", under.Select(w => w.Loaded ? "выгрузка" : "погрузка").Distinct())}",
                f.Busy ? Training.Fmt(f.OpUntil)[..5] : "—",
                ready.Count == 0 ? "—" : Shunting.Summary(ready, true),
            }) { ForeColor = ready.Count > 0 ? Color.DarkGoldenrod : under.Count > 0 ? Color.FromArgb(20, 60, 150) : Color.Black });
        }
        list.EndUpdate();
    }
}

// ---------------------------------------------------------------------
//  Задание на маневровую работу на ПНП (рис. 8 части 3)
// ---------------------------------------------------------------------
class PnpTaskForm : Form
{
    readonly CheckedListBox supply = new() { Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false };
    readonly CheckedListBox remove = new() { Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false };
    readonly Label total = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };

    record Item(Wagon W, string Text) { public override string ToString() => Text; }

    public PnpTaskForm(Pnp p)
    {
        Text = $"Задание на маневровую работу на ПНП «{p.Name}» — локомотив №{p.Loco.Number}";
        Font = new Font("Segoe UI", 9.5f);
        Size = new Size(860, 560);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, Padding = new Padding(6) };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(root);

        var gS = new GroupBox { Text = "К подаче (местные вагоны в составе)", Dock = DockStyle.Fill };
        gS.Controls.Add(supply);
        var gR = new GroupBox { Text = "К уборке (вагоны на грузовых фронтах)", Dock = DockStyle.Fill };
        gR.Controls.Add(remove);
        root.Controls.Add(gS, 0, 0);
        root.Controls.Add(gR, 1, 0);
        root.Controls.Add(total, 0, 1);
        root.SetColumnSpan(total, 2);

        foreach (var w in Shunting.CanSupply(p))
            supply.Items.Add(new Item(w, $"{w.Number}  {Shunting.KindTitle(w.Kind)}, {(w.Loaded ? "гружёный — выгрузка" : "порожний — погрузка")}"), true);
        foreach (var w in Shunting.CanRemove(p))
            remove.Items.Add(new Item(w, $"{w.Number}  {Shunting.KindTitle(w.Kind)}, {(w.Done ? "операция закончена" : "под операцией")}"), w.Done);
        supply.ItemCheck += (_, _) => BeginInvoke(Sum);
        remove.ItemCheck += (_, _) => BeginInvoke(Sum);
        Sum();

        var bottom = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        var bGo = ShuntUi.Btn("Выполнить маневровую работу");
        bGo.Enabled = !p.Working;
        bGo.Click += (_, _) =>
        {
            var err = Shunting.StartWork(p, Checked(supply), Checked(remove));
            if (err != null) { MessageBox.Show(this, "Нельзя: " + err, Text); return; }
            Close();
        };
        var bList = ShuntUi.Btn("Показать натурный лист");
        bList.Click += (_, _) => ShuntUi.OpenShunt(p.Loco, this, true);
        var bPos = ShuntUi.Btn("Показать положение");
        bPos.Click += (_, _) => ShuntUi.OpenPnp(p, this);
        var bWait = ShuntUi.Btn("Ожидать дальнейших указаний");
        bWait.Click += (_, _) => Close();
        bottom.Controls.AddRange(new Control[] { bList, bPos, bGo, bWait });
        if (p.Working) bottom.Controls.Add(new Label { Text = $"Идёт маневровая работа, окончание в {Training.Fmt(p.WorkUntil)[..5]}", AutoSize = true, Margin = new Padding(8, 9, 0, 0) });
        root.Controls.Add(bottom, 0, 2);
        root.SetColumnSpan(bottom, 2);
    }

    static List<Wagon> Checked(CheckedListBox b) => b.CheckedItems.Cast<Item>().Select(i => i.W).ToList();

    void Sum()
    {
        var s = Checked(supply);
        var r = Checked(remove);
        int fronts = s.Concat(r).Select(w => w.Kind).Distinct().Count();
        total.Text = L.F("К подаче: {0}.   К уборке: {1}.   Время маневровой работы ≈ {2} мин",
                         Shunting.Summary(s, true), Shunting.Summary(r, true), fronts * 3 + s.Count + r.Count);
    }
}

// ---------------------------------------------------------------------
//  Журнал сообщений ПНП (рис. 13 части 3)
// ---------------------------------------------------------------------
class PnpLogWindow : Form
{
    public PnpLogWindow(Pnp p)
    {
        Text = $"Журнал сообщений ПНП «{p.Name}» ст. {DispatchLink.StationName}";
        Font = new Font("Segoe UI", 9.5f);
        Size = new Size(860, 420);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        var list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = true };
        foreach (var (c, w) in new[] { ("№", 40), ("Время", 60), ("Сообщение", 400), ("Вагоны", 300) }) list.Columns.Add(c, w);
        var sum = new Label { Dock = DockStyle.Bottom, Height = 30, Padding = new Padding(8, 6, 0, 0) };
        Controls.Add(list);
        Controls.Add(sum);
        void Fill()
        {
            if (IsDisposed) return;
            list.BeginUpdate();
            list.Items.Clear();
            foreach (var r in p.Log) list.Items.Add(new ListViewItem(r));
            list.EndUpdate();
            sum.Text = $"Вагонов: прошли грузовые операции {p.Processed}, подано {p.Supplied}, убрано {p.Removed}";
        }
        Shunting.Changed += Fill;
        FormClosed += (_, _) => Shunting.Changed -= Fill;
        Fill();
    }
}

// ---------------------------------------------------------------------
//  Вызов восстановительного поезда (рис. 22 части 2)
// ---------------------------------------------------------------------
class RecoveryForm : Form
{
    public RecoveryForm(VirtualTrain victim)
    {
        Text = $"Вызов восстановительного поезда к поезду №{victim.Number}";
        Font = new Font("Segoe UI", 9.5f);
        Size = new Size(760, 300);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        var list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = true };
        foreach (var (c, w) in new[] { ("Номер поезда", 100), ("К поезду", 80), ("Место", 90), ("Вызван", 70), ("Подход", 70), ("Положение", 260) }) list.Columns.Add(c, w);
        foreach (var r in Recovery.ReportRows()) list.Items.Add(new ListViewItem(r));
        if (list.Items.Count == 0)
            list.Items.Add(new ListViewItem(new[] { "8002", $"№{victim.Number}", victim.Head?.Label ?? "", "—", $"через {Recovery.ArriveMin:0} мин", "за пределами участка" }));
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(6) };
        var bCall = ShuntUi.Btn("Вызов");
        bCall.Click += (_, _) =>
        {
            if (MessageBox.Show(this, $"Вызвать восстановительный поезд к поезду №{victim.Number}?", "Подтверждение", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            var err = Recovery.Call(victim);
            if (err != null) MessageBox.Show(this, "Нельзя: " + err, Text);
            else Close();
        };
        var bNo = ShuntUi.Btn("Отказ");
        bNo.Click += (_, _) => Close();
        bottom.Controls.AddRange(new Control[] { bCall, bNo });
        Controls.Add(list);
        Controls.Add(bottom);
    }
}
