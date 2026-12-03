namespace StudentApp;

// Пускатель «Студент» — на каждом ПК класса: запускает станцию, которую назначил преподаватель.  [ДОБАВЛЕНО 26.11.2026]
static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        using var single = new Mutex(true, "StudentApp_ArnurRail", out bool first);
        if (!first) { MessageBox.Show("Пускатель «Студент» уже запущен.", "Студент"); return; }
        Directory.CreateDirectory(Launcher.Dir);
        StationApp.Core.L.Init(Path.Combine(Launcher.Dir, "lang.txt"));
        StationApp.Ui.LangUi.Install();
        Application.Run(new StudentForm());
    }
}
