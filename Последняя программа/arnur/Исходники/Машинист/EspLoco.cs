using System.Net;
using System.Net.Sockets;
using System.Text;

namespace DriverApp;

// =====================================================================
//  НАСТОЯЩИЙ ЛОКОМОТИВ НА МАКЕТЕ — ESP8266 по Wi-Fi  [ДОБАВЛЕНО 24.12.2026]
//  Скетч — Инструменты\Локомотив_ESP\arduino\LocoEsp\LocoEsp.ino, как подключить — Инструменты\Локомотив_ESP\ЧИТАЙ_МЕНЯ.txt.
//  ПК и ESP — в сети одного роутера, интернет не нужен. UDP, порт 4210, строка раз в 0,1 с:
//    ПК → ESP:  «D <−1|0|1> <0…100> <0|1> <0|1>» — направление, скорость в % от предела, передние фары, задние фары
//    ESP → ПК:  «OK <уровень сигнала, дБм>»; «BUSY …» — локомотив сейчас ведёт другой ПК
//  В каждой строке — всё состояние целиком: потерянная строка ничего не ломает, следующая придёт через 0,1 с.
//  Строки шлёт таймер окна (DriverPanel.TickEsp), а не отдельный поток: программа зависла или закрылась — строк нет,
//  и ESP через 0,5 с сам останавливает локомотив.
// =====================================================================

public sealed class EspLoco : IDisposable
{
    public const int Port = 4210;
    const int LostMs = 1500;   // столько нет ответа — «не отвечает»

    readonly Socket socket;
    readonly byte[] buf = new byte[128];
    long replyAt = -1;

    /// <summary>ESP отвечает.</summary>
    public bool Online => replyAt >= 0 && Environment.TickCount64 - replyAt < LostMs;
    /// <summary>Локомотив ведёт другой ПК.</summary>
    public bool Busy { get; private set; }
    /// <summary>Уровень Wi-Fi у локомотива, дБм (−50 — хорошо, −80 — плохо).</summary>
    public int Rssi { get; private set; }
    /// <summary>Ошибка сети этого ПК (пусто — нет).</summary>
    public string Error { get; private set; } = "";

    public EspLoco(IPAddress ip, int port = Port)
    {
        socket = new Socket(ip.AddressFamily, SocketType.Dgram, ProtocolType.Udp) { Blocking = false };
        // иначе ответ «порт закрыт» от включённого, но не прошитого устройства роняет следующий приём (WSAECONNRESET)
        try { socket.IOControl(unchecked((int)0x9800000C), new byte[] { 0 }, null); } catch { }
        socket.Connect(ip, port);   // принимаем только от этого адреса
    }

    /// <summary>Адрес из окна: только IPv4 целиком («192.168.0.50»); null — не адрес.</summary>
    public static IPAddress ParseIp(string text) =>
        text != null && text.Trim() is var t && t.Count(c => c == '.') == 3 && IPAddress.TryParse(t, out var ip) &&
        ip.AddressFamily == AddressFamily.InterNetwork ? ip : null;

    public static string Line(int dir, int percent, bool front, bool back) =>
        $"D {Math.Sign(dir)} {(dir == 0 ? 0 : Math.Clamp(percent, 0, 100))} {(front ? 1 : 0)} {(back ? 1 : 0)}";

    public void Send(int dir, int percent, bool front, bool back)
    {
        Read();
        try
        {
            socket.Send(Encoding.ASCII.GetBytes(Line(dir, percent, front, back)));
            Error = "";
        }
        catch (SocketException ex) { Error = ex.Message; }
    }

    void Read()
    {
        try
        {
            while (socket.Available > 0)
            {
                var p = Encoding.ASCII.GetString(buf, 0, socket.Receive(buf)).Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (p.Length == 0 || p[0] is not ("OK" or "BUSY")) continue;
                replyAt = Environment.TickCount64;
                Busy = p[0] == "BUSY";
                if (p.Length > 1 && int.TryParse(p[1], out var r)) Rssi = r;
            }
        }
        catch (SocketException) { }   // нет ответа — видно по Online
    }

    public void Dispose()
    {
        // сразу «стоп» (потерялись все три — ESP остановит сам через 0,5 с)
        for (int i = 0; i < 3; i++) Send(0, 0, false, false);
        socket.Dispose();
    }
}
