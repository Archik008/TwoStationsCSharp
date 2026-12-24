using StationApp.Core;
using StationApp.Model;

namespace StationApp;

/// <summary>Какая это станция: имя на сервере (его видит ДНЦ), папка настроек, схема.</summary>
static class ThisStation
{
    public const string Id = "chemolgan-aksengir";
    public const string SettingsFolder = "StationChemolganAksengir";
    public static HandLayout Build(Interlocking il) => new Peregon.PeregonLayout(il);

    /// <summary>Строки в журнал при запуске.</summary>
    public static readonly string[] Hello =
    {
        "Двухпутная автоблокировка КЭБ-1: путь I — нечётные поезда к Чемолгану (проходные 9, 7, 5, 3, 1), путь II — чётные к Аксенгиру (10, 8, 6, 4, 2).",
        "Аварии на путепроводах и мосту, срабатывание УКСПС — галочками в колонке «Имитация»."
    };
}
