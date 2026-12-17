using StationEditor.Model;

namespace SchemeGen;

// =====================================================================
//  [ДОБАВЛЕНО 14.12.2026] Сборка схемы «кубиками» кодом.
//  Пути задаются связями между соседними клетками (по горизонтали или под 45°); тип кубика
//  (путь, изгиб, стрелка, пересечение) и его вариант выводятся из того, куда у клетки есть выходы.
//    Track(y, x0, "сек1", x1, "сек2", x2, …, xEnd) — горизонталь от x0 до xEnd, клетки [x0, x1) — участок «сек1» и т.д.
//    D(x0, y0, x1, y1, "сек")                     — диагональ; участок ставится внутренним клеткам (концы — если пусты)
//    Sw(x, y, "номер", "съезд")                    — стрелка (клетка с тремя выходами), минус — ответвление
//    Buf / Exit / Crossing                         — упор, выход за край схемы, переезд
//    Sig(x, y, "R"/"L", вид, имя)                  — светофор: R — для движения →, L — ←
// =====================================================================
public sealed class Builder
{
    readonly Dictionary<(int X, int Y), HashSet<string>> ends = new();
    readonly Dictionary<(int X, int Y), string> sec = new();
    readonly Dictionary<(int X, int Y), string> forced = new();   // buffer / exit / crossing
    readonly Dictionary<(int X, int Y), (string Name, string Group)> sw = new();
    readonly Dictionary<(int X, int Y), List<Signal>> sigs = new();
    readonly Dictionary<string, string> secTypes = new();
    readonly Dictionary<string, TextItem> texts = new();
    readonly List<string> errors = new();
    public readonly string Name;
    public string Even = "R";

    public Builder(string name) { Name = name; }

    static string DirOf(int dx, int dy) => (dx, dy) switch
    {
        (1, 0) => "E", (-1, 0) => "W", (1, -1) => "NE", (1, 1) => "SE", (-1, -1) => "NW", (-1, 1) => "SW",
        _ => throw new ArgumentException($"не соседние клетки: шаг ({dx},{dy})")
    };

    void End((int, int) c, string d)
    {
        if (!ends.TryGetValue(c, out var s)) ends[c] = s = new HashSet<string>();
        s.Add(d);
    }

    void Link((int X, int Y) a, (int X, int Y) b)
    {
        string d = DirOf(b.X - a.X, b.Y - a.Y);
        End(a, d);
        End(b, Core.Opp[d]);
    }

    /// <summary>Горизонталь: Track(y, x0, "A", x1, "B", x2, …, xEnd).</summary>
    public void Track(int y, int x0, params object[] segs)
    {
        if (segs.Length < 2 || segs.Length % 2 != 0) throw new ArgumentException("Track: участок, граница, участок, …, конец");
        int xEnd = (int)segs[^1];
        for (int x = x0; x < xEnd; x++) Link((x, y), (x + 1, y));
        int from = x0;
        for (int i = 0; i < segs.Length; i += 2)
        {
            string name = (string)segs[i];
            int to = (int)segs[i + 1];
            bool last = i + 2 >= segs.Length;
            for (int x = from; last ? x <= to : x < to; x++) sec[(x, y)] = name;
            from = to;
        }
    }

    /// <summary>Диагональ под 45° от (x0,y0) до (x1,y1).</summary>
    public void D(int x0, int y0, int x1, int y1, string name)
    {
        int n = Math.Abs(x1 - x0);
        if (n == 0 || n != Math.Abs(y1 - y0)) throw new ArgumentException($"D: не 45° ({x0},{y0})–({x1},{y1})");
        int sx = Math.Sign(x1 - x0), sy = Math.Sign(y1 - y0);
        for (int i = 0; i < n; i++) Link((x0 + i * sx, y0 + i * sy), (x0 + (i + 1) * sx, y0 + (i + 1) * sy));
        for (int i = 0; i <= n; i++)
        {
            var c = (x0 + i * sx, y0 + i * sy);
            if (i > 0 && i < n || !sec.ContainsKey(c)) sec[c] = name;
        }
    }

    public void SecAt(int x, int y, string name) => sec[(x, y)] = name;
    public void Sw(int x, int y, string name, string group = null) => sw[(x, y)] = (name, group);
    public void Buf(int x, int y) => forced[(x, y)] = "buffer";
    public void Exit(int x, int y) => forced[(x, y)] = "exit";
    public void Crossing(int x, int y) => forced[(x, y)] = "crossing";
    public void Type(string type, params string[] secs) { foreach (var s in secs) secTypes[s] = type; }
    public void Text(int x, int y, string text, double size = 13) => texts[Core.Key(x, y)] = new TextItem { Text = text, Size = size };

    public void Sig(int x, int y, string dir, string kind, string name)
    {
        if (!sigs.TryGetValue((x, y), out var l)) sigs[(x, y)] = l = new List<Signal>();
        l.Add(new Signal { Dir = dir, Kind = kind, Name = name, Fixed = true });
    }

    /// <summary>Вариант кубика типа type, у которого ровно такие выходы.</summary>
    static int? VariantFor(string type, HashSet<string> e, int from = 0, int to = int.MaxValue)
    {
        var vs = Core.Types[type].Variants;
        for (int v = from; v < vs.Length && v <= to; v++)
        {
            var probe = Core.EndsOf(new Tile { T = type, V = v });
            if (probe.Count == e.Count && probe.All(e.Contains)) return v;
        }
        return null;
    }

    public Station Build()
    {
        var st = Core.NewStation();
        st.Name = Name;
        st.Even = Even;
        st.AutoNumbers = false;
        st.AutoNames = null;
        foreach (var (c, e) in ends)
        {
            var key = Core.Key(c.X, c.Y);
            string type;
            int? v;
            if (forced.TryGetValue(c, out var f))
            {
                type = f;
                v = VariantFor(f, e);
            }
            else if (e.Count == 3)
            {
                type = "switch";
                v = VariantFor("switch", e, 0, 3) ?? VariantFor("switch", e, 4, 7);
                if (!sw.ContainsKey(c)) errors.Add($"клетка {key}: три выхода ({string.Join(",", e)}), но стрелка не названа");
            }
            else if (e.Count == 4) { type = "cross"; v = VariantFor("cross", e); }
            else if (e.Count == 2)
            {
                type = "straight";
                v = VariantFor("straight", e);
                if (v == null) { type = "curve"; v = VariantFor("curve", e); }
            }
            else { type = "?"; v = null; }
            if (v == null) { errors.Add($"клетка {key}: нет кубика с выходами {string.Join(",", e)} ({type})"); continue; }
            var t = new Tile { T = type, V = v.Value, Sec = sec.TryGetValue(c, out var s) ? s : "" };
            if (type == "switch" && sw.TryGetValue(c, out var n)) { t.Name = n.Name; t.Group = n.Group; }
            if (sigs.TryGetValue(c, out var sl)) t.Sigs = sl;
            if (string.IsNullOrEmpty(t.Sec)) errors.Add($"клетка {key}: без участка");
            st.Tiles[key] = t;
        }
        foreach (var c in sw.Keys.Where(c => !ends.ContainsKey(c) || ends[c].Count != 3))
            errors.Add($"стрелка {sw[c].Name} в клетке {Core.Key(c.X, c.Y)} — у клетки не три выхода");
        foreach (var c in sigs.Keys.Where(c => !ends.ContainsKey(c)))
            errors.Add($"светофор {sigs[c][0].Name}: клетка {Core.Key(c.X, c.Y)} пустая");
        foreach (var c in forced.Keys.Where(c => !ends.ContainsKey(c)))
            errors.Add($"{forced[c]} в пустой клетке {Core.Key(c.X, c.Y)}");
        foreach (var (n, ty) in secTypes) st.Sections[n] = new SectionInfo { Type = ty };
        foreach (var (k, tx) in texts) st.Texts[k] = tx;
        Core.AssignSignalIds(st);
        return st;
    }

    public List<string> Errors => errors;
}
