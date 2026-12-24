using StationApp.Core;
using StationApp.Model;
using StationApp.Ui;

namespace StationApp.Zhiren;

// =====================================================================
//  СХЕМА СТАНЦИИ ЖИРЕН-АЙГЫР
//  По «Схем. плану Жирен-Айгыр (новый)»: 11 стрелок ЭЦ (съезды 2/4, 6/8, 5/7, 1/3; одиночные 10, 14, 11), пути IП, IIП, 4П,
//  тупик 14Т (216 м) за стрелкой 14, двухпутные перегоны КЭБ-1. Маневровых светофоров нет — манёвры лунно-белым на выходных.
//  По решению заказчика не рисуем знаки «ЗПТ» и «В.П.».
//
//  Слева — перегон на Копа (Шу): путь I — отправление (проходной 31), путь II — приём (проходной 2, входной Ч);
//          ЧД — входной по неправильному пути I.
//  Справа — перегон на Казыбек-Бек (Алматы): путь I — приём (проходной 1, входной Н), путь II — отправление (проходной 12);
//          НД — входной по неправильному пути II.
//
//  КООРДИНАТЫ: OX — x на обзорной картинке чертежа (2400 точек по ширине чертежа); ряды — путь I, II, 4П, тупик 14Т.
//  ТОПОЛОГИЯ и МАРШРУТЫ — как у программы Чемолган: «проходы» через участки, маршруты строятся перебором от светофоров.
// =====================================================================

public class ZhirenLayout : HandLayout
{
    public int TrainRoutes, ShuntRoutes;

    // ---------------- участки ----------------
    public TrackSection PerIL, IChGP, ChDP, PerIIL, IIChGP, ChP;      // перегон на Копа
    public TrackSection NP, INGP, PerIR, NDP, IINGP, PerIIR;           // перегон на Казыбек-Бек
    public TrackSection SP2_8, SP4_6, SP10, SP14, T14, P1, P2, P4, SP3_5, SP11, SP1_7;

    // ---------------- стрелки ----------------
    public RailSwitch W2_4, W6_8, W10, W14, W11, W5_7, W1_3;

    // ---------------- светофоры ----------------
    public RailSignal S31, S2, ChD, Ch, N, ND, S1, S12, H1, H2, H4, Ch1, Ch2, Ch4;
    readonly Dictionary<string, RailSignal> M = new();   // маневровых нет (общий код маршрутов их не требует)

    public ZhirenLayout(Interlocking il) : base(il)
    {
        View.Title = "Станция Жирен-Айгыр";
        View.Caption = "Ст. Жирен-Айгыр";

        BuildSections();
        BuildSwitches();
        BuildSignals();
        BuildTopology();
        BuildRoutes();
        BuildGeometry();
        // [ДОБАВЛЕНО 22.12.2026] справа — схема перегона Жирен-Айгыр – Казыбек Бек
        AddLine("Казыбек Бек, путь I", Dir.Left, X(2100), X(2400), YII + 100, INGP, PerIR);
        AddLine("Казыбек Бек, путь II", Dir.Right, X(2100), X(2400), YII + 150, IINGP, PerIIR);
        Join(Dir.Right, "zhiren-aigyr", "Перегон Жирен-Айгыр", ("I", PerIR, X(2410), YI), ("II", PerIIR, X(2410), YII));
        // [ДОБАВЛЕНО 24.12.2026] слева — станция Копа (схемы перегона между ними пока нет — стык прямо станция к станции)
        AddLine("Копа, путь I", Dir.Left, X(80), X(400), YII + 130, IChGP, PerIL);
        AddLine("Копа, путь II", Dir.Right, X(80), X(400), YII + 180, IIChGP, PerIIL);
        Join(Dir.Left, "kopa", "Копа", ("I", PerIL, X(80), YI), ("II", PerIIL, X(80), YII));
        Neighbors.TrainNumbers = 600;
        foreach (var r in View.Routes) r.Pieces = RoutePainter.Compute(G, r);

        foreach (var s in new[] { ChD, Ch, N, ND }) View.InviteSignals.Add(s);

        View.SpawnButtons.Add(("Копа → Ч (путь II)", () => Spawn(PerIIL, Dir.Right)));
        View.SpawnButtons.Add(("Копа → ЧД (неправ. I)", () => Spawn(PerIL, Dir.Right)));
        View.SpawnButtons.Add(("Казыбек-Бек → Н (путь I)", () => Spawn(PerIR, Dir.Left)));
        View.SpawnButtons.Add(("Казыбек-Бек → НД (неправ. II)", () => Spawn(PerIIR, Dir.Left)));

        foreach (var (n, s) in new[] { ("Путь IП", P1), ("Путь IIП", P2), ("Путь 4П", P4), ("Тупик 14Т", T14) })
            View.TrainPlaces.Add((n, s));
    }

    void Spawn(TrackSection at, Dir d)
    {
        if (at.Occupied) { IL.Say($"Поезд не может выйти: участок {at.Label} занят", LogKind.Refuse); return; }
        Trains?.Spawn(at, d);
    }

    // =================================================================
    //  УЧАСТКИ, СТРЕЛКИ, СВЕТОФОРЫ
    // =================================================================
    TrackSection S(string label, string title)
    {
        var s = IL.AddSection(label, title, label);
        View.Sections.Add(s);
        return s;
    }

    void BuildSections()
    {
        PerIL = S("I-Копа", "Перегон на Копа, путь I (за проходным 31)");
        IChGP = S("IЧГП", "Путь I перегона между проходным 31 и входным ЧД (1170 м)");
        ChDP = S("ЧДП", "Участок между входным ЧД и стрелкой 2 (путь I, 230 м)");
        PerIIL = S("II-Копа", "Перегон на Копа, путь II (до проходного 2)");
        IIChGP = S("IIЧГП", "Путь II перегона между проходным 2 и входным Ч (участок приближения, 1170 м)");
        ChP = S("ЧП", "Участок между входным Ч и стрелкой 4 (путь II, 265 м)");
        NP = S("НП", "Участок между стрелкой 3 и входным Н (путь I, 249 м)");
        INGP = S("IНГП", "Путь I перегона между входным Н и проходным 1 (участок приближения, 1193 м)");
        PerIR = S("I-Каз", "Перегон на Казыбек-Бек, путь I (за проходным 1)");
        NDP = S("НДП", "Участок между стрелкой 1 и входным НД (путь II, 214 м)");
        IINGP = S("IIНГП", "Путь II перегона между входным НД и проходным 12 (1193 м)");
        PerIIR = S("II-Каз", "Перегон на Казыбек-Бек, путь II (за проходным 12)");

        SP2_8 = S("2-8СП", "Стрелочный участок стрелок 2 и 8 (путь I)");
        SP4_6 = S("4-6СП", "Стрелочный участок стрелок 4 и 6 (путь II)");
        SP10 = S("10СП", "Стрелочный участок стрелки 10 (путь II)");
        SP14 = S("14СП", "Стрелочный участок стрелки 14 (у выходного Н4)");
        T14 = S("14Т", "Тупик 14Т за стрелкой 14 (216 м)");
        P1 = S("IП", "Главный путь IП");
        P2 = S("IIП", "Главный путь IIП");
        P4 = S("4П", "Приёмо-отправочный путь 4П");
        SP3_5 = S("3-5СП", "Стрелочный участок стрелок 5 и 3 (путь I)");
        SP11 = S("11СП", "Стрелочный участок стрелки 11 (путь II)");
        SP1_7 = S("1-7СП", "Стрелочный участок стрелок 7 и 1 (путь II)");
    }

    RailSwitch Sw(string label, string title, params TrackSection[] secs)
    {
        var sw = IL.AddSwitchL(label, label, title, secs);
        View.Switches.Add(sw);
        return sw;
    }

    void BuildSwitches()
    {
        W2_4 = Sw("2/4", "Съезд 2/4 между путями I и II", SP2_8, SP4_6);
        W6_8 = Sw("6/8", "Съезд 6/8 между путями II и I", SP4_6, SP2_8);
        W10 = Sw("10", "Стрелка 10: путь IIП (+) / путь 4П (−)", SP10);
        W14 = Sw("14", "Стрелка 14: путь 4П (+) / тупик 14Т (−)", SP14);
        W11 = Sw("11", "Стрелка 11: путь IIП (+) / путь 4П (−)", SP11);
        W5_7 = Sw("5/7", "Съезд 5/7 между путями II и I", SP1_7, SP3_5);
        W1_3 = Sw("1/3", "Съезд 1/3 между путями I и II", SP3_5, SP1_7);
    }

    static readonly string[] L_ENTRY = { "yellow", "green", "red", "yellow1", "white" };
    static readonly string[] L_EXIT = { "yellow", "green", "red", "white" };
    static readonly string[] L_BLOCK = { "yellow", "green", "red" };

    RailSignal Sig(string id, string title, SignalKind kind, Dir dir, string[] lamps) =>
        IL.AddSignal(new RailSignal { Id = id, Label = id, Title = title, Kind = kind, Dir = dir, Lamps = lamps });

    RailSignal Auto(string id, string title, Dir dir, TrackSection protects, RailSignal next)
    {
        var s = Sig(id, title, SignalKind.Automatic, dir, L_BLOCK);
        s.Protects = protects;
        s.Next = next;
        return s;
    }

    void BuildSignals()
    {
        ChD = Sig("ЧД", "Входной ЧД (с Копа по неправильному пути I)", SignalKind.Controlled, Dir.Right, L_ENTRY);
        Ch = Sig("Ч", "Входной Ч (с Копа по пути II)", SignalKind.Controlled, Dir.Right, L_ENTRY);
        N = Sig("Н", "Входной Н (с Казыбек-Бек по пути I)", SignalKind.Controlled, Dir.Left, L_ENTRY);
        ND = Sig("НД", "Входной НД (с Казыбек-Бек по неправильному пути II)", SignalKind.Controlled, Dir.Left, L_ENTRY);
        S31 = Auto("31", "Проходной 31 пути I на Копа (первый за станцией)", Dir.Left, PerIL, null);
        S2 = Auto("2", "Проходной 2 пути II от Копа (предвходной к Ч)", Dir.Right, IIChGP, Ch);
        S1 = Auto("1", "Проходной 1 пути I от Казыбек-Бек (предвходной к Н)", Dir.Left, INGP, N);
        S12 = Auto("12", "Проходной 12 пути II на Казыбек-Бек (первый за станцией)", Dir.Right, PerIIR, null);
        H1 = Sig("Н1", "Выходной Н1 с пути IП (на Копа)", SignalKind.Controlled, Dir.Left, L_EXIT);
        H2 = Sig("Н2", "Выходной Н2 с пути IIП (на Копа)", SignalKind.Controlled, Dir.Left, L_EXIT);
        H4 = Sig("Н4", "Выходной Н4 с пути 4П и тупика 14Т (на Копа)", SignalKind.Controlled, Dir.Left, L_EXIT);
        Ch1 = Sig("Ч1", "Выходной Ч1 с пути IП (на Казыбек-Бек)", SignalKind.Controlled, Dir.Right, L_EXIT);
        Ch2 = Sig("Ч2", "Выходной Ч2 с пути IIП (на Казыбек-Бек)", SignalKind.Controlled, Dir.Right, L_EXIT);
        Ch4 = Sig("Ч4", "Выходной Ч4 с пути 4П (на Казыбек-Бек)", SignalKind.Controlled, Dir.Right, L_EXIT);
    }

    // =================================================================
    //  ТОПОЛОГИЯ: проходы через участки и границы со светофорами
    // =================================================================
    sealed record Pass(TrackSection From, TrackSection To, (RailSwitch sw, bool plus)[] Req);
    readonly Dictionary<TrackSection, List<Pass>> passes = new();
    readonly Dictionary<(TrackSection, TrackSection), (RailSignal r, RailSignal l)> bnd = new();
    /// <summary>Концы перегонов: куда уходит поезд (слева — Копа, справа — Казыбек-Бек).</summary>
    readonly Dictionary<TrackSection, (Dir dir, string name)> exits = new();

    static (RailSwitch, bool) P(RailSwitch sw) => (sw, true);
    static (RailSwitch, bool) Mi(RailSwitch sw) => (sw, false);

    /// <summary>Проход через участок s слева направо: from (слева, null — упор) → to (справа, null — упор).</summary>
    void Pa(TrackSection s, TrackSection from, TrackSection to, params (RailSwitch, bool)[] req)
    {
        if (!passes.TryGetValue(s, out var l)) passes[s] = l = new();
        l.Add(new Pass(from, to, req));
    }

    /// <summary>Граница участков left | right; r — светофор для движения →, l — для движения ←.</summary>
    void B(TrackSection left, TrackSection right, RailSignal r = null, RailSignal l = null) => bnd[(left, right)] = (r, l);
    void B(TrackSection left, TrackSection right, string r, string l = null) =>
        B(left, right, r == null ? null : M[r], l == null ? null : M[l]);

    /// <summary>Простой путь (без стрелок) между двумя соседями.</summary>
    void Line(TrackSection s, TrackSection left, TrackSection right) => Pa(s, left, right);


    void BuildTopology()
    {
        // ---- перегоны ----
        Line(PerIL, null, IChGP); exits[PerIL] = (Dir.Left, "перегон на Копа (путь I)");
        Line(IChGP, PerIL, ChDP);
        Line(ChDP, IChGP, SP2_8);
        Line(PerIIL, null, IIChGP); exits[PerIIL] = (Dir.Left, "перегон на Копа (путь II)");
        Line(IIChGP, PerIIL, ChP);
        Line(ChP, IIChGP, SP4_6);
        Line(NP, SP3_5, INGP);
        Line(INGP, NP, PerIR);
        Line(PerIR, INGP, null); exits[PerIR] = (Dir.Right, "перегон на Казыбек-Бек (путь I)");
        Line(NDP, SP1_7, IINGP);
        Line(IINGP, NDP, PerIIR);
        Line(PerIIR, IINGP, null); exits[PerIIR] = (Dir.Right, "перегон на Казыбек-Бек (путь II)");

        // ---- левая горловина ----
        Pa(SP2_8, ChDP, P1, P(W2_4), P(W6_8));
        Pa(SP2_8, ChDP, SP4_6, Mi(W2_4));
        Pa(SP2_8, SP4_6, P1, Mi(W6_8));
        Pa(SP4_6, ChP, SP10, P(W2_4), P(W6_8));
        Pa(SP4_6, ChP, SP2_8, P(W2_4), Mi(W6_8));
        Pa(SP4_6, SP2_8, SP10, Mi(W2_4), P(W6_8));
        Pa(SP10, SP4_6, P2, P(W10));
        Pa(SP10, SP4_6, SP14, Mi(W10));
        Pa(SP14, SP10, P4, P(W14));
        Pa(SP14, SP10, T14, Mi(W14));
        Line(T14, SP14, null);

        // ---- пути ----
        Line(P1, SP2_8, SP3_5);
        Line(P2, SP10, SP11);
        Line(P4, SP14, SP11);

        // ---- правая горловина ----
        Pa(SP11, P2, SP1_7, P(W11));
        Pa(SP11, P4, SP1_7, Mi(W11));
        Pa(SP3_5, P1, NP, P(W5_7), P(W1_3));
        Pa(SP3_5, P1, SP1_7, P(W5_7), Mi(W1_3));
        Pa(SP3_5, SP1_7, NP, Mi(W5_7), P(W1_3));
        Pa(SP1_7, SP11, NDP, P(W5_7), P(W1_3));
        Pa(SP1_7, SP11, SP3_5, Mi(W5_7));
        Pa(SP1_7, SP3_5, NDP, Mi(W1_3));

        // ---- границы и светофоры ----
        B(PerIL, IChGP, null, S31);
        B(IChGP, ChDP, ChD, null);
        B(PerIIL, IIChGP, S2, null);
        B(IIChGP, ChP, Ch, null);
        B(SP2_8, P1, null, H1);
        B(SP10, P2, null, H2);
        B(SP10, SP14, null, H4);
        B(P1, SP3_5, Ch1, null);
        B(P2, SP11, Ch2, null);
        B(P4, SP11, Ch4, null);
        B(NP, INGP, null, N);
        B(INGP, PerIR, null, S1);
        B(NDP, IINGP, null, ND);
        B(IINGP, PerIIR, S12, null);

        foreach (var ((l, r), (sr, sl)) in bnd)
        {
            if (sr != null && sr.Approach == null) sr.Approach = l;
            if (sl != null && sl.Approach == null) sl.Approach = r;
        }
    }

    RailSignal SigAt(TrackSection a, TrackSection b, Dir d)
    {
        // a → b по направлению d
        if (d == Dir.Right) return bnd.TryGetValue((a, b), out var x) ? x.r : null;
        return bnd.TryGetValue((b, a), out var y) ? y.l : null;
    }

    /// <summary>Куда можно уйти из s (пришли из from; null — неизвестно) по направлению d: (куда, условия стрелок).</summary>
    IEnumerable<(TrackSection to, (RailSwitch sw, bool plus)[] req)> Outs(TrackSection s, TrackSection from, Dir d)
    {
        if (!passes.TryGetValue(s, out var l)) yield break;
        foreach (var p in l)
        {
            var (a, b) = d == Dir.Right ? (p.From, p.To) : (p.To, p.From);
            if (from == null || a == from) yield return (b, p.Req);
        }
    }

    /// <summary>[ДОБАВЛЕНО 24.12.2026] Взрез: куда ведут стрелки, если дальше хода нет, — TrainSim взрезает ту, что мешает уйти туда.</summary>
    public override TrackSection Toward(TrackSection s, Dir d)
    {
        if (!passes.TryGetValue(s, out var l)) return null;
        var ways = l.Select(p => d == Dir.Right ? (from: p.From, to: p.To, req: p.Req) : (from: p.To, to: p.From, req: p.Req)).ToList();
        var prev = PrevOf(s, d);
        return Against(prev != null && ways.Any(w => w.from == prev) ? ways.Where(w => w.from == prev) : ways);
    }

    static bool Holds((RailSwitch sw, bool plus)[] req) => req.All(x => x.sw.Plus == x.plus);

    /// <summary>Откуда пришёл поезд, голова которого на s (второй участок поезда), — нужен для участков с несколькими стрелками.</summary>
    TrackSection PrevOf(TrackSection s, Dir d) =>
        Trains?.Trains.FirstOrDefault(t => t.Head == s && t.Dir == d && t.Cells.Count > 1)?.Cells[1];

    // =================================================================
    //  ДВИЖЕНИЕ ПОЕЗДОВ: куда поезд поедет из участка
    // =================================================================
    public override TrackStep Next(TrackSection s, Dir d)
    {
        if (exits.TryGetValue(s, out var ex) && ex.dir == d)
            return new TrackStep { Exit = true, ExitName = ex.name, Dir = d };

        var prev = PrevOf(s, d);
        var outs = Outs(s, prev, d).ToList();
        if (outs.Count == 0 && prev != null) outs = Outs(s, null, d).ToList();
        if (outs.Count == 0) return null;
        if (outs.All(o => o.to == null)) return new TrackStep { Buffer = true, Dir = d };
        var ok = outs.Where(o => o.to != null && Holds(o.req)).ToList();
        if (ok.Count == 0) return null;                              // стрелка не по ходу — дальше хода нет (взрез ищет TrainSim)
        var to = ok[0].to;
        // на перегон с горловины — только поезд по маршруту отправления (манёвры за границу станции не выходят)
        bool outward = (d == Dir.Left && (s == ChDP || s == ChP)) || (d == Dir.Right && (s == NP || s == NDP));
        if (outward && s.LockedBy is not { Shunting: false } && s.TrainCount > 0 &&
            Trains?.Trains.Any(t => t.Head == s && t.Dir == d && t.Shunting) == true) return null;
        return new TrackStep { Section = to, Dir = d, Signal = SigAt(s, to, d) };
    }

    // =================================================================
    //  МАРШРУТЫ: перебор проходов от каждого светофора
    // =================================================================
    HashSet<TrackSection> Receiving => new() { P1, P2, P4 };

    /// <summary>Горловина → перегон: (участок, направление) → участок перегона.</summary>
    TrackSection OutwardExit(TrackSection s, Dir d) =>
        d == Dir.Left ? (s == ChDP ? IChGP : s == ChP ? IIChGP : null)
                      : (s == NP ? INGP : s == NDP ? IINGP : null);

    bool InwardPass(TrackSection s, Dir d) =>
        d == Dir.Right ? (s == ChDP || s == ChP) : (s == NP || s == NDP);

    static bool IsSwitchSec(TrackSection s) => s.Label.EndsWith("СП");

    sealed class RouteCand
    {
        public List<TrackSection> Secs = new();
        public List<(RailSwitch sw, bool plus)> Req = new();
        public TrackSection Dest, Exit;
        public RailSignal End;
    }

    (TrackSection first, TrackSection from)? StartOf(RailSignal s)
    {
        foreach (var ((l, r), (sr, sl)) in bnd)
        {
            if (sr == s) return (r, l);
            if (sl == s) return (l, r);
        }
        return null;
    }

    static bool Merge(List<(RailSwitch sw, bool plus)> acc, (RailSwitch sw, bool plus)[] add, out List<(RailSwitch, bool)> res)
    {
        res = new List<(RailSwitch, bool)>(acc);
        foreach (var x in add)
        {
            var have = res.FirstOrDefault(y => y.Item1 == x.sw);
            if (have.Item1 != null) { if (have.Item2 != x.plus) return false; continue; }
            res.Add(x);
        }
        return true;
    }

    List<RouteCand> Search(RailSignal start, bool shunt)
    {
        var res = new List<RouteCand>();
        if (StartOf(start) is not { } st) return res;
        var d = start.Dir;
        void Visit(TrackSection prev, TrackSection cur, List<TrackSection> secs, List<(RailSwitch, bool)> req, int depth)
        {
            if (depth > 30 || secs.Contains(cur)) return;
            if (!shunt)
            {
                if (Receiving.Contains(cur))
                {
                    // путь 4П с нечётной стороны кончается не у стыка, а у выходного Н4 за стрелкой 14: 14СП — часть пути приёма
                    if (cur == P4 && d == Dir.Left && Merge(req, new[] { P(W14) }, out var r4))
                    {
                        res.Add(new RouteCand { Secs = secs.Append(cur).Append(SP14).ToList(), Req = r4, Dest = cur, End = H4 });
                        return;
                    }
                    res.Add(new RouteCand { Secs = secs.Append(cur).ToList(), Req = req, Dest = cur, End = OutSignal(cur, d) });
                    return;
                }
                if (OutwardExit(cur, d) is { } ex)
                {
                    var far = Outs(ex, cur, d).FirstOrDefault().to;
                    res.Add(new RouteCand { Secs = secs.Append(cur).ToList(), Req = req, Dest = ex, Exit = ex,
                                            End = far != null ? SigAt(ex, far, d) : null });
                    return;
                }
                if (!IsSwitchSec(cur) && !InwardPass(cur, d)) return;
            }
            else if (!IsSwitchSec(cur))
            {
                res.Add(new RouteCand { Secs = secs, Req = req, Dest = cur, End = AnySignal(prev, cur, d) });
                return;
            }
            foreach (var (to, rq) in Outs(cur, prev, d))
            {
                if (to == null) continue;
                if (!Merge(req, rq, out var nr)) continue;
                if (shunt && SigAt(cur, to, d) is { } stop)
                {
                    // за границей — попутный светофор: маршрут кончается здесь (М6 → М38)
                    res.Add(new RouteCand { Secs = secs.Append(cur).ToList(), Req = nr, Dest = cur, End = stop });
                    continue;
                }
                Visit(cur, to, secs.Append(cur).ToList(), nr, depth + 1);
            }
        }
        Visit(st.from, st.first, new List<TrackSection>(), new List<(RailSwitch, bool)>(), 0);
        return res;
    }

    /// <summary>Светофор на выходе из пути s по направлению d (выходной в конце пути приёма).</summary>
    RailSignal OutSignal(TrackSection s, Dir d)
    {
        foreach (var (to, _) in Outs(s, null, d))
            if (to != null && SigAt(s, to, d) is { } x) return x;
        return null;
    }

    /// <summary>Светофор на границе prev | cur любого направления (конец маневрового маршрута).</summary>
    RailSignal AnySignal(TrackSection prev, TrackSection cur, Dir d)
    {
        if (prev == null) return null;
        var (l, r) = d == Dir.Right ? (prev, cur) : (cur, prev);
        return bnd.TryGetValue((l, r), out var x) ? (d == Dir.Right ? x.r ?? x.l : x.l ?? x.r) : null;
    }

    string ExitName(TrackSection ex) =>
        ex == IChGP ? "Копа (путь I)" : ex == IIChGP ? "Копа (путь II, неправильный)"
        : ex == IINGP ? "Казыбек-Бек (путь II)" : ex == INGP ? "Казыбек-Бек (путь I, неправильный)" : ex.Label;

    /// <summary>Перегон, на который отправляем, свободен от поездов, идущих навстречу (и, при неправильном пути, совсем).</summary>
    Func<string> ExitPrecondition(TrackSection ex)
    {
        var (near, far) = ex == IChGP ? (IChGP, PerIL) : ex == IIChGP ? (IIChGP, PerIIL)
                        : ex == INGP ? (INGP, PerIR) : (IINGP, PerIIR);
        bool wrong = ex == IIChGP || ex == INGP;
        Dir towards = ex == IChGP || ex == IIChGP ? Dir.Right : Dir.Left;   // навстречу отправляемому
        return () =>
        {
            if (wrong && (near.Occupied || far.Occupied))
                return $"отправление по неправильному пути: перегон ({near.Label}, {far.Label}) должен быть свободен";
            if (Trains?.Trains.Any(t => t.Dir == towards && t.Cells.Any(c => c == near || c == far)) == true)
                return $"по этому пути перегона навстречу идёт поезд";
            return null;
        };
    }

    void BuildRoutes()
    {
        var trainStarts = new[] { ChD, Ch, N, ND, H1, H2, H4, Ch1, Ch2, Ch4 };
        var shuntStarts = M.Values.Concat(new[] { H1, H2, H4, Ch1, Ch2, Ch4 });
        foreach (var (starts, shunt) in new[] { (trainStarts.AsEnumerable(), false), (shuntStarts, true) })
            foreach (var s in starts)
            {
                var seen = new HashSet<string>();
                foreach (var c in Search(s, shunt).OrderBy(c => c.Req.Count(x => !x.plus)).ThenBy(c => c.Secs.Count))
                {
                    string target = c.Exit != null ? ExitName(c.Exit)
                                  : shunt && IsSwitchSec(c.Dest) && c.End != null ? c.End.Label : c.Dest.Label;
                    string key = target + "|" + c.End?.Id;
                    if (!seen.Add(key)) continue;          // тот же маршрут другим ходом — оставляем самый прямой
                    var name = $"{s.Label} → {target}";
                    var r = new RailRoute
                    {
                        Id = (shunt ? "М:" : "П:") + name,
                        Name = name,
                        Shunting = shunt,
                        Start = s,
                        End = c.End,
                        Dest = c.Dest,
                        ExitSection = c.Exit,
                        Diverging = c.Req.Any(x => !x.plus),
                    };
                    r.Sections.AddRange(c.Secs);
                    r.Switches.AddRange(c.Req);
                    if (c.Exit != null) r.Precondition = ExitPrecondition(c.Exit);
                    IL.AddRoute(r);
                    View.Routes.Add(r);
                    if (shunt) ShuntRoutes++; else TrainRoutes++;
                }
            }
    }


    // =================================================================
    //  ГЕОМЕТРИЯ: x — по обзорной картинке чертежа (OX), ряды — пути I, II, 4П, тупик 14Т
    // =================================================================
    static float X(float ox) => (ox - 60) * 1.25f;
    const float YI = 300, YII = 420, Y4 = 510, YT = 580;   // [22.12.2026] между I и II — 120, как у соседних станций: у ДНЦ пути сходятся (было 90)

    int pc;
    void Pc(TrackSection s, params (float, float)[] pts) => G.Piece("p" + ++pc, s.Id, pts);
    void Br(TrackSection s, RailSwitch sw, bool straight, bool pointAtStart, params (float, float)[] pts) =>
        G.Branch("b" + ++pc, s.Id, sw.Id, straight, pointAtStart, pts);
    static (float, float) Q(float ox, float y) => (X(ox), y);

    void BuildGeometry()
    {
        var g = G;
        g.DesignW = X(2420);
        g.DesignH = 750;
        float midI2 = (YI + YII) / 2;

        // ---------- путь I ----------
        Pc(PerIL, Q(78, YI), Q(190, YI));
        Pc(IChGP, Q(190, YI), Q(428, YI));
        Pc(ChDP, Q(428, YI), Q(595, YI));
        Pc(SP2_8, Q(595, YI), Q(610, YI));
        Br(SP2_8, W2_4, true, true, Q(610, YI), Q(728, YI));
        Br(SP2_8, W2_4, false, true, Q(610, YI), Q(665, midI2));
        Br(SP2_8, W6_8, true, false, Q(728, YI), Q(845, YI));
        Br(SP2_8, W6_8, false, false, Q(790, midI2), Q(845, YI));
        Pc(SP2_8, Q(845, YI), Q(998, YI));
        Pc(P1, Q(998, YI), Q(1570, YI));
        Pc(SP3_5, Q(1570, YI), Q(1665, YI));
        Br(SP3_5, W5_7, true, false, Q(1665, YI), Q(1775, YI));
        Br(SP3_5, W5_7, false, false, Q(1720, midI2), Q(1775, YI));
        Pc(SP3_5, Q(1775, YI), Q(1800, YI));
        Br(SP3_5, W1_3, true, true, Q(1800, YI), Q(1870, YI));
        Br(SP3_5, W1_3, false, true, Q(1800, YI), Q(1855, midI2));
        Pc(NP, Q(1870, YI), Q(2090, YI));
        Pc(INGP, Q(2090, YI), Q(2340, YI));
        Pc(PerIR, Q(2340, YI), Q(2410, YI));

        // ---------- путь II ----------
        Pc(PerIIL, Q(78, YII), Q(190, YII));
        Pc(IIChGP, Q(190, YII), Q(428, YII));
        Pc(ChP, Q(428, YII), Q(612, YII));
        Br(SP4_6, W2_4, true, false, Q(612, YII), Q(720, YII));
        Br(SP4_6, W2_4, false, false, Q(665, midI2), Q(720, YII));
        Pc(SP4_6, Q(720, YII), Q(735, YII));
        Br(SP4_6, W6_8, true, true, Q(735, YII), Q(805, YII));
        Br(SP4_6, W6_8, false, true, Q(735, YII), Q(790, midI2));
        Pc(SP10, Q(805, YII), Q(860, YII));
        Br(SP10, W10, true, true, Q(860, YII), Q(975, YII));
        Br(SP10, W10, false, true, Q(860, YII), Q(965, Y4), Q(990, Y4));
        Pc(P2, Q(975, YII), Q(1490, YII));
        Br(SP11, W11, true, false, Q(1490, YII), Q(1625, YII));
        Br(SP11, W11, false, false, Q(1490, Y4), Q(1520, Y4), Q(1625, YII));
        Pc(SP11, Q(1625, YII), Q(1645, YII));
        Pc(SP1_7, Q(1645, YII), Q(1665, YII));
        Br(SP1_7, W5_7, true, true, Q(1665, YII), Q(1787, YII));
        Br(SP1_7, W5_7, false, true, Q(1665, YII), Q(1720, midI2));
        Br(SP1_7, W1_3, true, false, Q(1787, YII), Q(1910, YII));
        Br(SP1_7, W1_3, false, false, Q(1855, midI2), Q(1910, YII));
        Pc(SP1_7, Q(1910, YII), Q(1920, YII));
        Pc(NDP, Q(1920, YII), Q(2090, YII));
        Pc(IINGP, Q(2090, YII), Q(2340, YII));
        Pc(PerIIR, Q(2340, YII), Q(2410, YII));

        // ---------- путь 4П и тупик 14Т ----------
        Pc(SP14, Q(990, Y4), Q(1050, Y4));
        Br(SP14, W14, true, true, Q(1050, Y4), Q(1135, Y4));
        Br(SP14, W14, false, true, Q(1050, Y4), Q(1120, YT), Q(1135, YT));
        Pc(P4, Q(1135, Y4), Q(1490, Y4));
        Pc(T14, Q(1135, YT), Q(1195, YT));
        g.Buffers.Add(new PointF(X(1195), YT));

        // ---------- стыки ----------
        foreach (var ox in new float[] { 190, 428, 595, 998, 1570, 1870, 2090, 2340 }) g.Joint(X(ox), YI);
        foreach (var ox in new float[] { 190, 428, 612, 805, 975, 1490, 1645, 1920, 2090, 2340 }) g.Joint(X(ox), YII);
        foreach (var ox in new float[] { 990, 1135, 1490 }) g.Joint(X(ox), Y4);
        g.Joint(X(1135), YT);
        foreach (var ox in new float[] { 665, 790, 1720, 1855 }) g.Joint(X(ox), midI2);

        // ---------- светофоры (нечётные ← над путём, чётные → под путём) ----------
        g.Sig(S31, X(190), YI, true); g.Sig(ChD, X(428), YI, false); g.Sig(H1, X(998), YI, true);
        g.Sig(Ch1, X(1570), YI, false); g.Sig(N, X(2090), YI, true); g.Sig(S1, X(2340), YI, true);
        g.Sig(S2, X(190), YII, false); g.Sig(Ch, X(428), YII, false); g.Sig(H2, X(975), YII, true);
        g.Sig(Ch2, X(1490), YII, false); g.Sig(ND, X(2090), YII, true); g.Sig(S12, X(2340), YII, false);
        g.Sig(H4, X(990), Y4, true); g.Sig(Ch4, X(1490), Y4, false);

        // ---------- номера стрелок ----------
        g.SwLabel("2", W2_4, X(610), YI - 20); g.SwLabel("8", W6_8, X(845), YI - 20);
        g.SwLabel("4", W2_4, X(700), YII + 20); g.SwLabel("6", W6_8, X(755), YII + 20);
        g.SwLabel("10", W10, X(860), YII + 20); g.SwLabel("14", W14, X(1050), Y4 - 20);
        g.SwLabel("11", W11, X(1605), YII + 20); g.SwLabel("7", W5_7, X(1685), YII + 20);
        g.SwLabel("5", W5_7, X(1775), YI - 20); g.SwLabel("3", W1_3, X(1800), YI - 20);
        g.SwLabel("1", W1_3, X(1910), YII + 20);

        // ---------- надписи ----------
        g.Text("← Копа (Шу)", X(80), YI - 70, 10f, true);
        g.Text("Казыбек-Бек (Алматы) →", X(2190), YI - 70, 10f, true);
        g.Text("Двухпутная автоблокировка КЭБ-1, движение по неправильному пути по сигналам АЛС", X(80), YII + 100, 8.5f);
        g.Text("Пост ЭЦ", X(1320), YT + 40, 9f, true);
        g.Text("П.З.", X(1230), YT + 40, 9f);
        g.Boundaries.Add(new PointF(X(428), YII + 60));
        g.Boundaries.Add(new PointF(X(2090), YII + 60));
        g.AutoSectionLabels();
    }
}
