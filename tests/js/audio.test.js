"use strict";

// Tests für eigene Musikdateien im Browser (wwwroot/audio.js, SPEC 18.6/18.7). Das <audio>-Element ist eine Attrappe,
// die ihre Ereignisse wie der Browser auslöst (play/pause/ended).
// Aufruf: node --test tests/js
const test = require("node:test");
const assert = require("node:assert/strict");
const path = require("node:path");
const A = require(path.join(__dirname, "../../src/Ohrenzeuge.Web/wwwroot/audio.js"));

class FakeAudio extends EventTarget {
  constructor() {
    super();
    this.paused = true;
    this.ended = false;
    this.currentTime = 0;
    this.volume = 1;
    this.muted = false;
    this.preload = "";
    this.error = null;
    this.attrs = {};
    this.loads = 0;
    this.refuse = false;
  }
  get src() { return this.attrs.src || ""; }
  set src(v) { this.attrs.src = v; }
  getAttribute(name) { return name in this.attrs ? this.attrs[name] : null; }
  removeAttribute(name) { delete this.attrs[name]; }
  load() { this.loads++; this.paused = true; this.ended = false; this.currentTime = 0; }
  fire(type) { this.dispatchEvent(new Event(type)); }
  play() {
    if (this.refuse) return Promise.reject(Object.assign(new Error("nicht erlaubt"), { name: "NotAllowedError" }));
    if (this.ended) { this.ended = false; this.currentTime = 0; }
    this.paused = false;
    this.fire("play");
    return Promise.resolve();
  }
  pause() {
    if (this.paused) return;
    this.paused = true;
    this.fire("pause");
  }
  finish() {   // wie der Browser am Ende: pause, dann ended
    this.paused = true;
    this.ended = true;
    this.fire("pause");
    this.fire("ended");
  }
}

function setup() {
  const audio = new FakeAudio();
  const events = [];
  const player = new A.FilePlayer(audio, { onChange: (t) => events.push(t), onTime: () => events.push("time"), onError: () => events.push("error") });
  return { audio, player, events };
}

test("FilePlayer: Schnittstelle wie MusicKit (play, pause, isPlaying, currentPlaybackTime, seekToTime)", async () => {
  const { audio, player, events } = setup();
  assert.equal(audio.preload, "auto");
  assert.equal(player.previewOnly, false);
  player.load("api/editions/e/cards/1/audio");
  assert.equal(audio.src, "api/editions/e/cards/1/audio");
  assert.equal(player.isPlaying, false);
  await player.play();
  assert.equal(player.isPlaying, true);
  await player.seekToTime(42);
  assert.equal(player.currentPlaybackTime, 42);
  await player.pause();
  assert.equal(player.isPlaying, false);
  assert.deepEqual(events, ["play", "pause"]);
});

test("FilePlayer: Ende setzt hasEnded, play danach beginnt von vorn", async () => {
  const { audio, player, events } = setup();
  player.load("x");
  await player.play();
  audio.currentTime = 200;
  audio.finish();
  assert.equal(player.hasEnded, true);
  assert.deepEqual(events, ["play", "pause", "ended"]);
  await player.play();
  assert.equal(player.hasEnded, false);
  assert.equal(audio.currentTime, 0);
});

test("FilePlayer: stop leert die Quelle und meldet kein Pausieren", async () => {
  const { audio, player, events } = setup();
  player.load("x");
  await player.play();
  await player.stop();
  assert.equal(audio.getAttribute("src"), null);
  assert.equal(player.isPlaying, false);
  assert.equal(player.hasSource, false);
  assert.deepEqual(events, ["play"]);
  // Der nächste Song meldet wieder normal.
  player.load("y");
  await player.play();
  await player.pause();
  assert.deepEqual(events, ["play", "play", "pause"]);
});

test("FilePlayer: stop ohne laufenden Song verschluckt das nächste Pausieren nicht", async () => {
  const { player, events } = setup();
  player.load("x");
  await player.stop();
  player.load("y");
  await player.play();
  await player.pause();
  assert.deepEqual(events, ["play", "pause"]);
});

test("FilePlayer: unlock spielt ohne Song einmal einen stillen Ton, ohne Ereignisse", async () => {
  const { audio, player, events } = setup();
  assert.equal(player.unlock(), true);
  assert.equal(audio.src, A.SILENCE);
  assert.equal(player.isPlaying, false, "stiller Ton zählt nicht als Song");
  audio.finish();
  assert.deepEqual(events, []);
  assert.equal(player.hasEnded, false);
  assert.equal(player.unlock(), false, "nur einmal");
});

const tick = () => new Promise((r) => setImmediate(r));

test("FilePlayer: unlock mit geladenem Song spielt ihn stumm an und hält an derselben Stelle (Neuladen im Spiel)", async () => {
  const { audio, player, events } = setup();
  player.load("song");
  audio.currentTime = 12;
  assert.equal(player.unlock(), true);
  assert.equal(audio.src, "song", "Quelle bleibt");
  assert.equal(audio.muted, true);
  assert.equal(player.isPlaying, false, "stumm angespielt zählt nicht als laufend");
  await tick();
  assert.equal(audio.paused, true);
  assert.equal(audio.currentTime, 12);
  assert.equal(audio.muted, false);
  assert.deepEqual(events, []);
  await player.play();
  assert.deepEqual(events, ["play"], "danach meldet er wieder");
});

test("FilePlayer: Play im selben Tipp übernimmt den stumm angespielten Song", async () => {
  const { audio, player, events } = setup();
  player.load("song");
  player.unlock();
  await player.play();   // Tipp auf Abspielen: unlock lief im selben Klick zuerst (Capture)
  await tick();
  assert.equal(audio.muted, false);
  assert.equal(audio.paused, false, "läuft weiter");
  assert.equal(player.isPlaying, true);
  assert.deepEqual(events, ["play"]);
});

test("FilePlayer: stop während des stummen Anspielens macht wieder laut", async () => {
  const { audio, player } = setup();
  player.load("song");
  player.unlock();
  await player.stop();
  await tick();
  assert.equal(audio.muted, false);
  assert.equal(audio.getAttribute("src"), null);
});

test("FilePlayer: verweigertes unlock blockiert keine späteren Ereignisse", async () => {
  const { audio, player, events } = setup();
  audio.refuse = true;
  player.unlock();
  await new Promise((r) => setImmediate(r));
  audio.refuse = false;
  player.load("x");
  await player.play();
  assert.deepEqual(events, ["play"]);
});

test("FilePlayer: Ladefehler nur für echte Quellen", () => {
  const { audio, player, events } = setup();
  audio.fire("error");
  player.load("x");
  audio.fire("error");
  assert.deepEqual(events, ["error"]);
});

test("FilePlayer: Lautstärke geht ans Element", () => {
  const { audio, player } = setup();
  player.volume = 0.3;
  assert.equal(audio.volume, 0.3);
});

test("Adressen nennen nur Edition und Nummer", () => {
  assert.equal(A.audioUrl("kino serie", 42), "api/editions/kino%20serie/cards/42/audio");
  assert.equal(A.detailsUrl("ks", 7), "api/editions/ks/cards/7/details");
  assert.equal(A.coversUrl("ks"), "api/editions/ks/covers/extract");
});

const apple = {
  albumName: "Apple-Album", releaseDate: "1997-11-18",
  artwork: { url: "https://is1.example/{w}x{h}bb.jpg" },
};

test("revealExtras: Tags vor Apple, fehlende Felder einzeln von Apple", () => {
  assert.deepEqual(A.revealExtras({ album: "Tag-Album", releaseYear: 1998, cover: "api/c" }, apple),
    { album: "Tag-Album", year: 1998, yearFrom: "file", cover: "api/c", coverAlt: "Cover von Tag-Album" });
  const mixed = A.revealExtras({ album: "Tag-Album", releaseYear: null, cover: null }, apple);
  assert.equal(mixed.album, "Tag-Album");
  assert.equal(mixed.year, 1997);
  assert.equal(mixed.yearFrom, "apple");
  assert.equal(mixed.cover, "https://is1.example/600x600bb.jpg");
});

test("revealExtras: ohne Tags und ohne Apple bleibt alles leer", () => {
  assert.deepEqual(A.revealExtras(null, null), { album: null, year: null, yearFrom: null, cover: null, coverAlt: "Cover" });
});

test("needsApple: nur wenn eine Angabe fehlt", () => {
  assert.equal(A.needsApple({ album: "a", releaseYear: 2000, cover: "c" }), false);
  assert.equal(A.needsApple({ album: "a", releaseYear: 2000, cover: null }), true);
  assert.equal(A.needsApple(null), true);
});

test("metaLine: Jahr von Apple wie bei Apple-Karten gekennzeichnet", () => {
  assert.equal(A.metaLine({ album: "Album", year: 1998, yearFrom: "file" }), "Album, 1998");
  assert.equal(A.metaLine({ album: null, year: 1997, yearFrom: "apple" }), "Apple Music: 1997");
  assert.equal(A.metaLine({ album: null, year: null, yearFrom: null }), "");
});

test("codeOffer: nur mit Code auf dem Server, Dateien und ohne Freischaltung", () => {
  const editions = [{ fileCount: 3 }, { fileCount: 0 }, {}];
  assert.deepEqual(A.codeOffer({ configured: true, unlocked: false }, editions), { files: 3 });
  assert.equal(A.codeOffer({ configured: true, unlocked: true }, editions), null);
  assert.equal(A.codeOffer({ configured: false, unlocked: false }, editions), null);
  assert.equal(A.codeOffer({ configured: true, unlocked: false }, [{ fileCount: 0 }]), null);
  assert.equal(A.codeOffer(null, editions), null);
});

test("coverResultText: nur Zahlen, nie Titel", () => {
  assert.equal(A.coverResultText({ extracted: 2, existing: 1, noPicture: 0, failed: 0 }), "Cover: 2 übernommen, 1 schon vorhanden.");
  assert.equal(A.coverResultText({ extracted: 0, existing: 0, noPicture: 3, failed: 1 }),
    "Cover: 0 übernommen, 3 ohne Bild in der Datei, 1 nicht lesbar.");
});

test("codeChip: freigeschaltet bleibt der Knopf als Hinweis, ohne Code oder Dateien keiner", () => {
  const editions = [{ fileCount: 2 }];
  assert.deepEqual(A.codeChip({ configured: true, unlocked: false }, editions), { unlocked: false });
  assert.deepEqual(A.codeChip({ configured: true, unlocked: true }, editions), { unlocked: true });
  assert.equal(A.codeChip({ configured: true, unlocked: false }, [{ fileCount: 0 }]), null);
  assert.equal(A.codeChip({ configured: false, unlocked: false }, editions), null);
  assert.equal(A.codeChip(null, editions), null);
});

test("sourceLine: Quelle beim Auflösen mit Einschränkung", () => {
  assert.equal(A.sourceLine("file", ""), "Quelle: eigene Musikdatei");
  assert.equal(A.sourceLine("file", "30-Sekunden-Stück"), "Quelle: eigene Musikdatei · 30-Sekunden-Stück");
  assert.equal(A.sourceLine("apple", "30-Sekunden-Vorschau"), "Quelle: Apple Music · 30-Sekunden-Vorschau");
  assert.equal(A.sourceLine("apple", ""), "Quelle: Apple Music");
  assert.equal(A.sourceLine(null, ""), "");
});
