using NAudio.Wave;

namespace DriverApp;

// =====================================================================
//  ЗВУК ЗАПУСКА ДВИГАТЕЛЯ  [ДОБАВЛЕНО 17.12.2026]
//  Кнопка «🔑 Запуск двигателя» в окне (или кнопка пульта с действием «engine» в «пульт.txt»): звук запуска
//  играет один раз целиком, «Заглушить двигатель» — сразу тишина. Файл — «engine_sound=» в «пульт.txt», по
//  умолчанию Звуки\звук_двигателя.wav рядом с Driver.exe (wav или mp3).
//  Свой звуковой выход, отдельный от звука поезда (TrainSound): оба могут звучать сразу. Задержка при нажатии
//  здесь не важна — файл открывается при каждом запуске.
// =====================================================================

public static class EngineSound
{
    static WaveOutEvent output;
    static AudioFileReader reader;

    /// <summary>Файл по умолчанию: Звуки\звук_двигателя.wav рядом с программой.</summary>
    public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, "Звуки", "звук_двигателя.wav");

    /// <summary>Звучит ли сейчас.</summary>
    public static bool Playing => output?.PlaybackState == PlaybackState.Playing;

    /// <summary>Сыграть файл с начала один раз. null — играет, иначе — почему нет.</summary>
    public static string Start(string path)
    {
        Stop();
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return $"нет файла звука двигателя: {path}";
        try
        {
            reader = new AudioFileReader(path);
            output = new WaveOutEvent { DesiredLatency = 100 };
            output.Init(reader);
            output.Play();
            return null;
        }
        catch (Exception ex)
        {
            Stop();
            return $"не прочитать звук {Path.GetFileName(path)}: {ex.Message}";
        }
    }

    /// <summary>Тишина и закрыть файл.</summary>
    public static void Stop()
    {
        try { output?.Stop(); } catch { }
        output?.Dispose();
        reader?.Dispose();
        output = null;
        reader = null;
    }
}
