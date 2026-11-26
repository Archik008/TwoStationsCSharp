using StationApp.Core;
using StationApp.Ui;

namespace StudentApp;

// =====================================================================
//  ОКНО ПУСКАТЕЛЯ «СТУДЕНТ»  [ДОБАВЛЕНО 26.11.2026]
//  Адрес сервера, какая станция назначена этому ПК, журнал. Вручную (без преподавателя) — тоже можно.
// =====================================================================

public sealed class StudentForm : Form
{
    readonly TextBox txtServer = new() { Width = 230 };
    readonly Button btnConnect = new() { Text = "Подключить", AutoSize = true };
    readonly Label lblLink = new() { AutoSize = true, Padding = new Padding(0, 6, 0, 0) };
    readonly Label lblTask = new() { AutoSize = false, Dock = DockStyle.Top, Height = 70, Font = new Font("Segoe UI", 14f, FontStyle.Bold),
                                     TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(8, 0, 0, 0) };
    readonly ComboBox cbProgram = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
    readonly TextBox txtRoom = new() { Width = 60, Text = "1" };
    readonly Button btnStart = new() { Text = "Запустить", AutoSize = true };
    readonly Button btnClose = new() { Text = "Закрыть станцию", AutoSize = true };
    readonly ListBox log = new() { Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true };

    public StudentForm()
    {
        Text = L.F("Студент — рабочее место {0}", Environment.MachineName);
        Tag = "keeptext";
        Font = new Font("Segoe UI", 10f);
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(720, 520);
        MinimumSize = new Size(560, 380);

        Launcher.Log += m => { log.Items.Add(m); log.TopIndex = Math.Max(0, log.Items.Count - 1); };
        Launcher.Changed += UpdateView;
        DispatchLink.StatusChanged += UpdateView;
        DispatchLink.PeersChanged += UpdateView;
        Launcher.Init();

        Control Row(params Control[] cs)
        {
            var p = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(6, 4, 6, 0) };
            foreach (var c in cs) { c.Margin = new Padding(3, 3, 3, 3); p.Controls.Add(c); }
            return p;
        }
        Label Lbl(string t) => new() { Text = t, AutoSize = true, Padding = new Padding(0, 6, 0, 0) };

        foreach (var p in Launcher.Programs) cbProgram.Items.Add(L.T(p.Name));
        cbProgram.SelectedIndex = 0;

        var manual = new GroupBox { Text = "Вручную, без преподавателя", Dock = DockStyle.Top, Height = 70 };
        var mrow = Row(Lbl("Станция:"), cbProgram, Lbl("Комната:"), txtRoom, btnStart, btnClose);
        mrow.Dock = DockStyle.Fill;
        manual.Controls.Add(mrow);

        var logBox = new GroupBox { Text = "Журнал", Dock = DockStyle.Fill };
        logBox.Controls.Add(log);

        Controls.Add(logBox);
        Controls.Add(manual);
        Controls.Add(lblTask);
        Controls.Add(Row(Lbl("Сервер:"), txtServer, btnConnect, lblLink, LangUi.Selector()));

        txtServer.Text = DispatchLink.ServerArg ?? DispatchLink.LoadSettings().address;
        btnConnect.Click += (_, _) =>
        {
            DispatchLink.SaveSettings(txtServer.Text.Trim(), true);
            DispatchLink.Start(txtServer.Text.Trim());
        };
        txtServer.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { btnConnect.PerformClick(); e.SuppressKeyPress = true; } };
        btnStart.Click += (_, _) =>
        {
            var err = Launcher.Assign(Launcher.Programs[cbProgram.SelectedIndex].Id, txtRoom.Text);
            if (err != null) MessageBox.Show(this, err, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        };
        btnClose.Click += (_, _) => Launcher.Assign("", "");

        Shown += (_, _) =>
        {
            DispatchLink.StartFromSettings();
            if (!DispatchLink.Enabled) Say("Впишите адрес сервера (его видно в программе «Преподаватель») и нажмите «Подключить».");
            Say(L.F("Имя этого ПК на сервере: {0}", Launcher.Id));
            UpdateView();
        };
        FormClosing += (_, e) =>
        {
            if (Launcher.Running && MessageBox.Show(this, L.T("Станция ещё работает. Закрыть пускатель? Станция останется открытой."),
                    Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                e.Cancel = true;
        };
        FormClosed += (_, _) => DispatchLink.Stop(quiet: true);
    }

    void Say(string m) { log.Items.Add($"{DateTime.Now:HH:mm:ss}  {L.T(m)}"); log.TopIndex = Math.Max(0, log.Items.Count - 1); }

    void UpdateView()
    {
        if (IsDisposed) return;
        bool teacher = DispatchLink.Peer(Launcher.TeacherId) != null;
        LangUi.SetText(lblLink, !DispatchLink.Enabled ? "Связь: выключена"
                              : !DispatchLink.IsConnected ? "Связь: нет сервера"
                              : teacher ? "Связь: есть, преподаватель на связи" : "Связь: есть, преподавателя нет");
        lblLink.ForeColor = DispatchLink.IsConnected ? (teacher ? Color.DarkGreen : Color.DarkGoldenrod) : Color.Firebrick;

        var p = Launcher.Find(Launcher.Program);
        string task = Launcher.Running && p != null
            ? L.F("Запущена станция: {0}", L.T(p.Name)) + (Launcher.Room.Length > 0 ? ", " + L.F("комната {0}", Launcher.Room) : "")
            : Launcher.LastError.Length > 0 ? L.T("Ошибка: ") + Launcher.LastError
            : p != null ? L.F("Станция {0} закрыта", L.T(p.Name))
            : L.T("Ждём, когда преподаватель назначит станцию");
        lblTask.Tag = "nolang";
        lblTask.Text = task;
        lblTask.ForeColor = Launcher.Running ? Color.DarkGreen : Launcher.LastError.Length > 0 ? Color.Firebrick : Color.FromArgb(60, 60, 60);
        btnClose.Enabled = Launcher.Running;
    }
}
