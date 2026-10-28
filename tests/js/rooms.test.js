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
  assert.deepEqual(Rooms.SETTING_CHOICES.challengeSeconds, [0, 10, 15, 20, 25, 30]);
  assert.deepEqual(Rooms.SETTING_CHOICES.maxChips, [3, 4, 5, 6, 7, 8, 9, 10]);
  assert.equal(Rooms.choiceLabel("challengeSeconds", 15), "15 s");
  assert.equal(Rooms.choiceLabel("target", 10), "10");
  assert.equal(Rooms.choiceLabel("target", 10), "10");
});

test("settingsSummary: Standard und abgeschaltete Regeln", () => {
  const standard = Rooms.settingsSummary(Rooms.DEFAULT_SETTINGS);
  assert.ok(standard.includes("Zugfrist: 90 s"));
  assert.ok(standard.includes("Karte kaufen für 3 Chips"));
  assert.ok(standard.includes("Song startet von selbst, wenn das Gerät des Spielers am Zug das kann"));

  const off = Rooms.settingsSummary({ ...Rooms.DEFAULT_SETTINGS, turnSeconds: 0, buyCard: false, bonus: false, autoPlay: false });
  assert.ok(off.includes("Keine Zugfrist"));
  assert.ok(!off.some((l) => l.includes("kaufen") || l.includes("Bonus")));
  assert.ok(off.includes("Der Spieler am Zug startet jeden Song"));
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
  // Mit Musik-Code zählt playableCount die Dateien mit; ohne bleibt die Zahl der Dateien weg (SPEC 18.2).
  assert.equal(Rooms.playableLine({ playableCount: 900, cardCount: 1028, fileCount: 300 }, true), "900 von 1.028 Karten spielbar (300 als Datei)");
  assert.equal(Rooms.playableLine({ playableCount: 600, cardCount: 1028, fileCount: 300 }, false), "600 von 1.028 Karten spielbar");
  assert.equal(Rooms.playableLine({ playableCount: 6, cardCount: 6, fileCount: 0 }, true), "6 von 6 Karten spielbar");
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

// ---------- Spiel (Schritt 10c) ----------

const draw = (seq, startsAt) => ({ seq, playerId: "b", edition: "kino-serie", card: 42, appleId: "123", startsAt });

test("Uhrabgleich: Mitte des Umlaufs, kürzester Umlauf gilt, nur die letzten Messungen", () => {
  assert.deepEqual(Rooms.clockSample(1000, 5100, 1200), { offset: 4000, rtt: 200 });
  assert.equal(Rooms.bestOffset([]), null);
  // Das beschäftigte Gerät (langer Umlauf) verfälscht nichts.
  const samples = [Rooms.clockSample(0, 4040, 80), Rooms.clockSample(1000, 9000, 4000), Rooms.clockSample(2000, 6010, 2020)];
  assert.equal(Rooms.bestOffset(samples), 4000);
  let kept = [];
  for (let i = 0; i < Rooms.CLOCK_SAMPLES + 3; i++) kept = Rooms.addClockSample(kept, { offset: i, rtt: 100 - i });
  assert.equal(kept.length, Rooms.CLOCK_SAMPLES);
  assert.equal(kept[0].offset, 3);
});

test("clockOffset: Serveruhr minus Geräteuhr, ohne Serverzeit 0", () => {
  assert.equal(Rooms.clockOffset(10500, 10000), 500);
  assert.equal(Rooms.clockOffset(undefined, 10000), 0);
});

test("playPlan: neue Ziehung mit Sofort abspielen startet zum Serverzeitpunkt", () => {
  // Server ist 500 ms voraus: Start um 12000 Serverzeit = 11500 Gerätezeit, jetzt 10000 → 1500 ms warten.
  assert.deepEqual(Rooms.playPlan({ lastSeq: null, draw: draw(1, 12000), autoPlay: true, offset: 500, now: 10000 }),
    { action: "queue", auto: true, late: false, delay: 1500 });
  // Vorbereitung dauert länger als der Vorlauf: sofort.
  assert.equal(Rooms.playPlan({ lastSeq: 1, draw: draw(2, 12000), autoPlay: true, offset: 0, now: 13000 }).delay, 0);
});

test("playPlan: ohne Sofort abspielen und bei spätem Beitritt Knopf „Mithören“", () => {
  assert.deepEqual(Rooms.playPlan({ lastSeq: 1, draw: draw(2, 12000), autoPlay: false, offset: 0, now: 10000 }),
    { action: "queue", auto: false, late: false, delay: 2000 });
  const late = Rooms.playPlan({ lastSeq: null, draw: draw(2, 12000), autoPlay: true, offset: 0, now: 12000 + Rooms.LATE_MS + 1 });
  assert.equal(late.auto, false);
  assert.equal(late.late, true);
  assert.equal(Rooms.playPlan({ lastSeq: null, draw: draw(2, 12000), autoPlay: true, offset: 0, now: 12000 + Rooms.LATE_MS }).auto, true);
});

test("playPlan: gleiche Ziehung bleibt, leerer Stapel stoppt einmal", () => {
  assert.deepEqual(Rooms.playPlan({ lastSeq: 3, draw: draw(3, 0), autoPlay: true, now: 99999 }), { action: "keep" });
  assert.deepEqual(Rooms.playPlan({ lastSeq: 3, draw: null, autoPlay: true, now: 0 }), { action: "stop" });
  assert.deepEqual(Rooms.playPlan({ lastSeq: null, draw: null, autoPlay: true, now: 0 }), { action: "stop" });
  assert.deepEqual(Rooms.playPlan({ lastSeq: Rooms.STOPPED, draw: null, autoPlay: true, now: 0 }), { action: "keep" });
});

const players = [
  { id: "a", name: "Anna", connected: true, isHost: true },
  { id: "b", name: "Ben", connected: true, isHost: false },
  { id: "c", name: "Cleo", connected: false, isHost: false },
];
const lobby = { state: "lobby", hostId: "a", players: players.slice(0, 1), minPlayers: 2, maxPlayers: 8 };
const playing = {
  state: "playing", hostId: "a", players, minPlayers: 2, maxPlayers: 8,
  game: {
    order: ["b", "c", "a"], turn: "b", phase: "guess", cardsLeft: 10, draw: draw(1, 0), deadline: null, reveal: null, result: null,
    timelines: [
      { playerId: "b", cards: [{ edition: "kino-serie", number: 7, year: 1985, title: "Erster", artist: "Band" }] },
      { playerId: "c", cards: [{ edition: "kino-serie", number: 8, year: 1999, title: "Zweiter", artist: "Chor" }] },
      { playerId: "a", cards: [{ edition: "kino-serie", number: 9, year: 2012, title: "Dritter", artist: "Solo" }] },
    ],
  },
};
const withGame = (changes) => ({ ...playing, game: { ...playing.game, ...changes } });

test("startState: nur der Spielleiter in der Lobby, ab zwei Spielern", () => {
  assert.deepEqual(Rooms.startState(lobby, "a"), { show: true, ok: false, hint: "Zum Starten braucht es mindestens 2 Spieler." });
  assert.deepEqual(Rooms.startState({ ...lobby, players: players.slice(0, 2) }, "a"), { show: true, ok: true, hint: "" });
  assert.equal(Rooms.startState({ ...lobby, players: players.slice(0, 2) }, "b").show, false);
  assert.equal(Rooms.startState(playing, "a").show, false);
});

test("turnText und seatingOrder: Reihenfolge des Spiels mit Zeitleisten", () => {
  assert.equal(Rooms.turnText(playing, "b"), "Du bist am Zug.");
  assert.equal(Rooms.turnText(playing, "a"), "Ben ist am Zug.");
  assert.equal(Rooms.turnText(lobby, "a"), "");
  assert.equal(Rooms.turnText(withGame({ phase: "over" }), "b"), "Spiel vorbei.");

  const seats = Rooms.seatingOrder(playing);
  assert.deepEqual(seats.map((s) => [s.player.name, s.isTurn, s.timeline[0].year]), [["Ben", true, 1985], ["Cleo", false, 1999], ["Anna", false, 2012]]);
  assert.equal(Rooms.cardText(seats[0].timeline[0]), "Erster – Band");
  assert.deepEqual(Rooms.seatingOrder(lobby).map((s) => [s.player.name, s.timeline]), [["Anna", null]]);
});

test("seatingOrder nach Spielende: Sieger zuerst, dann nach Kartenzahl", () => {
  const card = (year) => ({ edition: "x", number: year, year, title: "T", artist: "A" });
  const over = withGame({
    phase: "over", result: { reason: "target", winners: ["a"] },
    timelines: [{ playerId: "b", cards: [card(1990)] }, { playerId: "c", cards: [card(1980), card(1991)] }, { playerId: "a", cards: [card(1), card(2), card(3)] }],
  });
  assert.deepEqual(Rooms.seatingOrder(over).map((s) => [s.player.name, s.isWinner, s.isTurn]), [["Anna", true, false], ["Cleo", false, false], ["Ben", false, false]]);
});

const timeline = [
  { edition: "x", number: 1, year: 1975, title: "Eins", artist: "A" },
  { edition: "x", number: 2, year: 1983, title: "Zwei", artist: "B" },
];

test("Zugfrist: aus oder frei zwischen 15 und 600 s", () => {
  assert.equal(Rooms.readSettings({ turnSeconds: "45" }).turnSeconds, 45);
  assert.equal(Rooms.readSettings({ turnSeconds: "137", turnLimit: true }).turnSeconds, 137);
  assert.equal(Rooms.readSettings({ turnSeconds: "137", turnLimit: false }).turnSeconds, 0);
  assert.equal(Rooms.readSettings({ turnSeconds: 0 }).turnSeconds, 0);   // gespeicherter Stand „aus“
  for (const bad of ["14", "601", "12.5", "", "x"]) assert.equal(Rooms.readSettings({ turnSeconds: bad }).turnSeconds, 90, bad);
  assert.equal(Rooms.turnSecondsFrom("600"), 600);
  assert.equal(Rooms.turnSecondsFrom(true), null);
  assert.equal(Rooms.settingsSummary({ ...Rooms.DEFAULT_SETTINGS, turnSeconds: 45 })[1], "Zugfrist: 45 s");
});

test("thinkingText und pendingGap: alle sehen, wo der Spieler am Zug überlegt", () => {
  assert.equal(Rooms.thinkingText(playing, "a"), "Ben überlegt noch.");
  const thinking = withGame({ selection: 1 });
  assert.equal(Rooms.thinkingText(thinking, "a"), "Ben überlegt: nach 1985.");
  assert.equal(Rooms.pendingGap(thinking, "a"), 1);
  assert.equal(Rooms.thinkingText(thinking, "b"), "");   // er selbst sieht seine Knöpfe
  assert.equal(Rooms.pendingGap(thinking, "b"), null);
  assert.equal(Rooms.thinkingText(withGame({ selection: 0, phase: "reveal" }), "a"), "");
  assert.equal(Rooms.pendingGap(withGame({ selection: 0, phase: "reveal" }), "a"), null);
});

test("gapLabel und timelineSlots: Lücken vor, zwischen und nach den Karten", () => {
  assert.equal(Rooms.gapLabel(timeline, 0), "vor 1975");
  assert.equal(Rooms.gapLabel(timeline, 1), "zwischen 1975 und 1983");
  assert.equal(Rooms.gapLabel(timeline, 2), "nach 1983");

  const slots = Rooms.timelineSlots(timeline, { gaps: true });
  assert.deepEqual(slots.map((s) => (s.kind === "gap" ? `|${s.gap}` : s.card.year)), ["|0", 1975, "|1", 1983, "|2"]);
  assert.equal(slots[2].label, "zwischen 1975 und 1983");

  const watching = Rooms.timelineSlots(timeline, { marks: [{ gap: 1, kind: "pending", text: "Ben überlegt hier" }] });
  assert.deepEqual(watching.map((s) => (s.kind === "mark" ? `?${s.gap}` : s.card.year)), [1975, "?1", 1983]);
  assert.equal(watching[1].label, "zwischen 1975 und 1983");
  assert.equal(watching[1].text, "Ben überlegt hier");
  assert.deepEqual(Rooms.timelineSlots(timeline, { marks: [{ gap: 2 }, { gap: 0 }] }).map((s) => s.kind), ["mark", "card", "card", "mark"]);
  assert.equal(Rooms.timelineSlots(timeline, { gaps: true, marks: [{ gap: 1 }] }).some((s) => s.kind === "mark"), false);

  const plain = Rooms.timelineSlots(timeline, { fresh: { edition: "x", number: 2 } });
  assert.deepEqual(plain.map((s) => [s.kind, s.fresh]), [["card", false], ["card", true]]);
});

test("canPlace: nur der Spieler am Zug, nur vor dem Auflösen", () => {
  assert.equal(Rooms.canPlace(playing, "b"), true);
  assert.equal(Rooms.canPlace(playing, "a"), false);
  assert.equal(Rooms.canPlace(withGame({ phase: "reveal" }), "b"), false);
  assert.equal(Rooms.canPlace(withGame({ draw: null }), "b"), false);
  assert.equal(Rooms.canPlace(lobby, "a"), false);
});

test("remainingSeconds und remainingText: Zugfrist mit Uhrabgleich", () => {
  // Serveruhr 2 s vor der Geräteuhr: Frist bei Serverzeit 100 000 ist Gerätezeit 98 000.
  assert.equal(Rooms.remainingSeconds(100000, 2000, 38000), 60);
  assert.equal(Rooms.remainingSeconds(100000, 2000, 88500), 10);   // aufgerundet
  assert.equal(Rooms.remainingSeconds(100000, 0, 200000), 0);
  assert.equal(Rooms.remainingSeconds(null, 0, 0), null);

  assert.equal(Rooms.remainingText(65, true), "Noch 1:05 zum Legen.");
  assert.equal(Rooms.remainingText(9, false), "Noch 0:09.");
  assert.equal(Rooms.remainingText(0, true), "Die Zeit ist um.");
  assert.equal(Rooms.remainingText(null, true), "");
});

test("revealText: richtig, falsch, Zeit um – für mich und die anderen", () => {
  const revealed = (outcome) => withGame({ phase: "reveal", reveal: { playerId: "b", outcome } });
  assert.equal(Rooms.revealText(revealed("correct"), "b"), "Richtig! Die Karte bleibt in deiner Zeitleiste.");
  assert.equal(Rooms.revealText(revealed("correct"), "a"), "Richtig! Ben behält die Karte.");
  assert.equal(Rooms.revealText(revealed("wrong"), "b"), "Leider falsch. Die Karte ist weg.");
  assert.equal(Rooms.revealText(revealed("wrong"), "c"), "Falsch gelegt. Die Karte von Ben ist weg.");
  assert.equal(Rooms.revealText(revealed("timeout"), "a"), "Ben hat nicht rechtzeitig gelegt. Die Karte ist weg.");
  assert.equal(Rooms.revealText(playing, "a"), "");
});

test("nextState: „Nächster Zug“ für den, der gelegt hat, und den Spielleiter", () => {
  const revealed = withGame({ phase: "reveal", reveal: { playerId: "b", outcome: "correct" } });   // Ben hat gelegt; Anna leitet
  assert.equal(Rooms.nextPlayer(revealed.game), "c");
  assert.deepEqual(Rooms.nextState(revealed, "b"), { show: true, hint: "" });
  assert.deepEqual(Rooms.nextState(revealed, "a"), { show: true, hint: "" });
  assert.deepEqual(Rooms.nextState(revealed, "c"),
    { show: false, hint: "Weiter geht es, wenn Ben oder der Spielleiter „Nächster Zug“ tippt." });
  const hostPlaced = withGame({ phase: "reveal", turn: "a", reveal: { playerId: "a", outcome: "wrong" } });
  assert.deepEqual(Rooms.nextState(hostPlaced, "b"), { show: false, hint: "Weiter geht es, wenn Anna „Nächster Zug“ tippt." });
  assert.equal(Rooms.nextState(playing, "a").show, false);
  assert.equal(Rooms.nextPlayer(withGame({ turn: "a" }).game), "b");   // ringsum
});

test("resultText: Sieg, leerer Stapel mit Gleichstand, vom Spielleiter beendet", () => {
  const ended = (result) => withGame({ phase: "over", result });
  assert.equal(Rooms.resultText(ended({ reason: "target", winners: ["b"] }), "b"), "Du hast gewonnen! 1 Karte in der Zeitleiste.");
  assert.equal(Rooms.resultText(ended({ reason: "target", winners: ["b"] }), "a"), "Ben hat gewonnen!");
  assert.equal(Rooms.resultText(ended({ reason: "deck-empty", winners: ["b", "c"] }), "a"), "Keine Karten mehr. Gleichstand: Ben und Cleo mit je 1 Karte.");
  assert.equal(Rooms.resultText(ended({ reason: "deck-empty", winners: ["a"] }), "a"), "Keine Karten mehr. Du gewinnst mit 1 Karte.");
  assert.equal(Rooms.resultText(ended({ reason: "host", winners: [] }), "a"), "Der Spielleiter hat das Spiel beendet.");
  assert.equal(Rooms.resultText(playing, "a"), "");
});

test("usePreview: im Raum Vorschau für alle, sobald einer sie braucht", () => {
  assert.equal(Rooms.usePreview(null, true), false);
  assert.equal(Rooms.usePreview(null, false), true);
  assert.equal(Rooms.usePreview({ previewOnly: true }, true), true);
  assert.equal(Rooms.usePreview({ previewOnly: false }, true), false);
  assert.equal(Rooms.usePreview({ previewOnly: false }, false), true);
});

test("playbackNote und settingsSummary: Raumregel „nur Vorschau“", () => {
  const room = { previewOnly: true, settings: { ...Rooms.DEFAULT_SETTINGS, alwaysPreview: true }, players: [{ id: "a", name: "Anna", fullSongs: true }] };
  assert.equal(Rooms.playbackNote(room, "a"), "Alle hören die 30-Sekunden-Vorschau (Regel des Raums).");
  assert.ok(Rooms.settingsSummary(room.settings).includes("Nur 30-Sekunden-Vorschau"));
  assert.ok(!Rooms.settingsSummary(Rooms.DEFAULT_SETTINGS).includes("Nur 30-Sekunden-Vorschau"));
  assert.equal(Rooms.readSettings({ alwaysPreview: true }).alwaysPreview, true);
});

test("playbackNote: nennt, wer nur die Vorschau hat", () => {
  const room = (flags) => ({ previewOnly: flags.some((f) => !f), players: flags.map((f, i) => ({ id: "abc"[i], name: ["Anna", "Ben", "Cleo"][i], fullSongs: f })) });
  assert.equal(Rooms.playbackNote(room([true, true]), "a"), "Alle hören ganze Songs.");
  assert.equal(Rooms.playbackNote(room([true, false]), "a"), "Alle hören die 30-Sekunden-Vorschau, weil Ben nicht mit Apple Music verbunden ist.");
  assert.equal(Rooms.playbackNote(room([true, false]), "b"), "Alle hören die 30-Sekunden-Vorschau, weil du nicht mit Apple Music verbunden bist.");
  assert.equal(Rooms.playbackNote(room([false, false, true]), "c"), "Alle hören die 30-Sekunden-Vorschau, weil 2 Spieler nicht mit Apple Music verbunden sind.");
});

test("deadlineState: Hinweis vor dem Ton, danach Restzeit; ohne Frist nichts", () => {
  const timed = (game) => ({ ...withGame(game), settings: { turnSeconds: 60 } });
  const waiting = Rooms.deadlineState(timed({}), "b", 0, 0);
  assert.deepEqual([waiting.seconds, waiting.time, waiting.fraction, waiting.act], [null, null, null, false]);
  assert.equal(waiting.label, "Die Zugfrist startet, sobald der Song läuft.");
  assert.equal(Rooms.deadlineState(timed({}), "a", 0, 0).text, "Die Zugfrist startet, sobald der Song bei Ben läuft.");
  assert.deepEqual(Rooms.deadlineState(timed({ deadline: 45_000 }), "b", 0, 0),
    { seconds: 45, text: "Noch 0:45 zum Legen.", time: "0:45", label: "zum Legen", fraction: 0.75, level: "", act: true });
  const watching = Rooms.deadlineState(timed({ deadline: 45_000 }), "a", 0, 0);
  assert.deepEqual([watching.text, watching.label, watching.act], ["Noch 0:45.", "für Ben", false]);
  assert.equal(Rooms.deadlineState({ ...playing, settings: { turnSeconds: 0 } }, "b", 0, 0), null);
  assert.equal(Rooms.deadlineState(timed({ phase: "reveal" }), "b", 0, 0), null);
});

test("shouldReportHeard: nur der Spieler am Zug, nur die laufende Ziehung, nur ohne Frist", () => {
  const seq = playing.game.draw.seq;
  assert.equal(Rooms.shouldReportHeard(playing, "b", seq), true);
  assert.equal(Rooms.shouldReportHeard(playing, "a", seq), false);
  assert.equal(Rooms.shouldReportHeard(playing, "b", seq + 1), false);
  assert.equal(Rooms.shouldReportHeard(withGame({ deadline: 5 }), "b", seq), false);
  assert.equal(Rooms.shouldReportHeard(null, "b", seq), false);
});

// ---------- Chips und Anzweifeln (10e) ----------
// Ben ist am Zug (Zeitleiste [1985]), Anna leitet. chips: { a, b, c }.
const withChips = (changes, chips = { a: 2, b: 2, c: 2 }) => {
  const room = withGame(changes);
  room.game.timelines = room.game.timelines.map((t) => ({ ...t, chips: chips[t.playerId] }));
  room.settings = { ...Rooms.DEFAULT_SETTINGS, ...(changes.settings || {}) };
  return room;
};
const challenging = (changes = {}, chips) =>
  withChips({ phase: "challenge", placedGap: 1, challenges: [], passed: [], ...changes }, chips);

test("Einstellungen: Anzweifeln ohne Frist oder 10–30 s", () => {
  assert.deepEqual(Rooms.SETTING_CHOICES.challengeSeconds, [0, 10, 15, 20, 25, 30]);
  assert.equal(Rooms.choiceLabel("challengeSeconds", 0), "ohne Frist");
  assert.equal(Rooms.readSettings({ challengeSeconds: "0" }).challengeSeconds, 0);
  assert.equal(Rooms.readSettings({ challengeSeconds: "5" }).challengeSeconds, 15);
  assert.equal(Rooms.settingsSummary({ ...Rooms.DEFAULT_SETTINGS, challengeSeconds: 0 })[2], "Anzweifeln ohne Frist");
  assert.equal(Rooms.chipText(1), "1 Chip");
  assert.equal(Rooms.chipText(0), "0 Chips");
});

test("chipActions: Überspringen und Kaufen nur vor dem Legen, nur für den Spieler am Zug", () => {
  const two = Rooms.chipActions(withChips({}), "b");
  assert.equal(two.text, "Du hast 2 Chips.");
  assert.deepEqual([two.skip, two.buy], [{ show: true, ok: true }, { show: true, ok: false }]);
  assert.equal(two.bonus, undefined);   // den Bonus fragt das Spiel nach dem Legen ab
  assert.equal(Rooms.chipActions(withChips({}, { a: 0, b: 3, c: 0 }), "b").buy.ok, true);
  assert.equal(Rooms.chipActions(withChips({}, { a: 0, b: 0, c: 0 }), "b").skip.ok, false);
  assert.equal(Rooms.chipActions(withChips({ settings: { buyCard: false } }), "b").buy.show, false);
  assert.equal(Rooms.chipActions(withChips({}), "a").show, false);
  assert.equal(Rooms.chipActions(challenging({}), "b").show, false);
  assert.equal(Rooms.chipActions(withChips({ phase: "bonus", placedGap: 1 }), "b").show, false);
  assert.equal(Rooms.chipActions(withChips({ phase: "reveal" }), "b").show, false);
});

test("bonusAsk: nach dem Legen Ja/Nein für den Spieler am Zug, Spielleitung kann ohne Bonus weiter", () => {
  const asking = withChips({ phase: "bonus", placedGap: 1 });
  const ben = Rooms.bonusAsk(asking, "b");
  assert.deepEqual([ben.show, ben.text, ben.answer, ben.skip], [true, "Kennst du Titel und Interpret?", true, false]);
  assert.equal(ben.hint, "Bei Ja sagst du es nach dem Anzweifeln laut an. Stimmt es, gibt es einen Chip.");
  const anna = Rooms.bonusAsk(asking, "a");
  assert.deepEqual([anna.text, anna.answer, anna.skip], ["Kennt Ben Titel und Interpret?", false, true]);
  const cleo = Rooms.bonusAsk(asking, "c");
  assert.deepEqual([cleo.answer, cleo.skip, cleo.hint], [false, false, "Gleich geht es mit dem Anzweifeln weiter."]);
  assert.equal(Rooms.bonusAsk(asking, "b", "Interpret und Film/Serie").text, "Kennst du Interpret und Film/Serie?");
  assert.equal(Rooms.bonusAsk(withChips({}), "b").show, false);
  assert.equal(Rooms.bonusAsk(challenging({}), "b").show, false);
  // Anzweifeln und Countdown kommen erst nach der Antwort.
  assert.equal(Rooms.challengeState(asking, "a").show, false);
  assert.equal(Rooms.canChallenge(asking, "a"), false);
  assert.equal(Rooms.deadlineState({ ...asking, settings: { turnSeconds: 60, challengeSeconds: 15 } }, "a", 0, 0), null);
});

test("challengeState: Text je Rolle, wer noch überlegt, wer auflösen darf", () => {
  const open = challenging();
  assert.equal(Rooms.challengeState(open, "b").text, "Du hast gelegt: nach 1985. Jetzt dürfen die anderen anzweifeln.");
  const anna = Rooms.challengeState(open, "a");
  assert.equal(anna.text, "Ben hat gelegt: nach 1985. Zweifelst du? Wähle eine andere Lücke (1 Chip).");
  assert.deepEqual([anna.can, anna.canPass, anna.resolve, anna.waiting], [true, true, true, "Noch unentschieden: Cleo und Anna."]);
  const cleo = Rooms.challengeState(open, "c");
  assert.deepEqual([cleo.resolve, cleo.can], [false, true]);
  assert.equal(Rooms.challengeState(open, "b").canPass, false);

  const decided = challenging({ challenges: [{ playerId: "a", gap: 0 }], passed: ["c"] });
  assert.equal(Rooms.challengeState(decided, "a").text, "Ben hat gelegt: nach 1985. Du zweifelst an: vor 1985.");
  assert.equal(Rooms.challengeState(decided, "c").text, "Ben hat gelegt: nach 1985. Du zweifelst nicht.");
  assert.equal(Rooms.challengeState(decided, "c").waiting, "");
  assert.equal(Rooms.challengeState(decided, "c").canPass, false);

  const broke = challenging({}, { a: 2, b: 2, c: 0 });
  assert.equal(Rooms.challengeState(broke, "c").text, "Ben hat gelegt: nach 1985. Du hast keine Chips zum Anzweifeln.");
  // Ohne Chip muss Cleo nicht „Kein Zweifel“ tippen und steht nicht unter „Noch unentschieden“ (2026-10-23).
  assert.deepEqual([Rooms.challengeState(broke, "c").can, Rooms.challengeState(broke, "c").canPass], [false, false]);
  assert.equal(Rooms.challengeState(broke, "a").waiting, "Noch unentschieden: Anna.");
  assert.equal(Rooms.challengeState(withChips({}), "a").show, false);
});

test("challengeSlots: gelegte und vergebene Lücken gesperrt, freie wählbar, nur wer darf", () => {
  const room = challenging({ placedGap: 1, challenges: [] });
  const slots = Rooms.challengeSlots(room, "a", 0);
  assert.deepEqual(slots.map((s) => (s.kind === "card" ? s.card.year : `${s.state}:${s.selectable}:${s.picked}`)),
    ["free:true:true", 1985, "placed:false:false"]);
  assert.equal(slots[2].byName, "Ben");

  const taken = Rooms.challengeSlots(challenging({ challenges: [{ playerId: "c", gap: 0 }] }), "a", 0);
  assert.deepEqual([taken[0].state, taken[0].byName, taken[0].selectable, taken[0].picked], ["taken", "Cleo", false, false]);
  assert.equal(Rooms.challengeSlots(room, "b").some((s) => s.selectable), false);   // eigene Karte
  assert.deepEqual(Rooms.challengeSlots(withChips({}), "a"), []);
});

test("bonusState: Hinweis vor dem Auflösen, Bestätigung nur für den Spielleiter", () => {
  assert.deepEqual(Rooms.bonusState(withChips({}), "a"), { text: "", confirm: false });
  assert.equal(Rooms.bonusState(challenging({ bonus: "claimed" }), "a").text, "Ben sagt nach dem Anzweifeln Titel und Interpret an.");
  assert.equal(Rooms.bonusState(challenging({ bonus: "claimed" }), "b").text, "Du sagst Titel und Interpret nach dem Anzweifeln an.");
  assert.equal(Rooms.bonusState(withChips({ bonus: "claimed", phase: "announce" }), "a").text, "");
  const revealed = (bonus) => withChips({ phase: "reveal", bonus, reveal: { playerId: "b", outcome: "correct" } });
  assert.deepEqual(Rooms.bonusState(revealed("claimed"), "a"), { text: "Hat Ben Titel und Interpret richtig angesagt?", confirm: true });
  assert.equal(Rooms.bonusState(revealed("claimed"), "c").confirm, false);
  assert.equal(Rooms.bonusState(revealed("claimed"), "b").text, "Der Spielleiter bestätigt gleich deinen Bonus.");
  assert.equal(Rooms.bonusState(revealed("confirmed"), "c").text, "Bonus für Ben bestätigt.");
  assert.equal(Rooms.bonusState(revealed("rejected"), "b").text, "Bonus abgelehnt.");
  // Spielleiterin selbst am Zug: Sie bestätigt sich selbst.
  const own = withChips({ phase: "reveal", turn: "a", bonus: "claimed", reveal: { playerId: "a", outcome: "correct" } });
  assert.deepEqual(Rooms.bonusState(own, "a"), { text: "Hast du Titel und Interpret richtig angesagt? Bestätige selbst.", confirm: true });
});

test("Bonus je Edition: bonusTextFor, bonusLine und die Texte", () => {
  const editions = new Map([["ks", { bonusText: "Interpret und Film/Serie" }], ["pop", { bonusText: "Titel und Interpret" }]]);
  const find = (slug) => editions.get(slug);
  const drawn = (edition, changes) => ({ game: { draw: { seq: 1, edition }, ...changes } });
  assert.equal(Rooms.bonusTextFor(drawn("ks"), find), "Interpret und Film/Serie");
  assert.equal(Rooms.bonusTextFor(drawn("pop"), find), "Titel und Interpret");
  assert.equal(Rooms.bonusTextFor(drawn("weg"), find), "Titel und Interpret");   // unbekannte Edition
  assert.equal(Rooms.bonusTextFor({ game: null }, find), "Titel und Interpret");
  // Nach dem Auflösen zählt die aufgelöste Karte.
  assert.equal(Rooms.bonusTextFor(drawn("pop", { reveal: { edition: "ks" } }), find), "Interpret und Film/Serie");

  assert.equal(Rooms.bonusLine([]), "Bonus-Chip für Titel und Interpret");
  assert.equal(Rooms.bonusLine(["Interpret und Film/Serie", "Interpret und Film/Serie"]), "Bonus-Chip für Interpret und Film/Serie");
  assert.equal(Rooms.bonusLine(["Titel und Interpret", "Interpret und Film/Serie", undefined, "Titel und Interpret"]),
    "Bonus-Chip für Titel und Interpret bzw. Interpret und Film/Serie (je nach Edition)");
  assert.ok(Rooms.settingsSummary(Rooms.DEFAULT_SETTINGS, ["Interpret und Film/Serie"]).includes("Bonus-Chip für Interpret und Film/Serie"));
  assert.ok(Rooms.settingsSummary(Rooms.DEFAULT_SETTINGS).includes("Bonus-Chip für Titel und Interpret"));

  const what = "Interpret und Film/Serie";
  assert.equal(Rooms.bonusState(challenging({ bonus: "claimed" }), "b", what).text, "Du sagst Interpret und Film/Serie nach dem Anzweifeln an.");
  const revealed = withChips({ phase: "reveal", bonus: "claimed", reveal: { playerId: "b", outcome: "correct" } });
  assert.equal(Rooms.bonusState(revealed, "a", what).text, "Hat Ben Interpret und Film/Serie richtig angesagt?");
  const announce = withChips({ phase: "announce", bonus: "claimed", placedGap: 1 });
  assert.equal(Rooms.announceState(announce, "b", what).text, "Sag jetzt Interpret und Film/Serie laut an.");
  assert.equal(Rooms.announceState(announce, "a", what).text, "Ben sagt jetzt Interpret und Film/Serie an.");
});

test("revealText: Anzweifeln und Kauf", () => {
  const revealed = (reveal) => withChips({ phase: "reveal", reveal: { playerId: "b", challenges: [], ...reveal } });
  assert.equal(Rooms.revealText(revealed({ outcome: "wrong", takenBy: "a", challenges: [{ playerId: "a", gap: 0, correct: true }] }), "a"),
    "Ben lag falsch, du hast richtig angezweifelt. Die Karte gehört dir!");
  assert.equal(Rooms.revealText(revealed({ outcome: "wrong", takenBy: "a" }), "b"), "Leider falsch. Anna hat richtig angezweifelt und bekommt die Karte.");
  assert.equal(Rooms.revealText(revealed({ outcome: "wrong", takenBy: "a" }), "c"), "Falsch gelegt. Anna hat richtig angezweifelt und bekommt die Karte.");
  assert.equal(Rooms.revealText(revealed({ outcome: "correct", takenBy: "b", challenges: [{ playerId: "a", gap: 0, correct: false }] }), "c"),
    "Richtig! Ben behält die Karte. Anzweifeln ging daneben.");
  assert.equal(Rooms.revealText(revealed({ outcome: "bought", takenBy: "b" }), "b"), "Gekauft! Die Karte liegt an der richtigen Stelle.");
  assert.equal(Rooms.revealText(revealed({ outcome: "bought", takenBy: "b" }), "a"), "Ben hat die Karte für 3 Chips gekauft.");
});

test("deadlineState: Frist zum Anzweifeln, ohne Frist nichts", () => {
  const room = challenging({ deadline: 12_000, settings: { challengeSeconds: 15 } });
  assert.deepEqual(Rooms.deadlineState(room, "a", 0, 0),
    { seconds: 12, text: "Noch 0:12 zum Anzweifeln.", time: "0:12", label: "zum Anzweifeln", fraction: 0.8, level: "", act: true });
  const turn = Rooms.deadlineState(room, "b", 0, 0);
  assert.deepEqual([turn.text, turn.label, turn.act], ["Noch 0:12.", "Die anderen zweifeln an", false]);
  const decided = Rooms.deadlineState(challenging({ deadline: 12_000, passed: ["a"] }), "a", 0, 0);
  assert.deepEqual([decided.label, decided.act], ["bis zur Auflösung", false]);
  assert.equal(Rooms.deadlineState(challenging({ deadline: null }), "a", 0, 0), null);
});

test("deadlineState: letzte 10 s auffälliger, letzte 5 s dringend, Uhrabstand zählt mit", () => {
  const at = (now, offset = 0) => Rooms.deadlineState(challenging({ deadline: 20_000 }), "a", offset, now);
  assert.equal(at(9_000).level, "");
  assert.equal(at(10_000).level, "soon");
  assert.equal(at(14_500).level, "soon");
  assert.equal(at(15_000).level, "urgent");
  assert.deepEqual([at(20_000).level, at(20_000).label, at(20_000).time], ["over", "Die Zeit ist um.", "0:00"]);
  // Geräteuhr 3 s vor dem Server: dieselbe Restzeit wie auf dem Server.
  assert.equal(at(13_000 - 3_000, 3_000).seconds, at(13_000).seconds);
});

test("Wiedergabe: Stelle für alle, Autoplay, Knopf nur für den Spieler am Zug", () => {
  assert.equal(Rooms.playbackKey(null), "");
  assert.equal(Rooms.playbackKey({ playing: true, startsAt: 5000, position: 0 }), "play:5000");
  assert.equal(Rooms.playbackKey({ playing: false, startsAt: null, position: 1200 }), "pause:1200");
  // Geräteuhr 300 ms hinter dem Server (offset = Server − Gerät).
  assert.equal(Rooms.playbackPosition({ playing: true, startsAt: 10_000, position: 0 }, 300, 12_700), 3_000);
  assert.equal(Rooms.playbackPosition({ playing: true, startsAt: 10_000, position: 0 }, 0, 9_000), -1_000);   // Startsignal kommt noch
  assert.equal(Rooms.playbackPosition({ playing: false, startsAt: null, position: 4_200 }, 300, 99_999), 4_200);

  assert.equal(Rooms.canAutoplay({}), false);   // vor dem ersten Tipp seit dem Laden
  assert.equal(Rooms.canAutoplay({ unlocked: true }), true);
  assert.equal(Rooms.canAutoplay({ unlocked: true, refusedNow: true }), false);

  const room = (playback, changes = {}) => withGame({ playback, ...changes });
  const paused = { playing: false, startsAt: null, position: 0 };
  assert.equal(Rooms.playControl(room(paused), "b"), true);
  assert.equal(Rooms.playControl(room(paused), "a"), false);   // auch der Spielleiter nicht
  assert.equal(Rooms.playControl(room(paused, { phase: "over" }), "b"), false);
  assert.equal(Rooms.playbackText(room(paused), "b"), "Tippe auf Play, dann hören alle den Song.");
  assert.equal(Rooms.playbackText(room(paused), "a"), "Ben startet gleich den Song.");
  assert.equal(Rooms.playbackText(room({ ...paused, position: 9000 }), "a"), "Ben hat pausiert.");
  assert.equal(Rooms.playbackText(room({ ...paused, position: 9000 }), "b"), "Pausiert. Tippe auf Play, dann geht es für alle weiter.");
  assert.equal(Rooms.playbackText(room({ playing: true, startsAt: 1, position: 0 }), "a"), "");
});

test("Song noch einmal hören (User-Wunsch 28.10.2026): Von vorn, Ende, Regel aus", () => {
  const room = (playback, settings = {}, changes = {}) => ({
    ...withGame({ playback, ...changes }), settings: { ...Rooms.DEFAULT_SETTINGS, ...settings },
  });
  const ended = { playing: false, startsAt: null, position: 0, ended: true };
  const running = { playing: true, startsAt: 1, position: 0 };
  assert.equal(Rooms.DEFAULT_SETTINGS.replay, true);
  assert.equal(Rooms.DEFAULT_SETTINGS.onePerWork, false);

  // Standard: „Von vorn“ jederzeit für den Spieler am Zug, nach dem Ende Play von vorn.
  assert.equal(Rooms.restartControl(room(running), "b"), true);
  assert.equal(Rooms.restartControl(room(running), "a"), false);
  assert.equal(Rooms.playControl(room(ended), "b"), true);
  assert.equal(Rooms.playbackText(room(ended), "b"), "Der Song ist zu Ende. Tippe auf Play, dann hören alle ihn noch einmal.");
  assert.equal(Rooms.playbackText(room(ended), "a"), "Der Song ist zu Ende.");
  assert.equal(Rooms.endedHint(room(ended), "b"), "Tippe auf Play, dann hören alle ihn noch einmal.");

  // Regel aus: kein „Von vorn“, nach dem Ende kein Play und kein „Mithören“ bis zum Auflösen.
  const once = { replay: false };
  assert.equal(Rooms.restartControl(room(running, once), "b"), false);
  assert.equal(Rooms.playControl(room(running, once), "b"), true);   // Pause geht
  assert.equal(Rooms.replayBlocked(room(ended, once)), true);
  assert.equal(Rooms.playControl(room(ended, once), "b"), false);
  assert.equal(Rooms.listenOffer(room(ended, once), "a", { unlockHelps: true }), "");
  assert.equal(Rooms.playbackText(room(ended, once), "a"), "Der Song ist zu Ende. Noch einmal hören ist in diesem Raum aus.");
  assert.equal(Rooms.endedHint(room(ended, once), "b"), "Noch einmal hören ist in diesem Raum aus.");
  assert.equal(Rooms.endedHint(room(ended, once), "a"), "");
  // Nach dem Auflösen ist das Geheimnis gelüftet.
  assert.equal(Rooms.playControl(room(ended, once, { phase: "reveal" }), "b"), true);
  assert.equal(Rooms.restartControl(room(running, once, { phase: "reveal" }), "b"), true);

  // Wer das Ende meldet: Spieler am Zug, bei Ton nur beim Spielleiter dessen Gerät.
  assert.equal(Rooms.reportsEnd(room(ended), "b"), true);
  assert.equal(Rooms.reportsEnd(room(ended), "a"), false);
  assert.equal(Rooms.reportsEnd(room(ended, { hostAudio: true }), "a"), true);
  assert.equal(Rooms.reportsEnd(room(ended, { hostAudio: true }), "b"), false);
  assert.equal(Rooms.playbackText(room(ended, { hostAudio: true }), "c"), "Der Song ist zu Ende.");
});

test("Regeln: Song nur einmal und Ein Song je Werk", () => {
  const s = Rooms.readSettings({ replay: false, onePerWork: true });
  assert.equal(s.replay, false);
  assert.equal(s.onePerWork, true);
  const lines = Rooms.settingsSummary(s, []);
  assert.ok(lines.includes("Jeder Song läuft vor dem Auflösen nur einmal"));
  assert.ok(lines.includes("Je Film, Serie oder Spiel nur ein Song"));
  assert.ok(!Rooms.settingsSummary(Rooms.DEFAULT_SETTINGS, []).some((l) => /nur einmal|Je Film/.test(l)));
  const items = Rooms.rulesSections({ ...playing, settings: s }).flatMap((x) => x.items);
  assert.ok(items.some((i) => i.startsWith("Je Film, Serie oder Spiel kommt nur einer")));
  assert.ok(items.some((i) => i.startsWith("Jeder Song läuft vor dem Auflösen nur einmal")));
});

test("Ton nur beim Spielleiter (SPEC 20.1): Steuerung, Texte, Mithören, Frist", () => {
  const hostAudio = (playback, changes = {}) => ({
    ...withGame({ playback, ...changes }), settings: { ...Rooms.DEFAULT_SETTINGS, hostAudio: true },
  });
  const paused = { playing: false, startsAt: null, position: 0 };
  const playing = { playing: true, startsAt: 1, position: 0 };
  // Anna leitet und spielt den Ton, Ben ist am Zug, Cleo schaut zu.
  assert.equal(Rooms.soundHere(hostAudio(paused), "a"), true);
  assert.equal(Rooms.soundHere(hostAudio(paused), "b"), false);
  assert.equal(Rooms.soundHere(withGame({ playback: paused }), "b"), true);   // sonst spielt jedes Gerät
  assert.equal(Rooms.playControl(hostAudio(paused), "a"), true);
  assert.equal(Rooms.playControl(hostAudio(paused), "b"), true);
  assert.equal(Rooms.playControl(hostAudio(paused), "c"), false);

  assert.equal(Rooms.playbackText(hostAudio(playing), "b"), "Der Song läuft bei Anna.");
  assert.equal(Rooms.playbackText(hostAudio(playing), "a"), "");
  assert.equal(Rooms.playbackText(hostAudio(paused), "b"), "Tippe auf Play, dann startet der Song bei Anna.");
  assert.equal(Rooms.playbackText(hostAudio(paused), "a"), "Tippe auf Play oder warte, bis Ben startet.");
  assert.equal(Rooms.playbackText(hostAudio(paused), "c"), "Ben startet gleich den Song.");
  assert.equal(Rooms.playbackText(hostAudio({ ...paused, position: 9000 }), "b"), "Pausiert. Tippe auf Play, dann geht es bei Anna weiter.");
  assert.equal(Rooms.playbackText(hostAudio({ ...paused, position: 9000 }), "c"), "Der Song ist pausiert.");
  assert.equal(Rooms.playbackText(hostAudio(paused, { turn: "a" }), "a"), "Tippe auf Play, dann hören alle den Song.");

  // „Mithören“ nur für das Gerät mit Ton, Ben und Cleo hören ja nichts.
  const ios = { unlockHelps: true };
  assert.equal(Rooms.listenOffer(hostAudio(playing), "a", ios), "Der Song läuft. Tippe auf „Mithören“, dann hörst du mit.");
  assert.equal(Rooms.listenOffer(hostAudio(playing), "c", ios), "");

  // Die Zugfrist startet mit dem Ton beim Spielleiter.
  const seq = hostAudio(paused).game.draw.seq;
  assert.equal(Rooms.shouldReportHeard(hostAudio(paused), "a", seq), true);
  assert.equal(Rooms.shouldReportHeard(hostAudio(paused), "b", seq), false);

  assert.equal(Rooms.hostAudioNote(hostAudio(paused), "a"), "Der Ton kommt nur aus deinem Gerät.");
  assert.equal(Rooms.hostAudioNote(hostAudio(paused), "b"), "Der Ton kommt nur aus dem Gerät von Anna.");
  assert.equal(Rooms.hostAudioNote(withGame({}), "b"), "");
  const preview = { ...hostAudio(paused), previewOnly: true };
  assert.equal(Rooms.playbackNote(preview, "b"), "Es läuft die 30-Sekunden-Vorschau, weil Anna nicht mit Apple Music verbunden ist.");
  assert.equal(Rooms.playbackNote({ ...preview, previewOnly: false }, "b"), "Es laufen ganze Songs.");

  assert.equal(Rooms.readSettings({ hostAudio: true }).hostAudio, true);
  assert.equal(Rooms.DEFAULT_SETTINGS.hostAudio, false);
  const summary = Rooms.settingsSummary({ ...Rooms.DEFAULT_SETTINGS, hostAudio: true });
  assert.ok(summary.includes("Ton nur beim Spielleiter, alle sitzen zusammen"));
  assert.ok(summary.includes("Song startet von selbst, wenn das Gerät des Spielleiters das kann"));
});

test("listenOffer: „Mithören“ für Mitspieler ohne Autoplay", () => {
  const room = (playback, changes = {}) => withGame({ playback, ...changes });
  const playing = { playing: true, startsAt: 1, position: 0 };
  const paused = { playing: false, startsAt: null, position: 0 };
  const ios = { unlockHelps: true };
  assert.equal(Rooms.listenOffer(room(playing), "a", ios), "Der Song läuft. Tippe auf „Mithören“, dann hörst du mit.");
  assert.equal(Rooms.listenOffer(room(playing), "a"), "");   // Tipp hilft nicht (freigeschaltet oder PC)
  assert.equal(Rooms.listenOffer(room(playing), "b", ios), "");   // am Zug: hat Play
  assert.equal(Rooms.listenOffer(room(paused), "a", { unlockHelps: true }),
    "Ben startet gleich den Song. Tippe vorher auf „Mithören“, sonst bleibt es bei dir still.");
  assert.equal(Rooms.listenOffer(room(playing, { phase: "over" }), "a", ios), "");
  assert.equal(Rooms.listenOffer(room(null), "a", ios), "");
});

test("announceState: Schritt vor dem Auflösen, beenden dürfen Spieler am Zug und Spielleitung", () => {
  const room = (changes) => withChips({ phase: "announce", bonus: "claimed", placedGap: 1, ...changes });
  assert.equal(Rooms.announceState(challenging({ bonus: "claimed" }), "b").show, false);   // erst nach dem Anzweifeln
  const ben = Rooms.announceState(room({}), "b");
  assert.deepEqual([ben.show, ben.text, ben.canEnd, ben.button], [true, "Sag jetzt Titel und Interpret laut an.", true, "Ansage fertig"]);
  assert.equal(ben.hint, "Lass dir Zeit. Tippe „Ansage fertig“, dann wird aufgelöst.");
  const anna = Rooms.announceState(room({}), "a");
  assert.deepEqual([anna.text, anna.canEnd, anna.button], ["Ben sagt jetzt Titel und Interpret an.", true, "Ansage beenden"]);
  const cleo = Rooms.announceState(room({}), "c");
  assert.deepEqual([cleo.canEnd, cleo.hint], [false, "Danach wird aufgelöst."]);
  // Chips, Anzweifeln und Countdown ruhen in der Ansage.
  assert.equal(Rooms.chipActions(room({}), "b").show, false);
  assert.equal(Rooms.challengeState(room({}), "a").show, false);
  assert.equal(Rooms.bonusState(room({}), "a").text, "");
  assert.equal(Rooms.deadlineState({ ...room({}), settings: { turnSeconds: 60, challengeSeconds: 15 } }, "a", 0, 0), null);
});

test("filesLine: eigene Musikdateien im Raum nur erwähnt, wo es welche gibt (SPEC 18.1)", () => {
  assert.equal(Rooms.filesLine({ files: true }, [{ fileCount: 3 }]), "Mit eigenen Musikdateien");
  assert.equal(Rooms.filesLine({ files: false }, [{ fileCount: 0 }, { fileCount: 3 }]), "Nur Apple Music – Musik-Code fehlt");
  assert.equal(Rooms.filesLine({ files: false }, [{ fileCount: 0 }, undefined]), null);
});

test("clipStartMs und clipEnded: Zufallsstück einer Datei-Karte (SPEC 18.6)", () => {
  const draw = { clip: { startMs: 75000, endMs: 105000 } };
  assert.equal(Rooms.clipStartMs(draw), 75000);
  assert.equal(Rooms.clipStartMs({ clip: null }), 0);
  assert.equal(Rooms.clipStartMs(null), 0);
  assert.equal(Rooms.clipEnded(draw, 104999), false);
  assert.equal(Rooms.clipEnded(draw, 105000), true);
  assert.equal(Rooms.clipEnded({ clip: null }, 9e9), false);
});

test("playbackNote: mit eigenen Musikdateien gilt die Vorschau nur für Apple-Karten (SPEC 18.6)", () => {
  const players = [{ id: "a", name: "Anna", fullSongs: true }, { id: "b", name: "Ben", fullSongs: false }];
  const room = { previewOnly: true, files: true, settings: { ...Rooms.DEFAULT_SETTINGS }, players };
  assert.equal(Rooms.playbackNote(room, "a"), "Alle hören die 30-Sekunden-Vorschau, weil Ben nicht mit Apple Music verbunden ist. Eigene Musikdateien laufen trotzdem ganz.");
  const rule = { ...room, settings: { ...Rooms.DEFAULT_SETTINGS, alwaysPreview: true } };
  assert.match(Rooms.playbackNote(rule, "a"), /zufälliges 30-Sekunden-Stück/);
  assert.equal(Rooms.playbackNote({ ...room, files: false }, "a"), "Alle hören die 30-Sekunden-Vorschau, weil Ben nicht mit Apple Music verbunden ist.");
});

test("Mehrere an einem Gerät (SPEC 20.2): Namen, Ansicht, Anzweifeln reihum", () => {
  assert.deepEqual(Rooms.readLocalNames(["Anna", " Ben ", ""]), { names: ["Anna", "Ben"] });
  assert.match(Rooms.readLocalNames(["Anna", ""]).error, /mindestens 2/);
  assert.match(Rooms.readLocalNames(["Anna", "anna"]).error, /zweimal/);
  assert.match(Rooms.readLocalNames(Array.from({ length: 9 }, (_, i) => `S${i}`)).error, /Höchstens 8/);
  assert.equal(Rooms.DEFAULT_LOCAL_SETTINGS.challengeSeconds, 0);

  const local = (changes = {}, chips) => ({ ...challenging(changes, chips), kind: "local" });
  // Das Gerät gehört Anna, am Zug ist Ben: alles spricht Ben an, und er hat die Rechte des Spielleiters.
  const view = Rooms.localView(local({ phase: "guess" }), "a");
  assert.equal(view.me, "b");
  assert.equal(view.room.hostId, "b");
  assert.equal(Rooms.localView(local({ phase: "over" }), "a").me, null);
  assert.equal(Rooms.localView(playing, "a").me, "a");   // Online-Raum unverändert
  assert.equal(Rooms.turnText(local({ phase: "guess" }), "b"), "Ben ist dran.");
  assert.equal(Rooms.isLocal(playing), false);

  // Anzweifeln: Cleo und Anna nach Ben, wer gewählt ist, entscheidet.
  const rows = Rooms.localDeciders(local(), "c");
  assert.deepEqual(rows.map((r) => [r.name, r.status, r.selected]), [["Cleo", "open", true], ["Anna", "open", false]]);
  assert.equal(Rooms.nextDecider(local(), null), "c");
  assert.equal(Rooms.nextDecider(local(), "a"), "a");
  const decided = local({ challenges: [{ playerId: "c", gap: 0 }] });
  assert.deepEqual(Rooms.localDeciders(decided, null).map((r) => r.text), ["zweifelt an: vor 1985", ""]);
  assert.equal(Rooms.nextDecider(decided, "c"), "a");
  assert.equal(Rooms.nextDecider(local({ challenges: [{ playerId: "c", gap: 0 }], passed: ["a"] }), "a"), null);
  const broke = Rooms.localDeciders(local({}, { a: 0, b: 2, c: 2 }), null)[1];
  assert.deepEqual([broke.status, broke.text], ["none", "keine Chips"]);
  assert.equal(Rooms.nextDecider(local({}, { a: 0, b: 2, c: 2 }), "a"), "c");

  // Nur das Gerät hat Ton; Ben und Cleo melden nie etwas und stehen nicht als „nur Vorschau“ da.
  assert.equal(Rooms.soundHere(local(), "a"), true);
  assert.equal(Rooms.soundHere(local(), "b"), false);
  assert.equal(Rooms.bonusState(local({ phase: "reveal", bonus: "claimed", reveal: { playerId: "b" } }), "b").text,
    "Hat Ben Titel und Interpret richtig angesagt? Entscheidet gemeinsam.");
  assert.equal(Rooms.resultText(local({ phase: "over", result: { reason: "host", winners: [] } }), null), "Das Spiel ist beendet.");
});

test("SPEC 20.5: Apple-Music-Hinweise nur, wo Apple mitspielt; Regeln je Raum oder für alle", () => {
  const files = { files: true, settings: Rooms.DEFAULT_SETTINGS, previewOnly: true, players: [{ id: "a", name: "Anna", fullSongs: false }] };
  const all = { cardCount: 10, fileCount: 10 };
  const some = { cardCount: 10, fileCount: 4 };
  assert.equal(Rooms.appleInPlay(files, [all]), false);
  assert.equal(Rooms.appleInPlay(files, [all, some]), true);
  assert.equal(Rooms.appleInPlay({ ...files, files: false }, [all]), true);   // ohne Musik-Code läuft alles über Apple
  assert.equal(Rooms.appleInPlay(files, [undefined]), true);
  assert.equal(Rooms.playbackNote(files, "a", false), "Alle hören ganze Songs aus den eigenen Musikdateien.");
  assert.equal(Rooms.playbackNote({ ...files, settings: { ...Rooms.DEFAULT_SETTINGS, alwaysPreview: true } }, "a", false),
    "Alle hören ein zufälliges 30-Sekunden-Stück aus den eigenen Musikdateien (Regel des Raums).");

  const titles = Rooms.rulesSections(null).map((s) => s.title);
  assert.deepEqual(titles.slice(0, 4), ["Mit gedruckten Karten", "Online mit anderen", "Ton nur beim Spielleiter", "Mehrere an diesem Gerät"]);

  const room = { ...withGame({}), settings: { ...Rooms.DEFAULT_SETTINGS, buyCard: false, turnSeconds: 0, target: 7 } };
  const sections = Rooms.rulesSections(room, { bonusTexts: ["Interpret und Film/Serie"], apple: true });
  const text = sections.flatMap((s) => s.items).join("\n");
  assert.equal(sections[0].title, "Diese Runde");
  assert.match(text, /Online: Jeder hört/);
  assert.match(text, /Ziel: 7 Karten/);
  assert.match(text, /Keine Zugfrist/);
  assert.doesNotMatch(text, /Karte kaufen/);
  assert.match(text, /Bonus-Chip für Interpret und Film\/Serie/);
  assert.match(Rooms.rulesSections({ ...room, kind: "local" })[0].items[0], /^Mehrere an diesem Gerät/);
  assert.match(Rooms.rulesSections({ ...room, settings: { ...room.settings, hostAudio: true } })[0].items[0], /^Ton nur beim Spielleiter/);
  const ownMusic = Rooms.rulesSections(room, { apple: false }).find((s) => s.title === "Ton").items.join(" ");
  assert.match(ownMusic, /eigenen Musikdateien/);
  assert.doesNotMatch(ownMusic, /Apple/);
});

test("chipAdjust: nur die Spielleitung, jederzeit bis zum Spielende, 0 bis Höchstmaß", () => {
  const room = withChips({ phase: "guess", settings: { maxChips: 3 } }, { a: 0, b: 3, c: 2 });
  const host = room.hostId;
  const guest = room.game.order.find((id) => id !== host);
  assert.deepEqual(Rooms.chipAdjust(room, host, "a"), { show: true, minus: false, plus: true });
  assert.deepEqual(Rooms.chipAdjust(room, host, "b"), { show: true, minus: true, plus: false });
  assert.deepEqual(Rooms.chipAdjust(room, host, "c"), { show: true, minus: true, plus: true });
  assert.equal(Rooms.chipAdjust(room, guest, "c").show, false);
  assert.equal(Rooms.chipAdjust(room, host, "x").show, false);
  assert.equal(Rooms.chipAdjust(challenging(), host, "c").show, true);
  assert.equal(Rooms.chipAdjust(withChips({ phase: "over" }), host, "c").show, false);
  assert.equal(Rooms.chipAdjust({ ...room, game: null }, host, "c").show, false);
});

test("cardText: Werk vor Titel und Interpret, ohne Werk nur der Song", () => {
  assert.equal(Rooms.cardText({ title: "Clubbed to Death", artist: "Rob Dougan", work: "Matrix" }), "Matrix: Clubbed to Death – Rob Dougan");
  assert.equal(Rooms.cardText({ title: "T", artist: "A", work: null }), "T – A");
  assert.equal(Rooms.songText({ title: "T", artist: "A", work: "W" }), "T – A");
});

const colored = (changes) => {
  const room = challenging(changes);
  room.players = room.players.map((p, i) => ({ ...p, color: Rooms.PLAYER_COLORS[i] }));
  return room;
};

test("lineMarks: Überlegen, gelegte Lücke und Anzweifler in der Zeitleiste des Spielers am Zug, in Spielerfarbe", () => {
  const room = colored({ placedGap: 1, challenges: [{ playerId: "a", gap: 0 }] });
  const color = (id) => room.players.find((p) => p.id === id).color;
  assert.deepEqual(Rooms.lineMarks(room, "b", "c"), [
    { gap: 1, by: "b", kind: "placed", color: color("b"), text: "Ben hat hier gelegt" },
    { gap: 0, by: "a", kind: "challenge", color: color("a"), text: "Anna zweifelt hier an" },
  ]);
  assert.deepEqual(Rooms.lineMarks(room, "b", "b").map((m) => m.text), ["Du hast hier gelegt", "Anna zweifelt hier an"]);
  assert.deepEqual(Rooms.lineMarks(room, "b", "a").map((m) => m.text), ["Ben hat hier gelegt", "Du zweifelst hier an"]);
  assert.deepEqual(Rooms.lineMarks(room, "a", "c"), []);   // nicht am Zug
  // Bonus-Frage und Ansage: weiter sichtbar; nach dem Auflösen weg.
  assert.equal(Rooms.lineMarks(colored({ phase: "announce" }), "b", "c").length, 1);
  assert.equal(Rooms.lineMarks(colored({ phase: "bonus" }), "b", "c").length, 1);
  assert.deepEqual(Rooms.lineMarks(colored({ phase: "reveal" }), "b", "c"), []);
  assert.deepEqual(Rooms.lineMarks(colored({ phase: "bonus", placedGap: null }), "b", "c"), []);   // gekauft
  // Beim Überlegen nur für die Zuschauer.
  const thinking = colored({ phase: "guess", selection: 0, placedGap: null });
  assert.deepEqual(Rooms.lineMarks(thinking, "b", "a").map((m) => [m.kind, m.gap, m.text]), [["pending", 0, "Ben überlegt hier"]]);
  assert.deepEqual(Rooms.lineMarks(thinking, "b", "b"), []);
});

test("challengeSlots: Farbe dessen, der gelegt bzw. angezweifelt hat", () => {
  const room = colored({ placedGap: 1, challenges: [{ playerId: "c", gap: 0 }] });
  const slots = Rooms.challengeSlots(room, "a");
  assert.equal(slots[0].color, Rooms.playerColor(room, "c"));
  assert.equal(slots[2].color, Rooms.playerColor(room, "b"));
  assert.equal(Rooms.playerColor(room, "x"), null);
});

test("colorChoices: nur in der Lobby, eigene markiert, fremde vergeben", () => {
  const room = { ...lobby, players: [{ id: "a", name: "Anna", color: "#60A5FA" }, { id: "b", name: "Ben", color: "#F87171" }] };
  const choices = Rooms.colorChoices(room, "a");
  assert.equal(choices.length, Rooms.PLAYER_COLORS.length);
  assert.deepEqual(choices.slice(0, 3), [
    { color: "#F87171", mine: false, taken: true }, { color: "#60A5FA", mine: true, taken: false }, { color: "#FBBF24", mine: false, taken: false },
  ]);
  assert.deepEqual(Rooms.colorChoices(playing, "a"), []);
  assert.deepEqual(Rooms.colorChoices({ ...room, kind: "local" }, "a"), []);
  assert.deepEqual(Rooms.colorChoices(room, "fremd"), []);
});

test("announceLamp: grau bis „Ja“, leuchtet bei angesagtem oder bestätigtem Bonus", () => {
  assert.deepEqual(Rooms.announceLamp(withChips({})), { show: true, on: false, label: "Ben hat keine Ansage angemeldet" });
  assert.deepEqual(Rooms.announceLamp(challenging({ bonus: "claimed" })), { show: true, on: true, label: "Ben will ansagen" });
  assert.equal(Rooms.announceLamp(withChips({ phase: "reveal", bonus: "confirmed", reveal: { playerId: "b" } })).on, true);
  assert.equal(Rooms.announceLamp(withChips({ phase: "reveal", bonus: "rejected", reveal: { playerId: "b" } })).on, false);
  assert.equal(Rooms.announceLamp(withChips({ settings: { bonus: false } })).show, false);
  assert.equal(Rooms.announceLamp(withChips({ phase: "over" })).show, false);
  assert.equal(Rooms.announceLamp(withChips({ draw: null })).show, false);
  assert.equal(Rooms.announceLamp(lobby).show, false);
});
