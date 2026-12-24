using StationApp.Core;
using StationApp.Model;

namespace StationApp;

/// <summary>Какая это станция: имя на сервере (его видит ДНЦ), папка настроек, схема.</summary>
static class ThisStation
{
    public const string Id = "chemolgan";
    public const string SettingsFolder = "StationChemolgan";
    public static HandLayout Build(Interlocking il) => new Chemolgan.ChemolganLayout(il);

    /// <summary>Строки в журнал при запуске.</summary>
    public static readonly string[] Hello =
    {
        "Перегоны двухпутные: слева — на Жингильды (Арысь), справа — на Аксенгер (Алматы). Приём по неправильному пути — входные ЧД и НД.",
        "Макета Arduino у станции нет — стрелки, светофоры и поезда только на экране."
    };
}
