"use strict";

// Tests für die Raum-Logik im Frontend (wwwroot/rooms.js, SPEC 17.3/17.6).
// Aufruf: node --test tests/js
const test = require("node:test");
const assert = require("node:assert/strict");
const path = require("node:path");
const Rooms = require(path.join(__dirname, "../../src/Ohrenzeuge.Web/wwwroot/rooms.js"));

test("parseRoomCode: Code, Kleinbuchstaben, Leerraum und Links", () => {
  assert.equal(Rooms.parseRoomCode("AB23"), "AB23");
  assert.equal(Rooms.parseRoomCode(" ab 23 "), "AB23");
  assert.equal(Rooms.parseRoomCode("ab-23"), "AB23");
  assert.equal(Rooms.parseRoomCode("https://ohrenzeuge.example/r/ab23"), "AB23");
  assert.equal(Rooms.parseRoomCode("http://192.168.1.5:5080/r/AB23/?x=1"), "AB23");
  assert.equal(Rooms.parseRoomCode("/r/xy9z"), "XY9Z");
});

test("parseRoomCode: verwechselbare Zeichen, falsche Länge, Kartenlinks", () => {
  for (const bad of ["", "AB2", "AB234", "AB10", "OIAB", "/r/", "/c/kino-serie/42", null, undefined, 42]) {
    assert.equal(Rooms.parseRoomCode(bad), null, String(bad));
  }
});

test("isRoomPath und roomLink", () => {
  assert.ok(Rooms.isRoomPath("/r/AB23"));
  assert.ok(Rooms.isRoomPath("/r"));
  assert.ok(!Rooms.isRoomPath("/c/kino-serie/1"));
  assert.ok(!Rooms.isRoomPath("/rooms"));
  assert.equal(Rooms.roomLink("https://x.example/", "AB23"), "https://x.example/r/AB23");
});

test("normalizeName: wie auf dem Server", () => {
  assert.equal(Rooms.normalizeName("  Anna   Lena "), "Anna Lena");
  assert.equal(Rooms.normalizeName("a".repeat(20)), "a".repeat(20));
  assert.equal(Rooms.normalizeName("a".repeat(21)), null);
  assert.equal(Rooms.normalizeName("a".repeat(19) + "👍🏽"), "a".repeat(19) + "👍🏽");
  assert.equal(Rooms.normalizeName("   "), null);
  assert.equal(Rooms.normalizeName("Anna\u0007"), null);
  assert.equal(Rooms.normalizeName(null), null);
});

test("readSettings: Standard, Texte aus den Auswahlfeldern, ungültige Werte", () => {
  assert.deepEqual(Rooms.readSettings({}), Rooms.DEFAULT_SETTINGS);
  const s = Rooms.readSettings({ target: "12", turnSeconds: "0", challengeSeconds: "45", startChips: "3", maxChips: "x", buyCard: false, autoPlay: "nein" });
  assert.equal(s.target, 12);
  assert.equal(s.turnSeconds, 0);
  assert.equal(s.challengeSeconds, 15);   // 45 gibt es nicht
  assert.equal(s.startChips, 3);
  assert.equal(s.maxChips, 5);
  assert.equal(s.buyCard, false);
  assert.equal(s.autoPlay, true);          // kein Boolean → Standard
});

test("SETTING_CHOICES entsprechen den Spielräumen aus SPEC 17.6", () => {
  assert.deepEqual(Rooms.SETTING_CHOICES.target, [5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15]);
  assert.deepEqual(Rooms.SETTING_CHOICES.challengeSeconds, [10, 15, 20, 25, 30]);
  assert.deepEqual(Rooms.SETTING_CHOICES.maxChips, [3, 4, 5, 6, 7, 8, 9, 10]);
  assert.equal(Rooms.choiceLabel("turnSeconds", 0), "aus");
  assert.equal(Rooms.choiceLabel("turnSeconds", 90), "90 s");
  assert.equal(Rooms.choiceLabel("target", 10), "10");
});

test("settingsSummary: Standard und abgeschaltete Regeln", () => {
  const standard = Rooms.settingsSummary(Rooms.DEFAULT_SETTINGS);
  assert.ok(standard.includes("Zugfrist: 90 s"));
  assert.ok(standard.includes("Karte kaufen für 3 Chips"));
  assert.ok(standard.includes("Song startet sofort auf allen Geräten"));

  const off = Rooms.settingsSummary({ ...Rooms.DEFAULT_SETTINGS, turnSeconds: 0, buyCard: false, bonus: false, autoPlay: false });
  assert.ok(off.includes("Keine Zugfrist"));
  assert.ok(!off.some((l) => l.includes("kaufen") || l.includes("Bonus")));
  assert.ok(off.some((l) => l.includes("„Hören“")));
});

test("lobbyStatus: fehlende Spieler und Getrennte", () => {
  const room = (...connected) => ({ minPlayers: 2, maxPlayers: 8, players: connected.map((c) => ({ connected: c })) });
  assert.equal(Rooms.lobbyStatus(room(true)), "1 von 8 Plätzen belegt. Es fehlt noch mindestens ein Spieler.");
  assert.equal(Rooms.lobbyStatus(room(true, true)), "2 von 8 Plätzen belegt.");
  assert.equal(Rooms.lobbyStatus(room(true, false, true)), "3 von 8 Plätzen belegt. Ein Spieler ist gerade getrennt.");
  assert.equal(Rooms.lobbyStatus(room(false, false)), "2 von 8 Plätzen belegt. 2 Spieler sind gerade getrennt.");
});

test("playableLine", () => {
  assert.equal(Rooms.playableLine({ playableCount: 812, cardCount: 1028 }), "812 von 1.028 Karten spielbar");
  assert.equal(Rooms.playableLine({ cardCount: 3 }), "0 von 3 Karten spielbar");
});

test("validSeat: nur mit gültigem Code und Schlüssel", () => {
  assert.deepEqual(Rooms.validSeat({ code: "ab23", key: "k", playerId: "p" }), { code: "AB23", key: "k", playerId: "p" });
  assert.equal(Rooms.validSeat({ code: "AB23" }), null);
  assert.equal(Rooms.validSeat({ code: "AB1", key: "k" }), null);
  assert.equal(Rooms.validSeat(null), null);
  assert.equal(Rooms.validSeat("AB23"), null);
});

test("goneText nennt den Code", () => {
  assert.match(Rooms.goneText("kicked", "AB23"), /AB23 entfernt/);
  assert.match(Rooms.goneText("idle", "AB23"), /AB23.*30 Minuten/);
  assert.match(Rooms.goneText("etwas", "AB23"), /AB23/);
});
