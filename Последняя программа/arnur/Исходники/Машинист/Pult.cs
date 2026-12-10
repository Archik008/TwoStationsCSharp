using System.IO.Ports;
using System.Text.RegularExpressions;

namespace DriverApp;

// =====================================================================
//  ПУЛЬТ МАШИНИСТА НА ARDUINO  [ДОБАВЛЕНО 02.12.2026]
//  [ДОБАВЛЕНО 03.12.2026] Прошивка платы — Инструменты\Пульт_машиниста\arduino\DriverPult\DriverPult.ino
//  (подключение и как прошить — Инструменты\Пульт_машиниста\ЧИТАЙ_МЕНЯ.txt).
//  Плата раз в 200 мс шлёт по COM-порту (9600 бод) строку:
//    POT1(A0): 512 (50%) | POT2(A1): 0 (0%) | Buttons: B1[p10]=0 B2[p11]=1 B3[p12]=0 B4[p13]=0 B5[p9]=0
//  [ДОБАВЛЕНО 07.12.2026] Пульт с ЭНКОДЕРАМИ (скетч DriverPult v2): строка
//    ENC_REV: 1 | ENC_SPD: -3 | Buttons: B1[A1]=0 B2[A2]=0 B3[A0]=1
//  ENC_REV / ENC_SPD — щелчки энкодеров «Реверс» и «Скорость» от включения платы (Data.Enc, Rev, Spd); программа
//  смотрит разницу с прошлой строкой (DriverPanel.OnPult). Строка с потенциометрами (POT1 …) — как раньше.
//  [ИЗМЕНЕНО 07.12.2026, четвёртая правка] Скорость порта подбирается сама: 115200 бод (скетч v3 — строка идёт ~5 мс вместо ~60), нет данных 3 с —
//  9600 (скетчи v1, v2), и так по кругу. ENC_REV у скетча v3 — положение рычага (−1 / 0 / 1), не щелчки.
//  [ИЗМЕНЕНО 03.12.2026, девятая правка] Ручка (POT1, или POT2 — «pot=2» в «пульт.txt») — СКОРОСТЬ: 0…1023 → 0…предел локомотива, ползунок окна
//  повторяет её (DriverPanel.OnPult). Направление — кнопками «Назад / Стоп / Вперёд» в окне.
//  Было: POT1 делилась на 5 диапазонов (назад, —, стоп, —, вперёд) и задавала направление (Zone остался — не используется).
//  POT2 — скорость (DriverPanel: не выше предела-ползунка). [ИЗМЕНЕНО 03.12.2026, восьмая правка] в строке нет POT2 — Pot2 = −1 (было 0: «скорость 0»).
//  Кнопки B1…B5 — действия машиниста (что на какой кнопке — файл «пульт.txt», см. DriverPanel).
//  [ДОБАВЛЕНО 10.12.2026] Пульт с РЫЧАГАМИ-потенциометрами (скетч DriverPultPot v12): позиции считает плата —
//    REV: 1 | POS: 2 | ADC_REV: 221 | ADC_SPD: 381 | GAP: - | Buttons: B1[10]=0 B2[11]=0 B3[A2]=0 B4[12]=0 B5[13]=0
//  (Data.Lever; инерция — DriverPanel.TickLever).
//  Порт читается в отдельном потоке; строки приходят в окно событием Reading (в потоке окна).
// =====================================================================

public sealed class Pult : IDisposable
{
    public const int Baud = 9600;   // скетчи v1, v2
    /// <summary>[ИЗМЕНЕНО 07.12.2026, четвёртая правка] Скорости порта по очереди: скетч v3 — 115200, прежние — 9600.</summary>
    public static readonly int[] Bauds = { 115200, 9600 };
    const int BaudTryMs = 3000;   // плата после открытия порта перезагружается (~1,5 с) — ждём дольше
    /// <summary>Pot1, Pot2 — потенциометры (−1 — нет). [ДОБАВЛЕНО 07.12.2026] Enc — плата с энкодерами: Rev, Spd — их щелчки.</summary>
    /// [ИЗМЕНЕНО 08.12.2026, вторая правка] SpdMax — сколько позиций у рычага «Скорость» (скетч v5, «SPD_MAX: 5»); 0 — не сказано.
    /// [ИЗМЕНЕНО 08.12.2026, девятая правка] SpdMin — упор рычага «Скорость» в минус (скетч v11, «SPD_MIN: -3»; скетчи v9, v10 его не шлют — −3).
    /// [ДОБАВЛЕНО 10.12.2026] Lever — пульт с потенциометрами-рычагами (скетч DriverPultPot v12): позиции считает плата — LRev (реверс −1 / 0 / 1),
    /// LPos (контроллер: −2 — 2 ТП, −1 — 1 ТП, 0 — нейтраль, 1…3 — ходовые), ARev, ASpd — показания АЦП, Gap — рычаг между диапазонами.
    public record Data(int Pot1, int Pot2, bool[] Buttons, bool Enc = false, long Rev = 0, long Spd = 0, int SpdMax = 0, int SpdMin = DefaultSpdMin,
                       bool Lever = false, int LRev = 0, int LPos = 0, int ARev = -1, int ASpd = -1, string Gap = "");
    public const int DefaultSpdMin = -3;
    // [ДОБАВЛЕНО 10.12.2026] скетч DriverPultPot: «REV: 1 | POS: 2 | ADC_REV: 221 | ADC_SPD: 381 | GAP: - | Buttons: …» (REV — не ENC_REV)
    static readonly Regex rxLRev = new(@"(?<![A-Z_])REV\s*:\s*(-?\d+)", RegexOptions.Compiled);
    static readonly Regex rxLPos = new(@"(?<![A-Z_])POS\s*:\s*(-?\d+)", RegexOptions.Compiled);
    static readonly Regex rxARev = new(@"ADC_REV\s*:\s*(\d+)", RegexOptions.Compiled);
    static readonly Regex rxASpd = new(@"ADC_SPD\s*:\s*(\d+)", RegexOptions.Compiled);
    static readonly Regex rxGap = new(@"GAP\s*:\s*([A-Z+\-]+)", RegexOptions.Compiled);

    static readonly Regex rxPot1 = new(@"POT1\s*\(A0\)\s*:\s*(\d+)", RegexOptions.Compiled);
    static readonly Regex rxPot2 = new(@"POT2\s*\(A1\)\s*:\s*(\d+)", RegexOptions.Compiled);
    // [ДОБАВЛЕНО 07.12.2026] в скобках — любой пин: [p10] (потенциометры) или [A1] (энкодеры); было только [p…]
    static readonly Regex rxBtn = new(@"B(\d+)\s*\[[^\]]*\]\s*=\s*([01])", RegexOptions.Compiled);
    static readonly Regex rxRev = new(@"ENC_REV\s*:\s*(-?\d+)", RegexOptions.Compiled);   // [ДОБАВЛЕНО 07.12.2026]
    static readonly Regex rxSpd = new(@"ENC_SPD\s*:\s*(-?\d+)", RegexOptions.Compiled);
    static readonly Regex rxSpdMax = new(@"SPD_MAX\s*:\s*(\d+)", RegexOptions.Compiled);   // [ИЗМЕНЕНО 08.12.2026, вторая правка]
    static readonly Regex rxSpdMin = new(@"SPD_MIN\s*:\s*(-?\d+)", RegexOptions.Compiled);   // [ДОБАВЛЕНО 08.12.2026, девятая правка]

    readonly SerialPort port;
    readonly SynchronizationContext ui;
    readonly Thread reader;
    volatile bool stop;

    /// <summary>Пришла строка с данными пульта.</summary>
    public event Action<Data> Reading;
    /// <summary>Порт закрылся с ошибкой (плату выдернули и т. п.).</summary>
    public event Action<string> Failed;
    public string PortName => port.PortName;
    public DateTime LastAt { get; private set; } = DateTime.MinValue;

    public Pult(string portName)
    {
        ui = SynchronizationContext.Current ?? new SynchronizationContext();
        port = new SerialPort(portName, Bauds[0]) { NewLine = "\n", ReadTimeout = 500, DtrEnable = true };   // [ИЗМЕНЕНО 07.12.2026, четвёртая правка] было Baud
        port.Open();
        reader = new Thread(Loop) { IsBackground = true, Name = "Pult " + portName };
        reader.Start();
    }

    /// <summary>Диапазон ручки контроллера 1…5 (1023 / 5 ≈ 205 значений на диапазон).</summary>
    public static int Zone(int raw) => Math.Clamp(Math.Clamp(raw, 0, 1023) * 5 / 1024, 0, 4) + 1;

    /// <summary>Разобрать строку платы; null — это не строка с данными (например, приветствие после сброса).</summary>
    public static Data Parse(string line)
    {
        var m1 = rxPot1.Match(line);
        var mr = rxRev.Match(line);
        var ms = rxSpd.Match(line);
        var lr = rxLRev.Match(line);   // [ДОБАВЛЕНО 10.12.2026] пульт с рычагами-потенциометрами
        var lp = rxLPos.Match(line);
        if (!m1.Success && !(mr.Success && ms.Success) && !(lr.Success && lp.Success)) return null;
        var m2 = rxPot2.Match(line);
        var btn = new bool[5];
        foreach (Match b in rxBtn.Matches(line))
        {
            int i = int.Parse(b.Groups[1].Value) - 1;
            if (i >= 0 && i < btn.Length) btn[i] = b.Groups[2].Value == "1";
        }
        if (lr.Success && lp.Success && !m1.Success && !mr.Success)   // [ДОБАВЛЕНО 10.12.2026]
        {
            var ar = rxARev.Match(line);
            var asp = rxASpd.Match(line);
            var g = rxGap.Match(line);
            return new Data(-1, -1, btn, Lever: true,
                            LRev: Math.Clamp(int.Parse(lr.Groups[1].Value), -1, 1), LPos: Math.Clamp(int.Parse(lp.Groups[1].Value), -2, 3),
                            ARev: ar.Success ? int.Parse(ar.Groups[1].Value) : -1, ASpd: asp.Success ? int.Parse(asp.Groups[1].Value) : -1,
                            Gap: g.Success && g.Groups[1].Value != "-" ? g.Groups[1].Value : "");
        }
        // [ДОБАВЛЕНО 07.12.2026] плата с энкодерами
        var mx = rxSpdMax.Match(line);   // [ИЗМЕНЕНО 08.12.2026, вторая правка]
        var mn = rxSpdMin.Match(line);   // [ДОБАВЛЕНО 08.12.2026, девятая правка]
        if (!m1.Success) return new Data(-1, -1, btn, true, long.Parse(mr.Groups[1].Value), long.Parse(ms.Groups[1].Value),
                                         mx.Success ? int.Parse(mx.Groups[1].Value) : 0,
                                         mn.Success ? int.Parse(mn.Groups[1].Value) : DefaultSpdMin);
        return new Data(int.Parse(m1.Groups[1].Value), m2.Success ? int.Parse(m2.Groups[1].Value) : -1, btn);   // [ИЗМЕНЕНО 03.12.2026, восьмая правка] −1 — POT2 нет
    }

    /// <summary>[ИЗМЕНЕНО 07.12.2026, четвёртая правка] На какой скорости порта сейчас читаем.</summary>
    public int CurrentBaud => port.BaudRate;

    void Loop()
    {
        int bi = 0;
        var tryFrom = DateTime.Now;
        while (!stop)
        {
            // [ИЗМЕНЕНО 07.12.2026, четвёртая правка] нет данных на этой скорости — следующая
            if ((DateTime.Now - (LastAt > tryFrom ? LastAt : tryFrom)).TotalMilliseconds > BaudTryMs)
            {
                bi = (bi + 1) % Bauds.Length;
                try { port.BaudRate = Bauds[bi]; port.DiscardInBuffer(); } catch { }
                tryFrom = DateTime.Now;
            }
            string line;
            try { line = port.ReadLine(); }
            catch (TimeoutException) { continue; }
            catch (Exception ex)
            {
                if (!stop) ui.Post(_ => Failed?.Invoke(ex.Message), null);
                return;
            }
            if (Parse(line.Trim()) is { } d)
            {
                LastAt = DateTime.Now;
                ui.Post(_ => { if (!stop) Reading?.Invoke(d); }, null);
            }
        }
    }

    public void Dispose()
    {
        stop = true;
        try { port.Close(); } catch { }
        port.Dispose();
    }
}
