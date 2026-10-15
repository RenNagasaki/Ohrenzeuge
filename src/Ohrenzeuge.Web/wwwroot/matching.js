"use strict";

/* Ohrenzeuge – automatische Trefferbewertung (SPEC 8.2), ohne DOM: Suchbegriffe bilden und Kandidaten aus der
   Apple-Music-Katalogsuche bewerten. Im Browser als window.OzMatching, in Node (Tests unter tests/js) per require().
   Bewusst nur in JS (Begründung in SPEC 8.2): Das Backend spricht nicht mit Apple, eine C#-Kopie liefe nie. */

(function (root) {
  const MIN_TITLE = 0.6;   // schwächere Titel scheiden sofort aus
  const MIN_ARTIST = 0.5;  // ohne cast muss auch der Interpret passen
  const MIN_SCORE = 0.6;   // darunter gilt „kein Treffer“

  // Karaoke, Tribute, Cover, Remix, Spieluhr … Abzug, sofern das Gesuchte das Wort nicht selbst enthält.
  const JUNK = ["karaoke", "tribute", "made famous", "originally performed", "in the style of",
    "cover", "lullaby", "8-bit", "8 bit", "piano version", "music box", "workout", "remix"];
  // Nur am Wortanfang: „Covers“ und „Remixed“ zählen, „Discovery“ oder „Recovery“ nicht.
  const JUNK_RE = JUNK.map((j) => new RegExp(`(?<![\\p{L}\\p{N}])${j}`, "u"));

  // Kleinschreibung, Klammerzusätze und „ - Remastered“-Anhänge weg, Diakritika weg, nur Buchstaben und Ziffern.
  function norm(s) {
    return (s || "").toLowerCase()
      .replace(/\(.*?\)|\[.*?\]/g, " ")
      .replace(/\s[-–]\s.*$/, " ")
      .replace(/&/g, " and ")
      .normalize("NFD").replace(/[̀-ͯ]/g, "")
      .replace(/[^\p{L}\p{N}]+/gu, " ")
      .trim();
  }

  // Jaccard-Ähnlichkeit zweier normalisierter Texte über ihre Wörter.
  function jaccard(a, b) {
    if (!a || !b) return 0;
    const x = new Set(a.split(" ")), y = new Set(b.split(" "));
    let inter = 0;
    x.forEach((w) => { if (y.has(w)) inter++; });
    return inter / (x.size + y.size - inter);
  }

  // Exakt 1, Anfang gleich 0,9, enthalten 0,8, sonst Jaccard.
  function titleScore(want, got) {
    const a = norm(want), b = norm(got);
    if (!a || !b) return 0;
    if (a === b) return 1;
    if (b.startsWith(a) || a.startsWith(b)) return 0.9;
    if (b.includes(a) || a.includes(b)) return 0.8;
    return jaccard(a, b);
  }

  // Mehrere Interpreten, getrennt bei „,“, „&“, „feat.“, „ft.“, „and“, „vs.“.
  function splitArtists(a) {
    return (a || "").split(/\s*(?:,|&|\bfeat\.?|\bft\.?|\band\b|\bvs\.?)\s*/i).map((s) => s.trim()).filter((s) => s.length > 1);
  }

  // Ganzer Interpret enthalten 1, ein einzelner Interpret enthalten 0,9, sonst Jaccard.
  function artistScore(want, got) {
    const g = norm(got), full = norm(want);
    if (!g || !full) return 0;
    if (full === g || g.includes(full) || full.includes(g)) return 1;
    for (const part of splitArtists(want)) {
      const n = norm(part);
      if (n.length > 2 && (g.includes(n) || n.includes(g))) return 0.9;
    }
    return jaccard(full, g);
  }

  function isJunk(song, attributes) {
    const hay = `${attributes.name} ${attributes.artistName} ${attributes.albumName}`.toLowerCase();
    const want = `${song.title} ${song.artist}`.toLowerCase();
    return JUNK_RE.some((re) => re.test(hay) && !re.test(want));
  }

  // song = Karte ({ title, artist, year, cast, work }), item = Katalogtreffer ({ id, attributes: { name, artistName,
  // albumName, releaseDate } }). Liefert die Punktzahl oder -1, wenn Titel bzw. Interpret zu schwach sind.
  function scoreCandidate(song, item) {
    const a = (item && item.attributes) || {};
    const t = titleScore(song.title, a.name);
    if (t < MIN_TITLE) return -1;
    let ar = artistScore(song.artist, a.artistName);
    let s;
    if (song.cast) {
      // Ensemble oder Synchronfassung: Werktitel gegen Albumname zählt wie der Interpret (nur mit Werk).
      if (song.work) ar = Math.max(ar, jaccard(norm(song.work), norm(a.albumName)));
      s = 0.7 * t + 0.3 * ar;
    } else {
      if (ar < MIN_ARTIST) return -1;
      s = 0.6 * t + 0.4 * ar;
    }
    const y = parseInt((a.releaseDate || "").slice(0, 4), 10);
    if (song.year && y && Math.abs(song.year - y) <= 1) s += 0.1;
    if (isJunk(song, a)) s -= 0.5;
    return s;
  }

  // Suchbegriffe in dieser Reihenfolge: „Titel + erster Interpret“ (bei cast „Titel + Werk“, Werk ohne
  // „ – Untertitel“), danach nur „Titel“. Der erste Begriff belegt auch die Suche „Anderen Treffer wählen“ vor.
  function searchTerms(song) {
    const work = song.work ? song.work.replace(/\s[–-]\s.*$/, "") : "";
    const first = song.cast && work ? work : (splitArtists(song.artist)[0] || song.artist || "");
    return [`${song.title} ${first}`.trim(), song.title];
  }

  // Bester Kandidat einer Suche: { item, score } oder null, wenn keiner MIN_SCORE erreicht.
  function pickBest(song, items) {
    let best = null, bestScore = -1;
    for (const item of items || []) {
      const s = scoreCandidate(song, item);
      if (s > bestScore) { bestScore = s; best = item; }
    }
    return best && bestScore >= MIN_SCORE ? { item: best, score: bestScore } : null;
  }

  const api = { MIN_SCORE, norm, jaccard, titleScore, splitArtists, artistScore, scoreCandidate, searchTerms, pickBest };
  if (typeof module === "object" && module.exports) module.exports = api;
  else root.OzMatching = api;
})(this);
