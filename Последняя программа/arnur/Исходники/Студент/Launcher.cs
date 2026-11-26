using System.Diagnostics;
using System.Text.Json;
using StationApp.Core;

namespace StudentApp;

// =====================================================================
//  ПУСКАТЕЛЬ «СТУДЕНТ»  [ДОБАВЛЕНО 26.11.2026]
//  Стоит на каждом компьютере класса. Подключается к серверу PromServer под именем "pc-<имя компьютера>"
//  и ждёт: преподаватель назначает этому ПК станцию и комнату — пускатель сам запускает нужную программу
//  (АКЖТ, Алгабас, «Станция по схеме») с ключами --server <адрес> --room <комната>.
//  Сколько компьютеров — столько пускателей, сервер принимает любое число (комнаты — PromServer 1.6).
//
//  Сообщения (event, поле data.kind):
//    преподаватель → пускатель:
//      t_assign   {program, room, scheme}  запустить станцию program ("akzht", "algabas", "scheme") в комнате room;
//                                          scheme — файл схемы для «Станции по схеме» (необязательно);
//                                          program = "" — закрыть станцию
//      t_launcher {}                       прислать своё состояние → s_launcher
//      t_lang     {lang}                   язык окна (ru / kk / en)
//    пускатель → преподаватель:
//      s_launcher {pc, programs:[…], program, room, running, error}
//                 при появлении преподавателя, по t_launcher, после запуска и закрытия станции
// =====================================================================

public record StationProgram(string Id, string Name, string[] Paths);

public static class Launcher
{
    public const string TeacherId = "teacher";

    public static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StationStudent");

    /// <summary>Программы станций: где искать exe (от папки пускателя; первая найденная).</summary>
    public static readonly StationProgram[] Programs =
    {
        new("algabas", "Алгабас", new[] { @"..\Алгабас\Algabas.exe", "Algabas.exe" }),
        new("akzht", "АКЖТ + путевой пост", new[] { @"..\АКЖТ\Station.exe", "Station.exe" }),
        new("scheme", "Станция по схеме", new[] { @"..\Станция по схеме\StationFromJson.exe", "StationFromJson.exe" }),
    };

    /// <summary>Имя пускателя на сервере: "pc-" + имя компьютера латиницей (a-z, цифры, -).</summary>
    public static string Id { get; } = MakeId(Environment.MachineName);

    public static string Program { get; private set; } = "";
    public static string Room { get; private set; } = "";
    public static string Scheme { get; private set; } = "";
    public static string LastError { get; private set; } = "";
    public static bool Running => proc is { HasExited: false };

    /// <summary>Что-то поменялось (запуск, закрытие станции) — окну обновиться. Всегда в потоке окна.</summary>
    public static event Action Changed;
    public static event Action<string> Log;

    static Process proc;
    static SynchronizationContext ui;
    static bool teacherWasOnline;

    public static string MakeId(string machine)
    {
        var s = new string((machine ?? "").ToLowerInvariant().Select(ch => ch is >= 'a' and <= 'z' or >= '0' and <= '9' ? ch : '-').ToArray()).Trim('-');
        if (s.Length == 0 || s.All(ch => ch == '-'))   // имя компьютера не латиницей — короткий номер из имени
            s = ((uint)(machine ?? "").Aggregate(17, (h, ch) => unchecked(h * 31 + ch))).ToString("x8");
        return "pc-" + (s.Length > 29 ? s[..29] : s);
    }

    /// <summary>Комната: латиница в нижнем регистре, цифры, - и _ (до 32 знаков). null — неправильная.</summary>
    public static string CleanRoom(string r)
    {
        r = (r ?? "").Trim().ToLowerInvariant();
        return r.Length <= 32 && r.All(ch => ch is >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_') ? r : null;
    }

    public static StationProgram Find(string id) => Programs.FirstOrDefault(p => p.Id == id);

    public static string ExePath(StationProgram p) =>
        p.Paths.Select(x => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, x))).FirstOrDefault(File.Exists);

    public static void Init()
    {
        ui = SynchronizationContext.Current;
        DispatchLink.StationId = Id;
        DispatchLink.StationName = Environment.MachineName;
        DispatchLink.SettingsFile = Path.Combine(Dir, "server.txt");
        DispatchLink.Log += (m, _) => Say(m);
        DispatchLink.EventReceived += OnEvent;
        DispatchLink.PeersChanged += () =>
        {
            bool on = DispatchLink.Peer(TeacherId) != null;
            if (on && !teacherWasOnline) { Say(L.T("Преподаватель на связи")); Report(); }
            teacherWasOnline = on;
        };
    }

    static void Say(string m) => Log?.Invoke($"{DateTime.Now:HH:mm:ss}  {m}");

    static void OnEvent(string from, JsonElement data)
    {
        if (from != TeacherId) return;    // команды — только от преподавателя
        string kind = data.TryGetProperty("kind", out var k) ? k.GetString() : "";
        string Str(string name) => data.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : "";
        switch (kind)
        {
            case "t_assign":
                var err = Assign(Str("program"), Str("room"), Str("scheme"));
                if (err != null) Say(L.T("Не удалось запустить станцию: ") + err);
                break;
            case "t_launcher": Report(); break;
            case "t_lang": var lang = Str("lang"); if (lang.Length > 0) L.Set(lang); break;
        }
    }

    /// <summary>Запустить станцию program в комнате room (program = "" — закрыть). Ошибка — текст, иначе null.</summary>
    public static string Assign(string program, string room, string scheme = "")
    {
        program = (program ?? "").Trim().ToLowerInvariant();
        LastError = "";
        if (program.Length == 0)
        {
            if (Running) Say(L.T("Преподаватель закрыл станцию"));
            StopStation();
            Program = Room = Scheme = "";
            Report();
            return null;
        }
        var p = Find(program);
        var r = CleanRoom(room);
        if (p == null) LastError = L.F("неизвестная программа «{0}»", program);
        else if (r == null) LastError = L.F("неправильная комната «{0}» (латиница, цифры, - и _)", room);
        else if (ExePath(p) == null) LastError = L.F("не найдена программа {0} (ищу: {1})", L.T(p.Name), string.Join("; ", p.Paths));
        else if (!DispatchLink.Enabled) LastError = L.T("нет адреса сервера");
        if (LastError.Length > 0) { Report(); return LastError; }

        scheme ??= "";
        if (Running && Program == p.Id && Room == r && Scheme == scheme) { Report(); return null; }   // уже запущена так же
        StopStation();
        var psi = new ProcessStartInfo(ExePath(p)) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(ExePath(p))! };
        psi.ArgumentList.Add("--server"); psi.ArgumentList.Add(DispatchLink.Url);
        if (r.Length > 0) { psi.ArgumentList.Add("--room"); psi.ArgumentList.Add(r); }
        if (p.Id == "scheme" && scheme.Length > 0) psi.ArgumentList.Add(scheme);
        try
        {
            proc = Process.Start(psi);
            proc.EnableRaisingEvents = true;
            var mine = proc;
            proc.Exited += (_, _) => Post(() =>
            {
                if (mine != proc) return;    // это была прошлая станция — её закрыли ради новой
                Say(L.F("Станция {0} закрыта", L.T(p.Name)));
                Report();
            });
        }
        catch (Exception ex) { proc = null; LastError = ex.Message; Report(); return LastError; }
        Program = p.Id; Room = r; Scheme = scheme;
        Say(L.F("Запущена станция {0}, {1}", L.T(p.Name), r.Length > 0 ? L.F("комната {0}", r) : L.T("без комнаты")));
        Report();
        return null;
    }

    /// <summary>Закрыть станцию, которую запустил пускатель (сначала по-хорошему, через 5 с — принудительно).</summary>
    public static void StopStation()
    {
        var p = proc;
        proc = null;
        if (p == null) return;
        try
        {
            if (p.HasExited) return;
            p.CloseMainWindow();
            if (!p.WaitForExit(5000)) p.Kill(true);
        }
        catch { }
    }

    /// <summary>Состояние — преподавателю (s_launcher) и окну.</summary>
    public static void Report()
    {
        if (DispatchLink.Peer(TeacherId) != null)
            DispatchLink.SendEvent(TeacherId, new
            {
                kind = "s_launcher",
                pc = Environment.MachineName,
                programs = Programs.Where(x => ExePath(x) != null).Select(x => x.Id).ToArray(),
                program = Program,
                room = Room,
                running = Running,
                error = LastError,
            });
        Changed?.Invoke();
    }

    static void Post(Action a)
    {
        if (ui != null) ui.Post(_ => a(), null); else a();
    }
}
