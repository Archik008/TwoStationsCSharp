using System.Runtime.InteropServices;
using System.Text;

namespace DriverApp;

// =====================================================================
//  ЗВУК ПОЕЗДА  [ДОБАВЛЕНО 07.12.2026]
//  Кнопка пульта (по умолчанию BTN3, действие «sound» в «пульт.txt») или «🔊 Звук поезда» в окне проигрывает mp3.
//  Файл — «пульт.txt», строка sound=…; по умолчанию Звуки\звук_поезда.mp3 рядом с Driver.exe. Играет системный
//  проигрыватель Windows (MCI, winmm.dll: mpegvideo) — без дополнительных библиотек; нажали ещё раз — звук сначала.
// =====================================================================

public static class TrainSound
{
    const string Alias = "drvtrain";

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    static extern int mciSendString(string command, StringBuilder ret, int retLength, IntPtr callback);

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    static extern bool mciGetErrorString(int error, StringBuilder text, int length);

    /// <summary>Файл по умолчанию: Звуки\звук_поезда.mp3 рядом с программой.</summary>
    public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, "Звуки", "звук_поезда.mp3");

    /// <summary>Проиграть файл с начала. null — играет, иначе — почему нет.</summary>
    public static string Play(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return $"нет файла звука: {path}";
        mciSendString($"close {Alias}", null, 0, IntPtr.Zero);   // прошлый звук — остановить
        int e = mciSendString($"open \"{path}\" type mpegvideo alias {Alias}", null, 0, IntPtr.Zero);
        if (e == 0) e = mciSendString($"play {Alias} from 0", null, 0, IntPtr.Zero);
        return e == 0 ? null : Error(e);
    }

    /// <summary>Что сейчас со звуком: "playing", "stopped" … ("" — не открыт). Для проверки.</summary>
    public static string Mode()
    {
        var sb = new StringBuilder(64);
        return mciSendString($"status {Alias} mode", sb, sb.Capacity, IntPtr.Zero) == 0 ? sb.ToString() : "";
    }

    public static void Stop() => mciSendString($"close {Alias}", null, 0, IntPtr.Zero);

    static string Error(int e)
    {
        var sb = new StringBuilder(256);
        return mciGetErrorString(e, sb, sb.Capacity) ? sb.ToString() : $"ошибка MCI {e}";
    }
}
