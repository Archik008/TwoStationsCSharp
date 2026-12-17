using System.Reflection;

namespace StationApp;

// =====================================================================
//  ПРОГРАММА ОДНОЙ СТАНЦИИ  [ДОБАВЛЕНО 14.12.2026]
//  Из кода «Станции по схеме» собираются и отдельные программы (Бурундай, Перегон Жирен-Айгыр): свой exe, своя папка,
//  своя схема рядом с exe и своё имя на сервере — чтобы ДНЦ видел их разными станциями.
//  Какая станция — записано в .csproj программы (AssemblyMetadata StationId и StationFile).
//  У самой «Станции по схеме» этих записей нет: Id = null, схему выбирает пользователь.
// =====================================================================

static class FixedStation
{
    /// <summary>Имя на сервере (латиница), null — «Станция по схеме».</summary>
    public static readonly string Id = Meta("StationId");
    /// <summary>Файл схемы рядом с exe.</summary>
    public static readonly string File = Meta("StationFile") is { } f ? Path.Combine(AppContext.BaseDirectory, f) : null;
    public static bool On => Id != null;
    /// <summary>Папка настроек программы в %LOCALAPPDATA%.</summary>
    public static string SettingsFolder => On ? "Station_" + Id : "StationScheme";

    static string Meta(string key) => typeof(FixedStation).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(a => a.Key == key)?.Value is { Length: > 0 } v ? v : null;
}
