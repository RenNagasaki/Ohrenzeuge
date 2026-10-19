"use strict";

// Tests für die Favoritenlogik des Frontends (wwwroot/favorites.js, SPEC 19). Aufruf: node --test tests/js
const test = require("node:test");
const assert = require("node:assert/strict");
const path = require("node:path");
const Fav = require(path.join(__dirname, "../../src/Ohrenzeuge.Web/wwwroot/favorites.js"));

const item = (over = {}) => ({
  edition: "kino-serie", editionName: "Kino & Serie", code: "KS", color: "#E8B04A", card: 42, title: "Time",
  artist: "Hans Zimmer", year: 2010, work: "Inception", type: "Film", added: "2026-10-19T12:00:00Z",
  appleMusicUrl: null, youTubeUrl: null, spotifyUrl: null, current: true, ...over,
});

test("key: Edition ohne Groß/klein, Nummer als Zahl", () => {
  assert.equal(Fav.key("Kino-Serie", "42"), "kino-serie#42");
  assert.notEqual(Fav.key("kino-serie", 1), Fav.key("videospiele", 1));
  assert.deepEqual([...Fav.keysOf([item(), item({ edition: "videospiele", card: 1 })])], ["kino-serie#42", "videospiele#1"]);
  assert.equal(Fav.keysOf(null).size, 0);
});

test("filter: Titel, Interpret und Werk, alle Wörter, ohne Akzente", () => {
  const items = [item(), item({ card: 1, title: "Pokémon-Titelmelodie", artist: "Noam Kaniel", work: "Pokémon" }),
    item({ card: 2, title: "Zelda", artist: "Koji Kondo", work: null })];
  assert.deepEqual(Fav.filter(items, "pokemon").map((i) => i.card), [1]);
  assert.deepEqual(Fav.filter(items, "  zimmer  inception ").map((i) => i.card), [42]);
  assert.deepEqual(Fav.filter(items, "kondo").map((i) => i.card), [2]);
  assert.deepEqual(Fav.filter(items, "zimmer zelda"), []);
  assert.equal(Fav.filter(items, "").length, 3);
});

test("links: nur vorhandene https-Adressen, feste Reihenfolge", () => {
  assert.deepEqual(Fav.links(item()), []);
  const all = Fav.links(item({ spotifyUrl: "https://open.spotify.com/track/x", appleMusicUrl: "https://music.apple.com/de/song/1",
    youTubeUrl: "https://www.youtube.com/watch?v=y" }));
  assert.deepEqual(all.map((l) => l.label), ["Apple Music", "YouTube", "Spotify"]);
  assert.deepEqual(Fav.links(item({ youTubeUrl: "javascript:alert(1)" })), []);
});

test("Texte: Kürzel, Unterzeile, Anzahl, leere Liste", () => {
  assert.equal(Fav.cardLabel(item({ card: 7 })), "KS-0007");
  assert.equal(Fav.subline(item()), "Hans Zimmer · Inception");
  assert.equal(Fav.subline(item({ work: null })), "Hans Zimmer");
  assert.equal(Fav.countText(1), "1 Song");
  assert.equal(Fav.countText(1200), "1.200 Songs");
  assert.equal(Fav.title("Jan"), "Favoriten von Jan");
  assert.equal(Fav.emptyText(0, ""), Fav.EMPTY_TEXT);
  assert.equal(Fav.emptyText(3, "abc"), Fav.NO_MATCH_TEXT);
  assert.equal(Fav.emptyText(3, " "), "");
  assert.equal(Fav.heartLabel(true), "Aus Favoriten entfernen");
  assert.equal(Fav.heartLabel(false), "Zu Favoriten");
  assert.match(Fav.deleteQuestion("Jan", 3), /„Jan“ mit 3 Songs/);
});

test("loginProblem: Name nötig, PIN 4 bis 12 Zeichen", () => {
  assert.equal(Fav.loginProblem("", "1234"), "Bitte einen Namen eingeben.");
  assert.match(Fav.loginProblem("Jan", "123"), /4 bis 12/);
  assert.match(Fav.loginProblem("Jan", "1234567890123"), /4 bis 12/);
  assert.equal(Fav.loginProblem("Jan", " 1234 "), "");
});
