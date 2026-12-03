package main

import (
	"bytes"
	"encoding/json"
	"maps"
	"regexp"
	"slices"
	"sync"
	"time"
)

// =====================================================================
//  ХАБ: кто подключён и последнее состояние каждой станции.
//  Станция присылает своё состояние → хаб запоминает и рассылает всем остальным.
//  Разовые сообщения (event) хаб передаёт одной станции, не запоминая.
//
//  [ДОБАВЛЕНО 26.11.2026, 1.6] КОМНАТЫ — сколько угодно компьютеров с одной и той же станцией.
//  Комната — одно рабочее место класса: одна станция или пара АКЖТ + Алгабас. Станция называет
//  свою комнату в hello ("room"). Внутри комнаты всё как раньше: имена станций те же (akzht, algabas),
//  станции видят только своих соседей по комнате. Две одинаковые станции в разных комнатах друг
//  другу не мешают. Без room — общая комната "" (так работали все версии до 1.6).
//  «Наблюдатель» (hello "global":true — преподаватель, ДНЦ) видит станции всех комнат и виден им всем;
//  в его state и event указано, из какой комнаты станция ("room").
// =====================================================================

var stationIDRe = regexp.MustCompile(`^[a-z0-9_-]{1,32}$`)

const (
	maxSignals     = 64           // светофоров в одном снимке
	maxLines       = 16           // перегонов в одном снимке
	maxNameLen     = 64           // длина имени светофора / показания / станции / ПК
	maxEventBytes  = 4<<20 - 1024 // [1.4] размер data в event: снимки экрана и результаты занятий
	maxExtraFields = 16           // дополнительных (незнакомых серверу) полей в снимке
	sendBufferSize = 256          // сообщений в очереди на отправку одной станции
)

// stationKey — [1.6] станция на сервере: комната + имя. В разных комнатах имена повторяются.
type stationKey struct{ Room, ID string }

// label — для журнала: «akzht» или «3/akzht».
func (k stationKey) label() string {
	if k.Room == "" {
		return k.ID
	}
	return k.Room + "/" + k.ID
}

// stationState — что известно о станции (живёт и после отключения, чтобы было видно на странице).
type stationState struct {
	ID       string
	Room     string // [1.6] комната ("" — общая)
	PC       string // [1.6] имя компьютера (для людей)
	Global   bool   // [1.6] наблюдатель: видит все комнаты и виден всем
	Name     string
	Online   bool
	Addr     string
	Since    time.Time // когда подключилась / отключилась
	Signals  map[string]string
	Lines    map[string]LineState
	Sections map[string]bool
	Extra    map[string]json.RawMessage // поля снимка, которых сервер не знает (пересылаются как есть)
	Updated  time.Time                  // когда последний раз менялось состояние
	client   *Client
}

func (s *stationState) key() stationKey { return stationKey{s.Room, s.ID} }

// sees — [1.6] получает ли a состояние b: одна комната или кто-то из них наблюдатель.
func sees(a, b *stationState) bool { return a.Global || b.Global || a.Room == b.Room }

type Hub struct {
	mu       sync.Mutex
	stations map[stationKey]*stationState
}

func NewHub() *Hub {
	return &Hub{stations: map[stationKey]*stationState{}}
}

func (s *stationState) message() StateMessage {
	m := StateMessage{
		Type:     TypeState,
		Station:  s.ID,
		Room:     s.Room,
		PC:       s.PC,
		Global:   s.Global,
		Name:     s.Name,
		Online:   s.Online,
		Signals:  maps.Clone(s.Signals),
		Lines:    maps.Clone(s.Lines),
		Sections: maps.Clone(s.Sections),
		Extra:    maps.Clone(s.Extra),
	}
	if m.Signals == nil {
		m.Signals = map[string]string{}
	}
	if m.Lines == nil {
		m.Lines = map[string]LineState{}
	}
	if m.Sections == nil {
		m.Sections = map[string]bool{}
	}
	if !s.Updated.IsZero() {
		m.Updated = s.Updated.Format(time.RFC3339)
	}
	return m
}

// clearLocked — состояние станции больше не действительно (подключилась заново или отключилась).
func (s *stationState) clearLocked() {
	s.Signals = map[string]string{}
	s.Lines = map[string]LineState{}
	s.Sections = map[string]bool{}
	s.Extra = nil
	s.Updated = time.Time{}
}

// sortedKeys — станции по порядку: комната, потом имя.
func (h *Hub) sortedKeys() []stationKey {
	return slices.SortedFunc(maps.Keys(h.stations), func(a, b stationKey) int {
		if a.Room != b.Room {
			if a.Room < b.Room {
				return -1
			}
			return 1
		}
		if a.ID < b.ID {
			return -1
		}
		if a.ID > b.ID {
			return 1
		}
		return 0
	})
}

// Register — станция представилась (hello). Старое подключение той же станции (та же комната и имя) закрывается:
// после обрыва сети программа переподключается раньше, чем сервер заметит, что старое умерло.
func (h *Hub) Register(c *Client, name string) {
	h.mu.Lock()
	defer h.mu.Unlock()

	k := c.key()
	st := h.stations[k]
	if st == nil {
		st = &stationState{ID: c.station, Room: c.room}
		h.stations[k] = st
	}
	if old := st.client; old != nil && old != c {
		logf("[%s] новое подключение с %s — старое (%s) закрыто", k.label(), c.addr, old.addr)
		old.Kick(Tf("станция подключилась заново с %s", c.addr))
	}
	// [1.6] компьютер перешёл в другую комнату — его старая (отключённая) запись там больше не нужна
	if c.pc != "" {
		for ok, o := range h.stations {
			if ok != k && o.client == nil && o.ID == c.station && o.PC == c.pc {
				delete(h.stations, ok)
			}
		}
	}
	st.client = c
	st.Name = name
	st.PC = c.pc
	st.Global = c.global
	st.Online = true
	st.Addr = c.addr
	st.Since = time.Now()
	st.clearLocked() // до первого снимка ничего не знаем

	c.SendJSON(WelcomeMessage{Type: TypeWelcome, Station: c.station, Room: c.room, Server: ServerVersion})
	// новичку — состояние остальных станций, которые он видит
	for _, ok := range h.sortedKeys() {
		if o := h.stations[ok]; o != st && sees(st, o) {
			c.SendJSON(o.message())
		}
	}
	h.broadcastLocked(st)
	if c.global {
		logf("[%s] подключён наблюдатель (все комнаты): %q с %s", k.label(), name, c.addr)
	} else {
		logf("[%s] подключена: %q с %s", k.label(), name, c.addr)
	}
}

// Unregister — подключение закрылось. Если станция уже переподключилась новым соединением — ничего не делаем.
func (h *Hub) Unregister(c *Client, reason string) {
	h.mu.Lock()
	defer h.mu.Unlock()

	st := h.stations[c.key()]
	if st == nil || st.client != c {
		return
	}
	st.client = nil
	st.Online = false
	st.Since = time.Now()
	st.clearLocked() // состояние отключившейся станции больше не действительно
	h.broadcastLocked(st)
	logf("[%s] отключена (%s)", c.key().label(), reason)
}

// UpdateState — новый полный снимок состояния станции (показания и направления перегонов).
func (h *Hub) UpdateState(c *Client, signals map[string]string, lines map[string]LineState, sections map[string]bool,
	extra map[string]json.RawMessage) {
	h.mu.Lock()
	defer h.mu.Unlock()

	st := h.stations[c.key()]
	if st == nil || st.client != c {
		return
	}
	if maps.Equal(st.Signals, signals) && maps.Equal(st.Lines, lines) && maps.Equal(st.Sections, sections) &&
		maps.EqualFunc(st.Extra, extra, func(a, b json.RawMessage) bool { return bytes.Equal(a, b) }) && !st.Updated.IsZero() {
		return // ничего не поменялось — не рассылаем
	}
	if *verbose {
		lbl := c.key().label()
		for id, l := range lines {
			if old, ok := st.Lines[id]; !ok || old != l {
				logf("[%s] перегон %s: направление %s (версия %d)", lbl, id, l.Dir, l.Ver)
			}
		}
		if !maps.Equal(st.Signals, signals) {
			logf("[%s] показания: %s", lbl, formatSignals(signals))
		}
		if !maps.Equal(st.Sections, sections) {
			logf("[%s] занятость: %s", lbl, formatSections(sections))
		}
	}
	st.Signals = maps.Clone(signals)
	st.Lines = maps.Clone(lines)
	st.Sections = maps.Clone(sections)
	st.Extra = maps.Clone(extra)
	st.Updated = time.Now()
	h.broadcastLocked(st)
}

// Forward — передать разовое сообщение станции to. Ошибка — если её нет на связи.
// [1.6] Станция пишет соседу по своей комнате; если там такой нет — наблюдателю с этим именем (teacher, dnc).
// Наблюдатель называет комнату адресата сам (room в event; без room — общая комната).
func (h *Hub) Forward(c *Client, to, room string, data json.RawMessage) error {
	h.mu.Lock()
	defer h.mu.Unlock()

	if !c.global {
		room = c.room
	}
	k := stationKey{room, to}
	st := h.stations[k]
	if (st == nil || st.client == nil) && !c.global {
		if g := h.stations[stationKey{"", to}]; g != nil && g.Global && g.client != nil {
			st = g
		}
	}
	if st == nil || st.client == nil {
		if room != "" {
			return errf("станции %q в комнате %q нет на связи — сообщение не доставлено", to, room)
		}
		return errf("станции %q нет на связи — сообщение не доставлено", to)
	}
	st.client.SendJSON(EventMessage{Type: TypeEvent, From: c.station, Room: c.room, Data: data})
	if *verbose {
		logf("[%s] → [%s]: %s", c.key().label(), st.key().label(), data)
	}
	return nil
}

// broadcastLocked — разослать состояние станции всем остальным подключённым, кто её видит. Вызывать под h.mu.
func (h *Hub) broadcastLocked(st *stationState) {
	msg := st.message()
	data, err := json.Marshal(msg)
	if err != nil {
		logf("ошибка JSON: %v", err)
		return
	}
	for _, other := range h.stations {
		if other != st && other.client != nil && sees(other, st) {
			other.client.Send(data)
		}
	}
}

// Snapshot — копия состояния для страницы статуса.
func (h *Hub) Snapshot() []StationStatus {
	h.mu.Lock()
	defer h.mu.Unlock()

	out := make([]StationStatus, 0, len(h.stations))
	for _, k := range h.sortedKeys() {
		st := h.stations[k]
		s := StationStatus{
			Station:  st.ID,
			Room:     st.Room,
			PC:       st.PC,
			Global:   st.Global,
			Name:     st.Name,
			Online:   st.Online,
			Addr:     st.Addr,
			Since:    st.Since.Format("02.01.2006 15:04:05"),
			Signals:  maps.Clone(st.Signals),
			Lines:    maps.Clone(st.Lines),
			Sections: maps.Clone(st.Sections),
		}
		if !st.Updated.IsZero() {
			s.Updated = st.Updated.Format("15:04:05")
		}
		out = append(out, s)
	}
	return out
}

// StationStatus — строка таблицы на странице статуса (и в /status).
type StationStatus struct {
	Station  string               `json:"station"`
	Room     string               `json:"room,omitempty"`   // [1.6]
	PC       string               `json:"pc,omitempty"`     // [1.6]
	Global   bool                 `json:"global,omitempty"` // [1.6]
	Name     string               `json:"name"`
	Online   bool                 `json:"online"`
	Addr     string               `json:"addr"`
	Since    string               `json:"since"`
	Signals  map[string]string    `json:"signals"`
	Lines    map[string]LineState `json:"lines"`
	Sections map[string]bool      `json:"sections"`
	Updated  string               `json:"updated,omitempty"`
}

func formatSignals(sig map[string]string) string {
	if len(sig) == 0 {
		return "—"
	}
	s := ""
	for _, k := range slices.Sorted(maps.Keys(sig)) {
		if s != "" {
			s += ", "
		}
		s += k + "=" + sig[k]
	}
	return s
}

func formatLines(lines map[string]LineState) string {
	if len(lines) == 0 {
		return "—"
	}
	s := ""
	for _, k := range slices.Sorted(maps.Keys(lines)) {
		if s != "" {
			s += "   "
		}
		arrow := "→"
		if lines[k].Dir == "Left" {
			arrow = "←"
		}
		s += Tf("%s %s (в.%d)", k, arrow, lines[k].Ver)
	}
	return s
}

func formatSections(sec map[string]bool) string {
	if len(sec) == 0 {
		return "—"
	}
	s := ""
	for _, k := range slices.Sorted(maps.Keys(sec)) {
		if s != "" {
			s += "   "
		}
		if sec[k] {
			s += k + T(": ЗАНЯТ")
		} else {
			s += k + T(": свободен")
		}
	}
	return s
}
