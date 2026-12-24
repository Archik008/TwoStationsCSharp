using StationApp.Model;

namespace StationApp;

static class Program
{
    /// <summary>Точка входа программы станции, нарисованной в коде.</summary>
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        try { Directory.CreateDirectory(ModelHost.SettingsDir); } catch { }
        Core.L.Init(Path.Combine(ModelHost.SettingsDir, "lang.txt"));
        Ui.LangUi.Install();
        Ui.SchemeStyle.Load();
        ModelHost.Start();
        Ai.AiStation.Install();              // ИИ-помощник: журнал программы и «показ мышью»
        Ui.UiSettings.AiAvailable = true;

        // служебное: <программа>.exe --shot файл.png [engineer|training|work|classic] — снимок окна за краем экрана (проверка схемы)
        int si = Array.IndexOf(args, "--shot");
        if (si >= 0 && args.Length > si + 1)
        {
            if (args.Length > si + 2)
                Ui.UiSettings.SetMode(args[si + 2] switch
                {
                    "training" => Ui.UiMode.Training, "work" => Ui.UiMode.Work, "classic" => Ui.UiMode.Classic, _ => Ui.UiMode.Engineer
                });
            using var sf = new HandStationForm
            {
                StartPosition = FormStartPosition.Manual, Location = new Point(-6000, 0), Size = new Size(1920, 1040), ShowInTaskbar = false
            };
            sf.Show();
            for (int k = 0; k < 40; k++) { Application.DoEvents(); Thread.Sleep(50); }
            using var bmp = new Bitmap(sf.Width, sf.Height);
            sf.DrawToBitmap(bmp, new Rectangle(0, 0, sf.Width, sf.Height));
            bmp.Save(args[si + 1]);
            ModelHost.Stop();
            return;
        }

        var form = new HandStationForm { WindowState = FormWindowState.Maximized };
        Application.Run(form);
        ModelHost.Stop();
    }
}
