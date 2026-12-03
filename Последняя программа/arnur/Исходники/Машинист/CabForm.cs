namespace DriverApp;

// =====================================================================
//  КАБИНА МАШИНИСТА НА ВТОРОМ МОНИТОРЕ  [ДОБАВЛЕНО 02.12.2026]
//  [ИЗМЕНЕНО 03.12.2026] как у АКЖТ: одно окно на оба монитора (рядом, слева или справа), у каждого монитора — своя
//  часть окна: на одном — схемы станций (лента и список станций), на другом — кабина (CabView) во весь монитор.
//  Было: кабина — отдельным окном (CabForm) на втором мониторе, окно схем — на первом.
//  В кабине — панель машиниста (DriverPanel) крупно, в две колонки: слева — список локомотивов и пульт, справа —
//  спидометр, выбранный локомотив и кнопки «Назад / Стоп / Вперёд», прицепка, отцепка, вагоны. На одном мониторе
//  кабины нет: панель — в левой части окна схем, как раньше. Какой монитор — кабина, меняет «⇄» (Settings.CabOnPrimary).
//  Часть окна и её монитор задаёт DncForm.PlaceOnScreens (CabFactory, CabScreen → Cab.Place).
// =====================================================================

/// <summary>Часть окна «кабина» — во весь свой монитор.</summary>
public class CabView : Panel
{
    public readonly FlowLayoutPanel LeftCol, RightCol;

    public CabView()
    {
        Visible = false;
        BackColor = Color.FromArgb(232, 236, 240);
        Font = new Font("Segoe UI", 9f);
        var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(24, 16, 24, 16) };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        table.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        LeftCol = Col();
        RightCol = Col();
        table.Controls.Add(LeftCol, 0, 0);
        table.Controls.Add(RightCol, 1, 0);
        Controls.Add(table);
    }

    static FlowLayoutPanel Col() => new()
    {
        Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Margin = new Padding(8, 0, 8, 0),
    };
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
        if (area is { } r)
        {
            // крупнее — по монитору: высота колонки панели ≈ 520 точек при k = 1, ширина правой (спидометр ×1,4) ≈ 370
            float k = Math.Clamp(Math.Min(r.Height / 520f, (r.Width - 120) / 2f / 370f), 1f, 2.4f);
            Panel.ToCab(View.LeftCol, View.RightCol, k);
        }
        else Panel.ToSide();
    }
}
