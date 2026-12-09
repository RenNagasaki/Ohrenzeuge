"use strict";

const test = require("node:test");
const assert = require("node:assert/strict");
const L = require("../../tools/youtube-media-lib.js");

const time = { card: 3, title: "Time", artist: "Hans Zimmer", work: "Inception", cast: false };
const entry = (title, channel, extra = {}) => ({ id: title.slice(0, 11), title, channel, duration: 270, view_count: 1e6, ...extra });

test("Topic-Kanal schlägt Konzertmitschnitt und Cover", () => {
  const ranked = L.rankEntries(time, [
    entry("Hans Zimmer - Time | Live in Prague", "Hans Zimmer Fans"),
    entry("Time (Piano Cover) - Inception", "pianofinity"),
    entry("Time", "Hans Zimmer - Topic"),
    entry("Inception: Time - Orchestra Version", "Symphony Hall"),
  ]);
  assert.equal(ranked[0].entry.channel, "Hans Zimmer - Topic");
  assert.equal(ranked[0].source, "topic");
  assert.ok(L.isConfident(ranked[0]));
});

test("Kanal des Interpreten und offizielles Audio gelten als sicher", () => {
  assert.equal(L.sourceKind(time, entry("Time", "Hans Zimmer")), "artist");
  assert.equal(L.sourceKind(time, entry("Hans Zimmer - Time (Official Audio)", "WaterTower Music")), "official");
  assert.equal(L.sourceKind(time, entry("Hans Zimmer - Time", "Crisyta")), "other");
  assert.equal(L.isConfident({ score: 1.2, source: "other" }), false);
});

test("Falsche Länge, falscher Titel und fremder Interpret scheiden aus", () => {
  assert.equal(L.scoreEntry(time, entry("Time", "Hans Zimmer - Topic", { duration: 30 })), -1);
  assert.equal(L.scoreEntry(time, entry("Hans Zimmer - Time 1 Hour", "Loops", { duration: 3600 })), -1);
  assert.equal(L.scoreEntry(time, entry("Dream Is Collapsing", "Hans Zimmer - Topic")), -1);
  assert.equal(L.scoreEntry(time, entry("Time", "Pink Floyd - Topic")), -1);
});

test("Wörter aus der Karte selbst geben keinen Abzug", () => {
  const live = { card: 1, title: "Live and Let Die", artist: "Wings", work: "James Bond 007 – Leben und sterben lassen" };
  const a = L.scoreEntry(live, entry("Live and Let Die", "Wings - Topic"));
  const b = L.scoreEntry(live, entry("Live and Let Die (Live at Wembley)", "Fan"));
  assert.ok(a > 1 && a > b);
});

test("Ensemble-Karte: Werk im Titel zählt wie der Interpret", () => {
  const card = { card: 31, title: "Der ewige Kreis", artist: "Deutscher Film-Cast", work: "Der König der Löwen", cast: true };
  assert.ok(L.scoreEntry(card, entry("Der König der Löwen - Der ewige Kreis", "Disney DE")) >= L.MIN_SCORE);
});

test("Suchbegriffe: erst mit Werk, ohne Untertitel; bei cast ohne Interpret", () => {
  assert.deepEqual(L.searchQueries({ title: "Main Title", artist: "John Williams & LSO", work: "Krieg der Sterne – Episode IV" }),
    ["John Williams Main Title Krieg der Sterne", "John Williams & LSO Main Title", "Main Title Krieg der Sterne"]);
  assert.equal(L.searchQueries({ title: "Hakuna Matata", artist: "Cast", work: "Der König der Löwen", cast: true })[0],
    "Hakuna Matata Der König der Löwen");
});

test("Dateinamen: Titel - Interpret (Werk), ohne verbotene Zeichen", () => {
  assert.equal(L.baseName({ title: "Why So Serious?", artist: "Hans Zimmer & James Newton Howard", work: "The Dark Knight" }),
    "Why So Serious - Hans Zimmer & James Newton Howard (The Dark Knight)");
  assert.equal(L.baseName({ title: "Star Wars: Main Title", artist: "AC/DC", work: "Was \"ist\" das..." }),
    "Star Wars - Main Title - AC-DC (Was 'ist' das)");
  const long = L.baseName({ title: "x".repeat(200), artist: "y" });
  assert.ok(long.length <= 150);
});

test("Dateinamen: Doppelte (auch nur in Groß/klein) bekommen die Kartennummer", () => {
  const edition = { code: "KS", cards: [
    { card: 1, title: "Main Title", artist: "John Williams", work: "Star Wars" },
    { card: 2, title: "main title", artist: "John Williams", work: "Star Wars" },
    { card: 3, title: "Time", artist: "Hans Zimmer", work: "Inception" },
  ] };
  const names = L.fileNames(edition);
  assert.equal(names.get(1), "Main Title - John Williams (Star Wars) [KS-0001]");
  assert.equal(names.get(2), "main title - John Williams (Star Wars) [KS-0002]");
  assert.equal(names.get(3), "Time - Hans Zimmer (Inception)");
});

test("Edition: nur Karten mit Datei bekommen audio, sonst bleibt alles gleich", () => {
  const edition = { slug: "kino-serie", code: "KS", name: "Kino & Serie", cards: [
    { card: 1, title: "Time", artist: "Hans Zimmer", work: "Inception", appleId: null },
    { card: 2, title: "Misirlou", artist: "Dick Dale", work: "Pulp Fiction", appleId: null, audio: "alt.mp3" },
  ] };
  const out = L.buildEdition(edition, (card) => card === 1, (card) => (card === 2 ? "https://www.youtube.com/watch?v=abcdefghijk" : null));
  assert.equal(out.slug, "kino-serie");
  assert.equal(out.cards[0].audio, "Time - Hans Zimmer (Inception).mp3");
  assert.equal("audio" in out.cards[1], false);
  assert.equal(out.cards[1].youtube, "https://www.youtube.com/watch?v=abcdefghijk");
  assert.equal("youtube" in out.cards[0], false);
  assert.equal(edition.cards[1].audio, "alt.mp3");
  // Regeln aus EditionLoader.IsAudioPath: .mp3, kein „\“, kein „:“, kein „..“-Abschnitt.
  assert.match(out.cards[0].audio, /^[^\\:/]+\.mp3$/);
});

test("MP3-Tags kommen aus der Karte: Album = Werk, Jahr = Song, sonst Werk", () => {
  const ed = { name: "Videospiele", code: "VS" };
  assert.deepEqual(L.mp3Tags(ed, { card: 7, title: "Overworld", artist: "Koji Kondo", work: "Super Mario Bros.", workYear: 1985, year: null }), {
    title: "Overworld", artist: "Koji Kondo", album: "Super Mario Bros.", date: "1985", genre: "Soundtrack", comment: "Videospiele VS-0007",
  });
  const plain = L.mp3Tags(ed, { card: 1, title: "Song", artist: "Band", year: 1999 });
  assert.equal(plain.date, "1999");
  assert.equal(plain.album, undefined);
  assert.equal(plain.genre, undefined);
  assert.deepEqual(L.ffmpegTagArgs({ title: "A=B", album: undefined }), ["-map_metadata", "-1", "-id3v2_version", "3", "-metadata", "title=A=B"]);
});

test("Kartenauswahl", () => {
  const f = L.parseCardRange("1-3, 7,100-");
  assert.deepEqual([1, 3, 4, 7, 99, 100, 600].map(f), [true, true, false, true, false, true, true]);
  assert.equal(L.parseCardRange("")(42), true);
  assert.throws(() => L.parseCardRange("a"));
});
