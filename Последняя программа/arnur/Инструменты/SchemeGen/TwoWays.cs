using StationEditor.Model;

namespace SchemeGen;

// =====================================================================
//  [ДОБАВЛЕНО 17.12.2026] Проверка «бесшовного» движения (Машинист 1.31): участок, через который при одних и тех же
//  положениях стрелок идут два разных пути (въехал с одного места — выезжает в одно, с другого — в другое).
//  «Станция по схеме» (JsonLayout.Step) знает только участок, а не место въезда, и без маршрута берёт первый выход —
//  поезд «перескакивает» на соседний путь. Так было на Казыбек Бек: 17-19СП (стрелка 19 на ходовом пути, 17 — на IVБП).
//  Повторяет обход клеток JsonLayout.Step: вход — с границы участка против хода, дальше по клеткам участка до чужого участка.
// =====================================================================
static class TwoWays
{
    public static List<string> Find(Station st)
    {
        var res = new List<string>();
        var bySec = st.Tiles.Where(p => !string.IsNullOrEmpty(p.Value.Sec)).GroupBy(p => p.Value.Sec);
        foreach (var sec in bySec)
        {
            var keys = sec.Select(p => p.Key).ToList();
            var groups = keys.Where(k => st.Tiles[k].T == "switch").Select(k => Core.SwitchGroup(k, st.Tiles[k])).Distinct().ToList();
            if (groups.Count > 10) continue;
            foreach (bool right in new[] { true, false })
                for (int mask = 0; mask < 1 << groups.Count; mask++)
                {
                    bool Ok(string k, bool? need) =>
                        need == null || ((mask >> groups.IndexOf(Core.SwitchGroup(k, st.Tiles[k]))) & 1) == 0 == need.Value;
                    var exits = new Dictionary<string, string>();   // выход → откуда въехал
                    foreach (var k in keys)
                    {
                        var t = st.Tiles[k];
                        if (t.T is "exit" or "buffer") continue;
                        foreach (var back in Core.EndsOf(t).Where(e => Core.IsRight(e) != right))
                        {
                            var nb = Core.NeighborOf(st, k, back);
                            if (nb != null && nb.Tile.Sec == sec.Key) continue;
                            foreach (var o in Core.Through(t, back).Where(o => Ok(k, o.Need)))
                            {
                                string to = Walk(st, sec.Key, k, o.Out, Ok);
                                if (to != null) exits.TryAdd(to, nb?.Tile.Sec ?? "край");
                            }
                        }
                    }
                    if (exits.Count > 1)
                    {
                        string pos = string.Join(" ", groups.Select((g, i) => g.Replace("g:", "").Replace("k:", "") + (((mask >> i) & 1) == 0 ? "+" : "−")));
                        res.Add($"{sec.Key} {(right ? "→" : "←")} при {pos}: " + string.Join(", ", exits.Select(e => $"с {e.Value} на {e.Key}")));
                        goto nextSec;
                    }
                }
            nextSec:;
        }
        return res;
    }

    static string Walk(Station st, string sec, string key, string outSide, Func<string, bool?, bool> ok)
    {
        for (int guard = 0; guard < 400; guard++)
        {
            var nb = Core.NeighborOf(st, key, outSide);
            if (nb == null) return null;
            if (nb.Tile.Sec != sec) return nb.Tile.Sec;
            if (nb.Tile.T is "exit" or "buffer") return "торец";
            var outs = Core.Through(nb.Tile, nb.InSide).Where(o => ok(nb.Key, o.Need)).ToList();
            if (outs.Count == 0) return null;
            key = nb.Key;
            outSide = outs[0].Out;
        }
        return null;
    }
}
