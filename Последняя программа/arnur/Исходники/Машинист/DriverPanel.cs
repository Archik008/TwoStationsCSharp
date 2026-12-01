using System.Text.Json;
using DncApp;
using StationApp.Core;

namespace DriverApp;

// =====================================================================
//  ПАНЕЛЬ МАШИНИСТА  [ДОБАВЛЕНО 01.12.2026]
//  Локомотивы всех станций на связи (станции отвечают s_drv_list на d_list раз в 0,7 с — Core/Driver.cs),
//  выбранный локомотив: «Взять» / «Отпустить», «◀ Назад» / «■ Стоп» / «Вперёд ▶», «Прицепить», «Отцепить…»,
//  «+ грузовой» / «+ пассажирский» / «− вагон». Команда уходит станции, где локомотив; ответ s_result — внизу.
//  Локомотив ушёл к соседу — выбор идёт за ним (тот же номер, ведёт этот машинист).
//  [ДОБАВЛЕНО 01.12.2026] В списке и поезда, поставленные ДСП вручную (пометка «поезд»): их машинист ведёт так же.
//  «Вперёд» — куда смотрит кабина (её запоминает станция, когда машинист берёт локомотив).
// =====================================================================

public class DriverPanel : FlowLayoutPanel
{
    record Wag(string N, string K, bool P);
    record Loco(string Station, int N, string Sec, string Cat, bool Sh, string Dir, string Cab, string Driver, bool Drive,
                string Waiting, bool Couple, bool Uncouple, List<Wag> Consist, bool IsLoco = true);

    class StationLocos
    {
        public bool Manual;
        public List<Loco> Locos = new();
        public long At;
    }

    readonly Dictionary<string, StationLocos> data = new();
    readonly ListBox list = new() { Width = 262, Height = 150, IntegralHeight = false };
    readonly Label lblMode = new() { AutoSize = true, MaximumSize = new Size(262, 0), Margin = new Padding(3, 2, 3, 4) };
    readonly Label lblSel = new() { AutoSize = true, MaximumSize = new Size(262, 0), Margin = new Padding(3, 4, 3, 4) };
    readonly Label lblMsg = new() { AutoSize = true, MaximumSize = new Size(262, 0), Margin = new Padding(3, 4, 3, 4) };
    readonly System.Windows.Forms.Timer timer = new() { Interval = 700 };
    readonly ToolTip tips = new();
    readonly List<Button> needSel = new();
    (string station, int n)? sel;
    bool filling;
    int seq;

    public DriverPanel()
    {
        FlowDirection = FlowDirection.TopDown;
        WrapContents = false;
        AutoSize = true;
        Margin = new Padding(0, 6, 0, 0);
        Controls.Add(new Label { Text = "Машинист", AutoSize = true, Font = new Font("Segoe UI", 12f, FontStyle.Bold), Margin = new Padding(3, 8, 3, 2) });
        Controls.Add(lblMode);
        Controls.Add(new Label { Text = "Локомотивы и поезда, поставленные ДСП:", AutoSize = true, Margin = new Padding(3, 4, 3, 2) });   // [ИЗМЕНЕНО 01.12.2026]
        list.SelectedIndexChanged += (_, _) =>
        {
            if (filling) return;
            sel = list.SelectedItem is Item it ? (it.L.Station, it.L.N) : null;
            ShowSel();
        };
        tips.SetToolTip(list, "Локомотивы (маневровые и категории «локомотив») и поезда, поставленные ДСП вручную, всех станций на связи.\nПоезда по расписанию идут по сигналам — их здесь нет. Выберите свой");
        Controls.Add(list);
        Controls.Add(lblSel);

        Controls.Add(Row(Btn("Взять", "d_take", "Взять локомотив: вести его будете вы (другие машинисты — нет)"),
                         Btn("Отпустить", "d_release", "Отпустить локомотив — его сможет взять другой машинист")));
        var bBack = Btn("◀ Назад", "d_move", "Ехать назад (от кабины) до «Стоп» или препятствия", ("dir", "back"));
        var bStop = Btn("■ Стоп", "d_move", "Остановиться", ("dir", "stop"));
        var bFwd = Btn("Вперёд ▶", "d_move", "Ехать вперёд (куда смотрит кабина) до «Стоп» или препятствия", ("dir", "fwd"));
        foreach (var b in new[] { bBack, bStop, bFwd }) { b.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold); b.MinimumSize = new Size(82, 40); }
        bStop.BackColor = Color.FromArgb(200, 60, 50);
        bStop.ForeColor = Color.White;
        Controls.Add(Row(bBack, bStop, bFwd));
        var bUnc = new Button { Text = "Отцепить…", AutoSize = true, Margin = new Padding(2) };
        bUnc.Click += (_, _) => UncoupleMenu(bUnc);
        tips.SetToolTip(bUnc, "Отцепить вагоны: выбрать вагон, с которого отцепить (вагоны от локомотива по порядку)");
        needSel.Add(bUnc);
        Controls.Add(Row(Btn("Прицепить", "d_couple", "Прицепиться к вагонам рядом или прицепить свои вагоны к поезду"), bUnc,
                         Btn("− вагон", "d_remove", "Убрать последний вагон")));
        Controls.Add(Row(Btn("+ грузовой", "d_add", "Добавить грузовой вагон к локомотиву", ("kind", "freight")),
                         Btn("+ пассажирский", "d_add", "Добавить пассажирский вагон к локомотиву", ("kind", "passenger"))));
        Controls.Add(lblMsg);

        DispatchLink.EventReceived += OnEvent;
        Disposed += (_, _) => { DispatchLink.EventReceived -= OnEvent; timer.Dispose(); };
        timer.Tick += (_, _) => Poll();
        timer.Start();
        Fill();
    }

    record Item(Loco L, string Text)
    {
        public override string ToString() => Text;
    }

    static FlowLayoutPanel Row(params Control[] cs)
    {
        var r = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 2) };
        r.Controls.AddRange(cs);
        return r;
    }

    Button Btn(string text, string kind, string tip, params (string k, object v)[] args)
    {
        var b = new Button { Text = text, AutoSize = true, Margin = new Padding(2) };
        b.Click += (_, _) => Send(kind, args);
        tips.SetToolTip(b, tip);
        needSel.Add(b);
        return b;
    }

    // ---------------- связь ----------------

    void Poll()
    {
        foreach (var st in Net.Stations.Values.Where(s => s.Online))
            DispatchLink.SendEvent(st.Id, new { kind = "d_list" });
        foreach (var id in data.Keys.ToList())
            if (Net.Get(id) is not { Online: true } || Environment.TickCount64 - data[id].At > 5000) data.Remove(id);
        Fill();
    }

    void Send(string kind, params (string k, object v)[] args)
    {
        if (Selected() is not { } l) { Msg("Выберите локомотив в списке", false); return; }
        var d = new Dictionary<string, object> { ["kind"] = kind, ["train"] = l.N, ["tag"] = "d" + (++seq) };
        foreach (var (k, v) in args) d[k] = v;
        DispatchLink.SendEvent(l.Station, d);
    }

    void OnEvent(string from, JsonElement d)
    {
        if (Net.Get(from) is not { } st) return;
        try
        {
            switch (Str(d, "kind"))
            {
                case "s_drv_list":
                {
                    var sl = new StationLocos { Manual = Bool(d, "manual"), At = Environment.TickCount64 };
                    if (d.TryGetProperty("locos", out var ls) && ls.ValueKind == JsonValueKind.Array)
                        foreach (var x in ls.EnumerateArray())
                            sl.Locos.Add(new Loco(from, Int(x, "n"), Str(x, "sec"), Str(x, "cat"), Bool(x, "sh"), Str(x, "dir"), Str(x, "cab"),
                                Str(x, "driver"), Bool(x, "drive"), Str(x, "waiting"), Bool(x, "couple"), Bool(x, "uncouple"),
                                x.TryGetProperty("consist", out var c) && c.ValueKind == JsonValueKind.Array
                                    ? c.EnumerateArray().Select(w => new Wag(Str(w, "n"), Str(w, "k"), Bool(w, "p"))).ToList() : new(),
                                !x.TryGetProperty("loco", out _) || Bool(x, "loco")));
                    data[from] = sl;
                    break;
                }
                case "s_result" when Str(d, "tag").StartsWith("d"):
                    Msg(Bool(d, "ok") ? $"«{st.Title}»: выполнено" : $"«{st.Title}»: нельзя — {L.T(Str(d, "reason"))}", Bool(d, "ok"));
                    Poll();
                    break;
            }
        }
        catch (Exception ex) { Msg("не разобрал ответ станции: " + ex.Message, false); }
    }

    // ---------------- список и выбор ----------------

    IEnumerable<Loco> All => data.Values.SelectMany(s => s.Locos);

    Loco Selected()
    {
        if (sel is not { } s) return null;
        var l = All.FirstOrDefault(x => x.Station == s.station && x.N == s.n);
        if (l != null) return l;
        // ушёл к соседу: тот же номер, ведёт этот машинист (или свободен)
        l = All.FirstOrDefault(x => x.N == s.n && (x.Driver == Net.Me || x.Driver.Length == 0));
        if (l != null) sel = (l.Station, l.N);
        return l;
    }

    void Fill()
    {
        var cur = Selected();
        var items = All.OrderBy(l => l.Station).ThenBy(l => l.N).Select(l => new Item(l,
            $"№{l.N} · {Net.Get(l.Station)?.Title} · {l.Sec}" + (l.IsLoco ? "" : L.T(" · поезд")) +
            (l.Driver == Net.Me ? " · веду я" : l.Driver.Length > 0 ? " · ведёт другой" : "") +
            (l.Drive ? " · едет" : "") + (l.Consist.Count > 0 ? $" · ваг. {l.Consist.Count}" : ""))).ToList();
        string sig = string.Join("\n", items.Select(i => i.Text));
        if (sig != string.Join("\n", list.Items.Cast<object>().Select(o => o.ToString())))
        {
            filling = true;
            list.BeginUpdate();
            list.Items.Clear();
            foreach (var it in items) list.Items.Add(it);
            list.EndUpdate();
            filling = false;
        }
        filling = true;
        if (cur != null) list.SelectedItem = list.Items.Cast<Item>().FirstOrDefault(i => i.L.Station == cur.Station && i.L.N == cur.N);
        filling = false;
        int on = data.Values.Count(s => s.Manual), all = data.Count;
        lblMode.Text = all == 0 ? L.T("Станций на связи нет — подключитесь к серверу.")
                     : on == all ? L.T("Ручное управление включено — локомотивы ведут машинисты.")
                     : on == 0 ? L.T("Ручное управление выключено — его включает ДНЦ.")
                     : L.F("Ручное управление включено на {0} станциях из {1}.", on, all);
        lblMode.ForeColor = on > 0 ? Color.DarkGreen : Color.DarkRed;
        ShowSel();
    }

    void ShowSel()
    {
        var l = Selected();
        foreach (var b in needSel) b.Enabled = l != null && (l.Driver.Length == 0 || l.Driver == Net.Me);
        if (l == null) { lblSel.Text = L.T("Локомотив не выбран."); return; }
        string cab = l.Cab == "Right" ? "→" : "←";
        lblSel.Text = L.F("№{0} на {1} («{2}»), кабина {3}", l.N, l.Sec, Net.Get(l.Station)?.Title, cab) +
                      (l.Waiting.Length > 0 ? "\n" + L.T(l.Waiting) : "") +
                      (l.Consist.Count > 0 ? "\n" + L.F("Вагонов: {0} (пассажирских {1})", l.Consist.Count, l.Consist.Count(w => w.P)) : "") +
                      (l.Driver.Length > 0 && l.Driver != Net.Me ? "\n" + L.T("Его ведёт другой машинист.") : "");
    }

    void UncoupleMenu(Control at)
    {
        if (Selected() is not { } l) { Msg("Выберите локомотив в списке", false); return; }
        if (l.Consist.Count == 0) { Msg("У локомотива нет вагонов", false); return; }
        var m = new ContextMenuStrip();
        m.Items.Add(new ToolStripMenuItem(L.F("Отцепить от №{0} — с какого вагона (вагоны от локомотива):", l.N)) { Enabled = false });
        for (int i = 0; i < l.Consist.Count; i++)
        {
            int idx = i;
            var w = l.Consist[i];
            m.Items.Add(L.F("с {0}-го: {1} ({2}) — отцепить {3} ваг.", i + 1, w.N, w.K, l.Consist.Count - i), null,
                        (_, _) => Send("d_uncouple", ("index", idx)));
        }
        m.Show(at, new Point(0, at.Height));
    }

    void Msg(string text, bool ok)
    {
        lblMsg.Text = L.T(text);
        lblMsg.ForeColor = ok ? Color.DarkGreen : Color.DarkRed;
    }

    static string Str(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    static bool Bool(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.True;
    static int Int(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var x) ? x : 0;
}
