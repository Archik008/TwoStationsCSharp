using StationApp.Core;

namespace StationApp.Model;

// =====================================================================
//  "СЕРДЦЕ" ПРОГРАММ СТАНЦИЙ, НАРИСОВАННЫХ В КОДЕ  [22.12.2026]
//  Как Model/ModelHost.cs «Станции по схеме»: одна модель и один таймер 10 раз в секунду. Макета Arduino нет.
// =====================================================================

public static class ModelHost
{
    public static RailModel Model { get; private set; }
    public static bool BlinkPhase { get; private set; }
    public static bool FastBlinkPhase { get; private set; }
    /// <summary>Имитация: соседние станции сами открывают свои светофоры, когда к ним идёт поезд.</summary>
    public static bool AutoNeighbours;

    /// <summary>Что-то поменялось — окну пора перерисоваться.</summary>
    public static event Action Changed;
    /// <summary>Сообщение в журнал.</summary>
    public static event Action<string, LogKind> Log;

    /// <summary>[ИЗМЕНЕНО 22.12.2026] Связь с соседними станциями (кто сосед — в схеме (HandLayout.Join).</summary>
    public static NeighborLinks Dispatch { get; private set; }

    /// <summary>Папка настроек этой программы на ПК: язык, режим интерфейса, адрес сервера.</summary>
    public static readonly string SettingsDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), ThisStation.SettingsFolder);

    static System.Windows.Forms.Timer timer;
    static double blinkAcc, fastBlinkAcc;
    static bool dirty;

    public static void Start()
    {
        Model = new RailModel();
        // [ДОБАВЛЕНО 26.11.2026, третья правка] подсекции: сколько локомотивов и вагонов вмещает участок — по его длине на схеме
        Model.Trains.SectionSlots = Ui.ShuntUi.SlotsBy(() => Model.Layout.View.Geo);
        var il = Model.IL;
        il.Log += (m, k) => Log?.Invoke(m, k);
        il.Changed += () => dirty = true;

        DispatchLink.StationId = ThisStation.Id;
        DispatchLink.StationName = Model.Layout.View.Title;
        DispatchLink.SettingsFile = Path.Combine(SettingsDir, "server.txt");
        Ui.UiSettings.Load();     // режим интерфейса и панели (интерфейс.txt рядом с server.txt)
        Model.Trains.LocoSlots = Ui.UiSettings.LocoSlots;   // [ДОБАВЛЕНО 27.11.2026] подсекций на локомотив («Параметры»)
        Model.Trains.NumberFrom = (Model.Layout.Neighbors?.TrainNumbers ?? 0) / 2 * 2;
        Dispatch = new NeighborLinks(Model.Layout, Model.Trains, true);
        DispatchLink.StatusChanged += OnDispatchChanged;
        DispatchLink.PeersChanged += OnDispatchChanged;
        DispatchLink.Log += (m, k) => Log?.Invoke(m, k);
        Training.Init(il, Model.Trains);
        Training.SpawnSources.AddRange(Model.Layout.View.SpawnButtons);
        Model.Layout.Started();

        timer = new System.Windows.Forms.Timer { Interval = 100 };
        timer.Tick += (_, _) => OnTimer();
        timer.Start();
    }

    public static void Stop()
    {
        timer?.Stop();
        ArduinoLink.Disconnect();
        DispatchLink.Stop(quiet: true);
    }

    public static void MarkDirty() => dirty = true;

    static void OnDispatchChanged()
    {
        Dispatch.Apply();
        dirty = true;
    }

    static void OnTimer()
    {
        const double dt = 0.1;
        if (AutoNeighbours)
            foreach (var sig in Model.IL.Signals.Values)
                if (sig.Kind == SignalKind.Neighbor && !sig.NeighborOpen) { sig.NeighborOpen = true; dirty = true; }
        Model.Layout.Tick();
        double mdt = Training.ModelDt(dt);
        Model.IL.Tick(mdt);
        Model.Trains.Tick(mdt);
        if (Model.Trains.AnyMoved()) dirty = true;     // [ДОБАВЛЕНО 11.12.2026] поезд едет по участку — ярлык движется
        Training.Tick(dt);
        Dispatch.Tick();

        blinkAcc += dt;
        if (blinkAcc >= 0.5)
        {
            blinkAcc = 0;
            BlinkPhase = !BlinkPhase;
            dirty = true;
        }

        fastBlinkAcc += dt;
        if (fastBlinkAcc >= 0.199)
        {
            fastBlinkAcc = 0;
            FastBlinkPhase = !FastBlinkPhase;
            if (Model.IL.ActiveRoutes.Any(r => r.Setting)) dirty = true;
        }

        if (dirty)
        {
            dirty = false;
            Changed?.Invoke();
        }
    }

    /// <summary>Строка для окна: что сейчас говорят датчики (макета нет).</summary>
    public static string SensorStatusText => "Датчики: нет связи с Arduino";
}
