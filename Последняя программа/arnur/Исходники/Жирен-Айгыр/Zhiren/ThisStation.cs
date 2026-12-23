using StationApp.Core;
using StationApp.Model;

namespace StationApp;

/// <summary>Какая это станция: имя на сервере (его видит ДНЦ), папка настроек, схема.</summary>
static class ThisStation
{
    public const string Id = "zhiren";
    public const string SettingsFolder = "StationZhiren";
    public static HandLayout Build(Interlocking il) => new Zhiren.ZhirenLayout(il);

    /// <summary>Строки в журнал при запуске.</summary>
    public static readonly string[] Hello =
    {
        "Перегоны двухпутные: слева — на Копа (Шу), справа — на Казыбек-Бек (Алматы). Приём по неправильному пути — входные ЧД и НД. Манёвры — лунно-белым на выходных.",
        "Макета Arduino у станции нет — стрелки, светофоры и поезда только на экране."
    };
}
