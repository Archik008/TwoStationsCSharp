package main

import (
	"encoding/json"
	"errors"
	"net/http"
	"sync"
	"time"
	"unicode/utf8"

	"github.com/gorilla/websocket"
)

// =====================================================================
//  ОДНО ПОДКЛЮЧЕНИЕ ПРОГРАММЫ СТАНЦИИ
//  Чтение — в горутине обработчика HTTP, запись — в своей горутине через очередь
//  (gorilla/websocket не разрешает писать из двух горутин сразу).
// =====================================================================

const (
	helloWait   = 10 * time.Second // за сколько надо представиться после подключения
	writeWait   = 5 * time.Second  // сколько ждать отправку одного сообщения
	pongWait    = 30 * time.Second // нет ответа на ping столько времени — связь потеряна
	pingPeriod  = 10 * time.Second // как часто сервер пингует станцию
	maxMsgBytes = 4 << 20          // [1.4] снимки экрана станций для преподавателя
)

var upgrader = websocket.Upgrader{
	ReadBufferSize:  4096,
	WriteBufferSize: 4096,
	// программы станций — не браузер, Origin не присылают; страницу статуса тоже не ограничиваем
	CheckOrigin: func(r *http.Request) bool { return true },
}

type Client struct {
	hub     *Hub
	conn    *websocket.Conn
	addr    string
	station string
	room    string // [1.6] комната ("" — общая)
	pc      string // [1.6] имя компьютера
	global  bool   // [1.6] наблюдатель всех комнат

	send      chan []byte
	done      chan struct{}
	closeOnce sync.Once
	kickMsg   string
}

// key — [1.6] станция этого подключения на сервере (комната + имя).
func (c *Client) key() stationKey { return stationKey{c.room, c.station} }

// ServeWS — обработчик /ws.
func ServeWS(hub *Hub, w http.ResponseWriter, r *http.Request) {
	conn, err := upgrader.Upgrade(w, r, nil)
	if err != nil {
		logf("не удалось открыть WebSocket с %s: %v", r.RemoteAddr, err)
		return
	}
	c := &Client{
		hub:  hub,
		conn: conn,
		addr: r.RemoteAddr,
		send: make(chan []byte, sendBufferSize),
		done: make(chan struct{}),
	}
	conn.SetReadLimit(maxMsgBytes)
	go c.writePump()

	hello, err := c.readHello()
	if err != nil {
		logf("%s: отказ — %v", c.addr, err)
		c.SendJSON(ErrorMessage{Type: TypeError, Message: err.Error()})
		c.Kick(err.Error())
		return
	}
	c.station = hello.Station
	c.room, c.pc, c.global = hello.Room, hello.PC, hello.Global
	hub.Register(c, hello.Name)
	reason := c.readLoop()
	hub.Unregister(c, reason)
	c.Kick(reason)
}

func (c *Client) readHello() (*InMessage, error) {
	c.conn.SetReadDeadline(time.Now().Add(helloWait))
	var m InMessage
	if _, err := c.readJSON(&m); err != nil {
		return nil, errf("не получено приветствие hello: %v", err)
	}
	if m.Type != TypeHello {
		return nil, errf("первым сообщением должно быть hello, пришло %q", m.Type)
	}
	if !stationIDRe.MatchString(m.Station) {
		return nil, errf("неправильное имя станции %q (латиница a-z, цифры, - и _, до 32 символов)", m.Station)
	}
	if utf8.RuneCountInString(m.Name) > maxNameLen {
		return nil, errors.New(T("слишком длинное name"))
	}
	if m.Name == "" {
		m.Name = m.Station
	}
	// [1.6] комната и компьютер
	if m.Room != "" && !stationIDRe.MatchString(m.Room) {
		return nil, errf("неправильное имя комнаты %q (латиница a-z, цифры, - и _, до 32 символов)", m.Room)
	}
	if m.Global && m.Room != "" {
		return nil, errors.New(T("наблюдатель (global) видит все комнаты — room указывать не нужно"))
	}
	if utf8.RuneCountInString(m.PC) > maxNameLen {
		return nil, errors.New(T("слишком длинное pc"))
	}
	return &m, nil
}

// readLoop — читает сообщения до обрыва. Возвращает причину закрытия (для журнала).
func (c *Client) readLoop() string {
	c.conn.SetReadDeadline(time.Now().Add(pongWait))
	c.conn.SetPongHandler(func(string) error {
		c.conn.SetReadDeadline(time.Now().Add(pongWait))
		return nil
	})
	for {
		var m InMessage
		raw, err := c.readJSON(&m)
		if err != nil {
			var se *syntaxError
			if errors.As(err, &se) {
				c.SendJSON(ErrorMessage{Type: TypeError, Message: se.Error()})
				continue
			}
			return closeReason(err)
		}
		// любое сообщение от станции — тоже признак живой связи
		c.conn.SetReadDeadline(time.Now().Add(pongWait))

		switch m.Type {
		case TypeSignals:
			extra, err := extraFields(raw)
			if err == nil {
				err = validateState(m.Signals, m.Lines, m.Sections)
			}
			if err != nil {
				c.SendJSON(ErrorMessage{Type: TypeError, Message: err.Error()})
				continue
			}
			c.hub.UpdateState(c, m.Signals, m.Lines, m.Sections, extra)
		case TypeEvent:
			if err := validateEvent(c, &m); err != nil {
				c.SendJSON(ErrorMessage{Type: TypeError, Message: err.Error()})
				continue
			}
			if err := c.hub.Forward(c, m.To, m.Room, m.Data); err != nil {
				c.SendJSON(ErrorMessage{Type: TypeError, Message: err.Error()})
			}
		case TypePing:
			c.Send(pongMessage)
		case TypeHello:
			c.SendJSON(ErrorMessage{Type: TypeError, Message: T("hello уже был")})
		default:
			c.SendJSON(ErrorMessage{Type: TypeError, Message: Tf("неизвестный тип сообщения %q", m.Type)})
		}
	}
}

var pongMessage = []byte(`{"type":"pong"}`)

type syntaxError struct{ err error }

func (e *syntaxError) Error() string { return Tf("неправильный JSON: %s", e.err.Error()) }

// readJSON — прочитать одно текстовое сообщение. Ошибка разбора JSON — *syntaxError (связь при этом жива).
func (c *Client) readJSON(v any) ([]byte, error) {
	_, data, err := c.conn.ReadMessage()
	if err != nil {
		return nil, err
	}
	if err := json.Unmarshal(data, v); err != nil {
		return nil, &syntaxError{err}
	}
	return data, nil
}

func validateState(sig map[string]string, lines map[string]LineState, sections map[string]bool) error {
	if len(sig) > maxSignals {
		return errf("слишком много светофоров в снимке: %d (не больше %d)", len(sig), maxSignals)
	}
	for k, v := range sig {
		if k == "" || utf8.RuneCountInString(k) > maxNameLen || utf8.RuneCountInString(v) > maxNameLen {
			return errf("неправильная запись светофора %q=%q", k, v)
		}
	}
	if len(lines) > maxLines {
		return errf("слишком много перегонов в снимке: %d (не больше %d)", len(lines), maxLines)
	}
	for k, l := range lines {
		if k == "" || utf8.RuneCountInString(k) > maxNameLen || (l.Dir != "Right" && l.Dir != "Left") || l.Ver < 0 {
			return errf("неправильная запись перегона %q: dir=%q ver=%d (dir — Right или Left)", k, l.Dir, l.Ver)
		}
	}
	if len(sections) > maxSignals {
		return errf("слишком много участков в снимке: %d (не больше %d)", len(sections), maxSignals)
	}
	for k := range sections {
		if k == "" || utf8.RuneCountInString(k) > maxNameLen {
			return errf("неправильное имя участка %q", k)
		}
	}
	return nil
}

func validateEvent(c *Client, m *InMessage) error {
	if !stationIDRe.MatchString(m.To) {
		return errf("event: неправильный адресат %q", m.To)
	}
	if m.Room != "" && !stationIDRe.MatchString(m.Room) {
		return errf("event: неправильная комната %q", m.Room)
	}
	target := c.room // [1.6] станция пишет в свою комнату, наблюдатель — в названную
	if c.global {
		target = m.Room
	}
	if m.To == c.station && target == c.room {
		return errors.New(T("event: нельзя отправить самому себе"))
	}
	if len(m.Data) == 0 || len(m.Data) > maxEventBytes || m.Data[0] != '{' {
		return errf("event: data должен быть JSON-объектом не длиннее %d байт", maxEventBytes)
	}
	return nil
}

func closeReason(err error) string {
	var ce *websocket.CloseError
	if errors.As(err, &ce) {
		if ce.Text != "" {
			return Tf("станция закрыла связь: %s", ce.Text)
		}
		return Tf("станция закрыла связь (код %d)", ce.Code)
	}
	var ne interface{ Timeout() bool }
	if errors.As(err, &ne) && ne.Timeout() {
		return Tf("нет ответа больше %d с", int(pongWait.Seconds()))
	}
	return Tf("обрыв связи: %s", err.Error())
}

// Send — поставить готовое сообщение в очередь. Никогда не ждёт: если станция не успевает
// принимать (очередь полна), подключение закрывается — программа переподключится и получит свежее состояние.
func (c *Client) Send(data []byte) {
	select {
	case <-c.done:
	case c.send <- data:
	default:
		c.Kick(T("станция не успевает принимать сообщения"))
	}
}

func (c *Client) SendJSON(v any) {
	data, err := json.Marshal(v)
	if err != nil {
		logf("ошибка JSON: %v", err)
		return
	}
	c.Send(data)
}

// Kick — закрыть подключение (можно вызывать сколько угодно раз и из любой горутины).
func (c *Client) Kick(reason string) {
	c.closeOnce.Do(func() {
		c.kickMsg = reason
		close(c.done)
	})
}

func (c *Client) writePump() {
	ticker := time.NewTicker(pingPeriod)
	defer func() {
		ticker.Stop()
		c.conn.Close()
	}()
	for {
		select {
		case data := <-c.send:
			c.conn.SetWriteDeadline(time.Now().Add(writeWait))
			if err := c.conn.WriteMessage(websocket.TextMessage, data); err != nil {
				c.Kick(Tf("ошибка отправки: %s", err.Error()))
				return
			}
		case <-ticker.C:
			c.conn.SetWriteDeadline(time.Now().Add(writeWait))
			if err := c.conn.WriteMessage(websocket.PingMessage, nil); err != nil {
				c.Kick(Tf("ошибка отправки ping: %s", err.Error()))
				return
			}
		case <-c.done:
			// дописать то, что уже в очереди (например, сообщение об ошибке), и закрыть
			for {
				select {
				case data := <-c.send:
					c.conn.SetWriteDeadline(time.Now().Add(writeWait))
					if c.conn.WriteMessage(websocket.TextMessage, data) != nil {
						return
					}
					continue
				default:
				}
				break
			}
			reason := c.kickMsg
			if len(reason) > 120 { // close-фрейм не длиннее 125 байт
				reason = reason[:120]
			}
			for !utf8.ValidString(reason) {
				reason = reason[:len(reason)-1]
			}
			c.conn.WriteControl(websocket.CloseMessage,
				websocket.FormatCloseMessage(websocket.CloseNormalClosure, reason),
				time.Now().Add(writeWait))
			return
		}
	}
}

// knownFields — поля снимка, которые сервер разбирает сам; остальные пересылаются как есть.
var knownFields = map[string]bool{"type": true, "station": true, "name": true, "signals": true, "lines": true,
	"sections": true, "to": true, "data": true, "online": true, "updated": true,
	"room": true, "pc": true, "global": true} // [1.6]

// extraFields — [ДОБАВЛЕНО 12.10.2026] поля снимка, которых сервер не знает (например, "routes"):
// он их не разбирает, а пересылает другим станциям как есть. Так новые данные не требуют новой версии сервера.
func extraFields(raw []byte) (map[string]json.RawMessage, error) {
	var all map[string]json.RawMessage
	if err := json.Unmarshal(raw, &all); err != nil {
		return nil, errf("неправильный JSON: %v", err)
	}
	extra := map[string]json.RawMessage{}
	for k, v := range all {
		if knownFields[k] {
			continue
		}
		if !stationIDRe.MatchString(k) {
			return nil, errf("неправильное имя поля %q (латиница a-z, цифры, - и _)", k)
		}
		extra[k] = v
	}
	if len(extra) > maxExtraFields {
		return nil, errf("слишком много дополнительных полей: %d (не больше %d)", len(extra), maxExtraFields)
	}
	return extra, nil
}
