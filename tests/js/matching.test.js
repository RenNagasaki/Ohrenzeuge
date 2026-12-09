"use strict";

// Tests für die Trefferbewertung (wwwroot/matching.js, SPEC 8.2). Die Karten kommen echt aus kino-serie.json
// (über den Titel gesucht, die Nummern ändern sich beim Ausdünnen der Edition), die Kandidaten sind nachgebaute Antworten der Apple-Music-Katalogsuche. Aufruf: node --test tests/js
const test = require("node:test");
const assert = require("node:assert/strict");
const path = require("node:path");
const Match = require(path.join(__dirname, "../../src/Ohrenzeuge.Web/wwwroot/matching.js"));
const kinoSerie = require(path.join(__dirname, "../../data/editions/kino-serie.json"));

function card(title) {
  const found = kinoSerie.cards.find((c) => c.title === title);
  assert.ok(found, `Karte „${title}“ fehlt in kino-serie.json`);
  return found;
}

// Früher in kino-serie.json, beim Ausdünnen (2026-10-18) entfernt; die Fälle bleiben wichtig.
const sixDays = { title: "Six Days (Remix)", artist: "DJ Shadow feat. Mos Def", work: "The Fast and the Furious: Tokyo Drift", year: 2006, cast: false };
const handCoversBruise = { title: "Hand Covers Bruise", artist: "Trent Reznor & Atticus Ross", work: "The Social Network", year: 2010, cast: false };
const perfectExceeder = { title: "Perfect (Exceeder)", artist: "Mason vs Princess Superstar", work: "Saltburn", year: 2006, cast: false };

const candidate = (id, name, artistName, albumName, releaseDate) =>
  ({ id, attributes: { name, artistName, albumName, releaseDate } });

const close = (actual, expected) => assert.ok(Math.abs(actual - expected) < 1e-9, `${actual} statt ${expected}`);

test("Karaoke-Fassung verliert gegen das Original, auch mit exaktem Titel und Interpret", () => {
  const song = card("My Heart Will Go On");   // Céline Dion · Titanic · 1997
  const original = candidate("1", "My Heart Will Go On (Love Theme from \"Titanic\")", "Céline Dion", "Let's Talk About Love", "1997-11-18");
  const karaoke = candidate("2", "My Heart Will Go On (Karaoke Version) [Originally Performed By Céline Dion]",
    "Sing Like Céline Dion (Karaoke)", "Karaoke Hits: Movie Love Songs", "1997-06-01");

  // Titel 1,0 und Interpret 1,0 (enthalten), Jahr passt: 0,6 + 0,4 + 0,1 – 0,5 = 0,6 knapp an der Grenze …
  close(Match.scoreCandidate(song, original), 1.1);
  close(Match.scoreCandidate(song, karaoke), 0.6);
  // … das Original gewinnt in beiden Reihenfolgen.
  assert.equal(Match.pickBest(song, [karaoke, original]).item.id, "1");
  assert.equal(Match.pickBest(song, [original, karaoke]).item.id, "1");
});

test("Karaoke allein mit falschem Jahr ergibt keinen Treffer statt einer Karaoke-Zuordnung", () => {
  const song = card("My Heart Will Go On");
  const karaoke = candidate("2", "My Heart Will Go On (Karaoke Version)", "Sing Like Céline Dion (Karaoke)", "Movie Karaoke", "2012-03-01");
  close(Match.scoreCandidate(song, karaoke), 0.5);
  assert.equal(Match.pickBest(song, [karaoke]), null);
});

test("Jahresbonus entscheidet zwischen Soundtrack und späterer Compilation", () => {
  const song = card("My Heart Will Go On");
  const compilation = candidate("3", "My Heart Will Go On", "Céline Dion", "Top 100 90s", "2015-01-01");
  const soundtrack = candidate("4", "My Heart Will Go On", "Céline Dion", "Titanic (Music from the Motion Picture)", "1997-11-18");
  close(Match.scoreCandidate(song, compilation), 1.0);
  assert.equal(Match.pickBest(song, [compilation, soundtrack]).item.id, "4");
});

test("Remix in der Karte selbst wird nicht bestraft", () => {
  const song = sixDays;
  const remix = candidate("5", "Six Days (Remix)", "DJ Shadow & Mos Def", "The Fast and the Furious: Tokyo Drift", "2006-06-20");
  close(Match.scoreCandidate(song, remix), 0.6 + 0.4 * 0.9 + 0.1);   // „DJ Shadow“ einzeln enthalten: 0,9
});

test("Cover nur als Wortanfang: Album „Discovery“ oder Titel „Hand Covers Bruise“ zählen nicht als Cover", () => {
  const derezzed = card("Derezzed");   // Daft Punk
  close(Match.scoreCandidate(derezzed, candidate("6", "Derezzed", "Daft Punk", "Rediscovery Collection", "2010-12-03")), 1.1);
  close(Match.scoreCandidate(derezzed, candidate("7", "Derezzed", "Daft Punk", "Piano Covers of Daft Punk", "2010-12-03")), 0.6);
  const bruise = handCoversBruise;
  close(Match.scoreCandidate(bruise, candidate("8", "Hand Covers Bruise", "Trent Reznor & Atticus Ross", "The Social Network", "2010-09-28")), 1.1);
});

test("cast: deutsche Synchronfassung gewinnt über das Album, obwohl der Interpret nicht passt", () => {
  const song = card("Hakuna Matata");   // Deutscher Film-Cast · Der König der Löwen
  assert.equal(song.cast, true);
  const german = candidate("10", "Hakuna Matata", "Ralf Wolter, Hans-Werner Bussinger & Manuel Straube",
    "Der König der Löwen (Deutscher Original Film-Soundtrack)", "1994-10-01");
  const english = candidate("11", "Hakuna Matata", "Nathan Lane, Ernie Sabella, Jason Weaver & Joseph Williams",
    "The Lion King (Original Motion Picture Soundtrack)", "1994-05-31");

  close(Match.scoreCandidate(song, german), 0.7 + 0.3 + 0.1);   // Album = Werk
  close(Match.scoreCandidate(song, english), 0.7 + 0.1);        // nur Titel und Jahr
  assert.equal(Match.pickBest(song, [english, german]).item.id, "10");
  // Ohne cast schiede die deutsche Fassung am Interpreten aus.
  assert.equal(Match.scoreCandidate({ ...song, cast: false }, german), -1);
});

test("cast: Werk mit Untertitel passt zum Album ohne Untertitel", () => {
  const song = card("Willst du einen Schneemann bauen?");   // Die Eiskönigin – Völlig unverfroren
  const hit = candidate("12", "Willst du einen Schneemann bauen?", "Pia Allgaier, Magdalena Turba & Leana Ferré",
    "Die Eiskönigin - Völlig Unverfroren (Original Deutscher Film-Soundtrack)", "2013-11-22");
  close(Match.scoreCandidate(song, hit), 1.1);
  assert.deepEqual(Match.searchTerms(song), ["Willst du einen Schneemann bauen? Die Eiskönigin", "Willst du einen Schneemann bauen?"]);
});

test("cast ohne Werk (Editionen ohne work): kein Albumabgleich, Titel trägt", () => {
  const song = { title: "Stille Nacht", artist: "Wiener Sängerknaben Ensemble", year: 1990, cast: true };
  const hit = candidate("13", "Stille Nacht, heilige Nacht", "Wiener Sängerknaben", "Weihnachten in Wien", "1992-11-01");
  close(Match.scoreCandidate(song, hit), 0.7 * 0.9 + 0.3 * 1);
  assert.deepEqual(Match.searchTerms(song), ["Stille Nacht Wiener Sängerknaben Ensemble", "Stille Nacht"]);
});

test("Titel unter 0,6 oder fremder Interpret scheiden aus", () => {
  const song = card("Eye of the Tiger");   // Survivor
  assert.equal(Match.scoreCandidate(song, candidate("14", "Tiger Feet", "Survivor", "x", "1982-01-01")), -1);
  assert.equal(Match.scoreCandidate(song, candidate("15", "Eye of the Tiger", "Katy Perry", "Prism", "2013-10-18")), -1);
  assert.equal(Match.pickBest(song, []), null);
});

test("Mehrere Interpreten: feat., & und vs werden getrennt", () => {
  assert.deepEqual(Match.splitArtists(card("Goodbye").artist), ["Apparat", "Soap", "Skin"]);
  assert.deepEqual(Match.splitArtists(perfectExceeder.artist), ["Mason", "Princess Superstar"]);
  assert.deepEqual(Match.splitArtists("Bill Medley & Jennifer Warnes"), ["Bill Medley", "Jennifer Warnes"]);
  // Ganzer Name enthalten 1, nur ein einzelner Interpret enthalten 0,9.
  close(Match.artistScore(card("Goodbye").artist, "Apparat"), 1);
  close(Match.artistScore(card("(I've Had) The Time of My Life").artist, "Bill Medley, Jennifer Warnes"), 0.9);
  assert.deepEqual(Match.searchTerms(card("Goodbye")), ["Goodbye Apparat", "Goodbye"]);
});

test("Titelnormalisierung: Klammern, Remastered-Anhang, Diakritika", () => {
  assert.equal(Match.norm("(I've Had) The Time of My Life - Remastered 2004"), "the time of my life");
  assert.equal(Match.norm("Céline Dion"), "celine dion");
  assert.equal(Match.titleScore("Bang Bang (My Baby Shot Me Down)", "Bang Bang"), 1);
  assert.equal(Match.titleScore("Ghostbusters", "Ghostbusters Theme"), 0.9);
  assert.equal(Match.titleScore("Time", "Not In Time"), 0.8);
});
