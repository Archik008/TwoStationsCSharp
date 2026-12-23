using StationApp.Core;
using StationApp.Model;
using StationApp.Ui;

namespace StationApp.Peregon;

// =====================================================================
//  ПЕРЕГОН ЧЕМОЛГАН — АКСЕНГИР
//  По «Путевому плану перегона Чемолган — Аксенгир» (19-04-25/8-SKB-СЦБ.2, ТОО «Саулет-SKB», 2020).
//
//  Двухпутная кодовая автоблокировка КЭБ-1:
//   путь I (верхний)  — нечётные поезда ← к Чемолгану: Аксенгир ЧД … 9 — 7 — 5 — 3 — 1 … Н (входной Чемолгана);
//   путь II (нижний)  — чётные поезда → к Аксенгиру: Чемолган НД … 10 — 8 — 6 — 4 — 2 … Ч (входной Аксенгира).
//   По неправильному пути — по сигналам АЛС (проходные не действуют): по I к ЧД Аксенгира, по II к НД Чемолгана.
//  Охраняемый переезд ПК 40272+12 демонтирован — вместо него путепровод ПК 40276+90 с заградительными З1–З4.
//  Второй путепровод ПК 40342+32 (З1–З4), металлические мосты (у второго — заградительные ЧЗ1, ЧЗ2), УКСПС ПК 40310+61,
//  пешеходный переход, оповестительные таблички.
//
//  Координата X — пикет чертежа: X = 80 + (метры от ПК 40270+00) × 0,36.
// =====================================================================

public class PeregonLayout : HandLayout
{
    // ---- участки: путь I и путь II, слева (Чемолган) направо (Аксенгир) ----
    public TrackSection I_N1, I_13, I_35, I_57, I_79, I_9ChD;
    public TrackSection II_ND10, II_108, II_86, II_64, II_42, II_2Ch;
    TrackSection[] PathI, PathII;

    // ---- светофоры ----
    public RailSignal N, ND, ChD, Ch, S1, S3, S5, S7, S9, S10, S8, S6, S4, S2;
    public RailSignal Z1a, Z2a, Z3a, Z4a, Z1b, Z2b, Z3b, Z4b, ChZ1, ChZ2;

    // ---- аварии и УКСПС (галочки в колонке «Имитация») ----
    public bool Overpass1Accident, Overpass2Accident, BridgeAccident, Uksps1, Uksps2;

    public PeregonLayout(Interlocking il) : base(il)
    {
        View.Title = "Перегон Чемолган — Аксенгир";
        View.Caption = "Перегон Чемолган — Аксенгир";

        BuildSections();
        BuildSignals();
        BuildGeometry();
        // [ДОБАВЛЕНО 22.12.2026] соседи: слева — Чемолган, справа — Аксенгер; направление путей общее с ними
        AddLine("Путь I (нечётный)", Dir.Left, 60, 700, YII + 140, PathI);
        AddLine("Путь II (чётный)", Dir.Right, 60, 700, YII + 190, PathII);
        Join(Dir.Left, "chemolgan", "Чемолган", ("I", I_N1, 20, YI), ("II", II_ND10, 20, YII));
        Join(Dir.Right, "aksenger", "Аксенгер", ("I", I_9ChD, 2270, YI), ("II", II_2Ch, 2270, YII));
        Neighbors.TrainNumbers = 800;

        View.SpawnButtons.Add(("Чемолган → по пути II", () => Spawn(II_ND10, Dir.Right)));
        View.SpawnButtons.Add(("Аксенгир → по пути I", () => Spawn(I_9ChD, Dir.Left)));
        View.SpawnButtons.Add(("Чемолган → по неправ. I", () => Spawn(I_N1, Dir.Right)));
        View.SpawnButtons.Add(("Аксенгир → по неправ. II", () => Spawn(II_2Ch, Dir.Left)));

        Toggle("Авария на путепроводе ПК 40276 (З1–З4)", () => Overpass1Accident, v => Overpass1Accident = v);
        Toggle("Авария на путепроводе ПК 40342 (З1–З4)", () => Overpass2Accident, v => Overpass2Accident = v);
        Toggle("Авария на мосту (ЧЗ1, ЧЗ2)", () => BridgeAccident, v => BridgeAccident = v);
        Toggle("Сработало ЧУКСПС1 (путь I)", () => Uksps1, v => Uksps1 = v);
        Toggle("Сработало ЧУКСПС2 (путь II)", () => Uksps2, v => Uksps2 = v);

        foreach (var s in PathI.Concat(PathII)) View.TrainPlaces.Add((s.Label, s));
    }

    void Toggle(string text, Func<bool> get, Action<bool> set) =>
        View.Toggles.Add((text, get, v => { set(v); IL.Say(text + (v ? ": ВКЛ" : ": снято"), v ? LogKind.Refuse : LogKind.Aux); UpdateSignals(); }));

    void Spawn(TrackSection at, Dir d)
    {
        if (at.Occupied) { IL.Say($"Поезд не может выйти: участок {at.Label} занят", LogKind.Refuse); return; }
        Trains?.Spawn(at, d);
    }

    // =================================================================
    //  УЧАСТКИ И СВЕТОФОРЫ
    // =================================================================
    TrackSection S(string label, string title)
    {
        var s = IL.AddSection(label, title, label);
        View.Sections.Add(s);
        return s;
    }

    void BuildSections()
    {
        I_N1 = S("Н–1", "Путь I: блок-участок от проходного 1 до входного Н Чемолгана (путепровод ПК 40276+90, мост)");
        I_13 = S("1–3", "Путь I: блок-участок между проходными 3 и 1");
        I_35 = S("3–5", "Путь I: блок-участок между проходными 5 и 3");
        I_57 = S("5–7", "Путь I: блок-участок между проходными 7 и 5 (УКСПС ПК 40310+61)");
        I_79 = S("7–9", "Путь I: блок-участок между проходными 9 и 7 (мост ПК 40336, путепровод ПК 40342+32)");
        I_9ChD = S("9–ЧД", "Путь I: от входного ЧД Аксенгира до проходного 9");
        II_ND10 = S("НД–10", "Путь II: от входного НД Чемолгана до проходного 10 (путепровод ПК 40276+90, мост)");
        II_108 = S("10–8", "Путь II: блок-участок между проходными 10 и 8");
        II_86 = S("8–6", "Путь II: блок-участок между проходными 8 и 6");
        II_64 = S("6–4", "Путь II: блок-участок между проходными 6 и 4 (УКСПС ПК 40310+61)");
        II_42 = S("4–2", "Путь II: блок-участок между проходными 4 и 2 (мост ПК 40336)");
        II_2Ch = S("2–Ч", "Путь II: блок-участок от проходного 2 до входного Ч Аксенгира (путепровод ПК 40342+32)");
        PathI = new[] { I_N1, I_13, I_35, I_57, I_79, I_9ChD };
        PathII = new[] { II_ND10, II_108, II_86, II_64, II_42, II_2Ch };
    }

    static readonly string[] L_BLOCK = { "yellow", "green", "red" };
    static readonly string[] L_ENTRY = { "yellow", "green", "red", "yellow1", "white" };

    RailSignal Sig(string id, string label, string title, SignalKind kind, Dir dir, string[] lamps) =>
        IL.AddSignal(new RailSignal { Id = id, Label = label, Title = title, Kind = kind, Dir = dir, Lamps = lamps });

    RailSignal Auto(string id, string title, Dir dir, TrackSection protects, RailSignal next)
    {
        var s = Sig(id, id, title, SignalKind.Automatic, dir, L_BLOCK);
        s.Protects = protects;
        s.Next = next;
        return s;
    }

    RailSignal Barrier(string id, string label, string title, Dir dir)
    {
        var s = Sig(id, label, title, SignalKind.Automatic, dir, new[] { "red" });
        s.Remote = Aspect.Dark;
        return s;
    }

    void BuildSignals()
    {
        // входные соседних станций (на нашем пульте только показываются; открывают соседи — «Соседи принимают автоматически»)
        N = Sig("Н", "Н", "Входной Н станции Чемолган (путь I, ПК 40271+08)", SignalKind.Neighbor, Dir.Left, L_ENTRY);
        ND = Sig("НД", "НД", "Входной НД станции Чемолган по неправильному пути II (ПК 40271+08)", SignalKind.Neighbor, Dir.Left, L_ENTRY);
        ChD = Sig("ЧД", "ЧД", "Входной ЧД станции Аксенгир по неправильному пути I (ПК 40353+66)", SignalKind.Neighbor, Dir.Right, L_ENTRY);
        Ch = Sig("Ч", "Ч", "Входной Ч станции Аксенгир (путь II, ПК 40353+66)", SignalKind.Neighbor, Dir.Right, L_ENTRY);

        // путь I, нечётные ←
        S1 = Auto("1", "Проходной 1 пути I (ПК 40281+54), предвходной к Н Чемолгана", Dir.Left, I_N1, N);
        S3 = Auto("3", "Проходной 3 пути I (ПК 40296+50)", Dir.Left, I_13, S1);
        S5 = Auto("5", "Проходной 5 пути I (ПК 40310+56)", Dir.Left, I_35, S3);
        S7 = Auto("7", "Проходной 7 пути I (ПК 40328+66)", Dir.Left, I_57, S5);
        S9 = Auto("9", "Проходной 9 пути I (ПК 40344+30)", Dir.Left, I_79, S7);
        // путь II, чётные →
        S2 = Auto("2", "Проходной 2 пути II (ПК 40342+00), предвходной к Ч Аксенгира", Dir.Right, II_2Ch, Ch);
        S4 = Auto("4", "Проходной 4 пути II (ПК 40327+00)", Dir.Right, II_42, S2);
        S6 = Auto("6", "Проходной 6 пути II (ПК 40310+56)", Dir.Right, II_64, S4);
        S8 = Auto("8", "Проходной 8 пути II (ПК 40296+50)", Dir.Right, II_86, S6);
        S10 = Auto("10", "Проходной 10 пути II (ПК 40281+54)", Dir.Right, II_108, S8);

        // заградительные: обычно погашены, при аварии — красные (Remote выставляет UpdateSignals)
        Z4a = Barrier("З4-ПП1", "З4", "Заградительный З4 путепровода ПК 40276+90 (путь I, к Аксенгиру)", Dir.Right);
        Z2a = Barrier("З2-ПП1", "З2", "Заградительный З2 путепровода ПК 40276+90 (путь II, к Аксенгиру)", Dir.Right);
        Z3a = Barrier("З3-ПП1", "З3", "Заградительный З3 путепровода ПК 40276+90 (путь I, к Чемолгану)", Dir.Left);
        Z1a = Barrier("З1-ПП1", "З1", "Заградительный З1 путепровода ПК 40276+90 (путь II, к Чемолгану)", Dir.Left);
        ChZ1 = Barrier("ЧЗ1", "ЧЗ1", "Заградительный ЧЗ1 металлического моста (путь I, к Аксенгиру)", Dir.Right);
        ChZ2 = Barrier("ЧЗ2", "ЧЗ2", "Заградительный ЧЗ2 металлического моста (путь II, к Аксенгиру)", Dir.Right);
        Z4b = Barrier("З4-ПП2", "З4", "Заградительный З4 путепровода ПК 40342+32 (путь I, к Аксенгиру)", Dir.Right);
        Z2b = Barrier("З2-ПП2", "З2", "Заградительный З2 путепровода ПК 40342+32 (путь II, к Аксенгиру)", Dir.Right);
        Z3b = Barrier("З3-ПП2", "З3", "Заградительный З3 путепровода ПК 40342+32 (путь I, к Чемолгану)", Dir.Left);
        Z1b = Barrier("З1-ПП2", "З1", "Заградительный З1 путепровода ПК 40342+32 (путь II, к Чемолгану)", Dir.Left);

        foreach (var s in new[] { S1, S3, S5, S7, S9, S2, S4, S6, S8, S10 }) s.Approach = null;
    }

    public override void Tick() => UpdateSignals();

    /// <summary>Заградительные и УКСПС — каждый такт (ModelHost) и при смене галочки.</summary>
    public void UpdateSignals()
    {
        bool changed = false;
        void Set(RailSignal s, Aspect? a) { if (s.Remote != a) { s.Remote = a; changed = true; } }
        foreach (var z in new[] { Z1a, Z2a, Z3a, Z4a }) Set(z, Overpass1Accident ? Aspect.Red : Aspect.Dark);
        foreach (var z in new[] { Z1b, Z2b, Z3b, Z4b }) Set(z, Overpass2Accident ? Aspect.Red : Aspect.Dark);
        foreach (var z in new[] { ChZ1, ChZ2 }) Set(z, BridgeAccident ? Aspect.Red : Aspect.Dark);
        // УКСПС: следующий по ходу проходной (путь I ← — светофор 5, путь II → — светофор 4) закрыт
        Set(S5, Uksps1 ? Aspect.Red : null);
        Set(S4, Uksps2 ? Aspect.Red : null);
        if (changed) IL.NotifyChanged();
    }

    // =================================================================
    //  ДВИЖЕНИЕ ПОЕЗДОВ
    // =================================================================
    /// <summary>Заградительные на входе в участок (по ходу d): горящий красным останавливает поезд перед участком.</summary>
    RailSignal[] BarriersInto(TrackSection s, Dir d) =>
        d == Dir.Right
            ? (s == I_79 ? new[] { ChZ1, Z4b } : s == II_42 ? new[] { ChZ2 } : s == II_2Ch ? new[] { Z2b } : Array.Empty<RailSignal>())
            : (s == I_N1 ? new[] { Z3a } : s == I_79 ? new[] { Z3b } : s == II_ND10 ? new[] { Z1a } : Array.Empty<RailSignal>());

    /// <summary>Заградительные внутри участка, перед которыми нет границы (участок у края схемы): поезд встаёт на выходе из него.</summary>
    RailSignal[] BarriersOutOf(TrackSection s, Dir d) =>
        d == Dir.Right
            ? (s == I_N1 ? new[] { Z4a } : s == II_ND10 ? new[] { Z2a } : Array.Empty<RailSignal>())
            : (s == II_2Ch ? new[] { Z1b } : Array.Empty<RailSignal>());

    public override TrackStep Next(TrackSection s, Dir d)
    {
        var path = Array.IndexOf(PathI, s) >= 0 ? PathI : PathII;
        int i = Array.IndexOf(path, s);
        if (i < 0) return null;
        bool trackI = path == PathI;
        int j = d == Dir.Right ? i + 1 : i - 1;
        var closedOut = BarriersOutOf(s, d).FirstOrDefault(z => z.Remote == Aspect.Red);

        if (j < 0 || j >= path.Length)
        {
            // уход на станцию: слева — Чемолган (Н / НД), справа — Аксенгир (ЧД / Ч)
            var entry = d == Dir.Left ? (trackI ? N : ND) : (trackI ? ChD : Ch);
            return new TrackStep { Exit = true, Dir = d, Signal = closedOut ?? entry,
                                   ExitName = d == Dir.Left ? "ст. Чемолган" : "ст. Аксенгир" };
        }
        var to = path[j];
        // проходной своего направления (путь I — нечётные ←, путь II — чётные →); по неправильному пути — по АЛС, без проходных
        RailSignal sig = null;
        if (trackI && d == Dir.Left) sig = new[] { S1, S3, S5, S7, S9 }[j];
        if (!trackI && d == Dir.Right) sig = new[] { S10, S8, S6, S4, S2 }[i];
        var closedIn = BarriersInto(to, d).FirstOrDefault(z => z.Remote == Aspect.Red);
        return new TrackStep { Section = to, Dir = d, Signal = closedOut ?? closedIn ?? sig };
    }

    // =================================================================
    //  ГЕОМЕТРИЯ: X по пикету чертежа
    // =================================================================
    /// <summary>X по пикету: опорные точки (пикет в метрах → X схемы), между ними — линейно. Длинные пустые блок-участки
    /// сжаты, а места, где рядом стоят путепровод, мост и заградительные, — растянуты, чтобы не налезали друг на друга.</summary>
    static readonly (float m, float x)[] Anchors =
    {
        (4027000, 40), (4027108, 120), (4027169, 160), (4027655, 300), (4027690, 360), (4027730, 420), (4027780, 480),
        (4028154, 620), (4029650, 860), (4031056, 1100), (4031061, 1140), (4032700, 1340), (4032866, 1400), (4033553, 1540),
        (4033605, 1620), (4034170, 1720), (4034200, 1770), (4034232, 1830), (4034262, 1890), (4034430, 1980), (4035366, 2160),
        (4035500, 2260),
    };
    static float X(float pk, float plus)
    {
        float m = pk * 100 + plus;
        for (int i = 1; i < Anchors.Length; i++)
            if (m <= Anchors[i].m)
            {
                var (m0, x0) = Anchors[i - 1]; var (m1, x1) = Anchors[i];
                return x0 + (x1 - x0) * (m - m0) / (m1 - m0);
            }
        return Anchors[^1].x;
    }
    const float YI = 250, YII = 370;

    void BuildGeometry()
    {
        var g = G;
        g.DesignW = 2280;
        g.DesignH = 620;
        float xN = X(40271, 8), x1 = X(40281, 54), x3 = X(40296, 50), x5 = X(40310, 56), x7 = X(40328, 66), x9 = X(40344, 30), xChD = X(40353, 66);
        float x10 = x1, x8 = x3, x6 = x5, x4 = X(40327, 0), x2 = X(40342, 0), xCh = xChD;

        g.Piece("I1", I_N1.Id, (20, YI), (x1, YI));
        g.Piece("I3", I_13.Id, (x1, YI), (x3, YI));
        g.Piece("I5", I_35.Id, (x3, YI), (x5, YI));
        g.Piece("I7", I_57.Id, (x5, YI), (x7, YI));
        g.Piece("I9", I_79.Id, (x7, YI), (x9, YI));
        g.Piece("IC", I_9ChD.Id, (x9, YI), (2270, YI));
        g.Piece("II10", II_ND10.Id, (20, YII), (x10, YII));
        g.Piece("II8", II_108.Id, (x10, YII), (x8, YII));
        g.Piece("II6", II_86.Id, (x8, YII), (x6, YII));
        g.Piece("II4", II_64.Id, (x6, YII), (x4, YII));
        g.Piece("II2", II_42.Id, (x4, YII), (x2, YII));
        g.Piece("IIC", II_2Ch.Id, (x2, YII), (2270, YII));
        foreach (var x in new[] { xN, x1, x3, x5, x7, x9, xChD }) g.Joint(x, YI);
        foreach (var x in new[] { xN, x10, x8, x6, x4, x2, xCh }) g.Joint(x, YII);

        // светофоры: нечётные ← над путём, чётные → под путём
        g.Sig(N, xN, YI, true, " (Чемолган)"); g.Sig(ND, xN, YII, true, " (Чемолган)");
        g.Sig(ChD, xChD, YI, false, " (Аксенгир)"); g.Sig(Ch, xCh, YII, false, " (Аксенгир)");
        foreach (var (s, x) in new[] { (S1, x1), (S3, x3), (S5, x5), (S7, x7), (S9, x9) }) g.Sig(s, x, YI, true);
        foreach (var (s, x) in new[] { (S10, x10), (S8, x8), (S6, x6), (S4, x4), (S2, x2) }) g.Sig(s, x, YII, false);

        // путепровод 1 (ПК 40276+90) с заградительными, металлический мост рядом
        float xP1 = X(40276, 90);
        Overpass(xP1);
        g.Sig(Z4a, X(40276, 55), YI, false); g.Sig(Z2a, X(40276, 55), YII, false);
        g.Sig(Z3a, X(40277, 80), YI, true); g.Sig(Z1a, X(40277, 80), YII, true);
        Bridge(X(40277, 30), 40, "Мет. мост");
        // мост 2 (ПК 40336) с ЧЗ1, ЧЗ2
        float xB2 = X(40336, 5);
        Bridge(xB2, 60, "Мет. мост L = 45 м / 63 м");
        g.Sig(ChZ1, X(40335, 53), YI, false); g.Sig(ChZ2, X(40335, 53), YII, false);
        // путепровод 2 (ПК 40342+32)
        float xP2 = X(40342, 32);
        Overpass(xP2);
        g.Sig(Z4b, X(40342, 0), YI, false); g.Sig(Z2b, X(40341, 70), YII, false);
        g.Sig(Z3b, X(40342, 62), YI, true); g.Sig(Z1b, X(40342, 62), YII, true);

        // УКСПС ПК 40310+61
        float xU = X(40310, 61);
        g.Decor.Add(new[] { new PointF(xU, YI - 16), new PointF(xU, YI + 16) });
        g.Decor.Add(new[] { new PointF(xU, YII - 16), new PointF(xU, YII + 16) });
        g.Text("ЧУКСПС1", xU + 6, YI + 18, 8.5f, true);
        g.Text("ЧУКСПС2", xU + 6, YII - 32, 8.5f, true);

        // пешеходный переход ПК 40271+69 (пунктир)
        float xPed = X(40271, 69);
        for (float y = YI - 50; y < YII + 50; y += 14)          // пунктир: две линии отрезками
            foreach (var dx in new[] { 0f, 10f })
                g.Decor.Add(new[] { new PointF(xPed + dx, y), new PointF(xPed + dx, y + 7) });
        g.Text("Пешеходный переход", xPed + 18, YI - 40, 8.5f);

        // оповестительные таблички (у проходных 1, 10, 9, 2)
        foreach (var (x, y) in new[] { (x1 - 40, YI - 26), (x10 - 40, YII + 30), (x9 + 30, YI - 26), (x2 - 40, YII + 30) })
            g.Text("▭ оповест.", x, y, 7.5f);

        // надписи
        g.Text("← Ст. Чемолган (Шу)", 20, YI - 120, 11f, true, true);
        g.Text("Ст. Аксенгир (Алматы) →", 2020, YI - 120, 11f, true, true);
        g.Text("Путь I", 20, YI - 22, 9f, true);
        g.Text("Путь II", 20, YII + 8, 9f, true);
        g.Text("Двухпутная кодовая электронная блокировка КЭБ-1, движение по неправильному пути по сигналам АЛС", 1140, YII + 110, 9f,
               align: StringAlignment.Center);
        g.Text("Переезд ПК 40272+12 демонтирован — путепровод ПК 40276+90", X(40272, 12), YII + 80, 8f);
        g.Boundaries.Add(new PointF(xN, YI - 92));
        g.Boundaries.Add(new PointF(xChD, YI - 92));

        foreach (var s in PathI) g.SectionLabels[s.Id] = new PointF(LabelX(s), YI - 16);
        foreach (var s in PathII) g.SectionLabels[s.Id] = new PointF(LabelX(s), YII + 16);
    }

    float LabelX(TrackSection s)
    {
        var p = G.Pieces.First(x => x.SectionId == s.Id);
        return (p.Pts[0].X + p.Pts[^1].X) / 2;
    }

    void Overpass(float x)
    {
        // автодорожный путепровод: две наклонные линии через оба пути
        G.Decor.Add(new[] { new PointF(x - 30, YI - 70), new PointF(x + 30, YII + 70) });
        G.Decor.Add(new[] { new PointF(x - 10, YI - 70), new PointF(x + 50, YII + 70) });
        G.Text("Путепровод", x - 40, YI - 92, 8.5f, true);
    }

    void Bridge(float x, float w, string text)
    {
        foreach (var y in new[] { YI, YII })
        {
            G.Decor.Add(new[] { new PointF(x - w / 2, y - 9), new PointF(x + w / 2, y - 9) });
            G.Decor.Add(new[] { new PointF(x - w / 2, y + 9), new PointF(x + w / 2, y + 9) });
        }
        G.Text(text, x - w / 2, YI + 26, 8f);
    }
}
