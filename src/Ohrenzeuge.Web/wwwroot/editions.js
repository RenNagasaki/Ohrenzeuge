"use strict";

/* Ohrenzeuge – reine Editionslogik ohne DOM: Eingabe und Kartenlinks deuten, Zufallskarte ziehen, Akzentfarbe anpassen.
   Im Browser als window.OzEditions, in Node (Tests unter tests/js) per require(). */

(function (root) {
  /* ---------- Eingabe ---------- */

  // Akzeptiert "KS-42", "KS42", "ks 42" oder nur "42". Liefert { code, card } (code null bei reiner Zahl) oder null.
  function parseCardInput(text) {
    const m = String(text == null ? "" : text).trim().toUpperCase().match(/^(?:([A-Z]{2,3})\s*-?\s*)?(\d{1,5})$/);
    if (!m) return null;
    const card = parseInt(m[2], 10);
    return card > 0 ? { code: m[1] || null, card } : null;
  }

  // Kartenlink aus QR-Code oder Adresszeile: {PublicBaseUrl}/c/{slug}/{card}. Nur der Pfad zählt, nicht der
  // Host (gedruckte Karten sollen auch am lokalen Server funktionieren). Großschreibung ist erlaubt, weil manche
  // QR-Generatoren URLs für den kompakteren Alphanumerik-Modus groß schreiben.
  // Liefert { slug, card } oder null (kein Kartenlink).
  function parseCardLink(text) {
    const m = String(text == null ? "" : text).trim()
      .match(/(?:^|\/)c\/([A-Za-z0-9-]+)\/0*(\d{1,5})\/?(?:[?#].*)?$/);
    if (!m) return null;
    const card = parseInt(m[2], 10);
    return card > 0 ? { slug: m[1].toLowerCase(), card } : null;
  }

  // Bestimmt die Edition zu einer gedeuteten Eingabe.
  //   editions: Liste { slug, code, cards: Map|Set mit Kartennummern }
  //   active:   Slugs der aktivierten Editionen
  //   last:     Slug der zuletzt verwendeten Edition (oder null)
  // Ergebnis: { slug } | { error: "unknown-code" | "no-card" } | { ask: [slug, …] } (zuletzt verwendete zuerst).
  // Mit Kürzel gilt genau diese Edition, auch wenn sie nicht aktiviert ist. Bei reiner Zahl kommen nur
  // aktivierte Editionen infrage, die die Karte enthalten; bleibt mehr als eine übrig, muss gefragt werden.
  function resolveEdition(parsed, editions, active, last) {
    if (parsed.code) {
      const hit = editions.find((e) => e.code.toUpperCase() === parsed.code);
      return hit ? { slug: hit.slug } : { error: "unknown-code" };
    }
    const activeEditions = editions.filter((e) => active.includes(e.slug));
    if (activeEditions.length === 1) return { slug: activeEditions[0].slug };
    const candidates = activeEditions.filter((e) => e.cards.has(parsed.card));
    if (candidates.length === 0) return { error: "no-card" };
    if (candidates.length === 1) return { slug: candidates[0].slug };
    candidates.sort((a, b) => (b.slug === last) - (a.slug === last));
    return { ask: candidates.map((e) => e.slug) };
  }

  /* ---------- Aktivierte Editionen ---------- */

  // Gespeicherte Auswahl bereinigen: unbekannte Slugs fallen weg; bleibt nichts übrig (erster Start, Edition
  // gelöscht), sind alle Editionen aktiv.
  function normalizeActive(stored, slugs) {
    const valid = Array.isArray(stored) ? slugs.filter((s) => stored.includes(s)) : [];
    return valid.length > 0 ? valid : slugs.slice();
  }

  /* ---------- Zufallskarte ---------- */

  // Zieht aus den aktivierten Editionen und bevorzugt noch nicht gespielte Karten.
  //   editions: Liste { slug, cards: Map|Set mit Kartennummern }, played: { slug: [Nummern] }, random: () => [0, 1)
  // Ergebnis: { slug, card, reset } oder null (keine Karten). reset listet die Editionen, deren Liste gespielter
  // Karten der Aufrufer leeren soll, weil dort alles gespielt war.
  function pickRandomCard(editions, active, played, random) {
    const all = [];
    for (const e of editions) {
      if (!active.includes(e.slug)) continue;
      for (const n of e.cards.keys()) all.push([e.slug, n]);
    }
    if (all.length === 0) return null;
    const seen = (slug) => new Set((played && played[slug]) || []);
    const playedSets = new Map(editions.map((e) => [e.slug, seen(e.slug)]));
    let pool = all.filter(([slug, n]) => !playedSets.get(slug).has(n));
    let reset = [];
    if (pool.length === 0) {
      reset = editions.filter((e) => active.includes(e.slug)).map((e) => e.slug);
      pool = all;
    }
    const [slug, card] = pool[Math.min(pool.length - 1, Math.floor((random || Math.random)() * pool.length))];
    return { slug, card, reset };
  }

  // Wie viele Karten einer Edition schon gespielt sind (nur Nummern, die es in der Edition gibt).
  function playedCount(edition, played) {
    const list = (played && played[edition.slug]) || [];
    return new Set(list.filter((n) => edition.cards.has(n))).size;
  }

  /* ---------- Akzentfarbe ---------- */

  function hexToRgb(hex) {
    const m = /^#?([0-9a-f]{6})$/i.exec(String(hex).trim());
    if (!m) return null;
    const v = parseInt(m[1], 16);
    return [(v >> 16) & 255, (v >> 8) & 255, v & 255];
  }

  function rgbToHex(rgb) {
    return "#" + rgb.map((c) => Math.round(c).toString(16).padStart(2, "0")).join("").toUpperCase();
  }

  // Relative Leuchtdichte nach WCAG 2.
  function luminance(rgb) {
    const [r, g, b] = rgb.map((c) => {
      const s = c / 255;
      return s <= 0.03928 ? s / 12.92 : Math.pow((s + 0.055) / 1.055, 2.4);
    });
    return 0.2126 * r + 0.7152 * g + 0.0722 * b;
  }

  function contrastRatio(a, b) {
    const la = luminance(hexToRgb(a)), lb = luminance(hexToRgb(b));
    return (Math.max(la, lb) + 0.05) / (Math.min(la, lb) + 0.05);
  }

  // Hellt die Farbe auf bzw. dunkelt sie ab (Mischung mit Weiß bzw. Schwarz), bis sie gegen alle Hintergründe
  // mindestens minRatio Kontrast hat. Die Richtung ergibt sich aus dem ersten Hintergrund: dunkler Grund → heller.
  // Ungültige Farbe → fallback.
  function ensureContrast(hex, backgrounds, minRatio, fallback) {
    const rgb = hexToRgb(hex);
    if (!rgb) return fallback;
    const bgs = [].concat(backgrounds);
    const ok = (c) => bgs.every((bg) => contrastRatio(c, bg) >= minRatio);
    if (ok(rgbToHex(rgb))) return rgbToHex(rgb);
    const target = luminance(hexToRgb(bgs[0])) < 0.18 ? 255 : 0;
    for (let step = 1; step <= 20; step++) {
      const t = step / 20;
      const mixed = rgbToHex(rgb.map((c) => c + (target - c) * t));
      if (ok(mixed)) return mixed;
    }
    return rgbToHex([target, target, target]);
  }

  /* ---------- Karten drucken (SPEC 11) ---------- */

  // Nummernbereich für das Karten-PDF. Leere Felder = ab der ersten bzw. bis zur letzten Karte der Edition.
  //   cards: Map|Set|Array mit den Kartennummern der Edition
  // Liefert { from, to, count } (from/to null = nicht eingeschränkt) oder { error } mit deutschem Text.
  function printSelection(cards, fromText, toText) {
    const parse = (text) => {
      const t = String(text == null ? "" : text).trim();
      if (t === "") return { value: null };
      return /^\d{1,5}$/.test(t) ? { value: parseInt(t, 10) } : { error: true };
    };
    const from = parse(fromText), to = parse(toText);
    if (from.error || to.error) return { error: "Bitte nur Kartennummern eintragen." };
    if (from.value != null && to.value != null && from.value > to.value) return { error: "„Von“ ist größer als „bis“." };
    const numbers = [...(cards instanceof Map ? cards.keys() : cards)];
    const count = numbers.filter((n) => (from.value == null || n >= from.value) && (to.value == null || n <= to.value)).length;
    if (count === 0) return { error: "In diesem Bereich gibt es keine Karten." };
    return { from: from.value, to: to.value, count };
  }

  // Adresse des PDFs (relativ zur Wurzel, wie die übrigen API-Aufrufe).
  function printUrl(slug, selection, rules) {
    const query = new URLSearchParams();
    if (selection.from != null) query.set("from", selection.from);
    if (selection.to != null) query.set("to", selection.to);
    if (rules) query.set("rules", "1");
    const qs = query.toString();
    return `api/editions/${encodeURIComponent(slug)}/cards.pdf${qs ? "?" + qs : ""}`;
  }

  // Kartenbilder für Druckdienste (SPEC 11.1): Kantenlänge mit Anschnitt wie CardImageFormat.FacePixels.
  const CARD_IMAGE_PIXELS = 896;

  function imagesUrl(slug, selection) {
    const query = new URLSearchParams();
    if (selection.from != null) query.set("from", selection.from);
    if (selection.to != null) query.set("to", selection.to);
    const qs = query.toString();
    return `api/editions/${encodeURIComponent(slug)}/cards.zip${qs ? "?" + qs : ""}`;
  }

  function imagesErrorText(status, data) {
    if (data && data.error) return data.error;
    if (status === 413) return "Das Hintergrundbild ist zu groß für den Server (oder den Reverse Proxy davor). Ein kleineres Bild wählen.";
    return `Server antwortet mit ${status}.`;
  }

  function formatMegabytes(bytes) {
    return `${(bytes / 1048576).toLocaleString("de-DE", { minimumFractionDigits: 1, maximumFractionDigits: 1 })} MB`;
  }

  // Dateiname aus „attachment; filename="…"“; null, wenn keiner drinsteht.
  function attachmentName(header) {
    const match = /filename="?([^";]+)"?/i.exec(header || "");
    return match ? match[1] : null;
  }

  // Jahre beim Auflösen: groß das Spieljahr (playYear, bei Editionen mit "yearFrom": "work" das Werkjahr), klein über
  // dem Werk das andere Jahr, nur wenn es abweicht. Gleiche Regel wie CardFaces.WorkKickerYear.
  function revealYears(song) {
    const year = song.playYear != null ? song.playYear : song.year;
    let kicker = null;
    if (song.year != null && song.year !== year) kicker = `Song ${song.year}`;
    else if (song.workYear != null && song.workYear !== year) kicker = String(song.workYear);
    return { year, kicker };
  }

  // Eingebetteter YouTube-Player zur Karte (Feld youtube, SPEC 4.1), sichtbar ab dem Auflösen. Ohne Cookies
  // (youtube-nocookie), startet nicht von selbst, ohne fremde Vorschläge am Ende; enablejsapi + origin, damit die App
  // per postMessage erfährt, wann das Video läuft (youtubeStarted). Ungültige ID → null.
  function youtubeEmbedUrl(id, origin) {
    if (typeof id !== "string" || !/^[A-Za-z0-9_-]{11}$/.test(id)) return null;
    const o = origin ? `&origin=${encodeURIComponent(origin)}` : "";
    return `https://www.youtube-nocookie.com/embed/${id}?rel=0&playsinline=1&enablejsapi=1${o}`;
  }

  // Nachricht des eingebetteten Players (postMessage, JSON-Text): true, sobald das Video spielt (Zustand 1).
  // YouTube meldet das als onStateChange (info = 1) oder als infoDelivery mit info.playerState.
  function youtubeStarted(data) {
    let d = data;
    if (typeof d === "string") {
      try { d = JSON.parse(d); } catch { return false; }
    }
    if (!d || typeof d !== "object") return false;
    if (d.event === "onStateChange") return d.info === 1;
    if (d.event === "infoDelivery") return !!(d.info && d.info.playerState === 1);
    return false;
  }

  const api = { parseCardInput, parseCardLink, resolveEdition, normalizeActive, pickRandomCard, playedCount, contrastRatio, ensureContrast, printSelection, printUrl, revealYears,
    CARD_IMAGE_PIXELS, imagesUrl, imagesErrorText, formatMegabytes, attachmentName, youtubeEmbedUrl, youtubeStarted };
  if (typeof module === "object" && module.exports) module.exports = api;
  else root.OzEditions = api;
})(this);
