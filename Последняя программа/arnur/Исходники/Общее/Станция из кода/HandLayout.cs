using StationApp.Core;
using StationApp.Ui;

namespace StationApp.Model;

// =====================================================================
//  СТАНЦИЯ, НАРИСОВАННАЯ В КОДЕ — общее у Чемолгана, Жирен-Айгыра и перегона Чемолган — Аксенгир  [ДОБАВЛЕНО 22.12.2026]
//  Своё у каждой — файл <Имя>Layout.cs (участки, стрелки, светофоры, маршруты, рисунок) и ThisStation.cs (имя на сервере, окно).
//  Здесь: направление путей перегона (как у станций из файла), соседние станции и концы путей для стыков у ДНЦ.
// =====================================================================

public abstract class HandLayout : ILinkLayout
{
    public readonly Interlocking IL;
    public readonly StationView View = new();
    protected SchemeGeometry G => View.Geo;
    /// <summary>Виртуальные поезда — выставляет RailModel.</summary>
    public TrainSim Trains;

    protected HandLayout(Interlocking il)
    {
        IL = il;
        G.AutoLabels = true;    // подписи не налезают на огни и друг на друга — как у станций из файла
    }

    /// <summary>Куда поезд поедет из участка (стрелки — как стоят сейчас).</summary>
    public abstract TrackStep Next(TrackSection s, Dir d);
    /// <summary>[ДОБАВЛЕНО 24.12.2026] Куда поезд уходит с участка, если дальше хода нет из-за стрелки не по ходу (взрез) — TrainSim.Toward. null — неизвестно.</summary>
    public virtual TrackSection Toward(TrackSection s, Dir d) => null;

    /// <summary>[ДОБАВЛЕНО 24.12.2026] Для Toward: из проездов участка (откуда, куда, условия стрелок) — тот, по которому поезд идёт на стрелку
    /// не по ходу. Стрелка, которая с одного въезда ведёт на разные пути, — по остряку: она выбирает путь и мешать не может;
    /// остальные — с пошёрстного направления, их и взрезают. Въезд неизвестен — берём тот, где выбор пути виден, и меньше стрелок не по ходу.</summary>
    protected static TrackSection Against(IEnumerable<(TrackSection from, TrackSection to, (RailSwitch sw, bool plus)[] req)> ways)
    {
        TrackSection best = null;
        (int known, int wrong) bestKey = (int.MinValue, 0);
        foreach (var g in ways.GroupBy(w => w.from))
        {
            var facing = g.SelectMany(w => w.req).GroupBy(r => r.sw).Where(x => x.Select(r => r.plus).Distinct().Count() > 1).Select(x => x.Key).ToHashSet();
            foreach (var w in g)
            {
                if (w.to == null || w.req.Any(r => facing.Contains(r.sw) && r.sw.Plus != r.plus)) continue;
                int wrong = w.req.Count(r => r.sw.Plus != r.plus);
                if (wrong == 0) continue;
                var key = (facing.Count > 0 ? 1 : 0, -wrong);
                if (key.CompareTo(bestKey) > 0) (bestKey, best) = (key, w.to);
            }
        }
        return best;
    }

    /// <summary>Каждый такт, до зависимостей (заградительные светофоры).</summary>
    public virtual void Tick() { }
    /// <summary>После запуска модели.</summary>
    public virtual void Started() { }

    // ---- соседи ----
    public NeighborSetting Neighbors { get; protected set; }
    public Interlocking Il => IL;
    readonly List<DirectionLine> lines = new();
    public IReadOnlyList<DirectionLine> LinkLines => lines;
    public List<string> LinkNotes { get; } = new();
    public TrackSection SectionByName(string name) => View.Sections.FirstOrDefault(s => s.Label == name);

    public (List<TrackSection> block, RailSignal first) BlockFromEdge(TrackSection edge, Dir inward)
    {
        var block = new List<TrackSection> { edge };
        while (true)
        {
            var step = Next(block[^1], inward);
            if (step?.Signal != null) return (block, step.Signal);
            if (step?.Section == null || block.Contains(step.Section) || OnSwitch(step.Section)) return (block, null);
            block.Add(step.Section);
        }
    }

    public RailSignal LastBeforeEdge(TrackSection edge, Dir outward)
    {
        var inward = outward == Dir.Right ? Dir.Left : Dir.Right;
        for (var cur = edge; cur != null && !OnSwitch(cur); cur = Next(cur, inward)?.Section)
            if (Next(cur, outward)?.Signal is { Kind: SignalKind.Automatic or SignalKind.Neighbor } s) return s;
        return null;
    }

    bool OnSwitch(TrackSection s) => View.Switches.Any(w => w.Sections.Contains(s));

    /// <summary>Сосед и пути к нему: путь → (участок у края схемы, где на рисунке кончается путь).</summary>
    protected void Join(Dir side, string id, string name, params (string track, TrackSection edge, float x, float y)[] tracks)
    {
        Neighbors ??= new NeighborSetting();
        var map = tracks.ToDictionary(t => t.track, t => t.edge.Label);
        if (side == Dir.Left) (Neighbors.Left, Neighbors.LeftName, Neighbors.LeftTracks, G.JoinLeft) = (id, name, map, id);
        else (Neighbors.Right, Neighbors.RightName, Neighbors.RightTracks, G.JoinRight) = (id, name, map, id);
        foreach (var t in tracks) G.Edges.Add((side == Dir.Left ? "L" : "R", t.x, t.y));
    }

    /// <summary>Путь перегона с направлением: отправление и приём — только при своём направлении, проходные горят тоже.</summary>
    protected void AddLine(string title, Dir start, float x1, float x2, float arrowY, params TrackSection[] secs)
    {
        var line = new DirectionLine
        {
            Id = "ОП" + (lines.Count + 1), Title = title, Current = start, RightName = "чётное", LeftName = "нечётное",
        };
        line.Sections.AddRange(secs);
        lines.Add(line);
        IL.Lines.Add(line);
        View.Lines.Add(line);
        foreach (var r in View.Routes.Where(r => !r.Shunting))
        {
            bool departure = r.ExitSection != null && secs.Contains(r.ExitSection);
            if (!departure && (r.Start.Approach == null || !secs.Contains(r.Start.Approach))) continue;
            var (need, before) = (r.Start.Dir, r.Precondition);
            r.Precondition = () => line.Current == need ? before?.Invoke()
                : $"направление перегона «{line.DirText(line.Current)}» — " +
                  (departure ? "для отправления сначала смените направление" : "приём невозможен, сначала смените направление");
            line.DependentRoutes.Add(r);
        }
        foreach (var s in IL.Signals.Values)
            if (s.Kind == SignalKind.Automatic && s.Protects != null && secs.Contains(s.Protects))
            {
                var d = s.Dir;
                s.IsActive = () => line.Current == d;
            }
        G.Directions.Add(new DirectionGeom
        {
            Line = line, Pos = new PointF((x1 + x2) / 2, arrowY + 24), ArrowX1 = x1, ArrowX2 = x2, ArrowY = arrowY,
            RightText = "направление: →", LeftText = "направление: ←"
        });
    }
}
