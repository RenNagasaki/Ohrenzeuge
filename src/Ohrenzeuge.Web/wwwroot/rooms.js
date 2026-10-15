"use strict";

/* Ohrenzeuge – Online-Raum (SPEC 17.3, 17.6, Schritt 10b), ohne DOM: Raumcode und Beitrittslink, Anzeigename,
   Einstellungen mit Auswahlwerten und Texte für die Lobby. Entscheiden tut der Server (RoomManager); hier steht nur,
   was die Oberfläche vorher prüfen oder anzeigen muss. Im Browser als window.OzRooms, in Node per require(). */

(function (root) {
  const ALPHABET = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";   // wie RoomCode.Alphabet: ohne I, O, 0, 1
  const CODE_LENGTH = 4;
  const MAX_NAME = 20;

  // Standards aus SPEC 17.6; Schlüssel wie RoomSettings im Backend (camelCase über SignalR).
  const DEFAULT_SETTINGS = Object.freeze({
    target: 10, turnSeconds: 90, challengeSeconds: 15, startChips: 2, maxChips: 5,
    buyCard: true, bonus: true, autoPlay: true,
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
    for (const key of ["buyCard", "bonus", "autoPlay"]) {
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

  // Gespeicherter Platz aus localStorage; nur mit gültigem Code und Schlüssel.
  function validSeat(stored) {
    if (!stored || typeof stored !== "object") return null;
    const code = parseRoomCode(stored.code);
    return code && typeof stored.key === "string" && stored.key ? { code, key: stored.key, playerId: stored.playerId || null } : null;
  }

  const api = {
    ALPHABET, CODE_LENGTH, MAX_NAME, DEFAULT_SETTINGS, SETTING_CHOICES,
    choiceLabel, parseRoomCode, isRoomPath, roomLink, normalizeName, readSettings, settingsSummary, lobbyStatus,
    playableLine, goneText, validSeat,
  };
  if (typeof module === "object" && module.exports) module.exports = api;
  else root.OzRooms = api;
})(this);
