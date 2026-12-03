namespace StationApp.Core;

// =====================================================================
//  ПОЕЗДА ПО РАСПИСАНИЮ НА СТАНЦИИ  [ДОБАВЛЕНО 22.10.2026, этап 5]
//  Файл ОДИНАКОВЫЙ в программах АКЖТ и Алгабаса. Данные — Core/ScheduleData.cs.
//
//  Расписание приходит от преподавателя в уроке (t_session → lesson.schedule). Пока урок идёт:
//   • ПОДАЧА. Поезд появляется с номером сам: из тоннеля — за ScheduleLeadMin до времени у первого пункта;
//     формирование — на пути за FormLeadMin до отправления; оборот — прибывший поезд разворачивается
//     за TurnLeadMin до отправления и получает новый номер. Поезд от соседней станции передаёт сосед
//     (DispatchMirror); если соседа нет на связи — поезд появляется на границе сам (AddBoundary).
//   • СТОЯНКА. Пассажирский (и пригородный) не уходит раньше расписания, даже если выходной открыт
//     (TrainSim.Hold). Грузовой может уйти раньше — на ГИД это видно.
//   • СОБЫТИЯ ДЛЯ ГИД. Прибытие (остановился на пути), отправление, проследование — по каждому поезду
//     и пункту этой программы → Events, преподавателю сообщением s_train_event, в s_result — trains.
//   • ОПОЗДАНИЕ. Задержка отправления по вине станции больше 5 мин (с учёта прибытия и минимальной
//     стоянки пассажирского 1 мин) → критическое событие «late», −20.
//  Что за пункты в этой программе и откуда подавать поезда — задаёт Model/ScheduleSetup.cs программы.
// =====================================================================

public static class Schedule
{
    /// <summary>Минут до отправления, за сколько поезд своего формирования встаёт на путь.</summary>
    public const double FormLeadMin = 10;
    /// <summary>Минут до отправления, за сколько поезд разворачивается при обороте.</summary>
    public const double TurnLeadMin = 5;
    /// <summary>Опоздание отправления по вине станции, после которого — критическое событие, с.</summary>
    public const double LateLimit = 300;

    static Interlocking il;
    static TrainSim sim;

    // ---- пункты этой программы и откуда подавать поезда ----
    class Point
    {
        public string Id;
        public readonly HashSet<TrackSection> Zone = new();
        public readonly Dictionary<TrackSection, string> Tracks = new();
    }
    static readonly List<Point> points = new();
    static readonly Dictionary<string, (TrackSection at, Dir dir)> entries = new();
    static readonly List<(string from, string peer, TrackSection at, Dir dir, DirectionLine line)> boundaries = new();

    // ---- урок ----
    public static ScheduleData Data { get; private set; }
    public static readonly List<TrainEventRec> Events = new();
    public static event Action Changed;
    static double leadSec = 60;
    static double? stepBefore;

    class Plan
    {
        public SchedTrain Train;
        public string Mode;               // entry / boundary / form / turn
        public SchedStop Stop;            // первый пункт поезда в этой программе
        public double At;
        public bool Done, Warned;
        /// <summary>[ДОБАВЛЕНО 30.11.2026] Цикл суток (ScheduleData.Cyclic): время подачи в первые сутки и номер суток.</summary>
        public double BaseAt;
        public int Day;
    }
    const double DaySec = 86400;
    /// <summary>[ДОБАВЛЕНО 30.11.2026] На сколько сдвинуто расписание поезда (сутки цикла) — к плановым временам.</summary>
    static readonly Dictionary<int, double> dayOff = new();
    static double Off(int number) => dayOff.TryGetValue(number, out var o) ? o : 0;
    static readonly List<Plan> plans = new();

    /// <summary>Поезд в пункте этой программы (для событий ГИД и стоянки).</summary>
    class InPoint
    {
        public string Station;
        public int Number;
        public double EnterAt;
        public string Track;
        public double TrackAt = -1;
        public bool Stopped;
    }
    static readonly Dictionary<VirtualTrain, InPoint> inPoint = new();
    static readonly HashSet<(int, string)> lateReported = new();

    public static bool Active => Training.Active && Data != null;
    public static IEnumerable<string> Stations => points.Select(p => p.Id);

    // =================================================================
    //  НАСТРОЙКА (Model/ScheduleSetup.cs)
    // =================================================================

    public static void Init(Interlocking interlocking, TrainSim trains)
    {
        il = interlocking;
        sim = trains;
        sim.Hold = HoldReason;
    }

    /// <summary>Пункт этой программы: его участки — участки поездных маршрутов, пути — места остановки.</summary>
    public static void AddStation(string id, IEnumerable<RailRoute> routes, IEnumerable<(string name, TrackSection section)> tracks)
    {
        var p = new Point { Id = id };
        foreach (var r in routes.Where(r => !r.Shunting)) p.Zone.UnionWith(r.Sections);
        foreach (var (name, sec) in tracks) { p.Tracks[sec] = TrackNumber(name); p.Zone.Add(sec); }
        points.Add(p);
    }

    /// <summary>Откуда приходят поезда со схемы этой программы (из тоннеля): tun_akzht / tun_post.</summary>
    public static void AddEntry(string origin, TrackSection at, Dir dir) => entries[origin] = (at, dir);

    /// <summary>Граница с соседней программой: поезд из пункта from (у соседа peer) появляется здесь сам,
    /// если соседа нет на связи. line — перегон, направление которого должно быть по ходу поезда.</summary>
    public static void AddBoundary(string from, string peer, TrackSection at, Dir dir, DirectionLine line) =>
        boundaries.Add((from, peer, at, dir, line));

    /// <summary>[ДОБАВЛЕНО 23.10.2026, этап 7] Где на схеме могут появиться поезда со стороны (восстановительный поезд).</summary>
    public static IEnumerable<(TrackSection at, Dir dir)> EntryPoints => entries.Values.Concat(boundaries.Select(b => (b.at, b.dir)));

    /// <summary>«Путь 3» → «3», «Тупик 6» → «Тупик 6».</summary>
    static string TrackNumber(string name) => name.StartsWith("Путь ") ? name[5..].Trim() : name;

    // =================================================================
    //  УРОК
    // =================================================================

    public static void Begin(LessonTask lesson)
    {
        End();
        Events.Clear();
        inPoint.Clear();
        lateReported.Clear();
        plans.Clear();
        dayOff.Clear();   // [ДОБАВЛЕНО 30.11.2026]
        Data = lesson?.Schedule;
        if (lesson != null && lesson.TrainStepSec > 0)
        {
            stepBefore = sim.StepSeconds;
            sim.StepSeconds = lesson.TrainStepSec;
        }
        if (Data == null) { Changed?.Invoke(); return; }
        leadSec = Math.Max(0, lesson.ScheduleLeadMin) * 60;
        var mine = Stations.ToHashSet();
        // [ДОБАВЛЕНО 27.11.2026] вагоны, стоящие на путях с начала занятия
        foreach (var w in Data.StandingWagons ?? new())
        {
            if (!mine.Contains(w.Station)) continue;
            var sec = FindTrack(w.Station, w.Track);
            if (sec == null) { Say($"Вагоны на пути «{w.Track}» ({SchedPoints.Name(w.Station)}) не поставлены: такого пути на схеме нет", LogKind.Refuse); continue; }
            Shunting.PlaceStanding(sec, w.Freight, w.Passenger);
        }
        foreach (var t in Data.Trains)
        {
            var ord = t.Ordered;
            int i = ord.FindIndex(s => mine.Contains(s.Station));
            if (i < 0) continue;                             // поезд не заходит в пункты этой программы
            var stop = ord[i];
            var p = new Plan { Train = t, Stop = stop };
            if (i == 0)
            {
                p.Mode = t.Origin switch
                {
                    SchedPoints.Formation => "form",
                    SchedPoints.Turn => "turn",
                    _ => "entry"
                };
                p.At = p.Mode switch
                {
                    "form" => (stop.DepSec ?? 0) - FormLeadMin * 60,
                    "turn" => (stop.DepSec ?? 0) - TurnLeadMin * 60,
                    _ => (stop.FirstSec ?? 0) - leadSec
                };
                if (p.Mode == "entry" && !entries.ContainsKey(t.Origin)) continue;   // не наш вход
            }
            else
            {
                p.Mode = "boundary";
                p.At = (stop.FirstSec ?? 0) - leadSec;
                string from = ord[i - 1].Station;
                if (!boundaries.Any(b => b.from == from)) continue;
            }
            // [ДОБАВЛЕНО 30.11.2026] по кругу: поезда раньше начала занятия — в следующие сутки (не все разом в начале)
            p.BaseAt = p.At;
            if (Data.Cyclic && p.At < Training.Clock)
            {
                p.Day = (int)Math.Ceiling((Training.Clock - p.At) / DaySec);
                p.At = p.BaseAt + p.Day * DaySec;
            }
            plans.Add(p);
        }
        Say($"Расписание «{Data.Name}»: поездов по пунктам {string.Join(", ", Stations.Select(SchedPoints.Name))} — {plans.Count}");
        Changed?.Invoke();
    }

    /// <summary>Конец урока: проверить поезда, которые так и не отправились (до s_result).</summary>
    public static void Finish()
    {
        if (!Active) return;
        foreach (var (t, st) in inPoint)
            if (st.Stopped) CheckLate(st, Training.Clock, final: true);
    }

    /// <summary>Урок закончился или отменён: вернуть скорость поездов.</summary>
    public static void End()
    {
        if (stepBefore is double s) sim.StepSeconds = s;
        stepBefore = null;
    }

    // =================================================================
    //  ТАКТ (из Training.Tick, когда игровое время идёт)
    // =================================================================

    public static void Tick()
    {
        // [ИЗМЕНЕНО 23.10.2026, этап 4] прибытие / отправление отмечаются на любом уроке (и без расписания) —
        // по ним проверяется журнал ДУ-2 (Core/Journals.cs) и строится ГИД
        if (!Training.Active) return;
        double now = Training.Clock;
        foreach (var p in plans)
        {
            // [ДОБАВЛЕНО 30.11.2026] по кругу: поезд прошёл — снова в следующие сутки
            if (Data?.Cyclic == true && p.Done && now >= p.BaseAt + (p.Day + 1) * DaySec)
            {
                p.Day = (int)Math.Floor((now - p.BaseAt) / DaySec);
                p.At = p.BaseAt + p.Day * DaySec;
                p.Done = p.Warned = false;
                lateReported.RemoveWhere(x => x.Item1 == p.Train.Number);
            }
            if (!p.Done && now >= p.At) Release(p, now);
        }
        Observe(now);
    }

    static void Release(Plan p, double now)
    {
        var t = p.Train;
        if (sim.Find(t.Number) != null) { p.Done = true; return; }   // уже на схеме (передал сосед, поставили руками)
        double off = p.At - p.BaseAt;   // [ДОБАВЛЕНО 30.11.2026] сутки цикла
        dayOff[t.Number] = off;
        switch (p.Mode)
        {
            case "entry":
            {
                var (at, dir) = entries[t.Origin];
                Spawn(p, at, dir, $"подходит к станции ({SchedPoints.OriginName(t.Origin)})");
                break;
            }
            case "boundary":
            {
                string from = t.Ordered[t.Ordered.IndexOf(p.Stop) - 1].Station;
                var b = boundaries.First(x => x.from == from);
                if (DispatchLink.Peer(b.peer) != null) { p.Done = true; return; }   // сосед на связи — передаст сам
                if (b.line != null && b.line.Current != b.dir)
                {
                    if (!p.Warned) Say($"Поезд №{t.Number} от станции {SchedPoints.Name(from)} ждёт смены направления перегона «{b.line.Title}»", LogKind.Refuse);
                    p.Warned = true;
                    return;
                }
                Spawn(p, b.at, b.dir, $"идёт от станции {SchedPoints.Name(from)}");
                break;
            }
            case "form":
            {
                var sec = TrackSection(p.Stop);
                if (sec == null) { p.Done = true; Say($"Поезд №{t.Number}: на {SchedPoints.Name(p.Stop.Station)} нет пути «{p.Stop.Track}»", LogKind.Refuse); return; }
                if (Spawn(p, sec, t.Dir, $"сформирован на пути {p.Stop.Track}, отправление по расписанию в {p.Stop.Dep}") is { } v)
                    inPoint[v] = new InPoint { Station = p.Stop.Station, Number = t.Number, EnterAt = now, Track = p.Stop.Track, TrackAt = now, Stopped = true };
                break;
            }
            case "turn":
            {
                var from = sim.Trains.FirstOrDefault(v => v.Number == t.TurnFrom && !v.Leaving && inPoint.TryGetValue(v, out var st) &&
                                                           st.Station == p.Stop.Station && st.TrackAt >= 0);
                if (from == null)
                {
                    if (!p.Warned && now >= (p.Stop.DepSec ?? 0) + off)
                        Say($"Оборот: поезд №{t.TurnFrom} не прибыл на {SchedPoints.Name(p.Stop.Station)} — №{t.Number} отправить не из чего", LogKind.Refuse);
                    if (now >= (p.Stop.DepSec ?? 0) + off) p.Warned = true;
                    return;
                }
                if (from.Dir != t.Dir) sim.Reverse(from);
                from.Number = t.Number;
                var st2 = inPoint[from];
                st2.Number = t.Number;
                st2.Stopped = true;
                p.Done = true;
                Say($"Оборот: поезд №{t.TurnFrom} обращается в поезд №{t.Number} ({t.Category}), отправление по расписанию в {p.Stop.Dep}", LogKind.Train);
                Changed?.Invoke();
                break;
            }
        }
    }

    static VirtualTrain Spawn(Plan p, TrackSection at, Dir dir, string what)
    {
        var t = p.Train;
        if (at.Occupied)
        {
            if (!p.Warned) Say($"Поезд №{t.Number} ждёт: участок {at.Label} занят", LogKind.Refuse);
            p.Warned = true;
            return null;
        }
        // как TrainSim.Spawn, но с номером из расписания
        var v = new VirtualTrain { Number = t.Number, Dir = dir, Wagons = Math.Max(0, t.Wagons) };   // [ИЗМЕНЕНО 27.11.2026] вагонов — из расписания
        v.Cells.Add(at);
        at.TrainCount++;
        sim.Trains.Add(v);
        sim.OnSpawned(v);
        v.Category = t.Category;   // [ДОБАВЛЕНО 23.10.2026, этап 4] категория из расписания
        // [ДОБАВЛЕНО 30.11.2026] натурный лист выдаётся при появлении по категории от номера (1–99 — грузовые);
        // по расписанию поезд не грузовой (пассажирский №71 и т.п.) — без грузовых вагонов
        if (v.Category != "грузовой" && v.Consist.Count > 0) { v.Consist.Clear(); v.Wagons = Math.Max(0, t.Wagons); }
        p.Done = true;
        il.Say($"Поезд №{t.Number} ({t.Category}) {what} — участок {at.Label}", LogKind.Train);
        il.ComputeAspects();
        il.NotifyChanged();
        Changed?.Invoke();
        return v;
    }

    /// <summary>[ДОБАВЛЕНО 27.11.2026] Путь пункта по названию из расписания («4», «Тупик 6») или по подписи участка («6П»).</summary>
    public static TrackSection FindTrack(string station, string track)
    {
        track = TrackNumber(track.Trim());
        var p = points.FirstOrDefault(x => x.Id == station);
        if (p == null || track.Length == 0) return null;
        return p.Tracks.FirstOrDefault(kv => kv.Value == track).Key
            ?? p.Tracks.Keys.Concat(p.Zone).FirstOrDefault(s => s.Label == track)
            ?? il.Sections.Values.FirstOrDefault(s => s.Label == track);
    }

    /// <summary>[ДОБАВЛЕНО 27.11.2026] Название пути, на котором участок («4», «Тупик 6»), иначе подпись участка.</summary>
    public static string TrackName(TrackSection s) =>
        s == null ? "" : points.Select(p => p.Tracks.TryGetValue(s, out var n) ? n : null).FirstOrDefault(n => n != null) ?? s.Label;

    /// <summary>[ДОБАВЛЕНО 27.11.2026] Названия путей пунктов этой программы (для окна ГГС).</summary>
    public static IEnumerable<string> TrackNames => points.SelectMany(p => p.Tracks.Values).Distinct();

    static TrackSection TrackSection(SchedStop s)
    {
        var p = points.FirstOrDefault(x => x.Id == s.Station);
        return p?.Tracks.FirstOrDefault(kv => kv.Value == s.Track.Trim()).Key;
    }

    // =================================================================
    //  ГДЕ ПОЕЗДА: прибытие, отправление, проследование
    // =================================================================

    static Point PointOf(TrackSection s) => s == null ? null : points.FirstOrDefault(p => p.Zone.Contains(s));

    static void Observe(double now)
    {
        foreach (var t in sim.Trains)
        {
            inPoint.TryGetValue(t, out var st);
            if (t.Shunting)
            {
                if (st != null) inPoint.Remove(t);   // манёвры на ГИД не попадают
                continue;
            }
            var pt = t.Leaving ? null : PointOf(t.Head);
            if (st != null && st.Number != t.Number) st.Number = t.Number;   // номер поменяли (оборот, ПКМ)
            if (st != null && st.Station != pt?.Id)
            {
                Leave(st, now);
                inPoint.Remove(t);
                st = null;
            }
            if (st == null && pt != null)
                inPoint[t] = st = new InPoint { Station = pt.Id, Number = t.Number, EnterAt = now };
            if (st == null) continue;
            if (pt.Tracks.TryGetValue(t.Head, out var track))
            {
                if (st.TrackAt < 0) { st.Track = track; st.TrackAt = now; }
                if (!st.Stopped && t.Waiting.Length > 0)
                {
                    st.Stopped = true;
                    Emit(st, "arr", st.TrackAt);
                }
            }
        }
        foreach (var (t, st) in inPoint.ToList())
            if (!sim.Trains.Contains(t))
            {
                Leave(st, now);
                inPoint.Remove(t);
            }
    }

    static void Leave(InPoint st, double now)
    {
        Emit(st, st.Stopped ? "dep" : "pass", st.Stopped ? now : st.TrackAt >= 0 ? st.TrackAt : st.EnterAt);
        if (st.Stopped) CheckLate(st, now, final: false);
    }

    static double MinDwell(SchedTrain t, SchedStop s) => t.Passenger && s.Dwell > 0 ? 60 : 0;

    static void CheckLate(InPoint st, double now, bool final)
    {
        var t = Data?.Find(st.Number);
        var s = t?.Stop(st.Station);
        if (s?.DepSec is not double dep) return;
        dep += Off(st.Number);   // [ДОБАВЛЕНО 30.11.2026] сутки цикла
        double ready = Math.Max(dep, (st.TrackAt >= 0 ? st.TrackAt : st.EnterAt) + MinDwell(t, s));
        double late = now - ready;
        if (late <= LateLimit || !lateReported.Add((st.Number, st.Station))) return;
        string fact = final ? $"к концу урока не отправлен ({SchedTime.Fmt(now)})" : $"отправлен в {SchedTime.Fmt(now)}";
        Training.AddEvent(true, "late", $"Опоздание отправления поезда №{st.Number} со станции {SchedPoints.Name(st.Station)} " +
                                        $"на {(int)(late / 60)} мин: по расписанию {s.Dep}, {fact}", 20);
    }

    static void Emit(InPoint st, string kind, double clock)
    {
        var e = new TrainEventRec { Number = st.Number, Station = st.Station, Kind = kind, Clock = clock, Track = st.Track ?? "" };
        Events.Add(e);
        if (Training.TeacherOnline) DispatchLink.SendEvent(Training.TeacherId, new { kind = "s_train_event", ev = e });

        var t = Data?.Find(st.Number);
        var s = t?.Stop(st.Station);
        double? plan = (kind == "arr" ? s?.ArrSec : s?.DepSec ?? s?.ArrSec) + Off(st.Number);   // [ИЗМЕНЕНО 30.11.2026] + сутки цикла
        string what = kind switch { "arr" => "прибыл на", "dep" => "отправился с", _ => "проследовал" };
        string dev = plan is double pl ? $" (по расписанию {SchedTime.Fmt(pl)}, {SchedTime.Dev(clock, pl)} мин)" : t == null ? " (нет в расписании)" : "";
        string trk = e.Track.Length > 0 && kind != "pass" ? $", путь {e.Track}" : "";
        Training.Note($"Поезд №{st.Number} {what} {SchedPoints.Name(st.Station)}{trk} в {SchedTime.FmtSec(clock)}{dev}");
        if (t != null && kind == "arr" && s != null && s.Track.Trim().Length > 0 && e.Track != s.Track.Trim())
            Training.Note($"Поезд №{st.Number} принят на путь {e.Track}, по расписанию (ТРА) — путь {s.Track}");
        Changed?.Invoke();
    }

    // =================================================================
    //  СТОЯНКА ПО РАСПИСАНИЮ (TrainSim.Hold)
    // =================================================================

    static string HoldReason(VirtualTrain v)
    {
        if (!Active || v.Shunting || v.ShortStop || !inPoint.TryGetValue(v, out var st) || st.TrackAt < 0) return null;   // [ИЗМЕНЕНО 23.10.2026, этап 4] «Сократить стоянку»
        var pt = PointOf(v.Head);
        if (pt == null || !pt.Tracks.ContainsKey(v.Head)) return null;
        var t = Data.Find(v.Number);
        var s = t?.Stop(st.Station);
        if (t == null || !t.Passenger || s?.DepSec is not double dep || s.Pass) return null;
        double until = Math.Max(dep + Off(v.Number), st.TrackAt + MinDwell(t, s));   // [ИЗМЕНЕНО 30.11.2026] + сутки цикла
        return Training.Clock < until ? $"стоит на {v.Head.Label}: стоянка по расписанию до {SchedTime.Fmt(until + 59)}" : null;
    }

    // =================================================================
    //  ДЛЯ ОКНА «РАСПИСАНИЕ»
    // =================================================================

    /// <summary>Факт по поезду в пункте: прибытие, отправление (или проследование).</summary>
    public static (double? arr, double? dep) Fact(int number, string station)
    {
        double? arr = null, dep = null;
        foreach (var e in Events.Where(e => e.Number == number && e.Station == station))
        {
            if (e.Kind == "arr") arr = e.Clock;
            else if (e.Kind == "dep") dep = e.Clock;
            else { arr = e.Clock; dep = e.Clock; }
        }
        return (arr, dep);
    }

    /// <summary>Фактический путь приёма.</summary>
    public static string FactTrack(int number, string station) =>
        Events.LastOrDefault(e => e.Number == number && e.Station == station && e.Track.Length > 0)?.Track ?? "";

    /// <summary>Где поезд сейчас: «ожидается», «в пути», «на станции», «отправлен», «проследовал».</summary>
    public static string State(int number, string station)
    {
        var (arr, dep) = Fact(number, station);
        if (dep != null) return arr == dep ? "проследовал" : "отправлен";
        if (arr != null || inPoint.Values.Any(s => s.Number == number && s.Station == station)) return "на станции";
        return sim.Find(number) != null ? "в пути" : "ожидается";
    }

    static void Say(string m, LogKind k = LogKind.Aux) => il?.Say("[Расписание] " + m, k);
}
