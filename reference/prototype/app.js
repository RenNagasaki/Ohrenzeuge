"use strict";

/* HittingStar – Musik-Ratespiel mit Apple Music (MusicKit JS v3) */

const CFG = Object.assign({ storefront: "de", appName: "HittingStar", developerToken: "" }, window.HS_CONFIG || {});
const $ = (sel) => document.querySelector(sel);
const pad = (n) => String(n).padStart(4, "0");

const el = {
  connect: $("#connectBtn"), notice: $("#notice"),
  cardNo: $("#cardNo"), cardStatus: $("#cardStatus"),
  play: $("#playBtn"), restart: $("#restartBtn"), reveal: $("#revealBtn"),
  revealBox: $("#reveal"), revYear: $("#revYear"), revArt: $("#revArt"),
  revTitle: $("#revTitle"), revArtist: $("#revArtist"), revWork: $("#revWork"), revAlbum: $("#revAlbum"),
  wrong: $("#wrongBtn"),
  scanBtn: $("#scanBtn"), manualForm: $("#manualForm"), manualInput: $("#manualInput"), random: $("#randomBtn"),
  scanner: $("#scanner"), video: $("#scanVideo"), canvas: $("#scanCanvas"), scanClose: $("#scanClose"),
  picker: $("#picker"), pickerSearch: $("#pickerSearch"), pickerInput: $("#pickerInput"), pickerList: $("#pickerList"),
};

const state = {
  music: null,
  songs: new Map(),
  current: null,      // Eintrag aus songs.json
  appleId: null,      // aufgelöste Apple-Music-ID der aktuellen Karte
  loadToken: 0,       // verhindert, dass alte Ladevorgänge neue überschreiben
};

/* ---------- Lokaler Speicher (eigene Treffer, gespielte Karten) ---------- */

const store = {
  get(key, fallback) {
    try { const v = localStorage.getItem(key); return v ? JSON.parse(v) : fallback; } catch { return fallback; }
  },
  set(key, value) {
    try { localStorage.setItem(key, JSON.stringify(value)); } catch { /* Speicher voll oder gesperrt */ }
  },
};
const resolved = store.get("hs-resolved", {});   // Karte -> Apple-ID (automatisch oder manuell gewählt)
const played = new Set(store.get("hs-played", []));

/* ---------- Oberfläche ---------- */

function setState(s) { document.body.dataset.state = s; }

function notice(text) {
  el.notice.textContent = text || "";
  el.notice.hidden = !text;
}

function setStatus(text) { el.cardStatus.textContent = text; }

function updateConnectChip() {
  const ok = state.music && state.music.isAuthorized;
  el.connect.textContent = ok ? "Apple Music verbunden" : "Apple Music verbinden";
  el.connect.classList.toggle("is-ok", !!ok);
}

function enableControls(on) {
  el.play.disabled = !on;
  el.restart.disabled = !on;
  el.reveal.disabled = !state.current;
}

/* ---------- Start ---------- */

init();

async function init() {
  if ("serviceWorker" in navigator) {
    navigator.serviceWorker.register("sw.js").catch(() => {});
  }

  try {
    const res = await fetch("songs.json", { cache: "no-cache" });
    const list = await res.json();
    for (const s of list) state.songs.set(s.card, s);
  } catch {
    notice("Die Songliste (songs.json) konnte nicht geladen werden.");
    return;
  }

  bindEvents();

  if (!CFG.developerToken || CFG.developerToken.startsWith("HIER")) {
    notice("Developer-Token fehlt. Trag ihn in config.js ein, dann funktioniert die Wiedergabe.");
    return;
  }

  try {
    const MK = await waitForMusicKit();
    await MK.configure({ developerToken: CFG.developerToken, app: { name: CFG.appName, build: "1.0.0" } });
    state.music = MK.getInstance();
    state.music.addEventListener("playbackStateDidChange", onPlaybackChange);
    state.music.addEventListener("nowPlayingItemDidChange", maskNowPlaying);
    updateConnectChip();
    if (!state.music.isAuthorized) {
      notice("Nicht verbunden: Es laufen nur 30-Sekunden-Vorschauen. Für ganze Songs oben auf „Apple Music verbinden“ tippen.");
    }
  } catch (err) {
    notice("Apple Music konnte nicht gestartet werden: " + (err && err.message ? err.message : err));
  }
}

function waitForMusicKit() {
  return new Promise((resolve, reject) => {
    if (window.MusicKit) return resolve(window.MusicKit);
    document.addEventListener("musickitloaded", () => resolve(window.MusicKit), { once: true });
    setTimeout(() => reject(new Error("MusicKit wurde nicht geladen. Internetverbindung prüfen.")), 20000);
  });
}

function bindEvents() {
  el.connect.addEventListener("click", connect);
  el.play.addEventListener("click", togglePlay);
  el.restart.addEventListener("click", restart);
  el.reveal.addEventListener("click", reveal);
  el.wrong.addEventListener("click", openPicker);
  el.scanBtn.addEventListener("click", openScanner);
  el.scanClose.addEventListener("click", closeScanner);
  el.random.addEventListener("click", randomCard);
  el.manualForm.addEventListener("submit", (e) => {
    e.preventDefault();
    const n = parseInt(el.manualInput.value, 10);
    el.manualInput.value = "";
    el.manualInput.blur();
    if (n) loadCard(n);
  });
  el.pickerSearch.addEventListener("submit", (e) => {
    e.preventDefault();
    runPickerSearch(el.pickerInput.value);
  });
}

async function connect() {
  if (!state.music) return;
  if (state.music.isAuthorized) {
    if (confirm("Verbindung zu Apple Music trennen?")) await state.music.unauthorize();
  } else {
    try {
      await state.music.authorize();
      notice("");
    } catch {
      notice("Anmeldung abgebrochen. Ohne Anmeldung laufen nur 30-Sekunden-Vorschauen.");
    }
  }
  updateConnectChip();
}

/* ---------- Karten laden ---------- */

async function loadCard(number) {
  const song = state.songs.get(number);
  const myLoad = ++state.loadToken;

  await stopPlayback();
  el.revealBox.hidden = true;
  state.current = null;
  state.appleId = null;
  enableControls(false);
  el.cardNo.textContent = pad(number);

  if (!song) {
    setState("idle");
    setStatus("Diese Karte gibt es in der Songliste nicht.");
    return;
  }

  state.current = song;
  played.add(number);
  store.set("hs-played", [...played]);
  el.reveal.disabled = false;
  setState("loading");
  setStatus("Song wird vorbereitet …");

  if (!state.music) {
    setStatus("Apple Music ist nicht bereit. Hinweis oben beachten.");
    return;
  }

  try {
    const id = song.appleId || resolved[number] || await findAppleId(song);
    if (myLoad !== state.loadToken) return;
    if (!id) {
      setState("idle");
      setStatus("Kein passender Song bei Apple Music gefunden. Nach dem Auflösen kannst du einen Treffer wählen.");
      return;
    }
    resolved[number] = id;
    store.set("hs-resolved", resolved);
    state.appleId = id;

    await state.music.setQueue({ song: id, startPlaying: false });
    if (myLoad !== state.loadToken) return;
    setState("ready");
    setStatus("Bereit. Handy umdrehen und abspielen.");
    enableControls(true);
  } catch (err) {
    setState("idle");
    setStatus("Fehler beim Laden: " + (err && err.message ? err.message : err));
  }
}

function randomCard() {
  const all = [...state.songs.keys()];
  let pool = all.filter((n) => !played.has(n));
  if (pool.length === 0) {
    played.clear();
    store.set("hs-played", []);
    pool = all;
  }
  loadCard(pool[Math.floor(Math.random() * pool.length)]);
}

/* ---------- Wiedergabe ---------- */

async function togglePlay() {
  if (!state.music || !state.appleId) return;
  try {
    if (state.music.isPlaying) {
      await state.music.pause();
    } else {
      await state.music.play();
    }
  } catch (err) {
    setStatus("Wiedergabe nicht möglich: " + (err && err.message ? err.message : err));
  }
}

async function restart() {
  if (!state.music || !state.appleId) return;
  try {
    await state.music.seekToTime(0);
    if (!state.music.isPlaying) await state.music.play();
  } catch { /* ignorieren */ }
}

async function stopPlayback() {
  if (!state.music) return;
  try { await state.music.stop(); } catch { /* nichts geladen */ }
}

function onPlaybackChange() {
  if (!state.current) return;
  if (state.music.isPlaying) {
    setState("playing");
    setStatus("Läuft …");
    maskNowPlaying();
  } else if (document.body.dataset.state === "playing") {
    setState("ready");
    setStatus("Pausiert.");
  }
}

// Sperrbildschirm und Kontrollzentrum: statt des Songtitels nur die Kartennummer zeigen.
// MusicKit setzt die Daten selbst, deshalb kurz danach überschreiben. Klappt nicht auf jedem iOS-Stand.
function maskNowPlaying() {
  if (!("mediaSession" in navigator) || !state.current) return;
  const set = () => {
    try {
      navigator.mediaSession.metadata = new MediaMetadata({
        title: "Karte " + pad(state.current.card),
        artist: "HittingStar",
        album: "",
        artwork: [{ src: "icons/icon-512.png", sizes: "512x512", type: "image/png" }],
      });
    } catch { /* nicht unterstützt */ }
  };
  set();
  setTimeout(set, 400);
  setTimeout(set, 1500);
}

/* ---------- Auflösen ---------- */

async function reveal() {
  const song = state.current;
  if (!song) return;

  el.revYear.textContent = song.year || "";
  el.revTitle.textContent = song.title;
  el.revArtist.textContent = song.artist;
  el.revWork.textContent = `${song.work} (${song.type}, ${song.workYear})`;
  el.revAlbum.textContent = "";
  el.revArt.removeAttribute("src");
  el.revealBox.hidden = false;
  setStatus(state.music && state.music.isPlaying ? "Läuft …" : "Aufgelöst.");

  if (!state.appleId || !state.music) return;
  try {
    const item = await getCatalogSong(state.appleId);
    if (!item || state.current !== song) return;
    const a = item.attributes;
    el.revTitle.textContent = a.name;
    el.revArtist.textContent = a.artistName;
    const appleYear = (a.releaseDate || "").slice(0, 4);
    el.revAlbum.textContent = [a.albumName, appleYear && `Apple Music: ${appleYear}`].filter(Boolean).join(", ");
    if (a.artwork && a.artwork.url) {
      el.revArt.src = a.artwork.url.replace("{w}", "600").replace("{h}", "600");
      el.revArt.alt = `Cover von ${a.albumName}`;
    }
  } catch { /* Details sind optional */ }
}

/* ---------- Apple-Music-Katalog ---------- */

async function catalogSearch(term, limit = 15) {
  const { data } = await state.music.api.music(`/v1/catalog/${CFG.storefront}/search`, {
    term, types: "songs", limit,
  });
  return (data && data.results && data.results.songs && data.results.songs.data) || [];
}

async function getCatalogSong(id) {
  const { data } = await state.music.api.music(`/v1/catalog/${CFG.storefront}/songs/${id}`);
  return data && data.data && data.data[0];
}

async function findAppleId(song) {
  const work = song.work.replace(/\s[–-]\s.*$/, "");
  const firstArtist = splitArtists(song.artist)[0] || song.artist;
  const terms = song.cast ? [`${song.title} ${work}`, song.title] : [`${song.title} ${firstArtist}`, song.title];
  for (const term of terms) {
    const items = await catalogSearch(term);
    let best = null, bestScore = -1;
    for (const item of items) {
      const s = scoreCandidate(song, item);
      if (s > bestScore) { bestScore = s; best = item; }
    }
    if (best && bestScore >= 0.6) return best.id;
  }
  return null;
}

/* ---------- Trefferbewertung (entspricht dem C#-Tool) ---------- */

const JUNK = ["karaoke", "tribute", "made famous", "originally performed", "in the style of",
  "cover", "lullaby", "8-bit", "8 bit", "piano version", "music box", "workout", "remix"];

function norm(s) {
  return (s || "").toLowerCase()
    .replace(/\(.*?\)|\[.*?\]/g, " ")
    .replace(/\s[-–]\s.*$/, " ")
    .replace(/&/g, " and ")
    .normalize("NFD").replace(/[\u0300-\u036f]/g, "")
    .replace(/[^\p{L}\p{N}]+/gu, " ")
    .trim();
}

function jaccard(a, b) {
  if (!a || !b) return 0;
  const x = new Set(a.split(" ")), y = new Set(b.split(" "));
  let inter = 0;
  x.forEach((w) => { if (y.has(w)) inter++; });
  return inter / (x.size + y.size - inter);
}

function titleScore(want, got) {
  const a = norm(want), b = norm(got);
  if (!a || !b) return 0;
  if (a === b) return 1;
  if (b.startsWith(a) || a.startsWith(b)) return 0.9;
  if (b.includes(a) || a.includes(b)) return 0.8;
  return jaccard(a, b);
}

function splitArtists(a) {
  return (a || "").split(/\s*(?:,|&|\bfeat\.?|\bft\.?|\band\b|\bvs\.?)\s*/i).map((s) => s.trim()).filter((s) => s.length > 1);
}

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

function scoreCandidate(song, item) {
  const a = item.attributes || {};
  const t = titleScore(song.title, a.name);
  if (t < 0.6) return -1;
  let ar = artistScore(song.artist, a.artistName);
  let s;
  if (song.cast) {
    ar = Math.max(ar, jaccard(norm(song.work), norm(a.albumName)));
    s = 0.7 * t + 0.3 * ar;
  } else {
    if (ar < 0.5) return -1;
    s = 0.6 * t + 0.4 * ar;
  }
  const y = parseInt((a.releaseDate || "").slice(0, 4), 10);
  if (song.year && y && Math.abs(song.year - y) <= 1) s += 0.1;
  const hay = `${a.name} ${a.artistName} ${a.albumName}`.toLowerCase();
  const want = `${song.title} ${song.artist}`.toLowerCase();
  if (JUNK.some((j) => hay.includes(j) && !want.includes(j))) s -= 0.5;
  return s;
}

/* ---------- Anderen Treffer wählen ---------- */

function openPicker() {
  const song = state.current;
  if (!song || !state.music) return;
  el.pickerInput.value = song.cast ? `${song.title} ${song.work}` : `${song.title} ${splitArtists(song.artist)[0] || ""}`;
  el.pickerList.innerHTML = "";
  el.picker.showModal();
  runPickerSearch(el.pickerInput.value);
}

async function runPickerSearch(term) {
  el.pickerList.innerHTML = "<li>Suche läuft …</li>";
  try {
    const items = await catalogSearch(term, 12);
    el.pickerList.innerHTML = "";
    if (items.length === 0) {
      el.pickerList.innerHTML = "<li>Keine Treffer. Suchbegriff ändern und erneut suchen.</li>";
      return;
    }
    for (const item of items) {
      const a = item.attributes;
      const li = document.createElement("li");
      const btn = document.createElement("button");
      btn.type = "button";
      const img = document.createElement("img");
      img.alt = "";
      if (a.artwork) img.src = a.artwork.url.replace("{w}", "104").replace("{h}", "104");
      const txt = document.createElement("span");
      txt.textContent = a.name;
      const small = document.createElement("small");
      small.textContent = `${a.artistName}, ${a.albumName} (${(a.releaseDate || "").slice(0, 4)})`;
      txt.appendChild(small);
      btn.append(img, txt);
      btn.addEventListener("click", () => chooseTrack(item.id));
      li.appendChild(btn);
      el.pickerList.appendChild(li);
    }
  } catch (err) {
    el.pickerList.innerHTML = "";
    const li = document.createElement("li");
    li.textContent = "Suche fehlgeschlagen: " + (err && err.message ? err.message : err);
    el.pickerList.appendChild(li);
  }
}

async function chooseTrack(id) {
  const song = state.current;
  if (!song) return;
  resolved[song.card] = id;
  store.set("hs-resolved", resolved);
  el.picker.close();
  await loadCard(song.card);
  reveal();
}

/* ---------- QR-Scanner ---------- */

let scanStream = null;
let scanLoop = 0;

async function openScanner() {
  if (!navigator.mediaDevices || !navigator.mediaDevices.getUserMedia) {
    notice("Die Kamera ist hier nicht verfügbar. Bitte die Nummer eintippen.");
    return;
  }
  if (typeof window.jsQR !== "function") {
    notice("Der QR-Scanner ist noch nicht geladen. Kurz warten und erneut versuchen.");
    return;
  }
  try {
    scanStream = await navigator.mediaDevices.getUserMedia({
      video: { facingMode: { ideal: "environment" } }, audio: false,
    });
  } catch {
    notice("Kein Kamerazugriff. In den iOS-Einstellungen die Kamera erlauben oder die Nummer eintippen.");
    return;
  }
  el.video.srcObject = scanStream;
  el.scanner.hidden = false;
  await el.video.play().catch(() => {});
  scanLoop = requestAnimationFrame(scanFrame);
}

function closeScanner() {
  cancelAnimationFrame(scanLoop);
  if (scanStream) scanStream.getTracks().forEach((t) => t.stop());
  scanStream = null;
  el.video.srcObject = null;
  el.scanner.hidden = true;
}

function scanFrame() {
  const v = el.video;
  if (v.readyState >= v.HAVE_ENOUGH_DATA && v.videoWidth) {
    const scale = Math.min(1, 640 / v.videoWidth);
    const w = Math.round(v.videoWidth * scale), h = Math.round(v.videoHeight * scale);
    const c = el.canvas;
    c.width = w; c.height = h;
    const ctx = c.getContext("2d", { willReadFrequently: true });
    ctx.drawImage(v, 0, 0, w, h);
    const code = window.jsQR(ctx.getImageData(0, 0, w, h).data, w, h, { inversionAttempts: "dontInvert" });
    if (code && code.data) {
      const m = code.data.match(/(\d{1,5})(?!.*\d)/);
      if (m) {
        if (navigator.vibrate) navigator.vibrate(60);
        closeScanner();
        loadCard(parseInt(m[1], 10));
        return;
      }
    }
  }
  scanLoop = requestAnimationFrame(scanFrame);
}
