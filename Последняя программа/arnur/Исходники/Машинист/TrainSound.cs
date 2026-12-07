using System.Runtime.InteropServices;
using System.Text;

namespace DriverApp;

// =====================================================================
//  ЗВУК ПОЕЗДА  [ДОБАВЛЕНО 07.12.2026]
//  Кнопка пульта (по умолчанию BTN3, действие «sound» в «пульт.txt») или «🔊 Звук поезда» в окне проигрывает mp3.
//  Файл — «пульт.txt», строка sound=…; по умолчанию Звуки\звук_поезда.mp3 рядом с Driver.exe. Играет системный
//  проигрыватель Windows (MCI, winmm.dll: mpegvideo) — без дополнительных библиотек.
//  [ИЗМЕНЕНО 07.12.2026, вторая правка] Звук — пока кнопка нажата: нажали — сразу с начала (держат дольше файла —
//  повторяется), отпустили — стоп. Файл открывается заранее, один раз (Load) — было: открывался при каждом нажатии,
//  отсюда задержка; и играл до конца, как ни держи.
//  Быстрый старт и стоп: звук заранее стоит на ПАУЗЕ в начале файла, без громкости (Arm — при загрузке и после
//  каждого отпускания, когда спешить некуда). Нажали — снять с паузы и громкость на полную; отпустили — громкость
//  в ноль (сразу), потом снова в начало на паузу. Запуск проигрывателя и перемотка (DirectShow, 100…330 мс) — не
//  в момент нажатия.
// =====================================================================

public static class TrainSound
{
    const string Alias = "drvtrain";
    static string opened;   // какой файл открыт (null — никакой)

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    static extern int mciSendString(string command, StringBuilder ret, int retLength, IntPtr callback);

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    static extern bool mciGetErrorString(int error, StringBuilder text, int length);

    /// <summary>Файл по умолчанию: Звуки\звук_поезда.mp3 рядом с программой.</summary>
    public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, "Звуки", "звук_поезда.mp3");

    static int Mci(string cmd) => mciSendString(cmd, null, 0, IntPtr.Zero);

    /// <summary>Открыть файл заранее (чтобы по кнопке звук начинался сразу). null — готово, иначе — почему нет.</summary>
    public static string Load(string path)
    {
        if (opened != null && string.Equals(opened, path, StringComparison.OrdinalIgnoreCase)) return null;
        Close();
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return $"нет файла звука: {path}";
        int e = Mci($"open \"{path}\" type mpegvideo alias {Alias}");
        if (e != 0) return Error(e);
        opened = path;
        Arm();
        return null;
    }

    /// <summary>Нажали: играть с начала, по кругу, пока не Stop. null — играет, иначе — почему нет.</summary>
    public static string Start(string path)
    {
        if (Load(path) is { } why) return why;
        Mci($"setaudio {Alias} volume to 1000");
        int e = armed ? Mci($"resume {Alias}") : 1;   // стоит на паузе в начале — только снять с паузы
        if (e != 0) { e = Mci($"play {Alias} from 0 repeat"); if (e != 0) e = Mci($"play {Alias} from 0"); }
        armed = false;
        return e == 0 ? null : Error(e);
    }

    /// <summary>Отпустили: остановить (файл остаётся открытым — следующее нажатие без задержки).</summary>
    public static void Stop()
    {
        if (opened == null) return;
        Mci($"setaudio {Alias} volume to 0");   // тихо — сразу
        Arm();                                   // и снова в начало на паузу — следующее нажатие без задержки
    }

    static bool armed;   // стоит на паузе в начале файла, без громкости

    /// <summary>Поставить звук в начало на паузу без громкости (проигрыватель запущен — снять с паузы быстро).</summary>
    static void Arm()
    {
        Mci($"setaudio {Alias} volume to 0");
        int e = Mci($"play {Alias} from 0 repeat");
        if (e != 0) e = Mci($"play {Alias} from 0");
        armed = e == 0 && Mci($"pause {Alias}") == 0;
    }

    /// <summary>Закрыть файл (сменили файл, выход).</summary>
    public static void Close()
    {
        Mci($"close {Alias}");
        opened = null;
        armed = false;
    }

    /// <summary>Что сейчас со звуком: "playing", "stopped" … ("" — не открыт) и громкость 0…1000. Для проверки.</summary>
    public static string Mode()
    {
        var sb = new StringBuilder(64);
        var vb = new StringBuilder(64);
        if (mciSendString($"status {Alias} mode", sb, sb.Capacity, IntPtr.Zero) != 0) return "";
        mciSendString($"status {Alias} volume", vb, vb.Capacity, IntPtr.Zero);
        return $"{sb}, громкость {vb}";
    }

    static string Error(int e)
    {
        var sb = new StringBuilder(256);
        return mciGetErrorString(e, sb, sb.Capacity) ? sb.ToString() : $"ошибка MCI {e}";
    }
}
