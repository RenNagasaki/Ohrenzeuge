"use strict";

/* Ohrenzeuge – „Karten vorbereiten“ (SPEC 17.6, Schritt 10a), ohne DOM: sucht für alle Karten ohne Apple-ID einer
   Edition nacheinander einen Treffer und lässt ihn speichern. Suchen und Speichern kommen von außen (app.js:
   Katalogsuche mit matching.js, PUT … source "auto"), damit sich der Ablauf in Node testen lässt (tests/js).
   Im Browser als window.OzPrepare, in Node per require(). */

(function (root) {
  const PAUSE_MS = 300;        // zwischen zwei Karten, damit Apple die Suche nicht drosselt
  const ERROR_PAUSE_MS = 5000; // nach einem Fehler länger warten (Netz weg, Drosselung)
  const MAX_ERRORS_IN_ROW = 5; // so viele Fehler hintereinander → aufhören statt die Edition durchzuprobieren

  // Karten ohne gültige Apple-ID, aufsteigend nach Nummer.
  function missingCards(cards) {
    return [...cards].filter((c) => !c.appleId && !c.hasAudio).sort((a, b) => a.card - b.card);
  }

  // Wartet ms Millisekunden; ein Abbruch beendet das Warten sofort.
  function wait(ms, signal) {
    return new Promise((resolve) => {
      if (!ms || (signal && signal.aborted)) return resolve();
      const done = () => { clearTimeout(timer); if (signal) signal.removeEventListener("abort", done); resolve(); };
      const timer = setTimeout(done, ms);
      if (signal) signal.addEventListener("abort", done);
    });
  }

  /**
   * Bereitet die Karten nacheinander vor.
   * find(card) → Apple-ID oder null; wirft bei Fehlern.
   * save(card, id) → "ok", "denied" (keine bzw. falsche PIN: aufhören) oder "error".
   * onProgress(stand) nach jeder Karte. signal: AbortSignal zum Abbrechen.
   * Ergebnis: { total, done, found, notFound: [Nummern], errors, stopped: null | "cancel" | "denied" | "errors" }.
   */
  async function prepareCards(cards, { find, save, signal, onProgress, pauseMs = PAUSE_MS, errorPauseMs = ERROR_PAUSE_MS } = {}) {
    const result = { total: cards.length, done: 0, found: 0, notFound: [], errors: 0, stopped: null };
    let errorsInRow = 0;
    for (const card of cards) {
      if (signal && signal.aborted) { result.stopped = "cancel"; break; }
      let failed = false;
      try {
        const id = await find(card);
        if (!id) {
          result.notFound.push(card.card);
        } else {
          const saved = await save(card, id);
          if (saved === "denied") { result.stopped = "denied"; break; }
          if (saved === "ok") result.found++;
          else failed = true;
        }
      } catch {
        failed = true;
      }
      if (failed) {
        result.errors++;
        errorsInRow++;
      } else {
        errorsInRow = 0;
      }
      result.done++;
      if (onProgress) onProgress({ ...result, notFound: [...result.notFound] });
      if (errorsInRow >= MAX_ERRORS_IN_ROW) { result.stopped = "errors"; break; }
      if (result.done < cards.length) await wait(failed ? errorPauseMs : pauseMs, signal);
    }
    if (!result.stopped && signal && signal.aborted && result.done < cards.length) result.stopped = "cancel";
    return result;
  }

  const api = { PAUSE_MS, MAX_ERRORS_IN_ROW, missingCards, prepareCards };
  if (typeof module === "object" && module.exports) module.exports = api;
  else root.OzPrepare = api;
})(this);
