// =====================================================================
//  ЛОКОМОТИВ НА МАКЕТЕ — прошивка ESP8266 для программы «Машинист»  [ДОБАВЛЕНО 24.12.2026] версия 1
//
//  Плата в локомотиве подключается к Wi-Fi роутера (TP-Link, 2,4 ГГц, интернет не нужен) и слушает UDP, порт 4210.
//  «Машинист» 10 раз в секунду шлёт строку (Исходники\Машинист\EspLoco.cs):
//      D <направление −1|0|1> <скорость 0…100 %> <передние фары 0|1> <задние фары 0|1>
//      например  D 1 60 1 0  — вперёд, 60 %, передние фары
//  Плата отвечает  «OK <уровень Wi-Fi, дБм>»  или  «BUSY <уровень>», если локомотив уже ведёт другой ПК.
//
//  Нет строк дольше LOST_MS (Wi-Fi пропал, программу закрыли) — локомотив сам плавно останавливается.
//
//  Плата: ESP8266 (NodeMCU / Wemos D1 mini). Монитор порта — 115200: там IP и MAC.
//  Моторы — через драйвер (два входа: вперёд и назад), не прямо с пинов платы.
// =====================================================================

#include <ESP8266WiFi.h>
#include <WiFiUdp.h>

// ---------- ВПИСАТЬ СВОЁ ----------
const char* WIFI_NAME = "ИМЯ_СЕТИ";
const char* WIFI_PASS = "ПАРОЛЬ";

// Пины — как в вашем скетче с кнопками в браузере («Паровоз»). В локомотиве от пульта ESP-NOW моторы на 12 (D6) и 13 (D7)
const int MOTOR_FORWARD = 5;    // D1
const int MOTOR_BACK    = 4;    // D2
const int FRONT_LIGHTS  = 13;   // D7
const int BACK_LIGHTS   = 2;    // D4

const int MIN_PWM = 60;                  // 0…255: с какого значения мотор трогается. Гудит, но стоит — больше; рвёт с места — меньше
// ----------------------------------

const uint16_t UDP_PORT = 4210;
const unsigned long LOST_MS  = 500;      // нет команд дольше — стоп
const unsigned long OWNER_MS = 2000;     // ведущий ПК молчит дольше — локомотив может взять другой
const unsigned long RAMP_MS  = 20;       // плавность: не больше RAMP_STEP за RAMP_MS (0 → 255 за ~1 с), реверс — через ноль
const int RAMP_STEP = 5;

WiFiUDP udp;
int target = 0, current = 0;             // −255…255: знак — направление
unsigned long lastCmd = 0, lastRamp = 0;
IPAddress ownerIp;
uint16_t ownerPort = 0;
bool hasOwner = false;

void setMotor(int v) {
  if (v > 0)      { analogWrite(MOTOR_BACK, 0);    analogWrite(MOTOR_FORWARD, v); }
  else if (v < 0) { analogWrite(MOTOR_FORWARD, 0); analogWrite(MOTOR_BACK, -v); }
  else            { analogWrite(MOTOR_FORWARD, 0); analogWrite(MOTOR_BACK, 0); }
}

void answer(const char* word) {
  udp.beginPacket(udp.remoteIP(), udp.remotePort());
  udp.print(word);
  udp.print(" ");
  udp.print(WiFi.RSSI());
  udp.endPacket();
}

void readCommand() {
  if (udp.parsePacket() <= 0) return;
  char buf[48];
  int n = udp.read(buf, sizeof(buf) - 1);
  if (n <= 0) return;
  buf[n] = 0;

  int dir, spd, front, back;
  if (sscanf(buf, "D %d %d %d %d", &dir, &spd, &front, &back) != 4) return;

  bool same = hasOwner && udp.remoteIP() == ownerIp && udp.remotePort() == ownerPort;
  if (hasOwner && !same && millis() - lastCmd < OWNER_MS) { answer("BUSY"); return; }
  ownerIp = udp.remoteIP();
  ownerPort = udp.remotePort();
  hasOwner = true;
  lastCmd = millis();

  spd = constrain(spd, 0, 100);
  int pwm = spd == 0 ? 0 : map(spd, 1, 100, MIN_PWM, 255);
  target = dir > 0 ? pwm : dir < 0 ? -pwm : 0;
  digitalWrite(FRONT_LIGHTS, front ? HIGH : LOW);
  digitalWrite(BACK_LIGHTS, back ? HIGH : LOW);
  answer("OK");
}

void setup() {
  pinMode(MOTOR_FORWARD, OUTPUT);
  pinMode(MOTOR_BACK, OUTPUT);
  pinMode(FRONT_LIGHTS, OUTPUT);
  pinMode(BACK_LIGHTS, OUTPUT);
  digitalWrite(FRONT_LIGHTS, LOW);
  digitalWrite(BACK_LIGHTS, LOW);
  analogWriteRange(255);                 // в старых версиях платы ESP8266 предел был 1023
  setMotor(0);

  Serial.begin(115200);
  Serial.println();
  Serial.println("LocoEsp v1");
  WiFi.mode(WIFI_STA);
  WiFi.setSleepMode(WIFI_NONE_SLEEP);    // без задержек
  WiFi.setAutoReconnect(true);
  WiFi.begin(WIFI_NAME, WIFI_PASS);
  udp.begin(UDP_PORT);
}

void loop() {
  readCommand();

  if (millis() - lastCmd > LOST_MS) target = 0;

  if (millis() - lastRamp >= RAMP_MS) {
    lastRamp = millis();
    if (current < target)      current = min(current + RAMP_STEP, target);
    else if (current > target) current = max(current - RAMP_STEP, target);
    setMotor(current);
  }

  // адрес — в монитор порта при каждом подключении к Wi-Fi
  static bool wasOn = false;
  bool on = WiFi.status() == WL_CONNECTED;
  if (on && !wasOn) {
    Serial.print("Wi-Fi OK, IP: ");
    Serial.print(WiFi.localIP());
    Serial.print("  MAC: ");
    Serial.println(WiFi.macAddress());
  }
  if (!on && wasOn) Serial.println("Wi-Fi LOST");
  wasOn = on;
}
