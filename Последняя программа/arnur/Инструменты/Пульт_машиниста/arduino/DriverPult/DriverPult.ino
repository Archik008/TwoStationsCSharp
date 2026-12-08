// =====================================================================
//  ПУЛЬТ МАШИНИСТА — прошивка Arduino для программы «Машинист»
//  [ДОБАВЛЕНО 03.12.2026] версия 1 — две ручки-потенциометра и пять кнопок.
//  [ИЗМЕНЕНО 07.12.2026] версии 2…3 — два энкодера и три кнопки, 115200 бод, кнопки по первому фронту.
//  [ИЗМЕНЕНО 08.12.2026] версии 4…8 — рычаги «Реверс» и «Скорость»: упоры, ноль в нейтрали, счёт по движениям,
//  счёт по двум кнопкам.
//  [ИЗМЕНЕНО 08.12.2026, седьмая правка] ВЕРСИЯ 9 — на основе РАБОЧЕГО скетча пользователя (проверен на пульте):
//  энкодеры считаются его способом — опрос в loop(), таблица квадратуры с отметкой пропуска / дребезга (−127),
//  фильтр дребезга DEBOUNCE_US между сменами состояния, STEPS_PER_DETENT = 4 состояния на один физический щелчок,
//  detentPos — щелчки, rawPos — состояния. Команды в мониторе порта, как в рабочем скетче: s — уровни пинов,
//  p — положения, r — обнулить счётчики. Сверху — то, что нужно «Машинисту»: строка для программы, кнопки, упоры
//  рычагов. Было (версии 3…8): прерывания PCINT, счёт «по двум кнопкам», положения по движениям, деление на 2.
//  [ИЗМЕНЕНО 08.12.2026, восьмая правка] ВЕРСИЯ 10 — кнопки: покой — уровень при включении платы, в строке всегда 0 — отпущена, 1 — нажата (как бы
//  кнопка ни была подключена: к GND или к 5V / нормально-замкнутая). Нажатие — сразу по первому фронту, ОТПУСКАНИЕ —
//  только после BTN_RELEASE_MS ровного уровня: треск контакта при отпускании больше не даёт «нажатий» (звук поезда
//  не начинался заново и не зацикливался). Было: смена по первому фронту, через 40 мс — снова.
//  [ИЗМЕНЕНО 08.12.2026, девятая правка] ВЕРСИЯ 11 — в строке ещё SPD_MIN (упор «Скорости» в минус): программа считает
//  скорость по всему ходу рычага — плюс малая (у упора SPD_MAX — 0), минус большая (у упора SPD_MIN — предел).
//
//  Плата: Arduino Uno / Nano. Порт: 115200 бод («Машинист» подбирает скорость порта сам).
//  Раз в 200 мс (и сразу, когда рычаг сменил положение или нажали / отпустили кнопку) плата шлёт строку —
//  её разбирает Исходники\Машинист\Pult.cs:
//
//    ENC_REV: 0 | ENC_SPD: 0 | SPD_MIN: -3 | SPD_MAX: 2 | Buttons: B1[A1]=0 B2[A2]=0 B3[A0]=0 | raw REV=0 SPD=0
//
//    ENC_REV — положение рычага «Реверс»: −1 назад, 0 нейтраль, 1 вперёд (щелчок = одно положение).
//    ENC_SPD — положение рычага «Скорость» от нейтрали: от упора −3 до упора 2.
//    SPD_MIN, SPD_MAX — упоры «Скорости». Программа делит ход рычага поровну: SPD_MAX (2) — скорость 0, 1 — 20 %,
//    0 — 40 %, −1 — 60 %, −2 — 80 %, SPD_MIN (−3) — предел скорости локомотива.
//    raw — состояния энкодеров (rawPos, 4 на щелчок) — для настройки, программа их не читает.
//
//  Положения не уходят дальше упоров (REV_MIN…REV_MAX, SPD_MIN…SPD_MAX): лишний щелчок у упора не в счёт, и счёт
//  сходится сам, когда рычаг довели до упора. Плату включать / пульт подключать с рычагами в НЕЙТРАЛИ (с неё
//  начинается положение 0) — или поставить рычаги в нейтраль и отправить «r» в мониторе порта.
//
//  Что делает «Машинист»:
//    • «Реверс» — реверсор: вперёд — «Вперёд», нейтраль — «0» (стоп), назад — «Назад»;
//    • «Скорость» — плюс меньше, минус больше: ход рычага делит предел скорости (CKD6E до 80 км/ч, ТЭ33А до 120 км/ч);
//      ползунок в окне повторяет;
//    • кнопки: BTN1 — «Прицепить», BTN2 — «Отцепить последний вагон», BTN3 — звук поезда, пока нажата
//      (что на какой кнопке — файл «пульт.txt»).
//
//  Подключение:
//    • энкодер «Реверс»:   CLK — D10, DT — D11, «+» — 5V, GND — GND;
//    • энкодер «Скорость»: CLK — D12, DT — D13, «+» — 5V, GND — GND;
//    • кнопки — между пином и GND: BTN1 — A1, BTN2 — A2, BTN3 — A0 (подтяжка в плате, резисторы не нужны).
//      [ИЗМЕНЕНО 08.12.2026, восьмая правка] Кнопку можно подключить и к 5V / нормально-замкнутую: покой — уровень при включении. Поэтому при
//      включении платы (и подключении пульта) кнопки НЕ держать.
// =====================================================================

const uint8_t REV_CLK = 10;   // PB2
const uint8_t REV_DT  = 11;   // PB3
const uint8_t SPD_CLK = 12;   // PB4
const uint8_t SPD_DT  = 13;   // PB5

// Поставьте true, если для конкретного энкодера нужно поменять +1 и -1 местами (как в рабочем скетче — false)
const bool REV_INVERT = false;
const bool SPD_INVERT = false;

// Сколько квадратурных состояний приходится на 1 физический щелчок (обычно 4)
const int8_t STEPS_PER_DETENT = 4;

// Минимальный интервал между сменами состояния в микросекундах (фильтр дребезга)
const unsigned long DEBOUNCE_US = 800;

// Упоры рычагов — в щелчках от нейтрали (дальше счёт не уходит)
const long REV_MIN = -1, REV_MAX = 1;   // «Реверс»: назад / вперёд
const long SPD_MIN = -3, SPD_MAX = 2;   // «Скорость»: назад до упора 3 щелчка, вперёд 2

// Печатать каждый щелчок отдельной строкой («REV -> +1 | detent: …», как в рабочем скетче) — для проверки
const bool PRINT_STEPS = false;

// Кнопки
const uint8_t BTN_COUNT = 3;
const uint8_t BTN_PINS[BTN_COUNT] = {A1, A2, A0};             // BTN1, BTN2, BTN3
const char *const BTN_NAMES[BTN_COUNT] = {"A1", "A2", "A0"};   // для строки: B1[A1]=…
// [ИЗМЕНЕНО 08.12.2026, восьмая правка] нажатие — сразу; отпускание — когда кнопка отпущена ровно BTN_RELEASE_MS подряд (треск не в счёт)
const unsigned long BTN_RELEASE_MS = 50;

const unsigned long REPORT_MS = 200;   // строка — раз в 200 мс (программа считает пульт «замолчавшим» через 3 с)
const unsigned long BAUD = 115200;

// ---------------- энкодеры (из рабочего скетча) ----------------

// Таблица переходов квадратуры: индекс = (prevState << 2) | currState
//  +1 = по часовой, -1 = против часовой, 0 = без движения, -127 = пропуск / дребезг
const int8_t QUAD_TABLE[16] = {
   0,   -1,   +1, -127,
  +1,    0, -127,   -1,
  -1, -127,    0,   +1,
-127,   +1,   -1,    0
};

struct Encoder {
  const char* name;
  uint8_t clkPin;
  uint8_t dtPin;
  bool invert;
  uint8_t lastState;
  unsigned long lastChangeUs;
  int8_t quarterCount;
  long detentPos;   // щелчки = положение рычага (в пределах упоров)
  long rawPos;      // квадратурные состояния
  long minPos;      // упоры (добавлено для «Машиниста»)
  long maxPos;
};

Encoder revEnc = {"REV", REV_CLK, REV_DT, REV_INVERT, 0, 0, 0, 0, 0, REV_MIN, REV_MAX};
Encoder spdEnc = {"SPD", SPD_CLK, SPD_DT, SPD_INVERT, 0, 0, 0, 0, 0, SPD_MIN, SPD_MAX};

bool sendNow = false;   // положение рычага сменилось / кнопку нажали или отпустили — строка сразу

uint8_t readQuadState(const Encoder& enc) {
  uint8_t clk = digitalRead(enc.clkPin) ? 1 : 0;
  uint8_t dt  = digitalRead(enc.dtPin) ? 1 : 0;
  return (clk << 1) | dt;
}

void emitStep(Encoder& enc, int8_t stepDir) {
  // stepDir: +1 или -1; у упора дальше не идёт
  long p = enc.detentPos + stepDir;
  if (p < enc.minPos || p > enc.maxPos) return;
  enc.detentPos = p;
  sendNow = true;
  if (!PRINT_STEPS) return;
  Serial.print(enc.name);
  Serial.print(" -> ");
  if (stepDir > 0) {
    Serial.print("+1");
  } else {
    Serial.print("-1");
  }
  Serial.print(" | detent: ");
  Serial.print(enc.detentPos);
  Serial.print(" (raw: ");
  Serial.print(enc.rawPos);
  Serial.println(")");
}

void updateEncoder(Encoder& enc) {
  uint8_t state = readQuadState(enc);
  if (state == enc.lastState) {
    return;
  }

  unsigned long now = micros();
  if ((now - enc.lastChangeUs) < DEBOUNCE_US) {
    return;
  }

  uint8_t idx = (enc.lastState << 2) | state;
  int8_t dir = QUAD_TABLE[idx];

  enc.lastState = state;
  enc.lastChangeUs = now;

  if (dir == -127) {
    if (PRINT_STEPS) {
      Serial.print(enc.name);
      Serial.println(" -> 0 (SKIP/BOUNCE)");
    }
    return;
  }

  if (dir == 0) {
    return;
  }

  if (enc.invert) {
    dir = -dir;
  }

  enc.rawPos += dir;
  enc.quarterCount += dir;

  if (enc.quarterCount >= STEPS_PER_DETENT) {
    enc.quarterCount -= STEPS_PER_DETENT;
    emitStep(enc, +1);
  } else if (enc.quarterCount <= -STEPS_PER_DETENT) {
    enc.quarterCount += STEPS_PER_DETENT;
    emitStep(enc, -1);
  }
}

void resetCounters() {
  revEnc.detentPos = 0;
  revEnc.rawPos = 0;
  revEnc.quarterCount = 0;
  spdEnc.detentPos = 0;
  spdEnc.rawPos = 0;
  spdEnc.quarterCount = 0;
}

void printPinStates() {
  Serial.print("PINS [REV CLK=");
  Serial.print(digitalRead(REV_CLK));
  Serial.print(" DT=");
  Serial.print(digitalRead(REV_DT));
  Serial.print(" | SPD CLK=");
  Serial.print(digitalRead(SPD_CLK));
  Serial.print(" DT=");
  Serial.print(digitalRead(SPD_DT));
  Serial.println("]");
}

void printPositions() {
  Serial.print("POS [REV detent=");
  Serial.print(revEnc.detentPos);
  Serial.print(" raw=");
  Serial.print(revEnc.rawPos);
  Serial.print(" | SPD detent=");
  Serial.print(spdEnc.detentPos);
  Serial.print(" raw=");
  Serial.print(spdEnc.rawPos);
  Serial.println("]");
}

// ---------------- кнопки ----------------
bool stable[BTN_COUNT];      // принятое состояние: true — нажата
bool latched[BTN_COUNT];     // нажатие с прошлой строки (короткое нажатие не теряется)
uint8_t restLevel[BTN_COUNT];          // [ИЗМЕНЕНО 08.12.2026, восьмая правка] уровень пина в покое (при включении)
unsigned long releasedSince[BTN_COUNT];   // [ИЗМЕНЕНО 08.12.2026, восьмая правка] с какого момента кнопка отпущена (0 — нажата)

void pollButtons() {
  unsigned long now = millis();
  for (uint8_t i = 0; i < BTN_COUNT; i++) {
    bool pressed = digitalRead(BTN_PINS[i]) != restLevel[i];   // [ИЗМЕНЕНО 08.12.2026, восьмая правка] нажата — не как в покое
    if (pressed) {
      releasedSince[i] = 0;
      if (!stable[i]) { stable[i] = true; latched[i] = true; sendNow = true; }   // нажатие — сразу
    } else {
      if (releasedSince[i] == 0) releasedSince[i] = now | 1;   // | 1 — не 0
      if (stable[i] && now - releasedSince[i] >= BTN_RELEASE_MS) { stable[i] = false; sendNow = true; }   // отпускание — ровно 50 мс
    }
  }
}

// ---------------- строка для «Машиниста» ----------------
unsigned long lastReport = 0;

void report() {
  Serial.print(F("ENC_REV: "));
  Serial.print(revEnc.detentPos);
  Serial.print(F(" | ENC_SPD: "));
  Serial.print(spdEnc.detentPos);
  Serial.print(F(" | SPD_MIN: "));   // [ДОБАВЛЕНО 08.12.2026, девятая правка]
  Serial.print(SPD_MIN);
  Serial.print(F(" | SPD_MAX: "));
  Serial.print(SPD_MAX);
  Serial.print(F(" | Buttons:"));
  for (uint8_t i = 0; i < BTN_COUNT; i++) {
    Serial.print(F(" B"));
    Serial.print(i + 1);
    Serial.print('[');
    Serial.print(BTN_NAMES[i]);
    Serial.print(F("]="));
    Serial.print(stable[i] || latched[i] ? 1 : 0);
    latched[i] = false;
  }
  Serial.print(F(" | raw REV="));
  Serial.print(revEnc.rawPos);
  Serial.print(F(" SPD="));
  Serial.print(spdEnc.rawPos);
  Serial.print('\n');
}

void setup() {
  Serial.begin(BAUD);
  while (!Serial) { ; }

  pinMode(REV_CLK, INPUT_PULLUP);
  pinMode(REV_DT,  INPUT_PULLUP);
  pinMode(SPD_CLK, INPUT_PULLUP);
  pinMode(SPD_DT,  INPUT_PULLUP);
  for (uint8_t i = 0; i < BTN_COUNT; i++) {
    pinMode(BTN_PINS[i], INPUT_PULLUP);
  }
  delay(5);   // [ИЗМЕНЕНО 08.12.2026, восьмая правка] подтяжка установилась — уровень покоя
  for (uint8_t i = 0; i < BTN_COUNT; i++) {
    restLevel[i] = digitalRead(BTN_PINS[i]);   // [ИЗМЕНЕНО 08.12.2026, восьмая правка] покой — как сейчас (кнопки не нажаты)
    stable[i] = false;
    latched[i] = false;
    releasedSince[i] = 0;
  }

  unsigned long now = micros();
  revEnc.lastState = readQuadState(revEnc);
  revEnc.lastChangeUs = now;
  spdEnc.lastState = readQuadState(spdEnc);
  spdEnc.lastChangeUs = now;

  // приветствие: программа его пропускает, в мониторе порта видно, что прошивка та
  Serial.println(F("DriverPult v11: REV CLK=D10 DT=D11 | SPD CLK=D12 DT=D13 | BTN1=A1 BTN2=A2 BTN3=A0 | 115200"));
  Serial.println(F("=== Encoder Ready (cmds: s=pins, p=pos, r=reset) ==="));
  printPinStates();
}

void loop() {
  updateEncoder(revEnc);
  updateEncoder(spdEnc);
  pollButtons();

  if (Serial.available() > 0) {
    char cmd = Serial.read();
    if (cmd == 's' || cmd == 'S') {
      printPinStates();
    } else if (cmd == 'p' || cmd == 'P') {
      printPositions();
    } else if (cmd == 'r' || cmd == 'R') {
      resetCounters();
      Serial.println("Counters reset to 0");
      sendNow = true;
    }
  }

  unsigned long now = millis();
  if (sendNow || now - lastReport >= REPORT_MS) {
    lastReport = now;
    sendNow = false;
    report();
  }
}
