using System.Media;
using NAudio.Wave;

namespace DriverApp;

// =====================================================================
//  ЗВУК ПОЕЗДА  [ДОБАВЛЕНО 07.12.2026]
//  Кнопка пульта (по умолчанию BTN3, действие «sound» в «пульт.txt») или «🔊 Звук поезда» в окне — звук, ПОКА
//  кнопка нажата: нажали — сразу, держат — звучит, отпустили — стих. Файл — «пульт.txt», строка sound=…; по
//  умолчанию Звуки\звук_поезда.mp3 рядом с Driver.exe (mp3 или wav).
//  [ИЗМЕНЕНО 07.12.2026, третья правка] Было: системный проигрыватель Windows (MCI) — файл держался на паузе без
//  громкости; если пауза или громкость на компьютере не срабатывали, звук играл постоянно, и начало файла
//  (нарастание ~0,6 с) звучало как задержка. Теперь файл РАСКОДИРУЕТСЯ один раз (NAudio) в память, и играет готовый
//  звук (SoundPlayer — как звонок взреза станций): старт и стоп сразу, без пауз и громкости.
//    • тихое начало отрезается: звук начинается там, где громкость дошла до половины обычной для файла
//      («sound_from=» в «пульт.txt»: auto — так, число — с этой секунды);
//    • держат дольше — повторяется громкая часть (без затихания в конце), стык — с плавным переходом 50 мс.
// =====================================================================

public static class TrainSound
{
    static SoundPlayer player;
    static MemoryStream wav;
    static string loaded, loadedFrom;
    static bool playing;

    /// <summary>С какой секунды файла звучать: меньше 0 — само (по громкости).</summary>
    public static double From = -1;

    /// <summary>Что вышло при загрузке: откуда и докуда повторяется (секунды файла) — для проверки и подписи.</summary>
    public static double LoopStart { get; private set; }
    public static double LoopEnd { get; private set; }

    /// <summary>Файл по умолчанию: Звуки\звук_поезда.mp3 рядом с программой.</summary>
    public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, "Звуки", "звук_поезда.mp3");

    /// <summary>Раскодировать файл заранее (по кнопке звук — сразу). null — готово, иначе — почему нет.</summary>
    public static string Load(string path)
    {
        string key = $"{path}|{From}";
        if (loaded != null && string.Equals(loadedFrom, key, StringComparison.OrdinalIgnoreCase)) return null;
        Close();
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return $"нет файла звука: {path}";
        try
        {
            wav = BuildLoop(path);
            player = new SoundPlayer(wav);
            player.Load();
            loaded = path;
            loadedFrom = key;
            return null;
        }
        catch (Exception ex)
        {
            Close();
            return $"не прочитать звук {Path.GetFileName(path)}: {ex.Message}";
        }
    }

    /// <summary>Нажали: звук сразу и по кругу, пока не Stop. null — играет, иначе — почему нет.</summary>
    public static string Start(string path)
    {
        if (Load(path) is { } why) return why;
        if (playing) return null;
        player.PlayLooping();
        playing = true;
        return null;
    }

    /// <summary>Отпустили: стих.</summary>
    public static void Stop()
    {
        if (!playing) return;
        player?.Stop();
        playing = false;
    }

    public static void Close()
    {
        Stop();
        player?.Dispose();
        player = null;
        wav?.Dispose();
        wav = null;
        loaded = loadedFrom = null;
    }

    /// <summary>"playing" — играет, "stopped" — готов, "" — не загружен. Для проверки.</summary>
    public static string Mode() => playing ? "playing" : player != null ? "stopped" : "";

    /// <summary>Раскодировать, найти громкую часть, сделать WAV 16 бит для повтора по кругу.</summary>
    static MemoryStream BuildLoop(string path)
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

        // повтор по кругу: стык — плавный переход x (хвост гаснет, начало нарастает); петля начинается с x
        int len = end - start, x = Math.Min(rate / 20, len / 4);
        var loop = new float[(len - x) * ch];
        for (int k = 0; k < len - x; k++)
            for (int c = 0; c < ch; c++)
                loop[k * ch + c] = s[(start + x + k) * ch + c];
        for (int i = 0; i < x; i++)
        {
            float a = i / (float)x;
            int k = len - 2 * x + i;   // хвост петли
            for (int c = 0; c < ch; c++)
                loop[k * ch + c] = s[(start + len - x + i) * ch + c] * (1 - a) + s[(start + i) * ch + c] * a;
        }

        var ms = new MemoryStream();
        using (var w = new WaveFileWriter(new KeepOpen(ms), new WaveFormat(rate, 16, ch)))
        {
            var pcm = new byte[loop.Length * 2];
            for (int i = 0; i < loop.Length; i++)
            {
                short v = (short)Math.Clamp((int)Math.Round(loop[i] * 32767f), short.MinValue, short.MaxValue);
                pcm[2 * i] = (byte)v;
                pcm[2 * i + 1] = (byte)(v >> 8);
            }
            w.Write(pcm, 0, pcm.Length);
        }
        ms.Position = 0;
        return ms;
    }

    /// <summary>WaveFileWriter закрывает поток — а память нужна дальше.</summary>
    sealed class KeepOpen(Stream inner) : Stream
    {
        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => inner.CanSeek;
        public override bool CanWrite => inner.CanWrite;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set => inner.Position = value; }
        public override void Flush() => inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
        public override void SetLength(long value) => inner.SetLength(value);
        public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);
        protected override void Dispose(bool disposing) => Flush();
    }
}
