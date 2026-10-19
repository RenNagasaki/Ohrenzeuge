/* Ohrenzeuge – Favoriten (SPEC 19), ohne DOM: im Browser window.OzFavorites, in Node per require */
(function (root) {
  "use strict";

  const PIN_MIN = 4;
  const PIN_MAX = 12;
  const EMPTY_TEXT = "Noch keine Favoriten. Setz nach dem Auflösen ein Herz.";
  const NO_MATCH_TEXT = "Kein Favorit passt zur Suche.";
  const STALE_TEXT = "Karte gibt es so nicht mehr";

  // Schlüssel einer Karte: Nummern sind nur innerhalb einer Edition eindeutig.
  function key(slug, card) {
    return `${String(slug || "").toLowerCase()}#${Number(card)}`;
  }

  // Gemerkte Karten aus GET /api/favorites (für die Herzen).
  function keysOf(items) {
    return new Set((items || []).map((i) => key(i.edition, i.card)));
  }

  // Für die Suche: klein, ohne Akzente, Leerzeichen zusammengefasst.
  function fold(text) {
    return String(text || "").normalize("NFD").replace(/[̀-ͯ]/g, "").toLowerCase().replace(/\s+/g, " ").trim();
  }

  // Suche nach Titel, Interpret und Werk; jedes Wort der Suche muss irgendwo vorkommen.
  function filter(items, query) {
    const words = fold(query).split(" ").filter(Boolean);
    if (!words.length) return items.slice();
    return items.filter((i) => {
      const hay = fold([i.title, i.artist, i.work].filter(Boolean).join(" "));
      return words.every((w) => hay.includes(w));
    });
  }

  function countText(n) {
    return n === 1 ? "1 Song" : `${n.toLocaleString("de-DE")} Songs`;
  }

  function title(name) {
    return name ? `Favoriten von ${name}` : "Favoriten";
  }

  function emptyText(total, query) {
    return total === 0 ? EMPTY_TEXT : fold(query) ? NO_MATCH_TEXT : "";
  }

  // Links nach außen, nur die vorhandenen, in fester Reihenfolge.
  function links(item) {
    return [
      { service: "apple", label: "Apple Music", url: item.appleMusicUrl },
      { service: "youtube", label: "YouTube", url: item.youTubeUrl },
      { service: "spotify", label: "Spotify", url: item.spotifyUrl },
    ].filter((l) => typeof l.url === "string" && /^https:\/\//.test(l.url));
  }

  function cardLabel(item) {
    return `${item.code}-${String(item.card).padStart(4, "0")}`;
  }

  // Zweite Zeile eines Eintrags: Interpret und Werk.
  function subline(item) {
    return [item.artist, item.work].filter(Boolean).join(" · ");
  }

  function heartLabel(on) {
    return on ? "Aus Favoriten entfernen" : "Zu Favoriten";
  }

  // Eingaben im Anmeldedialog prüfen, bevor sie zum Server gehen. Liefert eine Meldung oder "".
  function loginProblem(name, pin) {
    if (!name) return "Bitte einen Namen eingeben.";
    const p = String(pin || "").trim();
    if (p.length < PIN_MIN || p.length > PIN_MAX) return `Die PIN braucht ${PIN_MIN} bis ${PIN_MAX} Zeichen.`;
    return "";
  }

  function createQuestion(name) {
    return `Eine Favoritenliste „${name}“ gibt es noch nicht. Neu anlegen? Merk dir die PIN: Zurücksetzen kann sie nur der Betreiber, und dann ist die Liste weg.`;
  }

  function deleteQuestion(name, count) {
    return `Favoritenliste „${name}“ mit ${countText(count)} löschen? Das lässt sich nicht rückgängig machen. Zur Bestätigung die PIN eingeben.`;
  }

  const api = {
    PIN_MIN, PIN_MAX, EMPTY_TEXT, NO_MATCH_TEXT, STALE_TEXT,
    key, keysOf, filter, countText, title, emptyText, links, cardLabel, subline, heartLabel, loginProblem,
    createQuestion, deleteQuestion,
  };
  if (typeof module === "object" && module.exports) module.exports = api;
  else root.OzFavorites = api;
})(this);
