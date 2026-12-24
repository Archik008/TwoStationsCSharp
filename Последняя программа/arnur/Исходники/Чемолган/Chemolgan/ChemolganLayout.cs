using StationApp.Core;
using StationApp.Model;
using StationApp.Ui;

namespace StationApp.Chemolgan;

// =====================================================================
//  СХЕМА СТАНЦИИ ЧЕМОЛГАН  [ДОБАВЛЕНО 14.12.2026]
//  По «Схематическому плану с осигнализованием, ст. Чемолган» (15-2021-СЦБ-1, обновление 2023):
//  35 стрелок ЭЦ (кроме 27СС — по решению заказчика не рисуем), 46 светофоров, двухпутные перегоны КЭБ-1.
//
//  Слева — перегон на Жингильды (Арысь): путь I — отправление (проходной 23), путь II — приём (проходной 2, входной Ч);
//          ЧД — входной по неправильному пути I.
//  Справа — перегон на Аксенгер (Алматы): путь I — приём (проходной 1, входной Н), путь II — отправление (проходной 10);
//          НД — входной по неправильному пути II. На перегоне справа — путепровод ПК 40276+90 с заградительными З1–З4
//          (охраняемый переезд ПК 40272+12 демонтирован — по путевому плану перегона Чемолган — Аксенгир, 2020).
//  Пути приёма: IП, IIП (главные), 3П, 4П, 6П, 7П; тупики 8Т, 12Т, путь 9; подъездные: П/п «Калиев», База, ХПП,
//  ТОО «Гомерти и В», Нефтебаза, подъездные пути (веер) и тупики за М20, М36, стрелкой 54, М8, М42, 11.
//
//  КООРДИНАТЫ взяты прямо с чертежа: Q(t, x, ty) — плитка t (0–5, по 2100 точек чертежа 17500×2474), x и y в плитке
//  (y ряда: путь I — 573, путь II — 688, 4П — 803, 6П — 918, 3П — 457, 7П — 343, путь 9 — 227). Так любую точку
//  легко сверить с чертежом.
//
//  ТОПОЛОГИЯ: у каждого участка — список «проходов» слева направо (откуда → куда, какие стрелки как должны стоять).
//  По ним и едут виртуальные поезда (Next), и строятся все маршруты (BuildRoutes — перебор проходов от светофора).
// =====================================================================

public class ChemolganLayout : HandLayout
{
    /// <summary>Авария на путепроводе: заградительные З1–З4 горят красным (галочка в колонке «Имитация»).</summary>
    public bool BarrierOn;

    public int TrainRoutes, ShuntRoutes;

    // ---------------- участки ----------------
    public TrackSection PerIL, IChGP, ChDP, PerIIL, IIChGP, ChP;                 // перегон слева
    public TrackSection NP, INGP, PerIR, NDP, IINGP, PerIIR;                      // перегон справа
    public TrackSection M46P, SP54, T54, M42T, SP56, P46_56, Kaliev, SP46, SP2, SP14_16, SP36, M36P, Baza, HPP, TOO, M20T;
    public TrackSection SP4_10, SP8_12, SP22, SP20_28, SP32_52, P1, P2, P3, P7, P9, SP11_19, T11, SP9, SP1_7, SP3_5, SP13;
    public TrackSection M8T, SP6, P6_26, SP26_30, SP42, P4, P6, SP25, Neft, SP23, SP15, T8, Podezd, SP24, T12;

    // ---------------- стрелки ----------------
    public RailSwitch W54_56, W46, W2_4, W14, W36, W18, W16, W10_12, W6_8, W20_22, W28_30, W24_26, W32, W52, W42;
    public RailSwitch W19, W17, W9_11, W5_7, W1_3, W13_15, W23, W25;

    // ---------------- светофоры ----------------
    public RailSignal S23, S2, ChD, Ch, N, ND, S1, S10, H1, H2, H3, H4, H6, H7, Ch1, Ch2, Ch3, Ch4, Ch6, Ch7, PN1;
    public RailSignal Z1, Z2, Z3, Z4;
    readonly Dictionary<string, RailSignal> M = new();

    public ChemolganLayout(Interlocking il) : base(il)
    {
        View.Title = "Станция Чемолган";
        View.Caption = "Ст. Чемолган";

        BuildSections();
        BuildSwitches();
        BuildSignals();
        BuildTopology();

        // [ИЗМЕНЕНО 14.12.2026] переезда больше нет: по путевому плану перегона Чемолган — Аксенгир (2020) охраняемый
        // переезд ПК 40272+12 демонтирован, построен путепровод ПК 40276+90 — его ограждают заградительные З1–З4
        BuildRoutes();

        BuildGeometry();
        // [ДОБАВЛЕНО 22.12.2026] соседи: слева — Жингильды, справа — схема перегона Чемолган — Аксенгир
        float y = Y(RII) + 90;
        AddLine("Жингильды, путь I", Dir.Left, X(0, 400), X(0, 1360), y, IChGP, PerIL);
        AddLine("Жингильды, путь II", Dir.Right, X(0, 400), X(0, 1360), y + 50, IIChGP, PerIIL);
        AddLine("Аксенгер, путь I", Dir.Left, X(5, 300), X(5, 2000), y, INGP, PerIR);
        AddLine("Аксенгер, путь II", Dir.Right, X(5, 300), X(5, 2000), y + 50, IINGP, PerIIR);
        Join(Dir.Left, "zhingildy", "Жингильды", ("I", PerIL, X(0, 345), Y(RI)), ("II", PerIIL, X(0, 345), Y(RII)));
        Join(Dir.Right, "chemolgan-aksengir", "Перегон Чемолган — Аксенгир", ("I", PerIR, X(5, 2040), Y(RI)), ("II", PerIIR, X(5, 2040), Y(RII)));
        Neighbors.TrainNumbers = 700;
        foreach (var r in View.Routes) r.Pieces = RoutePainter.Compute(G, r);

        foreach (var s in new[] { ChD, Ch, N, ND, H1, Ch2 }) View.InviteSignals.Add(s);   // по чертежу: с пригласительными

        View.SpawnButtons.Add(("Жингильды → Ч (путь II)", () => Spawn(PerIIL, Dir.Right)));
        View.SpawnButtons.Add(("Жингильды → ЧД (неправ. I)", () => Spawn(PerIL, Dir.Right)));
        View.SpawnButtons.Add(("Аксенгер → Н (путь I)", () => Spawn(PerIR, Dir.Left)));
        View.SpawnButtons.Add(("Аксенгер → НД (неправ. II)", () => Spawn(PerIIR, Dir.Left)));
        View.Toggles.Add(("Авария на путепроводе (З1–З4 красные)", () => BarrierOn, v =>
        {
            BarrierOn = v;
            IL.Say(v ? "Путепровод ПК 40276+90: авария — заградительные З1–З4 горят красным" : "Путепровод: авария снята", v ? LogKind.Refuse : LogKind.Aux);
        }));

        foreach (var (n, s) in new[] { ("Путь IП", P1), ("Путь IIП", P2), ("Путь 3П", P3), ("Путь 4П", P4), ("Путь 6П", P6),
                                       ("Путь 7П", P7), ("Путь 9", P9), ("Тупик 8Т", T8), ("Тупик 12Т", T12), ("Путь 46/56П", P46_56),
                                       ("Путь 6/26П", P6_26), ("Нефтебаза", Neft), ("П/п «Калиев»", Kaliev), ("Подъездные пути", Podezd) })
            View.TrainPlaces.Add((n, s));
    }

    void Spawn(TrackSection at, Dir d)
    {
        if (at.Occupied) { IL.Say($"Поезд не может выйти: участок {at.Label} занят", LogKind.Refuse); return; }
        Trains?.Spawn(at, d);
    }

    /// <summary>Пути необщего пользования (подъездные) — для маневровой работы (Core/Shunting.cs).</summary>
    public override void Started()
    {
        Shunting.AddPnp("Нефтебаза", Neft);
        Shunting.AddPnp("ХПП", HPP);
        Shunting.AddPnp("База", Baza);
        Shunting.AddPnp("П/п «Калиев»", Kaliev);
    }

    /// <summary>Заградительные светофоры путепровода: красные при аварии, иначе погашены (зовёт ModelHost каждый такт).</summary>
    public override void Tick()
    {
        var a = BarrierOn ? Aspect.Red : Aspect.Dark;
        foreach (var z in new[] { Z1, Z2, Z3, Z4 })
            if (z.Remote != a) { z.Remote = a; IL.NotifyChanged(); }
    }

    // =================================================================
    //  УЧАСТКИ
    // =================================================================
    TrackSection S(string label, string title)
    {
        var s = IL.AddSection(label, title, label);
        View.Sections.Add(s);
        return s;
    }

    void BuildSections()
    {
        // перегон на Жингильды (слева)
        PerIL = S("I-Жинг", "Перегон на Жингильды, путь I (за проходным 23)");
        IChGP = S("IЧГП", "Путь I перегона между проходным 23 и входным ЧД (участок удаления по пути I)");
        ChDP = S("ЧДП", "Участок между входным ЧД и маневровым М4 (путь I)");
        PerIIL = S("II-Жинг", "Перегон на Жингильды, путь II (до проходного 2)");
        IIChGP = S("IIЧГП", "Путь II перегона между проходным 2 и входным Ч (участок приближения к Ч)");
        ChP = S("ЧП", "Участок между входным Ч и маневровым М2 (путь II)");
        // перегон на Аксенгер (справа)
        NP = S("НП", "Участок между маневровым М3 и входным Н (путь I)");
        INGP = S("IНГП", "Путь I перегона между входным Н и проходным 1 (участок приближения к Н), над ним путепровод");
        PerIR = S("I-Акс", "Перегон на Аксенгер, путь I (за проходным 1)");
        NDP = S("НДП", "Участок между маневровым М1 и входным НД (путь II)");
        IINGP = S("IIНГП", "Путь II перегона между входным НД и проходным 10 (участок удаления по пути II), над ним путепровод");
        PerIIR = S("II-Акс", "Перегон на Аксенгер, путь II (за проходным 10)");

        // нечётная (левая) горловина — верх
        M46P = S("М46П", "Подъездной путь за маневровым М46 (немаршрутизированные маневры по минусу стрелок 54/56)");
        SP54 = S("54СП", "Стрелочный участок стрелки 54");
        T54 = S("54Т", "Тупик за стрелкой 54");
        M42T = S("М42Т", "Тупик за маневровым М42");
        SP56 = S("56СП", "Стрелочный участок стрелки 56");
        P46_56 = S("46/56П", "Путь между стрелками 46 и 56");
        Kaliev = S("П/п «Калиев»", "Подъездной путь «Калиев» (за маневровым М40)");
        SP46 = S("46СП", "Стрелочный участок стрелки 46");
        SP2 = S("2СП", "Стрелочный участок стрелки 2 (съезд 2/4)");
        SP14_16 = S("14-16СП", "Стрелочный участок стрелок 14, 18, 16");
        SP36 = S("36СП", "Стрелочный участок стрелки 36");
        M36P = S("М36П", "Подъездной путь за маневровым М36");
        Baza = S("База", "Подъездной путь «База» (за маневровым М14)");
        HPP = S("ХПП", "Подъездной путь ХПП (за маневровым М18)");
        TOO = S("ТОО", "Подъездной путь ТОО «Гомерти и В» (за маневровым М16)");
        M20T = S("М20Т", "Тупик за маневровым М20");
        // левая горловина — главные пути
        SP4_10 = S("4-10СП", "Стрелочный участок стрелок 4 и 10 (путь I)");
        SP22 = S("22СП", "Стрелочный участок стрелки 22 (путь I)");
        SP32_52 = S("32-52СП", "Стрелочный участок стрелок 32 и 52 (путь I)");
        SP8_12 = S("8-12СП", "Стрелочный участок стрелок 8 и 12 (путь II)");
        SP20_28 = S("20-28СП", "Стрелочный участок стрелок 20 и 28 (путь II)");
        M8T = S("М8Т", "Тупик за маневровым М8");
        SP6 = S("6СП", "Стрелочный участок стрелки 6 (съезд 6/8)");
        P6_26 = S("6/26П", "Путь между стрелками 6 и 26");
        SP26_30 = S("26-30СП", "Стрелочный участок стрелок 26 и 30");
        SP42 = S("42СП", "Стрелочный участок стрелки 42");
        Podezd = S("Подъездные", "Подъездные пути (веер, за маневровым М24)");
        SP24 = S("24СП", "Стрелочный участок стрелки 24 (съезд 24/26)");
        T12 = S("12Т", "Тупик 12Т (немаршрутизированные маневры по сигналам М24 и М26)");

        // пути станции
        P1 = S("IП", "Главный путь IП (приём и отправление обоих направлений)");
        P2 = S("IIП", "Главный путь IIП (приём и отправление обоих направлений)");
        P3 = S("3П", "Приёмо-отправочный путь 3П");
        P4 = S("4П", "Приёмо-отправочный путь 4П");
        P6 = S("6П", "Приёмо-отправочный путь 6П");
        P7 = S("7П", "Приёмо-отправочный путь 7П");
        P9 = S("Путь 9", "Путь 9 (тупиковый слева, маневровый М9)");

        // чётная (правая) горловина
        SP11_19 = S("11-19СП", "Стрелочный участок стрелок 19, 17, 11");
        T11 = S("11Т", "Тупик за стрелкой 11");
        SP9 = S("9СП", "Стрелочный участок стрелки 9 (путь I)");
        SP1_7 = S("1-7СП", "Стрелочный участок стрелок 7 и 1 (путь I)");
        SP13 = S("13СП", "Стрелочный участок стрелки 13 (путь II)");
        SP3_5 = S("3-5СП", "Стрелочный участок стрелок 5 и 3 (путь II)");
        SP25 = S("25СП", "Стрелочный участок стрелки 25");
        Neft = S("Нефтебаза", "Подъездной путь Нефтебазы (за маневровым М15)");
        SP23 = S("23СП", "Стрелочный участок стрелки 23");
        SP15 = S("15СП", "Стрелочный участок стрелки 15 (съезд 13/15)");
        T8 = S("8Т", "Тупик 8Т (за маневровым М11)");
    }

    // =================================================================
    //  СТРЕЛКИ (спаренные по чертежу: 1/3, 5/7, 9/11, 13/15, 2/4, 6/8, 10/12, 20/22, 24/26, 28/30, 54/56)
    // =================================================================
    RailSwitch Sw(string label, string title, params TrackSection[] secs)
    {
        var sw = IL.AddSwitchL(label, label, title, secs);
        View.Switches.Add(sw);
        return sw;
    }

    void BuildSwitches()
    {
        W54_56 = Sw("54/56", "Съезд 54/56: тупик 54Т (+) / путь 46/56П (−)", SP54, SP56);
        W46 = Sw("46", "Стрелка 46: путь 46/56П (+) / П/п «Калиев» (−)", SP46);
        W2_4 = Sw("2/4", "Съезд 2/4 между путём 46/56П и путём I", SP2, SP4_10);
        W14 = Sw("14", "Стрелка 14: к стрелкам 18, 16 (+) / к стрелке 36 (−)", SP14_16);
        W36 = Sw("36", "Стрелка 36: База (+) / М36 (−)", SP36);
        W18 = Sw("18", "Стрелка 18: к стрелке 16 (+) / ХПП (−)", SP14_16);
        W16 = Sw("16", "Стрелка 16: тупик за М20 (+) / ТОО «Гомерти и В» (−)", SP14_16);
        W10_12 = Sw("10/12", "Съезд 10/12 между путями I и II", SP4_10, SP8_12);
        W6_8 = Sw("6/8", "Съезд 6/8 между путём 6/26П и путём II", SP6, SP8_12);
        W20_22 = Sw("20/22", "Съезд 20/22 между путями II и I", SP20_28, SP22);
        W28_30 = Sw("28/30", "Съезд 28/30 между путём II и путями 4П, 6П", SP20_28, SP26_30);
        W24_26 = Sw("24/26", "Съезд 24/26 между подъездными путями и путём 6/26П", SP24, SP26_30);
        W32 = Sw("32", "Стрелка 32: путь I (+) / путь 7П (−)", SP32_52);
        W52 = Sw("52", "Стрелка 52: путь IП (+) / путь 3П (−)", SP32_52);
        W42 = Sw("42", "Стрелка 42: путь 4П (+) / путь 6П (−)", SP42);
        W19 = Sw("19", "Стрелка 19: путь 7П (+) / путь 9 (−)", SP11_19);
        W17 = Sw("17", "Стрелка 17: путь 3П (+) / пути 7П, 9 (−)", SP11_19);
        W9_11 = Sw("9/11", "Съезд 9/11 между путями 3П и I", SP9, SP11_19);
        W5_7 = Sw("5/7", "Съезд 5/7 между путями I и II", SP1_7, SP3_5);
        W1_3 = Sw("1/3", "Съезд 1/3 между путями II и I", SP1_7, SP3_5);
        W13_15 = Sw("13/15", "Съезд 13/15 между путями 4П и II", SP13, SP15);
        W23 = Sw("23", "Стрелка 23: путь 4П (+) / путь 6П, Нефтебаза (−)", SP23);
        W25 = Sw("25", "Стрелка 25: путь 6П (+) / Нефтебаза (−)", SP25);
    }

    // =================================================================
    //  СВЕТОФОРЫ (нечётные ← над путём, чётные → под путём)
    // =================================================================
    static readonly string[] L_ENTRY = { "yellow", "green", "red", "yellow1", "white" };
    static readonly string[] L_EXIT = { "yellow", "green", "red", "white" };
    static readonly string[] L_SHUNT = { "white", "blue" };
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

    void Shunt(string id, Dir dir, string where) =>
        M[id] = Sig(id, $"Маневровый {id} ({where})", SignalKind.Controlled, dir, L_SHUNT);

    void BuildSignals()
    {
        // входные
        ChD = Sig("ЧД", "Входной ЧД (с Жингильды по неправильному пути I)", SignalKind.Controlled, Dir.Right, L_ENTRY);
        Ch = Sig("Ч", "Входной Ч (с Жингильды по пути II)", SignalKind.Controlled, Dir.Right, L_ENTRY);
        N = Sig("Н", "Входной Н (с Аксенгер по пути I)", SignalKind.Controlled, Dir.Left, L_ENTRY);
        ND = Sig("НД", "Входной НД (с Аксенгер по неправильному пути II)", SignalKind.Controlled, Dir.Left, L_ENTRY);
        // проходные автоблокировки
        S23 = Auto("23", "Проходной 23 пути I на Жингильды (первый за станцией)", Dir.Left, PerIL, null);
        S2 = Auto("2", "Проходной 2 пути II от Жингильды (предвходной к Ч)", Dir.Right, IIChGP, Ch);
        S1 = Auto("1", "Проходной 1 пути I от Аксенгер (предвходной к Н)", Dir.Left, INGP, N);
        S10 = Auto("10", "Проходной 10 пути II на Аксенгер (первый за станцией)", Dir.Right, PerIIR, null);
        // выходные
        H1 = Sig("Н1", "Выходной Н1 с пути IП (на Жингильды)", SignalKind.Controlled, Dir.Left, L_ENTRY);
        H2 = Sig("Н2", "Выходной Н2 с пути IIП (на Жингильды)", SignalKind.Controlled, Dir.Left, L_EXIT);
        H3 = Sig("Н3", "Выходной Н3 с пути 3П (на Жингильды)", SignalKind.Controlled, Dir.Left, L_EXIT);
        H4 = Sig("Н4", "Выходной Н4 с пути 4П (на Жингильды)", SignalKind.Controlled, Dir.Left, L_EXIT);
        H6 = Sig("Н6", "Выходной Н6 с пути 6П (на Жингильды)", SignalKind.Controlled, Dir.Left, L_EXIT);
        H7 = Sig("Н7", "Выходной Н7 с пути 7П (на Жингильды)", SignalKind.Controlled, Dir.Left, L_EXIT);
        Ch1 = Sig("Ч1", "Выходной Ч1 с пути IП (на Аксенгер)", SignalKind.Controlled, Dir.Right, L_EXIT);
        Ch2 = Sig("Ч2", "Выходной Ч2 с пути IIП (на Аксенгер)", SignalKind.Controlled, Dir.Right, L_ENTRY);
        Ch3 = Sig("Ч3", "Выходной Ч3 с пути 3П (на Аксенгер)", SignalKind.Controlled, Dir.Right, L_EXIT);
        Ch4 = Sig("Ч4", "Выходной Ч4 с пути 4П (на Аксенгер)", SignalKind.Controlled, Dir.Right, L_EXIT);
        Ch6 = Sig("Ч6", "Выходной Ч6 с пути 6П (на Аксенгер)", SignalKind.Controlled, Dir.Right, L_EXIT);
        Ch7 = Sig("Ч7", "Выходной Ч7 с пути 7П (на Аксенгер)", SignalKind.Controlled, Dir.Right, L_EXIT);
        // повторительный ПН1: показывает то же, что Н1
        PN1 = Sig("ПН1", "Повторительный ПН1 выходного Н1 (на пути IП)", SignalKind.Controlled, Dir.Left, L_EXIT);
        PN1.RepeatOf = H1;

        // маневровые
        Shunt("М2", Dir.Right, "с ЧП на горловину"); Shunt("М4", Dir.Right, "с ЧДП на горловину");
        Shunt("М6", Dir.Right, "с пути 46/56П"); Shunt("М8", Dir.Right, "из тупика М8Т");
        Shunt("М10", Dir.Left, "с пути 6/26П в тупик М8Т"); Shunt("М12", Dir.Right, "с 8-12СП на 20-28СП");
        Shunt("М14", Dir.Left, "с подъездного «База»"); Shunt("М16", Dir.Left, "с подъездного ТОО");
        Shunt("М18", Dir.Left, "с подъездного ХПП"); Shunt("М20", Dir.Left, "из тупика за М20");
        Shunt("М22", Dir.Right, "с пути 6/26П"); Shunt("М24", Dir.Right, "с подъездных путей");
        Shunt("М26", Dir.Left, "из тупика 12Т"); Shunt("М28", Dir.Right, "на пути IП, 3П, 7П");
        Shunt("М30", Dir.Right, "на пути 4П, 6П"); Shunt("М36", Dir.Left, "с подъездного за М36");
        Shunt("М38", Dir.Right, "с 46СП на 2СП"); Shunt("М40", Dir.Right, "с П/п «Калиев»");
        Shunt("М42", Dir.Right, "из тупика М42Т"); Shunt("М44", Dir.Left, "с пути 46/56П");
        Shunt("М46", Dir.Right, "с подъездного М46П");
        Shunt("М1", Dir.Left, "с НДП на горловину"); Shunt("М3", Dir.Left, "с НП на горловину");
        Shunt("М5", Dir.Left, "с 3-5СП на 13СП"); Shunt("М7", Dir.Left, "с 1-7СП на 9СП");
        Shunt("М9", Dir.Right, "с пути 9"); Shunt("М11", Dir.Left, "из тупика 8Т");
        Shunt("М13", Dir.Left, "с 15СП на 23СП"); Shunt("М15", Dir.Right, "с Нефтебазы");

        // заградительные путепровода ПК 40276+90: обычно погашены, при аварии — красные (Remote выставляет UpdateBarrierSignals)
        Z1 = Sig("З1", "Заградительный З1 путепровода (путь II, к Чемолгану)", SignalKind.Automatic, Dir.Left, new[] { "red" });
        Z2 = Sig("З2", "Заградительный З2 путепровода (путь II, к Аксенгеру)", SignalKind.Automatic, Dir.Right, new[] { "red" });
        Z3 = Sig("З3", "Заградительный З3 путепровода (путь I, к Чемолгану)", SignalKind.Automatic, Dir.Left, new[] { "red" });
        Z4 = Sig("З4", "Заградительный З4 путепровода (путь I, к Аксенгеру)", SignalKind.Automatic, Dir.Right, new[] { "red" });
        foreach (var z in new[] { Z1, Z2, Z3, Z4 }) z.Remote = Aspect.Dark;
    }

    // =================================================================
    //  ТОПОЛОГИЯ: проходы через участки и границы со светофорами
    // =================================================================
    sealed record Pass(TrackSection From, TrackSection To, (RailSwitch sw, bool plus)[] Req);
    readonly Dictionary<TrackSection, List<Pass>> passes = new();
    readonly Dictionary<(TrackSection, TrackSection), (RailSignal r, RailSignal l)> bnd = new();
    /// <summary>Концы перегонов: куда уходит поезд (слева — Жингильды, справа — Аксенгер).</summary>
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
        Line(PerIL, null, IChGP); exits[PerIL] = (Dir.Left, "перегон на Жингильды (путь I)");
        Line(IChGP, PerIL, ChDP);
        Line(ChDP, IChGP, SP4_10);
        Line(PerIIL, null, IIChGP); exits[PerIIL] = (Dir.Left, "перегон на Жингильды (путь II)");
        Line(IIChGP, PerIIL, ChP);
        Line(ChP, IIChGP, SP8_12);
        Line(NP, SP1_7, INGP);
        Line(INGP, NP, PerIR);
        Line(PerIR, INGP, null); exits[PerIR] = (Dir.Right, "перегон на Аксенгер (путь I)");
        Line(NDP, SP3_5, IINGP);
        Line(IINGP, NDP, PerIIR);
        Line(PerIIR, IINGP, null); exits[PerIIR] = (Dir.Right, "перегон на Аксенгер (путь II)");

        // ---- левая горловина: верх ----
        Line(M46P, null, SP54);
        Pa(SP54, M46P, T54, P(W54_56));
        Pa(SP54, M46P, SP56, Mi(W54_56));
        Line(T54, SP54, null);
        Line(M42T, null, SP56);
        Pa(SP56, M42T, P46_56, P(W54_56));
        Pa(SP56, SP54, P46_56, Mi(W54_56));
        Line(P46_56, SP56, SP46);
        Line(Kaliev, null, SP46);
        Pa(SP46, P46_56, SP2, P(W46));
        Pa(SP46, Kaliev, SP2, Mi(W46));
        Pa(SP2, SP46, SP14_16, P(W2_4));
        Pa(SP2, SP46, SP4_10, Mi(W2_4));
        Pa(SP14_16, SP2, SP36, Mi(W14));
        Pa(SP14_16, SP2, HPP, P(W14), Mi(W18));
        Pa(SP14_16, SP2, TOO, P(W14), P(W18), Mi(W16));
        Pa(SP14_16, SP2, M20T, P(W14), P(W18), P(W16));
        Pa(SP36, SP14_16, Baza, P(W36));
        Pa(SP36, SP14_16, M36P, Mi(W36));
        foreach (var s in new[] { Baza, M36P, HPP, TOO }) Line(s, s == Baza || s == M36P ? SP36 : SP14_16, null);
        Line(M20T, SP14_16, null);

        // ---- левая горловина: главные пути ----
        Pa(SP4_10, ChDP, SP22, P(W2_4), P(W10_12));
        Pa(SP4_10, ChDP, SP8_12, P(W2_4), Mi(W10_12));
        Pa(SP4_10, SP2, SP22, Mi(W2_4), P(W10_12));
        Pa(SP4_10, SP2, SP8_12, Mi(W2_4), Mi(W10_12));
        Pa(SP8_12, ChP, SP20_28, P(W6_8), P(W10_12));
        Pa(SP8_12, SP6, SP20_28, Mi(W6_8), P(W10_12));
        Pa(SP8_12, SP4_10, SP20_28, Mi(W10_12));
        Pa(SP22, SP4_10, SP32_52, P(W20_22));
        Pa(SP22, SP20_28, SP32_52, Mi(W20_22));
        Pa(SP20_28, SP8_12, SP22, Mi(W20_22));
        Pa(SP20_28, SP8_12, P2, P(W20_22), P(W28_30));
        Pa(SP20_28, SP8_12, SP26_30, P(W20_22), Mi(W28_30));
        Pa(SP32_52, SP22, P7, Mi(W32));
        Pa(SP32_52, SP22, P3, P(W32), Mi(W52));
        Pa(SP32_52, SP22, P1, P(W32), P(W52));
        Line(M8T, null, SP6);
        Pa(SP6, M8T, P6_26, P(W6_8));
        Pa(SP6, M8T, SP8_12, Mi(W6_8));
        Line(P6_26, SP6, SP26_30);
        Line(Podezd, null, SP24);
        Pa(SP24, Podezd, T12, P(W24_26));
        Pa(SP24, Podezd, SP26_30, Mi(W24_26));
        Line(T12, SP24, null);
        Pa(SP26_30, P6_26, SP42, P(W24_26), P(W28_30));
        Pa(SP26_30, SP24, SP42, Mi(W24_26), P(W28_30));
        Pa(SP26_30, SP20_28, SP42, Mi(W28_30));
        Pa(SP42, SP26_30, P4, P(W42));
        Pa(SP42, SP26_30, P6, Mi(W42));

        // ---- пути станции ----
        Line(P1, SP32_52, SP9);
        Line(P2, SP20_28, SP13);
        Line(P3, SP32_52, SP11_19);
        Line(P7, SP32_52, SP11_19);
        Line(P4, SP42, SP23);
        Line(P6, SP42, SP25);
        Line(P9, null, SP11_19);

        // ---- правая горловина ----
        Pa(SP11_19, P3, T11, P(W17), P(W9_11));
        Pa(SP11_19, P3, SP9, P(W17), Mi(W9_11));
        Pa(SP11_19, P7, T11, P(W19), Mi(W17), P(W9_11));
        Pa(SP11_19, P7, SP9, P(W19), Mi(W17), Mi(W9_11));
        Pa(SP11_19, P9, T11, Mi(W19), Mi(W17), P(W9_11));
        Pa(SP11_19, P9, SP9, Mi(W19), Mi(W17), Mi(W9_11));
        Line(T11, SP11_19, null);
        Pa(SP9, P1, SP1_7, P(W9_11));
        Pa(SP9, SP11_19, SP1_7, Mi(W9_11));
        Pa(SP1_7, SP9, NP, P(W5_7), P(W1_3));
        Pa(SP1_7, SP9, SP3_5, Mi(W5_7));
        Pa(SP1_7, SP3_5, NP, Mi(W1_3));
        Pa(SP3_5, SP13, NDP, P(W5_7), P(W1_3));
        Pa(SP3_5, SP13, SP1_7, P(W5_7), Mi(W1_3));
        Pa(SP3_5, SP1_7, NDP, Mi(W5_7), P(W1_3));
        Pa(SP13, P2, SP3_5, P(W13_15));
        Pa(SP13, SP15, SP3_5, Mi(W13_15));
        Line(Neft, null, SP25);
        Pa(SP25, P6, SP23, P(W25), Mi(W23));
        Pa(SP25, Neft, SP23, Mi(W25), Mi(W23));
        Pa(SP23, P4, SP15, P(W23));
        Pa(SP23, SP25, SP15, Mi(W23));
        Pa(SP15, SP23, T8, P(W13_15));
        Pa(SP15, SP23, SP13, Mi(W13_15));
        Line(T8, SP15, null);

        // ---- границы и светофоры ----
        B(PerIL, IChGP, null, S23);
        B(IChGP, ChDP, ChD, null);
        B(ChDP, SP4_10, "М4");
        B(PerIIL, IIChGP, S2, null);
        B(IIChGP, ChP, Ch, null);
        B(ChP, SP8_12, "М2");
        B(M46P, SP54, "М46");
        B(M42T, SP56, "М42");
        B(SP56, P46_56, null, "М44");
        B(P46_56, SP46, "М6");
        B(Kaliev, SP46, "М40");
        B(SP46, SP2, "М38");
        B(SP36, Baza, null, "М14");
        B(SP36, M36P, null, "М36");
        B(SP14_16, HPP, null, "М18");
        B(SP14_16, TOO, null, "М16");
        B(SP14_16, M20T, null, "М20");
        B(SP8_12, SP20_28, "М12");
        B(SP22, SP32_52, "М28");
        B(SP20_28, P2, null, H2);
        B(SP32_52, P7, null, H7);
        B(SP32_52, P3, null, H3);
        B(SP32_52, P1, null, H1);
        B(P1, SP9, Ch1, null);
        B(P3, SP11_19, Ch3, null);
        B(P7, SP11_19, Ch7, null);
        B(P9, SP11_19, "М9");
        B(SP9, SP1_7, null, "М7");
        B(SP1_7, NP, null, "М3");
        B(P2, SP13, Ch2, null);
        B(SP13, SP3_5, null, "М5");
        B(SP3_5, NDP, null, "М1");
        B(NP, INGP, null, N);
        B(INGP, PerIR, null, S1);
        B(NDP, IINGP, null, ND);
        B(IINGP, PerIIR, S10, null);
        B(M8T, SP6, "М8");
        B(SP6, P6_26, null, "М10");
        B(P6_26, SP26_30, "М22");
        B(SP26_30, SP42, "М30");
        B(SP42, P4, null, H4);
        B(SP42, P6, null, H6);
        B(P4, SP23, Ch4, null);
        B(P6, SP25, Ch6, null);
        B(Neft, SP25, "М15");
        B(SP23, SP15, null, "М13");
        B(SP15, T8, null, "М11");
        B(Podezd, SP24, "М24");
        B(SP24, T12, null, "М26");

        // участки приближения светофоров (для отмены маршрута с выдержкой и искусственной разделки)
        foreach (var ((l, r), (sr, sl)) in bnd)
        {
            if (sr != null && sr.Approach == null) sr.Approach = l;
            if (sl != null && sl.Approach == null) sl.Approach = r;
        }
        PN1.Approach = P1;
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
        // [ДОБАВЛЕНО 14.12.2026] авария на путепроводе: красный заградительный останавливает поезд перед участком с путепроводом
        var z = !BarrierOn ? null
              : to == INGP ? (d == Dir.Left ? Z3 : Z4)
              : to == IINGP ? (d == Dir.Left ? Z1 : Z2) : null;
        return new TrackStep { Section = to, Dir = d, Signal = z ?? SigAt(s, to, d) };
    }

    // =================================================================
    //  МАРШРУТЫ: перебор проходов от каждого светофора
    // =================================================================
    HashSet<TrackSection> Receiving => new() { P1, P2, P3, P4, P6, P7 };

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
        ex == IChGP ? "Жингильды (путь I)" : ex == IIChGP ? "Жингильды (путь II, неправильный)"
        : ex == IINGP ? "Аксенгер (путь II)" : ex == INGP ? "Аксенгер (путь I, неправильный)" : ex.Label;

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
        var trainStarts = new[] { ChD, Ch, N, ND, H1, H2, H3, H4, H6, H7, Ch1, Ch2, Ch3, Ch4, Ch6, Ch7 };
        var shuntStarts = M.Values.Concat(new[] { H1, H2, H3, H4, H6, H7, Ch1, Ch2, Ch3, Ch4, Ch6, Ch7 });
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
    //  ГЕОМЕТРИЯ: точки прямо с чертежа (см. шапку)
    // =================================================================
    const float SX = 0.26f;
    static float X(int t, float x) => (t * 2100 + x - 300) * SX;
    /// <summary>Ряды ниже 7П — как на чертеже; выше (подъездные) — сжаты, чтобы схема не была слишком высокой.</summary>
    static float Y(float ty) => ty >= 343 ? 594.6f + (ty - 343) * 120 / 115 : 594.6f - 1.1f * (343 - ty);   // [22.12.2026] между I и II — 120, как у соседних станций: у ДНЦ пути сходятся (было 80)
    static (float, float) Q(int t, float x, float ty) => (X(t, x), Y(ty));
    static PointF Pt(int t, float x, float ty) => new(X(t, x), Y(ty));

    const float RI = 573, RII = 688, R4 = 803, R6 = 918, R3 = 457, R7 = 343, R9 = 227;

    int pc;
    void Pc(TrackSection s, params (float, float)[] pts) => G.Piece("p" + ++pc, s.Id, pts);
    void Br(TrackSection s, RailSwitch sw, bool straight, bool pointAtStart, params (float, float)[] pts) =>
        G.Branch("b" + ++pc, s.Id, sw.Id, straight, pointAtStart, pts);
    void Buf(int t, float x, float ty) => G.Buffers.Add(Pt(t, x, ty));
    void J(int t, float x, float ty) => G.Joint(X(t, x), Y(ty));
    void Sg(RailSignal s, int t, float x, float ty, bool? above = null) =>
        G.Sig(s, X(t, x), Y(ty), above ?? s.Dir == Dir.Left);
    void SwL(RailSwitch sw, string text, int t, float x, float ty) => G.SwLabel(text, sw, X(t, x), Y(ty));

    void BuildGeometry()
    {
        var g = G;
        g.DesignW = X(5, 2060);
        g.DesignH = Y(1130);

        // ---------- путь I (от Жингильды к Аксенгер) ----------
        Pc(PerIL, Q(0, 345, RI), Q(0, 725, RI));
        Pc(IChGP, Q(0, 725, RI), Q(0, 1380, RI));
        Pc(ChDP, Q(0, 1380, RI), Q(1, 988, RI));
        Br(SP4_10, W2_4, true, false, Q(1, 988, RI), Q(1, 1220, RI));
        Br(SP4_10, W2_4, false, false, Q(1, 1095, 515), Q(1, 1220, RI));
        Pc(SP4_10, Q(1, 1220, RI), Q(1, 1400, RI));
        Br(SP4_10, W10_12, true, true, Q(1, 1400, RI), Q(1, 1745, RI));
        Br(SP4_10, W10_12, false, true, Q(1, 1400, RI), Q(1, 1520, 628));
        Br(SP22, W20_22, true, false, Q(1, 1745, RI), Q(1, 2280, RI));
        Br(SP22, W20_22, false, false, Q(1, 2115, 632), Q(1, 2280, RI));
        Pc(SP22, Q(1, 2280, RI), Q(2, 345, RI));
        Pc(SP32_52, Q(2, 345, RI), Q(2, 490, RI));
        Br(SP32_52, W32, true, true, Q(2, 490, RI), Q(2, 1045, RI));
        Br(SP32_52, W32, false, true, Q(2, 490, RI), Q(2, 752, 428));
        Br(SP32_52, W52, true, true, Q(2, 1045, RI), Q(2, 1380, RI));
        Br(SP32_52, W52, false, true, Q(2, 1045, RI), Q(2, 1270, R3), Q(2, 1380, R3));
        Pc(P1, Q(2, 1380, RI), Q(3, 1460, RI));
        Br(SP9, W9_11, true, false, Q(3, 1460, RI), Q(4, 220, RI));
        Br(SP9, W9_11, false, false, Q(3, 2180, 515), Q(4, 220, RI));
        Pc(SP9, Q(4, 220, RI), Q(4, 365, RI));
        Pc(SP1_7, Q(4, 365, RI), Q(4, 745, RI));
        Br(SP1_7, W5_7, true, true, Q(4, 745, RI), Q(4, 1100, RI));
        Br(SP1_7, W5_7, false, true, Q(4, 745, RI), Q(4, 880, 630));
        Br(SP1_7, W1_3, true, false, Q(4, 1100, RI), Q(4, 1455, RI));
        Br(SP1_7, W1_3, false, false, Q(4, 1325, 630), Q(4, 1455, RI));
        Pc(SP1_7, Q(4, 1455, RI), Q(4, 1590, RI));
        Pc(NP, Q(4, 1590, RI), Q(5, 210, RI));
        Pc(INGP, Q(5, 210, RI), Q(5, 1725, RI));
        Pc(PerIR, Q(5, 1725, RI), Q(5, 2040, RI));

        // ---------- путь II ----------
        Pc(PerIIL, Q(0, 345, RII), Q(0, 528, RII));
        Pc(IIChGP, Q(0, 528, RII), Q(0, 1380, RII));
        Pc(ChP, Q(0, 1380, RII), Q(1, 1190, RII));
        Br(SP8_12, W6_8, true, false, Q(1, 1190, RII), Q(1, 1435, RII));
        Br(SP8_12, W6_8, false, false, Q(1, 1305, 745), Q(1, 1435, RII));
        Br(SP8_12, W10_12, true, false, Q(1, 1435, RII), Q(1, 1665, RII));
        Br(SP8_12, W10_12, false, false, Q(1, 1520, 628), Q(1, 1665, RII));
        Pc(SP8_12, Q(1, 1665, RII), Q(1, 1860, RII));
        Pc(SP20_28, Q(1, 1860, RII), Q(1, 1975, RII));
        Br(SP20_28, W20_22, true, true, Q(1, 1975, RII), Q(2, 360, RII));
        Br(SP20_28, W20_22, false, true, Q(1, 1975, RII), Q(1, 2115, 632));
        Br(SP20_28, W28_30, true, true, Q(2, 360, RII), Q(2, 980, RII));
        Br(SP20_28, W28_30, false, true, Q(2, 360, RII), Q(2, 495, 745));
        Pc(P2, Q(2, 980, RII), Q(3, 1995, RII));
        Br(SP13, W13_15, true, false, Q(3, 1995, RII), Q(3, 2220, RII));
        Br(SP13, W13_15, false, false, Q(3, 2075, 750), Q(3, 2220, RII));
        Pc(SP13, Q(3, 2220, RII), Q(4, 320, RII));
        Br(SP3_5, W5_7, true, false, Q(4, 320, RII), Q(4, 1015, RII));
        Br(SP3_5, W5_7, false, false, Q(4, 880, 630), Q(4, 1015, RII));
        Pc(SP3_5, Q(4, 1015, RII), Q(4, 1190, RII));
        Br(SP3_5, W1_3, true, true, Q(4, 1190, RII), Q(4, 1425, RII));
        Br(SP3_5, W1_3, false, true, Q(4, 1190, RII), Q(4, 1325, 630));
        Pc(NDP, Q(4, 1425, RII), Q(5, 210, RII));
        Pc(IINGP, Q(5, 210, RII), Q(5, 1725, RII));
        Pc(PerIIR, Q(5, 1725, RII), Q(5, 2040, RII));

        // ---------- ряд 46/56П и верхние подъездные ----------
        Pc(M46P, Q(0, 925, 205), Q(0, 1325, R7), Q(0, 1455, R7));
        Buf(0, 925, 205);
        Pc(SP54, Q(0, 1455, R7), Q(0, 1610, R7));
        Br(SP54, W54_56, true, true, Q(0, 1610, R7), Q(0, 1810, R7));
        Br(SP54, W54_56, false, true, Q(0, 1610, R7), Q(0, 1730, 400));
        Pc(T54, Q(0, 1810, R7), Q(0, 2050, R7));
        Buf(0, 2050, R7);
        Pc(M42T, Q(0, 1175, R3), Q(0, 1660, R3));
        Buf(0, 1175, R3);
        Br(SP56, W54_56, true, false, Q(0, 1660, R3), Q(0, 1845, R3));
        Br(SP56, W54_56, false, false, Q(0, 1730, 400), Q(0, 1845, R3));
        Pc(SP56, Q(0, 1845, R3), Q(0, 1970, R3));
        Pc(P46_56, Q(0, 1970, R3), Q(1, 440, R3));
        Pc(Kaliev, Q(0, 1690, R9), Q(1, 330, R9), Q(1, 410, 272));
        Buf(0, 1690, R9);
        Br(SP46, W46, true, false, Q(1, 440, R3), Q(1, 710, R3));
        Br(SP46, W46, false, false, Q(1, 410, 272), Q(1, 522, R7), Q(1, 710, R3));
        Pc(SP46, Q(1, 710, R3), Q(1, 825, R3));
        Pc(SP2, Q(1, 825, R3), Q(1, 960, R3));
        Br(SP2, W2_4, true, true, Q(1, 960, R3), Q(1, 1297, R3));
        Br(SP2, W2_4, false, true, Q(1, 960, R3), Q(1, 1095, 515));
        Pc(SP14_16, Q(1, 1297, R3), Q(1, 1370, R3));
        Br(SP14_16, W14, false, true, Q(1, 1370, R3), Q(1, 1520, 372));
        Br(SP14_16, W14, true, true, Q(1, 1370, R3), Q(1, 1590, R3), Q(1, 1785, R7), Q(1, 1825, R7));
        Br(SP14_16, W18, true, true, Q(1, 1825, R7), Q(1, 2020, R7));
        Br(SP14_16, W18, false, true, Q(1, 1825, R7), Q(1, 2065, 210));
        Br(SP14_16, W16, true, true, Q(1, 2020, R7), Q(1, 2210, R7));
        Br(SP14_16, W16, false, true, Q(1, 2020, R7), Q(1, 2205, 240));
        Pc(M20T, Q(1, 2210, R7), Q(2, 360, R7), Q(2, 835, 110), Q(3, 160, 110));
        Buf(3, 160, 110);
        Pc(SP36, Q(1, 1520, 372), Q(1, 1590, 320));
        Br(SP36, W36, true, true, Q(1, 1590, 320), Q(1, 1810, 215));
        Br(SP36, W36, false, true, Q(1, 1590, 320), Q(1, 1680, 178), Q(1, 1775, 128));
        // [14.12.2026, по просьбе] подъездные — положе и ниже: короткий подъём, дальше вправо горизонтально
        Pc(M36P, Q(1, 1775, 128), Q(1, 2550, -170), Q(1, 2940, -170));
        Buf(1, 2940, -170);
        Pc(Baza, Q(1, 1810, 215), Q(1, 2680, -120), Q(1, 3040, -120));
        Buf(1, 3040, -120);
        Pc(HPP, Q(1, 2065, 210), Q(1, 2850, -70), Q(1, 3190, -70));
        Buf(1, 3190, -70);
        Pc(TOO, Q(1, 2205, 240), Q(1, 2990, -20), Q(1, 3290, -20));
        Buf(1, 3290, -20);

        // ---------- ряд 4П (6/26П, 4П, 8Т) и 6П ----------
        Pc(M8T, Q(0, 1565, R4), Q(1, 1030, R4));
        Buf(0, 1565, R4);
        Pc(SP6, Q(1, 1030, R4), Q(1, 1175, R4));
        Br(SP6, W6_8, true, true, Q(1, 1175, R4), Q(1, 1550, R4));
        Br(SP6, W6_8, false, true, Q(1, 1175, R4), Q(1, 1305, 745));
        Pc(P6_26, Q(1, 1550, R4), Q(1, 2255, R4));
        Br(SP26_30, W24_26, true, false, Q(1, 2255, R4), Q(2, 470, R4));
        Br(SP26_30, W24_26, false, false, Q(2, 295, 868), Q(2, 470, R4));
        Br(SP26_30, W28_30, true, false, Q(2, 470, R4), Q(2, 635, R4));
        Br(SP26_30, W28_30, false, false, Q(2, 495, 745), Q(2, 635, R4));
        Pc(SP26_30, Q(2, 635, R4), Q(2, 795, R4));
        Pc(SP42, Q(2, 795, R4), Q(2, 900, R4));
        Br(SP42, W42, true, true, Q(2, 900, R4), Q(2, 1245, R4));
        Br(SP42, W42, false, true, Q(2, 900, R4), Q(2, 1145, R6), Q(2, 1335, R6));
        Pc(P4, Q(2, 1245, R4), Q(3, 1140, R4));
        Pc(P6, Q(2, 1335, R6), Q(3, 975, R6));
        Br(SP25, W25, true, false, Q(3, 975, R6), Q(3, 1265, R6));
        Br(SP25, W25, false, false, Q(3, 1080, 985), Q(3, 1265, R6));
        Pc(SP25, Q(3, 1265, R6), Q(3, 1310, R6), Q(3, 1420, 862));
        Pc(Neft, Q(3, 1080, 985), Q(3, 950, 1027), Q(3, 880, 1035), Q(3, 700, 1120));
        Buf(3, 700, 1120);
        Br(SP23, W23, true, false, Q(3, 1140, R4), Q(3, 1535, R4));
        Br(SP23, W23, false, false, Q(3, 1420, 862), Q(3, 1535, R4));
        Pc(SP23, Q(3, 1535, R4), Q(3, 1770, R4));
        Pc(SP15, Q(3, 1770, R4), Q(3, 1940, R4));
        Br(SP15, W13_15, true, true, Q(3, 1940, R4), Q(4, 108, R4));
        Br(SP15, W13_15, false, true, Q(3, 1940, R4), Q(3, 2075, 750));
        Pc(T8, Q(4, 108, R4), Q(4, 540, R4));
        Buf(4, 540, R4);

        // ---------- подъездные пути (веер), 24СП, 12Т ----------
        Pc(Podezd, Q(1, 1300, 1100), Q(1, 1850, R6), Q(1, 2095, R6));
        Buf(1, 1300, 1100);
        g.Decor.Add(new[] { Pt(1, 1680, 975), Pt(1, 1450, 1000) });
        g.Decor.Add(new[] { Pt(1, 1560, 1015), Pt(1, 1380, 1060) });
        g.Decor.Add(new[] { Pt(1, 1450, 1050), Pt(1, 1350, 1110) });
        Pc(SP24, Q(1, 2095, R6), Q(1, 2270, R6));
        Br(SP24, W24_26, true, true, Q(1, 2270, R6), Q(2, 405, R6));
        Br(SP24, W24_26, false, true, Q(1, 2270, R6), Q(2, 295, 868));
        Pc(T12, Q(2, 405, R6), Q(2, 500, R6), Q(2, 750, 1035), Q(2, 1750, 1035));
        Buf(2, 1750, 1035);

        // ---------- пути 3П, 7П, 9 и правая горловина ----------
        Pc(P3, Q(2, 1380, R3), Q(3, 1075, R3));
        Pc(P7, Q(2, 752, 428), Q(2, 910, R7), Q(3, 945, R7));
        Pc(P9, Q(2, 1850, R9), Q(3, 945, R9));
        Buf(2, 1850, R9);
        Br(SP11_19, W19, true, false, Q(3, 945, R7), Q(3, 1395, R7));
        Br(SP11_19, W19, false, false, Q(3, 945, R9), Q(3, 1125, R9), Q(3, 1395, R7));
        Br(SP11_19, W17, false, false, Q(3, 1395, R7), Q(3, 1690, R3));
        Br(SP11_19, W17, true, false, Q(3, 1075, R3), Q(3, 1690, R3));
        Pc(SP11_19, Q(3, 1690, R3), Q(3, 2030, R3));
        Br(SP11_19, W9_11, true, true, Q(3, 2030, R3), Q(3, 2260, R3));
        Br(SP11_19, W9_11, false, true, Q(3, 2030, R3), Q(3, 2180, 515));
        Pc(T11, Q(3, 2260, R3), Q(4, 380, R3));
        Buf(4, 380, R3);

        // ---------- изолирующие стыки ----------
        foreach (var (t, x) in new[] { (0, 725), (0, 1380), (1, 988), (1, 1745), (2, 345), (2, 1380), (3, 1460), (4, 365), (4, 1590), (5, 210), (5, 1725) })
            J(t, x, RI);
        foreach (var (t, x) in new[] { (0, 528), (0, 1380), (1, 1190), (1, 1860), (2, 980), (3, 1995), (4, 320), (4, 1425), (5, 210), (5, 1725) })
            J(t, x, RII);
        foreach (var (t, x) in new[] { (1, 1030), (1, 1550), (1, 2255), (2, 795), (2, 1245), (3, 1140), (3, 1770), (4, 108) })
            J(t, x, R4);
        foreach (var (t, x) in new[] { (1, 2095), (2, 405), (2, 1335), (3, 975) })
            J(t, x, R6);
        foreach (var (t, x) in new[] { (0, 1660), (0, 1970), (1, 440), (1, 825), (1, 1297), (2, 1380), (3, 1075), (3, 2260) })
            J(t, x, R3);
        foreach (var (t, x) in new[] { (0, 1455), (0, 1810), (1, 2210), (3, 945) })
            J(t, x, R7);
        J(3, 945, R9);
        foreach (var (t, x, y) in new[] { (1, 1095, 515f), (1, 1520, 628f), (1, 1305, 745f), (1, 2115, 632f), (2, 495, 745f), (2, 295, 868f),
                                         (2, 752, 428f), (3, 2180, 515f), (4, 880, 630f), (4, 1325, 630f), (3, 2075, 750f), (3, 1420, 862f),
                                         (3, 1080, 985f), (0, 1730, 400f), (1, 410, 272f), (1, 1520, 372f), (1, 1810, 215f), (1, 1775, 128f),
                                         (1, 2065, 210f), (1, 2205, 240f) })
            J(t, x, y);

        // ---------- светофоры (нечётные ← над путём, чётные → под путём) ----------
        Sg(S23, 0, 725, RI); Sg(ChD, 0, 1380, RI); Sg(M["М4"], 1, 988, RI); Sg(M["М28"], 2, 345, RI);
        Sg(H1, 2, 1380, RI); Sg(PN1, 3, 600, RI); Sg(Ch1, 3, 1460, RI); Sg(M["М7"], 4, 365, RI);
        Sg(M["М3"], 4, 1590, RI); Sg(N, 5, 210, RI); Sg(S1, 5, 1725, RI);
        Sg(S2, 0, 528, RII); Sg(Ch, 0, 1380, RII); Sg(M["М2"], 1, 1190, RII); Sg(M["М12"], 1, 1860, RII);
        Sg(H2, 2, 980, RII); Sg(Ch2, 3, 1995, RII); Sg(M["М5"], 4, 320, RII); Sg(M["М1"], 4, 1425, RII);
        Sg(ND, 5, 210, RII); Sg(S10, 5, 1725, RII);
        Sg(M["М8"], 1, 1030, R4); Sg(M["М10"], 1, 1550, R4); Sg(M["М22"], 1, 2255, R4); Sg(M["М30"], 2, 795, R4);
        Sg(H4, 2, 1245, R4); Sg(Ch4, 3, 1140, R4); Sg(M["М13"], 3, 1770, R4); Sg(M["М11"], 4, 108, R4);
        Sg(M["М24"], 1, 2095, R6); Sg(M["М26"], 2, 405, R6); Sg(H6, 2, 1335, R6); Sg(Ch6, 3, 975, R6);
        Sg(M["М15"], 3, 1080, 985);
        Sg(M["М42"], 0, 1660, R3); Sg(M["М44"], 0, 1970, R3); Sg(M["М6"], 1, 440, R3); Sg(M["М38"], 1, 825, R3);
        Sg(H3, 2, 1380, R3); Sg(Ch3, 3, 1075, R3);
        Sg(M["М46"], 0, 1455, R7); Sg(M["М20"], 1, 2210, R7); Sg(Ch7, 3, 945, R7); Sg(H7, 2, 752, 428);
        Sg(M["М9"], 3, 945, R9); Sg(M["М40"], 1, 410, 272);
        Sg(M["М14"], 1, 1810, 215); Sg(M["М36"], 1, 1775, 128); Sg(M["М18"], 1, 2065, 210); Sg(M["М16"], 1, 2205, 240);
        // ---------- путепровод ПК 40276+90 и заградительные З1–З4 (переезд ПК 40272+12 демонтирован) ----------
        Sg(Z4, 5, 900, RI); Sg(Z2, 5, 900, RII); Sg(Z3, 5, 1330, RI); Sg(Z1, 5, 1330, RII);
        g.Decor.Add(new[] { Pt(5, 1060, 520), Pt(5, 1160, 745) });
        g.Decor.Add(new[] { Pt(5, 1110, 520), Pt(5, 1210, 745) });

        // ---------- номера стрелок ----------
        SwL(W54_56, "54", 0, 1610, 320); SwL(W54_56, "56", 0, 1845, 435); SwL(W46, "46", 1, 710, 432);
        SwL(W2_4, "2", 1, 960, 432); SwL(W2_4, "4", 1, 1220, 548); SwL(W14, "14", 1, 1370, 432);
        SwL(W36, "36", 1, 1575, 295); SwL(W18, "18", 1, 1825, 318); SwL(W16, "16", 1, 2020, 368);
        SwL(W10_12, "10", 1, 1400, 548); SwL(W10_12, "12", 1, 1665, 663); SwL(W6_8, "6", 1, 1175, 828);
        SwL(W6_8, "8", 1, 1435, 713); SwL(W20_22, "20", 1, 1975, 713); SwL(W20_22, "22", 1, 2280, 548);
        SwL(W28_30, "28", 2, 360, 713); SwL(W28_30, "30", 2, 635, 828); SwL(W24_26, "24", 1, 2270, 943);
        SwL(W24_26, "26", 2, 470, 778); SwL(W32, "32", 2, 490, 548); SwL(W52, "52", 2, 1045, 548);
        SwL(W42, "42", 2, 900, 828); SwL(W19, "19", 3, 1395, 318); SwL(W17, "17", 3, 1690, 432);
        SwL(W9_11, "11", 3, 2030, 432); SwL(W9_11, "9", 4, 220, 548); SwL(W5_7, "7", 4, 745, 548);
        SwL(W5_7, "5", 4, 1015, 713); SwL(W1_3, "3", 4, 1190, 713); SwL(W1_3, "1", 4, 1455, 548);
        SwL(W13_15, "13", 3, 2220, 713); SwL(W13_15, "15", 3, 1940, 828); SwL(W23, "23", 3, 1535, 828);
        SwL(W25, "25", 3, 1265, 943);

        // ---------- надписи ----------
        g.Text("← Жингильды (Арысь)", X(0, 360), Y(RI) - 84, 10f, true);
        g.Text("Аксенгер (Алматы) →", X(5, 1560), Y(RI) - 84, 10f, true);
        g.Text("Двухпутная автоблокировка КЭБ-1, движение по неправильному пути по сигналам АЛС", X(0, 360), Y(RII) + 34, 8.5f);
        g.Text("Двухпутная автоблокировка КЭБ-1", X(5, 1300), Y(RII) + 34, 8.5f);
        g.Text("ТОО «Гомерти и В»", X(1, 3040), Y(-20) - 15, 9f);
        g.Text("Подъездные пути", X(1, 1200), Y(1120), 9f);
        g.Text("Пассажирская платформа", X(2, 2000), (Y(R3) + Y(RI)) / 2 - 7, 8.5f);
        g.Text("Пассажирская платформа", X(2, 2000), Y(R6) + 26, 8.5f);
        g.Text("Пост ЭЦ", X(2, 1850), Y(1080), 9f, true);
        g.Text("Путепровод ПК 40276+90", X(5, 1000), Y(520) - 14, 8.5f);
        g.Boundaries.Add(new PointF(X(0, 1300), Y(RII) + 40));
        g.Boundaries.Add(new PointF(X(5, 290), Y(RII) + 40));

        // ---------- подписи участков ----------
        g.AutoSectionLabels();
        // у подъездных название на табличке ПНП или надписью — номер участка не нужен
        foreach (var s in new[] { Baza, HPP, TOO, M36P, Kaliev, Neft, Podezd }) g.SectionLabels.Remove(s.Id);
    }
}
