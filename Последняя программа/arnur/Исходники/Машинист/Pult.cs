using System.IO.Ports;
using System.Text.RegularExpressions;

namespace DriverApp;

// =====================================================================
//  ПУЛЬТ МАШИНИСТА НА ARDUINO  [ДОБАВЛЕНО 02.12.2026]
//  Плата раз в 200 мс шлёт по COM-порту (9600 бод) строку:
//    POT1(A0): 512 (50%) | POT2(A1): 0 (0%) | Buttons: B1[p10]=0 B2[p11]=1 B3[p12]=0 B4[p13]=0 B5[p9]=0
//  POT1 — ручка контроллера: 0…1023 делится на 5 диапазонов (по совету преподавателя):
//    1 (0–204) — назад, 2 (205–409) — без изменений, 3 (410–614) — стоп, 4 (615–819) — без изменений, 5 (820–1023) — вперёд.
//    Диапазоны 2 и 4 — «зазор»: команда не меняется, чтобы ручка на границе не дёргала поезд.
//  POT2 — пока не используется (показывается в панели).
//  Кнопки B1…B5 — действия машиниста (что на какой кнопке — файл «пульт.txt», см. DriverPanel).
//  Порт читается в отдельном потоке; строки приходят в окно событием Reading (в потоке окна).
// =====================================================================

public sealed class Pult : IDisposable
{
    public const int Baud = 9600;
    public record Data(int Pot1, int Pot2, bool[] Buttons);

    static readonly Regex rxPot1 = new(@"POT1\s*\(A0\)\s*:\s*(\d+)", RegexOptions.Compiled);
    static readonly Regex rxPot2 = new(@"POT2\s*\(A1\)\s*:\s*(\d+)", RegexOptions.Compiled);
    static readonly Regex rxBtn = new(@"B(\d+)\s*\[p\d+\]\s*=\s*([01])", RegexOptions.Compiled);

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
        port = new SerialPort(portName, Baud) { NewLine = "\n", ReadTimeout = 1000, DtrEnable = true };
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
        if (!m1.Success) return null;
        var m2 = rxPot2.Match(line);
        var btn = new bool[5];
        foreach (Match b in rxBtn.Matches(line))
        {
            int i = int.Parse(b.Groups[1].Value) - 1;
            if (i >= 0 && i < btn.Length) btn[i] = b.Groups[2].Value == "1";
        }
        return new Data(int.Parse(m1.Groups[1].Value), m2.Success ? int.Parse(m2.Groups[1].Value) : 0, btn);
    }

    void Loop()
    {
        while (!stop)
        {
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
