# -*- coding: utf-8 -*-
"""Пульт серво АКЖТ+пост: все 16 каналов, калибровка из бэкапа, кнопка «все в плюс».

Прошивка: arduino/AKZHT_Servo/AKZHT_Servo.ino
Карта имён: Серво станиации АКЖТ.docx
"""
from __future__ import annotations

import json
import queue
import threading
import time
import tkinter as tk
from pathlib import Path
from tkinter import messagebox, ttk

import serial
from serial.tools import list_ports

BAUD = 9600
CALIB_FILE = Path(__file__).with_name("akzht_servo_calib.json")

# пин → (имя, плюс, минус, центр) — калибровка из dump_from_chip.hex
_PIN_MAP = {
    0: ("пост стр.3", 245, 215, 230),
    1: ("пост стр.2", 215, 245, 245),
    2: ("пост стр.4", 210, 230, 220),
    3: ("АКЖТ стр.1", 210, 232, 210),
    4: ("АКЖТ стр.7", 235, 215, 235),
    5: ("АКЖТ стр.5", 230, 210, 230),
    6: ("АКЖТ стр.11", 220, 245, 245),
    7: ("АКЖТ стр.19", 230, 210, 230),
    8: ("АКЖТ стр.13", 240, 220, 240),
    9: ("—", 230, 210, 220),
    10: ("АКЖТ стр.15", 230, 210, 220),
    11: ("АКЖТ стр.17", 230, 210, 220),
    12: ("—", 230, 210, 220),
    13: ("АКЖТ стр.12", 230, 210, 220),
    14: ("пост стр.1", 230, 210, 220),
    15: ("—", 230, 210, 220),
}
CHANNELS = tuple(
    (ch, _PIN_MAP[ch][0], _PIN_MAP[ch][1], _PIN_MAP[ch][2], _PIN_MAP[ch][3]) for ch in range(16)
)


# [ИЗМЕНЕНО 01.12.2026] В списке — «COM7 — имя устройства»; USB-порты (плата) первыми, Bluetooth — в конце.
# Раньше пульт брал первый порт из списка, если в имени платы не было «arduino / ch340 / usb serial»
# (у Uno на русской Windows — «Устройство с последовательным интерфейсом USB»), и это часто был
# Bluetooth-порт: «подключено», а плата команд не получает.
def _is_usb(p) -> bool:
    hwid = (p.hwid or "").upper()
    return "VID:PID" in hwid or hwid.startswith("USB")


def _ports():
    return sorted(list_ports.comports(), key=lambda p: (not _is_usb(p), "BTHENUM" in (p.hwid or "").upper(), p.device))


def list_com() -> list[str]:
    return [f"{p.device} — {p.description}" for p in _ports()]


def port_name(text: str) -> str:
    return text.split("—")[0].strip()


def guess_port() -> str:
    ports = _ports()
    for p in ports:
        desc = (p.description or "").lower()
        if _is_usb(p) or any(k in desc for k in ("arduino", "ch340", "usb serial", "usb-serial")):
            return f"{p.device} — {p.description}"
    return ""


def load_calib() -> dict[int, tuple[int, int, int]]:
    data = {ch: (a, b, c) for ch, _n, a, b, c in CHANNELS}
    if CALIB_FILE.exists():
        raw = json.loads(CALIB_FILE.read_text(encoding="utf-8"))
        for key, vals in raw.items():
            data[int(key)] = (int(vals[0]), int(vals[1]), int(vals[2]))
    return data


def save_calib(data: dict[int, tuple[int, int, int]]) -> None:
    CALIB_FILE.write_text(
        json.dumps({str(k): list(v) for k, v in sorted(data.items())}, indent=2),
        encoding="utf-8",
    )


class ChannelRow:
    def __init__(self, parent, app: "App", ch: int, name: str, plus: int, minus: int, center: int) -> None:
        self.app = app
        self.ch = ch
        self.wired = name != "—"
        self.swing_stop = threading.Event()
        self.swing_thread: threading.Thread | None = None
        self._job = None
        self._edit_side = "plus"

        row = ttk.Frame(parent, padding=(1, 0))
        row.pack(fill="x")
        style = ("Segoe UI", 10, "bold") if self.wired else ("Segoe UI", 9)
        ttk.Label(row, text=f"{ch:02d}", width=3, font=style).pack(side="left")
        ttk.Label(row, text=name, width=14).pack(side="left")

        ttk.Button(row, text="+", width=3, command=self.go_plus).pack(side="left", padx=1)
        ttk.Button(row, text="−", width=3, command=self.go_minus).pack(side="left", padx=1)
        ttk.Button(row, text="0", width=3, command=self.go_center).pack(side="left", padx=1)
        self.swing_btn = ttk.Button(row, text="↔", width=3, command=self.toggle_swing)
        self.swing_btn.pack(side="left", padx=1)

        self.plus_var = tk.IntVar(value=plus)
        self.minus_var = tk.IntVar(value=minus)
        self.center_var = tk.IntVar(value=center)
        self.plus_box = ttk.Spinbox(row, from_=80, to=600, width=4, textvariable=self.plus_var, command=lambda: self.on_edit("plus"))
        self.minus_box = ttk.Spinbox(row, from_=80, to=600, width=4, textvariable=self.minus_var, command=lambda: self.on_edit("minus"))
        self.center_box = ttk.Spinbox(row, from_=80, to=600, width=4, textvariable=self.center_var, command=lambda: self.on_edit("center"))
        self.plus_box.pack(side="left", padx=(6, 1))
        self.minus_box.pack(side="left", padx=1)
        self.center_box.pack(side="left", padx=1)
        for box, side in ((self.plus_box, "plus"), (self.minus_box, "minus"), (self.center_box, "center")):
            box.bind("<KeyRelease>", lambda _e, s=side: self.on_edit(s))
            box.bind("<FocusOut>", lambda _e, s=side: self.on_edit(s))
            box.bind("<Return>", lambda _e, s=side: self.on_edit(s))

        self.state = tk.StringVar(value="")
        ttk.Label(row, textvariable=self.state, width=6).pack(side="left", padx=4)

    def values(self) -> tuple[int, int, int]:
        return int(self.plus_box.get()), int(self.minus_box.get()), int(self.center_box.get())

    def on_edit(self, side: str) -> None:
        self._edit_side = side
        if self._job is not None:
            self.app.root.after_cancel(self._job)
        self._job = self.app.root.after(100, self._live)

    def _live(self) -> None:
        self._job = None
        try:
            plus, minus, center = self.values()
        except ValueError:
            return
        if not all(80 <= v <= 600 for v in (plus, minus, center)):
            return
        self.app.calib[self.ch] = (plus, minus, center)
        save_calib(self.app.calib)
        if self.swing_thread and self.swing_thread.is_alive():
            return
        self.app.send(f"C {self.ch} {plus} {minus} {center}\n")
        mode = {"plus": 1, "minus": 2, "center": 3}[self._edit_side]
        self.app.send(f"W {self.ch} {mode}\n")
        self.state.set(str({"plus": plus, "minus": minus, "center": center}[self._edit_side]))

    def push_calib(self) -> None:
        try:
            plus, minus, center = self.values()
        except ValueError:
            return
        self.app.calib[self.ch] = (plus, minus, center)
        save_calib(self.app.calib)
        self.app.send(f"C {self.ch} {plus} {minus} {center}\n")

    def go_plus(self) -> None:
        self.stop_swing()
        self.push_calib()
        self.app.send(f"W {self.ch} 1\n")
        self.state.set("+")

    def go_minus(self) -> None:
        self.stop_swing()
        self.push_calib()
        self.app.send(f"W {self.ch} 2\n")
        self.state.set("−")

    def go_center(self) -> None:
        self.stop_swing()
        self.push_calib()
        self.app.send(f"W {self.ch} 3\n")
        self.state.set("0")

    def toggle_swing(self) -> None:
        if self.swing_thread and self.swing_thread.is_alive():
            self.stop_swing()
            return
        if not self.app.ready():
            return
        self.push_calib()
        self.swing_stop.clear()
        self.swing_btn.configure(text="■")
        self.swing_thread = threading.Thread(target=self._swing_loop, daemon=True)
        self.swing_thread.start()

    def stop_swing(self) -> None:
        self.swing_stop.set()
        self.app.root.after(0, lambda: self.swing_btn.configure(text="↔"))

    def _swing_loop(self) -> None:
        pos = 1
        while not self.swing_stop.is_set():
            plus, minus, center = self.values()
            self.app.send(f"C {self.ch} {plus} {minus} {center}\n")
            time.sleep(0.05)
            self.app.send(f"W {self.ch} {pos}\n")
            self.app.root.after(0, self.state.set, "+" if pos == 1 else "−")
            pos = 2 if pos == 1 else 1
            for _ in range(22):
                if self.swing_stop.is_set():
                    break
                time.sleep(0.1)
        self.app.root.after(0, lambda: self.swing_btn.configure(text="↔"))
        self.app.root.after(0, self.state.set, "")


class App:
    def __init__(self, root: tk.Tk) -> None:
        self.root = root
        self.root.title("АКЖТ + пост — 16 серво (из Word + бэкап)")
        self.root.geometry("720x620")
        self.ser: serial.Serial | None = None
        self.calib = load_calib()
        self.rows: list[ChannelRow] = []
        self._reader_stop = threading.Event()
        self._writer_stop = threading.Event()
        self._ack = threading.Event()
        self._tx: queue.Queue[str] = queue.Queue()
        self._bulk_stop = threading.Event()

        top = ttk.Frame(root, padding=6)
        top.pack(fill="x")
        ttk.Label(top, text="COM").pack(side="left")
        self.port_var = tk.StringVar(value=guess_port())
        self.port_box = ttk.Combobox(top, textvariable=self.port_var, width=34, values=list_com())
        self.port_box.pack(side="left", padx=3)
        ttk.Button(top, text="↻", width=3, command=self.refresh_ports).pack(side="left")
        ttk.Button(top, text="Подключить", command=self.connect).pack(side="left", padx=6)
        ttk.Button(top, text="Отключить", command=self.disconnect).pack(side="left")
        self.status = tk.StringVar(value="нет связи")
        ttk.Label(top, textvariable=self.status).pack(side="left", padx=8)
        # [ДОБАВЛЕНО 01.12.2026] что ответила плата: прошивка, шилд серво — или что она молчит
        self.board = tk.StringVar(value="Плата не подключена. Выберите USB-порт платы и нажмите «Подключить».")
        self.board_lbl = tk.Label(root, textvariable=self.board, anchor="w", justify="left", padx=8, pady=3,
                                  font=("Segoe UI", 10, "bold"), fg="#555")
        self.board_lbl.pack(fill="x")
        self.firmware = ""
        self.shield = None
        self.heard = False

        bulk = ttk.Frame(root, padding=(6, 0))
        bulk.pack(fill="x")
        ttk.Button(bulk, text="Все занятые → ПЛЮС", command=self.all_plus).pack(side="left", padx=3)
        ttk.Button(bulk, text="Все занятые → МИНУС", command=self.all_minus).pack(side="left", padx=3)
        ttk.Button(bulk, text="Стоп массового", command=lambda: self._bulk_stop.set()).pack(side="left", padx=3)
        ttk.Button(bulk, text="Тест I", command=lambda: self.send("I\n")).pack(side="left", padx=8)

        ttk.Label(
            root,
            padding=(6, 2),
            text="Жирные — по Word заняты. Числа = калибровка из бэкапа платы. Прошивка: AKZHT_Servo.ino",
        ).pack(fill="x")

        box = ttk.LabelFrame(root, text="Все 16 каналов шилда", padding=4)
        box.pack(fill="both", expand=True, padx=6, pady=4)
        for ch, name, plus, minus, center in CHANNELS:
            saved = self.calib.get(ch, (plus, minus, center))
            self.rows.append(ChannelRow(box, self, ch, name, saved[0], saved[1], saved[2]))

        logf = ttk.LabelFrame(root, text="Порт", padding=4)
        logf.pack(fill="x", padx=6, pady=4)
        self.log = tk.Text(logf, height=5, wrap="word")
        self.log.pack(fill="both", expand=True)
        self.root.protocol("WM_DELETE_WINDOW", self.on_close)

    def refresh_ports(self) -> None:
        names = list_com()
        self.port_box["values"] = names
        if names and self.port_var.get() not in names:
            self.port_var.set(guess_port() or names[0])

    def set_board(self, text: str, color: str) -> None:
        self.board.set(text)
        self.board_lbl.configure(fg=color)

    def on_line(self, line: str) -> None:
        """[ДОБАВЛЕНО 01.12.2026] Разбор ответа платы: какая прошивка, есть ли шилд серво."""
        self.heard = True
        if line.startswith("SYSTEM: AKZHT_SERVO_TEST"):
            self.firmware = "test"
        elif line.startswith("SYSTEM: AKZHT KERNEL"):
            self.firmware = "station"
        elif line.startswith("SYSTEM:"):
            self.firmware = "other:" + line[7:].strip()
        if line.startswith("SERVO_SHIELD_OK") or line == "SHIELD OK":
            self.shield = True
        elif line.startswith("SERVO_SHIELD_FAIL") or line == "SHIELD FAIL" or line.startswith("ERR_NO_SHIELD"):
            self.shield = False
        self.show_board()

    def show_board(self) -> None:
        if self.ser is None:
            return
        if not self.heard:
            self.set_board("Плата пока молчит…", "#555")
            return
        if self.shield is False:
            self.set_board("Плата отвечает, но ШИЛД СЕРВО (PCA9685, адрес 0x40) НЕ НАЙДЕН — серво двигаться не будут.\n"
                           "Проверьте: шилд надет / провода SDA→A4, SCL→A5, GND, 5V; отдельное питание серво на V+ шилда.", "#c00000")
            return
        fw = {"test": "тестовая прошивка AKZHT_Servo", "station": "станционная прошивка АКЖТ (работают «+» и «−», «0» — нет)"}
        name = fw.get(self.firmware) or (("другая прошивка: " + self.firmware[6:]) if self.firmware.startswith("other:") else "прошивка не назвалась")
        if self.firmware.startswith("other:"):
            self.set_board(f"Плата отвечает, но на ней {name}. Прошейте arduino\\AKZHT_Servo\\AKZHT_Servo.ino.", "#c00000")
        elif self.shield:
            self.set_board(f"Плата отвечает: {name}, шилд серво найден. Можно двигать.", "#007000")
        else:
            self.set_board(f"Плата отвечает: {name}.", "#555")

    def check_answer(self, port: str) -> None:
        """Через 3 с после подключения: плата так и не ответила — скорее всего, не тот порт или не та прошивка."""
        if self.ser is None or self.heard:
            return
        self.send("S\n")
        self.root.after(1500, lambda: self.ser is not None and not self.heard and self.set_board(
            f"На порту {port} НИКТО НЕ ОТВЕЧАЕТ. Это не тот порт (Bluetooth?) или плата не прошита.\n"
            "Выберите порт платы (USB, обычно «CH340» или «Устройство с последовательным интерфейсом USB») "
            "и прошейте AKZHT_Servo.ino.", "#c00000"))

    def write(self, text: str) -> None:
        self.log.insert("end", text + "\n")
        self.log.see("end")

    def ready(self) -> bool:
        if self.ser is None or not self.ser.is_open:
            messagebox.showwarning("COM", "Подключи плату. Монитор порта закрой.")
            return False
        return True

    def send(self, text: str) -> None:
        if self.ser is None or not self.ser.is_open:
            return
        self._tx.put(text)

    def all_plus(self) -> None:
        self._run_bulk(1)

    def all_minus(self) -> None:
        self._run_bulk(2)

    def _run_bulk(self, mode: int) -> None:
        if not self.ready():
            return
        self._bulk_stop.set()
        stop = threading.Event()
        self._bulk_stop = stop

        def work() -> None:
            for row in self.rows:
                if stop.is_set():
                    break
                if not row.wired:
                    continue
                row.push_calib()
                time.sleep(0.04)
                self.send(f"W {row.ch} {mode}\n")
                self.root.after(0, row.state.set, "+" if mode == 1 else "−")
                for _ in range(22):
                    if stop.is_set():
                        break
                    time.sleep(0.1)

        threading.Thread(target=work, daemon=True).start()

    def _writer(self, stop: threading.Event, ack: threading.Event, tx: queue.Queue[str]) -> None:
        while not stop.is_set():
            try:
                text = tx.get(timeout=0.2)
            except queue.Empty:
                continue
            if stop.is_set() or self.ser is None or not self.ser.is_open:
                break
            try:
                if text.startswith("C "):
                    ack.clear()
                self.ser.write(text.encode("ascii"))
                self.root.after(0, self.write, "PC  " + text.strip())
                if text.startswith("C "):
                    ack.wait(1.5)
            except Exception as e:
                self.root.after(0, self.write, f"ошибка: {e}")
                break

    def connect(self) -> None:
        self.disconnect()
        try:
            port = port_name(self.port_var.get())
            if not port:
                messagebox.showwarning("COM", "Порт платы не найден. Подключите Arduino по USB и нажмите ↻.")
                return
            self.firmware, self.shield, self.heard = "", None, False
            self.ser = serial.Serial(port, BAUD, timeout=0.3, write_timeout=1)
            time.sleep(2.0)   # плата перезагружается при открытии порта
            self.status.set(port)
            self.write("открыт " + port)
            self.show_board()
            self.root.after(3000, lambda: self.check_answer(port))
            self._reader_stop = threading.Event()
            self._writer_stop = threading.Event()
            self._ack = threading.Event()
            self._tx = queue.Queue()
            threading.Thread(target=self.reader, args=(self._reader_stop, self._ack), daemon=True).start()
            threading.Thread(target=self._writer, args=(self._writer_stop, self._ack, self._tx), daemon=True).start()
            for row in self.rows:
                if row.wired:
                    row.push_calib()
                    time.sleep(0.03)
        except Exception as e:
            self.ser = None
            self.status.set("нет связи")
            busy = "PermissionError" in repr(e) or "Отказано" in str(e) or "denied" in str(e).lower()
            messagebox.showerror("COM", ("Порт занят другой программой — закройте Station.exe, Arduino IDE (монитор порта).\n\n" if busy else "") + str(e))

    def disconnect(self) -> None:
        self._bulk_stop.set()
        for row in self.rows:
            row.stop_swing()
        self._writer_stop.set()
        self._ack.set()
        self._reader_stop.set()
        if self.ser is not None:
            try:
                self.ser.close()
            except Exception:
                pass
        self.ser = None
        self.status.set("нет связи")
        if hasattr(self, "board"):
            self.set_board("Плата не подключена.", "#555")

    def reader(self, stop: threading.Event, ack: threading.Event) -> None:
        while not stop.is_set() and self.ser is not None:
            try:
                line = self.ser.readline().decode("utf-8", errors="ignore").strip()
            except Exception:
                break
            if line.startswith("ACK_C") or line.startswith("ERR_C"):
                ack.set()
            if line:
                self.root.after(0, self.write, "UNO " + line)
                self.root.after(0, self.on_line, line)

    def on_close(self) -> None:
        self.disconnect()
        self.root.destroy()


if __name__ == "__main__":
    root = tk.Tk()
    App(root)
    root.mainloop()
