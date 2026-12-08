using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace DriverApp;

// =====================================================================
//  ЗВУК ПОЕЗДА  [ДОБАВЛЕНО 07.12.2026]
//  Кнопка пульта (по умолчанию BTN3, действие «sound» в «пульт.txt») или «🔊 Звук поезда» в окне — звук, ПОКА
//  кнопка нажата: нажали — сразу, держат — звучит, отпустили — стих. Файл — «пульт.txt», строка sound=…; по
//  умолчанию Звуки\звук_поезда.mp3 рядом с Driver.exe (mp3 или wav).
//  [ИЗМЕНЕНО 07.12.2026, третья правка] файл раскодируется один раз (NAudio) в память; тихое начало отрезается
//  («sound_from=» в «пульт.txt»: auto или секунды); держат дольше — повторяется громкая часть, стык — плавный 50 мс.
//  [ИЗМЕНЕНО 07.12.2026, четвёртая правка] Задержка при нажатии 100…200 мс: SoundPlayer при каждом нажатии заново
//  открывал звуковое устройство. Теперь звуковой выход (WASAPI, буфер 20 мс; нет — WaveOut 50 мс) открыт ВСЁ
//  ВРЕМЯ и играет тишину; нажали — тот же поток сразу переключается на звук с начала, отпустили — на тишину.
//  Звук заранее пересчитан под частоту и число каналов устройства (без пересчёта на ходу). Края — плавные 3 мс
//  (без щелчка).
//  [ИЗМЕНЕНО 08.12.2026, десятая правка] БЕЗ ПОВТОРА: нажали — звук один раз с начала, держат дольше файла — тишина,
//  отпустили — тишина. Было: держат дольше файла — громкая часть повторялась по кругу («звук идёт циклично»).
// =====================================================================

public static class TrainSound
{
    static IWavePlayer output;
    static LoopSource source;
    static string loadedKey;

    /// <summary>С какой секунды файла звучать: меньше 0 — само (по громкости).</summary>
    public static double From = -1;

    /// <summary>Что вышло при загрузке: откуда и докуда повторяется (секунды файла), чем играет — для проверки.</summary>
    public static double LoopStart { get; private set; }
    public static double LoopEnd { get; private set; }
    public static string Device { get; private set; } = "";

    /// <summary>Файл по умолчанию: Звуки\звук_поезда.mp3 рядом с программой.</summary>
    public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, "Звуки", "звук_поезда.mp3");

    /// <summary>Раскодировать файл и открыть звуковой выход заранее. null — готово, иначе — почему нет.</summary>
    public static string Load(string path)
    {
        string key = $"{path}|{From}";
        if (source != null && string.Equals(loadedKey, key, StringComparison.OrdinalIgnoreCase)) return null;
        Close();
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return $"нет файла звука: {path}";
        try
        {
            var (loop, rate, ch) = BuildLoop(path);
            // выход: WASAPI (общий режим, 20 мс) под формат устройства; не вышло — WaveOut 50 мс
            try
            {
                using var en = new MMDeviceEnumerator();
                var dev = en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                var mix = dev.AudioClient.MixFormat;
                source = new LoopSource(Adapt(loop, rate, ch, mix.SampleRate, mix.Channels), mix.SampleRate, mix.Channels);
                var w = new WasapiOut(dev, AudioClientShareMode.Shared, true, 20);
                w.Init(source);
                output = w;
                Device = $"WASAPI {mix.SampleRate} Гц, {mix.Channels} кан.";
            }
            catch
            {
                output?.Dispose();
                source = new LoopSource(loop, rate, ch);
                var w = new WaveOutEvent { DesiredLatency = 50, NumberOfBuffers = 2 };
                w.Init(source);
                output = w;
                Device = $"WaveOut {rate} Гц, {ch} кан.";
            }
            output.Play();   // играет тишину — ждёт нажатия
            loadedKey = key;
            return null;
        }
        catch (Exception ex)
        {
            Close();
            return $"не прочитать звук {Path.GetFileName(path)}: {ex.Message}";
        }
    }

    /// <summary>Нажали: звук сразу с начала, один раз (до конца файла или до Stop). null — играет, иначе — почему нет.</summary>
    /// <param name="restart">[ИЗМЕНЕНО 08.12.2026, восьмая правка] false — продолжить с того же места (повторное нажатие сразу после отпускания)</param>
    public static string Start(string path, bool restart = true)
    {
        if (Load(path) is { } why) return why;
        if (output.PlaybackState != PlaybackState.Playing) output.Play();   // выход остановился (сменили устройство) — снова
        source.Start(restart);
        return null;
    }

    /// <summary>Отпустили: стих (за ≤ 20 мс буфера).</summary>
    public static void Stop() => source?.Stop();

    public static void Close()
    {
        try { output?.Stop(); } catch { }
        output?.Dispose();
        output = null;
        source = null;
        loadedKey = null;
    }

    /// <summary>"playing" — звучит, "stopped" — тишина (отпустили или файл кончился), "" — не загружен.</summary>
    public static string Mode() => source == null ? "" : source.On ? "playing" : "stopped";

    /// <summary>Источник для выхода: тишина, а после Start — звук с начала один раз (поток звука сам переключается).</summary>
    sealed class LoopSource(float[] data, int rate, int channels) : ISampleProvider
    {
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(rate, channels);
        volatile bool on, restart;
        int pos;
        float gain;                                         // 0…1 — плавные края
        readonly float ramp = 1f / Math.Max(1, rate * 3 / 1000);   // 3 мс

        public bool On => on;
        public void Start(bool fromStart = true) { if (fromStart) restart = true; on = true; }   // [ИЗМЕНЕНО 08.12.2026, восьмая правка] fromStart
        public void Stop() => on = false;

        public int Read(float[] buffer, int offset, int count)
        {
            if (restart) { restart = false; pos = 0; gain = 0; }
            // [ИЗМЕНЕНО 08.12.2026, одиннадцатая правка] тишина — поэлементно. Было Array.Clear: NAudio отдаёт сюда byte[] из
            // WaveBuffer под видом float[], и Array.Clear(buffer, offset, count) очищал count БАЙТОВ — четверть буфера. В
            // остальных трёх четвертях оставались куски уже сыгранного звука, и выход повторял их по кругу: «звук
            // циклится» после конца файла и «искажённый» звук после отпускания кнопки.
            if (!on && gain <= 0) { for (int i = 0; i < count; i++) buffer[offset + i] = 0; return count; }
            int ch = WaveFormat.Channels;
            for (int i = 0; i < count; i += ch)
            {
                gain = on ? Math.Min(1f, gain + ramp) : Math.Max(0f, gain - ramp);
                for (int c = 0; c < ch && i + c < count; c++)
                {
                    buffer[offset + i + c] = gain > 0 ? data[pos + c] * gain : 0;
                }
                if (gain > 0)
                {
                    pos += ch;
                    // [ИЗМЕНЕНО 08.12.2026, десятая правка] файл кончился — тишина (было: pos = 0, снова по кругу)
                    if (pos >= data.Length) { on = false; gain = 0; pos = 0; }
                }
            }
            return count;
        }
    }

    /// <summary>Пересчитать петлю под частоту и каналы устройства (один раз, при загрузке).</summary>
    static float[] Adapt(float[] s, int rate, int ch, int toRate, int toCh)
    {
        if (rate != toRate)
        {
            var src = new WdlResamplingSampleProvider(new ArraySource(s, rate, ch), toRate);
            var outL = new List<float>(s.Length * toRate / rate + 1024);
            var buf = new float[toRate * ch];
            int n;
            while ((n = src.Read(buf, 0, buf.Length)) > 0) outL.AddRange(buf.AsSpan(0, n).ToArray());
            s = outL.ToArray();
        }
        if (ch == toCh) return s;
        int frames = s.Length / ch;
        var d = new float[frames * toCh];
        for (int f = 0; f < frames; f++)
            for (int c = 0; c < toCh; c++)
                d[f * toCh + c] = c < ch ? s[f * ch + c] : (ch == 1 || c < 2 ? s[f * ch + c % ch] : 0);   // моно → во все; лишние каналы — тишина
        return d;
    }

    sealed class ArraySource(float[] data, int rate, int channels) : ISampleProvider
    {
        int pos;
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(rate, channels);
        public int Read(float[] buffer, int offset, int count)
        {
            int n = Math.Min(count, data.Length - pos);
            for (int i = 0; i < n; i++) buffer[offset + i] = data[pos + i];   // [ИЗМЕНЕНО 08.12.2026, одиннадцатая правка] не Array.Copy (см. LoopSource.Read)
            pos += n;
            return n;
        }
    }

    /// <summary>Раскодировать, найти громкую часть (float, частота и каналы файла). [ИЗМЕНЕНО 08.12.2026, десятая правка]
    /// без петли: громкая часть как есть, конец гаснет за 20 мс (было: стык петли — плавный переход 50 мс).</summary>
    static (float[] loop, int rate, int ch) BuildLoop(string path)
    {
        float[] s;
        int rate, ch;
        using (var r = new AudioFileReader(path))
        {
            rate = r.WaveFormat.SampleRate;
            ch = r.WaveFormat.Channels;
            var all = new List<float>();
            var buf = new float[rate * ch];
            int n;
            while ((n = r.Read(buf, 0, buf.Length)) > 0) all.AddRange(buf.AsSpan(0, n).ToArray());
            s = all.ToArray();
        }
        int frames = s.Length / ch;
        if (frames < rate / 10) throw new InvalidDataException("файл слишком короткий");

        // громкость окнами по 20 мс
        int win = Math.Max(1, rate / 50), wins = frames / win;
        var rms = new double[wins];
        for (int w = 0; w < wins; w++)
        {
            double sum = 0;
            for (int i = w * win * ch; i < (w + 1) * win * ch; i++) sum += s[i] * (double)s[i];
            rms[w] = Math.Sqrt(sum / (win * ch));
        }
        var loud = rms.Where(v => v > 0.002).OrderBy(v => v).ToArray();
        double typical = loud.Length > 0 ? loud[loud.Length / 2] : 0;   // обычная громкость файла — медиана
        double thr = typical * 0.5;
        int first = 0, last = wins - 1;
        if (typical > 0)
        {
            while (first < wins - 1 && rms[first] < thr) first++;
            while (last > first && rms[last] < thr) last--;
        }
        int start = From >= 0 ? (int)Math.Min(frames - 1, From * rate) : Math.Max(0, first - 1) * win;
        int end = Math.Clamp((last + 1) * win, Math.Min(frames, start + rate / 10), frames);
        if (From >= 0 && end <= start + rate / 10) end = frames;
        LoopStart = start / (double)rate;
        LoopEnd = end / (double)rate;

        int len = end - start, x = Math.Min(rate / 50, len / 4);
        var clip = new float[len * ch];
        Array.Copy(s, start * ch, clip, 0, len * ch);
        for (int i = 0; i < x; i++)   // конец гаснет — без щелчка
        {
            float a = (x - i) / (float)x;
            int k = len - x + i;
            for (int c = 0; c < ch; c++) clip[k * ch + c] *= a;
        }
        return (clip, rate, ch);
    }
}
