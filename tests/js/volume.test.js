"use strict";

// Tests für die Lautstärke (wwwroot/volume.js).
// Aufruf: node --test tests/js
const test = require("node:test");
const assert = require("node:assert/strict");
const path = require("node:path");
const Volume = require(path.join(__dirname, "../../src/Ohrenzeuge.Web/wwwroot/volume.js"));

test("parse: gespeicherter Wert zwischen 0 und 1, sonst Standard", () => {
  assert.equal(Volume.parse(0.4), 0.4);
  assert.equal(Volume.parse("0"), 0);
  assert.equal(Volume.parse(3), 1);
  assert.equal(Volume.parse(-1), 0);
  for (const bad of [null, undefined, "", "laut", NaN]) assert.equal(Volume.parse(bad), Volume.DEFAULT);
});

test("fromSlider und toSlider: 0–100 am Regler, 0–1 für MusicKit", () => {
  assert.equal(Volume.fromSlider("35"), 0.35);
  assert.equal(Volume.fromSlider("150"), 1);
  assert.equal(Volume.toSlider(0.35), "35");
  assert.equal(Volume.toSlider(undefined), "100");
});

test("canSetVolume: Regler nur, wo der Browser die Lautstärke übernimmt (nicht iOS)", () => {
  const desktop = () => ({ volume: 1 });
  const ios = () => ({ get volume() { return 1; }, set volume(v) { /* iOS ignoriert das */ } });
  assert.equal(Volume.canSetVolume(desktop), true);
  assert.equal(Volume.canSetVolume(ios), false);
  assert.equal(Volume.canSetVolume(() => { throw new Error("kein Audio"); }), false);
});
