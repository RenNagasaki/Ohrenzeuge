"use strict";

/* Ohrenzeuge – Online-Raum (SPEC 17.3–17.6, Schritte 10b/10c), ohne DOM: Raumcode und Beitrittslink, Anzeigename,
   Einstellungen mit Auswahlwerten, Texte für Lobby und Spiel und der Plan, wann ein Gerät den gezogenen Song startet. Entscheiden tut der Server (RoomManager); hier steht nur,
   was die Oberfläche vorher prüfen oder anzeigen muss. Im Browser als window.OzRooms, in Node per require(). */

(function (root) {
  const ALPHABET = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";   // wie RoomCode.Alphabet: ohne I, O, 0, 1
  const CODE_LENGTH = 4;
  const MAX_NAME = 20;

  // Standards aus SPEC 17.6; Schlüssel wie RoomSettings im Backend (camelCase über SignalR).
  const DEFAULT_SETTINGS = Object.freeze({
    target: 10, turnSeconds: 90, challengeSeconds: 15, startChips: 2, maxChips: 5,
    buyCard: true, bonus: true, autoPlay: true, alwaysPreview: false,
  });

  const range = (from, to, step = 1) => Array.from({ length: Math.floor((to - from) / step) + 1 }, (_, i) => from + i * step);

  // Auswahlwerte der Zahlen-Einstellungen (die Grenzen prüft der Server noch einmal).
  const SETTING_CHOICES = Object.freeze({
    target: range(5, 15),
    turnSeconds: [0, 60, 90, 120],
    challengeSeconds: range(10, 30, 5),
    startChips: range(0, 5),
    maxChips: range(3, 10),
  });

  const SECONDS = new Set(["turnSeconds", "challengeSeconds"]);

  // Startsignal (SPEC 17.5): Liegt der gemeinsame Start länger als das zurück (Wiederbeitritt, Neuladen), startet das
  // Gerät nicht mehr von selbst, sondern zeigt „Hören“. Kommt nach einem Start ohne Tipp so lange kein Ton, gilt
  // der Start als verweigert (iOS) und das Gerät zeigt ebenfalls „Hören“. Auf dem iPhone dauert der Start 2–3 s.
  const LATE_MS = 10000;
  const AUTOPLAY_TIMEOUT_MS = 6000;
  const STOPPED = -1;   // lastSeq, nachdem „stop“ umgesetzt ist (Stapel leer)

  // Text einer Auswahl: Sekunden mit Einheit, Zugfrist 0 = „aus“.
  function choiceLabel(key, value) {
    if (key === "turnSeconds" && value === 0) return "aus";
    return SECONDS.has(key) ? `${value} s` : String(value);
  }

  // Raumcode aus Eingabe, Beitrittslink oder Pfad /r/{code}; Groß- und Kleinschreibung und Leerraum egal.
  // null, wenn es kein gültiger Code sein kann.
  function parseRoomCode(text) {
    if (typeof text !== "string") return null;
    let raw = text.trim();
    const link = raw.match(/(?:^|\/)r\/([^/?#]*)\/?(?:[?#].*)?$/i);
    if (link) raw = link[1];
    const code = raw.replace(/[\s-]/g, "").toUpperCase();
    if (code.length !== CODE_LENGTH || [...code].some((c) => !ALPHABET.includes(c))) return null;
    return code;
  }

  // Ist der Pfad ein Beitrittslink (auch ein kaputter)?
  const isRoomPath = (pathname) => /^\/r(\/|$)/.test(pathname || "");

  const roomLink = (origin, code) => `${String(origin).replace(/\/+$/, "")}/r/${code}`;

  // Wie RoomManager.NormalizeName: Leerraum gekürzt, 1–20 Zeichen (ein Emoji zählt als eins), keine Steuerzeichen.
  function normalizeName(name) {
    const trimmed = String(name == null ? "" : name).normalize("NFC").split(/\s+/).filter(Boolean).join(" ");
    if (!trimmed || /\p{Cc}/u.test(trimmed)) return null;
    return graphemeCount(trimmed) <= MAX_NAME ? trimmed : null;
  }

  function graphemeCount(text) {
    if (typeof Intl === "object" && Intl.Segmenter) return [...new Intl.Segmenter("de", { granularity: "grapheme" }).segment(text)].length;
    return [...text].length;
  }

  // Eingaben des Formulars (Texte aus <select>, Häkchen) → Einstellungen; Unbekanntes fällt auf den Standard zurück.
  function readSettings(values) {
    const result = { ...DEFAULT_SETTINGS };
    for (const key of Object.keys(SETTING_CHOICES)) {
      const n = Number(values && values[key]);
      if (SETTING_CHOICES[key].includes(n)) result[key] = n;
    }
    for (const key of ["buyCard", "bonus", "autoPlay", "alwaysPreview"]) {
      if (values && typeof values[key] === "boolean") result[key] = values[key];
    }
    return result;
  }

  // Kurzfassung der Regeln für die Lobby, eine Zeile je Punkt.
  function settingsSummary(s) {
    const lines = [
      `Ziel: ${s.target} Karten in der Zeitleiste`,
      s.turnSeconds ? `Zugfrist: ${s.turnSeconds} s` : "Keine Zugfrist",
      `Anzweifeln: ${s.challengeSeconds} s`,
      `Chips: ${s.startChips} zu Beginn, höchstens ${s.maxChips}`,
    ];
    if (s.buyCard) lines.push("Karte kaufen für 3 Chips");
    if (s.bonus) lines.push("Bonus-Chip für Titel und Interpret");
    lines.push(s.autoPlay ? "Song startet sofort auf allen Geräten" : "Jedes Gerät startet den Song mit „Hören“");
    if (s.alwaysPreview) lines.push("Nur 30-Sekunden-Vorschau");
    return lines;
  }

  // Zeile unter der Spielerliste.
  function lobbyStatus(room) {
    const n = room.players.length;
    const seats = `${n} von ${room.maxPlayers} Plätzen belegt.`;
    const missing = room.minPlayers - n;
    if (missing > 0) return `${seats} Es fehlt noch ${missing === 1 ? "mindestens ein Spieler" : `mindestens ${missing} Spieler`}.`;
    const away = room.players.filter((p) => !p.connected).length;
    return away ? `${seats} ${away === 1 ? "Ein Spieler ist" : `${away} Spieler sind`} gerade getrennt.` : seats;
  }

  // „812 von 1.028 Karten spielbar“ beim Eröffnen (SPEC 17.6).
  function playableLine(edition) {
    const fmt = (n) => n.toLocaleString("de-DE");
    return `${fmt(edition.playableCount || 0)} von ${fmt(edition.cardCount)} Karten spielbar`;
  }

  // Warum das Gerät nicht (mehr) im Raum ist.
  function goneText(reason, code) {
    switch (reason) {
      case "kicked": return `Der Spielleiter hat dich aus dem Raum ${code} entfernt.`;
      case "elsewhere": return `Du bist dem Raum ${code} in einem anderen Fenster beigetreten. Hier bist du nicht mehr dabei.`;
      case "idle": return `Der Raum ${code} wurde nach 30 Minuten ohne Aktivität beendet.`;
      case "lifetime": return `Der Raum ${code} wurde nach 6 Stunden beendet.`;
      case "unknown-room": return `Den Raum ${code} gibt es nicht mehr.`;
      case "unknown-seat": return `Dein Platz im Raum ${code} ist nicht mehr frei. Du kannst neu beitreten.`;
      default: return `Der Raum ${code} ist beendet.`;
    }
  }

  // Abstand Serveruhr − Geräteuhr aus serverTime eines Stands; die Laufzeit der Nachricht fällt dabei unter den Tisch
  // (grober Start genügt, SPEC 17.2).
  const clockOffset = (serverTime, receivedAt) => (Number.isFinite(serverTime) ? serverTime - receivedAt : 0);

  // Was das Gerät mit dem gezogenen Song tun soll.
  //  "keep":  dieselbe Ziehung wie bisher (Stand hat sich nur sonst geändert)
  //  "stop":  keine Karte (Stapel leer); danach lastSeq = STOPPED, damit es bei „keep“ bleibt
  //  "queue": neue Karte vorbereiten; auto = beim Startsignal selbst losspielen (nach delay ms), sonst Knopf „Hören“.
  //           late = der Start ist schon länger vorbei (deshalb Knopf statt Selbststart).
  function playPlan({ lastSeq, draw, autoPlay, offset = 0, now }) {
    if (!draw) return { action: lastSeq === STOPPED ? "keep" : "stop" };
    if (draw.seq === lastSeq) return { action: "keep" };
    const delay = draw.startsAt - offset - now;
    if (-delay > LATE_MS) return { action: "queue", auto: false, late: true, delay: 0 };
    return { action: "queue", auto: !!autoPlay, late: false, delay: Math.max(0, delay) };
  }

  const playerName = (room, id) => (room.players.find((p) => p.id === id) || { name: "Ein Spieler" }).name;

  // Zeile über dem Ticket im Spiel.
  function turnText(room, me) {
    const game = room.game;
    if (!game || !game.turn) return "";
    return game.turn === me ? "Du bist am Zug." : `${playerName(room, game.turn)} ist am Zug.`;
  }

  // Knopf „Spiel starten“: nur der Spielleiter in der Lobby sieht ihn; startbar ab minPlayers.
  function startState(room, me) {
    if (room.state !== "lobby") return { show: false, ok: false };
    if (room.hostId !== me) return { show: false, ok: false, hint: "Der Spielleiter startet das Spiel." };
    const missing = room.minPlayers - room.players.length;
    return missing > 0
      ? { show: true, ok: false, hint: `Zum Starten braucht es mindestens ${room.minPlayers} Spieler.` }
      : { show: true, ok: true, hint: "" };
  }

  // Spieler in der Reihenfolge des Spiels (in der Lobby in Beitrittsreihenfolge), mit Startkarte und „am Zug“.
  function seatingOrder(room) {
    const game = room.game;
    if (!game) return room.players.map((player) => ({ player, startCard: null, isTurn: false }));
    const byId = new Map(room.players.map((p) => [p.id, p]));
    const cards = new Map(game.startCards.map((c) => [c.playerId, c]));
    return game.order.filter((id) => byId.has(id))
      .map((id) => ({ player: byId.get(id), startCard: cards.get(id) || null, isTurn: id === game.turn }));
  }

  // Vorschau oder ganzer Song (SPEC 17.2): Im Raum spielen alle die Vorschau, sobald einer nur sie hat, damit alle
  // denselben Ausschnitt hören. Ohne Raum entscheidet allein die Anmeldung.
  const usePreview = (room, authorized) => !authorized || !!(room && room.previewOnly);

  // Hinweis unter der Spielerliste, warum der Raum ganze Songs oder nur die Vorschau spielt.
  function playbackNote(room, me) {
    if (!room.previewOnly) return "Alle hören ganze Songs.";
    if (room.settings && room.settings.alwaysPreview) return "Alle hören die 30-Sekunden-Vorschau (Regel des Raums).";
    const without = room.players.filter((p) => !p.fullSongs);
    const reason = without.length > 1 ? `${without.length} Spieler nicht mit Apple Music verbunden sind`
      : without.length === 1 && without[0].id === me ? "du nicht mit Apple Music verbunden bist"
      : without.length === 1 ? `${without[0].name} nicht mit Apple Music verbunden ist`
      : "noch nicht alle Geräte gemeldet haben";
    return `Alle hören die 30-Sekunden-Vorschau, weil ${reason}.`;
  }

  // Startkarte neben dem Jahr: „Titel – Interpret“ (aufgedeckt, SPEC 17.4).
  const startCardText = (card) => `${card.title} – ${card.artist}`;

  // Gespeicherter Platz aus localStorage; nur mit gültigem Code und Schlüssel.
  function validSeat(stored) {
    if (!stored || typeof stored !== "object") return null;
    const code = parseRoomCode(stored.code);
    return code && typeof stored.key === "string" && stored.key ? { code, key: stored.key, playerId: stored.playerId || null } : null;
  }

  const api = {
    ALPHABET, CODE_LENGTH, MAX_NAME, DEFAULT_SETTINGS, SETTING_CHOICES, LATE_MS, AUTOPLAY_TIMEOUT_MS, STOPPED,
    choiceLabel, parseRoomCode, isRoomPath, roomLink, normalizeName, readSettings, settingsSummary, lobbyStatus,
    playableLine, goneText, validSeat, clockOffset, playPlan, turnText, startState, seatingOrder, startCardText,
    usePreview, playbackNote,
  };
  if (typeof module === "object" && module.exports) module.exports = api;
  else root.OzRooms = api;
})(this);
