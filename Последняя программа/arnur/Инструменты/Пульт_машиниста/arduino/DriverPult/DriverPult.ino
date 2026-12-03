// =====================================================================
//  ПУЛЬТ МАШИНИСТА — прошивка Arduino для программы «Машинист»  [ДОБАВЛЕНО 03.12.2026]
//
//  Плата: Arduino Uno / Nano (ATmega328P). Порт: 9600 бод.
//  Раз в 200 мс плата шлёт одну строку (её разбирает Исходники\Машинист\Pult.cs):
//
//    POT1(A0): 512 (50%) | POT2(A1): 0 (0%) | Buttons: B1[p10]=0 B2[p11]=1 B3[p12]=0 B4[p13]=0 B5[p9]=0
//
//  Что делает «Машинист» (версия 1.10):
//    • POT1 (A0) — ручка скорости: 0…1023 → 0…предел локомотива (80 или 120 км/ч); ползунок в окне повторяет её.
//      Вторую ручку (POT2, A1) можно сделать ручкой скорости строкой «pot=2» в файле «пульт.txt».
//    • Направление («Назад / Стоп / Вперёд») — кнопками в окне программы, не на пульте.
//    • Кнопки B1…B5 — действия машиниста, что на какой — файл «пульт.txt» (по умолчанию: B1 — «Прицепить»,
//      B2 — «Отцепить последний вагон», B3 и B4 — ничего, B5 — «Взять / Отпустить»).
//
//  Подключение:
//    • Потенциометры 10 кОм: крайние выводы — на 5V и GND, средний — на A0 (POT1) и A1 (POT2).
//      Второй потенциометр не обязателен (ручка скорости по умолчанию — POT1). Если его нет, A1 лучше соединить
//      с GND: свободный вход «плавает», POT2 в строке будет скакать (программе это не мешает, но так понятнее).
//    • Кнопки — между пином и GND (подтяжка внутренняя, INPUT_PULLUP): B1 — D10, B2 — D11, B3 — D12, B4 — D13, B5 — D9.
//      Нажата — в строке «=1», отпущена — «=0».
//      D13 на Nano / старых Uno — со светодиодом на плате: внутренняя подтяжка его не пересиливает, и B4 читается
//      как «нажата» всегда. Тогда — внешний резистор 10 кОм с D13 на 5V или кнопку на другой пин (BTN_PINS ниже).
//
//  Короткое нажатие (меньше 200 мс между строками) не теряется: кнопки опрашиваются каждые 5 мс с подавлением
//  дребезга, и нажатие держится в строке до ближайшей отправки.
// =====================================================================

const uint8_t POT1_PIN = A0;
const uint8_t POT2_PIN = A1;

const uint8_t BTN_COUNT = 5;
const uint8_t BTN_PINS[BTN_COUNT] = {10, 11, 12, 13, 9};   // B1, B2, B3, B4, B5

const unsigned long REPORT_MS = 200;   // как часто слать строку (программа считает пульт «замолчавшим» через 3 с)
const unsigned long SCAN_MS = 5;       // опрос кнопок
const uint8_t DEBOUNCE_SCANS = 4;      // столько опросов подряд (≈20 мс) — и состояние кнопки принято

bool stable[BTN_COUNT];      // принятое состояние: true — нажата
bool latched[BTN_COUNT];     // нажатие с прошлой отправки (короткое нажатие не теряется)
uint8_t sameCount[BTN_COUNT];
bool lastRaw[BTN_COUNT];

unsigned long lastScan = 0, lastReport = 0;

/// Ручка: среднее из 8 замеров — показание не дрожит.
int readPot(uint8_t pin)
{
  long sum = 0;
  for (uint8_t i = 0; i < 8; i++) sum += analogRead(pin);
  return (int)(sum / 8);
}

void scanButtons()
{
  for (uint8_t i = 0; i < BTN_COUNT; i++)
  {
    bool raw = digitalRead(BTN_PINS[i]) == LOW;   // INPUT_PULLUP: нажата — LOW
    if (raw == lastRaw[i])
    {
      if (sameCount[i] < DEBOUNCE_SCANS) sameCount[i]++;
    }
    else
    {
      sameCount[i] = 0;
      lastRaw[i] = raw;
    }
    if (sameCount[i] >= DEBOUNCE_SCANS && stable[i] != raw)
    {
      stable[i] = raw;
      if (raw) latched[i] = true;
    }
  }
}

void printPot(const char *name, int value)
{
  Serial.print(name);
  Serial.print(value);
  Serial.print(F(" ("));
  Serial.print((long)value * 100 / 1023);
  Serial.print(F("%)"));
}

void report()
{
  printPot("POT1(A0): ", readPot(POT1_PIN));
  Serial.print(F(" | "));
  printPot("POT2(A1): ", readPot(POT2_PIN));
  Serial.print(F(" | Buttons:"));
  for (uint8_t i = 0; i < BTN_COUNT; i++)
  {
    Serial.print(F(" B"));
    Serial.print(i + 1);
    Serial.print(F("[p"));
    Serial.print(BTN_PINS[i]);
    Serial.print(F("]="));
    Serial.print(stable[i] || latched[i] ? 1 : 0);
    latched[i] = false;
  }
  Serial.print('\n');
}

void setup()
{
  Serial.begin(9600);
  pinMode(POT1_PIN, INPUT);
  pinMode(POT2_PIN, INPUT);
  for (uint8_t i = 0; i < BTN_COUNT; i++)
  {
    pinMode(BTN_PINS[i], INPUT_PULLUP);
    stable[i] = latched[i] = lastRaw[i] = false;
    sameCount[i] = 0;
  }
  // приветствие: программа его пропускает (в строке нет POT1), в мониторе порта видно, что прошивка та
  Serial.print(F("DriverPult v1: POT1=A0 POT2=A1 B1..B5=D10,D11,D12,D13,D9, 9600\n"));
}

void loop()
{
  unsigned long now = millis();
  if (now - lastScan >= SCAN_MS)
  {
    lastScan = now;
    scanButtons();
  }
  if (now - lastReport >= REPORT_MS)
  {
    lastReport = now;
    report();
  }
}
