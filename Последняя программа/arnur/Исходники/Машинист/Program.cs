using DncApp;

namespace DriverApp;

// =====================================================================
//  Программа «Машинист»  [ДОБАВЛЕНО 01.12.2026]
//  Окно — то же, что у ДНЦ (DncForm в режиме машиниста): лента схем всех станций на связи, без пульта и режимов.
//  Слева — панель машиниста (DriverPanel): выбрать локомотив, «Вперёд / Стоп / Назад», прицепить / отцепить,
//  добавить / убрать вагон. На сервере — под своим именем "drv-…" (на каждом ПК своё: машинистов несколько).
//  Команды выполняет станция, где локомотив (Core/Driver.cs), — когда ДНЦ включил ручное управление.
// =====================================================================

static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        // свои настройки (сервер, лента), не ДНЦ: Settings берёт папку из DNC_DATA_DIR
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DNC_DATA_DIR")))
            Environment.SetEnvironmentVariable("DNC_DATA_DIR",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StationDriver"));
        StationApp.Core.L.Init(Path.Combine(Settings.Dir, "lang.txt"));
        StationApp.Ui.LangUi.Install();
        // на одном ПК — один машинист (имя на сервере зависит от ПК)
        using var single = new Mutex(true, "DriverApp_ArnurRail", out bool first);
        if (!first) { MessageBox.Show(StationApp.Core.L.T("Программа «Машинист» уже запущена."), StationApp.Core.L.T("Машинист")); return; }
        Settings.Load();
        Net.Me = DriverId();
        Net.MyName = "Машинист " + Environment.MachineName;
        Net.Admin = false;
        DncForm.DriverMode = true;
        DncForm.ExtraSide = () => new DriverPanel();
        // [ДОБАВЛЕНО 02.12.2026, ИЗМЕНЕНО 03.12.2026] два монитора, как у АКЖТ: одно окно, схемы | кабина (CabForm.cs)
        DncForm.CabFactory = Cab.Create;
        DncForm.CabScreen = Cab.Place;
        Application.Run(new DncForm());
    }

    /// <summary>Имя на сервере: "drv-" и 6 знаков от имени ПК (латиница и цифры) — у каждого ПК своё и не меняется.</summary>
    static string DriverId()
    {
        uint h = 2166136261;
        foreach (char c in Environment.MachineName.ToUpperInvariant()) { h ^= c; h *= 16777619; }
        return "drv-" + h.ToString("x8")[..6];
    }
}
