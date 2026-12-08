// =====================================================================
//  ПУЛЬТ МАШИНИСТА — прошивка Arduino для программы «Машинист»
//  [ДОБАВЛЕНО 03.12.2026] версия 1 — две ручки-потенциометра и пять кнопок.
//  [ИЗМЕНЕНО 07.12.2026] версия 2 — под собранный пульт (по рабочему тестовому скетчу Uno_Encoders_Buttons_TEST):
//  два энкодера и три кнопки. Было: потенциометры на A0 / A1, кнопки на D9…D13.
//  [ИЗМЕНЕНО 07.12.2026, третья правка] версия 3 — по проверке на пульте:
//    • оба энкодера считали наоборот (рычаг назад — ехал вперёд) — направления развёрнуты (REV_INVERT, SPD_INVERT);
//    • за один щелчок выходило 2 (у этих энкодеров на щелчок — два цикла сигнала) — делится на 2 (ENC_DIV);
//    • «Реверс» — рычаг с упорами: ENC_REV теперь ПОЛОЖЕНИЕ рычага: −1 назад, 0 нейтраль, 1 вперёд (было — щелчки
//      от включения, и на нейтрали набегало −3 или 1). Положение меняется по ДВИЖЕНИЮ рычага: сдвинули и
//      остановились (REV_SETTLE_MS) — на одно положение в ту сторону (рывок через нейтраль — на два); щелчок,
//      посчитанный как 1 или 3 шага вместо 2, — всё равно одно положение; дальше упора положение не уходит.
//      Поэтому ошибка в шаг счётчика не накапливается.
//  [ИЗМЕНЕНО 08.12.2026] версия 4 — по проверке на пульте:
//    • «Реверс» показывал наоборот — REV_INVERT = false (было true); направление «Скорости» — как выставили на
//      пульте (SPD_INVERT = false);
//    • «Скорость» — тоже РЫЧАГ с упором в нуле: ENC_SPD не уходит ниже 0 (SPD_MIN), довели до упора — снова 0
//      (было: на нуле показывал −2). «Машинист» ставит скорость по положению рычага: деление — 5 км/ч;
//    • плата перезагружается, когда программа открывает порт: счёт начинается с того места, где рычаги стоят в
//      этот момент. Поэтому 0,3 с после включения счёт не идёт и обнуляется (дребезг при включении — не в счёт);
//    • в конце строки — «сырые» счётчики: raw REV=… SPD=… (для настройки; программа их не читает).
//  [ИЗМЕНЕНО 08.12.2026, вторая правка] версия 5 — рычаг «Скорость» (позиции контроллера) 0…5: ENC_SPD в пределах 0…SPD_MAX (дальше упоров не
//  уходит — у любого упора счёт сходится сам), raw SPD — тоже от нейтрали (было: от места при перезагрузке, в
//  нейтрали −6); в строке SPD_MAX — сколько позиций (программа делит предел скорости на них).
//
//  Плата: Arduino Uno. Порт: 115200 бод ([ИЗМЕНЕНО 07.12.2026, третья правка] было 9600; «Машинист» подбирает сам). Раз в 200 мс плата шлёт строку (её разбирает Исходники\Машинист\Pult.cs):
//
//    ENC_REV: 0 | ENC_SPD: -3 | Buttons: B1[A1]=0 B2[A2]=0 B3[A0]=1
//
//    ENC_REV — положение рычага «Реверс»: −1 назад, 0 нейтраль, 1 вперёд (версия 3; было — щелчки).
//    ENC_SPD — сколько щелчков от включения платы насчитал энкодер «Скорость» (вперёд — плюс, назад — минус).
//    Программа смотрит, на сколько число изменилось с прошлой строки, поэтому щелчки не теряются, даже если
//    строка пропала.
//    Плату включать с рычагом «Реверс» в НЕЙТРАЛИ (с неё начинается положение 0); сбилось (включили не в нейтрали) —
//    довести рычаг до упора: дальше упора положение не уходит, и всё сходится.
//
//  Что делает «Машинист» (версия 1.12):
//    • рычаг «Реверс» — реверсор: вперёд — «Вперёд», нейтраль — «0» (стоп), назад — «Назад»;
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

// [ИЗМЕНЕНО 07.12.2026, третья правка] на пульте оба считали наоборот — развёрнуты (было false / false)
// [ИЗМЕНЕНО 08.12.2026] «Реверс» снова показывал наоборот — false; «Скорость» — false (выставлено на пульте)
const bool REV_INVERT = false;   // реверс считает наоборот — поменять true / false
const bool SPD_INVERT = false;   // скорость считает наоборот — поменять true / false
const bool ENC_HALF   = false;   // щелчок засчитывается через раз — true
// [ДОБАВЛЕНО 07.12.2026, третья правка] за один щелчок счётчик менялся на 2 — делим (1 — не делить)
const uint8_t ENC_DIV = 2;
// [ДОБАВЛЕНО 07.12.2026, третья правка] рычаг «Реверс»: шагов счётчика на одно положение (нейтраль → упор) — по
// проверке на пульте 2; движение считается законченным, когда счёт не меняется REV_SETTLE_MS
const int8_t REV_STEPS = 2;
const unsigned long REV_SETTLE_MS = 120;
// [ИЗМЕНЕНО 08.12.2026] рычаг «Скорость»: ниже нуля не уходит (упор в нуле); после включения 0,3 с счёт не идёт и обнуляется
const long SPD_MIN = 0;
const long SPD_MAX = 5;   // [ИЗМЕНЕНО 08.12.2026, вторая правка] позиций рычага «Скорость» вперёд от нейтрали (0 — нейтраль)
const unsigned long BOOT_SETTLE_MS = 300;

const uint8_t BTN_COUNT = 3;
const uint8_t BTN_PINS[BTN_COUNT] = {A1, A2, A0};             // BTN1, BTN2, BTN3
const char *const BTN_NAMES[BTN_COUNT] = {"A1", "A2", "A0"};   // для строки: B1[A1]=…

const unsigned long REPORT_MS = 200;      // строка — раз в 200 мс (программа считает пульт «замолчавшим» через 3 с)
const unsigned long BTN_DEBOUNCE_MS = 40; // как в тестовом скетче
// [ИЗМЕНЕНО 07.12.2026, третья правка] 115200 бод (было 9600): строка идёт ~5 мс вместо ~60 — кнопка без задержки.
// «Машинист» скорость порта подбирает сам (115200, потом 9600)
const unsigned long BAUD = 115200;

// ---------------- энкодеры (прерывание) ----------------
struct Enc
{
  uint8_t clkBit, dtBit;   // биты порта B
  uint8_t prev;            // прошлое состояние (CLK, DT)
  int8_t acc;              // шаги внутри шага счётчика
  volatile long clicks;    // «Скорость»: щелчков от включения (после деления на ENC_DIV); «Реверс»: шаги счётчика
  bool invert;
  int8_t sub;              // [ДОБАВЛЕНО 07.12.2026, третья правка] шаги внутри щелчка (деление)
  uint8_t div;             // [ДОБАВЛЕНО 07.12.2026, третья правка] делитель: «Скорость» — ENC_DIV, «Реверс» — 1
  bool floorZero;          // [ИЗМЕНЕНО 08.12.2026] ниже SPD_MIN не уходит (рычаг «Скорость» с упором в нуле)
  volatile long raw;       // [ИЗМЕНЕНО 08.12.2026] сырой счёт (до деления и упора) — для настройки
};

Enc encRev = { 2, 3, 0, 0, 0, REV_INVERT, 0, 1, false, 0 };
Enc encSpd = { 4, 5, 0, 0, 0, SPD_INVERT, 0, ENC_DIV, true, 0 };

// та же таблица, что в тестовом скетче: шаг квадратуры по (прошлое, сейчас)
const int8_t QDEC[16] = { 0, -1, 1, 0,  1, 0, 0, -1,  -1, 0, 0, 1,  0, 1, -1, 0 };

// [ДОБАВЛЕНО 07.12.2026, третья правка] шаг счётчика: направление (invert) и деление (div)
inline void count(Enc &e, int8_t d)
{
  if (e.invert) d = -d;
  e.raw += d;
  e.sub += d;
  if (e.sub >= (int8_t)e.div)
  {
    e.sub = 0;
    if (!e.floorZero || e.clicks < SPD_MAX) e.clicks++;   // [ИЗМЕНЕНО 08.12.2026, вторая правка] упор в конце: дальше не идёт
  }
  else if (e.sub <= -(int8_t)e.div)
  {
    e.sub = 0;
    if (!e.floorZero || e.clicks > SPD_MIN) e.clicks--;   // [ИЗМЕНЕНО 08.12.2026] упор в нуле: дальше счёт не идёт
  }
  if (e.floorZero)
  {
    if (e.clicks <= SPD_MIN && e.sub < 0) e.sub = 0;   // у упора и полщелчка за него — не в счёт
    if (e.clicks >= SPD_MAX && e.sub > 0) e.sub = 0;
    e.raw = e.clicks * e.div + e.sub;                   // [ИЗМЕНЕНО 08.12.2026, вторая правка] сырой счёт — от нейтрали (было: от перезагрузки)
  }
}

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
    if (e.acc >= 2) count(e, 1);
    else if (e.acc <= -2) count(e, -1);
    e.acc = 0;
  }
}

ISR(PCINT0_vect)
{
  uint8_t pinb = PINB;
  stepEnc(encRev, pinb);
  stepEnc(encSpd, pinb);
}

// [ДОБАВЛЕНО 07.12.2026, третья правка] положение рычага «Реверс» по его движениям (см. начало файла)
int revPos = 0;                    // −1 назад, 0 нейтраль, 1 вперёд
long revRef = 0, revLast = 0;      // счёт в конце прошлого движения; последний увиденный счёт
unsigned long revMovedAt = 0;      // когда счёт менялся последний раз
bool sendNow = false;              // [ИЗМЕНЕНО 07.12.2026, вторая правка] кнопку нажали / отпустили (и рычаг встал) — строка сразу

long readClicks(Enc &e);

void trackReverser()
{
  unsigned long now = millis();
  long v = readClicks(encRev);
  if (v != revLast) { revLast = v; revMovedAt = now; return; }
  if (v == revRef || now - revMovedAt < REV_SETTLE_MS) return;
  long net = v - revRef;   // на сколько шагов сдвинули за движение
  long a = net > 0 ? net : -net;
  // до полутора положений (1…3 шага при REV_STEPS = 2) — одно положение, больше — два (рывок от упора до упора)
  long steps = a <= REV_STEPS + REV_STEPS / 2 ? 1 : 2;
  if (net < 0) steps = -steps;
  long p = revPos + steps;
  revPos = p > 1 ? 1 : p < -1 ? -1 : (int)p;   // дальше упора не уходит
  revRef = v;
  sendNow = true;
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

void pollButtons()
{
  unsigned long now = millis();
  for (uint8_t i = 0; i < BTN_COUNT; i++)
  {
    bool raw = digitalRead(BTN_PINS[i]) == LOW;   // INPUT_PULLUP: нажата — LOW
    // [ИЗМЕНЕНО 07.12.2026, третья правка] смена принимается СРАЗУ по первому фронту, а следующие BTN_DEBOUNCE_MS
    // изменения не принимаются (дребезг). Было: ждали 40 мс ровного уровня — звук запаздывал на эти 40 мс
    lastRaw[i] = raw;
    if (raw == stable[i] || now - lastChange[i] < BTN_DEBOUNCE_MS) continue;
    lastChange[i] = now;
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
  Serial.print(revPos);   // [ИЗМЕНЕНО 07.12.2026, третья правка] положение рычага (было — щелчки)
  Serial.print(F(" | ENC_SPD: "));
  Serial.print(readClicks(encSpd));
  Serial.print(F(" | SPD_MAX: "));   // [ИЗМЕНЕНО 08.12.2026, вторая правка] позиций рычага «Скорость»
  Serial.print(SPD_MAX);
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
  // [ИЗМЕНЕНО 08.12.2026] сырые счётчики — для настройки (программа их не читает)
  noInterrupts();
  long rr = encRev.raw, rs = encSpd.raw;
  interrupts();
  Serial.print(F(" | raw REV="));
  Serial.print(rr);
  Serial.print(F(" SPD="));
  Serial.print(rs);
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

  // [ИЗМЕНЕНО 08.12.2026] 0,3 с — дребезг при включении (загрузчик мигает светодиодом на D13 = DT «Скорости») не в счёт
  delay(BOOT_SETTLE_MS);
  noInterrupts();
  encRev.clicks = encRev.raw = encSpd.clicks = encSpd.raw = 0;
  encRev.sub = encSpd.sub = encRev.acc = encSpd.acc = 0;
  pinb = PINB;
  encRev.prev = (((pinb >> encRev.clkBit) & 1) << 1) | ((pinb >> encRev.dtBit) & 1);
  encSpd.prev = (((pinb >> encSpd.clkBit) & 1) << 1) | ((pinb >> encSpd.dtBit) & 1);
  interrupts();

  Serial.begin(BAUD);
  // приветствие: программа его пропускает, в мониторе порта видно, что прошивка та
  Serial.print(F("DriverPult v5: REV CLK=D10 DT=D11 | SPD CLK=D12 DT=D13 | BTN1=A1 BTN2=A2 BTN3=A0 | 115200\n"));
}

void loop()
{
  pollButtons();
  trackReverser();   // [ДОБАВЛЕНО 07.12.2026, третья правка]
  unsigned long now = millis();
  if (sendNow || now - lastReport >= REPORT_MS)
  {
    lastReport = now;
    sendNow = false;
    report();
  }
}
