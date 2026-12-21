using System.Text.Json;

namespace TeacherApp;

// =====================================================================
//  ВКЛАДКА «ЗАДАНИЯ МАШИНИСТАМ»  [ДОБАВЛЕНО 21.12.2026]
//  Слева — шаблоны (свои задания, хранятся); посередине — задание: название, текст (любой), условие для
//  самопроверки (станция, участок / путь, стоять, вагонов не меньше) и срок; справа — машинисты на связи.
//  «Отправить» — выбранным машинистам. Внизу — выданные задания и их итог: «Засчитать», «Не засчитать», «Отменить».
// =====================================================================

public static class DriverTasksTab
{
    sealed class StItem(StationRt st)
    {
        public readonly StationRt St = st;
        public override string ToString() => St == null ? "любая" : St.Name;
    }

    public static TabPage Build(Form owner)
    {
        var page = new TabPage("Задания машинистам");
        var font = new Font("Segoe UI", 10f);
        var bold = new Font("Segoe UI", 10f, FontStyle.Bold);
        static Label Lb(string t, int top = 8) => new() { Text = t, AutoSize = true, Margin = new Padding(4, top, 4, 0) };
        static Button Bt(string t) => new() { Text = t, AutoSize = true, Margin = new Padding(4), Padding = new Padding(4, 2, 4, 2) };

        // ---- шаблоны ----
        var lstTpl = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false };
        var bNew = Bt("Новое задание");
        var bSaveTpl = Bt("Сохранить как шаблон");
        var bSend = Bt("Отправить отмеченным ▶");
        bSend.Font = bold;
        var bDelTpl = Bt("Удалить шаблон");
        var tplBox = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        tplBox.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        tplBox.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        tplBox.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        tplBox.Controls.Add(Lb("Мои задания (шаблоны):", 6));
        tplBox.Controls.Add(lstTpl);
        tplBox.Controls.Add(new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Controls = { bNew, bSaveTpl, bDelTpl } });

        // ---- задание ----
        var txtTitle = new TextBox { Width = 420 };
        var txtText = new TextBox { Multiline = true, Width = 420, Height = 80, ScrollBars = ScrollBars.Vertical };
        var cbSt = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
        var cbSec = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, Width = 200 };
        var chkStop = new CheckBox { Text = "и остановиться на нём", AutoSize = true, Checked = true, Margin = new Padding(4, 6, 4, 0) };
        var numWag = new NumericUpDown { Minimum = 0, Maximum = 200, Width = 70 };
        var numMin = new NumericUpDown { Minimum = 0, Maximum = 600, Width = 70 };
        var lblGoal = new Label { AutoSize = true, MaximumSize = new Size(440, 0), ForeColor = Color.DimGray, Margin = new Padding(4, 6, 4, 4) };
        var ed = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(6) };
        FlowLayoutPanel Line(params Control[] c) { var r = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty }; r.Controls.AddRange(c); return r; }
        ed.Controls.Add(new Label { Text = "Задание", AutoSize = true, Font = bold, Margin = new Padding(4, 4, 4, 2) });
        ed.Controls.Add(Lb("Название (коротко — видно машинисту в кабине):", 4));
        ed.Controls.Add(txtTitle);
        ed.Controls.Add(Lb("Что сделать (любой текст):", 6));
        ed.Controls.Add(txtText);
        ed.Controls.Add(new Label { Text = "Проверка — необязательно. Задано условие — «Машинист» проверит его сам; не задано — машинист нажмёт «Выполнил».",
                                    AutoSize = true, MaximumSize = new Size(440, 0), ForeColor = Color.DimGray, Margin = new Padding(4, 10, 4, 2) });
        ed.Controls.Add(Line(Lb("Станция:"), cbSt));
        ed.Controls.Add(Line(Lb("Приехать на участок / путь:"), cbSec));
        ed.Controls.Add(chkStop);
        ed.Controls.Add(Line(Lb("Вагонов не меньше (0 — не проверять):"), numWag));
        ed.Controls.Add(Line(Lb("Срок, минут (0 — без срока):"), numMin));
        ed.Controls.Add(lblGoal);


        // ---- машинисты ----
        var lstDrv = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false };
        var bAll = Bt("Отметить всех");
        var drvBox = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        drvBox.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        drvBox.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        drvBox.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        drvBox.Controls.Add(Lb("Машинисты на связи — отметьте, кому:", 6));
        drvBox.Controls.Add(lstDrv);
        drvBox.Controls.Add(new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Controls = { bAll, bSend } });   // «Отправить» — всегда на виду, рядом с машинистами

        // ---- выданные ----
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = true, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            BackgroundColor = SystemColors.Window, AllowUserToResizeRows = false,
        };
        foreach (var (n, h, w) in new[] { ("at", "Выдано", 70), ("drv", "Машинист", 120), ("task", "Задание", 200), ("goal", "Условие", 170),
                                         ("st", "Состояние", 120), ("note", "Примечание", 170), ("fin", "Итог в", 70) })
        { grid.Columns.Add(n, h); grid.Columns[n].FillWeight = w; }
        var bOk = Bt("Засчитать");
        var bBad = Bt("Не засчитать");
        var bCancel = Bt("Отменить");
        var chkOpen = new CheckBox { Text = "только невыполненные", AutoSize = true, Margin = new Padding(12, 8, 4, 0) };
        var gridBox = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        gridBox.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        gridBox.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        gridBox.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        gridBox.Controls.Add(new Label { Text = "Выданные задания", AutoSize = true, Font = bold, Margin = new Padding(4, 6, 4, 2) });
        gridBox.Controls.Add(grid);
        gridBox.Controls.Add(new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Controls = { bOk, bBad, bCancel, chkOpen } });

        // ---- раскладка ----
        var top = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1 };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 260));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 480));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        top.Controls.Add(tplBox, 0, 0);
        top.Controls.Add(ed, 1, 0);
        top.Controls.Add(drvBox, 2, 0);
        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, FixedPanel = FixedPanel.Panel1 };
        split.Panel1.Controls.Add(top);
        split.Panel2.Controls.Add(gridBox);
        page.Controls.Add(split);
        page.Font = font;
        owner.Shown += (_, _) => { try { split.SplitterDistance = Math.Max(420, split.Height - 230); } catch { } };   // внизу — таблица на ~8 строк

        // ================= поведение =================
        string editId = "";   // шаблон, который правим ("" — новое задание)

        DriverTaskTemplate FromForm()
        {
            var st = (cbSt.SelectedItem as StItem)?.St;
            return new DriverTaskTemplate
            {
                Id = editId, Title = txtTitle.Text.Trim(), Text = txtText.Text.Trim(),
                Station = st?.Id ?? "", StationName = st?.Name ?? "", Section = cbSec.Text.Trim(),
                Stop = chkStop.Checked, Wagons = (int)numWag.Value, Minutes = (int)numMin.Value,
            };
        }

        void ShowGoal()
        {
            var t = FromForm();
            lblGoal.Text = "Проверка: " + t.Goal() + (t.Minutes > 0 ? $"; срок {t.Minutes} мин" : "; без срока");
            chkStop.Enabled = t.Section.Length > 0;
        }

        void FillStations()
        {
            var cur = (cbSt.SelectedItem as StItem)?.St?.Id;
            var items = new List<StItem> { new(null) };
            items.AddRange(Classroom.Stations.Values.Where(s => s.Online).OrderBy(s => s.Name).Select(s => new StItem(s)));
            if (cbSt.Items.Count == items.Count &&
                string.Join("|", items.Select(i => i.St?.Id)) == string.Join("|", cbSt.Items.Cast<StItem>().Select(i => i.St?.Id))) return;
            cbSt.BeginUpdate();
            cbSt.Items.Clear();
            foreach (var i in items) cbSt.Items.Add(i);
            cbSt.SelectedItem = items.FirstOrDefault(i => i.St?.Id == cur) ?? items[0];
            cbSt.EndUpdate();
        }

        // участки станции — из списка объектов (s_objects), который станция присылает по запросу
        string secFor = "";
        void FillSections()
        {
            var st = (cbSt.SelectedItem as StItem)?.St;
            if (st == null) { if (secFor != "") { cbSec.Items.Clear(); secFor = ""; } return; }
            if (st.Objects == null) { if (secFor != st.Id + "?") { secFor = st.Id + "?"; Classroom.RequestObjects(st); } return; }
            if (secFor == st.Id) return;
            secFor = st.Id;
            string text = cbSec.Text;
            cbSec.Items.Clear();
            try
            {
                if (st.Objects.Value.TryGetProperty("sections", out var a) && a.ValueKind == JsonValueKind.Array)
                    foreach (var x in a.EnumerateArray().Select(x => x.TryGetProperty("label", out var l) ? l.GetString() ?? "" : "")
                                       .Where(x => x.Length > 0).Distinct().OrderBy(x => x, StringComparer.CurrentCulture))
                        cbSec.Items.Add(x);
            }
            catch { }
            cbSec.Text = text;
        }

        void FillTemplates(string select = null)
        {
            lstTpl.BeginUpdate();
            lstTpl.Items.Clear();
            foreach (var t in DriverTasks.Templates) lstTpl.Items.Add(t);
            lstTpl.EndUpdate();
            if (select != null) lstTpl.SelectedItem = DriverTasks.Templates.FirstOrDefault(t => t.Id == select);
        }

        void FillDrivers()
        {
            var on = DriverTasks.Drivers.Values.Where(d => d.Online).OrderBy(d => d.ToString()).ToList();
            if (string.Join("|", on.Select(d => d.Id + d)) == string.Join("|", lstDrv.Items.Cast<DriverTasks.DriverRt>().Select(d => d.Id + d))) return;
            var checkedIds = lstDrv.CheckedItems.Cast<DriverTasks.DriverRt>().Select(d => d.Id).ToHashSet();
            lstDrv.BeginUpdate();
            lstDrv.Items.Clear();
            foreach (var d in on) lstDrv.Items.Add(d, checkedIds.Contains(d.Id));
            lstDrv.EndUpdate();
        }

        List<DriverTask> shown = new();
        string shownSig = null;   // задания меняются на месте — сравниваем текст строк, а не сами задания
        void FillGrid()
        {
            var rows = DriverTasks.Issued.Where(t => !chkOpen.Checked || t.Open).OrderByDescending(t => t.Issued).Take(500).ToList();
            var sel = grid.SelectedRows.Cast<DataGridViewRow>().Select(r => shown.ElementAtOrDefault(r.Index)?.Id).ToHashSet();
            string sig = string.Join("\n", rows.Select(t => t.Id + "|" + t.State + "|" + t.StateText + "|" + t.Note));
            if (sig == shownSig) return;
            shownSig = sig;
            int first = grid.FirstDisplayedScrollingRowIndex;
            shown = rows;
            grid.Rows.Clear();
            foreach (var t in rows)
            {
                int i = grid.Rows.Add(t.Issued.ToString("HH:mm"), t.DriverName, t.ToString() + (t.Title.Length > 0 && t.Text.Length > 0 ? " — " + t.Text : ""),
                                      t.Goal() + (t.Minutes > 0 ? $", {t.Minutes} мин" : ""), t.StateText, t.Note, t.Finished?.ToString("HH:mm") ?? "");
                grid.Rows[i].DefaultCellStyle.ForeColor = t.State switch
                {
                    "done" => Color.DarkGreen, "failed" => Color.DarkRed, "cancelled" => Color.Gray, _ => SystemColors.ControlText
                };
                grid.Rows[i].Selected = sel.Contains(t.Id);
            }
            if (first >= 0 && first < grid.Rows.Count) grid.FirstDisplayedScrollingRowIndex = first;
        }

        List<DriverTask> Picked() => grid.SelectedRows.Cast<DataGridViewRow>().Select(r => shown.ElementAtOrDefault(r.Index)).Where(t => t != null).ToList();

        void Load(DriverTaskTemplate t)
        {
            editId = t?.Id ?? "";
            txtTitle.Text = t?.Title ?? "";
            txtText.Text = t?.Text ?? "";
            FillStations();
            cbSt.SelectedItem = cbSt.Items.Cast<StItem>().FirstOrDefault(i => i.St?.Id == (t?.Station ?? "")) ?? cbSt.Items[0];
            if (t != null && t.Station.Length > 0 && (cbSt.SelectedItem as StItem)?.St == null)
                MessageBox.Show(owner, $"Станции «{t.StationName}» сейчас нет на связи — условие будет «любая станция», пока она не подключится.", page.Text);
            cbSec.Text = t?.Section ?? "";
            chkStop.Checked = t?.Stop ?? true;
            numWag.Value = Math.Clamp(t?.Wagons ?? 0, 0, 200);
            numMin.Value = Math.Clamp(t?.Minutes ?? 0, 0, 600);
            ShowGoal();
        }

        bool Valid(DriverTaskTemplate t)
        {
            if (t.Title.Length > 0 || t.Text.Length > 0) return true;
            MessageBox.Show(owner, "Напишите название или текст задания.", page.Text);
            return false;
        }

        lstTpl.SelectedIndexChanged += (_, _) => { if (lstTpl.SelectedItem is DriverTaskTemplate t) Load(t); };
        bNew.Click += (_, _) => { lstTpl.ClearSelected(); Load(null); txtTitle.Focus(); };
        bDelTpl.Click += (_, _) =>
        {
            if (lstTpl.SelectedItem is not DriverTaskTemplate t) return;
            if (MessageBox.Show(owner, $"Удалить шаблон «{t}»? Выданные задания останутся.", page.Text, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            DriverTasks.DeleteTemplate(t);
            FillTemplates();
            Load(null);
        };
        bSaveTpl.Click += (_, _) =>
        {
            var t = FromForm();
            if (!Valid(t)) return;
            DriverTasks.SaveTemplate(t);
            editId = t.Id;
            FillTemplates(t.Id);
        };
        bSend.Click += (_, _) =>
        {
            var t = FromForm();
            if (!Valid(t)) return;
            var to = lstDrv.CheckedItems.Cast<DriverTasks.DriverRt>().ToList();
            if (to.Count == 0) { MessageBox.Show(owner, "Отметьте машинистов справа (машинисты на связи).", page.Text); return; }
            if (t.Section.Length > 0 && t.Station.Length > 0 && cbSec.Items.Count > 0 && !cbSec.Items.Cast<string>().Contains(t.Section) &&
                MessageBox.Show(owner, $"На станции «{t.StationName}» нет участка «{t.Section}». Всё равно отправить?", page.Text, MessageBoxButtons.YesNo) != DialogResult.Yes)
                return;
            DriverTasks.Issue(t, to);
            FillGrid();
        };
        bAll.Click += (_, _) => { for (int i = 0; i < lstDrv.Items.Count; i++) lstDrv.SetItemChecked(i, true); };
        foreach (var c in new Control[] { txtTitle, cbSec }) c.TextChanged += (_, _) => ShowGoal();
        chkStop.CheckedChanged += (_, _) => ShowGoal();
        numWag.ValueChanged += (_, _) => ShowGoal();
        numMin.ValueChanged += (_, _) => ShowGoal();
        cbSt.SelectedIndexChanged += (_, _) => { FillSections(); ShowGoal(); };
        bOk.Click += (_, _) => { foreach (var t in Picked().Where(t => t.State != "done")) DriverTasks.SetState(t, "done", "засчитал преподаватель"); };
        bBad.Click += (_, _) => { foreach (var t in Picked().Where(t => t.State != "failed")) DriverTasks.SetState(t, "failed", "не засчитал преподаватель"); };
        bCancel.Click += (_, _) => { foreach (var t in Picked().Where(t => t.Open)) DriverTasks.SetState(t, "cancelled", ""); };
        chkOpen.CheckedChanged += (_, _) => { shownSig = null; FillGrid(); };

        void Refresh()
        {
            if (page.IsDisposed) return;
            FillStations();
            FillSections();
            FillDrivers();
            FillGrid();
        }
        DriverTasks.Changed += Refresh;
        Classroom.Changed += Refresh;
        FillTemplates();
        Load(null);
        Refresh();
        return page;
    }
}
