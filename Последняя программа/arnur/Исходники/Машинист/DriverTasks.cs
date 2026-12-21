using System.Text.Json;
using StationApp.Core;

namespace DriverApp;

// =====================================================================
//  ЗАДАНИЯ ПРЕПОДАВАТЕЛЯ  [ДОБАВЛЕНО 21.12.2026]
//  Преподаватель (программа «Преподаватель», вкладка «Задания машинистам») присылает список заданий этого
//  машиниста (t_dtasks). Задание с условием (станция, участок / путь, стоять, вагонов не меньше) проверяется здесь
//  само — по локомотивам, которые ведёт этот машинист; без условия машинист нажимает «Выполнил». Итог уходит
//  преподавателю (d_task), он же решает: засчитать / не засчитать, срок. Протокол — Преподаватель\DriverTasks.cs.
// =====================================================================

public class TaskItem
{
    public string Id = "", Title = "", Text = "", Station = "", StationName = "", Section = "", State = "", Note = "";
    public int Wagons;
    public bool Stop, Auto;
    /// <summary>Секунд до конца срока на момент получения (−1 — без срока).</summary>
    public int Left = -1;
    public long ReceivedAt;
    /// <summary>Уже отправили «выполнил» — ждём ответа преподавателя.</summary>
    public bool Sent;

    public bool Open => State == "issued";
    public string Name => Title.Length > 0 ? Title : Text.Length > 40 ? Text[..40] + "…" : Text;

    /// <summary>Сколько секунд осталось сейчас (−1 — без срока).</summary>
    public int LeftNow => Left < 0 ? -1 : Math.Max(0, Left - (int)((Environment.TickCount64 - ReceivedAt) / 1000));

    public string LeftText => LeftNow is var s && s < 0 ? "" : L.F("осталось {0}:{1:00}", s / 60, s % 60);

    /// <summary>Условие словами.</summary>
    public string Goal()
    {
        var p = new List<string>();
        if (Section.Length > 0) p.Add(L.F("приехать на {0}", Section) + (StationName.Length > 0 ? $" ({StationName})" : "") + (Stop ? L.T(" и остановиться") : ""));
        else if (StationName.Length > 0 && Wagons > 0) p.Add(L.F("на станции {0}", StationName));
        if (Wagons > 0) p.Add(L.F("с вагонами: не меньше {0}", Wagons));
        return p.Count > 0 ? string.Join(", ", p) : L.T("выполните и нажмите «Выполнил»");
    }

    public string StateText => State switch
    {
        "issued" => Sent ? L.T("отправлено преподавателю…") : L.T("выдано"),
        "done" => L.T("выполнено"),
        "failed" => L.T("не выполнено"),
        "cancelled" => L.T("отменено"),
        _ => State,
    };
}

public static class DriverTasks
{
    const string Teacher = "teacher";
    public static readonly List<TaskItem> List = new();
    public static event Action Changed;
    /// <summary>Пришло новое задание (для звука / подсветки).</summary>
    public static event Action<TaskItem> Arrived;
    static bool teacherOnline, started;

    public static void Start()
    {
        if (started) return;
        started = true;
        DispatchLink.EventReceived += OnEvent;
        DispatchLink.PeersChanged += OnPeers;
        OnPeers();
    }

    /// <summary>Преподаватель появился на связи — попросить список (программа машиниста могла запуститься позже).</summary>
    static void OnPeers()
    {
        bool on = DispatchLink.Peer(Teacher) != null;
        if (on && !teacherOnline) DispatchLink.SendEvent(Teacher, new { kind = "d_tasks_get" });
        teacherOnline = on;
    }

    static void OnEvent(string from, JsonElement d)
    {
        if (from != Teacher || Str(d, "kind") != "t_dtasks") return;
        var old = List.ToDictionary(t => t.Id);
        List.Clear();
        if (d.TryGetProperty("tasks", out var a) && a.ValueKind == JsonValueKind.Array)
            foreach (var x in a.EnumerateArray())
            {
                var t = new TaskItem
                {
                    Id = Str(x, "id"), Title = Str(x, "title"), Text = Str(x, "text"), Station = Str(x, "station"), StationName = Str(x, "stationName"),
                    Section = Str(x, "section"), State = Str(x, "state"), Note = Str(x, "note"), Wagons = Int(x, "wagons"),
                    Stop = Bool(x, "stop"), Auto = Bool(x, "auto"), Left = x.TryGetProperty("left", out var l) && l.TryGetInt32(out var lv) ? lv : -1,
                    ReceivedAt = Environment.TickCount64,
                };
                if (old.TryGetValue(t.Id, out var o)) t.Sent = o.Sent && t.Open;
                List.Add(t);
                if (o == null && t.Open) Arrived?.Invoke(t);
            }
        Changed?.Invoke();
    }

    /// <summary>Машинист нажал «Выполнил» (или условие выполнено): преподавателю.</summary>
    public static void Report(TaskItem t, string loco)
    {
        if (!t.Open || t.Sent) return;
        t.Sent = true;
        DispatchLink.SendEvent(Teacher, new { kind = "d_task", id = t.Id, state = "done", loco });
        Changed?.Invoke();
    }

    /// <summary>Участок для сравнения: без пробелов и регистра; приписка « (А:4СП)» (так преподаватель различает одинаковые
    /// названия на станции, а станция присылает машинисту просто «4СП») отбрасывается.</summary>
    static string Norm(string s)
    {
        s = (s ?? "").Trim();
        int i = s.IndexOf(" (");
        if (i > 0 && s.EndsWith(")")) s = s[..i];
        return s.Replace(" ", "").ToUpperInvariant();
    }

    /// <summary>Проверить условия открытых заданий по своим локомотивам: (станция, номер, участок, вагонов, едет).</summary>
    public static void Check(IEnumerable<(string station, int n, string sec, int wagons, bool drive)> mine)
    {
        var my = mine.ToList();
        foreach (var t in List.Where(t => t.Open && t.Auto && !t.Sent && t.LeftNow != 0).ToList())
        {
            var hit = my.FirstOrDefault(l =>
                (t.Station.Length == 0 || l.station == t.Station) &&
                (t.Section.Length == 0 || Norm(l.sec) == Norm(t.Section) && (!t.Stop || !l.drive)) &&
                (t.Wagons <= 0 || l.wagons >= t.Wagons));
            if (hit.station != null) Report(t, $"№{hit.n} на {hit.sec}" + (hit.wagons > 0 ? $", ваг. {hit.wagons}" : ""));
        }
    }

    static string Str(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    static bool Bool(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.True;
    static int Int(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var x) ? x : 0;
}
