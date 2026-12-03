#include <Wire.h>

// Тест серво АКЖТ — калибровка из бэкапа платы (dump_from_chip.hex / AKZHT v4)
//
// W id 1   плюс
// W id 2   минус
// W id 3   центр
// C id plus minus center   — калибровка в ОЗУ
// I        прогон всех каналов
// S        статус / скан I2C
//
// Реле питания серв как в AKZHT_Bridge: A=6, B=7

const uint8_t PCA_ADDR = 0x40;
const uint8_t PCA_MODE1 = 0x00;
const uint8_t PCA_PRESCALE = 0xFE;
const uint8_t PCA_LED0 = 0x06;
const uint8_t PCA_SLEEP = 0x10;
const uint8_t PCA_AI = 0x20;
const uint8_t PCA_RESTART = 0x80;

const uint8_t RELAY_PIN_A = 6;
const uint8_t RELAY_PIN_B = 7;

const int TURNOUTS_NUM = 16;
const uint8_t ACTIVE_CH[] = {0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15};
const uint8_t ACTIVE_COUNT = 16;

int stepSize = 1;
int delayTime = 25;
bool shieldOk = false;

struct TurnoutPosition {
  uint16_t plus;
  uint16_t minus;
  uint16_t center;
};

// Ровно из dump_from_chip.hex @ offset ~9776
TurnoutPosition turnout[TURNOUTS_NUM] = {
  {245, 215, 230}, // 0
  {215, 245, 245}, // 1
  {210, 230, 220}, // 2
  {210, 232, 210}, // 3
  {235, 215, 235}, // 4
  {230, 210, 230}, // 5
  {220, 245, 245}, // 6
  {230, 210, 230}, // 7
  {240, 220, 240}, // 8
  {230, 210, 220}, // 9
  {230, 210, 220},
  {230, 210, 220},
  {230, 210, 220},
  {230, 210, 220},
  {230, 210, 220},
  {230, 210, 220}
};

uint8_t currentPos[TURNOUTS_NUM];

void holdRelay() {
  digitalWrite(RELAY_PIN_A, HIGH);
  digitalWrite(RELAY_PIN_B, LOW);
}

uint8_t pcaWrite8(uint8_t reg, uint8_t value) {
  Wire.beginTransmission(PCA_ADDR);
  Wire.write(reg);
  Wire.write(value);
  return Wire.endTransmission();
}

uint8_t pcaRead8(uint8_t reg) {
  Wire.beginTransmission(PCA_ADDR);
  Wire.write(reg);
  if (Wire.endTransmission() != 0) return 0;
  Wire.requestFrom(PCA_ADDR, (uint8_t)1);
  return Wire.available() ? Wire.read() : 0;
}

void pcaSetPWM(uint8_t channel, uint16_t on, uint16_t off) {
  Wire.beginTransmission(PCA_ADDR);
  Wire.write(PCA_LED0 + 4 * channel);
  Wire.write(on & 0xFF);
  Wire.write(on >> 8);
  Wire.write(off & 0xFF);
  Wire.write(off >> 8);
  Wire.endTransmission();
}

void releaseServo(uint8_t id) {
  pcaSetPWM(id, 0, 4096); // полное OFF — не пищать
}

void pcaSetPWMFreq(float freq) {
  if (freq < 1) freq = 1;
  float prescaleval = (25000000.0 / (4096.0 * freq)) + 0.5 - 1.0;
  uint8_t prescale = (uint8_t)prescaleval;
  uint8_t oldmode = pcaRead8(PCA_MODE1);
  pcaWrite8(PCA_MODE1, (oldmode & ~PCA_RESTART) | PCA_SLEEP);
  pcaWrite8(PCA_PRESCALE, prescale);
  pcaWrite8(PCA_MODE1, oldmode);
  delay(5);
  pcaWrite8(PCA_MODE1, oldmode | PCA_RESTART | PCA_AI);
}

void printStatus() {
  Serial.print("SHIELD ");
  Serial.println(shieldOk ? "OK" : "FAIL");
  for (uint8_t i = 0; i < ACTIVE_COUNT; i++) {
    uint8_t id = ACTIVE_CH[i];
    Serial.print("CAL ");
    Serial.print(id);
    Serial.print(" plus=");
    Serial.print(turnout[id].plus);
    Serial.print(" minus=");
    Serial.print(turnout[id].minus);
    Serial.print(" center=");
    Serial.println(turnout[id].center);
  }
}

void moveServoSlow(uint8_t id, uint16_t fromPos, uint16_t toPos) {
  if (fromPos < toPos) {
    for (uint16_t p = fromPos; p <= toPos; p += stepSize) {
      pcaSetPWM(id, 0, p);
      delay(delayTime);
    }
  } else {
    for (uint16_t p = fromPos; p >= toPos; p -= stepSize) {
      pcaSetPWM(id, 0, p);
      delay(delayTime);
      if (p < stepSize) break;
    }
  }
  delay(120);
  releaseServo(id);
}

void moveTurnout(uint8_t id, uint8_t targetPos) {
  if (id >= TURNOUTS_NUM) {
    Serial.print("ERR_CH ");
    Serial.println(id);
    return;
  }
  if (!shieldOk) {
    Serial.println("ERR_NO_SHIELD");
    return;
  }

  uint16_t fromPos = turnout[id].center;
  if (currentPos[id] == 1) fromPos = turnout[id].plus;
  else if (currentPos[id] == 2) fromPos = turnout[id].minus;
  else if (currentPos[id] == 3) fromPos = turnout[id].center;

  uint16_t toPos;
  if (targetPos == 1) toPos = turnout[id].plus;
  else if (targetPos == 2) toPos = turnout[id].minus;
  else if (targetPos == 3) toPos = turnout[id].center;
  else {
    Serial.print("ERR_POS ");
    Serial.println(targetPos);
    return;
  }

  moveServoSlow(id, fromPos, toPos);
  currentPos[id] = targetPos;
  Serial.print("ACK_W ");
  Serial.print(id);
  Serial.print(" ");
  Serial.println(targetPos);
}

void runTest() {
  Serial.println("TEST_START AKZHT 0-15");
  for (uint8_t i = 0; i < ACTIVE_COUNT; i++) {
    uint8_t id = ACTIVE_CH[i];
    moveTurnout(id, 1);
    delay(50);
    moveTurnout(id, 2);
    delay(50);
    moveTurnout(id, 1);
    delay(50);
  }
  Serial.println("TEST_DONE");
}

void setup() {
  pinMode(RELAY_PIN_A, OUTPUT);
  pinMode(RELAY_PIN_B, OUTPUT);
  holdRelay();

  Serial.begin(9600);
  Serial.setTimeout(30);
  delay(200);

  Wire.begin();
  pinMode(SDA, INPUT_PULLUP);
  pinMode(SCL, INPUT_PULLUP);
  Wire.setClock(50000);
  delay(50);

  Wire.beginTransmission(PCA_ADDR);
  shieldOk = (Wire.endTransmission() == 0);
  if (shieldOk) {
    pcaWrite8(PCA_MODE1, PCA_RESTART);
    delay(10);
    pcaSetPWMFreq(60);
    for (uint8_t i = 0; i < 16; i++) releaseServo(i);
    Serial.println("SERVO_SHIELD_OK");
  } else {
    Serial.println("SERVO_SHIELD_FAIL");
  }

  for (int i = 0; i < TURNOUTS_NUM; i++) currentPos[i] = 0;
  Serial.println("SYSTEM: AKZHT_SERVO_TEST (calib from board dump)");
  printStatus();
}

void loop() {
  holdRelay();
  if (Serial.available() <= 0) return;

  char header = Serial.peek();
  if (header == '\n' || header == '\r' || header == ' ') {
    Serial.read();
    return;
  }
  header = Serial.read();

  if (header == 'S' || header == '?') {
    printStatus();
  } else if (header == 'I' || header == 'T') {
    runTest();
  } else if (header == 'W') {
    int swId = Serial.parseInt();
    int posMode = Serial.parseInt();
    moveTurnout((uint8_t)swId, (uint8_t)posMode);
  } else if (header == 'C') {
    int swId = Serial.parseInt();
    int plusVal = Serial.parseInt();
    int minusVal = Serial.parseInt();
    int centerVal = Serial.parseInt();
    if (swId >= 0 && swId < TURNOUTS_NUM) {
      turnout[swId].plus = plusVal;
      turnout[swId].minus = minusVal;
      turnout[swId].center = centerVal;
      currentPos[swId] = 0;
      Serial.print("ACK_C ");
      Serial.println(swId);
    } else {
      Serial.print("ERR_C ");
      Serial.println(swId);
    }
  }
}
