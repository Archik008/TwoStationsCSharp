using System.IO.Ports;
using System.Text.Json;
using DncApp;
using StationApp.Core;

namespace DriverApp;

// =====================================================================
//  ПАНЕЛЬ МАШИНИСТА  [ДОБАВЛЕНО 01.12.2026]
//  Локомотивы всех станций на связи (станции отвечают s_drv_list на d_list раз в 0,7 с — Core/Driver.cs),
//  выбранный локомотив: «Взять» / «Отпустить», «◀ Назад» / «■ Стоп» / «Вперёд ▶», «Прицепить», «Отцепить…»,
//  «+ грузовой» / «+ пассажирский» / «− вагон». Команда уходит станции, где локомотив; ответ s_result — внизу.
//  Локомотив ушёл к соседу — выбор идёт за ним (тот же номер, ведёт этот машинист).
//  [ДОБАВЛЕНО 01.12.2026] В списке и поезда, поставленные ДСП вручную (пометка «поезд»): их машинист ведёт так же.
//  [ДОБАВЛЕНО 02.12.2026] Пульт на Arduino (Pult.cs): ручка контроллера — назад / стоп / вперёд, кнопки B1…B5 —
//  действия машиниста для выбранного локомотива. Порт и что на какой кнопке — файл «пульт.txt» в папке настроек.
//  «Вперёд» — куда смотрит кабина (её запоминает станция, когда машинист берёт локомотив).
//  [ДОБАВЛЕНО 02.12.2026] Части панели — группами (gHead, gList, gSpeed, gCtl, gPult): на одном мониторе — столбиком
//  в окне схем, на двух — в кабине (CabView — часть окна на втором мониторе) крупно, в две колонки (ToCab / ToSide, ScaleUi). Спидометр (SpeedGauge) —
//  расчётная скорость: только показывает, на движение не влияет.
//  [ИЗМЕНЕНО 03.12.2026] Кабина — только нужное машинисту: слева — локомотив, режим «Маневровый / Поездной»,
//  «Назад / Стоп / Вперёд», прицепка, отцепка, ответ станции; посередине — спидометр; справа вверху — локомотивный
//  светофор (AlsLight, показание присылает станция). [ИЗМЕНЕНО 03.12.2026, шестая правка] — блок КЛУБ-У. Список локомотивов, «Взять / Отпустить», вагоны и пульт —
//  на мониторе схем (в левой панели окна).
//  [ИЗМЕНЕНО 03.12.2026, вторая правка] Ползунок скорости (SpeedSlider) — под спидометром, рядом с «Вперёд»: задаёт
//  скорость локомотива (станция двигает его быстрее / медленнее). Кабина — по удобству: сверху слева — какой
//  локомотив и режим (смотреть), посередине — спидометр, под ним — ход и ползунок, ниже — прицепка (руки),
//  справа вверху — локомотивный светофор (на уровне глаз).
//  [ДОБАВЛЕНО 03.12.2026, третья правка] С пультом скорость задаёт ручка POT2 (0…1023 → 0…80 км/ч), а ползунок —
//  ПРЕДЕЛ (его ставят мышью, как раньше): станции уходит меньшее из двух — с ручки быстрее предела не поедет. Без
//  пульта ползунок — сама скорость, как раньше.
//  [ИЗМЕНЕНО 03.12.2026, восьмая правка] Поезд с пульта не ехал: на плате без второй ручки (или с ручкой в нуле) POT2 = 0 давало «скорость 0» —
//  локомотив стоял с включённым ходом. Теперь POT2 задаёт скорость, только когда её повернули (сдвиг ≥ 40 от
//  первого показания); пока не трогали или её нет — скорость с ползунка. И POT2 — 5…предел (не 0): остановка —
//  ручкой POT1 («стоп»), 0 км/ч — только ползунком мышью.
//  [ИЗМЕНЕНО 03.12.2026, девятая правка] По просьбе: направление — только кнопками окна («◀ Назад / ■ Стоп / Вперёд ▶»), ручка пульта — только
//  скорость: 0…1023 → 0…предел, ползунок окна повторяет её (подвинули ползунок мышью — действует, пока ручку не
//  повернут). Без пульта — ползунок мышью. Какая ручка — POT1 (по умолчанию) или POT2: «pot=2» в «пульт.txt».
//  Было: POT1 — назад / стоп / вперёд (5 диапазонов, рамки вокруг кнопок хода), POT2 — скорость с пределом-ползунком.
//  [ДОБАВЛЕНО 07.12.2026] Пульт с энкодерами (скетч DriverPult v2, Инструменты\Пульт_машиниста): энкодер «Реверс» — реверсор
//  (назад / 0 / вперёд; кнопки окна тоже, положение — рамкой вокруг кнопки), энкодер «Скорость» — щелчок ±5 км/ч
//  (ползунок повторяет; мышью — энкодер продолжит от нового). Кнопки: BTN1 — «Прицепить», BTN2 — «Отцепить
//  последний вагон», BTN3 — звук поезда (TrainSound, mp3: «sound=» в «пульт.txt», по умолчанию
//  Звуки\звук_поезда.mp3 рядом с Driver.exe). В окне — «🔊 Звук поезда» (проверить звук без пульта).
//  [ИЗМЕНЕНО 08.12.2026] Скетч v4: «Скорость» — рычаг с упором в нуле, ENC_SPD — положение (деление — 5 км/ч), скорость — по нему.
//  [ИЗМЕНЕНО 03.12.2026, четвёртая правка] Скорость — от 0 (было от 5): 0 — локомотив стоит, ход не сбрасывается
//  (станция: DriveKmh = −1 → в списке kmh = −1, здесь — 0, LocoKmh).
//  [ИЗМЕНЕНО 03.12.2026, шестая правка] «Режим» → «Тип локомотива»: маневровый — тепловоз CKD6E, до 80 км/ч, поездной —
//  ТЭ33А, до 120 км/ч (подпись под переключателем, lblType). Шкала ползунка и спидометра — до предела типа (MaxOf);
//  локомотивный светофор — блок КЛУБ-У (AlsLight).
//  [ДОБАВЛЕНО 03.12.2026, седьмая правка] Тип локомотива выбирает ДСП (ПКМ по поезду на схеме станции): у машиниста — только надпись
//  (lblType: «Поездной ТЭ33А — до 120 км/ч»), было — переключатель «Маневровый / Поездной». Кнопок вагонов
//  («+ грузовой», «+ пассажирский», «− вагон») нет — и на кнопках пульта тоже. Лента схем едет за выбранным
//  локомотивом, когда он переходит на другой участок (Follow → DncForm.FollowTrain).
//  [ДОБАВЛЕНО 17.12.2026] Кнопка «🔑 Запуск двигателя» (под прицепкой; на пульте — действие engine): звук запуска
//  (EngineSound, «engine_sound=» в «пульт.txt», по умолчанию Звуки\звук_двигателя.wav), повторно — заглушить.
//  [ИЗМЕНЕНО 17.12.2026, вторая правка] Без запущенного двигателя локомотив не едет: «Вперёд / Назад» (окно, энкодеры
//  пульта) не уходят станции, у пульта с рычагами нет тяги; заглушили на ходу — «стоп» (с рычагами — выбег).
//  Было: на движение не влиял.
// =====================================================================

public class DriverPanel : FlowLayoutPanel
{
    record Wag(string N, string K, bool P);
    record Loco(string Station, int N, string Sec, string Cat, bool Sh, string Dir, string Cab, string Driver, bool Drive,
                string Waiting, bool Couple, bool Uncouple, List<Wag> Consist, bool IsLoco = true, double Step = 2,
                string Als = "", string Sig = "", string Asp = "",   // [ДОБАВЛЕНО 03.12.2026] локомотивный светофор
                int Kmh = 0,                                         // [ДОБАВЛЕНО 03.12.2026] скорость ползунка (0 — не задана)
                string Scheme = "", float X = -1);                   // [ДОБАВЛЕНО 03.12.2026, седьмая правка] где на чертеже (лента едет за локомотивом)

    class StationLocos
    {
        public bool Manual;
        public List<Loco> Locos = new();
        public long At;
    }

    readonly Dictionary<string, StationLocos> data = new();
    readonly ListBox list = new() { Width = 262, Height = 150, IntegralHeight = false };
    readonly Label lblMode = new() { AutoSize = true, MaximumSize = new Size(262, 0), Margin = new Padding(3, 2, 3, 4) };
    readonly Label lblSel = new() { AutoSize = true, MaximumSize = new Size(262, 0), Margin = new Padding(3, 4, 3, 4) };
    readonly Label lblMsg = new() { AutoSize = true, MaximumSize = new Size(262, 0), Margin = new Padding(3, 4, 3, 4) };
    readonly System.Windows.Forms.Timer timer = new() { Interval = 700 };
    readonly ToolTip tips = new();
    readonly List<Button> needSel = new();
    // [ДОБАВЛЕНО 02.12.2026] группы панели (кабина на втором мониторе) и спидометр
    readonly FlowLayoutPanel gHead = Group(), gList = Group(), gSpeed = Group(), gPult = Group();
    readonly SpeedGauge gauge = new();
    // [ДОБАВЛЕНО 03.12.2026] локомотивный светофор, режим, вагоны (вагоны — не в кабине)
    readonly FlowLayoutPanel gAls = Group();   // [ДОБАВЛЕНО 03.12.2026, седьмая правка] было и gWag — вагоны (кнопки убраны)
    // [ДОБАВЛЕНО 03.12.2026, вторая правка] управление делится: gInfo — локомотив и режим, gDrive — ход, ползунок, прицепка
    readonly FlowLayoutPanel gInfo = Group(), gDrive = Group();
    FlowLayoutPanel moveRow;
    readonly SpeedSlider slider = new();
    readonly Label lblNo = new() { AutoSize = true, Font = new Font("Segoe UI", 13f, FontStyle.Bold), Margin = new Padding(3, 6, 3, 0) };
    int sentKmh;
    long sentAt;
    readonly AlsLight als = new();
    // [ДОБАВЛЕНО 03.12.2026, шестая правка] под «Тип локомотива»: серия и предельная скорость
    readonly Label lblType = new() { AutoSize = true, Font = new Font("Segoe UI", 10f, FontStyle.Bold), ForeColor = Color.FromArgb(40, 110, 190), Margin = new Padding(3, 2, 3, 6) };
    readonly Label lblSig = new() { AutoSize = true, MaximumSize = new Size(210, 0), Margin = new Padding(3, 6, 3, 4) };
    readonly System.Windows.Forms.Timer speedTimer = new() { Interval = 100 };
    float speed;
    string moveDir = "";
    (string station, int n)? sel;
    bool filling;
    int seq;

    public DriverPanel()
    {
        FlowDirection = FlowDirection.TopDown;
        WrapContents = false;
        AutoSize = true;
        Margin = new Padding(0, 6, 0, 0);
        gHead.Controls.Add(new Label { Text = "Машинист", AutoSize = true, Font = new Font("Segoe UI", 12f, FontStyle.Bold), Margin = new Padding(3, 8, 3, 2) });
        gHead.Controls.Add(lblMode);
        gList.Controls.Add(new Label { Text = "Локомотивы и поезда, поставленные ДСП:", AutoSize = true, MaximumSize = new Size(262, 0), Margin = new Padding(3, 4, 3, 2) });   // [ИЗМЕНЕНО 01.12.2026]
        list.SelectedIndexChanged += (_, _) =>
        {
            if (filling) return;
            sel = list.SelectedItem is Item it ? (it.L.Station, it.L.N) : null;
            ShowSel();
        };
        tips.SetToolTip(list, "Локомотивы (маневровые и категории «локомотив») и поезда, поставленные ДСП вручную, всех станций на связи.\nПоезда по расписанию идут по сигналам — их здесь нет. Выберите свой");
        gList.Controls.Add(list);
        // [ИЗМЕНЕНО 03.12.2026] «Взять / Отпустить» — под списком (на мониторе схем), было — в управлении (в кабине)
        gList.Controls.Add(Row(Btn("Взять", "d_take", "Взять локомотив: вести его будете вы (другие машинисты — нет)"),
                         Btn("Отпустить", "d_release", "Отпустить локомотив — его сможет взять другой машинист")));
        AddTasksUi();   // [ДОБАВЛЕНО 21.12.2026] задания преподавателя
        gSpeed.Controls.Add(gauge);
        // [ДОБАВЛЕНО 03.12.2026] локомотивный светофор
        gAls.FlowDirection = FlowDirection.LeftToRight;
        gAls.Controls.Add(als);
        gAls.Controls.Add(lblSig);
        // [ИЗМЕНЕНО 03.12.2026, шестая правка] локомотивный светофор — блок КЛУБ-У
        // [ДОБАВЛЕНО 07.12.2026] + два зелёных АЛС-ЕН сверху
        tips.SetToolTip(als, "КЛУБ-У: сверху два зелёных АЛС-ЕН, затем зелёный, жёлтый, красный с жёлтым, красный, белый.\n" +
                             "Жёлтый и зелёный — свободны два блок-участка, жёлтый и два зелёных — три; у маневрового — белый");
        gInfo.Controls.Add(lblNo);   // [ДОБАВЛЕНО 03.12.2026, вторая правка] номер — крупно
        gInfo.Controls.Add(lblSel);
        // [ИЗМЕНЕНО 03.12.2026, шестая правка] тип локомотива; было «Режим:»
        // [ДОБАВЛЕНО 03.12.2026, седьмая правка] только надпись: тип выбирает ДСП. Было — переключатель «Маневровый / Поездной» (ModeBtn)
        gInfo.Controls.Add(new Label { Text = "Тип локомотива:", AutoSize = true, Margin = new Padding(3, 8, 3, 0) });
        gInfo.Controls.Add(lblType);   // [ДОБАВЛЕНО 03.12.2026, шестая правка] CKD6E / ТЭ33А и предельная скорость
        gInfo.Controls.Add(lblTaskCab);   // [ДОБАВЛЕНО 21.12.2026] в кабине — текущее задание преподавателя
        tips.SetToolTip(lblType, "Тип локомотива выбирает дежурный по станции (ДСП): ПКМ по поезду на схеме станции");
        var bBack = Btn("◀ Назад", "d_move", "Ехать назад (от кабины) до «Стоп» или препятствия", ("dir", "back"));
        var bStop = Btn("■ Стоп", "d_move", "Остановиться", ("dir", "stop"));
        var bFwd = Btn("Вперёд ▶", "d_move", "Ехать вперёд (куда смотрит кабина) до «Стоп» или препятствия", ("dir", "fwd"));
        // [ИЗМЕНЕНО 02.12.2026] ширина 82 → 76: вокруг кнопок — рамки режима ручки пульта (HandleFrames)
        foreach (var b in new[] { bBack, bStop, bFwd }) { b.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold); b.MinimumSize = new Size(76, 40); }
        // свой цвет кнопки: иначе она берёт цвет рамки (BackColor наследуется от родителя) и заливается целиком
        foreach (var b in new[] { bBack, bFwd }) { b.BackColor = SystemColors.Control; b.UseVisualStyleBackColor = true; }
        bStop.BackColor = Color.FromArgb(200, 60, 50);
        bStop.ForeColor = Color.White;
        frBack = Frame(bBack); frStop = Frame(bStop); frFwd = Frame(bFwd);
        moveRow = Row(frBack, frStop, frFwd);
        gDrive.Controls.Add(moveRow);
        // [ДОБАВЛЕНО 03.12.2026, вторая правка] ползунок скорости: в кабине — в строке хода, справа от «Вперёд»;
        // на одном мониторе — строкой ниже (в узкой панели не помещается)
        slider.Changed += v =>
        {
            if (Selected() is not { } l) { Msg("Выберите локомотив в списке", false); return; }
            if (LeverOn) { Msg("С пультом скорость задаёт контроллер (рычаг)", false); return; }   // [ДОБАВЛЕНО 10.12.2026] ползунок вернёт TickLever
            // [ИЗМЕНЕНО 03.12.2026, девятая правка] и с пультом — как без него (было: с пультом ползунок — предел для POT2)
            sentKmh = v;
            sentAt = Environment.TickCount64;
            Send("d_speed", ("kmh", v));
        };
        tips.SetToolTip(slider, "Скорость локомотива, км/ч: тянуть мышью, колесо мыши или стрелки клавиатуры.\n" +
                                "Поедет с ней по «Вперёд» / «Назад» (и уже едущий — сразу)\n" +
                                "С пультом ползунок повторяет ручку скорости на пульте");   // [ИЗМЕНЕНО 03.12.2026, девятая правка] было: POT2 — скорость, ползунок — предел
        gDrive.Controls.Add(slider);
        var bUnc = new Button { Text = "Отцепить…", AutoSize = true, Margin = new Padding(2) };
        bUnc.Click += (_, _) => UncoupleMenu(bUnc);
        tips.SetToolTip(bUnc, "Отцепить вагоны: выбрать вагон, с которого отцепить (вагоны от локомотива по порядку)");
        needSel.Add(bUnc);
        gDrive.Controls.Add(Row(Btn("Прицепить", "d_couple", "Прицепиться к вагонам рядом или прицепить свои вагоны к поезду"), bUnc));
        // [ДОБАВЛЕНО 17.12.2026] запуск двигателя: звук запуска (EngineSound), повторно — заглушить
        bEngine = new Button { AutoSize = true, Margin = new Padding(2, 6, 2, 2), Font = new Font("Segoe UI", 10f, FontStyle.Bold) };
        bEngine.Click += (_, _) => EngineToggle();
        tips.SetToolTip(bEngine, "Запустить двигатель локомотива (звук запуска) или заглушить его.\nФайл звука — «engine_sound=» в «пульт.txt»");
        ShowEngine();
        // [ДОБАВЛЕНО 24.12.2026] двигатель и «🔊 Звук поезда» (её добавляет AddPultUi) — вместе: в кабине рядом, в левой панели — друг под другом
        engineRow.Controls.Add(bEngine);
        gDrive.Controls.Add(engineRow);
        gDrive.Controls.Add(lblMsg);
        // [ДОБАВЛЕНО 03.12.2026, седьмая правка] кнопки вагонов («+ грузовой», «+ пассажирский», «− вагон», группа gWag) убраны
        AddPultUi();   // [ДОБАВЛЕНО 02.12.2026]
        AddEspUi();    // [ДОБАВЛЕНО 24.12.2026] настоящий локомотив на макете (после AddPultUi: настройки читает LoadPult)
        Controls.AddRange(SideOrder);
        speedTimer.Tick += (_, _) => TickSpeed();
        speedTimer.Start();
        Cab.Panel = this;

        DispatchLink.EventReceived += OnEvent;
        Disposed += (_, _) => { DispatchLink.EventReceived -= OnEvent; timer.Dispose(); speedTimer.Dispose(); pult?.Dispose(); esp?.Dispose(); EngineSound.Stop(); };   // [ИЗМЕНЕНО 17.12.2026] + звук двигателя
        timer.Tick += (_, _) => Poll();
        timer.Start();
        Fill();
    }

    record Item(Loco L, string Text)
    {
        public override string ToString() => Text;
    }

    static FlowLayoutPanel Group() => new() { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Margin = Padding.Empty };

    /// <summary>[ДОБАВЛЕНО 03.12.2026] Части панели по порядку в левой панели окна (один монитор).</summary>
    Control[] SideOrder => new Control[] { gHead, gList, gTask, gSpeed, gAls, gInfo, gDrive, gPult, gEsp };   // [ДОБАВЛЕНО 03.12.2026, седьмая правка] без gWag; [ДОБАВЛЕНО 21.12.2026] gTask — задания

    // ---------------- задания преподавателя  [ДОБАВЛЕНО 21.12.2026] ----------------
    // Список заданий этого машиниста (DriverTasks.cs): выбрать — внизу текст, условие и срок; «✔ Выполнил» — для задания без
    // условия (с условием программа проверяет сама). В кабине (gInfo) — первое невыполненное задание и сколько осталось.
    readonly FlowLayoutPanel gTask = Group();
    readonly ListBox lstTask = new() { Width = 262, Height = 76, IntegralHeight = false };
    readonly Label lblTask = new() { AutoSize = true, MaximumSize = new Size(262, 0), Margin = new Padding(3, 2, 3, 2) };
    readonly Label lblTaskCab = new() { AutoSize = true, MaximumSize = new Size(262, 0), Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                                        ForeColor = Color.FromArgb(150, 80, 0), Margin = new Padding(3, 8, 3, 2) };
    Button bTaskDone;
    string tasksShown = "";
    long tasksCheckedAt;

    sealed class TaskRow(TaskItem t)
    {
        public readonly TaskItem T = t;
        public override string ToString() => (T.Open ? "● " : T.State == "done" ? "✔ " : "✖ ") + T.Name + (T.Open && T.LeftNow >= 0 ? $" ({T.LeftText})" : "");
    }

    void AddTasksUi()
    {
        gTask.Controls.Add(new Label { Text = "Задания преподавателя:", AutoSize = true, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), Margin = new Padding(3, 10, 3, 2) });
        gTask.Controls.Add(lstTask);
        gTask.Controls.Add(lblTask);
        bTaskDone = new Button { Text = "✔ Выполнил", AutoSize = true, Margin = new Padding(2), Enabled = false };
        bTaskDone.Click += (_, _) =>
        {
            if ((lstTask.SelectedItem as TaskRow)?.T is not { Open: true } t) return;
            var mine = All.FirstOrDefault(l => l.Driver == Net.Me);
            DriverTasks.Report(t, mine == null ? "" : $"№{mine.N} на {mine.Sec}");
            Msg("Отмечено: выполнено — ждите, что скажет преподаватель", true);
        };
        tips.SetToolTip(bTaskDone, "Задание выполнено — сообщить преподавателю (задания с условием программа проверяет сама)");
        gTask.Controls.Add(bTaskDone);
        lstTask.SelectedIndexChanged += (_, _) => ShowTask();
        DriverTasks.Changed += ShowTasks;
        DriverTasks.Arrived += t => { Msg(L.F("Новое задание: {0}", t.Name), true); System.Media.SystemSounds.Asterisk.Play(); };
        Disposed += (_, _) => DriverTasks.Changed -= ShowTasks;
        DriverTasks.Start();
        ShowTasks();
    }

    /// <summary>Список заданий (и в кабине — первое невыполненное); раз в секунду из TickSpeed — срок.</summary>
    void ShowTasks()
    {
        var rows = DriverTasks.List.OrderBy(t => t.Open ? 0 : 1).Select(t => new TaskRow(t)).ToList();
        string sig = string.Join("\n", rows.Select(r => r.ToString() + r.T.StateText));
        if (sig != tasksShown)
        {
            tasksShown = sig;
            string selId = (lstTask.SelectedItem as TaskRow)?.T.Id;
            lstTask.BeginUpdate();
            lstTask.Items.Clear();
            foreach (var r in rows) lstTask.Items.Add(r);
            lstTask.SelectedItem = rows.FirstOrDefault(r => r.T.Id == selId) ?? rows.FirstOrDefault();
            lstTask.EndUpdate();
        }
        gTask.Visible = rows.Count > 0;
        var cur = DriverTasks.List.FirstOrDefault(t => t.Open);
        lblTaskCab.Text = cur == null ? "" : L.F("Задание: {0}", cur.Name) + (cur.LeftNow >= 0 ? " · " + cur.LeftText : "");
        lblTaskCab.Visible = cur != null;
        ShowTask();
    }

    void ShowTask()
    {
        var t = (lstTask.SelectedItem as TaskRow)?.T;
        bTaskDone.Enabled = t is { Open: true, Auto: false, Sent: false };
        if (t == null) { lblTask.Text = ""; return; }
        lblTask.Text = (t.Text.Length > 0 && t.Text != t.Name ? t.Text + "\n" : "") +
                       L.F("Проверка: {0}", t.Goal()) + (t.Open && t.LeftNow >= 0 ? "\n" + t.LeftText : "") +
                       "\n" + L.F("Состояние: {0}", t.StateText) + (t.Note.Length > 0 ? $" ({L.T(t.Note)})" : "");
        lblTask.ForeColor = t.State switch { "done" => Color.DarkGreen, "failed" => Color.DarkRed, "cancelled" => Color.Gray, _ => SystemColors.ControlText };
    }

    /// <summary>Раз в секунду: условия заданий по своим локомотивам, оставшийся срок.</summary>
    void TickTasks()
    {
        long now = Environment.TickCount64;
        if (now - tasksCheckedAt < 1000) return;
        tasksCheckedAt = now;
        if (DriverTasks.List.Count == 0) return;
        DriverTasks.Check(All.Where(l => l.Driver == Net.Me).Select(l => (l.Station, l.N, l.Sec, l.Consist.Count, l.Drive)));
        ShowTasks();
    }

    // [ДОБАВЛЕНО 03.12.2026, седьмая правка] ModeBtn (кнопки «Маневровый / Поездной») убран: тип выбирает ДСП

    // ---------------- кабина на втором мониторе  [ДОБАВЛЕНО 02.12.2026] ----------------

    /// <summary>Панель — в кабине (CabView), а не в левой панели окна.</summary>
    public bool InCab => gDrive.Parent != this;

    /// <summary>[ИЗМЕНЕНО 03.12.2026] Перенести в кабину только нужное машинисту. Размер — по монитору кабины r.
    /// [ИЗМЕНЕНО 03.12.2026, вторая правка] по удобству (CabView — колонки 24 / 56 / 20 %, строки 56 / 44 %):
    /// слева вверху — номер, где стоит, режим; посередине — спидометр, под ним — «Назад / Стоп / Вперёд» и ползунок
    /// скорости, ниже — прицепка, отцепка, двигатель и звук поезда, ответ станции; справа вверху — локомотивный светофор.
    /// Остальное (список, «Взять / Отпустить», вагоны, пульт) остаётся в левой панели окна, на мониторе схем.</summary>
    public void ToCab(CabView v, Rectangle r)
    {
        int midW = (int)(r.Width * CabView.MidPart) - 60;
        // строка хода (3 кнопки в рамках и ползунок 290) ≈ 565 точек при k = 1 — во всю среднюю колонку
        float k = Math.Clamp(Math.Min(r.Height / 470f, midW / 565f), 1f, 2.4f);
        ScaleUi(k);
        int gw = (int)Math.Min(midW, r.Height * CabView.TopPart / 0.52f - 40);   // спидометр — во всю колонку, по высоте строки
        gauge.Size = new Size(gw, (int)(gw * 0.46f));
        int ah = (int)(r.Height * 0.56f);                                        // КЛУБ-У — «не большой, не маленький»
        als.Size = new Size((int)(ah * 0.24f), ah);   // [ДОБАВЛЕНО 07.12.2026] 7 огней (было 5): выше — 0,46 → 0,56, уже — 0,27 → 0,24   // [ИЗМЕНЕНО 03.12.2026, шестая правка] выше (0,42 → 0,46): надпись «КЛУБ-У»
        gAls.FlowDirection = FlowDirection.TopDown;
        engineRow.FlowDirection = FlowDirection.LeftToRight;   // [ДОБАВЛЕНО 24.12.2026] в кабине — в одну строку
        int leftW = (int)(r.Width * CabView.LeftPart) - 50;                       // подписи — во всю левую колонку
        lblSel.MaximumSize = new Size(leftW, 0);
        lblTaskCab.MaximumSize = new Size(leftW, 0);   // [ДОБАВЛЕНО 21.12.2026]
        lblMsg.MaximumSize = new Size(midW, 0);
        if (moveRow.Controls.Contains(slider) == false) moveRow.Controls.Add(slider);   // ползунок — справа от «Вперёд»
        slider.Margin = new Padding((int)(16 * k), (int)(2 * k), 0, 0);
        slider.Size = new Size((int)(290 * k), (int)(62 * k));   // в кабине — крупнее, вровень с кнопками хода
        if (!InCab)
        {
            v.Put(gInfo, 0, 0, AnchorStyles.Top | AnchorStyles.Left);
            v.Put(gSpeed, 1, 0, AnchorStyles.Bottom);
            v.Put(gDrive, 1, 1, AnchorStyles.Top);
            v.Put(gAls, 2, 0, AnchorStyles.Top | AnchorStyles.Right, rowSpan: 2);
        }
        ShowSel();   // подписи светофора — короче в кабине
    }

    /// <summary>Вернуть части панели в левую панель окна (один монитор), в обычном размере.</summary>
    public void ToSide()
    {
        ScaleUi(1f);
        gAls.FlowDirection = FlowDirection.LeftToRight;
        engineRow.FlowDirection = FlowDirection.TopDown;   // [ДОБАВЛЕНО 24.12.2026] в узкой панели — друг под другом
        foreach (var g in new[] { gInfo, gDrive, gSpeed, gAls }) g.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        if (slider.Parent != gDrive) { gDrive.Controls.Add(slider); gDrive.Controls.SetChildIndex(slider, 1); }   // под строкой хода
        if (InCab) { SuspendLayout(); foreach (var g in SideOrder) Controls.Add(g); ResumeLayout(); }   // по порядку (Add своего — в конец)
        ShowSel();
    }

    record Base(Font Font, Size Min, Size Max, Size Size, Padding Margin, Padding Padding, bool Fixed);
    readonly Dictionary<Control, Base> baseUi = new();

    /// <summary>Крупнее / мельче в k раз от исходного: шрифты, размеры, отступы (исходное запоминается при первом вызове).</summary>
    void ScaleUi(float k)
    {
        Size S(Size s) => new((int)(s.Width * k), (int)(s.Height * k));
        Padding P(Padding p) => new((int)(p.Left * k), (int)(p.Top * k), (int)(p.Right * k), (int)(p.Bottom * k));
        // сначала запомнить исходное у всех (шрифт наследуется: запомнить после увеличения родителя — увеличить дважды)
        void Remember(Control c)
        {
            if (!baseUi.ContainsKey(c))
                baseUi[c] = new Base(c.Font, c.MinimumSize, c.MaximumSize, c.Size, c.Margin, c.Padding, !c.AutoSize && c is not FlowLayoutPanel);
            foreach (Control x in c.Controls) Remember(x);
        }
        void Walk(Control c)
        {
            var b = baseUi[c];
            c.Font = new Font(b.Font.FontFamily, b.Font.Size * k, b.Font.Style);
            c.MinimumSize = S(b.Min);
            c.MaximumSize = S(b.Max);
            c.Margin = P(b.Margin);
            c.Padding = P(b.Padding);
            // [ИЗМЕНЕНО 03.12.2026] и у авторазмерных: кнопка (AutoSizeMode = GrowOnly) сама не сжимается обратно
            // из кабины в левую панель — оставалась широкой
            c.Size = S(b.Size);
            foreach (Control x in c.Controls) Walk(x);
        }
        var groups = new[] { gSpeed, gAls, gInfo, gDrive };   // [ИЗМЕНЕНО 03.12.2026] крупнее — только то, что уходит в кабину
        foreach (var g in groups) Remember(g);
        SuspendLayout();
        foreach (var g in groups) Walk(g);
        ResumeLayout();
    }

    /// <summary>Спидометр: расчётная скорость выбранного локомотива — едет (у станции ход «едет») или стоит; разгон
    /// 8 км/ч в секунду, торможение 15. Условно, как на маневрах: 40 км/ч без вагонов, 25 — с вагонами; станция
    /// с ускоренной имитацией (меньше секунд на участок) — быстрее. На движение не влияет.</summary>
    void TickSpeed()
    {
        ShowSound();   // [ДОБАВЛЕНО 08.12.2026, десятая правка] звук кончился сам / треск пульта — индикатор
        ShowEngine();  // [ДОБАВЛЕНО 17.12.2026] звук запуска кончился — «двигатель работает»
        TickTasks();   // [ДОБАВЛЕНО 21.12.2026] задания преподавателя: условия и срок (раз в секунду)
        var l = Selected();
        EngineHold(l); // [ДОБАВЛЕНО 17.12.2026, вторая правка] двигатель заглушен, а свой локомотив едет — «стоп»
        float target = 0;
        if (l != null && l.Drive)
        {
            // [ИЗМЕНЕНО 03.12.2026] задана ползунком — она
            target = l.Kmh != 0 ? LocoKmh(l) : (l.Consist.Count > 0 ? 25f : 40f) * (float)(2.0 / Math.Max(0.25, l.Step));   // [ИЗМЕНЕНО 03.12.2026, четвёртая правка] −1 — 0
            moveDir = l.Dir == l.Cab ? "вперёд ▶" : "◀ назад";
            moveSign = l.Dir == l.Cab ? 1 : -1;   // [ДОБАВЛЕНО 24.12.2026]
        }
        float dt = speedTimer.Interval / 1000f;
        speed = target > speed ? Math.Min(target, speed + 8 * dt) : Math.Max(target, speed - 15 * dt);
        long tickNow = Environment.TickCount64;
        double realDt = leverTickAt > 0 ? Math.Clamp((tickNow - leverTickAt) / 1000.0, 0, 0.5) : dt;   // таймер окна может запаздывать — по часам
        leverTickAt = tickNow;
        if (LeverOn)   // [ДОБАВЛЕНО 10.12.2026] пульт с рычагами: спидометр — скорость по инерции
        {
            TickLever(l, realDt);
            speed = (float)vKmh;
            if (vDir != 0) moveDir = vDir > 0 ? "вперёд ▶" : "◀ назад";
            if (vDir != 0) moveSign = vDir;       // [ДОБАВЛЕНО 24.12.2026]
        }
        string text = l == null ? "" : speed > 0.5f ? $"№{l.N} · {L.T(moveDir)}" : L.F("№{0} · стоит", l.N);
        gauge.SetSpeed(speed, text);
        TickEsp(l);    // [ДОБАВЛЕНО 24.12.2026] настоящий локомотив — за спидометром
    }

    static FlowLayoutPanel Row(params Control[] cs)
    {
        var r = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 2) };
        r.Controls.AddRange(cs);
        return r;
    }

    Button Btn(string text, string kind, string tip, params (string k, object v)[] args)
    {
        var b = new Button { Text = text, AutoSize = true, Margin = new Padding(2) };
        b.Click += (_, _) => Send(kind, args);
        tips.SetToolTip(b, tip);
        needSel.Add(b);
        return b;
    }

    // ---------------- связь ----------------

    void Poll()
    {
        // [ИЗМЕНЕНО 03.12.2026, девятая правка] PultWatch убран: ручка пульта больше не ведёт ход (направление — кнопками окна)
        foreach (var st in Net.Stations.Values.Where(s => s.Online))
            DispatchLink.SendEvent(st.Id, new { kind = "d_list" });
        foreach (var id in data.Keys.ToList())
            if (Net.Get(id) is not { Online: true } || Environment.TickCount64 - data[id].At > 5000) data.Remove(id);
        Fill();
    }

    void Send(string kind, params (string k, object v)[] args)
    {
        if (Selected() is not { } l) { Msg("Выберите локомотив в списке", false); return; }
        // [ДОБАВЛЕНО 10.12.2026] пульт с рычагами: ход задают реверс и контроллер (TickLever); «Стоп» окна — встать сразу
        if (LeverOn && kind == "d_move" && !leverSending && args.FirstOrDefault(a => a.k == "dir").v is string wd)
        {
            if (wd != "stop") { Msg("С пультом — реверсом и контроллером", false); return; }
            // [ИЗМЕНЕНО 10.12.2026, четвёртая правка] «Стоп» — как нейтраль: тяга снята, локомотив встаёт выбегом (TickLever), не сразу.
            // Тяга вернётся, когда контроллер побывает в 0. Быстрее встать — 1 ТП / 2 ТП. Было: скорость 0 сразу и «стоп» станции
            leverArmed = false;
            Msg(vDir != 0 ? "Стоп: тяга снята — выбег до остановки (быстрее — 1 ТП или 2 ТП)" : "Стоп: тяга снята", true);
            return;
        }
        // [ДОБАВЛЕНО 17.12.2026, вторая правка] двигатель заглушен — локомотив не едет («Стоп» — можно всегда)
        if (!engineOn && kind == "d_move" && args.FirstOrDefault(a => a.k == "dir").v is string ed && ed != "stop")
        {
            Msg(EngineOffText, false);
            return;
        }
        var d = new Dictionary<string, object> { ["kind"] = kind, ["train"] = l.N, ["tag"] = "d" + (++seq) };
        foreach (var (k, v) in args) d.TryAdd(k, v);   // [ИЗМЕНЕНО 02.12.2026] было d[k] = v — («kind», «freight») затирал команду d_add
        DispatchLink.SendEvent(l.Station, d);
        // [ДОБАВЛЕНО 07.12.2026] кнопки окна «Назад / Стоп / Вперёд» переводят и реверсор пульта
        if (kind == "d_move" && d.TryGetValue("dir", out var dv) && dv is string dir)
        {
            revPos = dir == "fwd" ? 1 : dir == "back" ? -1 : 0;
            ShowRev();
        }
    }

    void OnEvent(string from, JsonElement d)
    {
        if (Net.Get(from) is not { } st) return;
        try
        {
            switch (Str(d, "kind"))
            {
                case "s_drv_list":
                {
                    var sl = new StationLocos { Manual = Bool(d, "manual"), At = Environment.TickCount64 };
                    if (d.TryGetProperty("locos", out var ls) && ls.ValueKind == JsonValueKind.Array)
                        foreach (var x in ls.EnumerateArray())
                            sl.Locos.Add(new Loco(from, Int(x, "n"), Str(x, "sec"), Str(x, "cat"), Bool(x, "sh"), Str(x, "dir"), Str(x, "cab"),
                                Str(x, "driver"), Bool(x, "drive"), Str(x, "waiting"), Bool(x, "couple"), Bool(x, "uncouple"),
                                x.TryGetProperty("consist", out var c) && c.ValueKind == JsonValueKind.Array
                                    ? c.EnumerateArray().Select(w => new Wag(Str(w, "n"), Str(w, "k"), Bool(w, "p"))).ToList() : new(),
                                !x.TryGetProperty("loco", out _) || Bool(x, "loco"),
                                x.TryGetProperty("step", out var st2) && st2.TryGetDouble(out var sv) && sv > 0 ? sv : 2,   // [ДОБАВЛЕНО 02.12.2026] с на участок
                                Str(x, "als"), Str(x, "sig"), Str(x, "asp"),   // [ДОБАВЛЕНО 03.12.2026] локомотивный светофор
                                Int(x, "kmh"),                                 // [ДОБАВЛЕНО 03.12.2026] скорость ползунка
                                Str(x, "scheme"), x.TryGetProperty("x", out var xe) && xe.TryGetDouble(out var xv) ? (float)xv : -1));   // [ДОБАВЛЕНО 03.12.2026, седьмая правка]
                    data[from] = sl;
                    break;
                }
                case "s_result" when Str(d, "tag").StartsWith("d"):
                    Msg(Bool(d, "ok") ? $"«{st.Title}»: выполнено" : $"«{st.Title}»: нельзя — {L.T(Str(d, "reason"))}", Bool(d, "ok"));
                    Poll();
                    break;
            }
        }
        catch (Exception ex) { Msg("не разобрал ответ станции: " + ex.Message, false); }
    }

    // ---------------- список и выбор ----------------

    IEnumerable<Loco> All => data.Values.SelectMany(s => s.Locos);

    Loco Selected()
    {
        if (sel is not { } s) return null;
        var l = All.FirstOrDefault(x => x.Station == s.station && x.N == s.n);
        if (l != null) return l;
        // ушёл к соседу: тот же номер, ведёт этот машинист (или свободен)
        l = All.FirstOrDefault(x => x.N == s.n && (x.Driver == Net.Me || x.Driver.Length == 0));
        if (l != null) sel = (l.Station, l.N);
        return l;
    }

    void Fill()
    {
        var cur = Selected();
        var items = All.OrderBy(l => l.Station).ThenBy(l => l.N).Select(l => new Item(l,
            $"№{l.N} · {Net.Get(l.Station)?.Title} · {l.Sec}" + (l.IsLoco ? "" : L.T(" · поезд")) +
            (l.Driver == Net.Me ? " · веду я" : l.Driver.Length > 0 ? " · ведёт другой" : "") +
            (l.Drive ? " · едет" : "") + (l.Consist.Count > 0 ? $" · ваг. {l.Consist.Count}" : ""))).ToList();
        string sig = string.Join("\n", items.Select(i => i.Text));
        if (sig != string.Join("\n", list.Items.Cast<object>().Select(o => o.ToString())))
        {
            filling = true;
            list.BeginUpdate();
            list.Items.Clear();
            foreach (var it in items) list.Items.Add(it);
            list.EndUpdate();
            filling = false;
        }
        filling = true;
        if (cur != null) list.SelectedItem = list.Items.Cast<Item>().FirstOrDefault(i => i.L.Station == cur.Station && i.L.N == cur.N);
        filling = false;
        int on = data.Values.Count(s => s.Manual), all = data.Count;
        lblMode.Text = all == 0 ? L.T("Станций на связи нет — подключитесь к серверу.")
                     : on == all ? L.T("Ручное управление включено — локомотивы ведут машинисты.")
                     : on == 0 ? L.T("Ручное управление выключено — его включает ДНЦ.")
                     : L.F("Ручное управление включено на {0} станциях из {1}.", on, all);
        lblMode.ForeColor = on > 0 ? Color.DarkGreen : Color.DarkRed;
        ShowSel();
        Follow();          // [ДОБАВЛЕНО 03.12.2026, седьмая правка]
    }

    string followed = "";

    /// <summary>[ДОБАВЛЕНО 03.12.2026, седьмая правка] Лента схем едет за выбранным локомотивом: перешёл на другой участок (или выбрали другой) —
    /// прокрутить, если он ушёл к краю окна. Стоит — не трогаем: машинист может смотреть схему сам.</summary>
    void Follow()
    {
        if (Selected() is not { X: >= 0 } l) return;
        string key = $"{l.Station}|{l.N}|{l.Sec}";
        if (key == followed) return;
        followed = key;
        (FindForm() as DncForm)?.FollowTrain(l.Station, l.Scheme, l.X);
    }

    void ShowSel()
    {
        var l = Selected();
        foreach (var b in needSel) b.Enabled = l != null && (l.Driver.Length == 0 || l.Driver == Net.Me);
        ShowAls(l);
        // [ДОБАВЛЕНО 03.12.2026, вторая правка] ползунок: скорость локомотива (что прислала станция; только что
        // выбранное — 1,5 с не трогаем, пока станция не ответила); пока тянут — не трогаем
        slider.Enabled = l != null && (l.Driver.Length == 0 || l.Driver == Net.Me);
        // [ИЗМЕНЕНО 03.12.2026, третья правка] с пультом ползунок — предел машиниста: со станции не подставляем
        if (l != null && !PotOn && !LeverOn && !slider.Dragging && Environment.TickCount64 - sentAt > 1500)   // [ДОБАВЛЕНО 10.12.2026] с рычагами — TickLever
            slider.Value = l.Kmh != 0 ? LocoKmh(l) : l.Consist.Count > 0 ? 25 : 40;
        if (!LeverOn) { slider.Actual = -1; slider.TargetMode = false; }   // [ИЗМЕНЕНО 03.12.2026, девятая правка] предела больше нет — ползунок и есть скорость
        SendPotSpeed();
        lblNo.Text = l == null ? "" : $"№{l.N}" + (l.IsLoco ? "" : L.T(" · поезд"));
        lblNo.Visible = l != null;
        if (l == null) { lblSel.Text = L.T("Локомотив не выбран."); return; }
        string cab = l.Cab == "Right" ? "→" : "←";
        // [ИЗМЕНЕНО 03.12.2026, вторая правка] номер — крупно отдельной строкой (lblNo); было «№{0} на {1} («{2}»), кабина {3}»
        lblSel.Text = L.F("на {0} («{1}»)", l.Sec, Net.Get(l.Station)?.Title) + "\n" + L.F("Кабина {0}", cab) +
                      // [ИЗМЕНЕНО 03.12.2026] «ждёт машиниста» не пишем — и так ясно (меньше лишнего в кабине)
                      (l.Waiting.Length > 0 && !l.Waiting.Contains("ждёт машиниста") ? "\n" + L.T(l.Waiting) : "") +
                      (l.Consist.Count > 0 ? "\n" + L.F("Вагонов: {0} (пассажирских {1})", l.Consist.Count, l.Consist.Count(w => w.P)) : "") +
                      (l.Driver.Length > 0 && l.Driver != Net.Me ? "\n" + L.T("Его ведёт другой машинист.") : "");
    }

    /// <summary>[ДОБАВЛЕНО 03.12.2026] Локомотивный светофор, светофор впереди и режим выбранного локомотива.</summary>
    void ShowAls(Loco l)
    {
        bool manual = l != null && data.TryGetValue(l.Station, out var s) && s.Manual;
        als.Code = l == null || !manual ? "" : l.Als;
        string ahead = l == null || l.Sig.Length == 0 ? "" : $"{l.Sig} — {L.T(l.Asp)}";
        string light = (l?.Als ?? "") switch
        {
            "g" => "зелёный", "y" => "жёлтый", "ry" => "красный с жёлтым", "r" => "красный", "w" => "белый",
            "y1" => "жёлтый и зелёный", "y2" => "жёлтый и два зелёных",   // [ДОБАВЛЕНО 07.12.2026] АЛС-ЕН
            _ => "",
        };
        if (InCab)   // в кабине — коротко: только светофор впереди
            lblSig.Text = ahead.Length > 0 ? L.F("Впереди: {0}", ahead) : "";
        else
            lblSig.Text = "КЛУБ-У" + (als.Code.Length > 0 ? ": " + L.T(light) : L.T(": выключен")) +   // [ИЗМЕНЕНО 03.12.2026, шестая правка] было «Локомотивный светофор»
                          (ahead.Length > 0 ? "\n" + L.F("Впереди: {0}", ahead) : "");
        // [ДОБАВЛЕНО 03.12.2026, шестая правка] тип локомотива: серия, предельная скорость; шкалы — до неё
        // [ДОБАВЛЕНО 03.12.2026, седьмая правка] и сам тип: «Поездной ТЭ33А — до 120 км/ч» (было «ТЭ33А — до 120 км/ч» под переключателем)
        lblType.Text = l == null ? "" : L.F("{0} {1} — до {2} км/ч", L.T(l.Sh ? "Маневровый" : "Поездной"), l.Sh ? "CKD6E" : "ТЭ33А", MaxOf(l));
        lblType.Visible = l != null;
        if (l != null) { slider.Max = MaxOf(l); gauge.Max = MaxOf(l); }
    }

    void UncoupleMenu(Control at)
    {
        if (Selected() is not { } l) { Msg("Выберите локомотив в списке", false); return; }
        if (l.Consist.Count == 0) { Msg("У локомотива нет вагонов", false); return; }
        var m = new ContextMenuStrip();
        m.Items.Add(new ToolStripMenuItem(L.F("Отцепить от №{0} — с какого вагона (вагоны от локомотива):", l.N)) { Enabled = false });
        for (int i = 0; i < l.Consist.Count; i++)
        {
            int idx = i;
            var w = l.Consist[i];
            m.Items.Add(L.F("с {0}-го: {1} ({2}) — отцепить {3} ваг.", i + 1, w.N, w.K, l.Consist.Count - i), null,
                        (_, _) => Send("d_uncouple", ("index", idx)));
        }
        m.Show(at, new Point(0, at.Height));
    }

    // ---------------- пульт на Arduino  [ДОБАВЛЕНО 02.12.2026] ----------------

    /// <summary>Что можно поставить на кнопку пульта (файл «пульт.txt»: b1=couple …).</summary>
    static readonly Dictionary<string, string> Actions = new()
    {
        // [ДОБАВЛЕНО 03.12.2026, седьмая правка] без add_freight, add_passenger, remove (вагоны машинист не добавляет; в «пульт.txt» они пропускаются)
        ["couple"] = "Прицепить", ["uncouple"] = "Отцепить последний вагон",
        ["take"] = "Взять / Отпустить", ["stop"] = "Стоп", ["none"] = "—",
        ["sound"] = "Звук поезда",   // [ДОБАВЛЕНО 07.12.2026]
        ["engine"] = "Запуск / остановка двигателя",   // [ДОБАВЛЕНО 17.12.2026]
    };
    // [ДОБАВЛЕНО 07.12.2026] под пульт с тремя кнопками: BTN1 — прицепить, BTN2 — отцепить, BTN3 — звук поезда
    readonly string[] btnAction = { "couple", "uncouple", "sound", "none", "none" };
    // было { "couple", "uncouple", "none", "none", "take" }   // [ДОБАВЛЕНО 03.12.2026, седьмая правка] было couple, uncouple, add_freight, remove, take; [ИЗМЕНЕНО 03.12.2026, восьмая правка] B3 — ничего (было «Стоп»)
    // [ДОБАВЛЕНО 02.12.2026] рамки вокруг «Назад / Стоп / Вперёд»: какой режим сейчас задаёт ручка пульта
    Panel frBack, frStop, frFwd;
    // [ИЗМЕНЕНО 03.12.2026, девятая правка] рамки остались только местом вокруг кнопок: ручка больше не задаёт ход (ShowHandle убран)
    // [ДОБАВЛЕНО 07.12.2026] рамка снова показывает положение реверсора — у пульта с энкодерами (ShowRev)
    static readonly Color FrameRev = Color.FromArgb(255, 170, 0);

    static Panel Frame(Control c)
    {
        var p = new Panel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(4), Margin = new Padding(1) };
        c.Margin = Padding.Empty;
        c.Location = new Point(4, 4);   // Padding сдвигает только прикреплённые (Dock) — кнопку ставим в середину рамки сами
        p.Controls.Add(c);
        return p;
    }

    Pult pult;
    string savedPort = "";
    readonly ComboBox cbPort = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 96, Margin = new Padding(3, 4, 3, 3) };
    readonly Button bPult = new() { Text = "Подключить", AutoSize = true, Margin = new Padding(2) };
    readonly Label lblPult = new() { AutoSize = true, MaximumSize = new Size(262, 0), Margin = new Padding(3, 2, 3, 2) };
    readonly Label lblKeys = new() { AutoSize = true, MaximumSize = new Size(262, 0), ForeColor = Color.DimGray, Margin = new Padding(3, 2, 3, 4) };
    // [ИЗМЕНЕНО 03.12.2026, девятая правка] want, wantSentAt (ход по ручке) убраны
    bool[] prevBtn = new bool[5];
    // [ИЗМЕНЕНО 07.12.2026, четвёртая правка] ПОКОЙ кнопки — её состояние при подключении пульта (btnRest), нажата — когда не как в покое. Так кнопка
    // работает при любом подключении: к GND (в покое 0) или к 5V / нормально-замкнутая (в покое 1). Было (третья
    // правка): нажата = 1, а нажатую с подключения не включали (btnReady) — у кнопки «наоборот» звук играл при
    // отпускании и стихал при нажатии.
    // [ИЗМЕНЕНО 08.12.2026, восьмая правка] «Переучивание» покоя (кнопка не в покое дольше 30 с — новый покой) убрано: подержали сигнал дольше 30 с —
    // программа считала кнопку отпущенной, а после настоящего отпускания — нажатой, и звук играл по кругу. Скетч v10
    // сам шлёт кнопки как 0 — отпущена, 1 — нажата (покой — при включении платы).
    bool[] btnRest;
    // [ИЗМЕНЕНО 08.12.2026, девятая правка] когда кнопку звука пульта отпустили: нажатие меньше 0,2 с после отпускания — треск
    // контакта, звук не включаем. Было (восьмая правка): такое нажатие продолжало звук — треск при отпускании давал обрывки
    // звука («искажённый» звук после отпускания)
    long soundReleasedAt = long.MinValue / 2;
    // [ДОБАВЛЕНО 08.12.2026, десятая правка] кнопка «🔊 Звук поезда» показывает, нажата ли кнопка звука (на пульте — как её
    // шлёт плата, или мышью) и звучит ли звук: нажата — оранжевая, «кнопка нажата · звучит / тишина»
    Button bSound;
    bool soundMouse, soundPult;
    string soundShown;
    const int SoundChatterMs = 200;
    // [ДОБАВЛЕНО 03.12.2026, третья правка] скорость с ручки POT2 (0 — пульта нет или данных ещё не было)
    int potKmh, potSent = -1;
    bool potHave;              // [ДОБАВЛЕНО 03.12.2026, четвёртая правка] данные ручки скорости пришли
    long potSentAt;
    // [ИЗМЕНЕНО 03.12.2026, девятая правка] какая ручка — скорость (1 — POT1, 2 — POT2; «pot=» в «пульт.txt») и показание, при котором ползунок
    // ставили последний раз (зазор 8 — чтобы дрожание ручки не дёргало скорость); было pot2First
    int potNo = 1, potRawSet = -1;
    // [ДОБАВЛЕНО 07.12.2026] энкодеры: прошлые щелчки (разница — сколько повернули), есть ли они, положение реверсора (−1 / 0 / 1)
    long encRev, encSpd;
    bool encHave;
    int revPos;
    string soundPath = TrainSound.DefaultPath;   // [ДОБАВЛЕНО 07.12.2026] «sound=» в «пульт.txt»
    // [ДОБАВЛЕНО 17.12.2026] двигатель: кнопка «🔑 Запуск двигателя», запущен ли, что на кнопке сейчас, файл звука («engine_sound=»)
    Button bEngine;
    readonly FlowLayoutPanel engineRow = Group();   // [ДОБАВЛЕНО 24.12.2026] «Запуск двигателя» и «Звук поезда»
    bool engineOn;
    string engineShown;
    string enginePath = EngineSound.DefaultPath;
    long engineStopSentAt;   // [ДОБАВЛЕНО 17.12.2026, вторая правка] когда последний раз слали «стоп» из-за заглушенного двигателя
    // [ДОБАВЛЕНО 07.12.2026] раскладка кнопок в «пульт.txt»: 2 — под пульт с энкодерами (BTN3 — звук). Файл без «layout=2»
    // (прошлые раскладки) — кнопки по умолчанию, порт и pot= сохраняются
    const int PultLayout = 2;
    static string PultFile => Path.Combine(Settings.Dir, "пульт.txt");

    void AddPultUi()
    {
        gPult.Controls.Add(new Label { Text = "Пульт (Arduino):", AutoSize = true, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), Margin = new Padding(3, 10, 3, 2) });
        bPult.Click += (_, _) => { if (pult != null) PultOff("пульт отключён"); else PultOn(cbPort.SelectedItem as string); };
        cbPort.DropDown += (_, _) => FillPorts();
        tips.SetToolTip(cbPort, "COM-порт платы Arduino с пультом (скорость порта — сама: 115200 или 9600)");   // [ИЗМЕНЕНО 07.12.2026, четвёртая правка]
        // [ИЗМЕНЕНО 03.12.2026, девятая правка] было: «ручка контроллера — назад / стоп / вперёд»
        tips.SetToolTip(bPult, "Подключить пульт: ручка — скорость (ползунок повторяет её), кнопки — действия машиниста.\n" +
                               "Направление — кнопками «Вперёд / Назад» в окне. Команды идут выбранному в списке локомотиву");
        gPult.Controls.Add(Row(cbPort, bPult));
        // [ДОБАВЛЕНО 07.12.2026] проверить звук поезда без пульта
        bSound = new Button { Text = "🔊 Звук поезда", AutoSize = true, Margin = new Padding(2) };
        // [ИЗМЕНЕНО 07.12.2026, вторая правка] звук — пока кнопку держат мышью (было: щелчок — до конца файла)
        bSound.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) { soundMouse = true; SoundStart(); } };
        bSound.MouseUp += (_, _) => { soundMouse = false; SoundStop(); };
        bSound.MouseLeave += (_, _) => { if (Control.MouseButtons == MouseButtons.None) { soundMouse = false; SoundStop(); } };
        ShowSound();
        tips.SetToolTip(bSound, "Звук поезда, пока кнопка нажата (на пульте — кнопка BTN3). Файл — «sound=» в «пульт.txt»");
        engineRow.Controls.Add(bSound);   // [ИЗМЕНЕНО 24.12.2026] на пульт машиниста (в кабину, второй монитор); было — gPult, на мониторе схем
        gPult.Controls.Add(lblPult);
        gPult.Controls.Add(lblKeys);
        LoadPult();
        TrainSound.Load(soundPath);   // [ИЗМЕНЕНО 07.12.2026, вторая правка] файл звука — заранее: по кнопке звук сразу
        FillPorts();
        ShowKeys();
        lblPult.Text = L.T("Пульт не подключён.");
        if (savedPort.Length > 0 && SerialPort.GetPortNames().Contains(savedPort)) PultOn(savedPort);
    }

    void FillPorts()
    {
        var cur = cbPort.SelectedItem as string ?? savedPort;
        cbPort.Items.Clear();
        foreach (var n in SerialPort.GetPortNames().OrderBy(n => n.Length).ThenBy(n => n)) cbPort.Items.Add(n);
        if (cur.Length > 0 && cbPort.Items.Contains(cur)) cbPort.SelectedItem = cur;
        else if (cbPort.Items.Count > 0) cbPort.SelectedIndex = 0;
    }

    void LoadPult()
    {
        try
        {
            if (!File.Exists(PultFile)) { SavePult(); return; }   // раскладка кнопок по умолчанию — чтобы было что править
            var all = File.ReadAllLines(PultFile);
            bool layoutOk = all.Any(x => x.Replace(" ", "") == $"layout={PultLayout}");   // [ДОБАВЛЕНО 07.12.2026]
            foreach (var line in all)
            {
                int i = line.IndexOf('=');
                if (i <= 0 || line.TrimStart().StartsWith("#")) continue;
                var (k, v) = (line[..i].Trim().ToLowerInvariant(), line[(i + 1)..].Trim());
                if (k == "port") savedPort = v;
                else if (k == "pot" && v is "1" or "2") potNo = v[0] - '0';   // [ИЗМЕНЕНО 03.12.2026, девятая правка]
                else if (k == "sound" && v.Length > 0) soundPath = Path.IsPathRooted(v) ? v : Path.Combine(AppContext.BaseDirectory, v);   // [ДОБАВЛЕНО 07.12.2026]
                else if (k == "engine_sound" && v.Length > 0) enginePath = Path.IsPathRooted(v) ? v : Path.Combine(AppContext.BaseDirectory, v);   // [ДОБАВЛЕНО 17.12.2026]
                // [ДОБАВЛЕНО 24.12.2026] локомотив на макете (ESP)
                else if (k == "loco_ip") locoIp = v;
                else if (k == "loco_on") locoOn = v == "1";
                else if (k == "loco_lights") locoLights = v == "1";
                else if (k == "loco_invert") locoInvert = v == "1";
                // [ИЗМЕНЕНО 07.12.2026, третья правка] с какой секунды звучать: auto — тихое начало отрезается само
                else if (k == "sound_from")
                    TrainSound.From = double.TryParse(v.Replace(',', '.'), System.Globalization.NumberStyles.Float,
                                                      System.Globalization.CultureInfo.InvariantCulture, out var sf) && sf >= 0 ? sf : -1;
                // [ДОБАВЛЕНО 10.12.2026] инерция пульта с рычагами, км/ч в секунду; доли предела на ходовых позициях, %
                else if (k is "accel" or "coast" or "brake1" or "brake2" &&
                         double.TryParse(v.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var rate) && rate > 0)
                {
                    rate = Math.Clamp(rate, 0.05, 100);
                    if (k == "accel") accel = rate; else if (k == "coast") coast = rate; else if (k == "brake1") brake1 = rate; else brake2 = rate;
                }
                else if (k == "pos_percent")
                {
                    var p = v.Split(',', ';', ' ').Select(x => int.TryParse(x.Trim(), out var n) ? n : -1).Where(n => n > 0).ToArray();
                    if (p.Length == 3) posPct = p.Select(n => Math.Clamp(n, 1, 100)).ToArray();
                }
                else if (layoutOk && k.Length == 2 && k[0] == 'b' && k[1] is >= '1' and <= '5' && Actions.ContainsKey(v)) btnAction[k[1] - '1'] = v;
            }
        }
        catch { }
    }

    void SavePult()
    {
        try
        {
            Directory.CreateDirectory(Settings.Dir);
            var lines = new List<string>
            {
                "# Пульт машиниста на Arduino: порт и что делает каждая кнопка (B1…B5 — порядок в скетче).",
                "# Действия: " + string.Join(", ", Actions.Keys),
                "port=" + savedPort,
                "# [ИЗМЕНЕНО 03.12.2026, девятая правка] какая ручка — скорость: 1 — POT1 (A0), 2 — POT2 (A1). Направление — кнопками в окне",
                "pot=" + potNo,
                "# [ДОБАВЛЕНО 07.12.2026] звук поезда (кнопка с действием sound): mp3; путь от папки Driver.exe или полный",
                "sound=" + (soundPath.StartsWith(AppContext.BaseDirectory, StringComparison.OrdinalIgnoreCase) ? Path.GetRelativePath(AppContext.BaseDirectory, soundPath) : soundPath),
                "# [ИЗМЕНЕНО 07.12.2026, третья правка] с какой секунды файла звучать: auto — тихое начало отрезается само, число — с этой секунды (например 0.6)",
                "sound_from=" + (TrainSound.From >= 0 ? TrainSound.From.ToString(System.Globalization.CultureInfo.InvariantCulture) : "auto"),
                "# [ДОБАВЛЕНО 17.12.2026] звук запуска двигателя (кнопка «Запуск двигателя» в окне, на пульте — действие engine): wav или mp3",
                "engine_sound=" + (enginePath.StartsWith(AppContext.BaseDirectory, StringComparison.OrdinalIgnoreCase) ? Path.GetRelativePath(AppContext.BaseDirectory, enginePath) : enginePath),
                "# [ДОБАВЛЕНО 07.12.2026] раскладка кнопок (2 — пульт с энкодерами: BTN1 B1, BTN2 B2, BTN3 B3); не менять",
                "layout=" + PultLayout,
                "# [ДОБАВЛЕНО 10.12.2026] пульт с рычагами (скетч DriverPultPot): инерция, км/ч в секунду — разгон, выбег (нейтраль), торможение 1 ТП и 2 ТП",
                "accel=" + Num(accel),
                "coast=" + Num(coast),
                "brake1=" + Num(brake1),
                "brake2=" + Num(brake2),
                "# 1-я, 2-я, 3-я ходовые позиции — до скольких процентов предельной скорости локомотива разгоняют",
                "pos_percent=" + string.Join(",", posPct),
                "# [ДОБАВЛЕНО 24.12.2026] настоящий локомотив на макете (ESP по Wi-Fi): адрес, подключаться при запуске, фары;",
                "# loco_invert=1 — локомотив стоит на рельсах наоборот (поменять «вперёд» и «назад»)",
                "loco_ip=" + locoIp,
                "loco_on=" + (locoOn ? 1 : 0),
                "loco_lights=" + (locoLights ? 1 : 0),
                "loco_invert=" + (locoInvert ? 1 : 0),
                "# кнопки пульта с рычагами: B1, B2 — тумблер 1 (одно / другое положение), B3 — кнопка «Сигнал», B4, B5 — тумблер 2",
            };
            for (int i = 0; i < btnAction.Length; i++) lines.Add($"b{i + 1}={btnAction[i]}");
            File.WriteAllLines(PultFile, lines);
        }
        catch { }
    }

    static string Num(double x) => x.ToString(System.Globalization.CultureInfo.InvariantCulture);

    // [ИЗМЕНЕНО 03.12.2026, девятая правка] было «Ручка: 1-й диапазон — назад, 3-й — стоп, 5-й — вперёд (2-й и 4-й — без изменений).»
    // [ДОБАВЛЕНО 07.12.2026] и для пульта с энкодерами; кнопки — только назначенные (было: все пять)
    // [ДОБАВЛЕНО 10.12.2026] + пульт с рычагами (реверс, контроллер, инерция)
    void ShowKeys() => lblKeys.Text = L.T("Пульт с рычагами: реверс — назад / 0 / вперёд; контроллер — 1…3-я позиции (разгон), 0 (выбег), 1 ТП и 2 ТП (торможение).") + "\n" +
        L.T("Энкодер «Реверс» — назад / 0 / вперёд, энкодер «Скорость» — ±5 км/ч за щелчок (ползунок повторяет). Пульт с ручками: ручка — скорость.") + "\n" +
        string.Join("  ", btnAction.Select((a, i) => a == "none" ? null : $"B{i + 1}: {L.T(Actions[a])}").Where(s => s != null));

    void PultOn(string name)
    {
        if (string.IsNullOrEmpty(name)) { lblPult.Text = L.T("Нет COM-портов — подключите плату пульта."); lblPult.ForeColor = Color.DarkRed; return; }
        try
        {
            pult = new Pult(name);
            pult.Reading += OnPult;
            pult.Failed += why => PultOff(L.T("связь с пультом потеряна: ") + why);
            savedPort = name;
            SavePult();
            prevBtn = new bool[5];
            btnRest = null;
            potRawSet = -1;
            bPult.Text = L.T("Отключить");
            cbPort.Enabled = false;
            lblPult.Text = L.F("Пульт на {0}: ждём данные…", name);
            lblPult.ForeColor = Color.DarkGreen;
        }
        catch (Exception ex)
        {
            pult = null;
            lblPult.Text = L.F("Не открыть {0}: {1}", name, ex.Message);
            lblPult.ForeColor = Color.DarkRed;
        }
    }

    /// <summary>Отключить пульт. [ИЗМЕНЕНО 03.12.2026, девятая правка] локомотив не останавливаем: ход задают кнопки окна, не ручка.</summary>
    void PultOff(string why)
    {
        pult?.Dispose();
        pult = null;
        potKmh = 0;                // [ДОБАВЛЕНО 03.12.2026, третья правка] без пульта ползунок — снова мышью
        potHave = false;
        potRawSet = -1;
        slider.Actual = -1;
        encHave = false;   // [ДОБАВЛЕНО 07.12.2026]
        // [ДОБАВЛЕНО 10.12.2026] пульт с рычагами пропал на ходу — встать (иначе локомотив едет дальше без машиниста)
        if (leverHave && vDir != 0) { leverSending = true; Send("d_move", ("dir", "stop")); leverSending = false; }
        leverHave = false;
        vKmh = 0;
        vDir = 0;
        leverN = -1;
        slider.TargetMode = false;
        soundPult = false;   // [ДОБАВЛЕНО 08.12.2026, десятая правка]
        SoundStop();       // [ИЗМЕНЕНО 07.12.2026, вторая правка] держали кнопку звука — отпустилась вместе с пультом
        ShowRev();
        bPult.Text = L.T("Подключить");
        cbPort.Enabled = true;
        lblPult.Text = L.T(why);
        lblPult.ForeColor = Color.DarkRed;
    }

    // [ИЗМЕНЕНО 03.12.2026, девятая правка] PultWatch, ZoneTitle, SendMove, ShowHandle (ход по ручке, рамки вокруг кнопок хода) убраны

    void OnPult(Pult.Data d)
    {
        // [ДОБАВЛЕНО 10.12.2026] пульт с рычагами (DriverPultPot) шлёт кнопки как есть (1 — нажата, тумблер в этом положении): покой не учим —
        // тумблер, стоявший не в середине при подключении, иначе считался бы «наоборот»
        d = d with { Buttons = d.Lever ? d.Buttons : Pressed(d.Buttons) };   // [ИЗМЕНЕНО 07.12.2026, четвёртая правка] нажата — не как в покое
        for (int i = 0; i < d.Buttons.Length && i < btnAction.Length; i++)
        {
            bool sound = btnAction[i] == "sound";
            if (sound) soundPult = d.Buttons[i];   // [ДОБАВЛЕНО 08.12.2026, десятая правка] для кнопки-индикатора
            if (d.Buttons[i] && !prevBtn[i])
            {
                if (!(sound && Environment.TickCount64 - soundReleasedAt < SoundChatterMs)) PultButton(btnAction[i]);   // [ИЗМЕНЕНО 08.12.2026, девятая правка] треск — не нажатие
            }
            else if (!d.Buttons[i] && prevBtn[i] && sound)   // [ИЗМЕНЕНО 07.12.2026, вторая правка] отпустили — звук стоп
            {
                soundReleasedAt = Environment.TickCount64;
                SoundStop();
            }
        }
        prevBtn = d.Buttons;
        if (d.Lever) { OnLever(d); return; }    // [ДОБАВЛЕНО 10.12.2026] пульт с рычагами-потенциометрами, инерция
        if (d.Enc) { OnEncoders(d); return; }   // [ДОБАВЛЕНО 07.12.2026] пульт с энкодерами
        // [ИЗМЕНЕНО 03.12.2026, девятая правка] ручка — скорость: 0…1023 → 0…предел локомотива (шаг 5); ползунок повторяет её. Повернули (сдвиг ≥ 8) —
        // ползунок встаёт за ручкой и скорость уходит станции; подвинули ползунок мышью — действует, пока ручку не повернут
        int raw = potNo == 2 ? d.Pot2 : d.Pot1;
        if (raw >= 0)
        {
            potKmh = Math.Clamp((int)Math.Round(Math.Clamp(raw, 0, 1023) / 1023.0 * slider.Max / SpeedSlider.Step) * SpeedSlider.Step, 0, slider.Max);
            potHave = true;
            if (potRawSet < 0 || Math.Abs(raw - potRawSet) >= 8)
            {
                potRawSet = raw;
                if (!slider.Dragging && slider.Value != potKmh) slider.Value = potKmh;
            }
            SendPotSpeed();
        }
        var pressed = d.Buttons.Select((b, i) => b ? "B" + (i + 1) : null).Where(s => s != null).ToList();
        lblPult.Text = (raw >= 0 ? L.F("Ручка POT{0}: {1} — скорость {2} км/ч", potNo, raw, potKmh)
                                 : L.F("Ручки POT{0} в данных платы нет — скорость ползунком", potNo)) + "\n" +
                       L.F("нажаты: {0}", pressed.Count > 0 ? string.Join(" ", pressed) : "—");
        lblPult.ForeColor = Color.DarkGreen;
    }

    /// <summary>[ДОБАВЛЕНО 07.12.2026] Пульт с энкодерами: «Скорость» — щелчок ±5 км/ч (ползунок, станции — как от мыши), «Реверс» —
    /// реверсор назад / 0 / вперёд (за один раз — не дальше соседнего положения на щелчок).</summary>
    void OnEncoders(Pult.Data d)
    {
        bool first = !encHave;
        if (!encHave)   // первая строка: от неё считаем
        {
            (encRev, encSpd, encHave, potHave) = (d.Rev, d.Spd, true, true);
            ShowRev();
        }
        // [ИЗМЕНЕНО 08.12.2026] ENC_SPD (скетч v4) — положение рычага «Скорость» от нуля (деление — 5 км/ч): скорость по положению,
        // ползунок повторяет; подвинули ползунок мышью — действует, пока рычаг не сдвинут. Было: ±5 за щелчок от
        // прошлого (на нуле рычага набегало −2)
        bool spdMoved = first || d.Spd != encSpd;
        // [ИЗМЕНЕНО 07.12.2026, четвёртая правка] ENC_REV (скетч v3) — положение рычага −1 / 0 / 1: рычаг сменил положение — ход (было: щелчки, ±1 за
        // щелчок от прошлого — на нейтрали набегало −3 или 1)
        int lever = Math.Sign(d.Rev), was = Math.Sign(encRev);
        (encRev, encSpd) = (d.Rev, d.Spd);
        // [ИЗМЕНЕНО 08.12.2026, вторая правка] позиции контроллера 0…SpdMax делят предел локомотива поровну (5 позиций: CKD6E — 15, 30, 50, 65, 80;
        // ТЭ33А — 25, 50, 70, 95, 120 км/ч); скетч не сказал, сколько позиций, — деление 5 км/ч, как раньше
        // [ИЗМЕНЕНО 08.12.2026, девятая правка] плюс — малая скорость, минус — большая: ход рычага SpdMax…SpdMin делит предел поровну
        // (у упора SpdMax — 0, у упора SpdMin — предел; −3…2: 2 — 0, 1 — 20 %, 0 — 40 %, −1 — 60 %, −2 — 80 %, −3 — 100 %).
        // Было: 0…SpdMax — от 0 до предела, минус — 0
        if (spdMoved && !slider.Dragging)
            slider.Value = (int)Math.Clamp(d.SpdMax > 0 && d.SpdMax > d.SpdMin
                ? Math.Round((d.SpdMax - Math.Clamp(d.Spd, d.SpdMin, d.SpdMax)) * (double)slider.Max / (d.SpdMax - d.SpdMin) / SpeedSlider.Step) * SpeedSlider.Step
                : Math.Max(0, d.Spd) * SpeedSlider.Step, SpeedSlider.Min, slider.Max);
        SendPotSpeed();
        if (lever != was)
        {
            revPos = lever;
            Send("d_move", ("dir", lever > 0 ? "fwd" : lever < 0 ? "back" : "stop"));
            ShowRev();
        }
        var pressed = d.Buttons.Select((b, i) => b ? "B" + (i + 1) : null).Where(s => s != null).ToList();
        lblPult.Text = L.F("Реверс: {0} · скорость {1} км/ч", L.T(revPos > 0 ? "вперёд" : revPos < 0 ? "назад" : "0"), slider.Value) + "\n" +
                       L.F("нажаты: {0}", pressed.Count > 0 ? string.Join(" ", pressed) : "—") + StuckHint(d);
        lblPult.ForeColor = Color.DarkGreen;
    }

    /// <summary>[ИЗМЕНЕНО 07.12.2026, четвёртая правка] Нажата ли кнопка: не как в покое (покой — при подключении пульта; дольше 30 с не как в покое —
    /// покой переучивается).</summary>
    bool[] Pressed(bool[] raw)
    {
        if (btnRest == null || btnRest.Length != raw.Length) btnRest = (bool[])raw.Clone();
        var p = new bool[raw.Length];
        for (int i = 0; i < raw.Length; i++) p[i] = raw[i] != btnRest[i];   // [ИЗМЕНЕНО 08.12.2026, восьмая правка] без переучивания через 30 с
        return p;
    }

    /// <summary>[ИЗМЕНЕНО 07.12.2026, четвёртая правка] Подсказка: кнопка в покое даёт 1 (подключена к 5V или нормально-замкнутая) — учтено.
    /// Было (третья правка): «нажата с подключения — не срабатывает».</summary>
    string StuckHint(Pult.Data d)
    {
        if (btnRest == null) return "";
        var inv = btnRest.Select((b, i) => b && i < 3 ? "B" + (i + 1) : null).Where(s => s != null).ToList();
        return inv.Count == 0 ? "" : "\n" + L.F("{0}: в покое плата даёт 1 (кнопка к 5V или нормально-замкнутая) — учтено", string.Join(", ", inv));
    }

    /// <summary>[ДОБАВЛЕНО 07.12.2026] Рамка вокруг кнопки хода — положение реверсора (у пульта с энкодерами; [ДОБАВЛЕНО 10.12.2026] и с рычагами).</summary>
    void ShowRev()
    {
        if (frBack == null) return;
        bool on = encHave || LeverOn;
        int rp = LeverOn ? lRev : revPos;
        frBack.BackColor = on && rp < 0 ? FrameRev : Color.Transparent;
        frStop.BackColor = on && rp == 0 ? FrameRev : Color.Transparent;
        frFwd.BackColor = on && rp > 0 ? FrameRev : Color.Transparent;
    }

    // ---------------- пульт с рычагами и инерция  [ДОБАВЛЕНО 10.12.2026] ----------------
    //  Скетч DriverPultPot (Инструменты\Пульт_машиниста\arduino\DriverPultPot) сам переводит показания потенциометров в позиции:
    //  реверс REV −1 / 0 / 1, контроллер POS −2 (2 ТП), −1 (1 ТП), 0 (нейтраль), 1, 2, 3 (ходовые позиции).
    //  Скорость считает программа, с инерцией (TickLever, раз в 0,1 с), и шлёт станции d_speed — станция двигает локомотив
    //  по участкам с этой скоростью, как от ползунка:
    //    ходовая позиция — разгон (accel км/ч в секунду, тяжелее с вагонами) до своей доли предела (pos_percent — 33, 67, 100 %);
    //      скорость выше цели позиции — выбег вниз до цели;
    //    нейтраль, реверс в 0 — выбег (coast км/ч в секунду);
    //    1 ТП — торможение brake1, 2 ТП — brake2 (км/ч в секунду). Встали — станции «стоп».
    //  Тронуться: реверс вперёд / назад и контроллер на ходовую позицию. Реверс переводится только на стоянке (на ходу против
    //  хода — тяги нет). После подключения пульта и выбора локомотива контроллер надо поставить в 0 или ТП — чтобы локомотив
    //  не сорвался с места, если рычаг стоял на ходовой. Цифры — в «пульт.txt» (accel, coast, brake1, brake2, pos_percent).
    //  Кнопки окна: «Стоп» — встать сразу (экстренно); «Вперёд / Назад» с таким пультом — реверсом.

    bool leverHave, leverArmed, leverSending;
    string leverWhy = "";            // [ДОБАВЛЕНО 10.12.2026, вторая правка] почему пульт сейчас не ведёт (пусто — ведёт)
    int lRev, lPos;                  // позиции рычагов с платы
    double vKmh;                     // скорость по инерции, км/ч
    int vDir;                        // куда едем: 1 — вперёд (по кабине), −1 — назад, 0 — стоим
    int leverSent = -1, leverN = -1;
    long leverSentAt, moveSentAt, leverTickAt;
    double accel = 2, coast = 0.3, brake1 = 2.5, brake2 = 6;   // км/ч в секунду
    int[] posPct = { 33, 67, 100 };

    bool LeverOn => pult != null && leverHave;

    static string PosName(int p) => p switch
    {
        -2 => L.T("2 ТП"), -1 => L.T("1 ТП"), 0 => L.T("0 (нейтраль)"), _ => L.F("{0}-я позиция", p),
    };

    void OnLever(Pult.Data d)
    {
        if (!leverHave) { leverHave = true; leverArmed = false; leverN = -1; }
        (lRev, lPos) = (d.LRev, d.LPos);
        if (lPos <= 0) leverArmed = true;
        ShowRev();
        ShowLeverSlider(Selected() is { } sl ? MaxOf(sl) : slider.Max);   // [ДОБАВЛЕНО 10.12.2026, третья правка] ползунок — за контроллером всегда
        var pressed = d.Buttons.Select((b, i) => b ? "B" + (i + 1) : null).Where(s => s != null).ToList();
        lblPult.Text = L.F("Реверс: {0} · контроллер: {1}", L.T(lRev > 0 ? "вперёд" : lRev < 0 ? "назад" : "0"), PosName(lPos)) + "\n" +
                       L.F("АЦП: реверс {0}, контроллер {1}", d.ARev, d.ASpd) +
                       (d.Gap.Length > 0 ? " · " + L.F("между позициями: {0}", d.Gap) : "") + "\n" +
                       L.F("нажаты: {0}", pressed.Count > 0 ? string.Join(" ", pressed) : "—") +
                       (leverArmed ? "" : "\n" + L.T("Поставьте контроллер в 0 — тогда можно ехать")) +
                       (leverWhy.Length > 0 ? "\n" + L.T(leverWhy) : "");   // [ДОБАВЛЕНО 10.12.2026, вторая правка] почему не едет
        lblPult.ForeColor = leverArmed && leverWhy.Length == 0 ? Color.DarkGreen : Color.DarkOrange;
    }

    /// <summary>Скорость по инерции (раз в 0,1 с из TickSpeed): позиции рычагов → разгон / выбег / торможение → станции d_speed и ход.</summary>
    void TickLever(Loco l, double dt)
    {
        // [ИЗМЕНЕНО 10.12.2026, вторая правка] ведём выбранный и не чужой: свободный станция отдаёт этому машинисту по первой же команде
        // (Core/Driver.cs, как с энкодерами — «Взять» нажимать не нужно). Было: только уже взятый — без «Взять» скорость не шла
        string why = l == null ? "Выберите локомотив в списке"
                   : l.Driver.Length > 0 && l.Driver != Net.Me ? "Его ведёт другой машинист."
                   : data.TryGetValue(l.Station, out var sl) && !sl.Manual ? "Ручное управление выключено — его включает ДНЦ." : "";
        leverWhy = why;
        if (why.Length > 0) { vKmh = 0; vDir = 0; leverN = -1; return; }
        long now = Environment.TickCount64;
        if (l.N != leverN)   // выбрали другой (или взяли): скорость — как у станции; контроллер — снова через 0
        {
            leverN = l.N;
            vKmh = l.Drive ? LocoKmh(l) : 0;
            vDir = l.Drive && vKmh > 0 ? (l.Dir == l.Cab ? 1 : -1) : 0;
            leverArmed = lPos <= 0;
            leverSent = -1;
        }
        // станция остановила сама (упор, занятый участок, стрелка не по ходу) — стоим
        if (vDir != 0 && !l.Drive && now - moveSentAt > 2000)
        {
            vKmh = 0;
            vDir = 0;
            leverArmed = lPos <= 0;   // контроллер — снова через 0, иначе локомотив раз за разом упирается в препятствие
            if (l.Waiting.Length > 0) Msg(l.Waiting, false);
        }
        int max = MaxOf(l);
        bool against = lRev != 0 && vDir != 0 && vDir != lRev;
        bool traction = engineOn && leverArmed && lPos > 0 && lRev != 0 && !against;   // [ИЗМЕНЕНО 17.12.2026, вторая правка] + двигатель запущен (заглушили на ходу — выбег)
        double target = traction ? max * posPct[Math.Clamp(lPos, 1, 3) - 1] / 100.0 : 0;
        double heavy = 1 + 0.08 * l.Consist.Count;   // с вагонами разгон медленнее
        double v = vKmh;
        if (lPos == -2) v -= brake2 * dt;
        else if (lPos == -1) v -= brake1 * dt;
        else if (traction && v < target) v = Math.Min(target, v + accel / heavy * dt);
        else if (traction) v = Math.Max(target, v - coast * dt);
        else v -= coast * dt;
        v = Math.Clamp(v, 0, max);
        if (against && lPos > 0 && lblMsg.Text != L.T("Реверс переводится только на стоянке")) Msg("Реверс переводится только на стоянке", false);

        if (vDir == 0 && v > 0)   // тронулись: сначала скорость, потом ход
        {
            vDir = lRev;
            leverSent = Math.Max(1, (int)Math.Round(v));
            leverSentAt = sentAt = now;
            leverSending = true;
            Send("d_speed", ("kmh", leverSent));
            Send("d_move", ("dir", vDir > 0 ? "fwd" : "back"));
            leverSending = false;
            moveSentAt = now;
        }
        vKmh = v;
        if (vDir != 0 && vKmh <= 0)   // встали
        {
            vDir = 0;
            leverSending = true;
            Send("d_move", ("dir", "stop"));
            leverSending = false;
            moveSentAt = now;
            leverSent = -1;
        }
        else if (vDir != 0)
        {
            int k = Math.Max(1, (int)Math.Round(vKmh));
            if (k != leverSent ? now - leverSentAt >= 300 : now - leverSentAt >= 1500 && LocoKmh(l) != Math.Max(5, k))
            {
                leverSent = k;
                leverSentAt = sentAt = now;
                Send("d_speed", ("kmh", k));
            }
        }
        // ползунок: ручка — цель позиции, число и закраска — скорость сейчас
        // [ИЗМЕНЕНО 10.12.2026, третья правка] ручка — по позиции контроллера всегда (было: цель тяги — при реверсе в 0, без «через 0» стояла на 0, будто ползунок не работает)
        ShowLeverSlider(max);
        // почему тяги нет — строкой пульта (OnLever)
        if (leverWhy.Length == 0 && lPos > 0 && !engineOn) leverWhy = EngineOffText;   // [ДОБАВЛЕНО 17.12.2026, вторая правка]
        if (leverWhy.Length == 0 && lPos > 0 && leverArmed && lRev == 0) leverWhy = "Реверс в нейтрали — тяги нет: переведите реверс вперёд или назад";
    }

    /// <summary>[ДОБАВЛЕНО 10.12.2026, третья правка] Позиция контроллера → к какой скорости тянет: 1…3-я — доля предела, нейтраль и ТП — 0.</summary>
    int PosTarget(int max) => lPos > 0 ? (int)Math.Round(max * posPct[Math.Clamp(lPos, 1, 3) - 1] / 100.0) : 0;

    /// <summary>[ДОБАВЛЕНО 10.12.2026, третья правка] Ползунок пульта с рычагами: ручка — позиция контроллера («цель»), число и закраска — скорость сейчас.
    /// Обновляется при каждой строке пульта и раз в 0,1 с — с выбранным локомотивом и без, при любом реверсе.</summary>
    void ShowLeverSlider(int max)
    {
        slider.TargetMode = true;
        if (!slider.Dragging) slider.Value = PosTarget(max);
        slider.Actual = (int)Math.Round(vKmh);
    }

    // ---------------- настоящий локомотив на макете (ESP8266, Wi-Fi)  [ДОБАВЛЕНО 24.12.2026] ----------------
    //  Повторяет локомотив, выбранный в списке: едет, когда едет он, с той же долей предельной скорости, что на спидометре (разгон, выбег
    //  и торможение — те же, с пультом и без). Ведётся выбранный и не чужой. Подключили или выбрали другой локомотив, а он на экране едет, —
    //  настоящий ждёт, пока тот встанет (espArmed): сам с места не срывается. Светофоры и стрелки настоящий локомотив не
    //  останавливают — решает машинист. «⛔ Стоп макета» — встать сразу. Адрес и настройки — loco_… в «пульт.txt».

    readonly FlowLayoutPanel gEsp = Group();
    readonly TextBox tbEsp = new() { Width = 118, Margin = new Padding(3, 5, 3, 2) };
    readonly Button bEsp = new() { Text = "Подключить", AutoSize = true, Margin = new Padding(2) };
    readonly CheckBox cbLights = new() { Text = "Фары", AutoSize = true, Margin = new Padding(4, 8, 8, 2) };
    readonly Label lblEsp = new() { AutoSize = true, MaximumSize = new Size(262, 0), Margin = new Padding(3, 2, 3, 6) };
    EspLoco esp;
    string locoIp = "";
    bool locoOn, locoLights, locoInvert, espArmed;
    int espN = -1;          // какой локомотив (номер) повторяем
    int moveSign = 1;       // куда едет выбранный: 1 — вперёд (по кабине), −1 — назад; встал — последнее

    void AddEspUi()
    {
        gEsp.Controls.Add(new Label { Text = "Локомотив на макете (ESP, Wi-Fi):", AutoSize = true, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), Margin = new Padding(3, 10, 3, 2) });
        tbEsp.Text = locoIp;
        tbEsp.PlaceholderText = "192.168.0.50";
        tips.SetToolTip(tbEsp, "IP-адрес локомотива: его показывает ESP в мониторе порта, закрепите адрес в роутере");
        tips.SetToolTip(bEsp, "Настоящий локомотив повторяет выбранный в списке: направление, скорость, разгон и торможение");
        bEsp.Click += (_, _) => { if (esp != null) EspOff(); else EspOn(); };
        tbEsp.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter && esp == null) { e.SuppressKeyPress = true; EspOn(); } };
        gEsp.Controls.Add(Row(tbEsp, bEsp));
        cbLights.Checked = locoLights;
        cbLights.CheckedChanged += (_, _) => { locoLights = cbLights.Checked; SavePult(); };
        tips.SetToolTip(cbLights, "Фары локомотива на макете: вперёд — передние, назад — задние");
        var bHalt = new Button { Text = "⛔ Стоп макета", AutoSize = true, Margin = new Padding(2), BackColor = Color.FromArgb(200, 60, 50), ForeColor = Color.White };
        bHalt.Click += (_, _) => EspHalt();
        tips.SetToolTip(bHalt, "Остановить настоящий локомотив сразу. Поедет снова, когда локомотив на экране встанет и вы тронетесь ещё раз");
        gEsp.Controls.Add(Row(cbLights, bHalt));
        gEsp.Controls.Add(lblEsp);
        ShowEsp("");
        if (locoOn && EspLoco.ParseIp(locoIp) != null) EspOn();
    }

    void EspOn()
    {
        if (EspLoco.ParseIp(tbEsp.Text) is not { } ip) { ShowEsp("Введите IP-адрес локомотива, например 192.168.0.50"); return; }
        try { esp = new EspLoco(ip); }
        catch (Exception ex) { esp = null; ShowEsp(ex.Message); return; }
        (locoIp, locoOn, espN, espArmed) = (ip.ToString(), true, -1, false);
        tbEsp.Text = locoIp;
        tbEsp.Enabled = false;
        bEsp.Text = L.T("Отключить");
        SavePult();
    }

    void EspOff()
    {
        esp?.Dispose();   // шлёт «стоп»
        esp = null;
        locoOn = false;
        tbEsp.Enabled = true;
        bEsp.Text = L.T("Подключить");
        SavePult();
        ShowEsp("");
    }

    /// <summary>«⛔ Стоп макета»: настоящий — сразу, локомотив на экране — обычным «Стоп».</summary>
    void EspHalt()
    {
        espArmed = false;
        esp?.Send(0, 0, false, false);
        if (Selected() is { Drive: true } l && l.Driver == Net.Me) Send("d_move", ("dir", "stop"));
    }

    /// <summary>Раз в 0,1 с из TickSpeed: что сейчас делает выбранный локомотив — настоящему.</summary>
    void TickEsp(Loco l)
    {
        if (esp == null) return;
        bool mine = l != null && (l.Driver == Net.Me || l.Driver.Length == 0);   // свободный станция отдаёт по первой же команде
        if (l != null && (!mine || l.N != espN)) { espN = mine ? l.N : -1; espArmed = false; }
        if (mine && !l.Drive && speed < 0.5f) espArmed = true;
        int percent = mine && espArmed && speed >= 0.5f ? Math.Clamp((int)Math.Round(speed * 100 / MaxOf(l)), 1, 100) : 0;
        int way = locoInvert ? -moveSign : moveSign;
        esp.Send(percent > 0 ? way : 0, percent, locoLights && way > 0, locoLights && way < 0);
        ShowEsp(esp.Error.Length > 0 ? esp.Error
              : !esp.Online ? "Локомотив не отвечает: включён ли он, тот ли адрес, та же ли сеть Wi-Fi"
              : esp.Busy ? "Локомотив на макете ведёт другой компьютер"
              : L.F("На связи, сигнал {0} дБм", esp.Rssi) + "\n" +
                (l == null ? L.T("Выберите локомотив в списке")
                 : !mine ? L.T("Его ведёт другой машинист.")
                 : !espArmed ? L.T("Стоит: сначала остановите локомотив на экране")
                 : percent == 0 ? L.F("№{0} · стоит", l.N)
                 : L.F("№{0} · {1} · {2} %", l.N, L.T(moveSign > 0 ? "вперёд" : "назад"), percent)),
              esp.Error.Length == 0 && esp.Online && !esp.Busy);
    }

    void ShowEsp(string text, bool ok = false)
    {
        text = text.Length == 0 ? L.T("Не подключён.") : L.T(text);
        if (lblEsp.Text != text) lblEsp.Text = text;
        lblEsp.ForeColor = ok ? Color.DarkGreen : esp == null && text == L.T("Не подключён.") ? SystemColors.ControlText : Color.DarkRed;
    }

    /// <summary>[ДОБАВЛЕНО 07.12.2026] Звук поезда (кнопка пульта «sound», «🔊 Звук поезда» в окне).
    /// [ИЗМЕНЕНО 07.12.2026, вторая правка] пока кнопка нажата: нажали — сразу с начала (по кругу), отпустили — стоп (SoundStop). Было: PlaySound —
    /// файл открывался при каждом нажатии и играл до конца.</summary>
    void SoundStart()
    {
        // [ИЗМЕНЕНО 08.12.2026, девятая правка] всегда с начала; треск кнопки отсекается в OnPult (soundReleasedAt). Было (восьмая
        // правка): нажатие меньше 0,15 с после «стоп» продолжало звук — от треска после отпускания звучали обрывки
        if (TrainSound.Start(soundPath) is { } why) Msg(why, false);
        ShowSound();
    }

    void SoundStop() { TrainSound.Stop(); ShowSound(); }

    /// <summary>[ДОБАВЛЕНО 08.12.2026, десятая правка] Кнопка «🔊 Звук поезда» — индикатор: нажата ли кнопка звука и звучит ли звук
    /// (раз в 0,1 с из TickSpeed и сразу при нажатии / отпускании).</summary>
    void ShowSound()
    {
        if (bSound == null) return;
        bool down = soundMouse || soundPult, playing = TrainSound.Mode() == "playing";
        string text = L.T("🔊 Звук поезда") + "\n" + L.T(down ? "кнопка нажата" : "кнопка не нажата") + " · " + L.T(playing ? "звучит" : "тишина");
        if (text == soundShown) return;
        soundShown = text;
        bSound.Text = text;
        if (down) { bSound.UseVisualStyleBackColor = false; bSound.BackColor = FrameRev; }
        else { bSound.BackColor = SystemColors.Control; bSound.UseVisualStyleBackColor = true; }
    }

    /// <summary>[ДОБАВЛЕНО 17.12.2026] «🔑 Запуск двигателя»: заглушен — запустить (звук запуска один раз целиком),
    /// запущен — заглушить (звук сразу стихает).</summary>
    void EngineToggle()
    {
        if (engineOn)
        {
            engineOn = false;
            EngineSound.Stop();
            Msg("Двигатель заглушен", true);
            engineStopSentAt = 0;
            EngineHold(Selected());   // [ДОБАВЛЕНО 17.12.2026, вторая правка] ехал — встаёт (с пультом-рычагами — выбегом, TickLever)
        }
        else
        {
            engineOn = true;
            // [ИЗМЕНЕНО 17.12.2026, вторая правка] нет файла звука — двигатель всё равно запущен (без звука), иначе ехать было бы нельзя
            if (EngineSound.Start(enginePath) is { } why) Msg(L.T(why) + " — " + L.T("двигатель запущен без звука"), false);
            else Msg("Двигатель запущен", true);
            // [ДОБАВЛЕНО 17.12.2026, вторая правка] реверсор пульта с энкодерами уже вперёд / назад — ход сразу (без двигателя не ушёл)
            if (pult != null && !LeverOn && revPos != 0 && Selected() is { Drive: false }) Send("d_move", ("dir", revPos > 0 ? "fwd" : "back"));
        }
        ShowEngine();
    }

    /// <summary>[ДОБАВЛЕНО 17.12.2026, вторая правка] Что сказать, когда хотят ехать с заглушенным двигателем.</summary>
    const string EngineOffText = "Двигатель не запущен — нажмите «🔑 Запуск двигателя»";

    /// <summary>[ДОБАВЛЕНО 17.12.2026, вторая правка] Двигатель заглушен, а свой локомотив едет (заглушили на ходу, ехал ещё до
    /// запуска программы) — станции «стоп», не чаще раза в 1,5 с. С пультом-рычагами не нужно: там без двигателя нет тяги
    /// и локомотив встаёт выбегом (TickLever).</summary>
    void EngineHold(Loco l)
    {
        if (engineOn || LeverOn || l == null || !l.Drive || l.Driver != Net.Me) return;
        long now = Environment.TickCount64;
        if (now - engineStopSentAt < 1500) return;
        engineStopSentAt = now;
        Send("d_move", ("dir", "stop"));
    }

    /// <summary>[ДОБАВЛЕНО 17.12.2026] Кнопка двигателя: заглушен — «🔑 Запуск двигателя»; запущен — зелёная,
    /// «⏻ Заглушить двигатель» и «запускается…» (пока звучит запуск) или «работает».</summary>
    void ShowEngine()
    {
        if (bEngine == null) return;
        string text = engineOn
            ? L.T("⏻ Заглушить двигатель") + "\n" + L.T(EngineSound.Playing ? "двигатель запускается…" : "двигатель работает")
            : L.T("🔑 Запуск двигателя");
        if (text == engineShown) return;
        engineShown = text;
        bEngine.Text = text;
        if (engineOn) { bEngine.UseVisualStyleBackColor = false; bEngine.BackColor = Color.FromArgb(120, 200, 120); }
        else { bEngine.BackColor = SystemColors.Control; bEngine.UseVisualStyleBackColor = true; }
    }

    /// <summary>[ДОБАВЛЕНО 03.12.2026, третья правка] Пульт даёт скорость. [ИЗМЕНЕНО 03.12.2026, девятая правка] — ручка POT1 или POT2 (potNo).</summary>
    bool PotOn => pult != null && potHave;

    /// <summary>[ДОБАВЛЕНО 03.12.2026, четвёртая правка] Скорость, заданная машинистом, км/ч: станция присылает −1, когда
    /// ползунок на 0 (0 у неё — «не задана»).</summary>
    static int LocoKmh(Loco l) => Math.Max(0, l.Kmh);

    /// <summary>[ДОБАВЛЕНО 03.12.2026, шестая правка] Предельная скорость по типу: маневровый CKD6E — 80, поездной ТЭ33А —
    /// 120 км/ч (так же считает станция, TrainSim.MaxKmh).</summary>
    static int MaxOf(Loco l) => l.Sh ? 80 : 120;

    /// <summary>[ИЗМЕНЕНО 03.12.2026, девятая правка] Скорость ползунка (с пультом он повторяет ручку) — станции, для своего локомотива: изменилась —
    /// не чаще раза в 0,3 с; станция едет не с той скоростью (взяли локомотив, выбрали другой) — раз в 1,5 с.
    /// Было: скорость с POT2, не выше ползунка-предела.</summary>
    void SendPotSpeed()
    {
        if (!PotOn || Selected() is not { } l || l.Driver != Net.Me) return;
        int v = slider.Value;
        long now = Environment.TickCount64;
        if (v != potSent ? now - potSentAt < 300 : LocoKmh(l) == v || now - potSentAt < 1500) return;
        potSent = v;
        potSentAt = sentAt = now;
        Send("d_speed", ("kmh", v));
    }

    void PultButton(string action)
    {
        if (action == "sound") { SoundStart(); return; }   // [ИЗМЕНЕНО 07.12.2026, вторая правка] до отпускания   // [ДОБАВЛЕНО 07.12.2026] звук — и без выбранного локомотива
        if (action == "engine") { EngineToggle(); return; }   // [ДОБАВЛЕНО 17.12.2026]
        if (Selected() is not { } l) { Msg("Выберите локомотив в списке", false); return; }
        switch (action)
        {
            case "couple": Send("d_couple"); break;
            case "uncouple":
                if (l.Consist.Count == 0) Msg("У локомотива нет вагонов", false);
                else Send("d_uncouple", ("index", l.Consist.Count - 1));
                break;
            case "take": Send(l.Driver == Net.Me ? "d_release" : "d_take"); break;
            case "sound": SoundStart(); break;   // [ДОБАВЛЕНО 07.12.2026]
            case "stop": Send("d_move", ("dir", "stop")); break;   // [ИЗМЕНЕНО 03.12.2026, девятая правка] было через ход ручки (want)
        }
    }

    void Msg(string text, bool ok)
    {
        lblMsg.Text = L.T(text);
        lblMsg.ForeColor = ok ? Color.DarkGreen : Color.DarkRed;
    }

    static string Str(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    static bool Bool(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.True;
    static int Int(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var x) ? x : 0;
}
