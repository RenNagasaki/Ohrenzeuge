"use strict";

// Tests für „Karten vorbereiten“ (wwwroot/prepare.js, SPEC 17.6). Suchen und Speichern sind Attrappen.
// Aufruf: node --test tests/js
const test = require("node:test");
const assert = require("node:assert/strict");
const path = require("node:path");
const Prep = require(path.join(__dirname, "../../src/Ohrenzeuge.Web/wwwroot/prepare.js"));

const cards = (...numbers) => numbers.map((n) => ({ card: n, appleId: null }));
const fast = { pauseMs: 0, errorPauseMs: 0 };

test("missingCards: Karten mit eigener Datei brauchen keinen Treffer (SPEC 18.2)", () => {
  const all = [{ card: 1, appleId: null, hasAudio: true }, { card: 2, appleId: null, hasAudio: false }];
  assert.deepEqual(Prep.missingCards(all).map((c) => c.card), [2]);
});

test("missingCards: nur Karten ohne Apple-ID, nach Nummer sortiert", () => {
  const all = [{ card: 9, appleId: null }, { card: 2, appleId: "1" }, { card: 3, appleId: null }];
  assert.deepEqual(Prep.missingCards(all).map((c) => c.card), [3, 9]);
});

test("prepareCards: speichert Treffer, merkt sich Karten ohne Treffer", async () => {
  const saved = [];
  const progress = [];
  const result = await Prep.prepareCards(cards(1, 2, 3), {
    ...fast,
    find: async (c) => (c.card === 2 ? null : `id${c.card}`),
    save: async (c, id) => { saved.push([c.card, id]); return "ok"; },
    onProgress: (p) => progress.push(p.done),
  });
  assert.deepEqual(saved, [[1, "id1"], [3, "id3"]]);
  assert.deepEqual(result, { total: 3, done: 3, found: 2, notFound: [2], errors: 0, stopped: null });
  assert.deepEqual(progress, [1, 2, 3]);
});

test("prepareCards: ohne PIN sofort aufhören", async () => {
  let finds = 0;
  const result = await Prep.prepareCards(cards(1, 2, 3), {
    ...fast,
    find: async () => { finds++; return "x"; },
    save: async () => "denied",
  });
  assert.equal(result.stopped, "denied");
  assert.equal(result.done, 0);
  assert.equal(finds, 1);
});

test("prepareCards: einzelne Fehler überspringen, zu viele hintereinander abbrechen", async () => {
  const some = await Prep.prepareCards(cards(1, 2, 3), {
    ...fast,
    find: async (c) => { if (c.card === 2) throw new Error("Netz"); return "x"; },
    save: async () => "ok",
  });
  assert.deepEqual([some.found, some.errors, some.stopped], [2, 1, null]);

  const many = await Prep.prepareCards(cards(...Array.from({ length: 10 }, (_, i) => i + 1)), {
    ...fast,
    find: async () => "x",
    save: async () => "error",
  });
  assert.equal(many.stopped, "errors");
  assert.equal(many.done, Prep.MAX_ERRORS_IN_ROW);
});

test("prepareCards: Abbruch hält vor der nächsten Karte an, auch während der Pause", async () => {
  const controller = new AbortController();
  const started = Date.now();
  const result = await Prep.prepareCards(cards(1, 2, 3), {
    pauseMs: 10000,
    signal: controller.signal,
    find: async () => "x",
    save: async () => { controller.abort(); return "ok"; },
  });
  assert.equal(result.stopped, "cancel");
  assert.equal(result.done, 1);
  assert.ok(Date.now() - started < 2000, "Pause wurde nicht abgebrochen");
});
