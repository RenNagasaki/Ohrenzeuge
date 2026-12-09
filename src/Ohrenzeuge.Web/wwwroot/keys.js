/* Ohrenzeuge – Tastaturkürzel am PC (SPEC 8.7), ohne DOM: im Browser window.OzKeys, in Node per require */
(function (root) {
  "use strict";

  const LETTERS = { r: "restart", a: "reveal", n: "next", f: "favorite" };

  // Felder, in denen getippt wird. Checkboxen, Knöpfe usw. zählen nicht: dort gelten die Kürzel weiter.
  const NON_TEXT_INPUTS = ["button", "checkbox", "color", "file", "image", "radio", "range", "reset", "submit"];
  function isTextField(node) {
    if (!node) return false;
    if (node.isContentEditable) return true;
    const tag = String(node.tagName || "").toUpperCase();
    if (tag === "TEXTAREA" || tag === "SELECT") return true;
    return tag === "INPUT" && !NON_TEXT_INPUTS.includes(String(node.type || "text").toLowerCase());
  }

  // Welche Aktion löst diese Taste aus? key = KeyboardEvent (key, ctrlKey, altKey, metaKey, repeat).
  // ctx.typing:    ein Eingabefeld hat den Fokus → keine Kürzel (nur Esc verlässt das Feld)
  // ctx.overlay:   "scanner" oder "dialog" ist offen → nur Esc für den Scanner; Dialoge schließt der Browser selbst
  // ctx.onControl: ein per Tastatur fokussierter Knopf bzw. eine Checkbox → die Leertaste bedient ihn wie gewohnt
  // Liefert "play", "restart", "reveal", "next", "favorite" (Herz der aufgelösten Karte, SPEC 19.2), "legend", "type" (Ziffer ins Eingabefeld), "close-scanner",
  // "leave-input" oder null.
  function shortcutFor(key, ctx) {
    const k = key && key.key;
    if (!k || key.ctrlKey || key.altKey || key.metaKey) return null;   // Strg+R (Neu laden) usw. bleiben beim Browser
    const c = ctx || {};
    if (k === "Escape") {
      if (c.overlay === "scanner") return "close-scanner";
      if (!c.overlay && c.typing) return "leave-input";
      return null;
    }
    if (c.overlay || c.typing || key.repeat) return null;
    if (k === " " || k === "Spacebar") return c.onControl ? null : "play";
    if (/^[0-9]$/.test(k)) return "type";
    if (k === "?") return "legend";
    return LETTERS[k.toLowerCase()] || null;
  }

  const api = { shortcutFor, isTextField };
  if (typeof module === "object" && module.exports) module.exports = api;
  else root.OzKeys = api;
})(this);
