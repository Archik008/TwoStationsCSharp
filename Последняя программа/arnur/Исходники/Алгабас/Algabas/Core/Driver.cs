using System.Text.Json;

namespace StationApp.Core;

// =====================================================================
//  МАШИНИСТ: РУЧНОЕ УПРАВЛЕНИЕ ЛОКОМОТИВАМИ  [ДОБАВЛЕНО 01.12.2026]
//  Файл ОДИНАКОВЫЙ в программах АКЖТ и Алгабаса («Станция по схеме» берёт его у Алгабаса).
//
//  Ручной режим (TrainSim.ManualLocos) включает ДНЦ для всех станций (d_mode) или «Параметры» станции.
//  В нём локомотивы (маневровые и поезда категории «локомотив») и поезда, поставленные ДСП вручную
//  (TrainSim.Drivable, [ИЗМЕНЕНО 01.12.2026]), ведёт машинист из программы
//  «Машинист»: сами не трогаются, светофоры не проверяют, могут уйти на перегон и к соседу; встают у препятствия
//  (упор, занятый участок, стрелка не по ходу). Поезда по расписанию и виртуальные — как раньше, по сигналам.
//  Машинистов несколько: у каждого своё имя на сервере "drv-…"; локомотив, который ведёт один, другим не даётся.
//
//  ДНЦ → станция:        d_mode {manual, speedx}       [ДОБАВЛЕНО 14.12.2026] speedx — во сколько раз быстрее идёт локомотив машиниста
//  Машинист → станция:   t_info, t_scheme              — как у ДНЦ (лента схем) → s_info, s_scheme
//                        d_list {}                     → s_drv_list {station, manual, locos:[…]}
//                        d_take / d_release {train, tag}
//                        d_move {train, dir: fwd | back | stop, tag}
//                        d_couple {train, tag}          прицепиться к вагонам рядом или прицепить вагоны к поезду
//                        d_uncouple {train, index, tag} отцепить с вагона index (0 — от локомотива)
//                        d_add {train, wagon: freight | passenger, tag}, d_remove {train, index, tag}
//                        ([ИЗМЕНЕНО 02.12.2026] было kind: freight | passenger — совпадало с полем kind команды)
//                        d_shunt {train, shunting, tag}  [ДОБАВЛЕНО 03.12.2026] режим: маневровый / поездной (на стоянке)
//                                                         [ДОБАВЛЕНО 03.12.2026, седьмая правка] отказ: тип выбирает ДСП (ПКМ по поезду)
//                        d_speed {train, kmh, tag}       [ДОБАВЛЕНО 03.12.2026] скорость ползунка, 5…80 км/ч
//                                                         [ИЗМЕНЕНО 03.12.2026, четвёртая правка] 0…80: 0 — стоит (DriveKmh = −1)
//                                                         [ИЗМЕНЕНО 03.12.2026, шестая правка] поездной (ТЭ33А) — до 120
//                        → s_result {tag, ok, reason}
//  [ДОБАВЛЕНО 03.12.2026] Локомотивный светофор (АЛС) в списке: als — g зелёный, y жёлтый, ry красный с жёлтым,
//  r красный, w белый; [ДОБАВЛЕНО 07.12.2026] (КЛУБ-У, АЛС-ЕН) y1 — жёлтый и один зелёный (свободны два блок-участка),
//  y2 — жёлтый и два зелёных (свободны три); sig, asp — светофор впереди и его показание (Правила сигнализации п. 2.24, РУ-30-80).
//  При уходе к соседу машинист, ход и кабина едут в паспорте поезда (Core/Radio.cs) — ведёт дальше там.
//  [ДОБАВЛЕНО 03.12.2026, седьмая правка] В списке scheme, x — где голова локомотива на чертеже (схема, X в единицах чертежа; −1 — не нашли):
//  «Машинист» прокручивает ленту схем за локомотивом. Где участок — говорит интерфейс станции (Locate, Ui/TrainingUi.cs).
// =====================================================================

public static class Driver
{
    public const string Prefix = "drv-";
    static Interlocking il;
    static TrainSim sim;
    public static event Action Changed;

    public static void Init(Interlocking interlocking, TrainSim trains)
    {
        il = interlocking;
        sim = trains;
        sim.ManualLocos = StationApp.Ui.UiSettings.ManualDrive;
        DispatchLink.EventReceived += OnEvent;
        sim.DriverPassedAtDanger += OnPassedAtDanger;   // [ДОБАВЛЕНО 10.12.2026]
        sim.DriverCutSwitch += OnCutSwitch;   // [ДОБАВЛЕНО 17.12.2026, третья правка]
    }

    public static bool Manual => sim?.ManualLocos == true;

    // [ДОБАВЛЕНО 10.12.2026] Нарушения машиниста. Станция не держит локомотив машиниста у светофоров — ехать или встать, решает
    // человек; проезд запрещающего записывается: журнал станции (красным), журнал занятия (Training.Note — его видит
    // преподаватель) и список Violations — для будущих заданий ученика (оценка, разбор).
    public record Violation(DateTime At, int Train, string DriverId, string Signal, string Aspect, string Section, string Text);
    public static readonly List<Violation> Violations = new();
    public static event Action<Violation> Violated;

    static void OnPassedAtDanger(VirtualTrain t, RailSignal s, string why)
    {
        string text = $"Машинист: №{t.Number} проследовал светофор {s.Label} с запрещающим показанием ({AspectInfo.Short(s.Aspect)})" +
                      (t.Shunting ? " — маневровому нужен лунно-белый" : "") + " — нарушение";
        var v = new Violation(DateTime.Now, t.Number, t.Driver, s.Label, AspectInfo.Short(s.Aspect), t.Head?.Label ?? "", text);
        if (Violations.Count < 1000) Violations.Add(v);
        il.Say(text, LogKind.Refuse);
        Training.Note(text);
        Violated?.Invoke(v);
    }

    /// <summary>[ДОБАВЛЕНО 17.12.2026, третья правка] Машинист взрезал стрелку (поехал на неё, стоящую не по ходу) — нарушение, как проезд запрещающего.</summary>
    static void OnCutSwitch(VirtualTrain t, RailSwitch sw)
    {
        string text = $"Машинист: №{t.Number} взрезал стрелку {sw.Label} (поехал на неё, когда она стояла не по ходу) — нарушение";
        var v = new Violation(DateTime.Now, t.Number, t.Driver, "стрелка " + sw.Label, "взрез", t.Head?.Label ?? "", text);
        if (Violations.Count < 1000) Violations.Add(v);
        il.Say(text, LogKind.Refuse);
        Training.Note(text);
        Violated?.Invoke(v);
    }

    /// <summary>[ДОБАВЛЕНО 03.12.2026, седьмая правка] Где участок на чертеже: схема (название — как в s_info) и X его середины (единицы чертежа);
    /// null — не нарисован. Задаёт интерфейс станции (Ui/TrainingUi.cs).</summary>
    public static Func<TrackSection, (string scheme, float x)?> Locate;

    static (string scheme, float x) Where(VirtualTrain t) =>
        t.Head != null && Locate?.Invoke(t.Head) is { } w ? w : ("", -1f);

    /// <summary>Включить / выключить ручной режим (by — кто: ДНЦ, «Параметры»).</summary>
    public static void SetManual(bool on, string by)
    {
        if (sim == null) return;
        StationApp.Ui.UiSettings.SetManualDrive(on);
        if (sim.ManualLocos == on) return;
        sim.ManualLocos = on;
        foreach (var t in sim.Trains) t.Drive = false;
        il.Say($"Управление локомотивами: {(on ? "ручное — ведёт машинист" : "по сигналам")} ({by})", LogKind.Train);
        Training.Note($"Управление локомотивами: {(on ? "ручное" : "по сигналам")} ({by})");
        il.NotifyChanged();
        Changed?.Invoke();
    }

    /// <summary>[ДОБАВЛЕНО 14.12.2026] Во сколько раз быстрее локомотивы машинистов идут по схеме (TrainSim.DriverSpeedX).</summary>
    public static double SpeedX => sim?.DriverSpeedX ?? 1;

    /// <summary>[ДОБАВЛЕНО 14.12.2026] Задать множитель скорости ручного движения (0.25…10; by — кто).</summary>
    public static void SetSpeedX(double x, string by)
    {
        if (sim == null || double.IsNaN(x)) return;
        x = Math.Clamp(x, 0.25, 10);
        if (Math.Abs(sim.DriverSpeedX - x) < 1e-9) return;
        sim.DriverSpeedX = x;
        string text = $"Скорость движения локомотивов машинистов: ×{x.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)} ({by})";
        il.Say(text, LogKind.Train);
        Training.Note(text);
        il.NotifyChanged();
        Changed?.Invoke();
    }

    static void OnEvent(string from, JsonElement d)
    {
        string kind = Str(d, "kind");
        if (from == Training.AdminId && kind == "d_mode")
        {
            SetManual(Bool(d, "manual"), "ДНЦ");
            // [ДОБАВЛЕНО 14.12.2026] множитель скорости ручного движения; старый ДНЦ его не шлёт — остаётся как был
            if (d.TryGetProperty("speedx", out var sx) && sx.TryGetDouble(out var x)) SetSpeedX(x, "ДНЦ");
            return;
        }
        if (!from.StartsWith(Prefix)) return;
        try
        {
            switch (kind)
            {
                case "t_info":
                {
                    var info = Training.AdminInfo?.Invoke(d);
                    if (info == null) return;
                    info["kind"] = "s_info";
                    info["control"] = false;
                    Reply(from, info);
                    return;
                }
                case "t_scheme":
                    if (Training.RenderScheme?.Invoke(d) is { } r)
                        Reply(from, new { kind = "s_scheme", name = Str(d, "name"), png = r.png, w = r.w, h = r.h, k = r.k, tag = Str(d, "tag") });
                    return;
                case "d_list":
                    Reply(from, List());
                    return;
                default:
                    if (Command(from, kind, d) is { } why)
                        Reply(from, new { kind = "s_result", tag = Str(d, "tag"), ok = why.Length == 0, reason = why });
                    return;
            }
        }
        catch (Exception ex) { il.Say("Ошибка команды машиниста: " + ex.Message, LogKind.Refuse); }
    }

    static void Reply(string to, object data)
    {
        if (DispatchLink.IsConnected) DispatchLink.SendEvent(to, data);
    }

    /// <summary>Локомотивы станции для машиниста.</summary>
    static object List() => new
    {
        kind = "s_drv_list",
        station = DispatchLink.StationName,
        manual = Manual,
        locos = sim.Trains.Where(t => !t.Leaving && TrainSim.Drivable(t)).OrderBy(t => t.Number).Select(t => new
        {
            n = t.Number, sec = t.Head?.Label ?? "", cat = t.Category, sh = t.Shunting, dir = t.Dir.ToString(),
            loco = Shunting.IsLoco(t), wagons = t.Wagons, step = 2.0,   // [ДОБАВЛЕНО 02.12.2026] step — спидометр машиниста; [ИЗМЕНЕНО 08.12.2026, десятая правка] 2 — без скорости ползунка локомотив идёт как 40 км/ч (секция — за TrainSim.DriverStepSeconds), было sim.StepSeconds   // [ДОБАВЛЕНО 01.12.2026] поезд, поставленный ДСП, — не локомотив
            cab = (t.Driver.Length > 0 ? t.Cab : t.Dir).ToString(), driver = t.Driver, drive = t.Drive, waiting = t.Waiting,
            als = Als(t, out var sig), sig = sig?.Label ?? "", asp = sig == null ? "" : AspectInfo.Short(sig.Aspect),   // [ДОБАВЛЕНО 03.12.2026]
            kmh = t.DriveKmh,   // [ДОБАВЛЕНО 03.12.2026] скорость ползунка (0 — не задана, −1 — ползунок на 0)
            scheme = Where(t).scheme, x = Where(t).x,   // [ДОБАВЛЕНО 03.12.2026, седьмая правка] где на чертеже — лента «Машиниста» едет за локомотивом
            // поезд, поставленный ДСП: прицепить вагоны рядом / отцепить — когда стоит (Shunting.Couple / Uncouple сами проверят)
            couple = Shunting.IsLoco(t) ? Shunting.CanCouple(t) || Shunting.CanAttach(t) : Shunting.Standing(t),
            uncouple = Shunting.IsLoco(t) ? Shunting.CanUncouple(t) : t.Consist.Count > 0 && Shunting.Standing(t),
            consist = t.Consist.Select(w => new { n = w.Number, k = Shunting.KindTitle(w.Kind), p = Shunting.IsPassenger(w) }).ToList(),
        }).ToList(),
    };

    /// <summary>[ДОБАВЛЕНО 03.12.2026] Показание локомотивного светофора (Правила сигнализации п. 2.24):
    /// поездной режим — по ближайшему поездному светофору впереди: зелёный (и жёлтый мигающий) → зелёный, жёлтый или два
    /// жёлтых → жёлтый, запрещающий → красный с жёлтым; проехал запрещающий → красный; впереди светофора нет → белый.
    /// [ИЗМЕНЕНО 25.12.2026] По просьбе преподавателя КЛУБ предупреждает о красном и маневровый локомотив, и о красном маневровом светофоре:
    /// впереди красный — красный с жёлтым, проехал его — красный. Маневровый: разрешающий поездной светофор — как у поездного,
    /// лунно-белый — белый, синий маневровый — смотрит дальше, за него. Было: у маневрового всегда белый; поездной красных маневровых светофоров не видел.
    /// (sig — светофор, по которому показание: TrainSim.CabSignal).</summary>
    /// [ДОБАВЛЕНО 07.12.2026] КЛУБ-У (БИЛ-В) по АЛС-ЕН — сколько блок-участков свободно впереди: открытых поездных светофоров подряд
    /// до первого закрытого: 1 — жёлтый, 2 — жёлтый и зелёный (y1), 3 — жёлтый и два зелёных (y2), 4 и больше —
    /// зелёный — когда ближайший путевой зелёный; жёлтый на путевом — жёлтый. Закрытого впереди не видно (уход со
    /// схемы, упор) — по первому светофору, как раньше.
    static string Als(VirtualTrain t, out RailSignal sig)
    {
        // [ДОБАВЛЕНО 11.12.2026] КЛУБ смотрит туда, куда обращена кабина машиниста: едет назад (против кабины) или стоит, развернув ход
        // назад, — светофоры другого направления не показывает, горит белый
        if (t.Driver.Length > 0 && t.Dir != t.Cab) { sig = null; return "w"; }
        sig = sim.CabSignal(t);   // [ИЗМЕНЕНО 25.12.2026] было SignalAhead(t, !t.Shunting)
        if (t.AlsRed) return "r";   // [ИЗМЕНЕНО 25.12.2026] и у маневрового (было: маневровый — сразу "w")
        if (sig == null) return "w";
        if (t.Shunting && sig.Aspect.ToString() is "White" or "Blue" or "Dark") return "w";   // [ДОБАВЛЕНО 25.12.2026] не красный
        string first = AlsCode(sig.Aspect);
        // жёлтый на путевом (в т. ч. отклонение по стрелке, п. 2.24) — и на локомотивном жёлтый: считаем только при зелёном
        if (first != "g") return first;
        var ahead = sim.SignalsAhead(t, true, 5);   // [ДОБАВЛЕНО 07.12.2026]
        int open = ahead.TakeWhile(s => AlsCode(s.Aspect) != "ry").Count();
        if (open >= ahead.Count) return first;      // закрытого впереди не нашли — по первому
        return open switch { 1 => "y", 2 => "y1", 3 => "y2", _ => "g" };
    }

    /// <summary>Огонь локомотивного светофора для показания путевого: g, y, ry (по имени — у Алгабаса огней больше).</summary>
    public static string AlsCode(Aspect a) => a.ToString() switch
    {
        "Green" or "YellowBlink" or "GreenBlink" or "GreenBlinkYellow" or "YellowGreen" => "g",
        "Yellow" or "TwoYellow" or "TwoYellowTopBlink" => "y",
        _ => "ry",
    };

    /// <summary>Команда машиниста: "" — выполнено, иначе причина; null — не команда машиниста.</summary>
    static string Command(string from, string kind, JsonElement d)
    {
        if (!kind.StartsWith("d_")) return null;
        int n = Int(d, "train");
        var t = sim.Find(n);
        if (t == null) return $"локомотива №{n} нет на станции {DispatchLink.StationName}";
        if (!TrainSim.Drivable(t)) return $"№{n} — поезд по расписанию: его ведут по сигналам";   // [ИЗМЕНЕНО 01.12.2026]
        if (t.Driver.Length > 0 && t.Driver != from) return $"локомотив №{n} ведёт другой машинист";
        if (kind == "d_release")
        {
            if (t.Driver == from) { t.Driver = ""; t.Drive = false; t.ManualWhy = ""; Say($"машинист отпустил локомотив №{n}"); }
            return "";
        }
        if (!Manual) return "ручное управление выключено — включает ДНЦ (или «Параметры» станции)";
        if (t.Driver.Length == 0) { t.Driver = from; t.Cab = t.Dir; Say($"машинист взял локомотив №{n} на {t.Head?.Label}"); }
        string err = null;
        switch (kind)
        {
            case "d_take":
                break;
            case "d_move":
                switch (Str(d, "dir"))
                {
                    case "stop":
                        t.Drive = false;
                        break;
                    case var dir and ("fwd" or "back"):
                        var want = dir == "fwd" ? t.Cab : (t.Cab == Dir.Right ? Dir.Left : Dir.Right);
                        if (t.Dir != want) sim.Reverse(t);
                        t.StopOrder = false;
                        t.Waiting = "";
                        t.ManualWhy = "";   // [ДОБАВЛЕНО 03.12.2026] тронул — причина прошлой остановки уже не та
                        t.Drive = true;
                        break;
                    default:
                        return "неизвестное направление";
                }
                break;
            case "d_couple":
                err = Shunting.CanAttach(t) ? Shunting.AttachToTrain(t) : Shunting.Couple(t);
                if (err == null) t.Drive = false;
                break;
            case "d_uncouple":
                err = Shunting.Uncouple(t, Int(d, "index"));
                break;
            case "d_add":
                err = Shunting.AddWagonToLoco(t, Str(d, "wagon") == "passenger");   // [ИЗМЕНЕНО 02.12.2026] было "kind"
                break;
            case "d_shunt":   // [ДОБАВЛЕНО 03.12.2026] режим маневровый / поездной — машинист, на стоянке
            {
                // [ДОБАВЛЕНО 03.12.2026, седьмая правка] тип локомотива (маневровый CKD6E / поездной ТЭ33А) выбирает ДСП — ПКМ по поезду на схеме
                // станции (TrainSim.SetShunting). Было: машинист переключал сам, на стоянке.
                if (t.Shunting == Bool(d, "shunting")) break;
                return "тип локомотива (маневровый / поездной) выбирает ДСП";
            }
            case "d_speed":   // [ДОБАВЛЕНО 03.12.2026] скорость — ползунок машиниста
                // [ИЗМЕНЕНО 03.12.2026, четвёртая правка] до 0 (было — от 5): 0 — локомотив стоит (−1, см. TrainSim)
                // [ИЗМЕНЕНО 03.12.2026, шестая правка] предел — по типу локомотива: маневровый 80, поездной 120 (было 80)
                t.DriveKmh = Int(d, "kmh") <= 0 ? -1 : Math.Clamp(Int(d, "kmh"), 5, TrainSim.MaxKmh(t));
                break;
            case "d_remove":
                err = Shunting.RemoveWagonFromLoco(t, d.TryGetProperty("index", out var ie) && ie.TryGetInt32(out var iv) ? iv : -1);
                break;
            default:
                return null;
        }
        il.NotifyChanged();
        Changed?.Invoke();
        return err ?? "";
    }

    static void Say(string m) => il.Say("Машинист: " + m, LogKind.Train);

    static string Str(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    static bool Bool(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.True;
    static int Int(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var x) ? x : 0;
}
