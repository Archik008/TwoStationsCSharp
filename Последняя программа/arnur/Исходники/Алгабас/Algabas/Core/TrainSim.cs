namespace StationApp.Core;

// =====================================================================
//  ВИРТУАЛЬНЫЕ ПОЕЗДА
//  Поезд "едет" по участкам: занимает их и освобождает. Останавливается
//  перед запрещающим светофором, перед стрелкой без контроля или не по
//  маршруту, перед занятым участком и у упора тупика.
//  Нужен, чтобы показывать всю логику без макета (например, специалистам).
//
//  [ДОБАВЛЕНО 20.10.2026, правки преподавателя] У поезда есть РЕЖИМ и его можно РАЗВЕРНУТЬ:
//   • поездной — едет по поездным показаниям (жёлтый, зелёный, пригласительный); перед лунно-белым стоит;
//   • маневровый — едет только на лунно-белый; на перегон и в тоннель не уходит.
//  Режим и разворот — ПКМ по поезду на схеме (SetShunting, Reverse).
// =====================================================================

/// <summary>Куда поезд попадёт из участка при движении в направлении dir.</summary>
public class TrackStep
{
    public TrackSection Section;       // следующий участок (null — уход со схемы или упор)
    public Dir Dir;                    // направление после шага (в петле разворачивается)
    public RailSignal Signal;          // светофор на границе (если есть)
    public bool Exit;                  // поезд уходит со схемы (на соседнюю станцию)
    public string ExitName = "";
    public bool Buffer;                // упор тупика
    /// <summary>[ДОБАВЛЕНО 03.12.2026] Стрелка с пошёрстного направления стоит не по ходу: по рельсам на участок не
    /// въехать. Шаг есть (перед закрытым светофором поезд стоит у светофора, как раньше), но проехать границу нельзя —
    /// только взрезом (поезд по маршруту, отказ тормозов). Было: машинист в ручном режиме (светофоры не смотрит)
    /// заезжал на стрелку, стоящую на другой путь, — «не по рельсам».</summary>
    public bool OffRails;
    /// <summary>[ДОБАВЛЕНО 08.12.2026, девятая правка] Шаг только для машиниста в ручном режиме (светофоры не смотрит, едет
    /// куда идут рельсы): за входной светофор на перегон без маршрута отправления, по пути навстречу. Остальным поездам —
    /// как раньше: дальше хода нет.</summary>
    public bool ManualOnly;
}

/// <summary>Топология схемы: следующий шаг или null (дальше хода нет — стрелка не так).</summary>
public delegate TrackStep NextStep(TrackSection from, Dir dir);

public class VirtualTrain
{
    public int Number;
    public Dir Dir;
    /// <summary>[ДОБАВЛЕНО 20.10.2026] Маневровый состав (едет на лунно-белый), иначе поездной.</summary>
    public bool Shunting;
    public string ModeText => Shunting ? "маневровый" : "поездной";
    public readonly List<TrackSection> Cells = new();   // [0] — голова
    public double Timer;
    /// <summary>[ДОБАВЛЕНО 11.12.2026] Голова дошла до конца этого участка и дальше не проехала (светофор, стрелка, занято…):
    /// стоит у его выходного конца. Сменилась голова — уже не так (AtEnd). Для положения поезда внутри участка (TrainSim.Progress).</summary>
    public TrackSection EndAt;
    public bool AtEnd => EndAt != null && EndAt == Head;
    /// <summary>[ДОБАВЛЕНО 11.12.2026] Где ярлык был нарисован в прошлый раз (TrainSim.AnyMoved).</summary>
    public (TrackSection, double) Shown;
    public bool Leaving;
    public string Waiting = "";                          // почему стоит
    public TrackSection Head => Cells.Count > 0 ? Cells[0] : null;

    /// <summary>[ДОБАВЛЕНО 20.10.2026, этап 3] Неисправности подвижной единицы (Core/Faults.cs):
    /// двигатель — стоит; тормоза — не останавливается у запрещающего; сход — стоит, участки заняты; негабарит — только сведения.</summary>
    public bool FaultEngine, FaultBrakes, Derailed, OutOfGauge;

    /// <summary>[ДОБАВЛЕНО 21.10.2026, этап 6] У машиниста ключ-жезл этого перегона (Core/Panel.cs).</summary>
    public DirectionLine KeyLine;

    // ---- [ДОБАВЛЕНО 23.10.2026, этап 4] поезд как объект, радиосвязь, бланки (Core/Radio.cs) ----
    /// <summary>Индекс поезда «6762-076-6762», категория (SchedPoints.Categories), особые отметки.</summary>
    public string Index = "";
    public string Category = "грузовой";
    public bool Long, Heavy, Oversize;
    /// <summary>Длина в условных вагонах (0 — не задана).</summary>
    public int Wagons;
    /// <summary>«Остановка» по радиосвязи: стоит, пока ДСП не скажет «Продолжить».</summary>
    public bool StopOrder;
    /// <summary>«Осаживание»: сколько участков ещё проехать назад.</summary>
    public int BackSteps;
    /// <summary>«Сократить стоянку»: стоянка по расписанию отменена.</summary>
    public bool ShortStop;
    /// <summary>Предупреждение на поезд: не быстрее, км/ч (0 — нет).</summary>
    public int SpeedLimit;
    /// <summary>«Указание» (регистрируемый приказ): проследовать один запрещающий светофор — текст приказа.</summary>
    public string PermitOnce = "";
    /// <summary>Бланк разрешения (ДУ-50/52/54/56/64): проследовать запрещающий выходной — вид бланка.</summary>
    public string PermitExit = "";
    /// <summary>По перегону — не по сигналам автоблокировки (ДУ-50, ДУ-56, ДУ-64).</summary>
    public bool IgnoreAutoSignals;
    /// <summary>Машинист предупреждён о действующих предупреждениях (ДУ-61 или по радиосвязи).</summary>
    public bool Warned;
    public bool Passenger => SchedPoints.IsPassenger(Category);

    // ---- [ДОБАВЛЕНО 23.10.2026, этап 7] вагоны и маневровая работа (Core/Shunting.cs) ----
    /// <summary>Натурный лист: вагоны от локомотива по порядку.</summary>
    public readonly List<Wagon> Consist = new();
    /// <summary>Вагоны без локомотива (отцеплены на пути): сами не двигаются, должны быть закреплены башмаками.</summary>
    public bool NoLoco;
    /// <summary>Поезд сформирован на станции и предъявлен к осмотру / осмотрен (ПТО).</summary>
    public bool FormedHere, InspectAsked, Inspected;
    /// <summary>[ДОБАВЛЕНО 26.11.2026] Вагоны состава впереди локомотива (толкает), иначе сзади (тянет). Разворот меняет.</summary>
    public bool WagonsAhead;
    /// <summary>[ДОБАВЛЕНО 26.11.2026] Отцепленные вагоны на одном участке с локомотивом: этот локомотив
    /// не проедет сквозь них в сторону LeftDir (там вагоны) — стоит, можно сцепить.</summary>
    public VirtualTrain LeftBy;
    public Dir LeftDir;
    /// <summary>[ДОБАВЛЕНО 27.11.2026] Состав ограждён (осмотр, Core/Shunting.cs): не трогается, маршрут на его участок не задаётся.</summary>
    public bool Fenced;
    /// <summary>[ДОБАВЛЕНО 01.12.2026] Ручное управление (машинист, Core/Driver.cs): кто ведёт (имя программы «Машинист»
    /// на сервере, пусто — никто), едет ли (до «Стоп» или препятствия), куда смотрит кабина («вперёд» — туда).</summary>
    public string Driver = "";
    public bool Drive;
    /// <summary>[ДОБАВЛЕНО 03.12.2026] Почему локомотив машиниста встал сам (стрелка не по ходу, вагоны, упор…): эта
    /// причина и остаётся в Waiting, пока машинист снова не тронет. Было — сразу «ждёт машиниста», и машинист не
    /// видел, почему встал. "" — встал по «Стоп» (или едет).</summary>
    public string ManualWhy = "";
    /// <summary>[ДОБАВЛЕНО 18.12.2026] Поезд по сигналам взрезал эту стрелку и встал на её секции — стоит, пока стрелку не восстановят (CutStop).</summary>
    public RailSwitch CutHold;
    public Dir Cab;
    /// <summary>[ДОБАВЛЕНО 01.12.2026] Поставлен вручную (ДСП, преподаватель — TrainSim.Spawn), не по расписанию: в ручном
    /// режиме его, как и локомотив, ведёт машинист.</summary>
    public bool Placed;
    /// <summary>[ДОБАВЛЕНО 03.12.2026] Локомотивный светофор (машинист, Core/Driver.cs): поезд проехал светофор
    /// с запрещающим показанием — на локомотивном красный, пока не проедет следующий поездной светофор.</summary>
    public bool AlsRed;
    /// <summary>[ДОБАВЛЕНО 03.12.2026] Скорость, которую задал машинист ползунком, км/ч (0 — не задана: участок за
    /// StepSeconds, как раньше). 40 км/ч — участок за StepSeconds, 80 — вдвое быстрее, 20 — вдвое медленнее.
    /// [ДОБАВЛЕНО 03.12.2026, четвёртая правка] −1 — машинист опустил ползунок до 0: локомотив стоит, ход («Вперёд» /
    /// «Назад») не сбрасывается — прибавит скорость, и поедет. Не 0: 0 — «не задана» (и у станций прежних версий).</summary>
    public int DriveKmh;
}

/// <summary>[ДОБАВЛЕНО 23.10.2026, этап 7] Вагон: номер (первая цифра — род), гружёный / порожний, куда (ПНП станции или транзит).</summary>
public class Wagon
{
    public string Number { get; set; } = "";
    /// <summary>кр — крытый, пл — платформа, пв — полувагон, цс — цистерна, пр — прочий.</summary>
    public string Kind { get; set; } = "пр";
    public bool Loaded { get; set; }
    /// <summary>ПНП назначения на этой станции (местный вагон), пусто — транзитный.</summary>
    public string Dest { get; set; } = "";
    /// <summary>Грузовая операция на ПНП пройдена.</summary>
    public bool Done { get; set; }
    /// <summary>Под вагоном тормозной башмак.</summary>
    public bool Shoe { get; set; }
    public string State => Done ? "после грузовой операции" : Dest.Length > 0 ? $"местный, на ПНП «{Dest}»" : "транзит";
    public override string ToString() => $"{Number} {Kind} {(Loaded ? "гружёный" : "порожний")}";
}

public class TrainSim
{
    readonly Interlocking il;
    readonly NextStep next;

    public readonly List<VirtualTrain> Trains = new();
    /// <summary>Секунд на проход одного участка.</summary>
    public double StepSeconds = 2.0;
    /// <summary>Длина поезда в участках.</summary>
    public int Length = 2;
    /// <summary>[ДОБАВЛЕНО 01.12.2026] Ручной режим (задаёт ДНЦ для всех станций или «Параметры»): локомотивы ведёт машинист —
    /// сами не трогаются, светофоры не проверяют, могут уйти на перегон и к соседу. Поезда — как раньше, по сигналам.</summary>
    public bool ManualLocos;
    public bool IsManual(VirtualTrain t) => ManualLocos && Drivable(t);
    /// <summary>[ДОБАВЛЕНО 03.12.2026] Секунд на участок у локомотива машиниста: по скорости ползунка (40 км/ч — DriverStepSeconds).
    /// [ИЗМЕНЕНО 08.12.2026, десятая правка] было 40 км/ч — StepSeconds (2 с, как у поездов по сигналам)</summary>
    // [ИЗМЕНЕНО 14.12.2026] делится на DriverSpeedX — множитель ДНЦ
    public double ManualStep(VirtualTrain t) => (t.DriveKmh > 0 ? DriverStepSeconds * 40.0 / Math.Clamp(t.DriveKmh, 5, MaxKmh(t)) : DriverStepSeconds) / DriverSpeedX;   // [ИЗМЕНЕНО 03.12.2026, шестая правка] было до 80
    /// <summary>[ДОБАВЛЕНО 14.12.2026] Во сколько раз быстрее идёт по схеме локомотив машиниста (1 — как в «движение_машиниста.txt»;
    /// 2 — вдвое быстрее). Задаёт ДНЦ для всех станций (d_mode {speedx}, Core/Driver.cs). Спидометр машиниста не меняется.</summary>
    public double DriverSpeedX = 1;

    // [ДОБАВЛЕНО 11.12.2026] Движение внутри участка. Timer — сколько участка пройдено: у локомотива машиниста — путь (в секундах хода
    // при 40 км/ч, из DriverStepSeconds), у поезда по сигналам — время (из StepSeconds). Остановился посреди участка — Timer
    // сохраняется (было — сбрасывался в 0, и поезд «возвращался» к началу участка). Не проехал дальше — стоит у конца участка (EndAt).
    // Положение рисует схема станции (Ui/SchemePanel.cs) — его же видят ДНЦ и «Машинист»: они показывают кадры схемы станции.
    /// <summary>Сколько Timer на весь участок у этого поезда.</summary>
    public double StepLen(VirtualTrain t) => IsManual(t) ? DriverStepSeconds : StepSeconds;   // [ИЗМЕНЕНО 17.12.2026] было StepSeconds * SpeedFactor — см. Tick
    /// <summary>[ДОБАВЛЕНО 17.12.2026] Во сколько раз медленнее идёт поезд по сигналам (предупреждения, Core/Radio.cs), не меньше 0,01.</summary>
    double Slow(VirtualTrain t) => Math.Max(0.01, SpeedFactor?.Invoke(t) ?? 1);
    /// <summary>Где голова поезда на своём участке: 0 — въехала, 1 — у выходного конца (по направлению движения).</summary>
    public double Progress(VirtualTrain t)
    {
        if (t.Leaving || t.AtEnd) return 1;
        double len = StepLen(t);
        return len > 0 ? Math.Clamp(t.Timer / len, 0, 1) : 0;
    }
    /// <summary>[ДОБАВЛЕНО 17.12.2026] Светофор в конце участка головы (попутный), перед которым поезд стоит или встанет —
    /// он для поезда закрыт; null — такого нет. По нему схема ставит ярлык поезда перед огнями, а не на них.</summary>
    public RailSignal SignalToStopAt(VirtualTrain t)
    {
        if (t == null || t.Leaving || t.Head == null) return null;
        TrackStep step;
        try { step = next(t.Head, t.Dir); } catch { return null; }
        if (step?.Signal == null || step.Signal.Dir != t.Dir) return null;
        bool standing = t.AtEnd || t.Waiting.Length > 0;
        return standing || SignalStop(t, step) != null ? step.Signal : null;
    }
    /// <summary>Поезда сдвинулись с прошлого вызова (ярлыки на схеме двигаются — перерисовать). Помнит положение в VirtualTrain.Shown.</summary>
    public bool AnyMoved()
    {
        bool moved = false;
        foreach (var t in Trains)
        {
            var now = (t.Head, Math.Round(Progress(t), 3));
            if (now != t.Shown) { t.Shown = now; moved = true; }
        }
        return moved;
    }

    // [ДОБАВЛЕНО 08.12.2026, десятая правка] Секунд на секцию (участок) у локомотива машиниста при 40 км/ч — из файла
    // «движение_машиниста.txt» рядом с программой (нет файла — создаётся со значением по умолчанию 30). 80 км/ч — вдвое
    // быстрее, 20 — вдвое медленнее. Файл перечитывается, когда его сохранили (проверка раз в 2 с), — перезапуск не нужен.
    // Поезда по сигналам — как раньше (StepSeconds, «Скорость имитации» на панели станции).
    public const double DriverStepDefault = 30;
    public const string DriverStepFile = "движение_машиниста.txt";
    const string DriverStepKey = "секунд_на_секцию_при_40";
    double driverStep = -1;
    DateTime driverStepChecked = DateTime.MinValue, driverStepFileTime = DateTime.MinValue;

    /// <summary>Секунд на секцию у локомотива машиниста при 40 км/ч (из «движение_машиниста.txt»).</summary>
    public double DriverStepSeconds
    {
        get
        {
            var now = DateTime.UtcNow;
            if (driverStep > 0 && (now - driverStepChecked).TotalSeconds < 2) return driverStep;
            driverStepChecked = now;
            string path = Path.Combine(AppContext.BaseDirectory, DriverStepFile);
            try
            {
                if (!File.Exists(path))
                    File.WriteAllText(path,
                        "# Движение локомотива машиниста (программа «Машинист», ручное управление).\r\n" +
                        "# Сколько секунд локомотив проходит одну секцию (участок) при скорости 40 км/ч.\r\n" +
                        "# Быстрее — меньше: 80 км/ч — вдвое меньше, 20 км/ч — вдвое больше. Дробное — через точку или запятую.\r\n" +
                        "# Изменили и сохранили — программа подхватит сама через пару секунд.\r\n" +
                        $"{DriverStepKey} = {DriverStepDefault}\r\n", new System.Text.UTF8Encoding(true));
                var time = File.GetLastWriteTimeUtc(path);
                if (driverStep > 0 && time == driverStepFileTime) return driverStep;
                driverStepFileTime = time;
                double v = DriverStepDefault;
                foreach (var raw in File.ReadAllLines(path))
                {
                    var line = raw.Trim();
                    if (line.StartsWith('#') || !line.Contains('=')) continue;
                    var kv = line.Split('=', 2);
                    if (kv[0].Trim() != DriverStepKey) continue;
                    if (double.TryParse(kv[1].Trim().Replace(',', '.'), System.Globalization.NumberStyles.Float,
                                        System.Globalization.CultureInfo.InvariantCulture, out var s) && s > 0)
                        v = Math.Clamp(s, 0.2, 3600);
                }
                driverStep = v;
            }
            catch
            {
                if (driverStep <= 0) driverStep = DriverStepDefault;   // папка только для чтения и т. п.
            }
            return driverStep;
        }
    }

    /// <summary>[ДОБАВЛЕНО 03.12.2026, шестая правка] Предельная скорость локомотива машиниста по типу: маневровый —
    /// тепловоз CKD6E, до 80 км/ч; поездной — ТЭ33А, до 120 км/ч.</summary>
    public static int MaxKmh(VirtualTrain t) => t.Shunting ? 80 : 120;
    /// <summary>[ДОБАВЛЕНО 01.12.2026] Кого может вести машинист: локомотив (маневровый, категория «локомотив») или поезд,
    /// поставленный ДСП вручную (Placed). Поезда по расписанию — нет.</summary>
    public static bool Drivable(VirtualTrain t) => t != null && !t.NoLoco && (t.Shunting || t.Category == "локомотив" || t.Placed);
    /// <summary>[ДОБАВЛЕНО 26.11.2026, третья правка] Подсекции: сколько единиц (локомотив, вагон) помещается на участке —
    /// по его длине на схеме (SectionSlots, задаёт ModelHost через Ui/ShuntUi.SlotsByGeometry). Вагон не занимает участок
    /// целиком: к нему на тот же участок может заехать маневровый (например, в тупике), если хватает длины.
    /// Slots — если длина участка неизвестна (участка нет на схеме).</summary>
    public int Slots = 4;
    public Func<TrackSection, int> SectionSlots;
    public int Capacity(TrackSection s) => SectionSlots?.Invoke(s) is int n && n > 0 ? n : Slots;
    /// <summary>[ДОБАВЛЕНО 27.11.2026] Сколько подсекций занимает локомотив (окно «Параметры», Ui/UiSettings.cs).</summary>
    public int LocoSlots = 1;
    int counter;
    /// <summary>[ДОБАВЛЕНО 17.12.2026] Номер поставленного поезда начинается с текущего года: 2026 → 2026001, 2026002…</summary>
    /// <summary>[ДОБАВЛЕНО 22.12.2026] С какого номера (чётное) считает эта станция: соседи передают поезда друг другу — номера не должны совпасть.</summary>
    public int NumberFrom;
    static int YearBase => DateTime.Now.Year * 1000;

    /// <summary>[ДОБАВЛЕНО 12.10.2026] Поезд уходит со схемы (на соседнюю станцию): поезд, участок, с которого
    /// уходит, шаг топологии. Связь диспетчеров передаёт такой поезд соседу.</summary>
    public event Action<VirtualTrain, TrackSection, TrackStep> Exited;
    /// <summary>[ДОБАВЛЕНО 22.12.2026] Почему поезд не может уйти с участка за край схемы (у соседа занято), null — может.</summary>
    public Func<VirtualTrain, TrackSection, string> HoldExit;
    /// <summary>[ДОБАВЛЕНО 20.10.2026, этап 3] Поезд проехал светофор с запрещающим показанием (отказ тормозов).</summary>
    public event Action<VirtualTrain, RailSignal> PassedAtDanger;
    /// <summary>[ДОБАВЛЕНО 10.12.2026] Машинист в ручном режиме проехал светофор, у которого поезд по сигналам встал бы (запрещающий;
    /// маневровому — не лунно-белый): программа его не держит — решает человек, а нарушение записывается (Core/Driver.cs).
    /// Аргументы: состав, светофор, почему встал бы.</summary>
    public event Action<VirtualTrain, RailSignal, string> DriverPassedAtDanger;
    /// <summary>[ДОБАВЛЕНО 17.12.2026, третья правка] Машинист в ручном режиме взрезал стрелку (поехал на неё, когда она стоит не по ходу):
    /// программа не держит — решает человек, а нарушение записывается (Core/Driver.cs).</summary>
    public event Action<VirtualTrain, RailSwitch> DriverCutSwitch;
    /// <summary>[ДОБАВЛЕНО 22.10.2026, этап 5] Почему поезд должен стоять (стоянка по расписанию, Core/Schedule.cs), null — может ехать.</summary>
    public Func<VirtualTrain, string> Hold;

    // ---- [ДОБАВЛЕНО 23.10.2026, этап 4] правила движения из Core/Radio.cs ----
    /// <summary>Во сколько раз медленнее (предупреждения): 1 — как обычно.</summary>
    public Func<VirtualTrain, double> SpeedFactor;
    /// <summary>Можно ли проехать запрещающий светофор (приказ, бланк) — true: можно, разрешение использовано.</summary>
    public Func<VirtualTrain, TrackStep, bool> Permit;
    /// <summary>Почему нельзя вступить на участок («окно»), null — можно.</summary>
    public Func<VirtualTrain, TrackSection, string> Blocked;
    /// <summary>[ДОБАВЛЕНО 24.12.2026] Схема из файла: на какой участок поезд уходит с этого участка, как стрелки стоят сейчас, — даже если
    /// там стрелка не по ходу и ехать нельзя (next тогда даёт null). null — путь обрывается ещё на самом участке. Не задано — схема не умеет.</summary>
    public Func<TrackSection, Dir, TrackSection> Toward;
    /// <summary>Поезд появился на схеме (номер, категория по умолчанию).</summary>
    public event Action<VirtualTrain> Spawned;
    /// <summary>Поезд закончил осаживание.</summary>
    public event Action<VirtualTrain> BackedUp;
    /// <summary>Куда поезд попадёт из участка (без проверок) — соседний участок для номера поезда на макете.</summary>
    public TrackStep Peek(TrackSection from, Dir dir) => next(from, dir);

    /// <summary>[ДОБАВЛЕНО 03.12.2026, пятая правка] Соседний участок по рельсам: null, если стрелка между ними стоит не
    /// по ходу (OffRails). Для сцепки — сквозь стрелку на другой путь вагоны не сцепляются.</summary>
    public TrackStep PeekRails(TrackSection from, Dir dir) => next(from, dir) is { OffRails: false } s ? s : null;
    public void OnSpawned(VirtualTrain t) => Spawned?.Invoke(t);

    public TrainSim(Interlocking interlocking, NextStep topology)
    {
        il = interlocking;
        next = topology;
    }

    /// <summary>[ДОБАВЛЕНО 12.10.2026] Принять поезд от соседней станции: он появляется на общем участке
    /// перегона с тем же номером. Занятость этого участка соседом (RemoteOcc) не мешает — это он и есть.</summary>
    public VirtualTrain SpawnFromNeighbor(TrackSection at, Dir dir, int number, string from)
    {
        if (at.TrainCount > 0)
        {
            il.Say($"Поезд №{number} от станции {from} не принят: на участке {at.Label} уже стоит поезд", LogKind.Refuse);
            return null;
        }
        var t = new VirtualTrain { Number = number, Dir = dir };
        t.Cells.Add(at);
        at.TrainCount++;
        Trains.Add(t);
        Spawned?.Invoke(t);   // [ДОБАВЛЕНО 23.10.2026, этап 4]
        il.Say($"Поезд №{t.Number} прибыл от станции {from} на участок {at.Label} ({(dir == Dir.Right ? "→" : "←")})", LogKind.Train);
        il.ComputeAspects();
        il.NotifyChanged();
        return t;
    }

    // [ИЗМЕНЕНО 26.11.2026, третья правка] joinWagons — локомотив на участок к отцепленным вагонам, если есть свободная подсекция
    public VirtualTrain Spawn(TrackSection at, Dir dir, bool shunting = false, bool joinWagons = false)
    {
        if (at.Occupied && !(joinWagons && OnlyWagons(at) && SlotsFree(at) >= LocoSlots))
        {
            il.Say($"Нельзя поставить поезд: участок {at.Label} занят", LogKind.Refuse);
            return null;
        }
        var t = new VirtualTrain { Number = YearBase + NumberFrom + ++counter * 2 - (dir == Dir.Right ? 0 : 1), Dir = dir, Shunting = shunting, Placed = true };   // [ИЗМЕНЕНО 01.12.2026] Placed; [ИЗМЕНЕНО 17.12.2026] номер — с текущего года
        // чётные номера — чётное направление (→), нечётные — нечётное (←), как на ЖД
        // [ДОБАВЛЕНО 17.12.2026] номер начинается с года: 2026002, 2026001, 2026004… (2026000 — чётное, чётность сохраняется)
        t.Cells.Add(at);
        at.TrainCount++;
        Trains.Add(t);
        Spawned?.Invoke(t);   // [ДОБАВЛЕНО 23.10.2026, этап 4]
        il.Say($"Поезд №{t.Number} ({t.ModeText}) появился на участке {at.Label} ({(dir == Dir.Right ? "→" : "←")})", LogKind.Train);
        il.NotifyChanged();
        return t;
    }

    /// <summary>[ДОБАВЛЕНО 26.11.2026, третья правка] Сколько подсекций участка занято: отцепленные вагоны — по вагону,
    /// локомотив, целиком стоящий на участке, — он и его вагоны, поезд на нескольких участках — весь участок.</summary>
    public int SlotsUsed(TrackSection s)
    {
        int n = 0;
        foreach (var t in Trains.Where(t => t.Cells.Contains(s)))
            n += t.NoLoco ? t.Consist.Count : t.Cells.Count == 1 ? LocoSlots + t.Consist.Count : Capacity(s);   // [ИЗМЕНЕНО 27.11.2026] LocoSlots
        return n;
    }

    public int SlotsFree(TrackSection s) => Math.Max(0, Capacity(s) - SlotsUsed(s));

    /// <summary>[ДОБАВЛЕНО 26.11.2026, третья правка] На участке только отцепленные вагоны (ни поезда, ни ручной / ложной
    /// занятости, ни датчика, ни соседа).</summary>
    public bool OnlyWagons(TrackSection s) =>
        s.TrainCount > 0 && !s.ManualOcc && !s.FaultOcc && !s.HwOcc && !s.RemoteOcc &&
        Trains.Where(t => t.Cells.Contains(s)).All(t => t.NoLoco);

    /// <summary>[ДОБАВЛЕНО 27.11.2026] Может ли маневровый t заехать с участка from на занятый участок s и встать там у тех,
    /// кто на нём стоит (их список; null — нельзя, стоит перед участком, как раньше): отцепленные вагоны — если хватает
    /// подсекций; стоящий поезд, целиком на этом участке и хвостом к нам, — всегда (заезд на путь к хвосту поезда).</summary>
    List<VirtualTrain> JoinAt(VirtualTrain t, TrackSection from, TrackSection s)
    {
        // [ИЗМЕНЕНО 30.11.2026] и локомотив в поездном режиме (категория «локомотив»), как Shunting.IsLoco
        if (s.TrainCount == 0 || !(t.Shunting || t.Category == "локомотив") || t.NoLoco || s.ManualOcc || s.FaultOcc || s.HwOcc || s.RemoteOcc) return null;
        var here = Trains.Where(x => x != t && x.Cells.Contains(s)).ToList();
        bool train = false;
        foreach (var x in here)
        {
            if (x.NoLoco) continue;
            if (x.Fenced) return null;   // [ДОБАВЛЕНО 27.11.2026] к ограждённому составу не подъезжают
            // [ИЗМЕНЕНО 27.11.2026] хвостом к нам — поезд направлен туда же, куда едем (было: шаг назад от поезда,
            // а на перегоне назад хода по топологии нет — поезд считался головой к нам)
            bool tail = (x.StopOrder || x.Waiting.Length > 0) && !x.Leaving && x.Cells.Count == 1 && x.Dir == t.Dir;
            if (!tail) return null;
            train = true;
        }
        return train || SlotsFree(s) >= LocoSlots + (t.WagonsAhead ? t.Consist.Count : 0) ? here : null;
    }

    /// <summary>Поезд, который стоит (или частично стоит) на участке, — для ПКМ по схеме.</summary>
    public VirtualTrain At(TrackSection s) => Trains.FirstOrDefault(t => !t.Leaving && t.Cells.Contains(s));

    /// <summary>[ДОБАВЛЕНО 20.10.2026, этап 3] Поезд по номеру (null — нет на схеме или уходит).</summary>
    public VirtualTrain Find(int number) => Trains.FirstOrDefault(t => !t.Leaving && t.Number == number);

    /// <summary>[ДОБАВЛЕНО 20.10.2026] Развернуть поезд: голова и хвост меняются местами, направление — на обратное.
    /// [ИЗМЕНЕНО 26.11.2026, третья правка] Это СМЕНА НАПРАВЛЕНИЯ движения (развернуть поезд физически нельзя):
    /// у каждого поезда своя, локомотив остаётся у своего конца состава — тянул вагоны, теперь толкает (WagonsAhead).</summary>
    public bool Reverse(VirtualTrain t)
    {
        if (t.Leaving)
        {
            il.Say($"Поезд №{t.Number} уже уходит со схемы — сменить направление нельзя", LogKind.Refuse);
            return false;
        }
        bool wasEnd = t.AtEnd;   // [ДОБАВЛЕНО 11.12.2026] до смены головы
        t.Cells.Reverse();
        t.Dir = t.Dir == Dir.Right ? Dir.Left : Dir.Right;
        if (t.Consist.Count > 0) t.WagonsAhead = !t.WagonsAhead;   // [ДОБАВЛЕНО 26.11.2026]
        t.AlsRed = false;   // [ДОБАВЛЕНО 03.12.2026] другая кабина — локомотивный светофор снова по светофору впереди
        // [ИЗМЕНЕНО 11.12.2026] положение на участке — то же место, но считается с другой стороны (было t.Timer = 0 — поезд
        // «перескакивал» к началу участка). Стоял у конца участка — теперь у его начала по новому ходу
        t.Timer = wasEnd ? 0 : Math.Max(0, StepLen(t) - t.Timer);
        t.EndAt = null;
        // [ИЗМЕНЕНО 30.11.2026] стоял — так и стоит до следующего шага (было: причина стиралась, и 2 с поезд считался
        // движущимся — «Отцепиться» отвечало «состав движется»)
        t.Waiting = t.Waiting.Length > 0 ? $"стоит на {t.Head?.Label}" : "";
        il.Say($"Поезд №{t.Number} сменил направление: теперь едет {(t.Dir == Dir.Right ? "→" : "←")}", LogKind.Train);
        il.NotifyChanged();
        return true;
    }

    /// <summary>[ДОБАВЛЕНО 20.10.2026] Сменить режим поезда: поездной / маневровый.</summary>
    public void SetShunting(VirtualTrain t, bool shunting)
    {
        if (t.Shunting == shunting) return;
        t.Shunting = shunting;
        t.Waiting = t.Waiting.Length > 0 ? $"стоит на {t.Head?.Label}" : "";   // [ИЗМЕНЕНО 30.11.2026] как в Reverse
        // [ДОБАВЛЕНО 03.12.2026, седьмая правка] тип локомотива машиниста выбирает ДСП (ПКМ по поезду): локомотив, который ведёт машинист, в поездном
        // остаётся у него (TrainSim.Drivable), скорость — не выше предела типа (маневровый CKD6E — 80 км/ч).
        // Было — в команде машиниста d_shunt (Core/Driver.cs), теперь машинист тип не меняет.
        if (!shunting && ManualLocos && t.Driver.Length > 0) t.Placed = true;
        if (t.DriveKmh > MaxKmh(t)) t.DriveKmh = MaxKmh(t);
        il.Say($"Поезд №{t.Number}: режим — {t.ModeText}", LogKind.Train);
        il.NotifyChanged();
    }

    /// <summary>[ДОБАВЛЕНО 27.11.2026] Убрать со схемы один поезд (ПКМ по поезду): участки освобождаются.</summary>
    public void Remove(VirtualTrain t)
    {
        if (!Trains.Remove(t)) return;
        foreach (var c in t.Cells) c.TrainCount = Math.Max(0, c.TrainCount - 1);
        foreach (var x in Trains.Where(x => x.LeftBy == t)) x.LeftBy = null;
        il.Say($"Поезд №{t.Number} убран со схемы", LogKind.Train);
        il.ComputeAspects();
        il.NotifyChanged();
    }

    public void RemoveAll()
    {
        foreach (var t in Trains)
            foreach (var c in t.Cells) c.TrainCount = Math.Max(0, c.TrainCount - 1);
        if (Trains.Count > 0) il.Say("Все виртуальные поезда убраны", LogKind.Train);
        Trains.Clear();
        il.NotifyChanged();
    }

    public void Tick(double dt)
    {
        foreach (var t in Trains.ToList())
        {
            // [ИЗМЕНЕНО 11.12.2026] на стоянке Timer (место на участке) не сбрасывается — поезд стоит, где остановился (было t.Timer = 0)
            if ((t.FaultEngine || t.Derailed) && !t.Leaving)
            {
                t.Waiting = $"стоит на {t.Head?.Label}";   // дежурный узнаёт причину от машиниста
                continue;
            }
            if (t.NoLoco)   // [ДОБАВЛЕНО 23.10.2026, этап 7] отцепленные вагоны сами не едут
            {
                t.Waiting = $"вагоны без локомотива на {t.Head?.Label}";
                continue;
            }
            if (t.Fenced && !t.Leaving)   // [ДОБАВЛЕНО 27.11.2026] ограждён для осмотра — стоит
            {
                Wait(t, $"стоит на {t.Head?.Label}: состав ограждён (осмотр) — снимите ограждение");
                continue;
            }
            if (IsManual(t) && !t.Leaving)   // [ДОБАВЛЕНО 01.12.2026] ручное управление: едет только по команде машиниста
            {
                if (!t.Drive || t.StopOrder)
                {
                    Wait(t, t.StopOrder ? $"стоит на {t.Head?.Label}: остановлен дежурным по радиосвязи"
                                        : t.ManualWhy.Length > 0 ? t.ManualWhy   // [ДОБАВЛЕНО 03.12.2026]
                                        : $"стоит на {t.Head?.Label}: ручное управление — ждёт машиниста");
                    continue;
                }
                if (t.DriveKmh < 0)   // [ДОБАВЛЕНО 03.12.2026, четвёртая правка] скорость 0 — стоит с включённым ходом
                {
                    Wait(t, $"стоит на {t.Head?.Label}: скорость 0 км/ч");
                    continue;
                }
                // [ДОБАВЛЕНО 11.12.2026] стоял у конца участка (дальше не пускало) и снова тронулся — сразу пробует проехать дальше
                if (t.AtEnd) t.Timer = DriverStepSeconds;
                // [ИЗМЕНЕНО 10.12.2026] Timer — пройденная часть секции (в секундах хода при 40 км/ч), а не время: скорость меняется на ходу
                // (инерция пульта с рычагами в «Машинисте»), секция проходится по пройденному пути. Было: t.Timer += dt и порог ManualStep(t) —
                // после торможения порог рос, и почти пройденная секция будто начиналась заново
                else t.Timer += dt * DriverStepSeconds / ManualStep(t);
                if (t.Timer + 1e-6 < DriverStepSeconds) continue;   // [ИЗМЕНЕНО 03.12.2026] скорость — ползунком машиниста
                t.Timer = 0;
                var before = t.Head;
                Advance(t);
                if (!t.Leaving && t.Head == before) { t.Drive = false; t.ManualWhy = t.Waiting; t.EndAt = t.Head; }   // препятствие — встал у конца участка; машинисту снова «Вперёд» / «Назад»
                continue;
            }
            if (t.CutHold != null && !t.Leaving)   // [ДОБАВЛЕНО 18.12.2026] встал после взреза — до восстановления стрелки
            {
                if (t.CutHold.Cut)
                {
                    Wait(t, $"стоит на {t.Head?.Label}: взрез стрелки {t.CutHold.Label} — ждёт, пока стрелку восстановят");
                    continue;
                }
                t.CutHold = null;
            }
            if (t.StopOrder && !t.Leaving)   // [ДОБАВЛЕНО 23.10.2026, этап 4] «Остановка» по радиосвязи
            {
                Wait(t, $"стоит на {t.Head?.Label}: остановлен дежурным по радиосвязи");
                continue;
            }
            if (!t.Leaving && Hold?.Invoke(t) is { } hold)   // [ДОБАВЛЕНО 22.10.2026, этап 5] стоянка по расписанию
            {
                // [ИЗМЕНЕНО 11.12.2026] на стоянку встаёт посередине пути (доезжает до середины участка), было t.Timer = 0
                double half = StepLen(t) / 2;
                if (!t.AtEnd && t.Timer < half) t.Timer = Math.Min(t.Timer + dt / Slow(t), half);
                Wait(t, hold);
                continue;
            }
            // [ИЗМЕНЕНО 17.12.2026] Timer — пройденная часть участка (в секундах хода без предупреждения), как у машиниста: смена
            // скорости на ходу не двигает ярлык поезда назад/вперёд. Было: Timer += dt и порог StepSeconds * SpeedFactor
            t.Timer += dt / Slow(t);
            // 1e-6 — от накопления погрешности 0.1+0.1+…; [ИЗМЕНЕНО 23.10.2026, этап 4] предупреждения — медленнее
            if (t.Timer + 1e-6 < StepSeconds) continue;
            t.Timer = 0;
            var head0 = t.Head;
            Advance(t);
            if (!t.Leaving && t.Head == head0) t.EndAt = t.Head;   // [ДОБАВЛЕНО 11.12.2026] не проехал — стоит у конца участка
        }
    }

    void Advance(VirtualTrain t)
    {
        if (t.Leaving)
        {
            var tail = t.Cells[^1];
            t.Cells.RemoveAt(t.Cells.Count - 1);
            tail.TrainCount = Math.Max(0, tail.TrainCount - 1);
            if (t.Cells.Count == 0)
            {
                Trains.Remove(t);
                il.Say($"Поезд №{t.Number} ушёл со схемы", LogKind.Train);
            }
            il.NotifyChanged();
            return;
        }

        var head = t.Head;
        // [ДОБАВЛЕНО 26.11.2026] отцепленные на этом же участке вагоны — с той стороны, куда едем: сквозь них не проехать
        // [ИЗМЕНЕНО 26.11.2026, вторая правка] и сквозь поезд, к которому прицепил вагоны (Shunting.AttachToTrain)
        if (Trains.FirstOrDefault(g => g != t && g.LeftBy == t && g.LeftDir == t.Dir && g.Cells.Contains(head)) is { } near)
        {
            Wait(t, near.NoLoco ? $"стоит на {head.Label}: подъехал к вагонам на {head.Label} — можно сцепить"
                  : t.Consist.Count > 0 && t.WagonsAhead ? $"стоит на {head.Label}: подал вагоны к поезду на {head.Label} — можно прицепить к поезду"
                                : $"стоит: впереди на {head.Label} другой поезд");
            return;
        }
        var step = next(head, t.Dir);
        if (step is { ManualOnly: true } && !IsManual(t)) step = null;   // [ДОБАВЛЕНО 08.12.2026, девятая правка]
        RailSwitch cutNow = null;   // [ДОБАВЛЕНО 18.12.2026] взрезал на этом шаге — встать на стрелочной секции (CutStop)
        if (step == null && TryCut(t, head) is { } cut) { step = cut; cutNow = cutBy[t]; }   // [ДОБАВЛЕНО 21.10.2026, этап 6] взрез
        if (step == null)
        {
            Wait(t, $"стоит на {head.Label}: дальше хода нет (стрелка не по маршруту)");
            return;
        }

        if (step.Signal != null && step.Signal.Dir == t.Dir && !IsManual(t))   // [ИЗМЕНЕНО 01.12.2026] ручной — без светофоров
        {
            var why = SignalStop(t, step);
            if (why != null && step.Signal.Kind != SignalKind.Neighbor && Permit?.Invoke(t, step) == true) why = null;   // [ДОБАВЛЕНО 23.10.2026, этап 4] приказ, бланк
            if (why != null && t.FaultBrakes && !t.Shunting && step.Signal.Kind != SignalKind.Neighbor)
            {
                il.Say($"Поезд №{t.Number} проследовал светофор {step.Signal.Label} с запрещающим показанием", LogKind.Refuse);
                PassedAtDanger?.Invoke(t, step.Signal);
                why = null;
            }
            if (why != null)
            {
                Wait(t, why);
                return;
            }
        }

        // [ДОБАВЛЕНО 03.12.2026] стрелка за границей стоит не по ходу (на другой путь): по рельсам не въехать.
        // Взрез — как раньше (поезд по маршруту, отказ тормозов), иначе стоит перед стрелкой.
        if (step.OffRails)
        {
            var wrong = WrongSwitch(head, t.Dir);
            if (TryCut(t, head) is { } cut2) { step = cut2; cutNow = cutBy[t]; }   // [ИЗМЕНЕНО 18.12.2026] + cutNow
            else
            {
                Wait(t, wrong != null ? $"стоит на {head.Label}: стрелка {wrong.Label} стоит не по ходу — переведите её"
                                      : $"стоит на {head.Label}: дальше хода нет (стрелка не по маршруту)");
                return;
            }
        }

        if (step.Buffer)
        {
            Wait(t, $"стоит у упора тупика ({head.Label})");
            return;
        }

        if (step.Exit && t.KeyLine != null)
        {
            // [ДОБАВЛЕНО 21.10.2026, этап 6] локомотив с ключ-жезлом соседняя станция не принимает — он возвращается
            Wait(t, $"стоит на {head.Label}: с ключ-жезлом на соседнюю станцию не принимается — вернуть на станцию");
            return;
        }

        if (step.Exit && t.Shunting && !IsManual(t))   // [ИЗМЕНЕНО 01.12.2026] ручной локомотив уходит и к соседу
        {
            Wait(t, $"стоит на {head.Label}: маневровый состав не уходит со станции ({step.ExitName})");
            return;
        }

        if (step.Exit && HoldExit?.Invoke(t, head) is { } holdExit)   // [ДОБАВЛЕНО 22.12.2026]
        {
            Wait(t, holdExit);
            return;
        }

        // [ДОБАВЛЕНО 10.12.2026] машинист проезжает запрещающий сам — запомнить; записать, когда шаг состоится (ниже: уход или въезд на участок)
        // погашенный (направление перегона другое, нет связи) и маневровый для поездного — не в счёт
        string danger = step.Signal != null && step.Signal.Dir == t.Dir && IsManual(t) && step.Signal.Kind != SignalKind.Neighbor &&
                        step.Signal.Aspect != Aspect.Dark && !(!t.Shunting && step.Signal.IsShuntOnly) ? SignalStop(t, step) : null;

        if (step.Exit)
        {
            if (danger != null) DriverPassedAtDanger?.Invoke(t, step.Signal, danger);   // [ДОБАВЛЕНО 10.12.2026]
            if (step.Signal != null && step.Signal.Dir == t.Dir) AlsPassed(t, step);   // [ДОБАВЛЕНО 25.12.2026] до Exited: соседу — в паспорте поезда
            t.Leaving = true;
            t.Waiting = "";
            il.Say($"Поезд №{t.Number} проследовал {step.Signal?.Label ?? ""} и уходит на {step.ExitName}", LogKind.Train);
            Exited?.Invoke(t, head, step);
            if (step.Signal != null && step.Signal.Kind == SignalKind.Neighbor && step.Signal.NeighborOpen)
            {
                step.Signal.NeighborOpen = false;   // сосед закрыл входной за поездом
                il.Say($"{step.ExitName}: входной {step.Signal.Label} закрыт после проследования поезда", LogKind.Train);
            }
            Advance(t);
            return;
        }

        var nextSec = step.Section;
        // [ДОБАВЛЕНО 26.11.2026, третья правка] подсекции: маневровый заезжает на участок к отцепленным вагонам, если там
        // хватает места ему (и вагонам, которые он толкает), — и встаёт у вагонов (сквозь них не едет: LeftBy, LeftDir)
        // [ИЗМЕНЕНО 27.11.2026] и на путь к хвосту стоящего поезда (JoinAt)
        var joinGroups = JoinAt(t, head, nextSec);
        if (nextSec.TrainCount > 0 && joinGroups == null)
        {
            // [ДОБАВЛЕНО 23.10.2026, этап 7] маневровый подъезжает к отцепленным вагонам — дальше сцепка (Core/Shunting.cs)
            bool wagons = t.Shunting && Trains.Where(x => x.Cells.Contains(nextSec)).All(x => x.NoLoco);
            // [ИЗМЕНЕНО 26.11.2026, вторая правка] маневровый подал вагоны к поезду — можно прицепить их к поезду
            bool toTrain = !wagons && t.Shunting && t.Consist.Count > 0 && t.WagonsAhead;
            bool fenced = Trains.Any(x => x.Fenced && x.Cells.Contains(nextSec));   // [ДОБАВЛЕНО 27.11.2026]
            Wait(t, fenced ? $"стоит: впереди на {nextSec.Label} ограждённый состав (осмотр)"
                   : wagons ? $"стоит на {head.Label}: подъехал к вагонам на {nextSec.Label} — можно сцепить"
                   : toTrain ? $"стоит на {head.Label}: подал вагоны к поезду на {nextSec.Label} — можно прицепить к поезду"
                           : $"стоит: впереди на {nextSec.Label} другой поезд");
            return;
        }
        if (Blocked?.Invoke(t, nextSec) is { } blocked)   // [ДОБАВЛЕНО 23.10.2026, этап 4] «окно»
        {
            Wait(t, blocked);
            return;
        }
        // [ИЗМЕНЕНО 21.10.2026, этап 6] стрелку без контроля, запертую на закладку / скобу, проезжают (курбель, выключение)
        var noControl = il.Switches.Values.FirstOrDefault(sw => sw.Sections.Contains(nextSec) && !sw.Controlled && sw.Clamp.Length == 0 &&
                                                               !(sw.Cut && cutBy.TryGetValue(t, out var c) && c == sw));   // свою взрезанную проходит
        if (noControl != null)
        {
            Wait(t, $"стоит: стрелка {noControl.Label} без контроля");
            return;
        }

        // [ДОБАВЛЕНО 03.12.2026] локомотивный светофор: проехал поездной светофор — красный, если он был запрещающим
        // [ИЗМЕНЕНО 25.12.2026] и у маневрового локомотива, и красный маневровый светофор. Было: только поездной режим и поездные светофоры
        if (step.Signal != null && step.Signal.Dir == t.Dir) AlsPassed(t, step);
        if (danger != null) DriverPassedAtDanger?.Invoke(t, step.Signal, danger);   // [ДОБАВЛЕНО 10.12.2026] нарушение машиниста
        t.Waiting = "";
        t.ManualWhy = "";   // [ДОБАВЛЕНО 03.12.2026]
        t.Dir = step.Dir;
        t.Cells.Insert(0, nextSec);
        nextSec.TrainCount++;
        if (joinGroups != null)   // [ДОБАВЛЕНО 26.11.2026, третья правка] вагоны на этом участке — впереди по ходу
            foreach (var g in joinGroups) { g.LeftBy = t; g.LeftDir = t.Dir; }
        if (t.Cells.Count > Length)
        {
            var tail = t.Cells[^1];
            t.Cells.RemoveAt(t.Cells.Count - 1);
            tail.TrainCount = Math.Max(0, tail.TrainCount - 1);
        }
        il.ComputeAspects();   // автоблокировка реагирует сразу, как рельсовая цепь
        il.NotifyChanged();
        if (t.BackSteps > 0 && --t.BackSteps == 0) BackedUp?.Invoke(t);   // [ДОБАВЛЕНО 23.10.2026, этап 4] осаживание закончено
        if (cutNow != null) CutStop(t, cutNow);   // [ДОБАВЛЕНО 18.12.2026]
    }

    /// <summary>[ДОБАВЛЕНО 18.12.2026] По просьбе: «при взрезе поезд останавливается на стрелочной секции». Взрезал стрелку и въехал на её
    /// секцию — встаёт посередине секции. Машинист — до своей команды (снова «Вперёд» / «Назад»: решает он), поезд по сигналам —
    /// пока стрелку не восстановят (CutHold, ШН). Было: ехал дальше, не останавливаясь.</summary>
    void CutStop(VirtualTrain t, RailSwitch sw)
    {
        string why = $"стоит на {t.Head?.Label}: взрез стрелки {sw.Label} — остановка";
        t.Timer = StepLen(t) / 2;
        if (IsManual(t)) { t.Drive = false; t.ManualWhy = why; }
        else t.CutHold = sw;
        Wait(t, why);
        il.Say($"Поезд №{t.Number} после взреза стрелки {sw.Label} остановился на {t.Head?.Label}", LogKind.Train);
    }

    /// <summary>[ДОБАВЛЕНО 03.12.2026] Локомотивный светофор (машинист): ближайший светофор впереди по ходу поезда —
    /// по тем же шагам топологии, по которым поезд едет (через стрелки, как они стоят сейчас). trainOnly — только
    /// поездные (маневровые пропускаются). null — впереди светофора нет (упор, уход со схемы, стрелка не по ходу).</summary>
    public RailSignal SignalAhead(VirtualTrain t, bool trainOnly, int max = 40)
    {
        var sec = t.Head;
        var dir = t.Dir;
        for (int i = 0; sec != null && i < max; i++)
        {
            var step = next(sec, dir);
            if (step == null) return null;
            if (step.Signal != null && step.Signal.Dir == dir && !(trainOnly && step.Signal.IsShuntOnly)) return step.Signal;
            if (step.Exit || step.Buffer || step.Section == null) return null;
            sec = step.Section;
            dir = step.Dir;
        }
        return null;
    }

    /// <summary>[ДОБАВЛЕНО 25.12.2026] Светофор, по которому показывает КЛУБ-У (Core/Driver.cs, Als): ближайший впереди по ходу. Поездной
    /// или красный маневровый; маневровому — ещё и лунно-белый. Синий и погашенный маневровый — мимо: дальше может быть красный поездной. Красный маневровый внутри
    /// заданного маршрута — не в счёт: состав проезжает его по маршруту (см. SignalStop).</summary>
    public RailSignal CabSignal(VirtualTrain t, int max = 40)
    {
        var sec = t.Head;
        var dir = t.Dir;
        for (int i = 0; sec != null && i < max; i++)
        {
            var step = next(sec, dir);
            if (step == null) return null;
            if (step.Signal is { } s && s.Dir == dir &&
                (!s.IsShuntOnly || (s.Aspect == Aspect.Red ? !ShuntInRoute(t, step) : t.Shunting && s.Aspect == Aspect.White))) return s;
            if (step.Exit || step.Buffer || step.Section == null) return null;
            sec = step.Section;
            dir = step.Dir;
        }
        return null;
    }

    /// <summary>[ДОБАВЛЕНО 25.12.2026] Голова проезжает светофор: запрещающий — на КЛУБ-У красный, пока не проедет следующий разрешающий.</summary>
    static void AlsPassed(VirtualTrain t, TrackStep step)
    {
        var s = step.Signal;
        if (s.IsShuntOnly)
        {
            if (s.Aspect == Aspect.Red && !ShuntInRoute(t, step)) t.AlsRed = true;
            else if (t.Shunting && s.Aspect == Aspect.White) t.AlsRed = false;   // манёвры разрешены
        }
        else t.AlsRed = Driver.AlsCode(s.Aspect) == "ry" && !(t.Shunting && s.Aspect is Aspect.White or Aspect.Dark);
    }

    /// <summary>Маневровый светофор внутри заданного маршрута (не с него начинается): состав его не касается.</summary>
    static bool ShuntInRoute(VirtualTrain t, TrackStep step) =>
        step.Signal.IsShuntOnly && step.Section != null && step.Section.LockedBy != null &&
        step.Section.LockedBy.Shunting == t.Shunting && step.Section.LockedBy.Start != step.Signal;

    /// <summary>[ДОБАВЛЕНО 07.12.2026] Светофоры впереди по ходу поезда — до count штук, по тем же шагам топологии, что SignalAhead
    /// (через стрелки, как стоят сейчас). Для КЛУБ-У (АЛС-ЕН): сколько блок-участков свободно впереди. Кончились
    /// (упор, уход со схемы, стрелка не по ходу) — сколько нашлось.</summary>
    public List<RailSignal> SignalsAhead(VirtualTrain t, bool trainOnly, int count, int max = 80)
    {
        var list = new List<RailSignal>();
        var sec = t.Head;
        var dir = t.Dir;
        for (int i = 0; sec != null && i < max && list.Count < count; i++)
        {
            var step = next(sec, dir);
            if (step == null) break;
            if (step.Signal != null && step.Signal.Dir == dir && !(trainOnly && step.Signal.IsShuntOnly)) list.Add(step.Signal);
            if (step.Exit || step.Buffer || step.Section == null) break;
            sec = step.Section;
            dir = step.Dir;
        }
        return list;
    }

    /// <summary>Почему поезд не может проехать светофор попутного направления (null — может).
    /// [ИЗМЕНЕНО 20.10.2026] Поездной едет по поездным показаниям, маневровый — только на лунно-белый.</summary>
    static string SignalStop(VirtualTrain t, TrackStep step)
    {
        var s = step.Signal;
        var a = s.Aspect;
        // [ДОБАВЛЕНО 21.10.2026, этап 6] с ключ-жезлом по перегону едут и против установленного направления (проходные погашены)
        if (t.KeyLine != null && a == Aspect.Dark) return null;
        // Маневровый светофор внутри заданного маршрута состав не касается (он остаётся синим):
        // поездной проезжает его в поездном маршруте, маневровый — в маневровом.
        // [ИЗМЕНЕНО 27.11.2026] кроме светофора, с которого этот маршрут начинается: перед ним ждут открытия (было —
        // состав уезжал, едва маршрут замкнулся, светофор уже не открывался и маршрут не размыкался за ним никогда)
        if (ShuntInRoute(t, step)) return null;   // [ИЗМЕНЕНО 25.12.2026] условие — в ShuntInRoute (оно же для КЛУБ-У)
        // [ДОБАВЛЕНО 13.11.2026] горочный и его повторитель: роспуск (жёлтый, жёлтый и зелёный, зелёный) — для любого состава
        if ((s.Hump != null || s.RepeatOf != null) && a is Aspect.Yellow or Aspect.YellowGreen or Aspect.Green) return null;

        if (t.Shunting)
            return a == Aspect.White ? null
                : $"стоит у светофора {s.Label} ({AspectInfo.Short(a)}): маневровому составу нужен лунно-белый";

        if (a == Aspect.White)
            return $"стоит у светофора {s.Label} (лунно-белый): это разрешение на манёвры, поездному нужен поездной сигнал";
        return AspectInfo.IsPermissive(a) ? null : $"стоит у светофора {s.Label} ({AspectInfo.Short(a)})";
    }

    /// <summary>[ДОБАВЛЕНО 21.10.2026, этап 6] Взрез: дальше хода нет, потому что стрелка стоит не по ходу поезда,
    /// идущего с пошёрстного направления. Ищем стрелку, переведя которую путь появится. Взрез — только у поезда,
    /// который едет по маршруту (участок замкнут) или не может остановиться (отказ тормозов); иначе поезд просто стоит.</summary>
    TrackStep TryCut(VirtualTrain t, TrackSection head)
    {
        // [ИЗМЕНЕНО 17.12.2026, третья правка] и у локомотива машиниста — всегда: ехать ли через стрелку не по ходу, решает он
        if (head.LockedBy == null && !t.FaultBrakes && !IsManual(t)) return null;
        // [ДОБАВЛЕНО 03.12.2026, пятая правка] локомотив машиниста (ручное управление) стрелку не взрезает — встаёт
        // перед ней: машинист сам держит скорость. Было: стоял на участке, замкнутом маршрутом (например, поезд принят
        // на путь, а маршрут ещё не разомкнут), — стрелка перекидывалась под ним, и он проезжал стрелку не по ходу.
        // Взрез — только при отказе тормозов.
        // [ИЗМЕНЕНО 17.12.2026, третья правка] По просьбе: программа не держит машиниста — решает он. Поехал на стрелку, стоящую не по
        // ходу (с пошёрстного направления), — взрез, как в жизни: стрелка без контроля, звонок, ШН; машинисту — нарушение
        // (DriverCutSwitch, Core/Driver.cs). Было: встаёт перед стрелкой («стрелка … стоит не по ходу — переведите её»).
        // if (IsManual(t) && !t.FaultBrakes) return null;
        // [ИЗМЕНЕНО 24.12.2026] взрезается именно та стрелка, что стоит не по ходу (WrongSwitch). Было: первая по списку, после перевода
        // которой путь находился, — в том числе стрелка, которую поезд уже прошёл: с 6СП прямо по II на Копе вместо 12 взрезалась 6/8,
        // и поезд оказывался на I пути. Не по ходу та, что переводится, заперта или уже взрезана, — поезд стоит (было — взрезал другую)
        var sw = WrongSwitch(head, t.Dir);
        if (sw == null || sw.MoveTimer > 0 || sw.Clamp.Length > 0 || sw.Cut) return null;
        sw.Plus = !sw.Plus;
        var s2 = next(head, t.Dir);
        sw.Plus = !sw.Plus;
        if (s2?.Section == null || s2.ManualOnly) return null;
        il.CutSwitch(sw, t);
        cutBy[t] = sw;
        if (IsManual(t) && !t.FaultBrakes) DriverCutSwitch?.Invoke(t, sw);   // [ДОБАВЛЕНО 17.12.2026, третья правка]
        return next(head, t.Dir);
    }

    /// <summary>[ДОБАВЛЕНО 03.12.2026] Какая стрелка стоит не по ходу (переведи её — и путь по рельсам есть); null — не нашли.</summary>
    // [ИЗМЕНЕНО 24.12.2026] поезд идёт туда, куда стрелки ведут сейчас (want), — ищем стрелку, которая мешает въехать именно на этот участок.
    // Стрелки своего участка поезд уже прошёл: их — только если без них никак и участок назначения известен (большие участки схем из файла)
    RailSwitch WrongSwitch(TrackSection head, Dir dir)
    {
        var now = next(head, dir);
        if (now != null && !now.OffRails) return null;   // путь есть — мешать нечему
        var want = now?.Section ?? Toward?.Invoke(head, dir);
        foreach (bool own in new[] { false, true })
        {
            if (own && want == null && Toward == null) break;
            foreach (var sw in il.Switches.Values)
            {
                if (sw.Sections.Contains(head) != own) continue;
                sw.Plus = !sw.Plus;
                var s2 = next(head, dir);
                sw.Plus = !sw.Plus;
                if (s2?.Section == null || s2.OffRails || !sw.Sections.Contains(s2.Section)) continue;
                if (want == null || s2.Section == want) return sw;
            }
        }
        return null;
    }

    /// <summary>Какую стрелку взрезал поезд — её он проходит, остальные поезда перед ней стоят.</summary>
    readonly Dictionary<VirtualTrain, RailSwitch> cutBy = new();

    void Wait(VirtualTrain t, string why)
    {
        // Остановился — "подтягивается" к светофору: поезд короче участка и целиком
        // помещается на нём, хвост освобождает участок сзади (он может разомкнуться).
        if (t.Cells.Count > 1)
        {
            for (int i = t.Cells.Count - 1; i >= 1; i--)
            {
                var c = t.Cells[i];
                c.TrainCount = Math.Max(0, c.TrainCount - 1);
                t.Cells.RemoveAt(i);
            }
            il.ComputeAspects();
            il.NotifyChanged();
        }
        if (t.Waiting == why) return;
        t.Waiting = why;
        il.Say($"Поезд №{t.Number} {why}", LogKind.Train);
    }
}
