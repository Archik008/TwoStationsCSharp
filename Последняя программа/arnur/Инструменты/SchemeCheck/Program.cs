using StationApp.Core;
using StationApp.Model;
using Ed = StationEditor.Model;

namespace StationApp;

// [ДОБАВЛЕНО 18.11.2026] Проверка маршрутов, светофоров и стрелок «Станции по схеме» (см. SchemeCheck.csproj).
static class Program
{
    // то же, что у программы (нужно её окнам, которые подключены в проект)
    public static string StationsDir => AppContext.BaseDirectory;
    public static string AskFile(IWin32Window owner) => null;
    public static void SaveLast(string path) { }

    static int problems;

    static void Bad(string text) { problems++; Console.WriteLine("   !! " + text); }

    [STAThread]
    static void Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        bool verbose = args.Contains("-v");
        // снимок окна: --shot файл.station.json снимок.png "маршрут1;маршрут2" [ширина высота]
        int si = Array.IndexOf(args, "--shot");
        if (si >= 0) { Shot(args[si + 1], args[si + 2], args.Length > si + 3 ? args[si + 3] : "", args.Length > si + 5 ? new Size(int.Parse(args[si + 4]), int.Parse(args[si + 5])) : new Size(1600, 950)); return; }
        // [ДОБАВЛЕНО 14.12.2026] вся схема одной картинкой: --full файл.station.json снимок.png [ширина]
        int fi = Array.IndexOf(args, "--full");
        if (fi >= 0) { Full(args[fi + 1], args[fi + 2], args.Length > fi + 3 ? int.Parse(args[fi + 3]) : 4000); return; }
        // [ДОБАВЛЕНО 17.12.2026] бесшовное движение (Машинист 1.31): --drive файл.station.json
        int di = Array.IndexOf(args, "--drive");
        if (di >= 0) { Drive(args[di + 1], args.Length > di + 2 ? args[di + 2] : null); return; }
        // [ДОБАВЛЕНО 24.12.2026] взрез: ту ли стрелку взрезает поезд — --cut файл.station.json …
        int ci = Array.IndexOf(args, "--cut");
        if (ci >= 0) { foreach (var f in args.Skip(ci + 1)) { var m = Build(f); CutCheck.Run(m.IL, m.Trains, Path.GetFileName(f)); } return; }
        // [ДОБАВЛЕНО 17.12.2026] поезд стоит у закрытого светофора: --stand файл.station.json участок R|L снимок.png
        int ti = Array.IndexOf(args, "--stand");
        if (ti >= 0) { Stand(args[ti + 1], args[ti + 2], args[ti + 3] == "R" ? Dir.Right : Dir.Left, args[ti + 4]); return; }
        var files = args.Where(File.Exists).ToList();
        if (files.Count == 0)
        {
            string root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
            foreach (var d in new[] { @"Исходники\Станция по схеме\Станции", @"готовая_программа\Редактор_05_11\Станции", @"готовая_программа\Станция по схеме\Станции" })
            {
                var p = Path.Combine(root, d);
                if (Directory.Exists(p)) files.AddRange(Directory.GetFiles(p, "*.station.json"));
            }
            var auto = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StationEditor", "autosave.station.json");
            if (File.Exists(auto)) files.Add(auto);
        }
        foreach (var f in files) Check(f, verbose);
        Console.WriteLine($"\nИТОГО замечаний: {problems}");
    }

    static RailModel Build(string f)
    {
        var m = new RailModel(f);
        return m;
    }

    static void Check(string f, bool verbose)
    {
        Console.WriteLine($"\n===== {Path.GetFileName(f)}  ({Path.GetDirectoryName(f)?.Split('\\').LastOrDefault()})");
        // [ДОБАВЛЕНО 24.11.2026] сортировочная горка ("kind": "yard") — своя проверка: строится ли горка
        if (StationApp.Scheme.YardFromJson.IsYard(f))
        {
            try
            {
                StationApp.Scheme.YardFromJson.Build(f, out var notes);
                foreach (var n in notes) Console.WriteLine((n.StartsWith("горка из файла") ? "   " : "   · ") + n);
            }
            catch (Exception ex) { Bad("горка не строится: " + ex.Message); }
            return;
        }
        RailModel m;
        try { m = Build(f); }
        catch (Exception ex) { Bad("не строится: " + ex.Message); return; }
        var L = m.Layout;
        var il = m.IL;
        Console.WriteLine($"   участков {il.Sections.Count}, стрелок {il.Switches.Count}, светофоров {il.Signals.Count}, маршрутов: поездных {L.TrainRoutes}, маневровых {L.ShuntRoutes}");
        foreach (var n in L.Notes) Console.WriteLine("   · " + n);

        // ---- светофоры ----
        foreach (var s in il.Signals.Values)
        {
            if (s.Kind != SignalKind.Controlled) continue;
            int n = L.View.Routes.Count(r => r.Start == s);
            if (n == 0) Bad($"светофор {s.Label} ({s.Title}) открывается дежурным, а маршрутов от него нет");
            if (s.At == null) Bad($"светофор {s.Label}: клетка без участка");
        }
        // ---- стрелки ----
        foreach (var sw in il.Switches.Values)
        {
            if (sw.Sections.Count == 0) Bad($"стрелка {sw.Label}: нет стрелочного участка — занятость не контролируется, перевод под поездом возможен");
            if (!L.View.Routes.Any(r => r.Switches.Any(x => x.sw == sw))) Console.WriteLine($"   · стрелка {sw.Label} не входит ни в один маршрут");
        }

        // ---- одинаковые маршруты (клик n1 → n2 берёт первый) ----
        foreach (var g in L.View.Routes.GroupBy(r => (r.Start, r.Dest, r.Shunting)).Where(g => g.Count() > 1))
        {
            var first = Ui.RouteFinder.Find(L.View.Routes, g.Key.Start, (object)g.Key.Dest, g.Key.Shunting);
            var best = g.OrderBy(r => r.Switches.Count(x => !x.plus)).ThenBy(r => r.Sections.Count).First();
            string txt = string.Join(" | ", g.Select(r => $"{r.Name}: {Sw(r)}"));
            if (first != best) Bad($"клик {g.Key.Start.Label} → {g.Key.Dest?.Label} ставит «{first.Name}» ({Sw(first)}), а короче/прямее «{best.Name}» ({Sw(best)}). Все: {txt}");
            else if (verbose) Console.WriteLine($"   · варианты: {txt}");
        }

        // ---- каждый маршрут: задать, дождаться, проверить ----
        foreach (var r0 in L.View.Routes.ToList())
        {
            m = Build(f);
            L = m.Layout; il = m.IL;
            var r = L.View.Routes.First(x => x.Id == r0.Id);
            // однопутный перегон: направление — под маршрут (иначе отказ «смените направление» — это не ошибка схемы)
            foreach (var line in il.Lines) if (r.Precondition != null && line.DependentRoutes.Contains(r)) line.Current = r.Start.Dir;
            var logl = new List<string>();
            il.Log += (msg, k) => logl.Add(msg);
            var why = il.CheckRoute(r);
            if (why != null) { Bad($"{Kind(r)} {r.Name}: не задаётся на пустой станции — {why}"); continue; }
            il.SetRoute(r);
            for (int i = 0; i < 300; i++) { il.Tick(0.1); }
            il.ComputeAspects();
            if (!r.Active) { Bad($"{Kind(r)} {r.Name}: после задания не активен. Журнал: {string.Join(" / ", logl)}"); continue; }
            if (r.Start.Aspect is Aspect.Red or Aspect.Dark)
                Bad($"{Kind(r)} {r.Name}: светофор {r.Start.Label} не открылся (показание {r.Start.Aspect}); стрелки: {Sw(r)}");
            else if (verbose) Console.WriteLine($"   ok {Kind(r)} {r.Name}: {r.Start.Label}={r.Start.Aspect}, конец {r.End?.Label ?? "—"}, стрелки {Sw(r)}");
            if (!r.Shunting && r.End == null && r.ExitSection == null)
                Console.WriteLine($"   · {Kind(r)} {r.Name}: нет светофора конца — показание как на закрытый следующий");

            // по стрелкам: куда поедет поезд от светофора
            var walk = new List<TrackSection>();
            var cur = r.Start.At;
            var dir = r.Start.Dir;
            string end = null;
            for (int i = 0; i < 60; i++)
            {
                var st = L.Next(cur, dir);
                if (st == null) { end = "тупик пути (стрелка не так или разрыв)"; break; }
                if (st.Exit) { end = "уход за край"; break; }
                if (st.Buffer) { end = "упор"; break; }
                cur = st.Section; dir = st.Dir;
                walk.Add(cur);
                if (cur == r.Dest || (r.ExitSection != null && cur == r.ExitSection)) { end = "ok"; break; }
            }
            var need = r.Sections.ToHashSet();
            var got = walk.Where(s => s != r.Dest && s != r.ExitSection).ToHashSet();
            if (end != "ok")
                Bad($"{Kind(r)} {r.Name}: по стрелкам поезд не доходит до {r.Dest?.Label ?? r.ExitSection?.Label} — {end}; прошёл: {string.Join(", ", walk.Take(8).Select(s => s.Label))}; участки маршрута: {string.Join(", ", r.Sections.Select(s => s.Label))}; стрелки {Sw(r)}; от {r.Start.At?.Label}");
            else if (!got.SetEquals(need.Where(s => s != r.Dest)))
                Bad($"{Kind(r)} {r.Name}: участки маршрута [{string.Join(", ", need.Select(s => s.Label))}] ≠ путь по стрелкам [{string.Join(", ", walk.Select(s => s.Label))}]");
        }
    }

    static IEnumerable<Control> All(Control c) => c.Controls.Cast<Control>().SelectMany(x => All(x).Prepend(x));

    /// <summary>[ДОБАВЛЕНО 14.12.2026] Вся схема (без окна и прокрутки) — панель схемы шириной width, высота — по схеме.</summary>
    // [ДОБАВЛЕНО 17.12.2026] Локомотив машиниста (80 км/ч, шаг 0,1 с) со всех участков в обе стороны при всех стрелках в плюсе,
    // в минусе и при 6 случайных положениях; ярлык — как на схеме (RailSchemePanel.TrainPath / AlongPath, через отражение).
    // Скачок — сдвиг ярлыка за шаг больше Jump точек (обычный шаг внутри участка — единицы точек).
    static void Drive(string file, string trace = null)
    {
        const double Jump = 10;   // сверх пути, пройденного за шаг
        Application.EnableVisualStyles();
        ModelHost.Start(file);
        var view = ModelHost.Model.Layout.View;
        view.MinScale = 0;
        var geo = view.Geo;
        using var panel = new RailSchemePanel(view) { Size = new Size((int)geo.DesignW, (int)geo.DesignH) };
        panel.CreateControl();
        var fl = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static;
        var trainPath = typeof(RailSchemePanel).GetMethod("TrainPath", fl);
        var alongPath = typeof(RailSchemePanel).GetMethod("AlongPath", fl);
        var sim = ModelHost.Model.Trains;
        var il = ModelHost.Model.IL;
        sim.ManualLocos = true;
        var sws = il.Switches.Values.ToList();
        int trips = 0, bad = 0;
        var seen = new HashSet<string>();
        foreach (var s in il.Sections.Values.ToList())
            if (trace == null || s.Label == trace)
            foreach (var dir in new[] { Dir.Right, Dir.Left })
                for (int cfg = 0; cfg < 8; cfg++)
                {
                    var rnd = new Random(s.Label.Aggregate(cfg * 2 + (dir == Dir.Right ? 1 : 0), (h, c) => h * 31 + c));
                    foreach (var w in sws) w.Plus = cfg == 0 || cfg != 1 && rnd.Next(2) == 0;
                    sim.RemoveAll();
                    VirtualTrain t;
                    try { t = sim.Spawn(s, dir, shunting: true); } catch { continue; }
                    if (t == null) continue;
                    t.Drive = true; t.DriveKmh = 80;
                    trips++;
                    PointF? prev = null; TrackSection prevHead = null; double prevProg = 0, prevLen = 0;
                    for (int i = 0; i < 4000 && !t.Leaving && t.Drive && sim.Trains.Contains(t); i++)
                    {
                        sim.Tick(0.1);
                        if (t.Leaving || t.Head == null) break;
                        var path = (PointF[])trainPath.Invoke(panel, new object[] { t, t.Head });
                        if (path == null) break;
                        double prog = sim.Progress(t), len = 0;
                        for (int j = 0; j + 1 < path.Length; j++) len += Math.Sqrt((path[j + 1].X - path[j].X) * (path[j + 1].X - path[j].X) + (path[j + 1].Y - path[j].Y) * (path[j + 1].Y - path[j].Y));
                        var p = (PointF)alongPath.Invoke(null, new object[] { path, prog });
                        // сколько ярлык должен пройти за шаг по пути: внутри участка — по его линии, на стыке — остаток прежнего и начало нового
                        double want = t.Head == prevHead ? len * Math.Abs(prog - prevProg) : prevLen * (1 - prevProg) + len * prog;
                        if (prev is PointF q)
                        {
                            double d = Math.Sqrt((p.X - q.X) * (p.X - q.X) + (p.Y - q.Y) * (p.Y - q.Y));
                            if (d > want + Jump && seen.Add($"{prevHead?.Label}>{t.Head.Label}"))
                            {
                                bad++;
                                Bad($"скачок {d:0} точек{(t.Drive ? " на ходу" : " при остановке")}: {prevHead?.Label} → {t.Head.Label} ({(dir == Dir.Right ? "→" : "←")}, со старта {s.Label})");
                            }
                        }
                        if (trace != null) Console.WriteLine($"   cfg{cfg} {dir} {t.Head.Label} prog={sim.Progress(t):0.00} at=({p.X:0},{p.Y:0}) cells={string.Join(",", t.Cells.Select(c => c.Label))} path={string.Join(" ", path.Select(z => $"({z.X:0},{z.Y:0})"))}");
                        prev = p; prevHead = t.Head; prevProg = prog; prevLen = len;
                    }
                }
        sim.RemoveAll();
        Console.WriteLine($"{Path.GetFileName(file)}: поездок {trips}, мест со скачком ярлыка {bad}");
    }

    // [ДОБАВЛЕНО 17.12.2026] Поезд (по сигналам) с участка едет до закрытого светофора и встаёт; снимок всей схемы и где ярлык
    static void Stand(string file, string section, Dir dir, string png)
    {
        Application.EnableVisualStyles();
        ModelHost.Start(file);
        var view = ModelHost.Model.Layout.View;
        view.MinScale = 0;
        var geo = view.Geo;
        int width = (int)geo.DesignW, height = (int)geo.DesignH + 80;
        using var panel = new RailSchemePanel(view) { Size = new Size(width, height) };
        panel.CreateControl();
        var sim = ModelHost.Model.Trains;
        var s = ModelHost.Model.IL.Sections.Values.First(x => x.Label == section);
        var t = sim.Spawn(s, dir);
        for (int i = 0; i < 600 && t.Waiting.Length == 0; i++) sim.Tick(0.1);
        for (int i = 0; i < 50; i++) sim.Tick(0.1);
        var stop = sim.SignalToStopAt(t);
        Console.WriteLine($"поезд №{t.Number} на {t.Head?.Label}, прогресс {sim.Progress(t):0.00}, «{t.Waiting}», светофор впереди: {stop?.Label ?? "нет"}");
        using var bmp = new Bitmap(width, height);
        panel.DrawToBitmap(bmp, new Rectangle(0, 0, width, height));
        var rects = (System.Collections.IList)typeof(RailSchemePanel).GetField("trainRects", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(panel);
        foreach (var o in rects) Console.WriteLine("   ярлык: " + o);
        bmp.Save(png);
    }

    static void Full(string file, string png, int width)
    {
        Application.EnableVisualStyles();
        ModelHost.Start(file);
        var view = ModelHost.Model.Layout.View;
        view.MinScale = 0;
        var geo = view.Geo;
        int height = (int)(width * geo.DesignH / geo.DesignW) + 80;
        using var panel = new RailSchemePanel(view) { Size = new Size(width, height) };
        panel.CreateControl();
        using var bmp = new Bitmap(width, height);
        panel.DrawToBitmap(bmp, new Rectangle(0, 0, width, height));
        bmp.Save(png);
        Console.WriteLine($"снимок всей схемы: {png} ({width}×{height})");
    }

    static void Shot(string file, string png, string routes, Size size)   // [23.11.2026] + размер окна
    {
        Application.EnableVisualStyles();
        ModelHost.Start(file);
        var il = ModelHost.Model.IL;
        foreach (var name in routes.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            if (name.Trim().StartsWith("?")) continue;
            var r = il.Routes.FirstOrDefault(x => x.Name == name.Trim());
            if (r == null) { Console.WriteLine("нет маршрута " + name); continue; }
            foreach (var line in il.Lines) if (line.DependentRoutes.Contains(r)) line.Current = r.Start.Dir;
            il.SetRoute(r);
        }
        for (int i = 0; i < 60; i++) il.Tick(0.1);
        var f = new Ui.SchemeStationForm { StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(-5000, 0, size.Width, size.Height), ShowInTaskbar = false, WindowState = FormWindowState.Normal };
        f.Show();
        for (int i = 0; i < 20; i++) { Application.DoEvents(); Thread.Sleep(30); }
        // [23.11.2026] «?Н1» в списке маршрутов — нажать светофор начала (видно, что мигает зелёным: фаза мигания — «горит»)
        foreach (var name in routes.Split(';', StringSplitOptions.RemoveEmptyEntries).Where(x => x.Trim().StartsWith("?")))
        {
            var sig = il.Signals.Values.FirstOrDefault(x => x.Label == name.Trim()[1..]);
            var panel = All(f).OfType<RailSchemePanel>().FirstOrDefault();
            if (sig == null || panel == null) { Console.WriteLine("нет светофора " + name); continue; }
            panel.SelectSignal(sig);
            typeof(ModelHost).GetProperty("BlinkPhase")!.SetValue(null, true);
            panel.Refresh();
        }
        using var bmp = new Bitmap(f.Width, f.Height);
        f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
        bmp.Save(png);
        f.Close();
        Console.WriteLine("снимок: " + png);
    }

    static string Kind(RailRoute r) => r.Shunting ? "маневровый" : "поездной";
    static string Sw(RailRoute r) => r.Switches.Count == 0 ? "без стрелок" : string.Join(" ", r.Switches.Select(x => x.sw.Label + (x.plus ? "+" : "−")));
}
