using System.Text.Json;
using StationApp.Core;

namespace TeacherApp;

// =====================================================================
//  ЗАДАНИЯ МАШИНИСТАМ  [ДОБАВЛЕНО 21.12.2026]
//  Преподаватель пишет своё задание (текст — любой) и, если нужно, условие, которое программа «Машинист» проверит
//  сама: локомотив машиниста на станции …, на участке / пути … (и стоит), с вагонами не меньше …; срок в минутах.
//  Без условия задание отмечает сам машинист («Выполнил»), преподаватель может засчитать или не засчитать любое.
//  Шаблоны заданий хранятся (driver_task_templates.json), выданные задания — тоже (driver_tasks.json).
//
//  Протокол (через сервер связи, машинисты — участники "drv-…"):
//    преподаватель → машинист  t_dtasks {tasks:[{id,title,text,station,stationName,section,wagons,stop,auto,left,state,note}]}
//                               — весь список заданий этого машиниста (заново при каждом изменении и когда он на связи);
//                               left — секунд до конца срока (−1 — без срока), state: issued | done | failed | cancelled
//    машинист → преподаватель  d_tasks_get {}                       — прислать список (программа машиниста запустилась)
//                              d_task {id, state: done, note, loco}  — выполнил (сам или по условию)
// =====================================================================

/// <summary>Задание как его написал преподаватель (и шаблон для повторной выдачи).</summary>
public class DriverTaskTemplate
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Text { get; set; } = "";
    /// <summary>Станция условия (id на сервере); "" — любая.</summary>
    public string Station { get; set; } = "";
    public string StationName { get; set; } = "";
    /// <summary>Участок / путь, куда приехать (как подписан на схеме); "" — не проверять.</summary>
    public string Section { get; set; } = "";
    /// <summary>На участке — остановиться (не проехать мимо).</summary>
    public bool Stop { get; set; } = true;
    /// <summary>Вагонов у локомотива не меньше; 0 — не проверять.</summary>
    public int Wagons { get; set; }
    /// <summary>Срок, минут; 0 — без срока.</summary>
    public int Minutes { get; set; }

    [System.Text.Json.Serialization.JsonIgnore] public bool Auto => Section.Length > 0 || Wagons > 0;

    /// <summary>Условие словами: «на 4П (Алгабас), стоять, вагонов ≥ 3» или «отмечает машинист».</summary>
    public string Goal()
    {
        var p = new List<string>();
        if (Section.Length > 0) p.Add($"на {Section}" + (StationName.Length > 0 ? $" ({StationName})" : "") + (Stop ? ", стоять" : ""));
        else if (StationName.Length > 0 && Wagons > 0) p.Add($"станция {StationName}");
        if (Wagons > 0) p.Add($"вагонов ≥ {Wagons}");
        return p.Count > 0 ? string.Join(", ", p) : "отмечает машинист";
    }

    public override string ToString() => Title.Length > 0 ? Title : Text.Length > 40 ? Text[..40] + "…" : Text;

    public DriverTaskTemplate Copy() => (DriverTaskTemplate)MemberwiseClone();
}

/// <summary>Задание, выданное машинисту.</summary>
public class DriverTask : DriverTaskTemplate
{
    public string Driver { get; set; } = "";
    public string DriverName { get; set; } = "";
    public DateTime Issued { get; set; }
    public DateTime? Finished { get; set; }
    /// <summary>issued — выдано, done — выполнено, failed — не выполнено (срок вышел или не засчитано), cancelled — отменено.</summary>
    public string State { get; set; } = "issued";
    public string Note { get; set; } = "";

    [System.Text.Json.Serialization.JsonIgnore] public bool Open => State == "issued";
    [System.Text.Json.Serialization.JsonIgnore] public DateTime? Deadline => Minutes > 0 ? Issued.AddMinutes(Minutes) : null;

    public string StateText => State switch
    {
        "issued" => Deadline is { } d ? $"выдано, осталось {Math.Max(0, (int)Math.Ceiling((d - DateTime.Now).TotalMinutes))} мин" : "выдано",
        "done" => "выполнено",
        "failed" => "не выполнено",
        "cancelled" => "отменено",
        _ => State,
    };
}

public static class DriverTasks
{
    public const string Prefix = "drv-";
    const string TemplatesFile = "driver_task_templates.json", TasksFile = "driver_tasks.json";

    public class DriverRt
    {
        public string Id = "";
        public string Name = "";
        public bool Online;
        public override string ToString() => Name.Length > 0 ? Name : Id;
    }

    public static readonly Dictionary<string, DriverRt> Drivers = new();
    public static List<DriverTaskTemplate> Templates = new();
    public static List<DriverTask> Issued = new();
    public static event Action Changed;

    static int counter;

    public static void Start()
    {
        Templates = Db.ReadFile<List<DriverTaskTemplate>>(TemplatesFile) ?? new();
        Issued = Db.ReadFile<List<DriverTask>>(TasksFile) ?? new();
        DispatchLink.PeersChanged += OnPeers;
        DispatchLink.EventReceived += OnEvent;
        var t = new System.Windows.Forms.Timer { Interval = 1000 };
        t.Tick += (_, _) => Tick();
        t.Start();
    }

    static string NewId(string p) => $"{p}{DateTime.Now:yyMMddHHmmss}{++counter}";

    // ---------------- шаблоны ----------------

    public static void SaveTemplate(DriverTaskTemplate t)
    {
        if (t.Id.Length == 0) { t.Id = NewId("tt"); Templates.Add(t); }
        else
        {
            int i = Templates.FindIndex(x => x.Id == t.Id);
            if (i >= 0) Templates[i] = t; else Templates.Add(t);
        }
        Db.WriteFile(TemplatesFile, Templates);
        Changed?.Invoke();
    }

    public static void DeleteTemplate(DriverTaskTemplate t)
    {
        Templates.RemoveAll(x => x.Id == t.Id);
        Db.WriteFile(TemplatesFile, Templates);
        Changed?.Invoke();
    }

    // ---------------- выдача и итог ----------------

    /// <summary>Выдать задание машинистам (каждому — своё, с одним сроком от «сейчас»).</summary>
    public static void Issue(DriverTaskTemplate t, IEnumerable<DriverRt> to)
    {
        foreach (var d in to)
        {
            var x = new DriverTask
            {
                Id = NewId("dt"), Title = t.Title, Text = t.Text, Station = t.Station, StationName = t.StationName, Section = t.Section,
                Stop = t.Stop, Wagons = t.Wagons, Minutes = t.Minutes, Driver = d.Id, DriverName = d.ToString(), Issued = DateTime.Now,
            };
            Issued.Add(x);
            Classroom.Say($"Задание машинисту «{x.DriverName}»: {x} ({x.Goal()}{(x.Minutes > 0 ? $", срок {x.Minutes} мин" : "")})");
            SendList(d.Id);
        }
        Save();
    }

    /// <summary>Итог от преподавателя: засчитать (done), не засчитать (failed), отменить (cancelled).</summary>
    public static void SetState(DriverTask t, string state, string note)
    {
        if (t.State == state) return;
        t.State = state;
        t.Finished = DateTime.Now;
        if (note.Length > 0) t.Note = note;
        Classroom.Say($"Задание «{t}» машиниста «{t.DriverName}»: {t.StateText}" + (note.Length > 0 ? $" ({note})" : ""));
        SendList(t.Driver);
        Save();
    }

    static void Save()
    {
        if (Issued.Count > 2000) Issued.RemoveRange(0, Issued.Count - 2000);
        Db.WriteFile(TasksFile, Issued);
        Changed?.Invoke();
    }

    /// <summary>Срок вышел — «не выполнено».</summary>
    static void Tick()
    {
        bool any = false;
        foreach (var t in Issued.Where(x => x.Open && x.Deadline is { } d && DateTime.Now > d).ToList())
        {
            t.State = "failed";
            t.Finished = DateTime.Now;
            t.Note = "срок вышел";
            Classroom.Say($"Задание «{t}» машиниста «{t.DriverName}»: срок вышел — не выполнено");
            SendList(t.Driver);
            any = true;
        }
        if (any) Save();
        else if (Issued.Any(x => x.Open && x.Minutes > 0)) Changed?.Invoke();   // «осталось … мин» в таблице
    }

    // ---------------- связь ----------------

    static void OnPeers()
    {
        foreach (var (id, p) in DispatchLink.Peers)
        {
            if (!id.StartsWith(Prefix)) continue;
            if (!Drivers.TryGetValue(id, out var d)) Drivers[id] = d = new DriverRt { Id = id };
            d.Name = p.Name.Length > 0 ? p.Name : id;
            bool was = d.Online;
            d.Online = p.Online;
            if (was != p.Online) Classroom.Say($"Машинист «{d}» {(p.Online ? "на связи" : "отключился")}");
            if (!was && p.Online) SendList(id);   // перезапустил программу — задания снова у него
        }
        Changed?.Invoke();
    }

    /// <summary>Машинисту — все его задания: открытые и завершённые за последние 12 часов.</summary>
    static void SendList(string driver)
    {
        if (!Drivers.TryGetValue(driver, out var d) || !d.Online) return;
        var since = DateTime.Now.AddHours(-12);
        var list = Issued.Where(t => t.Driver == driver && (t.Open || t.Finished > since)).Select(t => new
        {
            id = t.Id, title = t.Title, text = t.Text, station = t.Station, stationName = t.StationName, section = t.Section,
            wagons = t.Wagons, stop = t.Stop, auto = t.Auto, state = t.State, note = t.Note,
            left = t.Open && t.Deadline is { } dl ? Math.Max(0, (int)(dl - DateTime.Now).TotalSeconds) : -1,
        }).ToList();
        DispatchLink.SendEvent(driver, new { kind = "t_dtasks", tasks = list });
    }

    static void OnEvent(string from, JsonElement d)
    {
        if (!from.StartsWith(Prefix)) return;
        string kind = d.TryGetProperty("kind", out var k) ? k.GetString() ?? "" : "";
        if (kind == "d_tasks_get") { SendList(from); return; }
        if (kind != "d_task") return;
        string id = Str(d, "id"), state = Str(d, "state");
        var t = Issued.FirstOrDefault(x => x.Id == id && x.Driver == from);
        if (t == null || !t.Open || state != "done") { SendList(from); return; }
        t.State = "done";
        t.Finished = DateTime.Now;
        string loco = Str(d, "loco");
        t.Note = (t.Auto ? "условие выполнено" : "отметил машинист") + (loco.Length > 0 ? $": {loco}" : "") +
                 (Str(d, "note") is { Length: > 0 } n ? $" — {n}" : "");
        Classroom.Say($"Машинист «{t.DriverName}» выполнил задание «{t}» ({t.Note})");
        SendList(from);
        Save();
    }

    static string Str(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
}
