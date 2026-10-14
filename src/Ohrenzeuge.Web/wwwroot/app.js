"use strict";

/* Ohrenzeuge – Musik-Ratespiel mit Apple Music (MusicKit JS v3) */

const APP_NAME = "Ohrenzeuge";
const $ = (sel) => document.querySelector(sel);
const pad = (n) => String(n).padStart(4, "0");
const errText = (err) => (err && err.message ? err.message : String(err));

const el = {
  connect: $("#connectBtn"), notice: $("#notice"),
  cardCode: $("#cardCode"), cardNo: $("#cardNo"), cardStatus: $("#cardStatus"),
  play: $("#playBtn"), restart: $("#restartBtn"), reveal: $("#revealBtn"),
  revealBox: $("#reveal"), revYear: $("#revYear"), revArt: $("#revArt"),
  revTitle: $("#revTitle"), revArtist: $("#revArtist"), revWork: $("#revWork"), revAlbum: $("#revAlbum"),
  wrong: $("#wrongBtn"),
  scanBtn: $("#scanBtn"), manualForm: $("#manualForm"), manualInput: $("#manualInput"), random: $("#randomBtn"),
  scanner: $("#scanner"), video: $("#scanVideo"), canvas: $("#scanCanvas"), scanClose: $("#scanClose"),
  picker: $("#picker"), pickerSearch: $("#pickerSearch"), pickerInput: $("#pickerInput"), pickerList: $("#pickerList"),
  pickerInfo: $("#pickerInfo"), pickerReset: $("#pickerReset"),
};

const state = {
  music: null,
  storefront: "de",
  editions: new Map(),  // slug -> { slug, code, name, color, cardCount, cards: Map(card -> Karte) }
  edition: null,        // zuletzt verwendete Edition
  current: null,        // aktuelle Karte aus der API
  appleId: null,        // aufgelöste Apple-Music-ID der aktuellen Karte
  loadToken: 0,         // verhindert, dass alte Ladevorgänge neue überschreiben
};

/* ---------- Lokaler Speicher (gespielte Karten, Admin-PIN) ---------- */

const store = {
  get(key, fallback) {
    try { const v = localStorage.getItem(key); return v ? JSON.parse(v) : fallback; } catch { return fallback; }
  },
  set(key, value) {
    try { localStorage.setItem(key, JSON.stringify(value)); } catch { /* Speicher voll oder gesperrt */ }
  },
  remove(key) {
    try { localStorage.removeItem(key); } catch { /* gesperrt */ }
  },
};

const played = store.get("oz-played", {});       // slug -> [Kartennummern]

// Song-Zuordnungen liegen seit Meilenstein 3 auf dem Server; den alten lokalen Zwischenspeicher aufräumen.
store.remove("oz-resolved");

function markPlayed(slug, card) {
  const list = played[slug] || (played[slug] = []);
  if (!list.includes(card)) list.push(card);
  store.set("oz-played", played);
}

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

function showEdition(edition) {
  el.cardCode.textContent = edition ? edition.code : "";
  if (edition) document.documentElement.style.setProperty("--accent", edition.color);
}

function cardLabel(edition, card) { return `${edition.code}-${pad(card)}`; }

/* ---------- Start ---------- */

init();

async function init() {
  if ("serviceWorker" in navigator) {
    navigator.serviceWorker.register("sw.js").catch(() => {});
  }

  bindEvents();

  try {
    await loadEditions();
  } catch (err) {
    notice(navigator.onLine === false
      ? "Keine Internetverbindung. Ohrenzeuge braucht Netz für die Karten und Apple Music."
      : "Die Editionen konnten nicht geladen werden: " + errText(err));
    return;
  }

  let token;
  try {
    token = await fetchToken();
  } catch (err) {
    notice("Apple Music ist nicht verfügbar: " + errText(err));
    return;
  }

  try {
    const MK = await waitForMusicKit();
    await MK.configure({
      developerToken: token.token,
      app: { name: APP_NAME, build: "1.0.0" },
      storefrontId: state.storefront,
    });
    state.music = MK.getInstance();
    state.music.addEventListener("playbackStateDidChange", onPlaybackChange);
    state.music.addEventListener("nowPlayingItemDidChange", maskNowPlaying);
    state.music.addEventListener("authorizationStatusDidChange", updateConnectChip);
    updateConnectChip();
    if (!state.music.isAuthorized) {
      notice("Nicht verbunden: Es laufen nur 30-Sekunden-Vorschauen. Für ganze Songs oben auf „Apple Music verbinden“ tippen.");
    }
  } catch (err) {
    // Häufigste Ursache: Die aufgerufene Adresse fehlt im origin-Claim des Tokens.
    notice(`Apple Music konnte nicht gestartet werden: ${errText(err)}. ` +
      `Prüfen, ob diese Adresse (${location.origin}) auf dem Server in App:AllowedOrigins eingetragen ist.`);
  }
}

async function getJson(url) {
  const res = await fetch(url, { cache: "no-store" });
  let body = null;
  try { body = await res.json(); } catch { /* kein JSON */ }
  if (!res.ok) throw new Error((body && body.error) || `Server antwortet mit ${res.status}`);
  return body;
}

// Schreibzugriff auf die API. Schickt die gemerkte Admin-PIN mit; bei 401 und askPin einmal nachfragen.
async function sendJson(method, url, body, { askPin = false } = {}) {
  for (let attempt = 0; ; attempt++) {
    const headers = { "Content-Type": "application/json" };
    const pin = store.get("oz-admin-pin", "");
    if (pin) headers["X-Admin-Pin"] = pin;
    const res = await fetch(url, { method, headers, body: body ? JSON.stringify(body) : undefined, cache: "no-store" });
    let data = null;
    try { data = await res.json(); } catch { /* kein JSON */ }
    if (res.status === 401) {
      store.remove("oz-admin-pin");
      if (askPin && attempt === 0) {
        const entered = prompt(`${(data && data.error) || "Für Änderungen ist die Admin-PIN nötig."} PIN eingeben:`);
        if (entered && entered.trim()) {
          store.set("oz-admin-pin", entered.trim());
          continue;
        }
      }
    }
    return { ok: res.ok, status: res.status, data };
  }
}

function appleIdUrl(slug, card) {
  return `api/editions/${encodeURIComponent(slug)}/cards/${card}/apple-id`;
}

// Übernimmt den vom Server gemeldeten gültigen Stand in die geladene Karte.
function applyAppleId(song, data) {
  if (!data || !("appleId" in data)) return;
  song.appleId = data.appleId;
  song.appleIdSource = data.appleIdSource;
}

// Automatischen Treffer speichern, damit andere Geräte nicht neu suchen. Fehler sind hier nicht schlimm:
// Ohne PIN gilt der Treffer eben nur in dieser Sitzung; bei 409 gibt es schon eine manuelle Zuordnung.
async function saveAutoMatch(edition, song, id) {
  song.appleId = id;
  song.appleIdSource = "auto";
  try {
    const res = await sendJson("PUT", appleIdUrl(edition.slug, song.card), { appleId: id, source: "auto" });
    if (res.ok || res.status === 409) applyAppleId(song, res.data);
  } catch { /* offline o. ä. */ }
}

async function loadEditions() {
  const list = await getJson("api/editions");
  const withCards = await Promise.all(list.map(async (e) => {
    const cards = await getJson(`api/editions/${encodeURIComponent(e.slug)}/cards`);
    return { ...e, cards: new Map(cards.map((c) => [c.card, c])) };
  }));
  for (const e of withCards) state.editions.set(e.slug, e);
  if (state.editions.size === 0) {
    notice("Auf dem Server ist keine Edition vorhanden.");
    return;
  }
  const last = store.get("oz-last-edition", null);
  state.edition = state.editions.get(last) || withCards[0];
  showEdition(state.edition);
}

async function fetchToken() {
  const t = await getJson("api/musickit/token");
  if (t.storefront) state.storefront = t.storefront;
  return t;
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
    const input = el.manualInput.value;
    el.manualInput.value = "";
    el.manualInput.blur();
    loadFromInput(input);
  });
  el.pickerReset.addEventListener("click", resetTrack);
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

// Akzeptiert "KS-42", "KS42" oder nur "42" (dann gilt die zuletzt verwendete Edition).
function loadFromInput(text) {
  const m = String(text).trim().toUpperCase().match(/^(?:([A-Z]{2,3})\s*-?\s*)?(\d{1,5})$/);
  if (!m) {
    setStatus("Bitte eine Kartennummer eingeben, zum Beispiel 42 oder KS-42.");
    return;
  }
  let edition = state.edition;
  if (m[1]) {
    edition = [...state.editions.values()].find((e) => e.code === m[1]);
    if (!edition) {
      setStatus(`Eine Edition mit dem Kürzel ${m[1]} gibt es nicht.`);
      return;
    }
  }
  if (edition) loadCard(edition.slug, parseInt(m[2], 10));
}

async function loadCard(slug, number) {
  const edition = state.editions.get(slug);
  const myLoad = ++state.loadToken;

  await stopPlayback();
  clearReveal();
  state.current = null;
  state.appleId = null;
  enableControls(false);

  if (!edition) {
    setState("idle");
    setStatus("Diese Edition gibt es nicht.");
    return;
  }

  state.edition = edition;
  store.set("oz-last-edition", edition.slug);
  showEdition(edition);
  el.cardNo.textContent = pad(number);

  const song = edition.cards.get(number);
  if (!song) {
    setState("idle");
    setStatus(`Die Karte ${cardLabel(edition, number)} gibt es nicht.`);
    return;
  }

  state.current = song;
  markPlayed(edition.slug, number);
  el.reveal.disabled = false;
  setState("loading");
  setStatus("Song wird vorbereitet …");

  if (!state.music) {
    setStatus("Apple Music ist nicht bereit. Hinweis oben beachten.");
    return;
  }

  try {
    let id = song.appleId;
    if (!id) {
      id = await findAppleId(song);
      if (id) saveAutoMatch(edition, song, id);   // nicht abwarten, die Wiedergabe geht vor
    }
    if (myLoad !== state.loadToken) return;
    if (!id) {
      setState("idle");
      setStatus("Kein passender Song bei Apple Music gefunden. Nach dem Auflösen kannst du einen Treffer wählen.");
      return;
    }
    state.appleId = id;

    await state.music.setQueue({ song: id, startPlaying: false });
    if (myLoad !== state.loadToken) return;
    setState("ready");
    setStatus("Bereit. Handy umdrehen und abspielen.");
    enableControls(true);
  } catch (err) {
    setState("idle");
    setStatus("Fehler beim Laden: " + errText(err));
  }
}

// Zieht aus allen Editionen und bevorzugt noch nicht gespielte Karten.
function randomCard() {
  const all = [];
  for (const e of state.editions.values()) {
    for (const n of e.cards.keys()) all.push([e.slug, n]);
  }
  if (all.length === 0) return;
  let pool = all.filter(([slug, n]) => !(played[slug] || []).includes(n));
  if (pool.length === 0) {
    for (const slug of Object.keys(played)) delete played[slug];
    store.set("oz-played", played);
    pool = all;
  }
  const [slug, n] = pool[Math.floor(Math.random() * pool.length)];
  loadCard(slug, n);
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
    setStatus("Wiedergabe nicht möglich: " + errText(err));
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
  } else if (document.body.dataset.state === "playing") {
    setState("ready");
    setStatus("Pausiert.");
  }
  maskNowPlaying();
}

// Sperrbildschirm und Kontrollzentrum: statt des Songtitels nur die Kartennummer zeigen.
// MusicKit setzt die Daten selbst, deshalb kurz danach überschreiben. Klappt nicht auf jedem iOS-Stand.
function maskNowPlaying() {
  if (!("mediaSession" in navigator) || !state.current || !state.edition) return;
  const title = "Karte " + cardLabel(state.edition, state.current.card);
  const set = () => {
    try {
      navigator.mediaSession.metadata = new MediaMetadata({
        title,
        artist: APP_NAME,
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

// Vor dem Auflösen darf nichts über den Song im DOM stehen.
function clearReveal() {
  el.revealBox.hidden = true;
  for (const node of [el.revYear, el.revTitle, el.revArtist, el.revWork, el.revAlbum]) node.textContent = "";
  el.revArt.removeAttribute("src");
  el.revArt.alt = "";
}

function workLine(song) {
  if (!song.work) return "";
  const details = [song.type, song.workYear].filter(Boolean).join(", ");
  return details ? `${song.work} (${details})` : song.work;
}

async function reveal() {
  const song = state.current;
  if (!song) return;

  el.revYear.textContent = song.year || "";
  el.revTitle.textContent = song.title;
  el.revArtist.textContent = song.artist;
  el.revWork.textContent = workLine(song);
  el.revWork.hidden = !song.work;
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
  const { data } = await state.music.api.music(`/v1/catalog/${state.storefront}/search`, {
    term, types: "songs", limit,
  });
  return (data && data.results && data.results.songs && data.results.songs.data) || [];
}

async function getCatalogSong(id) {
  const { data } = await state.music.api.music(`/v1/catalog/${state.storefront}/songs/${id}`);
  return data && data.data && data.data[0];
}

async function findAppleId(song) {
  const firstArtist = splitArtists(song.artist)[0] || song.artist;
  const work = song.work ? song.work.replace(/\s[–-]\s.*$/, "") : "";
  const terms = song.cast && work ? [`${song.title} ${work}`, song.title] : [`${song.title} ${firstArtist}`, song.title];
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
    .normalize("NFD").replace(/[̀-ͯ]/g, "")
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
    if (song.work) ar = Math.max(ar, jaccard(norm(song.work), norm(a.albumName)));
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
  el.pickerInput.value = song.cast && song.work
    ? `${song.title} ${song.work}`
    : `${song.title} ${splitArtists(song.artist)[0] || ""}`;
  el.pickerList.innerHTML = "";
  updatePickerInfo(song);
  el.picker.showModal();
  runPickerSearch(el.pickerInput.value);
}

function updatePickerInfo(song, problem) {
  const text = {
    manual: "Gespeichert: von Hand gewählt, gilt auf allen Geräten.",
    auto: "Gespeichert: automatisch gefunden.",
  }[song.appleIdSource] || (song.appleId ? "Fest in der Edition hinterlegt." : "Noch kein Treffer gespeichert.");
  el.pickerInfo.textContent = problem ? `${problem} ${text}` : text;
  el.pickerReset.hidden = !song.appleIdSource;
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
      if (item.id === state.appleId) {
        btn.classList.add("is-current");
        btn.setAttribute("aria-current", "true");
      }
      btn.addEventListener("click", () => chooseTrack(item.id));
      li.appendChild(btn);
      el.pickerList.appendChild(li);
    }
  } catch (err) {
    el.pickerList.innerHTML = "";
    const li = document.createElement("li");
    li.textContent = "Suche fehlgeschlagen: " + errText(err);
    el.pickerList.appendChild(li);
  }
}

async function chooseTrack(id) {
  const song = state.current;
  const edition = state.edition;
  if (!song || !edition) return;
  let problem = "";
  try {
    const res = await sendJson("PUT", appleIdUrl(edition.slug, song.card), { appleId: id, source: "manual" }, { askPin: true });
    if (res.ok) applyAppleId(song, res.data);
    else problem = (res.data && res.data.error) || `Server antwortet mit ${res.status}.`;
  } catch (err) {
    problem = errText(err);
  }
  if (problem) {
    // Trotzdem in dieser Sitzung verwenden, aber deutlich sagen, dass es nicht gespeichert ist.
    song.appleId = id;
    song.appleIdSource = null;
  }
  el.picker.close();
  await loadCard(edition.slug, song.card);
  await reveal();
  if (problem) setStatus(`Nur auf diesem Gerät verwendet, nicht gespeichert: ${problem}`);
}

// Gespeicherte Zuordnung löschen; danach gilt wieder die ID der Edition oder die automatische Suche.
async function resetTrack() {
  const song = state.current;
  const edition = state.edition;
  if (!song || !edition) return;
  if (!confirm(`Gespeicherte Zuordnung für ${cardLabel(edition, song.card)} entfernen?`)) return;
  try {
    const res = await sendJson("DELETE", appleIdUrl(edition.slug, song.card), null, { askPin: true });
    if (!res.ok) {
      updatePickerInfo(song, (res.data && res.data.error) || `Server antwortet mit ${res.status}.`);
      return;
    }
    applyAppleId(song, res.data);
  } catch (err) {
    updatePickerInfo(song, errText(err));
    return;
  }
  el.picker.close();
  await loadCard(edition.slug, song.card);
  await reveal();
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

// QR-Inhalt: {PublicBaseUrl}/c/{slug}/{card}. Liefert [slug, karte] oder null.
function parseCardLink(text) {
  const m = String(text).match(/\/c\/([a-z0-9-]+)\/(\d{1,5})\/?(?:[?#].*)?$/);
  return m ? [m[1], parseInt(m[2], 10)] : null;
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
    const link = code && code.data ? parseCardLink(code.data) : null;
    if (link) {
      if (navigator.vibrate) navigator.vibrate(60);
      closeScanner();
      const [slug, n] = link;
      if (state.editions.has(slug)) {
        loadCard(slug, n);
      } else {
        notice(`Diese Karte gehört zur Edition „${slug}“, die es auf diesem Server nicht gibt.`);
      }
      return;
    }
  }
  scanLoop = requestAnimationFrame(scanFrame);
}
