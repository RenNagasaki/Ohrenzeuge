"use strict";

/* Ohrenzeuge – Lautstärke, ohne DOM: gespeicherten Wert lesen und prüfen, ob der Browser Webseiten die Lautstärke
   ändern lässt. iOS lässt das nicht zu (HTMLMediaElement.volume bleibt dort 1, es gelten nur die Tasten am Gerät);
   dort gibt es keinen Regler. Im Browser als window.OzVolume, in Node per require(). */

(function (root) {
  const DEFAULT = 1;

  // Gespeicherter Wert (0–1) oder Standard; Unsinn fällt auf den Standard zurück.
  function parse(value) {
    // Nur Zahlen und Zahltexte: Number(null) und Number("") wären 0, also stumm.
    const n = typeof value === "number" ? value : typeof value === "string" && value.trim() !== "" ? Number(value) : NaN;
    return Number.isFinite(n) ? Math.min(1, Math.max(0, n)) : DEFAULT;
  }

  // Regler (0–100) ↔ MusicKit (0–1).
  const fromSlider = (value) => parse(Number(value) / 100);
  const toSlider = (volume) => String(Math.round(parse(volume) * 100));

  // Merkt sich ein Medienelement eine geänderte Lautstärke? createAudio liefert ein frisches <audio>.
  function canSetVolume(createAudio) {
    try {
      const audio = createAudio();
      audio.volume = 0.5;
      return Math.abs(audio.volume - 0.5) < 0.01;
    } catch {
      return false;
    }
  }

  const api = { DEFAULT, parse, fromSlider, toSlider, canSetVolume };
  if (typeof module === "object" && module.exports) module.exports = api;
  else root.OzVolume = api;
})(this);
