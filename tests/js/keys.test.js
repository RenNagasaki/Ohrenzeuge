"use strict";

// Tests für die Tastaturkürzel des Frontends (wwwroot/keys.js). Aufruf: node --test tests/js
const test = require("node:test");
const assert = require("node:assert/strict");
const path = require("node:path");
const Keys = require(path.join(__dirname, "../../src/Ohrenzeuge.Web/wwwroot/keys.js"));

const press = (key, extra = {}) => ({ key, ctrlKey: false, altKey: false, metaKey: false, repeat: false, ...extra });
const idle = {};

test("shortcutFor: Leertaste, R, A, N und ? in beiden Schreibweisen", () => {
  assert.equal(Keys.shortcutFor(press(" "), idle), "play");
  assert.equal(Keys.shortcutFor(press("r"), idle), "restart");
  assert.equal(Keys.shortcutFor(press("R", { shiftKey: true }), idle), "restart");
  assert.equal(Keys.shortcutFor(press("a"), idle), "reveal");
  assert.equal(Keys.shortcutFor(press("N"), idle), "next");
  assert.equal(Keys.shortcutFor(press("?"), idle), "legend");
  assert.equal(Keys.shortcutFor(press("x"), idle), null);
  assert.equal(Keys.shortcutFor(press("Enter"), idle), null);
});

test("shortcutFor: Ziffern wandern ins Eingabefeld", () => {
  for (const d of "0123456789") assert.equal(Keys.shortcutFor(press(d), idle), "type", d);
});

test("shortcutFor: mit Strg, Alt oder Cmd bleibt die Taste beim Browser", () => {
  assert.equal(Keys.shortcutFor(press("r", { ctrlKey: true }), idle), null);
  assert.equal(Keys.shortcutFor(press("a", { metaKey: true }), idle), null);
  assert.equal(Keys.shortcutFor(press("n", { altKey: true }), idle), null);
  assert.equal(Keys.shortcutFor(press(" ", { ctrlKey: true }), idle), null);
});

test("shortcutFor: gedrückt gehaltene Tasten lösen nicht mehrfach aus", () => {
  assert.equal(Keys.shortcutFor(press("n", { repeat: true }), idle), null);
  assert.equal(Keys.shortcutFor(press(" ", { repeat: true }), idle), null);
});

test("shortcutFor: im Eingabefeld keine Kürzel, Esc verlässt das Feld", () => {
  const typing = { typing: true };
  for (const k of [" ", "r", "a", "n", "?", "4"]) assert.equal(Keys.shortcutFor(press(k), typing), null, k);
  assert.equal(Keys.shortcutFor(press("Escape"), typing), "leave-input");
});

test("shortcutFor: bei offenem Scanner nur Esc, bei offenem Dialog gar nichts", () => {
  const scanner = { overlay: "scanner" };
  assert.equal(Keys.shortcutFor(press("Escape"), scanner), "close-scanner");
  assert.equal(Keys.shortcutFor(press(" "), scanner), null);
  assert.equal(Keys.shortcutFor(press("n"), scanner), null);
  const dialog = { overlay: "dialog", typing: true };
  assert.equal(Keys.shortcutFor(press("Escape"), dialog), null);   // schließt der Browser selbst
  assert.equal(Keys.shortcutFor(press("a"), { overlay: "dialog" }), null);
  assert.equal(Keys.shortcutFor(press("Escape"), idle), null);
});

test("shortcutFor: Leertaste auf einem per Tastatur fokussierten Knopf bedient den Knopf", () => {
  assert.equal(Keys.shortcutFor(press(" "), { onControl: true }), null);
  assert.equal(Keys.shortcutFor(press("a"), { onControl: true }), "reveal");
});

test("isTextField: Textfelder ja, Checkboxen und Knöpfe nein", () => {
  assert.equal(Keys.isTextField({ tagName: "INPUT", type: "text" }), true);
  assert.equal(Keys.isTextField({ tagName: "input", type: "search" }), true);
  assert.equal(Keys.isTextField({ tagName: "INPUT" }), true);
  assert.equal(Keys.isTextField({ tagName: "TEXTAREA" }), true);
  assert.equal(Keys.isTextField({ tagName: "DIV", isContentEditable: true }), true);
  assert.equal(Keys.isTextField({ tagName: "INPUT", type: "checkbox" }), false);
  assert.equal(Keys.isTextField({ tagName: "BUTTON" }), false);
  assert.equal(Keys.isTextField({ tagName: "BODY" }), false);
  assert.equal(Keys.isTextField(null), false);
});

test("shortcutFor: F schaltet das Herz (SPEC 19.2), nicht beim Tippen", () => {
  assert.equal(Keys.shortcutFor(press("f"), idle), "favorite");
  assert.equal(Keys.shortcutFor(press("F", { shiftKey: true }), idle), "favorite");
  assert.equal(Keys.shortcutFor(press("f"), { typing: true }), null);
  assert.equal(Keys.shortcutFor(press("f"), { overlay: "dialog" }), null);
});
