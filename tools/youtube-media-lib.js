"use strict";

/* Ohrenzeuge – reine Logik für tools/youtube-media.js, ohne Netz und ohne Dateisystem: YouTube-Suchtreffer bewerten,
   Dateinamen bilden, die eigene Edition mit `audio`-Feldern erzeugen. Tests: tests/js/youtube-media.test.js.
   Die Text-Ähnlichkeit kommt aus wwwroot/matching.js (dieselbe Bewertung wie bei der Apple-Suche). */

const M = require("../src/Ohrenzeuge.Web/wwwroot/matching.js");

const MIN_SCORE = 0.6;      // darunter gilt „kein Treffer“
const REVIEW_SCORE = 1.0;   // darunter (oder aus unsicherer Quelle) steht die Karte in der Prüfliste
const MIN_SECONDS = 45;     // kürzer: Ausschnitt, Short, Werbung
const MAX_SECONDS = 12 * 60; // länger: ganzer Soundtrack, Stundenschleife, Mitschnitt

// Abzug, sofern die Karte das Wort nicht selbst enthält (nur am Wortanfang, wie in matching.js).
const JUNK = ["karaoke", "tribute", "cover", "remix", "lullaby", "8-bit", "8 bit", "music box", "piano version",
  "piano tutorial", "tutorial", "lesson", "how to play", "reaction", "react", "live", "concert", "slowed", "reverb",
  "sped up", "nightcore", "8d", "1 hour", "10 hours", "hour version", "extended", "loop", "mashup", "medley",
  "arr.", "arranged", "orchestra cover", "guitar", "ukulele", "violin cover", "drum cover", "fan made", "fanmade",
  "parody", "lyrics deutsch", "auf deutsch", "instrumental version", "acapella", "a cappella", "trailer", "scene",
  "remake", "recreat", "re-record", "rerecord", "conducts", "perform", "party", "visual edit",
  "variations", "clip:", "szene", "eröffnungsszene", "full album", "full soundtrack", "playlist", "compilation", "best of", "edit audio", "ringtone"];
const JUNK_RE = JUNK.map((j) => new RegExp(`(?<![\\p{L}\\p{N}])${j.replace(/[.*+?^${}()|[\]\\]/g, "\\$&")}`, "iu"));

// Kanalname ohne „ - Topic“, „VEVO“, „Official“: Topic-Kanäle sind die automatisch erzeugten Originalaufnahmen.
function channelArtist(channel) {
  return (channel || "").replace(/\s*-\s*Topic$/i, "").replace(/VEVO$/i, "").replace(/\bofficial\b/ig, "").trim();
}

function isTopic(channel) {
  return /\s-\sTopic$/i.test(channel || "");
}

// Titelteile: ganzer Titel, Teile um „ - “, „ | “, „: “ und Zitate in Anführungszeichen.
function titleParts(title) {
  const t = (title || "").replace(/[“”„"]/g, "\"");
  const parts = new Set([t]);
  for (const p of t.split(/\s[-–—|:]\s|\s\|\s|:\s/)) if (p.trim()) parts.add(p.trim());
  for (const m of t.matchAll(/"([^"]+)"/g)) parts.add(m[1].trim());
  return [...parts];
}

// Ganzer Titel als ein normalisierter Text (ohne den Schnitt bei „ - “, den M.norm macht).
function flat(s) {
  return M.norm((s || "").replace(/\s[-–—|:]\s/g, " "));
}

// Neu eingespielt statt Originalaufnahme: Orchester, Chöre, Solo-Instrumente, sofern nicht selbst Interpret der Karte.
const PERFORMER_RE = /symphon|orchest|philharmon|sinfoni|funkhaus|klassik|ensemble|choir|\bchor\b|quartet|cello|harp|\bpiano\b|organ\b|\bband\b/i;

// Herkunft: "topic" (automatisch erzeugte Originalaufnahme), "artist" (Kanal des Interpreten), "official"
// (offizielles Video bzw. VEVO/Label), sonst "other". Nur die ersten drei gelten als sicher.
function sourceKind(card, entry) {
  if (isTopic(entry.channel)) return "topic";
  if (M.artistScore(card.artist, channelArtist(entry.channel)) >= 0.9) return "artist";
  if (/\bofficial\b|vevo$/i.test(`${entry.title} ${entry.channel}`)) return "official";
  return "other";
}

function junkPenalty(card, entry) {
  const hay = `${entry.title} ${entry.channel}`;
  const want = `${card.title} ${card.artist} ${card.work || ""}`;
  return JUNK_RE.some((re) => re.test(hay) && !re.test(want)) ? 0.5 : 0;
}

// card = Karte ({ title, artist, work, cast }), entry = Suchtreffer von yt-dlp ({ id, title, channel, duration,
// view_count }). Liefert die Punktzahl oder -1, wenn der Treffer nicht in Frage kommt.
function scoreEntry(card, entry) {
  if (!entry || !entry.id) return -1;
  const d = entry.duration;
  if (typeof d === "number" && (d < MIN_SECONDS || d > MAX_SECONDS)) return -1;

  const parts = titleParts(entry.title);
  const whole = flat(entry.title);
  const wantTitle = M.norm(card.title);
  let t = Math.max(...parts.map((p) => M.titleScore(card.title, p)));
  if (t < 0.8 && wantTitle && ` ${whole} `.includes(` ${wantTitle} `)) t = 0.8;
  if (t < 0.6) return -1;

  const ch = channelArtist(entry.channel);
  let ar = Math.max(M.artistScore(card.artist, ch), ...parts.map((p) => M.artistScore(card.artist, p)));
  for (const a of M.splitArtists(card.artist)) {
    const n = M.norm(a);
    if (n.length > 2 && ` ${whole} `.includes(` ${n} `)) ar = Math.max(ar, 0.9);
  }
  const work = card.work ? M.norm(card.work.replace(/\s[–-]\s.*$/, "")) : "";
  const hasWork = work.length > 2 && ` ${whole} `.includes(` ${work} `);

  let s;
  if (card.cast) {
    // Ensemble oder Synchronfassung: Das Werk im Titel zählt wie der Interpret.
    if (hasWork) ar = Math.max(ar, 0.9);
    s = 0.7 * t + 0.3 * ar;
  } else {
    if (ar < 0.5 && !hasWork) return -1;
    s = 0.6 * t + 0.4 * Math.max(ar, hasWork ? 0.6 : 0);
  }
  if (hasWork) s += 0.05;
  s += { topic: 0.25, artist: 0.15, official: 0.1, other: 0 }[sourceKind(card, entry)];
  if (PERFORMER_RE.test(`${entry.title} ${entry.channel}`) && !PERFORMER_RE.test(`${card.title} ${card.artist}`)) s -= 0.25;
  if (entry.view_count > 0) s += Math.min(0.1, Math.log10(entry.view_count) / 70);
  s -= junkPenalty(card, entry);
  return Math.round(s * 1000) / 1000;
}

// Alle Treffer bewertet, beste zuerst; nur die mit Punkten ≥ 0.
function rankEntries(card, entries) {
  return (entries || [])
    .map((e) => ({ entry: e, score: scoreEntry(card, e), source: sourceKind(card, e) }))
    .filter((r) => r.score >= 0)
    .sort((a, b) => b.score - a.score);
}

// Sicher genug, um nicht weiterzusuchen und nicht in der Prüfliste zu stehen.
function isConfident(ranked) {
  return !!ranked && ranked.score >= REVIEW_SCORE && ranked.source !== "other";
}

// Suchbegriffe in dieser Reihenfolge: mit Werk (bei Scores sonst mehrdeutig, „End Title“), dann ohne.
function searchQueries(card) {
  const work = card.work ? card.work.replace(/\s[–-]\s.*$/, "") : "";
  const artist = card.cast ? "" : (M.splitArtists(card.artist)[0] || card.artist || "");
  const q = [`${artist} ${card.title} ${work}`, `${card.artist} ${card.title}`, `${card.title} ${work}`]
    .map((s) => s.replace(/\s+/g, " ").trim());
  return [...new Set(q)];
}

// Unter Windows verbotene Zeichen ersetzen; „:“ verbietet auch die Edition (EditionLoader.IsAudioPath).
function safeName(s) {
  return (s || "")
    .replace(/[\u0000-\u001f]/g, "")
    .replace(/\s*:\s*/g, " - ")
    .replace(/[\\/|]/g, "-")
    .replace(/"/g, "'")
    .replace(/[<>?*]/g, "")
    .replace(/\s+/g, " ")
    .trim()
    .replace(/[. ]+$/, "");
}

// „Titel - Interpret (Werk)“, höchstens 150 Zeichen, ohne Endung.
function baseName(card) {
  let name = `${safeName(card.title)} - ${safeName(card.artist)}`;
  if (card.work) name += ` (${safeName(card.work)})`;
  if (name.length > 150) name = name.slice(0, 150).replace(/[. -]+$/, "");
  return name;
}

// Kartennummer → Dateiname ohne Endung, für die ganze Edition eindeutig (ohne Groß/klein, wie Windows):
// Doppelte bekommen „ [KS-0042]“ angehängt.
function fileNames(edition) {
  const seen = new Map();
  for (const c of edition.cards) {
    const n = baseName(c);
    seen.set(n.toLowerCase(), (seen.get(n.toLowerCase()) || 0) + 1);
  }
  const names = new Map();
  for (const c of edition.cards) {
    const n = baseName(c);
    names.set(c.card, seen.get(n.toLowerCase()) > 1 ? `${n} [${cardLabel(edition, c.card)}]` : n);
  }
  return names;
}

function cardLabel(edition, number) {
  return `${edition.code}-${String(number).padStart(4, "0")}`;
}

// Eigene Edition: Kopie der Standard-Edition (gleicher slug, ersetzt sie auf dem Server, SPEC 4.5), jede Karte mit
// vorhandener MP3 bekommt `audio`, mit YouTube-Treffer `youtube` (Video beim Auflösen, SPEC 4.1). Karten ohne Datei
// laufen weiter über Apple Music.
function buildEdition(edition, hasAudio, youtubeFor = () => null) {
  const names = fileNames(edition);
  const cards = edition.cards.map((c) => {
    const copy = { ...c };
    delete copy.audio;
    const file = `${names.get(c.card)}.mp3`;
    if (hasAudio(c.card, file)) copy.audio = file;
    const youtube = youtubeFor(c.card);
    if (youtube) copy.youtube = youtube;
    return copy;
  });
  return { ...edition, cards };
}

// Tags der MP3 aus der Karte (nie von YouTube: dort stünde das Upload-Datum als Jahr). Album = Werk (Film, Serie,
// Spiel), Jahr = Songjahr, sonst Werkjahr. Der Server zeigt Album und Jahr beim Auflösen (SPEC 18) und entfernt die
// Tags beim Ausliefern, sie verraten also nichts vorab.
function mp3Tags(edition, card) {
  const tags = { title: card.title, artist: card.artist };
  if (card.work) tags.album = card.work;
  const year = card.year || card.workYear;
  if (year) tags.date = String(year);
  if (card.work) tags.genre = "Soundtrack";
  tags.comment = `${edition.name} ${cardLabel(edition, card.card)}`;
  return tags;
}

// Tags → ffmpeg-Argumente (ID3v2.3: TYER statt TDRC, liest jeder Player und Mp3Inspector).
function ffmpegTagArgs(tags) {
  const args = ["-map_metadata", "-1", "-id3v2_version", "3"];
  for (const [k, v] of Object.entries(tags)) if (v) args.push("-metadata", `${k}=${v}`);
  return args;
}

// „1-50,77,100-“ → Prüffunktion für Kartennummern; leer = alle.
function parseCardRange(text) {
  if (!text) return () => true;
  const ranges = text.split(",").map((p) => p.trim()).filter(Boolean).map((p) => {
    const m = /^(\d*)\s*-\s*(\d*)$/.exec(p);
    if (m) return [m[1] ? +m[1] : 1, m[2] ? +m[2] : Infinity];
    if (/^\d+$/.test(p)) return [+p, +p];
    throw new Error(`Ungültige Kartenauswahl: "${p}"`);
  });
  return (n) => ranges.some(([a, b]) => n >= a && n <= b);
}

module.exports = {
  MIN_SCORE, REVIEW_SCORE, MIN_SECONDS, MAX_SECONDS,
  channelArtist, isTopic, sourceKind, isConfident, titleParts, scoreEntry, rankEntries, searchQueries,
  safeName, baseName, fileNames, cardLabel, buildEdition, parseCardRange, mp3Tags, ffmpegTagArgs,
};
