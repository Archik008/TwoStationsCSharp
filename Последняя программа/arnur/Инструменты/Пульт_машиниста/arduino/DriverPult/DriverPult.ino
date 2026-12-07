// =====================================================================
//  ПУЛЬТ МАШИНИСТА — прошивка Arduino для программы «Машинист»
//  [ДОБАВЛЕНО 03.12.2026] версия 1 — две ручки-потенциометра и пять кнопок.
//  [ИЗМЕНЕНО 07.12.2026] версия 2 — под собранный пульт (по рабочему тестовому скетчу Uno_Encoders_Buttons_TEST):
//  два энкодера и три кнопки. Было: потенциометры на A0 / A1, кнопки на D9…D13.
//
//  Плата: Arduino Uno. Порт: 9600 бод. Раз в 200 мс плата шлёт строку (её разбирает Исходники\Машинист\Pult.cs):
//
//    ENC_REV: 1 | ENC_SPD: -3 | Buttons: B1[A1]=0 B2[A2]=0 B3[A0]=1
//
//    ENC_REV, ENC_SPD — сколько щелчков от включения платы насчитал энкодер (вправо — плюс, влево — минус).
//    Программа смотрит, на сколько число изменилось с прошлой строки, поэтому щелчки не теряются, даже если
//    строка пропала.
//
//  Что делает «Машинист» (версия 1.12):
//    • энкодер «Реверс» — реверсор: щелчок вправо — «Вперёд», влево — к «0» (стоп), ещё влево — «Назад»;
//      кнопки «Назад / Стоп / Вперёд» в окне тоже работают, положение реверсора подсвечено рамкой;
//    • энкодер «Скорость» — щелчок = ±5 км/ч (0…80 у маневрового CKD6E, 0…120 у поездного ТЭ33А), ползунок в окне
//      повторяет; подвинули ползунок мышью — энкодер продолжит от нового значения;
//    • кнопки: BTN1 — «Прицепить», BTN2 — «Отцепить последний вагон», BTN3 — звук поезда (что на какой кнопке —
//      файл «пульт.txt»).
//
//  Подключение (как в тестовом скетче):
//    • энкодер «Реверс»:   CLK — D10, DT — D11, «+» — 5V, GND — GND;
//    • энкодер «Скорость»: CLK — D12, DT — D13, «+» — 5V, GND — GND;
//    • кнопки — между пином и GND: BTN1 — A1, BTN2 — A2, BTN3 — A0 (подтяжка в плате, резисторы не нужны).
//
//  [ИЗМЕНЕНО 07.12.2026, вторая правка] Нажатие и отпускание кнопки — строка СРАЗУ (не ждать 200 мс): звук поезда
//  по BTN3 начинается без задержки и стихает, как только кнопку отпустили.
//  Энкодеры читаются по прерыванию смены уровня (PCINT0: D8…D13), поэтому щелчки не теряются, пока плата шлёт
//  строку. Если энкодер считает не в ту сторону — поставьте REV_INVERT / SPD_INVERT = true. Если щелчок
//  засчитывается через раз (у энкодеров с двумя состояниями на щелчок) — ENC_HALF = true.
// =====================================================================

const uint8_t REV_CLK = 10;   // PB2
const uint8_t REV_DT  = 11;   // PB3
const uint8_t SPD_CLK = 12;   // PB4
const uint8_t SPD_DT  = 13;   // PB5

const bool REV_INVERT = false;   // реверс считает наоборот — true
const bool SPD_INVERT = false;   // скорость считает наоборот — true
const bool ENC_HALF   = false;   // щелчок засчитывается через раз — true

const uint8_t BTN_COUNT = 3;
const uint8_t BTN_PINS[BTN_COUNT] = {A1, A2, A0};             // BTN1, BTN2, BTN3
const char *const BTN_NAMES[BTN_COUNT] = {"A1", "A2", "A0"};   // для строки: B1[A1]=…

const unsigned long REPORT_MS = 200;      // строка — раз в 200 мс (программа считает пульт «замолчавшим» через 3 с)
const unsigned long BTN_DEBOUNCE_MS = 40; // как в тестовом скетче

// ---------------- энкодеры (прерывание) ----------------
struct Enc
{
  uint8_t clkBit, dtBit;   // биты порта B
  uint8_t prev;            // прошлое состояние (CLK, DT)
  int8_t acc;              // шаги внутри щелчка
  volatile long clicks;    // щелчков от включения
  bool invert;
};

Enc encRev = { 2, 3, 0, 0, 0, REV_INVERT };
Enc encSpd = { 4, 5, 0, 0, 0, SPD_INVERT };

// та же таблица, что в тестовом скетче: шаг квадратуры по (прошлое, сейчас)
const int8_t QDEC[16] = { 0, -1, 1, 0,  1, 0, 0, -1,  -1, 0, 0, 1,  0, 1, -1, 0 };

inline void stepEnc(Enc &e, uint8_t pinb)
{
  uint8_t cur = (((pinb >> e.clkBit) & 1) << 1) | ((pinb >> e.dtBit) & 1);
  if (cur == e.prev) return;
  e.acc += QDEC[(e.prev << 2) | cur];
  e.prev = cur;
  // щелчок засчитываем в положении покоя (оба вывода HIGH; при ENC_HALF — и оба LOW), если набралось ≥ 2 шагов
  // в одну сторону: дребезг туда-сюда щелчка не даёт
  if (cur == 0b11 || (ENC_HALF && cur == 0b00))
  {
    if (e.acc >= 2) e.clicks += e.invert ? -1 : 1;
    else if (e.acc <= -2) e.clicks += e.invert ? 1 : -1;
    e.acc = 0;
  }
}

ISR(PCINT0_vect)
{
  uint8_t pinb = PINB;
  stepEnc(encRev, pinb);
  stepEnc(encSpd, pinb);
}

long readClicks(Enc &e)
{
  noInterrupts();
  long v = e.clicks;
  interrupts();
  return v;
}

// ---------------- кнопки ----------------
bool stable[BTN_COUNT];      // принятое состояние: true — нажата
bool lastRaw[BTN_COUNT];
bool latched[BTN_COUNT];     // нажатие с прошлой строки (короткое нажатие не теряется)
unsigned long lastChange[BTN_COUNT];
bool sendNow = false;        // [ИЗМЕНЕНО 07.12.2026, вторая правка] кнопку нажали / отпустили — строка сразу

void pollButtons()
{
  unsigned long now = millis();
  for (uint8_t i = 0; i < BTN_COUNT; i++)
  {
    bool raw = digitalRead(BTN_PINS[i]) == LOW;   // INPUT_PULLUP: нажата — LOW
    if (raw != lastRaw[i]) { lastRaw[i] = raw; lastChange[i] = now; }
    if (now - lastChange[i] < BTN_DEBOUNCE_MS || raw == stable[i]) continue;
    stable[i] = raw;
    if (raw) latched[i] = true;
    sendNow = true;
  }
}

// ---------------- строка ----------------
unsigned long lastReport = 0;

void report()
{
  Serial.print(F("ENC_REV: "));
  Serial.print(readClicks(encRev));
  Serial.print(F(" | ENC_SPD: "));
  Serial.print(readClicks(encSpd));
  Serial.print(F(" | Buttons:"));
  for (uint8_t i = 0; i < BTN_COUNT; i++)
  {
    Serial.print(F(" B"));
    Serial.print(i + 1);
    Serial.print('[');
    Serial.print(BTN_NAMES[i]);
    Serial.print(F("]="));
    Serial.print(stable[i] || latched[i] ? 1 : 0);
    latched[i] = false;
  }
  Serial.print('\n');
}

void setup()
{
  pinMode(REV_CLK, INPUT_PULLUP);
  pinMode(REV_DT, INPUT_PULLUP);
  pinMode(SPD_CLK, INPUT_PULLUP);
  pinMode(SPD_DT, INPUT_PULLUP);
  for (uint8_t i = 0; i < BTN_COUNT; i++)
  {
    pinMode(BTN_PINS[i], INPUT_PULLUP);
    stable[i] = lastRaw[i] = digitalRead(BTN_PINS[i]) == LOW;
    latched[i] = false;
    lastChange[i] = 0;
  }
  uint8_t pinb = PINB;
  encRev.prev = (((pinb >> encRev.clkBit) & 1) << 1) | ((pinb >> encRev.dtBit) & 1);
  encSpd.prev = (((pinb >> encSpd.clkBit) & 1) << 1) | ((pinb >> encSpd.dtBit) & 1);
  // прерывание по смене уровня на D10…D13 (PCINT2…PCINT5)
  PCMSK0 |= _BV(PCINT2) | _BV(PCINT3) | _BV(PCINT4) | _BV(PCINT5);
  PCIFR = _BV(PCIF0);
  PCICR |= _BV(PCIE0);

  Serial.begin(9600);
  // приветствие: программа его пропускает, в мониторе порта видно, что прошивка та
  Serial.print(F("DriverPult v2: REV CLK=D10 DT=D11 | SPD CLK=D12 DT=D13 | BTN1=A1 BTN2=A2 BTN3=A0 | 9600\n"));
}

void loop()
{
  pollButtons();
  unsigned long now = millis();
  if (sendNow || now - lastReport >= REPORT_MS)
  {
    lastReport = now;
    sendNow = false;
    report();
  }
}
