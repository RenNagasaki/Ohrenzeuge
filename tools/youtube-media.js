#!/usr/bin/env node
"use strict";

/* Ohrenzeuge – YouTube-Treffer je Karte einer Edition suchen, den Ton als MP3 laden und eine eigene Edition mit
   `audio`- und `youtube`-Feldern schreiben (SPEC 4.1, 4.5, 18; EDITIONEN.md §9). Videos werden nicht geladen: Die App
   bettet sie beim Auflösen über den Link ein. Die Dateien landen außerhalb des Repositorys.

   Aufruf (aus der Repo-Wurzel):
     node tools/youtube-media.js <schritt> [--edition data/editions/kino-serie.json] [--out <ordner>]
                                          [--cards 1-50,77] [--redo]
   Schritte:
     find      YouTube-Treffer je Karte suchen → <out>/links.json, Prüfliste <out>/review.md
     download  Ton laden, als MP3 mit Tags aus der Karte → <out>/audio/<slug>/
     tags      Tags vorhandener MP3s aus der Karte neu schreiben (ohne Download; ganz oder per --cards)
     edition   <out>/editions-custom/<slug>.json schreiben (Karten mit MP3 bekommen `audio`, mit Treffer `youtube`)
     all       alles nacheinander
   Falscher Treffer: in links.json bei der Karte "url" ersetzen und "manual": true setzen (find lässt sie dann in
   Ruhe, download lädt neu). "skip": true lässt eine Karte ganz aus. Abbrechen und neu starten geht jederzeit.

   Braucht yt-dlp und ffmpeg (winget install yt-dlp.yt-dlp bringt beides). Pfade notfalls per YTDLP / FFMPEG. */

const fs = require("fs");
const path = require("path");
const { spawn } = require("child_process");
const L = require("./youtube-media-lib.js");

const root = path.resolve(__dirname, "..");
const SEARCH_RESULTS = 10;
const PAUSE_MS = 1500;          // zwischen zwei Anfragen an YouTube
const MAX_FAILURES_IN_ROW = 5;  // dann vermutlich gesperrt: aufhören statt weiterhämmern
// YouTube verlangt das Lösen von JS-Aufgaben; yt-dlp nimmt von sich aus nur deno, Node ist durch das Projekt ohnehin da.
// Ohne das meldet YouTube viele Videos als „not available“.
const JS_RUNTIME = ["--js-runtimes", "node"];

function parseArgs(argv) {
  const opts = { step: argv[0], edition: "data/editions/kino-serie.json", out: path.resolve(root, "..", "Ohrenzeuge-Medien"),
    cards: "", redo: false };
  for (let i = 1; i < argv.length; i++) {
    const a = argv[i];
    if (a === "--edition") opts.edition = argv[++i];
    else if (a === "--out") opts.out = argv[++i];
    else if (a === "--cards") opts.cards = argv[++i];
    else if (a === "--redo") opts.redo = true;
    else throw new Error(`Unbekannte Option: ${a}`);
  }
  if (!["find", "download", "tags", "edition", "all"].includes(opts.step)) {
    throw new Error("Schritt fehlt: find | download | edition | all (Beschreibung oben in tools/youtube-media.js)");
  }
  return opts;
}

// yt-dlp/ffmpeg: Umgebungsvariable, sonst die winget-Ablage (der PATH gilt erst in einer neuen Shell), sonst PATH.
function findTool(name, envVar) {
  if (process.env[envVar]) return process.env[envVar];
  const base = process.env.LOCALAPPDATA && path.join(process.env.LOCALAPPDATA, "Microsoft", "WinGet", "Packages");
  if (process.platform === "win32" && base && fs.existsSync(base)) {
    const pkg = name === "yt-dlp" ? "yt-dlp.yt-dlp_" : "yt-dlp.FFmpeg_";
    for (const dir of fs.readdirSync(base).filter((d) => d.startsWith(pkg))) {
      const hit = findFile(path.join(base, dir), `${name}.exe`, 3);
      if (hit) return hit;
    }
  }
  return name;
}

function findFile(dir, file, depth) {
  const direct = path.join(dir, file);
  if (fs.existsSync(direct)) return direct;
  if (depth === 0) return null;
  for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
    if (!e.isDirectory()) continue;
    const hit = findFile(path.join(dir, e.name), file, depth - 1);
    if (hit) return hit;
  }
  return null;
}

function run(cmd, args) {
  return new Promise((resolve) => {
    const p = spawn(cmd, args, { windowsHide: true });
    let out = "", err = "";
    p.stdout.on("data", (d) => { out += d; });
    p.stderr.on("data", (d) => { err += d; });
    p.on("error", (e) => resolve({ code: 127, out, err: e.message }));
    p.on("close", (code) => resolve({ code, out, err }));
  });
}

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

function lastLine(text) {
  return (text || "").trim().split(/\r?\n/).filter((l) => /ERROR|error/.test(l)).pop() || (text || "").trim().split(/\r?\n/).pop() || "";
}

function readJson(file, fallback) {
  return fs.existsSync(file) ? JSON.parse(fs.readFileSync(file, "utf8")) : fallback;
}

// Atomar schreiben: Abbruch mitten im Schreiben lässt die alte Datei stehen.
function writeJson(file, data, indent = 2) {
  fs.mkdirSync(path.dirname(file), { recursive: true });
  fs.writeFileSync(`${file}.tmp`, `${JSON.stringify(data, null, indent)}\n`);
  fs.renameSync(`${file}.tmp`, file);
}

function context(opts) {
  const editionFile = path.resolve(root, opts.edition);
  const edition = JSON.parse(fs.readFileSync(editionFile, "utf8"));
  const out = path.resolve(opts.out);
  return {
    opts, edition, out,
    names: L.fileNames(edition),
    wanted: L.parseCardRange(opts.cards),
    linksFile: path.join(out, "links.json"),
    audioDir: path.join(out, "audio", edition.slug),
    ytdlp: findTool("yt-dlp", "YTDLP"),
    ffmpeg: findTool("ffmpeg", "FFMPEG"),
  };
}

function loadLinks(ctx) {
  const links = readJson(ctx.linksFile, { edition: ctx.edition.slug, cards: {} });
  if (links.edition !== ctx.edition.slug) throw new Error(`${ctx.linksFile} gehört zur Edition "${links.edition}".`);
  return links;
}

async function search(ctx, query) {
  const r = await run(ctx.ytdlp, [...JS_RUNTIME, "--flat-playlist", "-J", "--no-warnings", `ytsearch${SEARCH_RESULTS}:${query}`]);
  if (r.code !== 0) throw new Error(lastLine(r.err) || `yt-dlp Exit ${r.code}`);
  return (JSON.parse(r.out).entries || []).map((e) => ({
    id: e.id, title: e.title, channel: e.channel || e.uploader || "", duration: e.duration, view_count: e.view_count,
  }));
}

async function find(ctx) {
  const links = loadLinks(ctx);
  const todo = ctx.edition.cards.filter((c) => ctx.wanted(c.card)).filter((c) => {
    const l = links.cards[c.card];
    return !(l && (l.manual || l.skip)) && (ctx.opts.redo || !l || !l.url);
  });
  console.log(`Suche: ${todo.length} Karten.`);
  let failures = 0, i = 0;
  for (const card of todo) {
    i++;
    const label = L.cardLabel(ctx.edition, card.card);
    let best = [], used = [];
    try {
      for (const q of L.searchQueries(card)) {
        used.push(q);
        const ranked = L.rankEntries(card, await search(ctx, q));
        best = [...best, ...ranked.filter((r) => !best.some((b) => b.entry.id === r.entry.id))].sort((a, b) => b.score - a.score);
        await sleep(PAUSE_MS);
        if (L.isConfident(best[0])) break;
      }
      failures = 0;
    } catch (e) {
      console.log(`${label}  Fehler: ${e.message}`);
      if (++failures >= MAX_FAILURES_IN_ROW) { console.log("Zu viele Fehler in Folge, Abbruch (später neu starten)."); break; }
      await sleep(5000);
      continue;
    }
    const hit = best[0] && best[0].score >= L.MIN_SCORE ? best[0] : null;
    links.cards[card.card] = {
      label, song: `${card.title} – ${card.artist}${card.work ? ` (${card.work})` : ""}`,
      url: hit ? `https://www.youtube.com/watch?v=${hit.entry.id}` : null,
      score: hit ? hit.score : null,
      source: hit ? hit.source : null,
      found: hit ? `${hit.entry.title} [${hit.entry.channel}]` : null,
      queries: used,
      alternatives: best.slice(hit ? 1 : 0, 4).map((r) => ({ url: `https://www.youtube.com/watch?v=${r.entry.id}`, score: r.score, source: r.source, found: `${r.entry.title} [${r.entry.channel}]` })),
      manual: false,
    };
    writeJson(ctx.linksFile, links);
    console.log(`[${i}/${todo.length}] ${label}  ${hit ? `${hit.score.toFixed(2)}  ${hit.entry.title} [${hit.entry.channel}]` : "KEIN TREFFER"}`);
  }
  writeReview(ctx, links);
}

// Prüfliste: Karten ohne Treffer und mit knappen Treffern, damit der Mensch nur die anschauen muss.
function writeReview(ctx, links) {
  const rows = ctx.edition.cards.map((c) => links.cards[c.card]).filter(Boolean)
    .filter((l) => !l.manual && !l.skip && !L.isConfident(l.url ? l : null));
  const md = [`# Prüfliste ${ctx.edition.name}`, "",
    `${rows.length} Karten ohne sicheren Treffer (Punkte unter ${L.REVIEW_SCORE} oder Quelle weder Topic-Kanal noch Interpret noch offiziell). Korrektur in links.json: "url" ersetzen, "manual": true.`, ""];
  for (const l of rows) {
    md.push(`- **${l.label}** ${l.song}`);
    md.push(l.url ? `  - gewählt (${l.score}, ${l.source}): ${l.found} — ${l.url}` : "  - kein Treffer");
    for (const a of l.alternatives || []) md.push(`  - Alternative (${a.score}, ${a.source}): ${a.found} — ${a.url}`);
  }
  fs.writeFileSync(path.join(ctx.out, "review.md"), `${md.join("\n")}\n`);
  console.log(`Prüfliste: ${path.join(ctx.out, "review.md")} (${rows.length} Karten)`);
}

async function download(ctx) {
  const links = loadLinks(ctx);
  fs.mkdirSync(ctx.audioDir, { recursive: true });
  const todo = ctx.edition.cards.filter((c) => ctx.wanted(c.card)).filter((c) => {
    const l = links.cards[c.card];
    if (!l || !l.url || l.skip) return false;
    const name = ctx.names.get(c.card);
    const done = l.downloaded === l.url && fs.existsSync(path.join(ctx.audioDir, `${name}.mp3`));
    return ctx.opts.redo || !done;
  });
  console.log(`Download: ${todo.length} Karten.`);
  let failures = 0, i = 0;
  for (const card of todo) {
    i++;
    const l = links.cards[card.card];
    const name = ctx.names.get(card.card);
    try {
      await fetchCard(ctx, l.url, name, card);
      l.downloaded = l.url;
      delete l.error;
      failures = 0;
      console.log(`[${i}/${todo.length}] ${l.label}  ${name}`);
    } catch (e) {
      l.error = e.message;
      console.log(`[${i}/${todo.length}] ${l.label}  Fehler: ${e.message}`);
      if (++failures >= MAX_FAILURES_IN_ROW) { writeJson(ctx.linksFile, links); console.log("Zu viele Fehler in Folge, Abbruch (später neu starten)."); break; }
      await sleep(5000);
    }
    writeJson(ctx.linksFile, links);
    await sleep(PAUSE_MS);
  }
}

// Ein Download je Karte: beste Tonspur, daraus die MP3 mit Tags aus der Karte (die Tags von YouTube
// enthielten das Upload-Datum als Jahr; der Server läse es als Veröffentlichungsjahr).
async function fetchCard(ctx, url, name, card) {
  const tmp = path.join(ctx.out, "tmp");
  fs.mkdirSync(tmp, { recursive: true });
  for (const f of fs.readdirSync(tmp)) fs.rmSync(path.join(tmp, f), { force: true });
  const args = [...JS_RUNTIME, "--no-playlist", "--no-warnings", "--no-progress", "-f", "ba/b", "-o", path.join(tmp, "source.%(ext)s")];
  if (path.isAbsolute(ctx.ffmpeg)) args.push("--ffmpeg-location", ctx.ffmpeg);
  const r = await run(ctx.ytdlp, [...args, url]);
  if (r.code !== 0) throw new Error(lastLine(r.err) || `yt-dlp Exit ${r.code}`);
  const source = fs.readdirSync(tmp).find((f) => f.startsWith("source.") && !f.endsWith(".part"));
  if (!source) throw new Error("yt-dlp hat keine Datei abgelegt");
  const src = path.join(tmp, source);

  const mp3Tmp = path.join(tmp, "audio.mp3");
  const a = await run(ctx.ffmpeg, ["-y", "-v", "error", "-i", src, "-vn", ...L.ffmpegTagArgs(L.mp3Tags(ctx.edition, card)),
    "-c:a", "libmp3lame", "-q:a", "2", mp3Tmp]);
  if (a.code !== 0) throw new Error(`ffmpeg: ${lastLine(a.err)}`);
  fs.renameSync(mp3Tmp, path.join(ctx.audioDir, `${name}.mp3`));
  fs.rmSync(src, { force: true });
}

// Tags vorhandener MP3s neu schreiben, Ton unverändert (-c copy). Ein eingebettetes Cover fiele dabei weg; die
// Dateien dieses Werkzeugs haben keins.
async function retag(ctx) {
  const todo = ctx.edition.cards.filter((c) => ctx.wanted(c.card))
    .map((c) => ({ card: c, file: path.join(ctx.audioDir, `${ctx.names.get(c.card)}.mp3`) }))
    .filter((t) => fs.existsSync(t.file));
  console.log(`Tags: ${todo.length} Dateien.`);
  let failed = 0;
  for (const { card, file } of todo) {
    const tmp = `${file}.tags.mp3`;
    const r = await run(ctx.ffmpeg, ["-y", "-v", "error", "-i", file, "-map", "0:a", ...L.ffmpegTagArgs(L.mp3Tags(ctx.edition, card)),
      "-c", "copy", tmp]);
    if (r.code !== 0) { failed++; fs.rmSync(tmp, { force: true }); console.log(`${L.cardLabel(ctx.edition, card.card)}  Fehler: ${lastLine(r.err)}`); continue; }
    fs.renameSync(tmp, file);
  }
  console.log(`Tags geschrieben: ${todo.length - failed}, Fehler: ${failed}.`);
}

function edition(ctx) {
  const links = loadLinks(ctx);
  const result = L.buildEdition(ctx.edition, (_, file) => fs.existsSync(path.join(ctx.audioDir, file)),
    (n) => { const l = links.cards[n]; return l && !l.skip ? l.url : null; });
  const file = path.join(ctx.out, "editions-custom", `${ctx.edition.slug}.json`);
  writeJson(file, result, 1);
  const n = result.cards.filter((c) => c.audio).length;
  const v = result.cards.filter((c) => c.youtube).length;
  console.log(`Edition: ${file} (${n} von ${result.cards.length} Karten mit audio, ${v} mit youtube)`);
  console.log(`Auf den Server: ${ctx.audioDir} → {Musikordner}/${ctx.edition.slug}/, die Edition nach editions-custom/ (BETRIEB.md §7, §11).`);
}

async function main() {
  const ctx = context(parseArgs(process.argv.slice(2)));
  const v = await run(ctx.ytdlp, ["--version"]);
  if (v.code !== 0 && !["edition", "tags"].includes(ctx.opts.step)) throw new Error(`yt-dlp nicht gefunden (${ctx.ytdlp}). winget install yt-dlp.yt-dlp oder YTDLP setzen.`);
  fs.mkdirSync(ctx.out, { recursive: true });
  console.log(`Edition ${ctx.edition.slug}, Ausgabe ${ctx.out}`);
  if (ctx.opts.step === "find" || ctx.opts.step === "all") await find(ctx);
  if (ctx.opts.step === "download" || ctx.opts.step === "all") await download(ctx);
  if (ctx.opts.step === "tags") await retag(ctx);
  if (ctx.opts.step === "edition" || ctx.opts.step === "all") edition(ctx);
}

main().catch((e) => { console.error(e.message); process.exit(1); });
