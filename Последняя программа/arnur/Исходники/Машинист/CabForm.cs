namespace DriverApp;

// =====================================================================
//  КАБИНА МАШИНИСТА НА ВТОРОМ МОНИТОРЕ  [ДОБАВЛЕНО 02.12.2026]
//  [ИЗМЕНЕНО 03.12.2026] как у АКЖТ: одно окно на оба монитора (рядом, слева или справа), у каждого монитора — своя
//  часть окна: на одном — схемы станций (лента и список станций), на другом — кабина (CabView) во весь монитор.
//  Было: кабина — отдельным окном (CabForm) на втором мониторе, окно схем — на первом.
//  [ИЗМЕНЕНО 03.12.2026] В кабине — только нужное машинисту. Было: две колонки со всей панелью (список, пульт, вагоны).
//  [ИЗМЕНЕНО 03.12.2026, вторая правка] Раскладка по удобству — колонки 24 / 56 / 20 %, строки 56 / 44 %:
//    ┌──────────────┬──────────────────────────────┬───────────┐
//    │ №1           │                              │  ┌─┐      │
//    │ где, вагоны  │        спидометр             │  │●│ локо- │
//    │ режим        │                              │  │●│ мотив-│
//    ├──────────────┼──────────────────────────────┤  │●│ ный   │
//    │              │ ◀ Назад ■ Стоп Вперёд ▶ ═●══ │  └─┘      │
//    │              │ Прицепить  Отцепить…         │ впереди   │
//    └──────────────┴──────────────────────────────┴───────────┘
//  Смотреть — сверху (номер, светофор на уровне глаз), руки — внизу посередине (ход, ползунок скорости рядом
//  с «Вперёд», прицепка). На одном мониторе кабины нет: панель — в левой части окна, как раньше. Какой монитор —
//  кабина, меняет «⇄» (Settings.CabOnPrimary). Часть окна и её монитор задаёт DncForm.PlaceOnScreens
//  (CabFactory, CabScreen → Cab.Place).
// =====================================================================

/// <summary>Часть окна «кабина» — во весь свой монитор: 3 колонки × 2 строки (см. схему выше).</summary>
public class CabView : Panel
{
    public const float LeftPart = 0.24f, MidPart = 0.56f, RightPart = 0.20f, TopPart = 0.56f;
    readonly TableLayoutPanel table = new() { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 2, Padding = new Padding(28, 20, 28, 20) };

    public CabView()
    {
        Visible = false;
        BackColor = Color.FromArgb(232, 236, 240);
        Font = new Font("Segoe UI", 9f);
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, LeftPart * 100));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, MidPart * 100));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, RightPart * 100));
        table.RowStyles.Add(new RowStyle(SizeType.Percent, TopPart * 100));
        table.RowStyles.Add(new RowStyle(SizeType.Percent, (1 - TopPart) * 100));
        Controls.Add(table);
    }

    /// <summary>Поставить часть панели в клетку (колонка 0…2, строка 0…1); anchor — где в клетке.</summary>
    public void Put(Control c, int col, int row, AnchorStyles anchor, int rowSpan = 1)
    {
        c.Anchor = anchor;
        table.Controls.Add(c, col, row);
        table.SetRowSpan(c, rowSpan);
    }
}

/// <summary>Где панель машиниста: в окне схем (один монитор) или в кабине на другом мониторе.</summary>
public static class Cab
{
    public static DriverPanel Panel;
    public static CabView View;

    /// <summary>Часть окна «кабина» (создаёт окно схем один раз).</summary>
    public static Control Create() => View = new CabView();

    /// <summary>area — рабочая область монитора кабины; null — один монитор, панель в окне схем.</summary>
    public static void Place(Rectangle? area)
    {
        if (Panel == null || View == null) return;
        if (area is { } r) Panel.ToCab(View, r);
        else Panel.ToSide();
    }
}
