"use strict";

// Tests für die reine Editionslogik des Frontends (wwwroot/editions.js). Aufruf: node --test tests/js
const test = require("node:test");
const assert = require("node:assert/strict");
const path = require("node:path");
const Ed = require(path.join(__dirname, "../../src/Ohrenzeuge.Web/wwwroot/editions.js"));

const ks = { slug: "kino-serie", code: "KS", cards: new Set([1, 2, 42, 100]) };
const te = { slug: "test-edition", code: "TE", cards: new Set([1, 2, 42]) };
const both = [ks, te];

test("parseCardInput akzeptiert Kürzel mit und ohne Bindestrich sowie reine Zahlen", () => {
  assert.deepEqual(Ed.parseCardInput("KS-42"), { code: "KS", card: 42 });
  assert.deepEqual(Ed.parseCardInput("ks42"), { code: "KS", card: 42 });
  assert.deepEqual(Ed.parseCardInput(" ks - 0042 "), { code: "KS", card: 42 });
  assert.deepEqual(Ed.parseCardInput("42"), { code: null, card: 42 });
});

test("parseCardInput verwirft Unsinn und die Null", () => {
  for (const bad of ["", "abc", "K-42", "ABCD-1", "42a", "0", "KS-", null]) {
    assert.equal(Ed.parseCardInput(bad), null, String(bad));
  }
});

test("resolveEdition: Kürzel gilt auch für nicht aktivierte Editionen", () => {
  assert.deepEqual(Ed.resolveEdition({ code: "TE", card: 1 }, both, ["kino-serie"], null), { slug: "test-edition" });
  assert.deepEqual(Ed.resolveEdition({ code: "XX", card: 1 }, both, ["kino-serie"], null), { error: "unknown-code" });
});

test("resolveEdition: reine Zahl mit einer aktiven Edition nimmt diese, auch ohne passende Karte", () => {
  assert.deepEqual(Ed.resolveEdition({ code: null, card: 42 }, both, ["test-edition"], "kino-serie"), { slug: "test-edition" });
  assert.deepEqual(Ed.resolveEdition({ code: null, card: 999 }, both, ["kino-serie"], null), { slug: "kino-serie" });
});

test("resolveEdition: reine Zahl mit mehreren aktiven Editionen fragt nur bei Mehrdeutigkeit", () => {
  const active = ["kino-serie", "test-edition"];
  assert.deepEqual(Ed.resolveEdition({ code: null, card: 100 }, both, active, null), { slug: "kino-serie" });
  assert.deepEqual(Ed.resolveEdition({ code: null, card: 999 }, both, active, null), { error: "no-card" });
  assert.deepEqual(Ed.resolveEdition({ code: null, card: 42 }, both, active, null), { ask: ["kino-serie", "test-edition"] });
  // Zuletzt verwendete Edition steht in der Rückfrage vorn.
  assert.deepEqual(Ed.resolveEdition({ code: null, card: 42 }, both, active, "test-edition"), { ask: ["test-edition", "kino-serie"] });
});

test("normalizeActive: unbekannte Slugs fallen weg, leere Auswahl heißt alle", () => {
  const slugs = ["kino-serie", "test-edition"];
  assert.deepEqual(Ed.normalizeActive(["test-edition", "weg"], slugs), ["test-edition"]);
  assert.deepEqual(Ed.normalizeActive(["weg"], slugs), slugs);
  assert.deepEqual(Ed.normalizeActive(null, slugs), slugs);
  assert.deepEqual(Ed.normalizeActive("kaputt", slugs), slugs);
});

test("pickRandomCard zieht nur aus aktiven Editionen und bevorzugt ungespielte Karten", () => {
  const played = { "kino-serie": [1, 2, 42], "test-edition": [] };
  for (let i = 0; i < 20; i++) {
    const pick = Ed.pickRandomCard(both, ["kino-serie"], played, () => i / 20);
    assert.deepEqual(pick, { slug: "kino-serie", card: 100, reset: [] });
  }
  const seen = new Set();
  for (let i = 0; i < 20; i++) {
    const pick = Ed.pickRandomCard(both, ["kino-serie", "test-edition"], played, () => i / 20);
    assert.deepEqual(pick.reset, []);
    seen.add(`${pick.slug}:${pick.card}`);
  }
  assert.deepEqual([...seen].sort(), ["kino-serie:100", "test-edition:1", "test-edition:2", "test-edition:42"]);
});

test("pickRandomCard setzt nur die aktiven Editionen zurück, wenn dort alles gespielt ist", () => {
  const played = { "kino-serie": [1, 2, 42, 100], "test-edition": [1] };
  const pick = Ed.pickRandomCard(both, ["kino-serie"], played, () => 0.99);
  assert.deepEqual(pick.reset, ["kino-serie"]);
  assert.equal(pick.slug, "kino-serie");
  assert.ok(ks.cards.has(pick.card));
});

test("pickRandomCard ohne Karten liefert null", () => {
  assert.equal(Ed.pickRandomCard(both, [], {}, Math.random), null);
  assert.equal(Ed.pickRandomCard([{ slug: "leer", cards: new Set() }], ["leer"], {}, Math.random), null);
});

test("playedCount zählt nur Karten, die es in der Edition gibt", () => {
  assert.equal(Ed.playedCount(te, { "test-edition": [1, 42, 42, 777] }), 2);
  assert.equal(Ed.playedCount(te, {}), 0);
});

test("ensureContrast lässt gut lesbare Farben unverändert", () => {
  // Gold von „Kino & Serie“ auf Samtrot.
  assert.equal(Ed.ensureContrast("#e8b04a", ["#22070F", "#3A0F1A", "#2B1410"], 4.5, "#000000"), "#E8B04A");
});

test("ensureContrast hellt dunkle Farben auf dunklem Grund auf und dunkelt helle auf Papier ab", () => {
  const dark = ["#22070F", "#3A0F1A", "#2B1410"];
  const onDark = Ed.ensureContrast("#5A1020", dark, 4.5, "#000000");
  assert.notEqual(onDark, "#5A1020");
  for (const bg of dark) assert.ok(Ed.contrastRatio(onDark, bg) >= 4.5, `${onDark} auf ${bg}`);

  const onPaper = Ed.ensureContrast("#E8B04A", ["#F1E3C8"], 4.5, "#000000");
  assert.ok(Ed.contrastRatio(onPaper, "#F1E3C8") >= 4.5, onPaper);
  assert.ok(Ed.contrastRatio("#E8B04A", "#F1E3C8") < 4.5);
});

test("ensureContrast nimmt bei ungültiger Farbe den Ersatz", () => {
  assert.equal(Ed.ensureContrast("gold", ["#22070F"], 4.5, "#E8B04A"), "#E8B04A");
});

test("contrastRatio entspricht WCAG (Schwarz auf Weiß = 21)", () => {
  assert.equal(Math.round(Ed.contrastRatio("#000000", "#FFFFFF")), 21);
  assert.equal(Ed.contrastRatio("#777777", "#777777"), 1);
});

test("parseCardLink liest Edition und Nummer aus Kartenlinks", () => {
  const want = { slug: "kino-serie", card: 42 };
  assert.deepEqual(Ed.parseCardLink("https://ohrenzeuge.example.de/c/kino-serie/42"), want);
  assert.deepEqual(Ed.parseCardLink("http://localhost:5080/c/kino-serie/0042/"), want);
  assert.deepEqual(Ed.parseCardLink("https://ohrenzeuge.example.de/c/kino-serie/42?ref=qr#x"), want);
  assert.deepEqual(Ed.parseCardLink("HTTPS://OHRENZEUGE.EXAMPLE.DE/C/KINO-SERIE/42"), null, "C groß ist kein Kartenpfad");
  assert.deepEqual(Ed.parseCardLink("HTTPS://OHRENZEUGE.EXAMPLE.DE/c/KINO-SERIE/42"), want);
  assert.deepEqual(Ed.parseCardLink("/c/kino-serie/42"), want, "Pfad aus der Adresszeile");
  assert.deepEqual(Ed.parseCardLink("https://example.de/oz/c/test-edition/7"), { slug: "test-edition", card: 7 }, "App unter Unterpfad");
});

test("parseCardLink verwirft fremde Codes und kaputte Links", () => {
  for (const bad of ["", null, "42", "KS-42", "https://example.de/", "https://example.de/c/kino-serie",
    "https://example.de/c/kino-serie/0", "https://example.de/c/kino-serie/42abc", "https://example.de/c/kino serie/42",
    "https://example.de/abc/kino-serie/42", "https://example.de/c/kino-serie/123456", "https://open.spotify.com/track/4uLU6hMCjMI75M1A2tKUQC"]) {
    assert.equal(Ed.parseCardLink(bad), null, String(bad));
  }
});

test("printSelection: leere Felder drucken die ganze Edition", () => {
  assert.deepEqual(Ed.printSelection(ks.cards, "", " "), { from: null, to: null, count: 4 });
  assert.deepEqual(Ed.printSelection(new Map([[1, {}], [5, {}]]), null, undefined), { from: null, to: null, count: 2 });
});

test("printSelection zählt nur vorhandene Karten im Bereich", () => {
  assert.deepEqual(Ed.printSelection(ks.cards, "2", "99"), { from: 2, to: 99, count: 2 });
  assert.deepEqual(Ed.printSelection(ks.cards, "0042", ""), { from: 42, to: null, count: 2 });
});

test("printSelection meldet Unsinn, verdrehte und leere Bereiche", () => {
  assert.match(Ed.printSelection(ks.cards, "abc", "").error, /Kartennummern/);
  assert.match(Ed.printSelection(ks.cards, "-1", "").error, /Kartennummern/);
  assert.match(Ed.printSelection(ks.cards, "50", "10").error, /größer/);
  assert.match(Ed.printSelection(ks.cards, "3", "41").error, /keine Karten/);
});

test("printUrl lässt leere Grenzen weg und hängt die Spielregeln an", () => {
  assert.equal(Ed.printUrl("kino-serie", { from: null, to: null }, false), "api/editions/kino-serie/cards.pdf");
  assert.equal(Ed.printUrl("kino-serie", { from: 1, to: 120 }, true), "api/editions/kino-serie/cards.pdf?from=1&to=120&rules=1");
  assert.equal(Ed.printUrl("kino-serie", { from: null, to: 12 }, false), "api/editions/kino-serie/cards.pdf?to=12");
});

test("revealYears: groß das Spieljahr, klein das andere nur bei Abweichung", () => {
  assert.deepEqual(Ed.revealYears({ year: 1939, playYear: 1994, workYear: 1994 }), { year: 1994, kicker: "Song 1939" });
  assert.deepEqual(Ed.revealYears({ year: 1939, playYear: 1939, workYear: 1994 }), { year: 1939, kicker: "1994" });
  assert.deepEqual(Ed.revealYears({ year: 1994, playYear: 1994, workYear: 1994 }), { year: 1994, kicker: null });
  assert.deepEqual(Ed.revealYears({ year: 1985 }), { year: 1985, kicker: null });   // ohne Werk, ohne playYear
  assert.deepEqual(Ed.revealYears({ playYear: 2001 }), { year: 2001, kicker: null });   // Raum, Karte unbekannt
});

test("imagesUrl: Kartenbilder als ZIP, Bereich wie beim PDF", () => {
  assert.equal(Ed.imagesUrl("kino-serie", { from: null, to: null }), "api/editions/kino-serie/cards.zip");
  assert.equal(Ed.imagesUrl("kino serie", { from: 2, to: 99 }), "api/editions/kino%20serie/cards.zip?from=2&to=99");
});

test("imagesErrorText: Meldung des Servers, sonst 413 erklärt", () => {
  assert.equal(Ed.imagesErrorText(400, { error: "Kein Bild." }), "Kein Bild.");
  assert.match(Ed.imagesErrorText(413, null), /zu groß/);
  assert.equal(Ed.imagesErrorText(500, null), "Server antwortet mit 500.");
});

test("formatMegabytes und attachmentName", () => {
  assert.equal(Ed.formatMegabytes(47185920), "45,0 MB");
  assert.equal(Ed.attachmentName('attachment; filename="ohrenzeuge-ks-bilder.zip"'), "ohrenzeuge-ks-bilder.zip");
  assert.equal(Ed.attachmentName(null), null);
});

test("youtubeEmbedUrl: nur gültige Video-IDs, Player ohne Cookies, ohne Autoplay, mit JS-API", () => {
  assert.equal(Ed.youtubeEmbedUrl("dQw4w9WgXcQ", "https://oz.example"),
    "https://www.youtube-nocookie.com/embed/dQw4w9WgXcQ?rel=0&playsinline=1&enablejsapi=1&origin=https%3A%2F%2Foz.example");
  assert.doesNotMatch(Ed.youtubeEmbedUrl("dQw4w9WgXcQ"), /autoplay|origin/);
  for (const bad of [null, undefined, "", "kurz", "dQw4w9WgXcQ\"><script>", 12345678901]) assert.equal(Ed.youtubeEmbedUrl(bad), null);
});

test("youtubeStarted: nur Zustand 1 (spielt) zählt", () => {
  assert.equal(Ed.youtubeStarted(JSON.stringify({ event: "onStateChange", info: 1 })), true);
  assert.equal(Ed.youtubeStarted(JSON.stringify({ event: "infoDelivery", info: { playerState: 1, currentTime: 3 } })), true);
  assert.equal(Ed.youtubeStarted({ event: "onStateChange", info: 1 }), true);
  for (const no of [JSON.stringify({ event: "onStateChange", info: 2 }), JSON.stringify({ event: "infoDelivery", info: { currentTime: 3 } }),
    JSON.stringify({ event: "onReady" }), "kein json", null, 42]) assert.equal(Ed.youtubeStarted(no), false);
});
