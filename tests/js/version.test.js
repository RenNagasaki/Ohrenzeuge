"use strict";

// Versionsnummer (wwwroot/version.js): eine Quelle für Anzeige und Service-Worker-Cache.
// Aufruf: node --test tests/js
const test = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");

const wwwroot = path.join(__dirname, "../../src/Ohrenzeuge.Web/wwwroot");

test("version.js setzt eine ganze Versionsnummer", () => {
  require(path.join(wwwroot, "version.js"));
  assert.ok(Number.isInteger(globalThis.OZ_VERSION) && globalThis.OZ_VERSION > 0);
});

test("Service Worker und Seite lesen die Nummer aus version.js, keine zweite Quelle", () => {
  const sw = fs.readFileSync(path.join(wwwroot, "sw.js"), "utf8");
  assert.match(sw, /importScripts\("version\.js"\)/);
  assert.match(sw, /"\.\/version\.js"/);
  assert.doesNotMatch(sw, /ohrenzeuge-v\d/);
  const html = fs.readFileSync(path.join(wwwroot, "index.html"), "utf8");
  assert.ok(html.indexOf('src="version.js"') < html.indexOf('src="app.js"'));
});
