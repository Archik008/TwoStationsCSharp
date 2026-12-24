using StationApp.Core;
// [ДОБАВЛЕНО 24.12.2026] --cut файл.station.json … ; CUTV=1 — подробно
namespace StationApp;
// Взрез: со всех участков в обе стороны при случайных стрелках. Плохо — взрезана стрелка участка, с которого поезд уходит
// (её он уже прошёл), и из-за этого он уехал не туда, куда вели стрелки.
static class CutCheck
{
    public static int Run(Interlocking il, TrainSim sim, string name, int cfgs = 24)
    {
        sim.ManualLocos = true;
        var sws = il.Switches.Values.ToList();
        var good = new SortedSet<string>(); var bad = new SortedSet<string>(); var stuck = new List<string>(); int trials = 0, cuts = 0;
        foreach (var s in il.Sections.Values.ToList())
            foreach (var dir in new[] { Dir.Right, Dir.Left })
                for (int cfg = 0; cfg < cfgs; cfg++)
                {
                    var rnd = new Random(s.Label.Aggregate(cfg * 2 + (dir == Dir.Right ? 1 : 0), (h, c) => h * 31 + c));
                    sim.RemoveAll();
                    foreach (var w in sws) { if (w.Cut) il.RestoreCut(w); w.Controlled = true; w.MoveTimer = 0; w.Plus = rnd.Next(2) == 0; }
                    VirtualTrain t; try { t = sim.Spawn(s, dir, shunting: true); } catch { continue; }
                    if (t == null) continue;
                    t.Drive = true; t.DriveKmh = 80; trials++;
                    for (int i = 0; i < 1500 && t.Head == s && t.Drive && !t.Leaving && sim.Trains.Contains(t); i++) sim.Tick(0.1);
                    var cut = sws.FirstOrDefault(w => w.Cut);
                    if (cut == null) { if (t.Head == s && !t.Leaving && t.Waiting.Contains("хода нет")) stuck.Add($"{s.Label} {(dir == Dir.Right ? "→" : "←")}: {string.Join(" ", sws.Where(w => !w.Sections.Contains(s)).Select(w => w.Label + (w.Plus ? "+" : "−")))}"); continue; }
                    cuts++;
                    string line = $"{s.Label} {(dir == Dir.Right ? "→" : "←")} {t.Head?.Label}: взрезана {cut.Label}";
                    (cut.Sections.Contains(s) ? bad : good).Add(line);
                }
        sim.RemoveAll();
        Console.WriteLine($"== {name}: проб {trials}, взрезов {cuts}, видов взреза верных {good.Count}, подозрительных {bad.Count}, стоит без взреза {stuck.Count}");
        foreach (var b in bad) Console.WriteLine("   !! " + b);
        if (Environment.GetEnvironmentVariable("CUTV") != null) foreach (var g in good) Console.WriteLine("      " + g);
        if (Environment.GetEnvironmentVariable("CUTV") != null) foreach (var g in stuck.GroupBy(x => x.Split(':')[0])) Console.WriteLine($"      стоит {g.Key}: {g.Count()}, например {g.First()}");
        return bad.Count;
    }
}
