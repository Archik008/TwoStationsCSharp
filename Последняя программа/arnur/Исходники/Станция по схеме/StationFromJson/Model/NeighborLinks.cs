using System.Text.Json;
using System.Text.Json.Serialization;
using StationApp.Core;

namespace StationApp.Model;

// =====================================================================
//  СВЯЗЬ С СОСЕДНИМИ СТАНЦИЯМИ ДЛЯ ПРОГРАММ ПО СХЕМЕ  [ДОБАВЛЕНО 22.12.2026]
//  Соседи и пути — в настройке станции (neighbors): кто слева и справа и какой участок у края схемы — путь I, путь II.
//  Отличие от АКЖТ — Алгабас: там один и тот же участок перегона нарисован у обеих станций (общие участки), здесь
//  схемы ПРОДОЛЖАЮТ друг друга: у левой станции последний блок-участок, у правой — следующий за ним.
//
//  По каждому пути (стыку):
//    • поезд ушёл за край схемы → появляется у соседа на его крайнем участке: тот же номер, вагоны, машинист;
//    • крайний участок соседа занят → поезд ждёт у края (не теряется); последний светофор перед краем видит, занят ли
//      блок-участок соседа и что горит на его первом светофоре;
//    • направление перегона общее: смена — с согласия соседа (DispatchMirror, как у АКЖТ и Алгабаса);
//    • маршрут отправления подсвечивает этот путь перегона и у соседа.
//  Соседа нет на связи — всё как раньше: поезд уходит со схемы, направление меняется только у нас.
//  Перегон отдельной схемой (Жирен-Айгыр – Казыбек Бек, Чемолган – Аксенгир): путь один, соседей двое — направление меняется,
//  только если согласны оба; просьбу одной станции перегон передаёт другой, маршрут отправления виден сквозь него.
// =====================================================================

public sealed class NeighborSetting
{
    [JsonPropertyName("left")] public string Left { get; set; }
    [JsonPropertyName("right")] public string Right { get; set; }
    /// <summary>Номера поездов этой станции — с года и этого числа (чётное), чтобы не совпадали с соседями: 100 → 2026101, 2026102…</summary>
    [JsonPropertyName("trainNumbers")] public int TrainNumbers { get; set; }
    /// <summary>Как называть соседа в окнах и журнале.</summary>
    [JsonPropertyName("leftName")] public string LeftName { get; set; }
    [JsonPropertyName("rightName")] public string RightName { get; set; }
    /// <summary>Пути перегона к соседу: путь («I», «II») → наш участок у края схемы. Имя пути у обеих станций одно.</summary>
    [JsonPropertyName("leftTracks")] public Dictionary<string, string> LeftTracks { get; set; }
    [JsonPropertyName("rightTracks")] public Dictionary<string, string> RightTracks { get; set; }
}

/// <summary>Что нужно связи от схемы: и у станции из файла (JsonLayout), и у нарисованной в коде (HandLayout).</summary>
public interface ILinkLayout
{
    Interlocking Il { get; }
    NeighborSetting Neighbors { get; }
    IReadOnlyList<DirectionLine> LinkLines { get; }
    List<string> LinkNotes { get; }
    TrackSection SectionByName(string name);
    (List<TrackSection> block, RailSignal first) BlockFromEdge(TrackSection edge, Dir inward);
    RailSignal LastBeforeEdge(TrackSection edge, Dir outward);
}

public class NeighborLinks
{
    /// <summary>Стык с соседом по одному пути перегона.</summary>
    class Joint
    {
        public string Wire;                 // имя пути в сети — одинаковое у обеих станций: «левая/правая/I»
        public DispatchMirror Link;
        public Dir Side;                    // с какой стороны схемы сосед; туда же уходит поезд
        public TrackSection Edge;           // наш крайний участок
        public DirectionLine Line;          // направление этого пути (null — не меняется)
        public List<TrackSection> Block;    // от края до нашего первого светофора для поезда от соседа
        public RailSignal First;            // этот светофор
        public readonly Queue<JsonElement> Waiting = new();   // поезда от соседа, пока крайний участок занят
    }

    readonly Interlocking il;
    readonly TrainSim trains;
    readonly List<DispatchMirror> links = new();
    readonly List<Joint> joints = new();

    public NeighborLinks(ILinkLayout lay, TrainSim trains, bool on)
    {
        il = lay.Il;
        this.trains = trains;
        if (on && lay.Neighbors is { } nb)
        {
            Add(lay, Dir.Left, nb.Left, nb.LeftName, nb.LeftTracks);
            Add(lay, Dir.Right, nb.Right, nb.RightName, nb.RightTracks);
        }
        if (joints.Count == 0) return;
        trains.Exited += OnExited;
        trains.HoldExit = HoldExit;
        DispatchLink.EventReceived += OnEvent;

        // путь от одного соседа до другого (схема перегона) — направление согласуют оба
        foreach (var l in links)
        {
            l.Hold = line => changing == line;
            l.Transit = (line, target, aux, seconds, done) =>
                joints.FirstOrDefault(j => j.Line == line && j.Link != l)?.Link.Ask(line, target, aux, seconds, done);
        }
        var gate = il.DirectionGate;
        il.DirectionGate = (line, dir, aux) =>
            joints.Where(j => j.Line == line).Select(j => j.Link).Distinct().Count() > 1 ? AskBoth(line, dir, aux) : gate?.Invoke(line, dir, aux) ?? false;
    }

    DirectionLine changing;

    /// <summary>Направление меняют на схеме перегона: спросить по очереди обоих соседей (кто на связи).</summary>
    bool AskBoth(DirectionLine line, Dir target, bool aux)
    {
        var on = joints.Where(j => j.Line == line && Peer(j) != null).Select(j => j.Link).Distinct().ToList();
        if (on.Count == 0) return false;
        changing = line;
        void End(string refuse, int agreed)
        {
            line.SyncTimer = 0;
            if (refuse == null)
            {
                if (aux) il.StartAuxDirection(line);
                else il.SetDirection(line, target, $"{line.Title}: направление изменено ({string.Join(", ", on.Select(l => l.PeerName))} — согласны)");
            }
            else
            {
                foreach (var l in on.Take(agreed)) l.Assert(line);     // кто уже согласился — вернётся к прежнему
                il.Say($"ОТКАЗ смены направления {line.Title}: {refuse}", LogKind.Refuse);
            }
            changing = null;
            il.NotifyChanged();
        }
        void Next(int i)
        {
            if (i == on.Count) { End(null, i); return; }
            line.SyncTimer = on[i].RequestSeconds + 5;
            line.SyncTimeoutText = "";
            if (on[i].Ask(line, target, aux, on[i].RequestSeconds, (ok, why) => { if (ok) Next(i + 1); else End(why, i); }) == null) Next(i + 1);
        }
        il.Say($"{line.Title}: смена направления — запрос соседним станциям ({string.Join(", ", on.Select(l => l.PeerName))})", LogKind.Info);
        Next(0);
        il.NotifyChanged();
        return true;
    }

    void Add(ILinkLayout lay, Dir side, string peer, string peerName, Dictionary<string, string> tracks)
    {
        if (string.IsNullOrWhiteSpace(peer) || tracks == null || tracks.Count == 0) return;
        peer = peer.Trim();
        string me = DispatchLink.StationId;
        var mine = new List<Joint>();
        foreach (var (track, name) in tracks)
        {
            var edge = lay.SectionByName(name);
            if (edge == null) { lay.LinkNotes.Add($"Соседняя станция: участка «{name}» (путь {track}) нет в схеме — поезда по нему не переходят."); continue; }
            var (block, first) = lay.BlockFromEdge(edge, side == Dir.Left ? Dir.Right : Dir.Left);
            mine.Add(new Joint
            {
                Wire = (side == Dir.Left ? $"{peer}/{me}" : $"{me}/{peer}") + "/" + track,
                Side = side, Edge = edge, Block = block, First = first,
                Line = lay.LinkLines.FirstOrDefault(l => l.Sections.Contains(edge)),
            });
        }
        if (mine.Count == 0) return;
        var none = Array.Empty<(string, string)>();
        var link = new DispatchMirror(il, trains, peer, string.IsNullOrWhiteSpace(peerName) ? peer : peerName.Trim(), none, none,
            mine.Where(j => j.Line != null).Select(j => (j.Wire, j.Line)).ToArray(), none) { SelfPublish = false };
        links.Add(link);
        foreach (var j in mine)
        {
            j.Link = link;
            joints.Add(j);
            // последний светофор перед краем: дальше — блок-участок и светофор соседа
            if (lay.LastBeforeEdge(j.Edge, side) is { } last) last.Beyond = () => Beyond(j);
        }
    }

    static PeerState Peer(Joint j) => DispatchLink.Enabled ? DispatchLink.Peer(j.Link.PeerId) : null;

    /// <summary>Занят ли блок-участок соседа и что на его первом светофоре; null — соседа нет на связи.</summary>
    static (bool occupied, Aspect? next)? Beyond(Joint j)
    {
        if (Peer(j) is not { } p || !p.Sections.TryGetValue(j.Wire, out var occ)) return null;
        return (occ || j.Waiting.Count > 0,
                p.Signals.TryGetValue(j.Wire, out var t) && Enum.TryParse<Aspect>(t, out var a) && Enum.IsDefined(a) ? a : null);
    }

    // =================================================================
    //  ПОЕЗДА
    // =================================================================
    Joint At(TrackSection s, Dir d) => joints.FirstOrDefault(j => j.Edge == s && j.Side == d);

    string HoldExit(VirtualTrain t, TrackSection from) =>
        At(from, t.Dir) is { } j && Beyond(j) is { occupied: true } ? $"стоит на {from.Label}: впереди у станции {j.Link.PeerName} занят перегон" : null;

    void OnExited(VirtualTrain t, TrackSection from, TrackStep step)
    {
        if (At(from, t.Dir) is not { } j || Peer(j) == null) return;
        if (DispatchLink.SendEvent(j.Link.PeerId, new { kind = "train_next", wire = j.Wire, dir = t.Dir.ToString(), number = t.Number, passport = Radio.Passport(t) }))
            il.Say($"Поезд №{t.Number} передан станции {j.Link.PeerName}", LogKind.Train);
    }

    void OnEvent(string from, JsonElement d)
    {
        if (Str(d, "kind") != "train_next") return;
        var j = joints.FirstOrDefault(x => x.Wire == Str(d, "wire") && x.Link.PeerId == from);
        if (j == null) return;
        j.Waiting.Enqueue(d.Clone());
        Accept(j);
    }

    /// <summary>Поезд от соседа — на крайний участок; занят — ждёт, пока освободится.</summary>
    void Accept(Joint j)
    {
        while (j.Waiting.Count > 0 && j.Edge.TrainCount == 0)
        {
            var d = j.Waiting.Dequeue();
            if (!Enum.TryParse<Dir>(Str(d, "dir"), out var dir)) continue;
            int number = d.TryGetProperty("number", out var n) && n.TryGetInt32(out var x) ? x : 0;
            var t = trains.SpawnFromNeighbor(j.Edge, dir, number, j.Link.PeerName);
            if (d.TryGetProperty("passport", out var pp)) Radio.ApplyPassport(t, pp);
        }
    }

    // =================================================================
    //  ТАКТ И ОБМЕН (как DispatchMirror у АКЖТ и Алгабаса)
    // =================================================================
    readonly Dictionary<string, string> signals = new(), routes = new();
    readonly Dictionary<string, (Dir dir, long ver)> lines = new();
    readonly Dictionary<string, bool> sections = new();

    public void Tick()
    {
        if (joints.Count == 0) return;
        foreach (var l in links) l.Tick();

        signals.Clear(); routes.Clear(); lines.Clear(); sections.Clear();
        bool changed = false;
        foreach (var j in joints)
        {
            Accept(j);
            bool own = il.Routes.Any(r => r.Active && !r.Shunting && r.Start.Dir == j.Side && r.ExitSection != null &&
                                          (r.ExitSection == j.Edge || j.Line?.Sections.Contains(r.ExitSection) == true));
            // перегон между двумя станциями: маршрут от любой виден на всём пути и у другой
            bool From(Joint x) => Peer(x)?.Routes.ContainsKey(x.Wire) == true;
            bool through = j.Line != null && joints.Any(x => x != j && x.Line == j.Line && From(x));
            bool remote = From(j) || through;
            foreach (var s in j.Line?.Sections ?? new() { j.Edge })
            {
                if (s.LineRouteOwn == own && s.LineRouteRemote == remote) continue;
                (s.LineRouteOwn, s.LineRouteRemote) = (own, remote);
                changed = true;
            }
            if (own || through) routes[j.Wire] = "train";
            sections[j.Wire] = j.Waiting.Count > 0 || j.Block.Any(s => s.Occupied);
            if (j.First != null) signals[j.Wire] = j.First.Aspect.ToString();
        }
        foreach (var l in links) l.CollectLines(lines);
        if (DispatchLink.Enabled) DispatchLink.Publish(signals, lines, sections, routes);
        if (changed) il.NotifyChanged();
    }

    /// <summary>Изменилась связь или состояние соседа.</summary>
    public void Apply()
    {
        foreach (var l in links) l.Apply();
        il.ComputeAspects();
    }

    static string Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : "";

    // =================================================================
    //  ДЛЯ ОБЩЕГО КОДА ОКНА И ДНЦ (те же имена, что у DispatchMirror)
    // =================================================================
    public bool HasPeers => links.Count > 0;
    public string PeerName => links.Count > 0 ? string.Join(", ", links.Select(l => l.PeerName)) : "—";
    public Action<ConsentRequest> AskConsent { set { foreach (var l in links) l.AskConsent = value; } }
    public IEnumerable<(string wire, DirectionLine line)> SharedLines => links.SelectMany(l => l.SharedLines);
    /// <summary>Общих (нарисованных у обеих) участков нет: схемы продолжают друг друга.</summary>
    public IEnumerable<(string wire, string id)> SharedSectionIds => Enumerable.Empty<(string, string)>();

    public string StatusText
    {
        get
        {
            if (!DispatchLink.Enabled) return "Связь: выключена";
            if (!DispatchLink.IsConnected) return "Связь: нет сервера";
            if (links.Count == 0) return "Связь: сервер на связи";
            var on = links.Where(l => DispatchLink.Peer(l.PeerId) != null).ToList();
            if (on.Count == 0) return "Связь: сервер есть, соседей нет";
            return on.Any(l => l.DirectionMismatch) ? $"Связь: {string.Join(", ", on.Select(l => l.PeerName))} на связи, направление НЕ совпадает"
                                                    : $"Связь: {string.Join(", ", on.Select(l => l.PeerName))} на связи";
        }
    }

    /// <summary>0 — выключена (серый), 1 — проблема (красный), 2 — хорошо (зелёный). Сосед не запущен — не ошибка: станция работает и одна.</summary>
    public int StatusLevel => !DispatchLink.Enabled ? 0 : !DispatchLink.IsConnected || links.Any(l => l.DirectionMismatch) ? 1 : 2;
}
