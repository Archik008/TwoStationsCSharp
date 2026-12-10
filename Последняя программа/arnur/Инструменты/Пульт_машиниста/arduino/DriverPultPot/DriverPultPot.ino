// =====================================================================
//  ПУЛЬТ МАШИНИСТА — потенциометры (программа «Машинист»)   v13, 10.12.2026 (v13 — кнопка «Сигнал» инвертирована, SIGNAL_INVERT)
//  Сделан из рабочего скетча диагностики пульта (sketch_train_pult.ino): те же пины и чтение.
//  Порт: 115200 бод.
//
//  Пины:
//    A0      — переменный резистор «Реверс»
//    A1      — переменный резистор «Контроллер» (тормозные позиции, нейтраль, ходовые позиции)
//    A2      — кнопка «Сигнал» (на GND, INPUT_PULLUP)
//    10, 11  — тумблер 1 (On-Off-On, крайние контакты на GND, INPUT_PULLUP)
//    12, 13  — тумблер 2 (On-Off-On, крайние контакты на GND, INPUT_PULLUP)
//
//  Скетч сам переводит показание АЦП (0…1023) в позицию рычага по диапазонам ниже (значение ±50).
//  Между диапазонами (рычаг между щелчками) — остаётся прошлая позиция: позиция не «дребезжит».
//  Инерцию (разгон, выбег, торможение) считает программа «Машинист».
//
//  Строка в порт — раз в 200 мс и сразу при смене позиции или кнопки:
//    REV: 1 | POS: 2 | ADC_REV: 221 | ADC_SPD: 381 | GAP: - | Buttons: B1[10]=0 B2[11]=0 B3[A2]=0 B4[12]=0 B5[13]=0
//  REV  — реверс: 1 вперёд, 0 нейтраль, -1 назад
//  POS  — контроллер: -2 — 2 ТП, -1 — 1 ТП, 0 — нейтраль, 1, 2, 3 — ходовые позиции (скорость)
//  ADC_REV, ADC_SPD — показания потенциометров (для настройки диапазонов)
//  GAP  — какой рычаг сейчас между диапазонами (REV, SPD, REV+SPD; «-» — оба в диапазонах)
//  B1, B2 — тумблер 1 (одно / другое крайнее положение), B3 — кнопка «Сигнал», B4, B5 — тумблер 2.
//    1 — нажата / тумблер в этом положении, 0 — нет. Что делает каждая — файл «пульт.txt» программы.
//
//  Команды в мониторе порта: d — строка диагностики как в рабочем скетче (пины тумблеров), z — диапазоны.
// =====================================================================

const uint8_t PIN_REV_POT = A0;
const uint8_t PIN_SPD_POT = A1;
const uint8_t PIN_SIGNAL  = A2;
const uint8_t PIN_SW1_A = 10;
const uint8_t PIN_SW1_B = 11;
const uint8_t PIN_SW2_A = 12;
const uint8_t PIN_SW2_B = 13;

// ---------------- диапазоны (показание АЦП 0…1023) ----------------
// Значение ±50. Где соседние диапазоны сошлись (нейтраль 550 и 1-я позиция 550) — граница делится.
struct Zone { int lo; int hi; int8_t pos; };

// Контроллер (A1)
const Zone SPD_ZONES[] = {
  { 930, 1023, -2 },   // 2 ТП            980 ±50
  { 770,  870, -1 },   // 1 ТП            820 ±50
  { 550,  750,  0 },   // нейтраль        600…650…700, ±50
  { 450,  549,  1 },   // 1-я позиция     500 ±50 (550 — уже нейтраль)
  { 330,  430,  2 },   // 2-я позиция     380 ±50
  { 220,  320,  3 },   // 3-я позиция     270 ±50
};

// Реверс (A0)
const Zone REV_ZONES[] = {
  { 600, 700, -1 },    // назад           650 ±50
  { 350, 450,  0 },    // нейтраль        400 ±50
  { 170, 270,  1 },    // вперёд          220 ±50
};

const int SPD_ZONE_N = sizeof(SPD_ZONES) / sizeof(SPD_ZONES[0]);
const int REV_ZONE_N = sizeof(REV_ZONES) / sizeof(REV_ZONES[0]);

// [v13, 10.12.2026] Кнопка «Сигнал» наоборот: на пульте она в покое замкнута (пин LOW), нажата — разомкнута (HIGH).
// Без инверсии звук поезда играл сам при включении, без нажатия. Кнопка снова «наоборот» — поставьте false.
const bool SIGNAL_INVERT = true;

// Позиция меняется, только когда рычаг простоял в новом диапазоне столько мс (рывок через соседний — не в счёт)
const unsigned long ZONE_STABLE_MS = 40;
// Кнопки: нажатие — сразу, отпускание — после стольких мс ровного уровня (треск контакта)
const unsigned long BTN_RELEASE_MS = 50;
const unsigned long REPORT_INTERVAL_MS = 200;

// ---------------- состояние ----------------
int8_t revPos = 0, spdPos = 0;          // отправляемые позиции
int8_t revCand = 0, spdCand = 0;        // кандидат на смену (уже в новом диапазоне)
unsigned long revCandAt = 0, spdCandAt = 0;
bool revGap = false, spdGap = false;
int revAdc = 0, spdAdc = 0;

const uint8_t BTN_N = 5;
bool btn[BTN_N];                        // отправляемое: 1 — нажата
unsigned long btnLowSince[BTN_N];       // с какого момента сырой уровень «отпущена»
unsigned long lastReport = 0;

// Среднее из 4 чтений (холостое чтение после смены канала — как в рабочем скетче)
int readAdc(uint8_t pin) {
  (void)analogRead(pin);
  long s = 0;
  for (uint8_t i = 0; i < 4; i++) s += analogRead(pin);
  return (int)(s / 4);
}

// Позиция по диапазонам; не попало ни в один — 127
int8_t zoneOf(const Zone* z, int n, int adc) {
  for (int i = 0; i < n; i++)
    if (adc >= z[i].lo && adc <= z[i].hi) return z[i].pos;
  return 127;
}

// Сырые кнопки: B1, B2 — тумблер 1, B3 — «Сигнал», B4, B5 — тумблер 2 (LOW — замкнуто на GND)
void readRawButtons(bool* raw) {
  raw[0] = digitalRead(PIN_SW1_A) == LOW;
  raw[1] = digitalRead(PIN_SW1_B) == LOW;
  raw[2] = (digitalRead(PIN_SIGNAL) == LOW) != SIGNAL_INVERT;   // [v13] инверсия «Сигнала»
  raw[3] = digitalRead(PIN_SW2_A) == LOW;
  raw[4] = digitalRead(PIN_SW2_B) == LOW;
  // оба крайних контакта тумблера замкнуты — ошибка подключения: не шлём ни одно
  if (raw[0] && raw[1]) raw[0] = raw[1] = false;
  if (raw[3] && raw[4]) raw[3] = raw[4] = false;
}

// Рычаг: сменить позицию, если новый диапазон держится ZONE_STABLE_MS. true — позиция сменилась.
bool trackLever(int adc, const Zone* z, int n, int8_t& pos, int8_t& cand, unsigned long& candAt, bool& gap, unsigned long now) {
  int8_t p = zoneOf(z, n, adc);
  gap = (p == 127);
  if (gap || p == pos) { cand = pos; return false; }
  if (p != cand) { cand = p; candAt = now; return false; }
  if (now - candAt < ZONE_STABLE_MS) return false;
  pos = p;
  return true;
}

void report() {
  Serial.print(F("REV: "));      Serial.print(revPos);
  Serial.print(F(" | POS: "));   Serial.print(spdPos);
  Serial.print(F(" | ADC_REV: ")); Serial.print(revAdc);
  Serial.print(F(" | ADC_SPD: ")); Serial.print(spdAdc);
  Serial.print(F(" | GAP: "));
  if (revGap && spdGap) Serial.print(F("REV+SPD"));
  else if (revGap) Serial.print(F("REV"));
  else if (spdGap) Serial.print(F("SPD"));
  else Serial.print('-');
  Serial.print(F(" | Buttons: B1[10]="));  Serial.print(btn[0]);
  Serial.print(F(" B2[11]="));  Serial.print(btn[1]);
  Serial.print(F(" B3[A2]="));  Serial.print(btn[2]);
  Serial.print(F(" B4[12]="));  Serial.print(btn[3]);
  Serial.print(F(" B5[13]="));  Serial.println(btn[4]);
}

// Строка как в рабочем скетче диагностики — проверить проводку
void printDiag() {
  Serial.print(F("DIAG REV[A0]=")); Serial.print(revAdc);
  Serial.print(F(" SPD[A1]="));     Serial.print(spdAdc);
  Serial.print(F(" SIG[A2]="));     Serial.print(digitalRead(PIN_SIGNAL));   // уровень пина, без инверсии
  Serial.print(F(" SW1[10,11]=("));  Serial.print(digitalRead(PIN_SW1_A)); Serial.print(','); Serial.print(digitalRead(PIN_SW1_B));
  Serial.print(F(") SW2[12,13]=(")); Serial.print(digitalRead(PIN_SW2_A)); Serial.print(','); Serial.print(digitalRead(PIN_SW2_B));
  Serial.println(')');
}

void printZones() {
  Serial.println(F("ZONES SPD (A1): 2TP 930-1023 | 1TP 770-870 | N 550-750 | P1 450-549 | P2 330-430 | P3 220-320"));
  Serial.println(F("ZONES REV (A0): BACK 600-700 | N 350-450 | FWD 170-270"));
}

void setup() {
  Serial.begin(115200);
  pinMode(PIN_SIGNAL, INPUT_PULLUP);
  pinMode(PIN_SW1_A, INPUT_PULLUP);
  pinMode(PIN_SW1_B, INPUT_PULLUP);
  pinMode(PIN_SW2_A, INPUT_PULLUP);
  pinMode(PIN_SW2_B, INPUT_PULLUP);

  // начальные позиции — где рычаги стоят сейчас (между диапазонами — нейтраль)
  revAdc = readAdc(PIN_REV_POT);
  spdAdc = readAdc(PIN_SPD_POT);
  int8_t r = zoneOf(REV_ZONES, REV_ZONE_N, revAdc), s = zoneOf(SPD_ZONES, SPD_ZONE_N, spdAdc);
  revPos = revCand = (r == 127 ? 0 : r);
  spdPos = spdCand = (s == 127 ? 0 : s);
  revGap = (r == 127); spdGap = (s == 127);

  bool raw[BTN_N];
  readRawButtons(raw);
  for (uint8_t i = 0; i < BTN_N; i++) { btn[i] = raw[i]; btnLowSince[i] = millis(); }

  Serial.print(F("DriverPultPot v13: REV A0, POS A1, B1/B2 SW1, B3 SIGNAL A2, B4/B5 SW2, SIGNAL_INVERT="));
  Serial.println(SIGNAL_INVERT ? 1 : 0);
  printZones();
  report();
  lastReport = millis();
}

void loop() {
  unsigned long now = millis();
  bool changed = false;

  revAdc = readAdc(PIN_REV_POT);
  spdAdc = readAdc(PIN_SPD_POT);
  changed |= trackLever(revAdc, REV_ZONES, REV_ZONE_N, revPos, revCand, revCandAt, revGap, now);
  changed |= trackLever(spdAdc, SPD_ZONES, SPD_ZONE_N, spdPos, spdCand, spdCandAt, spdGap, now);

  bool raw[BTN_N];
  readRawButtons(raw);
  for (uint8_t i = 0; i < BTN_N; i++) {
    if (raw[i]) {
      btnLowSince[i] = now;
      if (!btn[i]) { btn[i] = true; changed = true; }            // нажатие — сразу
    } else if (btn[i] && now - btnLowSince[i] >= BTN_RELEASE_MS) {
      btn[i] = false; changed = true;                            // отпускание — после 50 мс ровного уровня
    }
  }

  while (Serial.available()) {
    char c = Serial.read();
    if (c == 'd') printDiag();
    else if (c == 'z') printZones();
  }

  if (changed || now - lastReport >= REPORT_INTERVAL_MS) {
    report();
    lastReport = now;
  }
}
