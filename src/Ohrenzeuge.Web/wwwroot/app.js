"use strict";

/* Ohrenzeuge – Musik-Ratespiel mit Apple Music (MusicKit JS v3) */

const APP_NAME = "Ohrenzeuge";
const $ = (sel) => document.querySelector(sel);
const pad = (n) => String(n).padStart(4, "0");
const Ed = window.OzEditions;     // reine Editionslogik aus editions.js
const Keys = window.OzKeys;       // Tastaturkürzel aus keys.js
const Match = window.OzMatching;   // Trefferbewertung aus matching.js
const Prep = window.OzPrepare;     // „Karten vorbereiten“ aus prepare.js
const Rooms = window.OzRooms;      // Online-Raum aus rooms.js
const Volume = window.OzVolume;    // Lautstärke aus volume.js
const Aud = window.OzAudio;        // eigene Musikdateien aus audio.js
const Fav = window.OzFavorites;    // Favoriten aus favorites.js
// MusicKit-Fehler tragen nur einen Code (z. B. CONTENT_EQUIVALENT); die häufigsten in Klartext übersetzen.
const ORIGIN_HINT = `Apple lehnt den Zugang ab. Meist fehlt diese Adresse (${location.origin}) auf dem Server in App:AllowedOrigins.`;
const MK_ERRORS = {
  UNAUTHORIZED_ERROR: ORIGIN_HINT,
  CONTENT_EQUIVALENT: () => "Das Land deines Apple-Music-Kontos passt nicht zum Land der App " +
    `(Konto: ${(state.music && state.music.storefrontCountryCode) || "?"}, App:Storefront: ${state.storefront}).`,
  CONTENT_UNAVAILABLE: "Dieser Song ist bei Apple Music in diesem Land nicht verfügbar.",
  CONTENT_RESTRICTED: "Dieser Song ist durch Einschränkungen (z. B. Bildschirmzeit) gesperrt.",
  SUBSCRIPTION_ERROR: "Für ganze Songs ist ein aktives Apple-Music-Abo nötig.",
  AUTHORIZATION_ERROR: "Die Anmeldung bei Apple Music ist fehlgeschlagen.",
  TOKEN_EXPIRED: "Der Apple-Music-Zugang ist abgelaufen. Bitte die Seite neu laden.",
  USER_INTERACTION_REQUIRED: "Bitte noch einmal auf Abspielen tippen.",
  UNSUPPORTED_ERROR: "Dieser Browser kann Apple Music nicht abspielen.",
};
const errText = (err) => {
  const code = err && (err.errorCode || err.reason);
  const text = code && MK_ERRORS[code];
  if (text) return `${typeof text === "function" ? text() : text} (${code})`;
  return err && err.message ? err.message : String(err);
};

const el = {
  connect: $("#connectBtn"), musicCode: $("#musicCodeBtn"), notice: $("#notice"), appVersion: $("#appVersion"),
  volumeBox: $("#volumeBox"), volume: $("#volume"),
  cardEdition: $("#cardEdition"), cardNo: $("#cardNo"), cardStatus: $("#cardStatus"),
  play: $("#playBtn"), restart: $("#restartBtn"), reveal: $("#revealBtn"),
  revealBox: $("#reveal"), revYear: $("#revYear"), revArt: $("#revArt"), revBody: $("#revBody"),
  revTitle: $("#revTitle"), revArtist: $("#revArtist"), revAlbum: $("#revAlbum"),
  revWorkBox: $("#revWorkBox"), revWork: $("#revWork"), revWorkKicker: $("#revWorkKicker"), revPoster: $("#revPoster"),
  revealEmpty: $(".reveal-empty"),
  wrong: $("#wrongBtn"), revVideo: $("#revVideo"), revSource: $("#revSource"),
  scanBtn: $("#scanBtn"), manualForm: $("#manualForm"), manualInput: $("#manualInput"), random: $("#randomBtn"),
  scanner: $("#scanner"), video: $("#scanVideo"), canvas: $("#scanCanvas"), scanClose: $("#scanClose"), scanHint: $("#scanHint"),
  picker: $("#picker"), pickerSearch: $("#pickerSearch"), pickerInput: $("#pickerInput"), pickerList: $("#pickerList"),
  pickerInfo: $("#pickerInfo"), pickerReset: $("#pickerReset"),
  editionsBox: $("#editions"), editionsHead: $("#editionsHead"), editionList: $("#editionList"),
  ask: $("#editionAsk"), askTitle: $("#askTitle"), askList: $("#askList"),
  confirmDialog: $("#confirmDialog"), confirmText: $("#confirmText"), confirmField: $("#confirmField"),
  confirmLabel: $("#confirmLabel"), confirmInput: $("#confirmInput"), confirmCancel: $("#confirmCancel"), confirmOk: $("#confirmOk"),
  keysBtn: $("#keysBtn"), keysHelp: $("#keysHelp"), rulesBtn: $("#rulesBtn"), rulesDialog: $("#rulesDialog"),
  rulesTitle: $("#rulesTitle"), rulesBody: $("#rulesBody"), roomEdit: $("#roomEdit"),
  printBtn: $("#printBtn"), printDialog: $("#printDialog"), printForm: $("#printForm"), printEditionField: $("#printEditionField"),
  printEdition: $("#printEdition"), printFrom: $("#printFrom"), printTo: $("#printTo"), printRules: $("#printRules"),
  printInfo: $("#printInfo"), printLink: $("#printLink"),
  imagesFront: $("#imagesFront"), imagesBack: $("#imagesBack"), imagesBtn: $("#imagesBtn"), imagesInfo: $("#imagesInfo"),
  prepareBtn: $("#prepareBtn"), prepareDialog: $("#prepareDialog"), prepareEditionField: $("#prepareEditionField"),
  prepareEdition: $("#prepareEdition"), prepareCount: $("#prepareCount"), prepareProgress: $("#prepareProgress"),
  prepareInfo: $("#prepareInfo"), prepareStart: $("#prepareStart"), prepareMissing: $("#prepareMissing"),
  prepareCovers: $("#prepareCovers"), prepareCoversBtn: $("#prepareCoversBtn"), prepareCoversInfo: $("#prepareCoversInfo"),
  stage: $("#stage"), roomStage: $("#roomStage"), roomBtn: $("#roomBtn"),
  roomCode: $("#roomCode"), roomConn: $("#roomConn"), roomQr: $("#roomQr"), roomLink: $("#roomLink"), roomShare: $("#roomShare"),
  roomPlayersHead: $("#roomPlayersHead"), roomPlayers: $("#roomPlayers"), roomStatus: $("#roomStatus"),
  roomEditions: $("#roomEditions"), roomRules: $("#roomRules"), roomLeave: $("#roomLeave"),
  localBtn: $("#localBtn"), roomTitle: $("#roomTitle"), roomIntro: $("#roomIntro"), roomNameField: $("#roomNameField"),
  createHead: $("#createHead"), createSound: $("#createSound"), localNames: $("#localNames"), localNameList: $("#localNameList"),
  localAddName: $("#localAddName"), roomTicket: $("#roomTicket"), roomShareBox: $("#roomShareBox"), gameDeciders: $("#gameDeciders"),
  roomDialog: $("#roomDialog"), roomName: $("#roomName"), joinForm: $("#joinForm"), joinCode: $("#joinCode"),
  joinBtn: $("#joinBtn"), joinPreview: $("#joinPreview"), createForm: $("#createForm"), createEditions: $("#createEditions"),
  createSettings: $("#createSettings"), createOwnAudio: $("#createOwnAudio"), createHostAudio: $("#createHostAudio"), createBtn: $("#createBtn"), roomInfo: $("#roomInfo"),
  roomStart: $("#roomStart"), roomLobbyParts: document.querySelectorAll(".room-lobby"),
  roomPlayParts: document.querySelectorAll(".room-play"),
  gameTurn: $("#gameTurn"), gameEdition: $("#gameEdition"), gameCardNo: $("#gameCardNo"), gameStatus: $("#gameStatus"),
  gameListen: $("#gameListen"), gamePlay: $("#gamePlay"), gameRestart: $("#gameRestart"), gameDiscard: $("#gameDiscard"),
  gameConn: $("#gameConn"), gameSkip: $("#gameSkip"), gameEnd: $("#gameEnd"), gameDeadline: $("#gameDeadline"),
  gameDeadlineTime: $("#gameDeadlineTime"), gameDeadlineLabel: $("#gameDeadlineLabel"), gameDeadlineBar: $("#gameDeadlineBar"),
  gamePlace: $("#gamePlace"), gamePlaceList: $("#gamePlaceList"), gamePlaceBtn: $("#gamePlaceBtn"), gamePlaceInfo: $("#gamePlaceInfo"),
  gameReveal: $("#gameReveal"), gameRevealText: $("#gameRevealText"), gameRevealSlot: $("#gameRevealSlot"),
  gameNext: $("#gameNext"), gameNextHint: $("#gameNextHint"),
  gameOver: $("#gameOver"), gameResult: $("#gameResult"), gameLobby: $("#gameLobby"), gameThinking: $("#gameThinking"),
  gameChips: $("#gameChips"), gameChipsText: $("#gameChipsText"), gameSkipSong: $("#gameSkipSong"), gameBuy: $("#gameBuy"),
  gameBonusAsk: $("#gameBonusAsk"), gameBonusAskText: $("#gameBonusAskText"), gameBonusAskHint: $("#gameBonusAskHint"),
  gameBonusAskRow: $("#gameBonusAskRow"), gameBonusKnow: $("#gameBonusKnow"), gameBonusUnknown: $("#gameBonusUnknown"),
  gameBonusSkip: $("#gameBonusSkip"), gameBonusNote: $("#gameBonusNote"), gameBonusConfirm: $("#gameBonusConfirm"),
  gameBonusYes: $("#gameBonusYes"), gameBonusNo: $("#gameBonusNo"), gameBonusQuestion: $("#gameBonusQuestion"),
  gameChallenge: $("#gameChallenge"), gameChallengeText: $("#gameChallengeText"), gameChallengeList: $("#gameChallengeList"),
  gameChallengeBtn: $("#gameChallengeBtn"), gamePass: $("#gamePass"), gameChallengeWait: $("#gameChallengeWait"),
  gameResolve: $("#gameResolve"), gameChallengeInfo: $("#gameChallengeInfo"),
  gameAnnounce: $("#gameAnnounce"), gameAnnounceText: $("#gameAnnounceText"), gameAnnounceHint: $("#gameAnnounceHint"),
  gameAnnounceDone: $("#gameAnnounceDone"), gameAnnounceLamp: $("#gameAnnounceLamp"),
  favBtn: $("#favBtn"), revFav: $("#revFav"),
  favLoginDialog: $("#favLoginDialog"), favLoginForm: $("#favLoginForm"), favName: $("#favName"), favPin: $("#favPin"),
  favLoginInfo: $("#favLoginInfo"), favLoginBtn: $("#favLoginBtn"),
  favDialog: $("#favDialog"), favTitle: $("#favTitle"), favCount: $("#favCount"), favSearch: $("#favSearch"),
  favEmpty: $("#favEmpty"), favList: $("#favList"), favLogout: $("#favLogout"), favDelete: $("#favDelete"),
};

const state = {
  music: null,
  storefront: "de",
  editions: new Map(),  // slug -> { slug, code, name, description, color, cardCount, cards: Map(card -> Karte) }
  active: [],           // Slugs der aktivierten Editionen (pro Gerät gespeichert)
  edition: null,        // zuletzt verwendete Edition
  current: null,        // aktuelle Karte aus der API
  appleId: null,        // aufgelöste Apple-Music-ID der aktuellen Karte
  source: null,         // Abspieler der geladenen Karte: "file" (eigene Datei, SPEC 18) oder "apple"; null = noch keiner
  files: null,          // Musik-Code laut /api/music: { configured, unlocked }; null = unbekannt
  loadToken: 0,         // verhindert, dass alte Ladevorgänge neue überschreiben
  autoTimer: 0,         // Einzelspiel: prüft nach dem Start ohne Tipp, ob Ton kam (autoStartSolo)
  stopping: false,      // eigenes stop() läuft (kein "Song zu Ende")
  playRequestedAt: 0,   // Zeitpunkt des Tipps auf Abspielen (Messung in der Konsole)
  playFrom: 0,          // Abspielzeit beim Tipp; erst wenn sie darüber hinausläuft, ist Ton zu hören
  audible: false,       // Ton kommt wirklich (isPlaying meldet MusicKit schon vorher)
  hasPlayed: false,     // aktuelle Karte lief seit dem Laden bzw. seit dem letzten Ende
  preparing: null,      // AbortController, solange „Karten vorbereiten“ läuft
};

// Abspieler für eigene Musikdateien (SPEC 18.6): ein <audio>-Element für alle Songs, mit MusicKits Schnittstelle.
// player() ist der Abspieler der geladenen Karte; Ereignisse des jeweils anderen zählen nicht.
const filePlayer = new Aud.FilePlayer(document.createElement("audio"), {
  onChange: () => { if (player() === filePlayer) onPlaybackChange(); },
  onTime: () => { if (player() === filePlayer) onPlaybackTime(); },
  onError: onFileError,
});

function player() { return state.source === "file" ? filePlayer : state.music; }

// Favoriten (SPEC 19): Die Liste liegt auf dem Server; das Gerät kennt nur Name, Einträge und die gemerkten Karten
// (für die Herzen). Angemeldet bleibt es über das Cookie oz-favorites, nichts davon steht in localStorage.
// Herzen: U+FE0E zeigt das volle Herz als Schriftzeichen in der Akzentfarbe, sonst macht iOS ein rotes Emoji daraus.
const HEART_ON = "\u2665\uFE0E";
const HEART_OFF = "\u2661";
const fav = {
  name: null,           // Name der angemeldeten Liste, null = nicht angemeldet
  items: [],            // Einträge aus GET /api/favorites, neueste zuerst
  keys: new Set(),      // Fav.key(slug, card) der gemerkten Karten
  removed: new Set(),   // in der offenen Liste entfernt, bis zum Schließen ausgegraut („Rückgängig“)
  reveal: null,         // { slug, card } der aufgelösten Karte (Herz im Auflösen-Block)
  login: null,          // resolve des offenen Anmeldedialogs
  loginOk: false,
};

/* ---------- Lokaler Speicher (aktive Editionen, gespielte Karten, Admin-PIN) ---------- */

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
store.remove("oz-autoplay-refused");   // bis v.35 gemerkte Verweigerung, gilt nicht mehr

function markPlayed(slug, card) {
  const list = played[slug] || (played[slug] = []);
  if (!list.includes(card)) list.push(card);
  store.set("oz-played", played);
  renderEditions();
}

function resetPlayed(slugs) {
  for (const slug of slugs) delete played[slug];
  store.set("oz-played", played);
  renderEditions();
}

/* ---------- Oberfläche ---------- */

function setState(s) { document.body.dataset.state = s; }

function notice(text) {
  el.notice.textContent = text || "";
  el.notice.hidden = !text;
}

// Die Wiedergabe-Logik ist für Einzelspiel und Online-Spiel dieselbe; nur die Anzeige liegt im Spiel woanders.
function setStatus(text) { (inGame() ? el.gameStatus : el.cardStatus).textContent = text; }

function updateConnectChip() {
  const ok = state.music && state.music.isAuthorized;
  el.connect.textContent = ok ? "Apple Music verbunden" : "Nur Vorschau · Verbinden";
  el.connect.classList.toggle("is-ok", !!ok);
}

const PREVIEW_NOTICE = "Nicht verbunden: Es laufen nur 30-Sekunden-Vorschauen. Für ganze Songs oben auf „Verbinden“ tippen.";

// Ohne Anmeldung kennt MusicKit das Land des Nutzers nicht (Standard "us") und verweigert setQueue für den
// deutschen Katalog mit CONTENT_EQUIVALENT. Im Vorschau-Modus entfällt diese Prüfung.
function syncAuthorization() {
  const music = state.music;
  if (!music) return;
  applyPlaybackMode();
  updateConnectChip();
  if (!music.isAuthorized) {
    notice(state.files && state.files.unlocked
      ? "Nicht verbunden: Karten mit eigener Musikdatei laufen ganz, die übrigen nur als 30-Sekunden-Vorschau. Für ganze Songs oben auf „Verbinden“ tippen."
      : PREVIEW_NOTICE);
  } else if (music.storefrontCountryCode && music.storefrontCountryCode !== state.storefront) {
    notice(`Dein Apple-Music-Konto gehört zum Land „${music.storefrontCountryCode}“, die App sucht im Katalog „${state.storefront}“. ` +
      "Songs können deshalb fehlen. Auf dem Server App:Storefront anpassen.");
  } else {
    notice("");
  }
}

// Vorschau oder ganzer Song: im Raum für alle gleich (Rooms.usePreview, SPEC 17.2).
function applyPlaybackMode() {
  if (state.music) state.music.previewOnly = Rooms.usePreview(inRoom() ? online.room : null, state.music.isAuthorized);
}

// Geladene Karte neu einreihen: nach einem Wechsel des Anmeldestatus (richtiger Modus) und nach dem Ende
// des Songs (sonst steht die Warteschlange hinter dem Titel und der nächste Tipp spielt nichts).
async function requeueCurrent(statusText) {
  // Eine Datei muss nicht neu eingereiht werden: Nach dem Ende beginnt play() von vorn.
  if (state.source === "file") {
    if (statusText && !filePlayer.isPlaying) {
      setState("ready");
      setStatus(statusText);
      enableControls(true);
    }
    return;
  }
  if (!state.music || !state.appleId || state.music.isPlaying) return;
  const myLoad = state.loadToken;
  try {
    await queueSong(state.appleId);
    if (myLoad !== state.loadToken) return;
    setState("ready");
    setStatus(statusText || readyText());
    enableControls(true);
  } catch (err) {
    setStatus("Fehler beim Laden: " + errText(err));
  }
}

// Mit Maus und Tastatur (PC) liegt kein Handy zum Umdrehen da; dort auf die Leertaste hinweisen.
const hasKeyboard = () => !!(window.matchMedia && matchMedia("(hover: hover) and (pointer: fine)").matches);

// Läuft nur ein Ausschnitt? Apple: 30-Sekunden-Vorschau; Datei im Raum mit Regel „Nur 30-Sekunden-Vorschau“: das
// Zufallsstück (draw.clip, SPEC 18.6). Leer = ganzer Song.
function previewLabel() {
  const p = player();
  if (p === filePlayer) return inGame() && online.room.game.draw && online.room.game.draw.clip ? "30-Sekunden-Stück" : "";
  return p && p.previewOnly ? "30-Sekunden-Vorschau" : "";
}

function readyText() {
  const label = previewLabel();
  const preview = label ? ` (${label})` : "";
  return hasKeyboard()
    ? `Bereit${preview}. Abspielen mit der Leertaste.`
    : `Bereit${preview}. Handy umdrehen und abspielen.`;
}

function enableControls(on) {
  if (inGame()) {
    el.gamePlay.disabled = el.gameRestart.disabled = !on;
    return;
  }
  el.play.disabled = !on;
  el.restart.disabled = !on;
  el.reveal.disabled = !state.current;
}

// Grundfarben aus style.css; die Akzentfarbe der Edition wird dagegen auf lesbaren Kontrast gebracht (SPEC 8.8).
const DARK_BACKGROUNDS = ["#22070F", "#3A0F1A", "#2B1410"];   // velvet-deep, velvet, ink (Symbol auf dem Play-Knopf)
const TICKET_PAPER = "#F1E3C8";

function applyAccent(color) {
  const root = document.documentElement.style;
  root.setProperty("--edition", color);
  root.setProperty("--accent", Ed.ensureContrast(color, DARK_BACKGROUNDS, 4.5, "#E8B04A"));
  root.setProperty("--accent-ticket", Ed.ensureContrast(color, [TICKET_PAPER], 4.5, "#7A4A3A"));
  root.setProperty("--accent-ticket-big", Ed.ensureContrast(color, [TICKET_PAPER], 3, "#9A6A1A"));
}

// Ohne Edition (mehrere aktiv, noch keine Karte geladen) bleibt das Ticket neutral.
function showEdition(edition) {
  el.cardEdition.textContent = edition ? edition.name : "Karte";
  if (edition) applyAccent(edition.color);
}

// Für Menschen: Editionsname und Nummer. Das Kürzel (KS) dient nur der Eingabe und steht nirgends in der Anzeige.
function cardLabel(edition, card) { return `${edition.name} · ${pad(card)}`; }

/* ---------- Start ---------- */

// Auf dem iPhone gibt es keine Konsole: Fehler in den eigenen Skripten als Hinweis zeigen. Fremde Skripte (MusicKit)
// melden nur „Script error.“ ohne Datei und bleiben außen vor.
window.addEventListener("error", (e) => {
  if (!e.filename || new URL(e.filename, location.href).origin !== location.origin) return;
  const file = e.filename.split("/").pop();
  notice(`Unerwarteter Fehler: ${e.message} (${file}:${e.lineno}). Bitte melden.`);
});

init();

async function init() {
  // Version im Spielnamen (version.js): zeigt auf jedem Gerät, welcher Stand geladen ist.
  el.appVersion.textContent = `v.${window.OZ_VERSION}`;
  if ("serviceWorker" in navigator) {
    navigator.serviceWorker.register("sw.js").catch(() => {});
  }

  bindEvents();

  // Kartenlink /c/{slug}/{card} (QR-Code mit der normalen Kamera gescannt): Karte merken und die Adresse auf
  // die Startseite zurücksetzen, damit Neuladen nach „Nächste Karte“ nicht wieder die alte Karte öffnet.
  // Raumlinks /r/{code} genauso; den Platz merkt sich danach localStorage (oz-room).
  const isCardPath = /^\/c(\/|$)/.test(location.pathname);
  const link = isCardPath ? Ed.parseCardLink(location.pathname) : null;
  const isRoomPath = Rooms.isRoomPath(location.pathname);
  const roomCode = isRoomPath ? Rooms.parseRoomCode(location.pathname) : null;
  if (isCardPath || isRoomPath) history.replaceState(null, "", "./");
  if (link) setStatus("Karte wird geöffnet …");

  try {
    await loadEditions();
  } catch (err) {
    notice(navigator.onLine === false
      ? "Keine Internetverbindung. Ohrenzeuge braucht Netz für die Karten und Apple Music."
      : "Die Editionen konnten nicht geladen werden: " + errText(err));
    return;
  }

  await refreshMusicAccess();
  loadFavorites();
  // Raum nicht abwarten: Lobby und Wiederbeitritt brauchen MusicKit nicht.
  startOnline(isRoomPath, roomCode);
  await setupMusic();
  // Lief beim Wiederbeitritt schon ein Song, konnte er ohne MusicKit nicht vorbereitet werden.
  reportFullSongs();
  if (inGame() && state.source !== "file") syncGameDraw(true);   // eine Datei lief schon ohne MusicKit

  if (link) openCardLink(link);
  else if (isCardPath) notice("Dieser Kartenlink ist unvollständig. Bitte die Karte scannen oder die Nummer eintippen.");
}

// Kartenlink aus Adresszeile oder Scanner öffnen. Wie beim Kürzel gilt die Edition auch, wenn sie nicht aktiv ist.
// Unbekannte Edition: erst die Liste neu laden – die App kann seit vor dem Hinzufügen einer Edition offen sein.
async function openCardLink({ slug, card }, fresh = false) {
  if (!state.editions.has(slug)) {
    if (!fresh && await refreshEditions()) return openCardLink({ slug, card }, true);
    setStatus("Scanne eine Karte, um zu starten.");
    notice(`Diese Karte gehört zur Edition „${slug}“, die es auf diesem Server nicht gibt.`);
    return;
  }
  loadCard(slug, card);
}

// MusicKit starten. Fehler landen als Hinweis oben; die App bleibt bedienbar (loadCard meldet dann „nicht bereit“).
async function setupMusic() {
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
    applyVolume();
    state.music.addEventListener("playbackStateDidChange", () => { if (player() === state.music) onPlaybackChange(); });
    state.music.addEventListener("nowPlayingItemDidChange", maskNowPlaying);
    state.music.addEventListener("playbackTimeDidChange", () => { if (player() === state.music) onPlaybackTime(); });
    state.music.addEventListener("authorizationStatusDidChange", async () => {
      syncAuthorization();
      reportFullSongs();
      await checkUserStorefront();
      requeueCurrent();
    });
    syncAuthorization();
    checkUserStorefront();
  } catch (err) {
    // Häufigste Ursache: Die aufgerufene Adresse fehlt im origin-Claim des Tokens.
    notice(`Apple Music konnte nicht gestartet werden: ${errText(err)}. ${ORIGIN_HINT}`);
    return;
  }

  // configure() klappt auch mit falscher Origin; Apple lehnt erst die Katalogaufrufe ab. Deshalb gleich prüfen.
  try {
    await state.music.api.music(`/v1/catalog/${state.storefront}/genres`, { limit: 1 });
  } catch (err) {
    notice("Apple Music antwortet nicht wie erwartet: " + errText(err));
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
  const res = await fetchAdmin(url, {
    method, headers: { "Content-Type": "application/json" }, body: body ? JSON.stringify(body) : undefined,
  }, { askPin });
  let data = null;
  try { data = await res.json(); } catch { /* kein JSON */ }
  return { ok: res.ok, status: res.status, data };
}

// fetch mit der gemerkten Admin-PIN; bei 401 und askPin einmal nachfragen und wiederholen. Liefert die Response.
async function fetchAdmin(url, init, { askPin = false } = {}) {
  for (let attempt = 0; ; attempt++) {
    const headers = { ...(init.headers || {}) };
    const pin = store.get("oz-admin-pin", "");
    if (pin) headers["X-Admin-Pin"] = pin;
    const res = await fetch(url, { ...init, headers, cache: "no-store" });
    if (res.status === 401) {
      let data = null;
      try { data = await res.clone().json(); } catch { /* kein JSON */ }
      store.remove("oz-admin-pin");
      if (askPin && attempt === 0) {
        const entered = await askDialog({
          text: (data && data.error) || "Für Änderungen ist die Admin-PIN nötig.",
          ok: "Weiter", input: { label: "Admin-PIN", type: "password" },
        });
        if (entered && entered.trim()) {
          store.set("oz-admin-pin", entered.trim());
          continue;
        }
      }
    }
    return res;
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
    await putAutoMatch(edition, song, id);
  } catch { /* offline o. ä. */ }
}

// PUT … source "auto"; übernimmt bei Erfolg (oder 409: es gibt schon eine manuelle Zuordnung) den gültigen Stand.
async function putAutoMatch(edition, song, id, options) {
  const res = await sendJson("PUT", appleIdUrl(edition.slug, song.card), { appleId: id, source: "auto" }, options);
  if (res.ok || res.status === 409) applyAppleId(song, res.data);
  return res;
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
  state.active = Ed.normalizeActive(store.get("oz-active-editions", null), [...state.editions.keys()]);
  const last = state.editions.get(store.get("oz-last-edition", null));
  state.edition = last || state.editions.get(state.active[0]);
  showEdition(state.active.length === 1 ? state.editions.get(state.active[0]) : null);
  if (state.active.length > 1 && last) applyAccent(last.color);
  renderEditions();
  // Der Raum-Dialog kann schon offen sein (langsames Netz beim Start): seine Editionsliste mitziehen.
  if (el.roomDialog.open) renderCreateEditions();
}

/* ---------- Editionsauswahl ---------- */

const fmtCount = (n) => n.toLocaleString("de-DE");

// Liste der Editionen mit Farbe, Kartenanzahl und gespielten Karten. Mit nur einer Edition gibt es nichts zu
// wählen: dann nur eine ruhige Zeile mit Zähler und Zurücksetzen.
function renderEditions() {
  const editions = [...state.editions.values()];
  el.editionsBox.hidden = editions.length === 0;
  const single = editions.length === 1;
  el.editionsBox.classList.toggle("is-single", single);
  el.editionsHead.textContent = single ? "Edition" : "Editionen";
  el.editionList.replaceChildren(...editions.map((e) => editionItem(e, single)));
  updateInputHint();
}

function editionItem(edition, single) {
  const li = document.createElement("li");
  li.className = "edition";
  li.style.setProperty("--ed", edition.color);
  const isActive = state.active.includes(edition.slug);

  const head = document.createElement(single ? "div" : "label");
  head.className = "edition-toggle";
  if (!single) {
    const box = document.createElement("input");
    box.type = "checkbox";
    box.checked = isActive;
    // Mindestens eine Edition bleibt aktiv, sonst gäbe es nichts zu ziehen.
    box.disabled = isActive && state.active.length === 1;
    if (box.disabled) box.title = "Mindestens eine Edition bleibt aktiv.";
    box.addEventListener("change", () => setActive(edition.slug, box.checked));
    head.appendChild(box);
  }
  const swatch = document.createElement("span");
  swatch.className = "edition-swatch";
  swatch.setAttribute("aria-hidden", "true");
  const name = document.createElement("span");
  name.className = "edition-name";
  name.textContent = edition.name;
  const meta = document.createElement("small");
  meta.textContent = `${edition.code} · ${fmtCount(edition.cards.size)} Karten`;
  name.appendChild(meta);
  head.append(swatch, name);
  li.appendChild(head);

  if (edition.description && !single) {
    const desc = document.createElement("p");
    desc.className = "edition-desc";
    desc.textContent = edition.description;
    li.appendChild(desc);
  }

  const count = Ed.playedCount(edition, played);
  const line = document.createElement("p");
  line.className = "edition-played";
  line.textContent = count === 0 ? "Noch keine Karte gespielt" : `${fmtCount(count)} von ${fmtCount(edition.cards.size)} gespielt`;
  if (count > 0) {
    const reset = document.createElement("button");
    reset.type = "button";
    reset.className = "link";
    reset.textContent = "Zurücksetzen";
    reset.setAttribute("aria-label", `Gespielte Karten von ${edition.name} zurücksetzen`);
    reset.addEventListener("click", async () => {
      if (await askConfirm(`Gespielte Karten von „${edition.name}“ zurücksetzen? Der Zufall zieht dann wieder aus allen Karten.`, "Zurücksetzen")) {
        resetPlayed([edition.slug]);
      }
    });
    line.append(" · ", reset);
  }
  li.appendChild(line);
  return li;
}

function setActive(slug, on) {
  const next = on ? [...new Set([...state.active, slug])] : state.active.filter((s) => s !== slug);
  if (next.length === 0) return;
  // Reihenfolge der Editionen beibehalten, damit Hinweise und Rückfragen stabil bleiben.
  state.active = [...state.editions.keys()].filter((s) => next.includes(s));
  store.set("oz-active-editions", state.active);
  if (!state.current) showEdition(state.active.length === 1 ? state.editions.get(state.active[0]) : null);
  renderEditions();
}

function updateInputHint() {
  const codes = state.active.map((s) => state.editions.get(s).code);
  el.manualInput.placeholder = codes.length > 1
    ? `Nummer mit Kürzel, z. B. ${codes[0]}-42`
    : `Nummer, z. B. 42 oder ${codes[0]}-42`;
}

// Reine Zahl bei mehreren aktiven Editionen, die alle diese Karte haben: nachfragen.
function askEdition(card, slugs) {
  el.askTitle.textContent = `Karte ${card} aus welcher Edition?`;
  el.askList.replaceChildren(...slugs.map((slug) => {
    const edition = state.editions.get(slug);
    const btn = document.createElement("button");
    btn.type = "button";
    btn.className = "btn btn-quiet ask-option";
    btn.style.setProperty("--ed", edition.color);
    const swatch = document.createElement("span");
    swatch.className = "edition-swatch";
    swatch.setAttribute("aria-hidden", "true");
    btn.append(swatch, cardLabel(edition, card));
    btn.addEventListener("click", () => {
      el.ask.close();
      loadCard(slug, card);
    });
    return btn;
  }));
  el.ask.showModal();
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
  el.confirmCancel.addEventListener("click", () => el.confirmDialog.close("cancel"));
  el.confirmDialog.addEventListener("close", () => finishAsk(el.confirmDialog.returnValue === "ok"));
  document.addEventListener("click", unlockAudio, true);
  document.addEventListener("touchend", unlockAudio, true);
  el.connect.addEventListener("click", connect);
  el.musicCode.addEventListener("click", enterMusicCode);
  setupVolume();
  el.play.addEventListener("click", togglePlay);
  el.restart.addEventListener("click", restart);
  el.reveal.addEventListener("click", reveal);
  el.wrong.addEventListener("click", openPicker);
  el.favBtn.addEventListener("click", openFavorites);
  el.revFav.addEventListener("click", () => { if (fav.reveal) toggleFavorite(fav.reveal.slug, fav.reveal.card); });
  el.favLoginForm.addEventListener("submit", submitFavLogin);
  el.favLoginDialog.addEventListener("close", () => {
    const resolve = fav.login;
    fav.login = null;
    if (resolve) resolve(fav.loginOk);
  });
  el.favSearch.addEventListener("input", renderFavorites);
  el.favLogout.addEventListener("click", logoutFavorites);
  el.favDelete.addEventListener("click", deleteFavorites);
  el.favDialog.addEventListener("close", () => { if (fav.removed.size) loadFavorites(); });
  window.addEventListener("message", onVideoMessage);
  el.revPoster.addEventListener("error", onPosterError);
  el.revPoster.addEventListener("load", onPosterLoad);
  el.revArt.addEventListener("error", onArtError);
  el.scanBtn.addEventListener("click", openScanner);
  el.scanClose.addEventListener("click", closeScanner);
  el.keysBtn.addEventListener("click", toggleKeysHelp);
  el.rulesBtn.addEventListener("click", openRules);
  el.roomEdit.addEventListener("click", openRoomEdit);
  el.printBtn.addEventListener("click", openPrint);
  el.printForm.addEventListener("input", updatePrint);
  el.printEdition.addEventListener("change", () => {
    // Andere Edition, anderer Nummernbereich: die Grenzen der vorigen gelten nicht mehr.
    el.printFrom.value = "";
    el.printTo.value = "";
    updatePrint();
  });
  el.printForm.addEventListener("submit", (e) => e.preventDefault());
  el.imagesBtn.addEventListener("click", downloadCardImages);
  el.prepareBtn.addEventListener("click", openPrepare);
  el.prepareEdition.addEventListener("change", updatePrepare);
  el.prepareStart.addEventListener("click", togglePrepare);
  el.prepareCoversBtn.addEventListener("click", extractCovers);
  el.prepareDialog.addEventListener("close", () => { if (state.preparing) state.preparing.abort(); });
  el.roomBtn.addEventListener("click", () => openRoomDialog());
  el.localBtn.addEventListener("click", () => openRoomDialog(null, true));
  el.localAddName.addEventListener("click", () => addLocalName("", true));
  el.joinForm.addEventListener("submit", submitJoin);
  el.createForm.addEventListener("submit", submitCreate);
  el.joinCode.addEventListener("input", previewRoom);
  el.roomShare.addEventListener("click", shareRoom);
  el.roomShare.textContent = shareLabel();
  el.roomLeave.addEventListener("click", leaveRoom);
  el.roomStart.addEventListener("click", startGame);
  el.gamePlay.addEventListener("click", toggleGamePlay);
  el.gameRestart.addEventListener("click", restartGameSong);
  el.gameListen.addEventListener("click", listen);
  el.gameDiscard.addEventListener("click", () => gameCommand("DiscardCard",
    "Karte verwerfen? Der Song endet auf allen Geräten, und derselbe Spieler bekommt eine neue Karte."));
  el.gameSkip.addEventListener("click", () => gameCommand("SkipTurn",
    "Zug überspringen? Die Karte ist weg, und der nächste Spieler ist dran."));
  el.gameEnd.addEventListener("click", () => gameCommand("EndGame", "Spiel jetzt beenden? Es gibt dann keinen Sieger."));
  el.gameNext.addEventListener("click", () => gameCommand("NextTurn"));
  el.gameLobby.addEventListener("click", () => (Rooms.isLocal(online.room) ? newRound() : gameCommand("BackToLobby")));
  el.gamePlaceBtn.addEventListener("click", placeCard);
  el.gameSkipSong.addEventListener("click", () => gameCommand("SkipSong",
    "Song überspringen? Das kostet einen Chip, und du bekommst eine neue Karte."));
  el.gameBuy.addEventListener("click", () => gameCommand("BuyCard",
    "Karte kaufen? Das kostet drei Chips, und die Karte kommt ohne Anzweifeln an die richtige Stelle."));
  el.gameBonusKnow.addEventListener("click", () => gameCommand("AnswerBonus", null, true));
  el.gameBonusUnknown.addEventListener("click", () => gameCommand("AnswerBonus", null, false));
  el.gameBonusSkip.addEventListener("click", () => gameCommand("AnswerBonus", "Ohne Bonus weitermachen?", false));
  el.gameAnnounceDone.addEventListener("click", () => gameCommand("EndAnnouncement"));
  el.gameBonusYes.addEventListener("click", () => gameCommand("ConfirmBonus", null, true));
  el.gameBonusNo.addEventListener("click", () => gameCommand("ConfirmBonus", null, false));
  el.gameChallengeBtn.addEventListener("click", challengeCard);
  el.gamePass.addEventListener("click", () => (Rooms.isLocal(online.room) && online.challenger
    ? gameCommand("PassChallengeFor", null, online.challenger) : gameCommand("PassChallenge")));
  el.gameResolve.addEventListener("click", () => gameCommand("ResolveChallenges",
    "Jetzt auflösen? Wer noch nicht entschieden hat, zweifelt nicht mehr an."));
  // Enter in einem Nummernfeld öffnet das PDF wie ein Klick auf den Link (ohne Submit-Knopf sendet der Browser
  // ein Formular mit zwei Feldern nicht von selbst ab).
  for (const input of [el.printFrom, el.printTo]) {
    input.addEventListener("keydown", (e) => {
      if (e.key === "Enter" && el.printLink.getAttribute("aria-disabled") !== "true") {
        e.preventDefault();
        el.printLink.click();
      }
    });
  }
  document.addEventListener("keydown", onShortcut);
  // Im Hintergrund die Kamera freigeben; iOS hält den Strom dort ohnehin an und zeigt danach nur Schwarz.
  // iOS trennt WebSockets im Hintergrund oft ohne Meldung: bei der Rückkehr den Raum neu verbinden.
  document.addEventListener("visibilitychange", () => {
    if (document.visibilityState === "hidden") closeScanner();
    else if (online.seat && (!online.hub || online.hub.state === signalR.HubConnectionState.Disconnected)) rejoinRoom();
  });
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

/* ---------- Lautstärke ---------- */

// Regler im Kopf, gilt für Einzelspiel und Raum. Nur wo der Browser Webseiten die Lautstärke ändern lässt; iOS lässt
// das nicht zu (dort die Tasten am Gerät). Der Wert bleibt im Gerät (oz-volume).
function setupVolume() {
  if (!Volume.canSetVolume(() => document.createElement("audio"))) return;
  el.volume.value = Volume.toSlider(store.get("oz-volume", Volume.DEFAULT));
  el.volume.addEventListener("input", () => {
    store.set("oz-volume", Volume.fromSlider(el.volume.value));
    applyVolume();
  });
  el.volumeBox.hidden = false;
  applyVolume();
}

// Gilt für beide Abspieler (SPEC 18.6).
function applyVolume() {
  if (el.volumeBox.hidden) return;
  const volume = Volume.fromSlider(el.volume.value);
  filePlayer.volume = volume;
  if (state.music) state.music.volume = volume;
}

/* ---------- Tastaturkürzel (SPEC 8.7) ---------- */

// Per Tastatur (Tab) fokussierter Knopf bzw. Checkbox: Dort bedient die Leertaste das Element selbst. Nach einem
// Mausklick bleibt der Fokus zwar auf dem Knopf, die Leertaste gilt dann aber fürs Abspielen. :focus-visible taugt
// dafür nicht: Edge meldet es auch nach einem Klick, wenn vorher eine Taste gedrückt wurde.
let focusByKeyboard = false;
document.addEventListener("pointerdown", () => { focusByKeyboard = false; }, true);

function isKeyboardFocusedControl(node) {
  if (!focusByKeyboard || !node || node === document.body || Keys.isTextField(node)) return false;
  return node.matches("button, input, a[href], summary, [tabindex]");
}

function onShortcut(e) {
  if (e.key === "Tab") focusByKeyboard = true;
  // In der Lobby gibt es nichts abzuspielen; dort gelten die Tasten des Browsers.
  if (inRoom()) return;
  const active = document.activeElement;
  const action = Keys.shortcutFor(e, {
    typing: Keys.isTextField(active),
    overlay: !el.scanner.hidden ? "scanner" : document.querySelector("dialog[open]") ? "dialog" : null,
    onControl: isKeyboardFocusedControl(active),
  });
  if (!action) return;
  // Auch bei gesperrtem Knopf: Die Leertaste soll weder scrollen noch den zuletzt geklickten Knopf auslösen.
  e.preventDefault();
  switch (action) {
    case "play": if (!el.play.disabled) togglePlay(); break;
    case "restart": if (!el.restart.disabled) restart(); break;
    case "reveal": if (!el.reveal.disabled) reveal(); break;
    case "next": randomCard(); break;
    case "favorite": if (!el.revFav.hidden && !el.revealBox.hidden) el.revFav.click(); break;
    case "legend": toggleKeysHelp(); break;
    case "type":
      el.manualInput.focus();
      if (el.manualInput.value.length < el.manualInput.maxLength) el.manualInput.value += e.key;
      break;
    case "leave-input": if (active === el.manualInput) el.manualInput.value = ""; active.blur(); break;
    case "close-scanner": closeScanner(); break;
  }
}

function toggleKeysHelp() {
  if (el.keysHelp.open) el.keysHelp.close();
  else el.keysHelp.showModal();
}

/* ---------- Karten drucken (SPEC 11) ---------- */

// Das PDF erzeugt der Server; hier nur Edition, Nummernbereich und Spielregeln wählen. Der Link öffnet es in einem
// neuen Tab (bzw. auf dem iPhone im PDF-Viewer), gedruckt wird von dort.
function openPrint() {
  const editions = [...state.editions.values()];
  el.printEdition.replaceChildren(...editions.map((e) => new Option(`${e.name} (${e.code})`, e.slug)));
  el.printEdition.value = (state.edition || editions[0]).slug;
  el.printEditionField.hidden = editions.length === 1;
  updatePrint();
  el.printDialog.showModal();
}

function updatePrint() {
  const edition = state.editions.get(el.printEdition.value);
  if (!edition) return;
  const numbers = [...edition.cards.keys()];
  el.printFrom.placeholder = String(Math.min(...numbers));
  el.printTo.placeholder = String(Math.max(...numbers));
  const selection = Ed.printSelection(edition.cards, el.printFrom.value, el.printTo.value);
  el.printInfo.classList.toggle("is-warn", Boolean(selection.error));
  if (selection.error) {
    el.printInfo.textContent = selection.error;
    el.printLink.removeAttribute("href");
    el.printLink.setAttribute("aria-disabled", "true");
    return;
  }
  el.printInfo.textContent = selection.count === 1 ? "1 Karte" : `${fmtCount(selection.count)} Karten`;
  el.printLink.href = Ed.printUrl(edition.slug, selection, el.printRules.checked);
  el.printLink.removeAttribute("aria-disabled");
}

/* ---------- Kartenbilder für Druckdienste (SPEC 11.1) ---------- */

// Der Server rendert je Karte zwei PNGs und schickt sie als ZIP, während er rendert. Hier nur Bereich und optionale
// Hintergründe schicken, den Fortschritt in MB zeigen und die Datei speichern.
async function downloadCardImages() {
  const edition = state.editions.get(el.printEdition.value);
  if (!edition || state.downloadingImages) return;
  const selection = Ed.printSelection(edition.cards, el.printFrom.value, el.printTo.value);
  if (selection.error) {
    setImagesInfo(selection.error, true);
    return;
  }
  const form = new FormData();
  for (const [field, input] of [["front", el.imagesFront], ["back", el.imagesBack]]) {
    const file = input.files && input.files[0];
    if (file) form.append(field, await fitBackground(file), file.name);
  }

  state.downloadingImages = true;
  el.imagesBtn.disabled = true;
  setImagesInfo(`${fmtCount(selection.count)} ${selection.count === 1 ? "Karte wird" : "Karten werden"} gezeichnet …`);
  try {
    const res = await fetchAdmin(Ed.imagesUrl(edition.slug, selection), { method: "POST", body: form }, { askPin: true });
    if (!res.ok) {
      let data = null;
      try { data = await res.json(); } catch { /* kein JSON */ }
      setImagesInfo(Ed.imagesErrorText(res.status, data), true);
      return;
    }
    const parts = [];
    let received = 0;
    const reader = res.body.getReader();
    for (;;) {
      const { done, value } = await reader.read();
      if (done) break;
      parts.push(value);
      received += value.length;
      setImagesInfo(`${fmtCount(selection.count)} Karten · ${Ed.formatMegabytes(received)} empfangen …`);
    }
    const name = Ed.attachmentName(res.headers.get("Content-Disposition")) || `ohrenzeuge-${edition.slug}-bilder.zip`;
    const url = URL.createObjectURL(new Blob(parts, { type: "application/zip" }));
    const link = document.createElement("a");
    link.href = url;
    link.download = name;
    document.body.append(link);
    link.click();
    link.remove();
    setTimeout(() => URL.revokeObjectURL(url), 60000);
    setImagesInfo(`Fertig: ${name} (${Ed.formatMegabytes(received)}).`);
  } catch (err) {
    setImagesInfo(`Download abgebrochen: ${errText(err)}`, true);
  } finally {
    state.downloadingImages = false;
    el.imagesBtn.disabled = false;
  }
}

// Hintergrund vor dem Hochladen randlos auf 896 × 896 Pixel zuschneiden (wie der Server, CSS „cover“): Das hält die
// Anfrage klein (Reverse Proxys begrenzen die Größe oft auf 1 MB) und nimmt auch iPhone-Fotos (HEIC), die der Browser
// lesen kann. Klappt das nicht, geht die Originaldatei an den Server.
async function fitBackground(file) {
  try {
    const bitmap = await createImageBitmap(file);
    const size = Ed.CARD_IMAGE_PIXELS;
    const scale = Math.max(size / bitmap.width, size / bitmap.height);
    const [w, h] = [bitmap.width * scale, bitmap.height * scale];
    const canvas = document.createElement("canvas");
    canvas.width = canvas.height = size;
    canvas.getContext("2d").drawImage(bitmap, (size - w) / 2, (size - h) / 2, w, h);
    bitmap.close();
    const blob = await new Promise((resolve) => canvas.toBlob(resolve, "image/jpeg", 0.92));
    return blob || file;
  } catch {
    return file;
  }
}

function setImagesInfo(text, warn = false) {
  el.imagesInfo.textContent = text;
  el.imagesInfo.classList.toggle("is-warn", warn);
}

/* ---------- Karten vorbereiten (SPEC 17.6) ---------- */

// Sucht für alle Karten einer Edition ohne Apple-ID einen Treffer (wie beim Laden einer Karte) und speichert ihn
// per PUT auto. Danach kann der Multiplayer sie ziehen. Zeigt bewusst nur Zahlen und Nummern, keine Titel.
function openPrepare() {
  if (!state.preparing) {
    const editions = [...state.editions.values()];
    el.prepareEdition.replaceChildren(...editions.map((e) => new Option(`${e.name} (${e.code})`, e.slug)));
    el.prepareEdition.value = (state.edition || editions[0]).slug;
    el.prepareEditionField.hidden = editions.length === 1;
    el.prepareProgress.hidden = true;
    el.prepareMissing.hidden = true;
    el.prepareCoversInfo.textContent = "";
    setPrepareInfo("");
    updatePrepare();
  }
  el.prepareDialog.showModal();
}

function setPrepareInfo(text, warn = false) {
  el.prepareInfo.textContent = text;
  el.prepareInfo.classList.toggle("is-warn", warn);
}

function updatePrepare() {
  const edition = state.editions.get(el.prepareEdition.value);
  if (!edition) return;
  const total = edition.cards.size;
  const missing = Prep.missingCards(edition.cards.values()).length;
  const files = [...edition.cards.values()].filter((c) => c.hasAudio).length;
  el.prepareCount.textContent = `${fmtCount(total - missing)} von ${fmtCount(total)} Karten haben einen Treffer` +
    (files ? ` (${fmtCount(files)} als eigene Datei)` : "");
  el.prepareCovers.hidden = !edition.fileCount;
  el.prepareStart.textContent = state.preparing ? "Abbrechen" : "Vorbereiten";
  el.prepareStart.disabled = !state.preparing && (missing === 0 || !state.music);
  el.prepareEdition.disabled = Boolean(state.preparing);
  if (!state.preparing && !state.music) setPrepareInfo("Apple Music ist nicht bereit. Hinweis oben beachten.", true);
  else if (!state.preparing && missing === 0 && !el.prepareInfo.textContent) setPrepareInfo("Alle Karten dieser Edition sind vorbereitet.");
}

async function togglePrepare() {
  if (state.preparing) {
    state.preparing.abort();
    return;
  }
  const edition = state.editions.get(el.prepareEdition.value);
  if (!edition || !state.music) return;
  const cards = Prep.missingCards(edition.cards.values());
  if (!cards.length) return;

  state.preparing = new AbortController();
  el.prepareProgress.hidden = false;
  el.prepareProgress.max = cards.length;
  el.prepareProgress.value = 0;
  el.prepareMissing.hidden = true;
  setPrepareInfo(`0 von ${fmtCount(cards.length)} Karten durchsucht …`);
  updatePrepare();

  let result;
  try {
    result = await Prep.prepareCards(cards, {
      signal: state.preparing.signal,
      find: (song) => findAppleId(song),
      save: async (song, id) => {
        const res = await putAutoMatch(edition, song, id, { askPin: true });
        if (res.ok || res.status === 409) return "ok";
        return res.status === 401 || res.status === 429 ? "denied" : "error";
      },
      onProgress: (p) => {
        el.prepareProgress.value = p.done;
        setPrepareInfo(`${fmtCount(p.done)} von ${fmtCount(p.total)} Karten durchsucht · ${fmtCount(p.found)} gefunden` +
          (p.notFound.length ? ` · ${fmtCount(p.notFound.length)} ohne Treffer` : "") +
          (p.errors ? ` · ${fmtCount(p.errors)} Fehler` : ""));
        updatePrepare();
      },
    });
  } finally {
    state.preparing = null;
  }

  const summary = result.done ? `${fmtCount(result.found)} von ${fmtCount(result.done)} durchsuchten Karten gefunden.` : "";
  const stopped = {
    cancel: ["Abgebrochen. ", false],
    denied: ["Ohne gültige Admin-PIN lässt sich nichts speichern. ", true],
    errors: ["Zu viele Fehler hintereinander (Netz oder Apple Music). Später noch einmal versuchen. ", true],
  }[result.stopped];
  setPrepareInfo((stopped ? stopped[0] : "Fertig. ") + summary, stopped ? stopped[1] : false);
  if (result.notFound.length) {
    el.prepareMissing.textContent = `Ohne Treffer (im Spiel über „Anderen Treffer wählen“ zuordnen): ` +
      result.notFound.map((n) => `${edition.code}-${pad(n)}`).join(", ");
    el.prepareMissing.hidden = false;
  }
  updatePrepare();
}

// Cover aus den Tags der eigenen Musikdateien übernehmen (SPEC 18.7). Läuft ganz auf dem Server; hier nur Zahlen.
async function extractCovers() {
  const edition = state.editions.get(el.prepareEdition.value);
  if (!edition) return;
  el.prepareCoversBtn.disabled = true;
  el.prepareCoversInfo.textContent = "Cover werden übernommen …";
  try {
    const res = await sendJson("POST", Aud.coversUrl(edition.slug), null, { askPin: true });
    el.prepareCoversInfo.textContent = res.ok
      ? Aud.coverResultText(res.data)
      : (res.data && res.data.error) || `Server antwortet mit ${res.status}.`;
    if (res.ok && res.data.extracted) await reloadCards();
  } catch (err) {
    el.prepareCoversInfo.textContent = errText(err);
  } finally {
    el.prepareCoversBtn.disabled = false;
  }
}

/* ---------- Musik-Code (SPEC 18.1) ---------- */

// Stand des Musik-Codes holen. Der Knopf im Kopf erscheint nur, wenn der Server Dateien und einen Code hat und dieses
// Gerät noch nicht freigeschaltet ist.
async function refreshMusicAccess() {
  try {
    state.files = await getJson("api/music");
  } catch {
    state.files = null;
  }
  const chip = Aud.codeChip(state.files, state.editions.values());
  el.musicCode.hidden = !chip;
  el.musicCode.classList.toggle("is-ok", !!(chip && chip.unlocked));
  el.musicCode.textContent = chip && chip.unlocked ? "Eigene Musik ✓" : "Musik-Code";
}

// Code abfragen und per Cookie freischalten. Danach gelten die Karten neu (hasAudio), und eine geladene Karte
// spielt gleich die Datei.
async function enterMusicCode() {
  if (state.files && state.files.unlocked) {
    notice("Eigene Musikdateien sind auf diesem Gerät freigeschaltet. Karten mit Datei spielen ohne Apple Music.");
    return;
  }
  let text = "Auf diesem Server gibt es eigene Musikdateien. Mit dem Musik-Code laufen sie auf diesem Gerät ohne Apple Music.";
  for (;;) {
    const code = await askDialog({ text, ok: "Freischalten", input: { label: "Musik-Code", type: "text" } });
    if (code === null || !code.trim()) return;
    let res;
    try {
      res = await sendJson("POST", "api/music/unlock", { code: code.trim() });
    } catch (err) {
      text = "Freischalten fehlgeschlagen: " + errText(err);
      continue;
    }
    if (res.ok) break;
    text = (res.data && res.data.error) || `Server antwortet mit ${res.status}.`;
    if (res.status === 429 || res.status === 503) {
      notice(text);
      return;
    }
  }
  await refreshMusicAccess();
  await reloadCards();
  syncAuthorization();
  if (!state.music || state.music.isAuthorized) notice("Musik-Code gespeichert. Karten mit eigener Musikdatei laufen jetzt ohne Apple Music.");
  if (state.current && !inRoom() && state.edition) loadCard(state.edition.slug, state.current.card);
}

// Editionen und Karten neu vom Server holen (hasAudio, hasCover und die Zahlen hängen am Musik-Code).
// Editionen still neu laden (unbekannte Edition gescannt oder eingetippt). true = geklappt.
async function refreshEditions() {
  try {
    await loadEditions();
    return true;
  } catch {
    return false;
  }
}

async function reloadCards() {
  try {
    await loadEditions();
  } catch (err) {
    notice("Die Karten konnten nicht neu geladen werden: " + errText(err));
  }
}

// Musikdatei lädt nicht: meist gilt der Musik-Code nicht mehr (neuer Code auf dem Server), selten fehlt die Datei.
// Ohne gültigen Code fällt die Karte auf Apple zurück, wie jede Karte ohne Datei.
async function onFileError() {
  const song = state.current;
  if (!song || state.source !== "file") return;
  console.warn("Ohrenzeuge: Musikdatei nicht ladbar.", filePlayer.audio.error);
  setState("idle");
  enableControls(false);
  setStatus("Die Musikdatei ließ sich nicht laden.");
  await refreshMusicAccess();
  if (state.current !== song || !state.files || state.files.unlocked) return;
  await reloadCards();
  notice("Der Musik-Code gilt auf diesem Gerät nicht mehr. Oben auf „Musik-Code“ tippen; bis dahin läuft Apple Music.");
  if (state.current === song && state.edition) loadCard(state.edition.slug, song.card);
}

const isStandalone = () =>
  navigator.standalone === true || (window.matchMedia && matchMedia("(display-mode: standalone)").matches);

// authorize() öffnet Apples Anmeldefenster und muss deshalb direkt im Tipp-Handler starten (kein await davor).
// Bekanntes Risiko (SPEC 8.5): In der installierten iOS-PWA kommt das Ergebnis oft nicht zurück, das Promise
// bleibt dann einfach offen. Deshalb nach der Rückkehr in die App nachsehen und es klar melden.
async function connect() {
  if (!state.music) return;
  if (state.music.isAuthorized) {
    if (await askConfirm("Verbindung zu Apple Music trennen?", "Trennen")) await state.music.unauthorize();
    syncAuthorization();
    return;
  }
  const pending = state.music.authorize();
  notice("Anmeldefenster von Apple geöffnet …");
  let watchdog = 0;
  const onReturn = () => {
    if (document.visibilityState !== "visible") return;
    clearTimeout(watchdog);
    watchdog = setTimeout(() => {
      if (state.music.isAuthorized) return;
      notice("Die Anmeldung ist nicht in der App angekommen" + (isStandalone() ? " (installierte App)" : "") +
        ". Es laufen weiter nur 30-Sekunden-Vorschauen. Bitte melde dieses Ergebnis.");
    }, 4000);
  };
  document.addEventListener("visibilitychange", onReturn);
  try {
    await pending;
    syncAuthorization();
    if (!state.music.isAuthorized) notice("Anmeldung abgebrochen. Ohne Anmeldung laufen nur 30-Sekunden-Vorschauen.");
  } catch (err) {
    syncAuthorization();
    notice(`Anmeldung fehlgeschlagen: ${errText(err)}. Ohne Anmeldung laufen nur 30-Sekunden-Vorschauen.`);
  } finally {
    clearTimeout(watchdog);
    document.removeEventListener("visibilitychange", onReturn);
  }
}

/* ---------- Karten laden ---------- */

// Akzeptiert "KS-42", "KS42" oder nur "42". Bei reiner Zahl gilt die einzige aktive Edition; sind mehrere
// aktiv, kommen nur die mit dieser Karte infrage, und bei mehr als einer fragt die App nach.
async function loadFromInput(text, fresh = false) {
  if (state.editions.size === 0) return;
  const parsed = Ed.parseCardInput(text);
  if (!parsed) {
    setStatus(`Bitte eine Kartennummer eingeben, zum Beispiel 42 oder ${state.editions.get(state.active[0]).code}-42.`);
    return;
  }
  const result = Ed.resolveEdition(parsed, [...state.editions.values()], state.active, state.edition && state.edition.slug);
  if (result.error === "unknown-code") {
    if (!fresh && await refreshEditions()) return loadFromInput(text, true);
    setStatus(`Eine Edition mit dem Kürzel ${parsed.code} gibt es nicht.`);
  } else if (result.error === "no-card") {
    setStatus(`Die Karte ${parsed.card} gibt es in keiner aktiven Edition.`);
  } else if (result.ask) {
    askEdition(parsed.card, result.ask);
  } else {
    loadCard(result.slug, parsed.card);
  }
}

async function loadCard(slug, number) {
  const edition = state.editions.get(slug);
  const myLoad = ++state.loadToken;

  await stopPlayback();
  clearReveal();
  state.current = null;
  state.appleId = null;
  state.source = null;
  state.hasPlayed = false;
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
    setStatus(`Die Karte ${pad(number)} gibt es in „${edition.name}“ nicht.`);
    return;
  }

  state.current = song;
  markPlayed(edition.slug, number);
  el.reveal.disabled = false;
  setState("loading");
  setStatus("Song wird vorbereitet …");

  // Eigene Datei vor Apple (SPEC 18.2): keine Anmeldung, keine Suche. Vorladen genügt als Vorbereitung.
  if (song.hasAudio) {
    state.source = "file";
    filePlayer.load(Aud.audioUrl(edition.slug, number));
    setState("ready");
    setStatus(readyText());
    enableControls(true);
    autoStartSolo(myLoad);
    return;
  }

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
    state.source = "apple";

    await queueSong(id);
    if (myLoad !== state.loadToken) return;
    setState("ready");
    setStatus(readyText());
    enableControls(true);
    autoStartSolo(myLoad);
  } catch (err) {
    if (myLoad !== state.loadToken) return;
    setState("idle");
    setStatus("Fehler beim Laden: " + errText(err));
  }
}

// Einzelspiel: Der Song startet nach dem Laden von selbst (User-Wunsch 2026-10-19), sobald dieses Gerät seit dem
// Laden der Seite einmal getippt hat (unlockAudio, wie im Raum). Verweigert der Browser den Start, bleibt es bei
// „Bereit … abspielen“, und bis zum nächsten Tipp wird es nicht mehr versucht.
function autoStartSolo(myLoad) {
  const p = player();
  if (inGame() || !p || !autoplayHere() || myLoad !== state.loadToken) return;
  console.info("Ohrenzeuge: Start ohne Tipp (Karte geladen).");
  const refused = (err) => {
    if (err) console.warn("Ohrenzeuge: Start ohne Tipp verweigert.", err);
    clearTimeout(state.autoTimer);
    if (myLoad !== state.loadToken) return;
    online.autoplayRefused = true;
    if (p.isPlaying) p.pause().catch(() => {});
    setStatus(readyText());
  };
  // Wie im Raum (autoStart): MusicKits eigenen Fehlerdialog für diesen einen Versuch abschalten (undokumentiert).
  const music = p === filePlayer ? null : state.music;
  if (music) music._playbackErrorDialog = false;
  requestPlay(0);
  p.play().catch(refused).finally(() => { if (music) music._playbackErrorDialog = true; });
  clearTimeout(state.autoTimer);
  state.autoTimer = setTimeout(() => {
    if (myLoad === state.loadToken && !state.audible && p.isPlaying) refused();
  }, Rooms.AUTOPLAY_TIMEOUT_MS);
}

// Zieht aus allen aktivierten Editionen und bevorzugt noch nicht gespielte Karten. Sind dort alle gespielt,
// beginnen diese Editionen von vorn.
async function randomCard() {
  const pick = Ed.pickRandomCard([...state.editions.values()], state.active, played);
  if (!pick) return;
  if (pick.reset.length) resetPlayed(pick.reset);
  await loadCard(pick.slug, pick.card);
  if (pick.reset.length && state.current) {
    notice("Alle Karten der aktiven Editionen waren gespielt. Der Zufall beginnt von vorn.");
  }
}

/* ---------- Wiedergabe ---------- */

// MusicKit hält das Land des Kontos für "us", solange es das echte noch nicht von Apple geholt hat; dann
// wirft setQueue CONTENT_EQUIVALENT. Nachladen über die (nicht dokumentierte) StoreKit-Instanz.
// Liefert true, wenn sich das Land dadurch geändert hat und ein neuer Versuch lohnt.
async function refreshUserStorefront() {
  const music = state.music;
  const storekit = music && music.isAuthorized && music._services && music._services.apiManager &&
    music._services.apiManager.store && music._services.apiManager.store.storekit;
  if (!storekit || typeof storekit.requestStorefrontCountryCode !== "function") return false;
  const before = music.storefrontCountryCode;
  try { await storekit.requestStorefrontCountryCode(); } catch { return false; }
  console.info(`Ohrenzeuge: Land des Kontos nachgeladen: ${before} → ${music.storefrontCountryCode}`);
  syncAuthorization();
  return music.storefrontCountryCode !== before;
}

// Passt das Land des Kontos nicht zur App, ist es oft nur noch nicht geladen. Dann gleich nachladen.
async function checkUserStorefront() {
  const music = state.music;
  if (music && music.isAuthorized && music.storefrontCountryCode !== state.storefront) await refreshUserStorefront();
}

// Einreihen ohne Abspielen und den Song gleich vollständig vorbereiten (Stream-Adresse, DRM-Schlüssel, Puffer).
// Sonst holt MusicKit das alles erst beim Tipp auf Abspielen, und der Start dauert Sekunden.
// prepareToPlay ist nicht dokumentiert; MusicKit bereitet damit selbst den jeweils nächsten Titel vor.
// Best-effort: Fehlt die Funktion oder scheitert sie, startet die Wiedergabe eben wie bisher erst beim Tipp.
async function queueSong(id) {
  try {
    await state.music.setQueue({ song: id, startPlaying: false });
  } catch (err) {
    if (!err || err.reason !== "CONTENT_EQUIVALENT" || !(await refreshUserStorefront())) throw err;
    await state.music.setQueue({ song: id, startPlaying: false });
  }
  const music = state.music;
  const playback = music._services && music._services.mediaItemPlayback;
  const item = music.queue && music.queue.items[0];
  if (music.previewOnly || !item || item.isPreparedToPlay || !playback || typeof playback.prepareToPlay !== "function") return;
  const t0 = performance.now();
  try {
    await Promise.race([playback.prepareToPlay(item), new Promise((r) => setTimeout(r, 8000))]);
    console.info(`Ohrenzeuge: Song vorbereitet in ${Math.round(performance.now() - t0)} ms (bereit: ${item.isPreparedToPlay})`);
  } catch (err) {
    console.warn("Ohrenzeuge: Vorbereiten fehlgeschlagen, Start dauert länger.", err);
  }
}

async function togglePlay() {
  const p = player();
  if (!state.source || !p) return;
  try {
    if (p.isPlaying) {
      await p.pause();
    } else {
      requestPlay(p.currentPlaybackTime);
      await p.play();
    }
  } catch (err) {
    setStatus("Wiedergabe nicht möglich: " + errText(err));
  }
}

// iOS erlaubt Ton nur direkt aus der Nutzeraktion: play() deshalb ohne vorheriges await aufrufen.
async function restart() {
  const p = player();
  if (!state.source || !p) return;
  try {
    const seek = p.seekToTime(0);
    if (!p.isPlaying) {
      requestPlay(0);
      await p.play();
    }
    await seek;
  } catch (err) {
    setStatus("Wiedergabe nicht möglich: " + errText(err));
  }
}

async function stopPlayback() {
  filePlayer.stop();
  if (!state.music) return;
  state.stopping = true;
  try { await state.music.stop(); } catch { /* nichts geladen */ } finally { state.stopping = false; }
}

function onPlaybackChange() {
  const p = player();
  if (!state.current || !p) return;
  const PS = window.MusicKit && MusicKit.PlaybackStates;
  // Am Ende einer Vorschau meldet MusicKit "stopped", sonst "ended"/"completed". Das eigene stop() beim
  // Kartenwechsel zählt nicht.
  const ended = !state.stopping &&
    (p === filePlayer ? p.hasEnded : !!PS && [PS.completed, PS.ended, PS.stopped].includes(p.playbackState));
  if (!p.isPlaying) setAudible(false);
  if (p.isPlaying) {
    state.hasPlayed = true;
    el.gameListen.hidden = true;
    setState("playing");
    setStatus(playingText());
  } else if (ended && state.hasPlayed) {
    state.hasPlayed = false;
    setState("ready");
    let again = "Noch einmal abspielen oder auflösen.";
    if (inGame()) {
      online.songEnded = true;
      const { room, me } = roomView();
      again = Rooms.endedHint(room, me);
      // Das Gerät, dessen Ton zählt, meldet das Ende: Alle anderen zeigen „zu Ende“, Play beginnt von vorn bzw. ist
      // mit der Regel „Song nur einmal“ bis zum Auflösen gesperrt. Eine veraltete Meldung ignoriert der Server.
      if (Rooms.reportsEnd(room, me)) invokeRoom("SongEnded", room.game.draw.seq).catch(() => {});
    }
    const label = previewLabel();
    const over = label === "30-Sekunden-Stück" ? "Stück zu Ende" : label ? "Vorschau zu Ende" : "Zu Ende";
    requeueCurrent(`${over}. ${again}`.trim());
  } else if (document.body.dataset.state === "playing") {
    setState("ready");
    setStatus((inGame() && Rooms.playbackText(online.room, viewer())) || "Pausiert.");
  }
  maskNowPlaying();
}

// "isPlaying" kommt sofort nach dem Tipp; hörbar ist der Song erst, wenn die Abspielzeit läuft (auf dem iPhone
// 2–3 s später). Bis dahin "Startet …" und ruhender Equalizer, danach "Läuft …". Die Dauer steht in der Konsole.
function requestPlay(from) {
  state.playRequestedAt = performance.now();
  state.playFrom = from || 0;
  setAudible(false);
}

function setAudible(on) {
  state.audible = on;
  if (on) document.body.dataset.audible = "";
  else delete document.body.dataset.audible;
}

function playingText() {
  if (!state.audible) return "Startet …";
  const label = previewLabel();
  return label ? `Läuft … (${label})` : "Läuft …";
}

function onPlaybackTime() {
  const p = player();
  // Zufallsstück zu Ende (SPEC 18.6): anhalten wie am Song-Ende; Play beginnt danach wieder am Anfang des Stücks.
  if (p === filePlayer && inGame() && p.isPlaying && Rooms.clipEnded(online.room.game.draw, p.currentPlaybackTime * 1000)) {
    filePlayer.hasEnded = true;
    filePlayer.pause();
    return;
  }
  if (!p || state.audible || !p.isPlaying || !(p.currentPlaybackTime > state.playFrom)) return;
  setAudible(true);
  if (state.playRequestedAt) {
    console.info(`Ohrenzeuge: Ton nach ${Math.round(performance.now() - state.playRequestedAt)} ms`);
    state.playRequestedAt = 0;
  }
  if (state.current) setStatus(playingText());
  reportHeard();
  if (online.pendingPlay && inGame()) {
    online.pendingPlay = false;
    gameCommand("PlaySong", null, Math.round(p.currentPlaybackTime * 1000));
  }
}

// Im Raum: Ton beim Spieler am Zug startet die Zugfrist auf dem Server (SongHeard). Fehler sind egal, der nächste
// Ton (neu laden, „Mithören“) meldet erneut.
function reportHeard() {
  if (!state.current || !state.current.online || !inGame()) return;
  const seq = online.drawSeq;
  if (!Rooms.shouldReportHeard(online.room, viewer(), seq)) return;
  invokeRoom("SongHeard", seq).catch(() => {});
}

// Sperrbildschirm und Kontrollzentrum: statt des Songtitels nur die Kartennummer zeigen.
// MusicKit setzt die Daten selbst, deshalb kurz danach überschreiben. Klappt nicht auf jedem iOS-Stand.
function maskNowPlaying() {
  if (!("mediaSession" in navigator) || !state.current || !state.edition) return;
  const title = cardLabel(state.edition, state.current.card);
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
  el.revWorkBox.hidden = true;
  for (const node of [el.revYear, el.revTitle, el.revArtist, el.revWork, el.revWorkKicker, el.revAlbum, el.revSource]) node.textContent = "";
  for (const img of [el.revArt, el.revPoster]) setImage(img, null);
  el.revWorkBox.classList.remove("is-wide");
  closeRevealVideo();
  fav.reveal = null;
  el.revFav.hidden = true;
}

// Video zur Karte (SPEC 4.1): ab dem Auflösen direkt unter Cover und Songangaben, startet nicht von selbst. Startet
// man es, pausiert der Song (im Raum nur auf diesem Gerät), sonst liefen zwei Tonspuren (onVideoMessage).
function showRevealVideo(id) {
  const src = Ed.youtubeEmbedUrl(id, location.origin);
  if (!src) return;
  const frame = document.createElement("iframe");
  frame.src = src;
  frame.title = "Video auf YouTube";
  frame.allow = "autoplay; encrypted-media; picture-in-picture; fullscreen";
  frame.allowFullscreen = true;
  frame.referrerPolicy = "strict-origin-when-cross-origin";
  // Ohne „listening“ schickt der Player keine Zustände (Protokoll der IFrame-API, ohne deren Skript).
  frame.addEventListener("load", () => {
    try { frame.contentWindow.postMessage(JSON.stringify({ event: "listening", id: 1, channel: "widget" }), "*"); } catch { /* best effort */ }
  });
  el.revVideo.replaceChildren(frame);
  el.revVideo.hidden = false;
}

function onVideoMessage(event) {
  const frame = el.revVideo.querySelector("iframe");
  if (!frame || event.source !== frame.contentWindow || !Ed.youtubeStarted(event.data)) return;
  const p = player();
  if (p && p.isPlaying) p.pause().catch(() => {});
}

// Player entfernen (stoppt das Video); showReveal setzt ihn je Karte neu.
function closeRevealVideo() {
  el.revVideo.replaceChildren();
  el.revVideo.hidden = true;
}

// Bild setzen oder leeren. Leer heißt: keine src, kein alt, nichts im DOM, was den Song verrät.
function setImage(img, pic) {
  if (pic) {
    img.src = pic.src;
    img.alt = pic.alt;
  } else {
    img.removeAttribute("src");
    img.alt = "";
  }
}

function showArt(on) {
  el.revArt.hidden = !on;
  el.revBody.classList.toggle("no-art", !on);
}

function showPoster(on) {
  el.revPoster.hidden = !on;
  el.revWorkBox.classList.toggle("no-poster", !on);
}

// Bilder beim Auflösen: Das Apple-Cover gehört immer zum Song (klein neben Titel und Interpret). Das Werk bekommt
// nur das vom Server abgelegte Titelbild (workImage, von Wikipedia oder aus der Editionsdatei). Das Apple-Cover
// taugt dafür nicht: Viele Songs kommen von Compilations („Top 100 90s“), deren Cover nichts mit dem Werk zu tun hat.
async function reveal() {
  const song = state.current;
  if (!song) return;
  const p = player();
  setStatus(p && p.isPlaying ? playingText() : "Aufgelöst.");
  // Datei-Karte: Zusatzangaben vom Server, die Apple-ID der Karte (falls vorhanden) nur für Fehlendes (SPEC 18.7).
  const details = song.hasAudio && state.edition ? Aud.detailsUrl(state.edition.slug, song.card) : null;
  const appleId = details ? song.appleId : state.appleId;
  const shown = showReveal(song, state.music ? appleId : null, () => state.current === song, details);
  if (state.edition) setRevealFavorite(state.edition.slug, song.card);   // nach clearReveal in showReveal
  await shown;
}

// Auflösung anzeigen, im Einzelspiel und im Raum (dort mit Jahr, Titel und Interpret vom Server). appleId: Cover und
// Albumdaten von Apple, null = ohne. stillCurrent: Gilt die Anzeige nach dem Laden des Covers noch?
// fileDetails: Datei-Karte (SPEC 18.7), Album/Jahr/Cover als Adresse von …/details (Einzelspiel) oder schon als
// Objekt (Raum, aus der Auflösung); Apple nur für Fehlendes.
async function showReveal(song, appleId, stillCurrent, fileDetails = null) {
  clearReveal();
  const years = Ed.revealYears(song);
  el.revYear.textContent = years.year || "";
  if (song.work) {
    el.revWork.textContent = song.work;
    el.revWorkKicker.textContent = [song.type, years.kicker].filter(Boolean).join(" · ");
    el.revWorkKicker.hidden = !el.revWorkKicker.textContent;
    if (song.workImage) setImage(el.revPoster, { src: song.workImage, alt: `Titelbild von ${song.work}` });
    showPoster(!!song.workImage);
    el.revWorkBox.hidden = false;
  }
  el.revTitle.textContent = song.title;
  el.revArtist.textContent = song.artist;
  el.wrong.hidden = !!fileDetails;   // eine Datei hat keinen Apple-Treffer, den man korrigieren müsste
  el.revSource.textContent = Aud.sourceLine(state.source, previewLabel());
  showRevealVideo(song.youTubeId);
  const fromApple = !!(appleId && state.music);
  showArt(fromApple || !!(fileDetails && song.hasCover));   // dunkler Platzhalter, bis das Cover da ist
  el.revealBox.hidden = false;

  if (fileDetails) return showFileDetails(fileDetails, fromApple ? appleId : null, stillCurrent);
  if (!fromApple) return;
  let cover = null;
  try {
    const item = await getCatalogSong(appleId);
    if (!item || !stillCurrent()) return;
    const a = item.attributes;
    el.revTitle.textContent = a.name;
    el.revArtist.textContent = a.artistName;
    const appleYear = (a.releaseDate || "").slice(0, 4);
    el.revAlbum.textContent = [a.albumName, appleYear && `Apple Music: ${appleYear}`].filter(Boolean).join(", ");
    if (a.artwork && a.artwork.url) {
      cover = { src: a.artwork.url.replace("{w}", "600").replace("{h}", "600"), alt: `Cover von ${a.albumName}` };
    }
  } catch { /* Details sind optional */ } finally {
    if (stillCurrent()) {
      setImage(el.revArt, cover);
      showArt(!!cover);
    }
  }
}

// Datei-Karte: Titel und Interpret bleiben die der Edition (sie sind die richtige Antwort). Album, Jahr und Cover aus
// den Tags; was dort fehlt, feldweise von Apple über die Apple-ID der Karte.
async function showFileDetails(source, appleId, stillCurrent) {
  let details = typeof source === "string" ? null : source;
  let apple = null;
  if (!details) {
    try { details = await getJson(source); } catch { /* Details sind optional */ }
  }
  if (appleId && Aud.needsApple(details)) {
    try {
      const item = await getCatalogSong(appleId);
      apple = item && item.attributes;
    } catch { /* Details sind optional */ }
  }
  if (!stillCurrent()) return;
  const extras = Aud.revealExtras(details, apple);
  el.revAlbum.textContent = Aud.metaLine(extras);
  setImage(el.revArt, extras.cover ? { src: extras.cover, alt: extras.coverAlt } : null);
  showArt(!!extras.cover);
}

// Cover nicht ladbar: ohne Cover zeigen.
function onArtError() {
  if (!el.revArt.getAttribute("src")) return;
  console.warn("Ohrenzeuge: Cover nicht ladbar:", el.revArt.src);
  setImage(el.revArt, null);
  showArt(false);
}

// Breite Bilder (Serien-Logos, Titelkarten) stehen über volle Breite über dem Werknamen statt daneben.
function onPosterLoad() {
  const { naturalWidth: w, naturalHeight: h } = el.revPoster;
  el.revWorkBox.classList.toggle("is-wide", h > 0 && w / h > 1.3);
}

// Titelbild nicht erreichbar: Werk ohne Bild zeigen.
function onPosterError() {
  if (!el.revPoster.getAttribute("src")) return;
  console.warn("Ohrenzeuge: Titelbild nicht ladbar:", el.revPoster.src);
  setImage(el.revPoster, null);
  showPoster(false);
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
  for (const term of Match.searchTerms(song)) {
    const hit = Match.pickBest(song, await catalogSearch(term));
    if (hit) return hit.item.id;
  }
  return null;
}

/* ---------- Anderen Treffer wählen ---------- */

function openPicker() {
  const song = state.current;
  if (!song || !state.music) return;
  el.pickerInput.value = Match.searchTerms(song)[0];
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
  if (!(await askConfirm(`Gespeicherte Zuordnung für Karte ${cardLabel(edition, song.card)} entfernen?`, "Entfernen"))) return;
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

/* ---------- Online-Raum (SPEC 17, Schritte 10b–10e) ---------- */

// Raum, Lobby und Spiel über SignalR (/hub/rooms). Der Server entscheidet alles; hier nur Anzeige, Formulare, der
// Wiederbeitritt mit dem gespeicherten Schlüssel (oz-room) nach Neuladen oder Verbindungsverlust, das Abspielen
// der gezogenen Karte (syncGameDraw), Legen (renderPlace), Chips (renderChips), Anzweifeln (renderChallenge) und die
// Auflösung (renderGameReveal).
const online = {
  hub: null,         // signalR.HubConnection
  starting: null,    // Promise von hub.start()
  seat: null,        // { code, key, playerId } – eigener Platz, auch in localStorage
  room: null,        // letzter Stand vom Server (RoomView)
  retryTimer: 0,
  busy: false,       // Eröffnen/Beitreten läuft
  drawSeq: null,     // zuletzt umgesetzte Ziehung (game.draw.seq), Rooms.STOPPED bei leerem Stapel
  offset: 0,         // Serveruhr − Geräteuhr in ms (gemeinsamer Start, Restzeit): bester Abgleich, sonst roomOffset
  roomOffset: 0,     // Notbehelf aus serverTime des letzten Stands
  clock: [],         // Uhrabgleiche (Rooms.clockSample)
  clockTimer: 0,     // nächster Abgleich
  autoTimer: 0,      // Start beim Signal bzw. Prüfung, ob danach Ton kam
  readySeq: null,    // Ziehung, deren Song fertig vorbereitet ist
  audioUnlocked: false,  // Ton per Tipp freigeschaltet (unlockAudio), gilt bis zum Neuladen
  musicUnlocked: false,  // MusicKits deferPlayback im Tipp aufgerufen
  autoplayRefused: false,  // seit dem letzten Tipp einen Start ohne Tipp verweigert
  playbackKey: null, // zuletzt umgesetzter Abspielstand (Rooms.playbackKey)
  pendingPlay: false,  // Spieler am Zug hat Play getippt; PlaySong geht raus, sobald sein Ton läuft
  silent: false,       // Ton nur beim Spielleiter (SPEC 20.1) und dieses Gerät leitet nicht: lädt und spielt nichts
  challenger: null,    // an einem Gerät (SPEC 20.2): wer beim Anzweifeln gerade entscheidet
  dialogMode: "online", // Dialog als "online", "local" (Mehrere an diesem Gerät) oder "edit" (Regeln der Lobby)
  songEnded: false,  // Song ist auf diesem Gerät zu Ende gelaufen
  gap: null,         // gewählte Lücke in der eigenen Zeitleiste (vor dem Legen)
  placeSeq: null,    // Ziehung, zu der die Lücke gewählt wurde
  placing: false,    // PlaceCard läuft
  revealSeq: null,   // angezeigte Auflösung (game.reveal.seq)
  challengeGap: null,  // beim Anzweifeln gewählte, noch nicht abgeschickte Lücke
  challengeSeq: null,  // Ziehung, zu der sie gewählt wurde
  challenging: false,  // ChallengeCard läuft
  deadlineTimer: 0,  // Anzeige der Restzeit
};

const SETTING_SELECTS = [
  ["target", "Zielzahl (Karten)"],
  ["challengeSeconds", "Frist zum Anzweifeln"],
  ["startChips", "Chips zu Beginn"],
  ["maxChips", "Chips höchstens"],
];
const SETTING_SWITCHES = [
  ["buyCard", "Karte kaufen für 3 Chips"],
  ["bonus", "Bonus-Chip für Titel und Interpret (bzw. was die Edition vorgibt)"],
  ["autoPlay", "Song startet von selbst (wenn das Gerät des Spielers am Zug bzw. bei „Ton nur bei mir“ deins das kann, ein iPhone erst nach einem Tipp; sonst per Play)"],
  ["alwaysPreview", "Nur 30-Sekunden-Vorschau, auch mit Apple Music (schwerer); eigene Musikdateien spielen ein zufälliges 30-Sekunden-Stück"],
  ["replay", "Song noch einmal hören: jederzeit „Von vorn“ und Neustart nach dem Ende (aus: jeder Song läuft vor dem Auflösen nur einmal)"],
  ["onePerWork", "Ein Song je Film, Serie oder Spiel (bei mehreren Songs eines Werks per Zufall einer je Spiel)"],
];

function inRoom() { return !el.roomStage.hidden; }

// Was man für den Bonus kennen muss: bonusText der Edition der aktuellen Karte (SPEC 17.11).
function roomBonusText(room) { return Rooms.bonusTextFor(room, (slug) => state.editions.get(slug)); }

function inGame() { return inRoom() && !!online.room && online.room.state === "playing"; }

// Wen das Gerät anspricht: sonst den eigenen Platz, an einem Gerät den Spieler am Zug (SPEC 20.2, Rooms.localView).
function roomView() { return Rooms.localView(online.room, online.seat.playerId); }

// Spielt im Raum etwas über Apple Music? Sonst keine Hinweise darauf (SPEC 20.5).
function roomApple(room) { return Rooms.appleInPlay(room, room.editions.map((slug) => state.editions.get(slug))); }
function viewer() { return roomView().me; }

// Einzelspiel und Lobby schließen sich aus. Beim Wechsel in den Raum endet die Wiedergabe der Einzelkarte.
// Der Auflösen-Block wandert mit: im Raum in den Spielbereich, sonst zurück vor den Platzhalter
// (CSS: .reveal:not([hidden]) + .reveal-empty).
function showRoomStage(on) {
  if (on && !inRoom()) stopPlayback();
  if (!on) el.favBtn.hidden = false;
  el.stage.hidden = on;
  el.roomStage.hidden = !on;
  if (on) el.gameRevealSlot.appendChild(el.revealBox);
  else el.revealEmpty.before(el.revealBox);
}

function hubConnection() {
  if (!window.signalR) throw new Error("Die Online-Verbindung (SignalR) ist nicht geladen. Internetverbindung prüfen und die Seite neu laden.");
  if (online.hub) return online.hub;
  const hub = new signalR.HubConnectionBuilder()
    .withUrl("hub/rooms")
    .withAutomaticReconnect([0, 2000, 5000, 10000, 20000, 30000])
    .configureLogging(signalR.LogLevel.Warning)
    .build();
  hub.on("RoomUpdated", onRoomUpdated);
  hub.on("RoomClosed", (reason) => leftRoom(reason));
  hub.on("Removed", (reason) => leftRoom(reason));
  hub.onreconnecting(() => setRoomConn("Verbindung unterbrochen. Verbinde neu …"));
  // Neue Verbindung, neue Id: Der Server kennt sie erst nach dem Wiederbeitritt.
  hub.onreconnected(() => rejoinRoom());
  hub.onclose(() => {
    if (!online.seat) return;
    setRoomConn("Keine Verbindung zum Server. Neuer Versuch in Kürze …");
    scheduleRejoin();
  });
  online.hub = hub;
  return hub;
}

async function invokeRoom(method, ...args) {
  const hub = hubConnection();
  if (hub.state === signalR.HubConnectionState.Disconnected) {
    online.starting = hub.start();
  }
  if (hub.state === signalR.HubConnectionState.Reconnecting) throw new Error("Die Verbindung wird gerade neu aufgebaut.");
  try { await online.starting; } finally { online.starting = null; }
  return hub.invoke(method, ...args);
}

function setRoomConn(text) { el.roomConn.textContent = el.gameConn.textContent = text; }

function scheduleRejoin(ms = 5000) {
  clearTimeout(online.retryTimer);
  online.retryTimer = setTimeout(rejoinRoom, ms);
}

// Auf den gespeicherten Platz zurück (Start, Reconnect, Rückkehr aus dem Hintergrund).
async function rejoinRoom() {
  const seat = online.seat;
  if (!seat) return;
  clearTimeout(online.retryTimer);
  setRoomConn("Verbinde …");
  let reply;
  try {
    reply = await invokeRoom("Rejoin", seat.code, seat.key);
  } catch {
    if (online.seat !== seat) return;
    setRoomConn("Keine Verbindung zum Server. Neuer Versuch in Kürze …");
    scheduleRejoin();
    return;
  }
  if (online.seat !== seat) return;
  if (reply.ok) enterRoom(reply);
  else if (reply.errorCode === "rate-limited") {
    setRoomConn(reply.error);
    scheduleRejoin((reply.retryAfter || 30) * 1000);
  } else leftRoom(reply.errorCode);
}

function enterRoom(reply) {
  online.seat = { code: reply.room.code, key: reply.you.key, playerId: reply.you.playerId };
  store.set("oz-room", online.seat);
  if (el.roomDialog.open) el.roomDialog.close();
  showRoomStage(true);
  setRoomConn("Verbunden.");
  renderRoom(reply.room);
  reportFullSongs();
  reportAutoplay();
  syncClock();
}

// Uhr mit dem Server abgleichen (Rooms.clockSample): beim Betreten drei Messungen, dann alle 20 s eine. Ohne das
// stützt sich die Restzeit auf den Empfang des letzten Stands, und ein beschäftigtes Gerät liefe Sekunden daneben.
async function syncClock() {
  clearTimeout(online.clockTimer);
  const seat = online.seat;
  if (!seat) return;
  for (let i = online.clock.length ? 1 : 3; i > 0; i--) {
    try {
      const sentAt = Date.now();
      const serverTime = await invokeRoom("ServerTime");
      if (online.seat !== seat) return;
      online.clock = Rooms.addClockSample(online.clock, Rooms.clockSample(sentAt, serverTime, Date.now()));
    } catch { break; }   // Verbindung weg: der Wiederbeitritt gleicht neu ab
  }
  online.offset = Rooms.bestOffset(online.clock) ?? online.roomOffset;
  updateDeadline();
  online.clockTimer = setTimeout(syncClock, Rooms.CLOCK_SYNC_MS);
}

// Dem Raum melden, ob dieses Gerät ganze Songs spielen kann. Ohne MusicKit noch nicht: Der Server nimmt bis dahin
// „nur Vorschau“ an, und nach setupMusic kommt die Meldung.
function reportFullSongs() {
  if (!online.seat || !state.music) return;
  invokeRoom("SetFullSongs", !!state.music.isAuthorized).catch(() => { /* beim nächsten Wiederbeitritt */ });
}

// Browser starten Ton ohne Tipp erst nach einem Tipp auf die Seite; iOS zudem nur über Medien-Elemente, die schon
// einmal in einem Tipp angefasst wurden. Beim ersten Tipp
// auf der Seite (Beitreten, Spiel starten, irgendein Knopf) deshalb vorsorgen: MusicKits deferPlayback() lädt seinen
// Vorrat an Audio-Elementen im Tipp vor (undokumentiert; MusicKit ruft es selbst in authorize und setQueue auf, im
// Raum läuft setQueue aber ohne Tipp), dazu ein kurzer stummer Ton. Ob es reicht, zeigt erst der Start ohne Tipp;
// verweigert iOS trotzdem, meldet refusedStart das und der Spieler am Zug startet wieder von Hand. Das <audio>-Element
// für eigene Musikdateien schaltet filePlayer.unlock frei (SPEC 18.6); dafür braucht es MusicKit nicht. Kommt MusicKit
// erst nach dem ersten Tipp, holt der nächste Tipp deferPlayback nach.
function unlockAudio() {
  // Hat das Gerät seit dem letzten Tipp einen Start ohne Tipp verweigert (iPhone nach dem Neuladen oder nach der
  // Rückkehr aus dem Hintergrund), schaltet dieser Tipp neu frei und es versucht es wieder (User-Befund 2026-10-20:
  // vorher blieb das bis zum Neuladen so, und am Zug startete der Song nie mehr von selbst).
  if (online.autoplayRefused) {
    online.autoplayRefused = false;
    online.audioUnlocked = false;
    online.musicUnlocked = false;
    filePlayer.unlocked = false;
  }
  filePlayer.unlock();
  if (state.music && !online.musicUnlocked) {
    online.musicUnlocked = true;
    try { if (typeof state.music.deferPlayback === "function") state.music.deferPlayback(); } catch { /* best effort */ }
  }
  if (online.audioUnlocked) return;
  online.audioUnlocked = true;
  try { new Audio(Aud.SILENCE).play().catch(() => {}); } catch { /* best effort */ }
  console.info("Ohrenzeuge: Ton per Tipp freigeschaltet.");
  reportAutoplay();
  // Steht der Song, ist „Mithören“ damit erledigt; läuft er, steigt erst der Knopf (oder dieser Tipp auf ihn) ein.
  const game = online.room && online.room.game;
  if (inGame() && !(game && game.playback && game.playback.playing)) {
    online.playbackKey = null;
    syncPlayback();
  }
}

// Startet dieses Gerät gerade Ton ohne Tipp? Sonst hilft ein Tipp (unlockAudio).
function autoplayHere() {
  return Rooms.canAutoplay({ unlocked: online.audioUnlocked, refusedNow: online.autoplayRefused });
}

// Dem Raum melden, ob dieses Gerät Ton ohne Tipp startet. Kann es der Spieler am Zug nicht, startet er den Song mit
// Play für alle; andere steigen per „Mithören“ ein.
function reportAutoplay() {
  if (!online.seat) return;
  invokeRoom("SetAutoplay", autoplayHere()).catch(() => { /* beim nächsten Wiederbeitritt */ });
}

function onRoomUpdated(room) {
  const seat = online.seat;
  // Ohne eigenen Platz in diesem Stand: Das Ereignis „Removed“ folgt bzw. kam schon.
  if (!seat || room.code !== seat.code || !room.players.some((p) => p.id === seat.playerId)) return;
  renderRoom(room);
}

// Platz ist weg (entfernt, Raum beendet, in anderem Fenster beigetreten): zurück ins Einzelspiel mit Hinweis.
function leftRoom(reason) {
  const code = online.seat && online.seat.code;
  exitRoom(code ? Rooms.goneText(reason, code) : "");
}

function exitRoom(message) {
  clearTimeout(online.retryTimer);
  clearTimeout(online.clockTimer);
  online.clock = [];
  const hadGame = online.drawSeq !== null;
  if (hadGame) endGamePlayback();
  online.seat = null;
  online.room = null;
  online.drawSeq = null;
  store.remove("oz-room");
  if (online.hub) online.hub.stop().catch(() => {});
  showRoomStage(false);
  applyPlaybackMode();
  if (hadGame) {
    // Die Karte des Spiels gehört nicht ins Einzelspiel.
    clearReveal();
    el.cardNo.textContent = "––––";
    setState("idle");
    setStatus("Scanne eine Karte, um zu starten.");
    enableControls(false);
  }
  notice(message);
  // Akzentfarbe wieder wie im Einzelspiel (die Lobby färbt nach der ersten Edition des Raums).
  if (state.current) showEdition(state.edition);
  else if (state.edition) applyAccent(state.edition.color);
}

async function leaveRoom() {
  const local = Rooms.isLocal(online.room);
  const question = local ? "Spiel schließen? Der Spielstand geht verloren." : "Raum verlassen? Dein Platz wird frei.";
  if (!(await askConfirm(question, local ? "Schließen" : "Verlassen"))) return;
  try { await invokeRoom("LeaveRoom"); } catch { /* Platz verfällt mit dem Raum */ }
  exitRoom(local ? "Spiel geschlossen." : "Du hast den Raum verlassen.");
}

// An einem Gerät nach Spielende: gleiche Spieler und Regeln, neue Startkarten (SPEC 20.2).
async function newRound() {
  try {
    const back = await invokeRoom("BackToLobby");
    if (!back.ok) { setRoomConn(back.error); return; }
    const reply = await invokeRoom("StartGame");
    if (!reply.ok) setRoomConn(reply.error);
  } catch (err) {
    setRoomConn("Keine Verbindung zum Server: " + errText(err));
  }
}

function renderRoom(actual) {
  online.room = actual;
  online.roomOffset = Rooms.clockOffset(actual.serverTime, Date.now());
  online.offset = Rooms.bestOffset(online.clock) ?? online.roomOffset;
  // An einem Gerät (SPEC 20.2) spricht alles den Spieler am Zug an, und das Gerät hat die Rechte des Spielleiters.
  const local = Rooms.isLocal(actual);
  const { room, me } = roomView();
  const isHost = local || room.hostId === me;
  const playing = room.state === "playing";
  for (const part of el.roomLobbyParts) part.hidden = playing;
  el.roomTicket.hidden = el.roomShareBox.hidden = local || playing;
  el.roomStart.textContent = local ? "Neue Runde starten" : "Spiel starten";
  el.roomLeave.textContent = local ? "Spiel schließen" : "Raum verlassen";
  el.gameLobby.textContent = local ? "Neue Runde" : "Zurück in die Lobby";
  for (const part of el.roomPlayParts) part.hidden = !playing;
  // Favoritenliste nur außerhalb einer Runde (SPEC 19.5); Herzen gibt es im Spiel trotzdem.
  el.favBtn.hidden = playing;
  if (playing && el.favDialog.open) el.favDialog.close();
  const first = state.editions.get(room.editions[0]);
  if (first && !(playing && state.edition && online.drawSeq !== null)) applyAccent(first.color);

  el.roomCode.textContent = room.code;
  el.roomLink.textContent = Rooms.roomLink(location.origin, room.code);
  const qr = `api/rooms/${room.code}/qr.svg`;
  if (el.roomQr.getAttribute("src") !== qr) el.roomQr.src = qr;

  el.roomPlayersHead.textContent = !playing ? `Spieler (${room.players.length} von ${room.maxPlayers})`
    : room.game.phase === "over" ? "Ergebnis" : "Spieler und Zeitleisten";
  el.roomPlayers.replaceChildren(...Rooms.seatingOrder(room).map((seat) => roomPlayerItem(seat, room, me, isHost)));
  const start = Rooms.startState(room, me);
  el.roomStatus.textContent = local ? (playing ? "" : Rooms.lobbyStatus(room)) : playing
    ? [isHost ? "Du leitest das Spiel." : "", Rooms.hostAudioNote(room, me), Rooms.playbackNote(room, me, roomApple(room))].filter(Boolean).join(" ")
    : [Rooms.lobbyStatus(room), isHost ? "Du leitest den Raum." : "", start.hint, Rooms.hostAudioNote(room, me), Rooms.playbackNote(room, me, roomApple(room))].filter(Boolean).join(" ");
  el.roomEdit.hidden = local || playing || room.hostId !== me;
  // Ein laufender Song behält seinen Modus; der neue gilt ab der nächsten Karte (syncGameDraw).
  if (!playing) applyPlaybackMode();
  el.roomStart.hidden = !start.show;
  el.roomStart.disabled = !start.ok;

  if (playing) renderGame(room, me, isHost);
  else if (online.drawSeq !== null) endGamePlayback();

  el.roomEditions.replaceChildren(...room.editions.map((slug) => {
    const edition = state.editions.get(slug);
    const li = document.createElement("li");
    li.style.setProperty("--ed", edition ? edition.color : "var(--gold)");
    const swatch = document.createElement("span");
    swatch.className = "edition-swatch";
    swatch.setAttribute("aria-hidden", "true");
    li.append(swatch, edition ? edition.name : slug);
    return li;
  }));
  const filesText = Rooms.filesLine(room, room.editions.map((slug) => state.editions.get(slug)));
  const bonusTexts = room.editions.map((slug) => (state.editions.get(slug) || {}).bonusText);
  el.roomRules.replaceChildren(...[...Rooms.settingsSummary(room.settings, bonusTexts), ...(filesText ? [filesText] : [])].map((line) => {
    const li = document.createElement("li");
    li.textContent = line;
    return li;
  }));
}

function roomPlayerItem({ player, timeline, isTurn, isWinner }, room, me, iAmHost) {
  const local = Rooms.isLocal(room);
  const isMe = !local && player.id === me;
  const li = document.createElement("li");
  li.className = "room-player";
  li.classList.toggle("is-away", !player.connected);
  li.classList.toggle("is-turn", isTurn);
  li.classList.toggle("is-winner", isWinner);
  if (player.color) li.style.setProperty("--pc", player.color);
  const name = document.createElement("span");
  name.className = "room-player-name";
  // Kopfzeile: Farbpunkt und Name, rechts die Chips mit „−“/„+“ der Spielleitung.
  const head = document.createElement("span");
  head.className = "room-player-head";
  const dot = document.createElement("span");
  dot.className = "player-dot";
  dot.setAttribute("aria-hidden", "true");
  const label = document.createElement("span");
  label.className = "room-player-label";
  label.textContent = player.name;
  head.append(dot, label);
  if (timeline) {
    const chips = document.createElement("span");
    chips.className = "room-player-chips";
    const count = document.createElement("span");
    count.textContent = Rooms.chipText(Rooms.chipsOf(room.game, player.id));
    chips.appendChild(count);
    const adjust = Rooms.chipAdjust(room, me, player.id);
    if (adjust.show) chips.appendChild(chipStepper(player, adjust));
    head.appendChild(chips);
  }
  name.appendChild(head);
  const notes = [
    isMe && "Du", isWinner && "gewonnen", isTurn && "am Zug", timeline && `${timeline.length} von ${room.settings.target} Karten`,
    !player.fullSongs && roomApple(room) && (local ? player.isHost : Rooms.soundHere(room, player.id)) && "nur Vorschau", !player.connected && "getrennt",
  ].filter(Boolean);
  if (notes.length) {
    const small = document.createElement("small");
    small.textContent = notes.join(" · ");
    name.appendChild(small);
  }
  const colors = isMe ? Rooms.colorChoices(room, me) : [];
  if (colors.length) name.appendChild(colorPicker(colors));
  // Zeitleiste (aufgedeckt, aufsteigend nach Jahr); die gerade richtig gelegte Karte ist hervorgehoben. Bis zum
  // Auflösen stehen darin auch die gewählte bzw. gelegte Lücke und die Anzweifler, je in deren Farbe.
  if (timeline) {
    const reveal = room.game.reveal;
    const fresh = reveal && reveal.takenBy === player.id ? { edition: reveal.edition, number: reveal.card } : null;
    const list = document.createElement("ol");
    list.className = "timeline";
    const marks = Rooms.lineMarks(room, player.id, me);
    list.append(...Rooms.timelineSlots(timeline, { fresh, marks }).map((slot) =>
      slot.kind === "mark" ? markItem(slot) : timelineItem(slot)));
    name.appendChild(list);
  }
  li.appendChild(name);
  if (player.isHost && !local) {
    const tag = document.createElement("span");
    tag.className = "room-tag";
    tag.textContent = "Spielleitung";
    li.appendChild(tag);
  }
  // An einem Gerät hält der erste Spieler das Gerät; ihn zu entfernen hieße, das Spiel zu schließen.
  if (iAmHost && !isMe && !(local && player.isHost)) {
    const kick = document.createElement("button");
    kick.type = "button";
    kick.className = "link";
    kick.textContent = "Entfernen";
    kick.setAttribute("aria-label", `${player.name} aus dem Raum entfernen`);
    kick.addEventListener("click", () => kickPlayer(player));
    li.appendChild(kick);
  }
  return li;
}

// Farbwahl in der eigenen Zeile der Lobby: vergebene Farben gesperrt, die eigene gedrückt.
function colorPicker(choices) {
  const box = document.createElement("span");
  box.className = "color-picker";
  box.setAttribute("role", "group");
  box.setAttribute("aria-label", "Deine Farbe");
  for (const choice of choices) {
    const btn = document.createElement("button");
    btn.type = "button";
    btn.className = "color-choice";
    btn.style.setProperty("--pc", choice.color);
    btn.disabled = choice.taken;
    btn.setAttribute("aria-pressed", String(choice.mine));
    btn.setAttribute("aria-label", choice.taken ? "Farbe vergeben" : choice.mine ? "Deine Farbe" : "Diese Farbe wählen");
    if (!choice.mine && !choice.taken) btn.addEventListener("click", () => gameCommand("SetColor", null, choice.color));
    box.appendChild(btn);
  }
  return box;
}

// „−“/„+“ für die Spielleitung: Chips jederzeit geben oder nehmen (Fehlbedienung, eigene Sonderregeln).
function chipStepper(player, adjust) {
  const box = document.createElement("span");
  box.className = "chip-stepper";
  for (const [delta, label, ok, aria] of [[-1, "−", adjust.minus, "einen Chip nehmen"], [1, "+", adjust.plus, "einen Chip geben"]]) {
    const btn = document.createElement("button");
    btn.type = "button";
    btn.className = "btn btn-quiet";
    btn.textContent = label;
    btn.disabled = !ok;
    btn.setAttribute("aria-label", `${player.name} ${aria}`);
    btn.addEventListener("click", () => gameCommand("AdjustChips", null, player.id, delta));
    box.appendChild(btn);
  }
  return box;
}

async function kickPlayer(player) {
  if (!(await askConfirm(`${player.name} aus dem Raum entfernen?`, "Entfernen"))) return;
  try {
    const reply = await invokeRoom("KickPlayer", player.id);
    if (!reply.ok) el.roomStatus.textContent = reply.error;
  } catch (err) {
    el.roomStatus.textContent = "Keine Verbindung zum Server: " + errText(err);
  }
}

async function startGame() {
  el.roomStart.disabled = true;
  try {
    const reply = await invokeRoom("StartGame");
    if (!reply.ok) el.roomStatus.textContent = reply.error;
  } catch (err) {
    el.roomStatus.textContent = "Keine Verbindung zum Server: " + errText(err);
  } finally {
    if (online.room) el.roomStart.disabled = !Rooms.startState(online.room, online.seat.playerId).ok;
  }
}

// Spielbefehl ohne Formular (Verwerfen, Überspringen, Beenden, Nächster Zug, Lobby, Chips); mit Rückfrage, wenn
// angegeben. Den neuen Stand bringt RoomUpdated.
// Rückfrage auf der Seite statt confirm() (User-Wunsch 16.10.2026): true = bestätigt.
function askConfirm(text, ok = "Ja") {
  return askDialog({ text, ok });
}

// Dialog #confirmDialog: Text, optional ein Eingabefeld; liefert true/false bzw. die Eingabe oder null. Esc und
// „Abbrechen“ = nein. Enter im Feld bestätigt (einziger Absende-Knopf ist „OK“). Eine neue Frage beantwortet die
// offene mit „nein“ und übernimmt den Dialog.
function askDialog({ text, ok = "Ja", cancel = "Abbrechen", input = null }) {
  finishAsk(false);
  const dialog = el.confirmDialog;
  el.confirmText.textContent = text;
  el.confirmOk.textContent = ok;
  el.confirmCancel.textContent = cancel;
  el.confirmField.hidden = !input;
  if (input) {
    el.confirmLabel.textContent = input.label;
    el.confirmInput.type = input.type || "text";
    el.confirmInput.value = input.value || "";
  }
  dialog.returnValue = "";
  return new Promise((resolve) => {
    state.ask = { resolve, input: !!input };
    if (!dialog.open) dialog.showModal();
    if (input) {
      el.confirmInput.focus();
      if (input.select) el.confirmInput.select();
    } else {
      el.confirmOk.focus();
    }
  });
}

// Offene Frage beantworten (beim Schließen des Dialogs oder wenn eine neue sie ersetzt).
function finishAsk(yes) {
  const ask = state.ask;
  state.ask = null;
  if (ask) ask.resolve(ask.input ? (yes ? el.confirmInput.value : null) : yes);
}

async function gameCommand(method, question, ...args) {
  if (question && !(await askConfirm(question))) return;
  try {
    const reply = await invokeRoom(method, ...args);
    if (!reply.ok) setRoomConn(reply.error);
  } catch (err) {
    setRoomConn("Keine Verbindung zum Server: " + errText(err));
  }
}

// Spielstand anzeigen (SPEC 17.4, Schritt 10d): wer am Zug ist, Legen, Restzeit, Auflösung, Spielende.
function renderGame(room, me, isHost) {
  const game = room.game;
  const guessing = game.phase === "guess" && !!game.draw;
  const over = game.phase === "over";
  el.gameTurn.textContent = Rooms.turnText(room, me);
  el.gameDiscard.hidden = el.gameSkip.hidden = !isHost || !guessing;
  el.gameEnd.hidden = !isHost || over;
  el.gameOver.hidden = !over;
  el.gameResult.textContent = Rooms.resultText(room, me);
  el.gameLobby.hidden = !isHost || !over;
  const thinking = Rooms.thinkingText(room, me);
  el.gameThinking.hidden = !thinking;
  el.gameThinking.textContent = thinking;
  syncGameDraw();
  el.gamePlay.hidden = !Rooms.playControl(room, me);
  el.gameRestart.hidden = !Rooms.restartControl(room, me);
  syncPlayback();
  renderPlace(room, me);
  renderChips(room, me);
  renderBonusAsk(room, me);
  renderAnnounce(room, me);
  renderAnnounceLamp(room);
  renderChallenge(room, me);
  renderGameReveal(room, me);
  updateDeadline();
}

// Chips des Spielers am Zug (SPEC 17.6): Song überspringen, Karte kaufen. Der Hinweis zum Bonus steht für alle
// darunter.
function renderChips(room, me) {
  const chips = Rooms.chipActions(room, me);
  el.gameChips.hidden = !chips.show;
  el.gameChipsText.textContent = chips.text;
  el.gameSkipSong.hidden = !chips.skip.show;
  el.gameSkipSong.disabled = !chips.skip.ok;
  el.gameBuy.hidden = !chips.buy.show;
  el.gameBuy.disabled = !chips.buy.ok;
  const bonus = Rooms.bonusState(room, me, roomBonusText(room));
  // Die Frage an die Spielleitung steht bei den Knöpfen unter Titel und Interpret, der Hinweis sonst über dem Legen.
  el.gameBonusNote.hidden = !bonus.text || bonus.confirm;
  el.gameBonusNote.textContent = bonus.text;
  el.gameBonusConfirm.hidden = !bonus.confirm;
  el.gameBonusQuestion.textContent = bonus.confirm ? bonus.text : "";
}

// Bonus-Frage nach dem Legen bzw. Kaufen: Ja/Nein für den Spieler am Zug, „Ohne Bonus weiter“ für die Spielleitung.
function renderBonusAsk(room, me) {
  const ask = Rooms.bonusAsk(room, me, roomBonusText(room));
  el.gameBonusAsk.hidden = !ask.show;
  el.gameBonusAskText.textContent = ask.text;
  el.gameBonusAskHint.textContent = ask.hint;
  el.gameBonusAskRow.hidden = !ask.answer;
  el.gameBonusSkip.hidden = !ask.skip;
}

// Ansage für den Bonus (Titel und Interpret bzw. bonusText der Edition): eigener Schritt, bis der Spieler am Zug oder
// der Spielleiter weitermacht.
function renderAnnounce(room, me) {
  const announce = Rooms.announceState(room, me, roomBonusText(room));
  el.gameAnnounce.hidden = !announce.show;
  el.gameAnnounceText.textContent = announce.text;
  el.gameAnnounceHint.textContent = announce.hint;
  el.gameAnnounceDone.hidden = !announce.canEnd;
  el.gameAnnounceDone.textContent = announce.button;
}

// Leuchte „Ansage“ auf dem Ticket: Editionsfarbe nach „Ja“ auf die Bonus-Frage, sonst ausgegraut.
function renderAnnounceLamp(room) {
  const lamp = Rooms.announceLamp(room);
  el.gameAnnounceLamp.hidden = !lamp.show;
  el.gameAnnounceLamp.classList.toggle("is-on", lamp.on);
  el.gameAnnounceLamp.title = lamp.label;
  el.gameAnnounceLamp.setAttribute("aria-label", lamp.label);
}

// Anzweifeln (SPEC 17.4, 10e): Zeitleiste des Spielers am Zug mit seiner gelegten Lücke, vergebenen Lücken und
// (für mich, wenn ich darf) freien Lücken zum Wählen. Wie beim Legen erst wählen, dann abschicken.
function renderChallenge(room, viewMe) {
  // An einem Gerät entscheidet reihum, wer in der Liste gewählt ist; die Ansicht darunter spricht ihn an (SPEC 20.2).
  const local = Rooms.isLocal(room);
  if (local) online.challenger = Rooms.nextDecider(room, online.challenger);
  const me = local && online.challenger ? online.challenger : viewMe;
  const challenge = Rooms.challengeState(room, me);
  el.gameChallenge.hidden = !challenge.show;
  el.gameDeciders.hidden = !local || !challenge.show;
  if (!challenge.show) {
    online.challengeGap = online.challenger = null;
    return;
  }
  if (local) renderDeciders(room);
  if (online.challengeSeq !== room.game.draw.seq) {
    online.challengeSeq = room.game.draw.seq;
    online.challengeGap = null;
    el.gameChallengeInfo.textContent = "";
  }
  const who = local && online.challenger ? `${Rooms.localDeciders(room, me).find((r) => r.selected).name}: ` : "";
  el.gameChallengeText.textContent = who + challenge.text;
  el.gameChallengeWait.textContent = challenge.waiting;
  el.gameResolve.hidden = !(challenge.resolve || local);
  el.gamePass.hidden = !challenge.canPass;
  el.gamePass.disabled = online.challenging;
  const slots = Rooms.challengeSlots(room, me, online.challengeGap);
  if (!slots.some((slot) => slot.picked)) online.challengeGap = null;
  el.gameChallengeList.replaceChildren(...slots.map((slot) => {
    if (slot.kind === "card") return timelineItem(slot);
    const li = document.createElement("li");
    if (slot.state !== "free") {
      li.className = "tl-mark" + (slot.state === "taken" ? " is-taken" : "");
      if (slot.color) li.style.setProperty("--pc", slot.color);
      li.textContent = slot.state === "placed" ? `${slot.byName} hat hier gelegt` : `${slot.byName} zweifelt hier an`;
      return li;
    }
    li.className = "tl-gap";
    const button = document.createElement("button");
    button.type = "button";
    button.textContent = `Hier: ${slot.label}`;
    button.disabled = !slot.selectable;
    button.setAttribute("aria-pressed", String(slot.picked));
    button.addEventListener("click", () => {
      online.challengeGap = slot.gap;
      if (online.room) renderChallenge(online.room, me);
    });
    li.appendChild(button);
    return li;
  }));
  el.gameChallengeBtn.hidden = !challenge.can;
  const picked = slots.find((slot) => slot.picked);
  el.gameChallengeBtn.disabled = !picked || online.challenging;
  el.gameChallengeBtn.textContent = picked ? `Anzweifeln: ${picked.label} (1 Chip)` : "Erst eine Lücke wählen";
}

// Zeilen der anderen Spieler beim Anzweifeln an einem Gerät: Antippen wählt, wer entscheidet; „Kein Zweifel“ direkt.
function renderDeciders(room) {
  el.gameDeciders.replaceChildren(...Rooms.localDeciders(room, online.challenger).map((row) => {
    const li = document.createElement("li");
    li.classList.toggle("is-selected", row.selected);
    li.classList.toggle("is-done", row.status !== "open");
    const name = document.createElement("span");
    name.className = "decider-name";
    name.textContent = `${row.name} (${Rooms.chipText(row.chips)})`;
    const note = document.createElement("small");
    note.textContent = row.text;
    const actions = document.createElement("span");
    actions.className = "decider-actions";
    if (row.status === "open") {
      const pick = document.createElement("button");
      pick.type = "button";
      pick.className = "btn btn-quiet";
      pick.textContent = "Anzweifeln";
      pick.disabled = row.chips < Rooms.COSTS.challenge;
      pick.setAttribute("aria-pressed", String(row.selected));
      pick.addEventListener("click", () => {
        online.challenger = row.id;
        online.challengeGap = null;
        renderChallenge(roomView().room, viewer());
      });
      const pass = document.createElement("button");
      pass.type = "button";
      pass.className = "btn btn-quiet";
      pass.textContent = "Kein Zweifel";
      pass.addEventListener("click", () => gameCommand("PassChallengeFor", null, row.id));
      actions.append(pick, pass);
    }
    li.append(name, note, actions);
    return li;
  }));
}

async function challengeCard() {
  if (online.challengeGap === null || online.challenging) return;
  online.challenging = true;
  el.gameChallengeBtn.disabled = true;
  try {
    const local = Rooms.isLocal(online.room) && online.challenger;
    const reply = local ? await invokeRoom("ChallengeCardFor", online.challenger, online.challengeGap)
      : await invokeRoom("ChallengeCard", online.challengeGap);
    if (!reply.ok) el.gameChallengeInfo.textContent = reply.error;
  } catch (err) {
    el.gameChallengeInfo.textContent = "Keine Verbindung zum Server: " + errText(err);
  } finally {
    online.challenging = false;
    online.challengeGap = null;
    if (online.room && online.seat && online.room.game) renderChallenge(roomView().room, viewer());
  }
}

// Eine Karte der Zeitleiste: Jahr groß, dahinter Titel und Interpret, bei Film, Serie oder Spiel das Werk darüber.
function timelineItem(slot) {
  const li = document.createElement("li");
  li.className = "tl-card";
  li.classList.toggle("is-fresh", !!slot.fresh);
  const year = document.createElement("b");
  year.textContent = slot.card.year;
  const text = document.createElement("span");
  if (slot.card.work) {
    const work = document.createElement("strong");
    work.className = "tl-work";
    work.textContent = slot.card.work;
    text.appendChild(work);
  }
  text.append(Rooms.songText(slot.card));
  li.append(year, text);
  // Aufgedeckte Karten bekommen ein Herz (SPEC 19.2), auch in fremden Zeitleisten.
  if (slot.card.edition && slot.card.number) {
    li.classList.add("has-heart");
    li.appendChild(heartButton(slot.card.edition, slot.card.number));
  }
  return li;
}

// Markierung in der Zeitleiste des Spielers am Zug (Rooms.lineMarks): Hier überlegt er, hat er gelegt oder zweifelt
// jemand an; in der Farbe dessen, der sie gesetzt hat.
function markItem(slot) {
  const li = document.createElement("li");
  li.className = slot.type === "pending" ? "tl-pending" : "tl-mark" + (slot.type === "challenge" ? " is-taken" : "");
  if (slot.color) li.style.setProperty("--pc", slot.color);
  li.textContent = slot.text;
  return li;
}

// Legen (nur der Spieler am Zug): die eigene Zeitleiste mit Lücken. Antippen wählt eine Lücke, „Hier legen“ legt;
// so legt ein versehentlicher Tipp keine Karte. Die Wahl gilt nur für die aktuelle Ziehung und geht per SelectGap an
// alle (Zuschauer sehen, wo er überlegt); nach dem Neuladen kommt sie aus game.selection zurück.
function renderPlace(room, me) {
  const game = room.game;
  const can = Rooms.canPlace(room, me);
  el.gamePlace.hidden = !can;
  if (!can) {
    online.gap = null;
    return;
  }
  if (online.placeSeq !== game.draw.seq) {
    online.placeSeq = game.draw.seq;
    online.gap = Number.isInteger(game.selection) ? game.selection : null;
    el.gamePlaceInfo.textContent = "";
  }
  const cards = (game.timelines.find((t) => t.playerId === me) || { cards: [] }).cards;
  el.gamePlaceList.replaceChildren(...Rooms.timelineSlots(cards, { gaps: true }).map((slot) => {
    if (slot.kind === "card") return timelineItem(slot);
    const li = document.createElement("li");
    li.className = "tl-gap";
    const button = document.createElement("button");
    button.type = "button";
    button.textContent = `Hier: ${slot.label}`;
    button.setAttribute("aria-pressed", String(online.gap === slot.gap));
    button.addEventListener("click", () => {
      online.gap = slot.gap;
      if (online.room) renderPlace(online.room, me);
      invokeRoom("SelectGap", slot.gap).catch(() => { /* nur Anzeige für die anderen */ });
    });
    li.appendChild(button);
    return li;
  }));
  const chosen = online.gap !== null;
  el.gamePlaceBtn.disabled = !chosen || online.placing;
  el.gamePlaceBtn.textContent = chosen ? `Karte legen: ${Rooms.gapLabel(cards, online.gap)}` : "Erst eine Lücke wählen";
}

async function placeCard() {
  if (online.gap === null || online.placing) return;
  online.placing = true;
  el.gamePlaceBtn.disabled = true;
  try {
    const reply = await invokeRoom("PlaceCard", online.gap);
    if (!reply.ok) el.gamePlaceInfo.textContent = reply.error;
  } catch (err) {
    el.gamePlaceInfo.textContent = "Keine Verbindung zum Server: " + errText(err);
  } finally {
    online.placing = false;
    if (online.room && online.seat && online.room.game) renderPlace(roomView().room, viewer());
  }
}

// Auflösung (SPEC 17.4): Jahr, Titel und Interpret kommen erst jetzt vom Server. Cover von Apple wie im Einzelspiel,
// Werk und Titelbild nur aus der Edition (workImage), nie das Apple-Cover als Werkbild.
function renderGameReveal(room, me) {
  const reveal = room.game.reveal;
  el.gameReveal.hidden = !reveal;
  if (!reveal) {
    if (online.revealSeq !== null) {
      online.revealSeq = null;
      clearReveal();
    }
    return;
  }
  el.gameRevealText.textContent = Rooms.revealText(room, me);
  el.gameRevealText.dataset.outcome = reveal.outcome;
  const next = Rooms.nextState(room, me);
  el.gameNext.hidden = !next.show;
  el.gameNextHint.textContent = next.hint;
  if (online.revealSeq === reveal.seq) return;

  online.revealSeq = reveal.seq;
  const edition = state.editions.get(reveal.edition);
  const card = (edition && edition.cards.get(reveal.card)) || {};
  const song = { ...card, playYear: reveal.year, title: reveal.title, artist: reveal.artist,   // reveal.year = Spieljahr
    hasCover: !!reveal.cover };
  // Datei-Karte (SPEC 18.7): Album, Jahr und Cover stehen schon in der Auflösung.
  const details = reveal.file ? { album: reveal.album, releaseYear: reveal.releaseYear, cover: reveal.cover } : null;
  showReveal(song, reveal.appleId, () => online.revealSeq === reveal.seq, details);
  setRevealFavorite(reveal.edition, reveal.card);
}

// Restzeit (Zugfrist oder Anzweifeln) groß mit Balken, viermal je Sekunde nachgeführt (Uhr per syncClock
// abgeglichen). Die letzten 10 s werden auffälliger (data-level), am lautesten für den, der entscheiden muss (is-act).
function updateDeadline() {
  clearTimeout(online.deadlineTimer);
  const line = inGame() ? Rooms.deadlineState(roomView().room, viewer(), online.offset, Date.now()) : null;
  el.gameDeadline.hidden = !line;
  if (!line) return;
  el.gameDeadline.setAttribute("aria-label", line.text);
  el.gameDeadline.dataset.level = line.level;
  el.gameDeadline.classList.toggle("is-act", line.act);
  el.gameDeadline.classList.toggle("is-waiting", line.time === null);
  el.gameDeadlineTime.textContent = line.time || "";
  el.gameDeadlineLabel.textContent = line.label;
  el.gameDeadlineBar.parentElement.hidden = line.fraction === null;
  if (line.fraction !== null) el.gameDeadlineBar.style.transform = `scaleX(${line.fraction})`;
  if (line.seconds) online.deadlineTimer = setTimeout(updateDeadline, 250);
}

// Gezogene Karte umsetzen (SPEC 17.5): Neue Ziehung = Startsignal. Das Gerät bereitet den Song vor (queueSong) und
// spielt mit „Sofort abspielen“ zum gemeinsamen Zeitpunkt selbst los, sonst zeigt es „Mithören“. Der Server wartet nicht.
// Vom Song kennt das Gerät nur Apple-ID und Nummer; state.current bekommt deshalb nur die Nummer.
// again: dieselbe Ziehung noch einmal umsetzen (MusicKit war beim Wiederbeitritt noch nicht bereit).
async function syncGameDraw(again = false) {
  const room = online.room;
  const draw = room.game.draw;
  // Wandert bei Ton nur beim Spielleiter die Leitung, wandert der Ton mit: dieselbe Ziehung neu umsetzen.
  const silent = !Rooms.soundHere(room, online.seat.playerId);
  if (silent !== online.silent) again = true;
  online.silent = silent;
  const plan = Rooms.playPlan({
    lastSeq: again ? null : online.drawSeq, draw, autoPlay: room.settings.autoPlay, offset: online.offset, now: Date.now(),
  });
  if (plan.action === "keep") return;
  online.drawSeq = draw ? draw.seq : Rooms.STOPPED;

  const myLoad = ++state.loadToken;
  clearTimeout(online.autoTimer);
  el.gameListen.hidden = true;
  online.readySeq = online.playbackKey = null;
  online.pendingPlay = online.songEnded = false;
  await stopPlayback();
  state.current = null;
  state.appleId = null;
  state.source = null;
  state.hasPlayed = false;
  enableControls(false);

  if (plan.action === "stop") {
    el.gameEdition.textContent = "Stapel leer";
    el.gameCardNo.textContent = "––––";
    setState("idle");
    setStatus("Es sind keine spielbaren Karten mehr übrig.");
    return;
  }

  const edition = state.editions.get(draw.edition);
  state.edition = edition || null;
  if (edition) applyAccent(edition.color);
  el.gameEdition.textContent = edition ? edition.name : "Karte";
  el.gameCardNo.textContent = pad(draw.card);
  state.current = { card: draw.card, online: true };
  if (silent) {
    // Ton nur beim Spielleiter: nichts laden, nur den gemeinsamen Stand zeigen; Play/Pause sind Aufträge.
    enableControls(true);
    online.readySeq = draw.seq;
    syncPlayback();
    return;
  }
  setState("loading");
  if (draw.audio) {
    // Eigene Musikdatei (SPEC 18.6): Adresse mit Zufallstoken je Ziehung, ohne Apple Music. Vorladen genügt.
    state.source = "file";
    filePlayer.load(draw.audio);
  } else {
    if (!state.music) {
      setStatus("Apple Music ist noch nicht bereit …");
      return;
    }
    setStatus("Song wird vorbereitet …");
    applyPlaybackMode();
    try {
      state.appleId = draw.appleId;
      state.source = "apple";
      await queueSong(draw.appleId);
    } catch (err) {
      if (myLoad !== state.loadToken) return;
      setState("idle");
      setStatus("Fehler beim Laden: " + errText(err));
      return;
    }
  }
  if (myLoad !== state.loadToken) return;
  setState("ready");
  enableControls(true);
  online.readySeq = draw.seq;
  syncPlayback();
}

// Gemeinsamer Abspielstand (game.playback): Läuft der Song für alle, steigt dieses Gerät an der gemeinsamen Stelle
// ein (Start ohne Tipp, sonst „Mithören“); steht er, hält es an. Nachgestellt wird nur beim Start (User-Entscheidung).
function syncPlayback() {
  const game = online.room && online.room.game;
  if (!game || !game.draw || online.readySeq !== game.draw.seq) return;
  if (online.silent) {
    syncSilentPlayback(game.playback);
    return;
  }
  if (!state.source || !player()) return;
  const pb = game.playback;
  const key = Rooms.playbackKey(pb);
  if (key === online.playbackKey) return;
  online.playbackKey = key;
  clearTimeout(online.autoTimer);
  el.gameListen.hidden = true;
  const music = player();
  const me = viewer();
  const unlockHelps = !autoplayHere();
  const offer = Rooms.listenOffer(online.room, me, { unlockHelps });
  if (!pb || !pb.playing) {
    if (music.isPlaying) music.pause().catch(() => {});
    else if (offer) offerListen(offer);
    else setStatus(Rooms.playbackText(online.room, me) || readyText());
    return;
  }
  online.songEnded = false;
  // Läuft schon an etwa der richtigen Stelle (etwa beim Spieler am Zug, der selbst gestartet hat): nichts tun.
  if (music.isPlaying && Math.abs(music.currentPlaybackTime - sharedSeconds()) < 1.5) return;
  // Läuft, aber woanders („Von vorn“ des Spielers am Zug): nur springen.
  if (music.isPlaying) {
    Promise.resolve(music.seekToTime(sharedSeconds())).catch(() => {});
    return;
  }
  // Startet dieses Gerät erst nach einem Tipp (iPhone nach dem Neuladen ohne Tipp, oder es hat seit dem letzten Tipp
  // schon einmal verweigert), gar nicht erst versuchen: Der Tipp auf „Mithören“ bzw. Play schaltet frei.
  // Andere Geräte versuchen es wie bisher; verweigern sie, kommt „Mithören“ über refusedStart.
  if (unlockHelps) {
    if (offer) offerListen(offer);
    else setStatus("Der Song läuft für alle. Tippe auf Play, dann hörst du mit.");
    return;
  }
  // Mit Zufallsstück steht die gemeinsame Position zum Startsignal an dessen Anfang, nicht bei 0.
  const wait = Rooms.clipStartMs(game.draw) - Rooms.playbackPosition(pb, online.offset, Date.now());
  setStatus(wait > 0 ? "Gleich geht es los …" : "Startet …");
  const myLoad = state.loadToken;
  online.autoTimer = setTimeout(() => autoStart(myLoad), Math.max(0, wait));
}

// Gerät ohne Ton (SPEC 20.1): Knopf und Equalizer zeigen, ob der Song beim Spielleiter läuft.
function syncSilentPlayback(pb) {
  const key = Rooms.playbackKey(pb);
  if (key === online.playbackKey) return;
  online.playbackKey = key;
  const playing = !!(pb && pb.playing);
  setState(playing ? "playing" : "ready");
  setAudible(playing);
  setStatus(Rooms.playbackText(online.room, viewer()));
}

// Stelle, an der der Song für alle gerade ist, in Sekunden.
function sharedSeconds() {
  const game = online.room && online.room.game;
  return Math.max(0, Rooms.playbackPosition(game && game.playback, online.offset, Date.now())) / 1000;
}

// Nach dem Start an die gemeinsame Stelle springen (nur, wenn sie nennenswert weiter ist).
function seekToShared(music) {
  const at = sharedSeconds();
  if (at > 1) return music.seekToTime(at).catch(() => {});
}

// Start ohne Tipp. Ob iOS das zulässt, ist offen (SPEC 17.5); verweigert das Gerät, kommt der Knopf „Mithören“.
function autoStart(myLoad) {
  if (myLoad !== state.loadToken || !state.source) return;
  console.info("Ohrenzeuge: Start ohne Tipp (Startsignal).");
  if (player() === filePlayer) {
    playFileAt(sharedSeconds()).catch((err) => {
      console.warn("Ohrenzeuge: Start ohne Tipp verweigert.", err);
      if (myLoad === state.loadToken) refusedStart();
    });
    online.autoTimer = setTimeout(() => {
      if (myLoad === state.loadToken && !state.audible) refusedStart();
    }, Rooms.AUTOPLAY_TIMEOUT_MS);
    return;
  }
  requestPlay(0);
  // Verweigert iOS den Start, zeigt MusicKit sonst einen eigenen Dialog „The request is not allowed by the user
  // agent …“ und schluckt den Fehler. Undokumentiert: _playbackErrorDialog (öffentlich nur suppressErrorDialog in
  // configure, das gälte auch für Fehler nach einem Tipp). Hier genügt „Mithören“, der Zeitgeber unten fängt es auf.
  const music = state.music;
  music._playbackErrorDialog = false;
  music.play().then(() => seekToShared(music)).catch((err) => {
    console.warn("Ohrenzeuge: Start ohne Tipp verweigert.", err);
    if (myLoad === state.loadToken) refusedStart();
  }).finally(() => { music._playbackErrorDialog = true; });
  online.autoTimer = setTimeout(() => {
    if (myLoad === state.loadToken && !state.audible) refusedStart();
  }, Rooms.AUTOPLAY_TIMEOUT_MS);
}

// Datei an einer Stelle starten: erst springen, dann spielen. So ist bei einem Zufallsstück nie der Song-Anfang zu
// hören. Im Tipp-Handler ohne await davor aufrufen (iOS).
function playFileAt(seconds) {
  requestPlay(seconds);
  filePlayer.seekToTime(seconds);
  return filePlayer.play();
}

function refusedStart() {
  console.info("Ohrenzeuge: Kein Ton ohne Tipp, zeige „Mithören“.");
  // Bis zum nächsten Tipp merken (unlockAudio): Ist dieses Gerät bis dahin am Zug, wartet der Song auf sein Play.
  if (!online.autoplayRefused) {
    online.autoplayRefused = true;
    reportAutoplay();
  }
  clearTimeout(online.autoTimer);
  const p = player();
  if (p && p.isPlaying) p.pause().catch(() => {});
  offerListen("Dein Gerät startet den Song nicht von selbst. Tippe auf „Mithören“.");
}

function offerListen(text) {
  setState("ready");
  setStatus(text);
  el.gameListen.hidden = false;
}

// Tipp auf „Mithören“: einsteigen, wo der Song für alle gerade ist. play() ohne vorheriges await, sonst verweigert iOS
// den Ton; gesprungen wird danach.
function listen() {
  el.gameListen.hidden = true;
  if (!state.source || !player()) return;
  // Steht der Song, hat der Tipp nur freigeschaltet (unlockAudio); er startet hier dann mit den anderen.
  const game = online.room && online.room.game;
  if (inGame() && !(game && game.playback && game.playback.playing)) {
    setStatus(Rooms.playbackText(online.room, viewer()) || readyText());
    return;
  }
  if (player() === filePlayer) {
    playFileAt(sharedSeconds()).catch((err) => setStatus("Wiedergabe nicht möglich: " + errText(err)));
    return;
  }
  const music = state.music;
  requestPlay(0);
  music.play().then(() => seekToShared(music)).catch((err) => setStatus("Wiedergabe nicht möglich: " + errText(err)));
}

// Play/Pause des Spielers am Zug: wirkt für alle. Pause meldet die eigene Stelle sofort; Play erst, wenn der eigene
// Ton läuft (onPlaybackTime), damit die anderen nicht vor ihm loslegen (das iPhone braucht nach dem Tipp 2–3 s).
function toggleGamePlay() {
  const game = online.room && online.room.game;
  if (online.silent) {
    // Auftrag an das Gerät des Spielleiters: Pause an der gemeinsamen Stelle, Play dort, wo der Song steht.
    if (!game || !game.playback || !game.draw) return;
    if (game.playback.playing) gameCommand("PauseSong", null, Math.round(sharedSeconds() * 1000));
    else gameCommand("PlaySong", null, game.playback.position);
    return;
  }
  const music = player();
  if (!music || !state.source || !game || !game.playback) return;
  if (music.isPlaying) {
    online.pendingPlay = false;
    const at = Math.round(music.currentPlaybackTime * 1000);
    music.pause().catch(() => {});
    gameCommand("PauseSong", null, at);
    return;
  }
  // Nach dem Ende von vorn (beim Zufallsstück: von dessen Anfang), sonst an der Stelle, an der der Song für alle
  // steht bzw. läuft.
  playOwnFrom(music, online.songEnded || game.playback.ended ? Rooms.clipStartMs(game.draw) / 1000 : sharedSeconds());
}

// „Von vorn“ im Raum (User-Wunsch 28.10.2026): für alle an den Anfang (beim Zufallsstück an dessen Anfang), auch
// mitten im Song. Läuft der eigene Ton schon, springt er und meldet sofort; sonst wie Play.
function restartGameSong() {
  const game = online.room && online.room.game;
  if (!game || !game.draw || !game.playback) return;
  const from = Rooms.clipStartMs(game.draw);
  if (online.silent) {
    gameCommand("PlaySong", null, from);
    return;
  }
  const music = player();
  if (!music || !state.source) return;
  if (music.isPlaying && state.audible) {
    online.pendingPlay = false;
    Promise.resolve(music.seekToTime(from / 1000)).catch(() => {});
    gameCommand("PlaySong", null, from);
    return;
  }
  playOwnFrom(music, from / 1000);
}

// Eigenen Ton ab einer Stelle starten; PlaySong geht erst mit hörbarem Ton raus (onPlaybackTime, pendingPlay).
// Im Tipp-Handler ohne await davor aufrufen (iOS).
function playOwnFrom(music, from) {
  online.songEnded = false;
  online.pendingPlay = true;
  if (music === filePlayer) {
    playFileAt(from).catch((err) => { online.pendingPlay = false; setStatus("Wiedergabe nicht möglich: " + errText(err)); });
    return;
  }
  requestPlay(from > 1 ? from : 0);
  music.play().then(() => (from > 1 ? music.seekToTime(from) : null))
    .catch((err) => { online.pendingPlay = false; setStatus("Wiedergabe nicht möglich: " + errText(err)); });
}

// Zurück in der Lobby oder Raum verlassen: Song beenden, nichts mehr starten, Auflösung und Restzeit weg.
function endGamePlayback() {
  ++state.loadToken;
  clearTimeout(online.autoTimer);
  clearTimeout(online.deadlineTimer);
  online.revealSeq = online.placeSeq = online.gap = online.challengeGap = online.challengeSeq = null;
  online.silent = false;
  clearReveal();
  el.gameListen.hidden = true;
  online.drawSeq = null;
  state.current = null;
  state.appleId = null;
  state.source = null;
  stopPlayback();
}

async function shareRoom() {
  if (!online.room) return;
  const url = Rooms.roomLink(location.origin, online.room.code);
  if (navigator.share) {
    try {
      await navigator.share({ title: APP_NAME, text: `Spiel mit bei Ohrenzeuge: Raum ${online.room.code}`, url });
      return;
    } catch (err) {
      if (err && err.name === "AbortError") return;
    }
  }
  try {
    await navigator.clipboard.writeText(url);
    el.roomShare.textContent = "Link kopiert";
    setTimeout(() => { el.roomShare.textContent = shareLabel(); }, 2000);
  } catch {
    askDialog({ text: "Link zum Kopieren:", ok: "Fertig", cancel: "Schließen", input: { label: "Link", value: url, select: true } });
  }
}

function shareLabel() { return navigator.share ? "Link teilen" : "Link kopieren"; }

/* Dialog „Online spielen“: Raum beitreten oder eröffnen */

// Derselbe Dialog dient drei Zwecken: online eröffnen oder beitreten, „Mehrere an diesem Gerät“ (SPEC 20.2, Namen
// statt Beitreten, keine Wahl des Tons) und die Regeln einer Lobby ändern (SPEC 20.5, nur Editionen und Regeln).
const DIALOG_TEXTS = {
  online: { title: "Online spielen", head: "Neuen Raum eröffnen", button: "Raum eröffnen",
    intro: "Jeder spielt am eigenen Gerät, gedruckte Karten braucht es nicht. Ohne Apple-Music-Abo laufen 30-Sekunden-Vorschauen. Sitzt ihr zusammen, kann der Ton auch nur aus dem Gerät des Spielleiters kommen." },
  local: { title: "Mehrere an diesem Gerät", head: "Spieler", button: "Spiel starten",
    intro: "Ihr spielt reihum an diesem Gerät, gedruckte Karten braucht es nicht. Der erste Name leitet das Spiel." },
  edit: { title: "Regeln ändern", head: "Editionen", button: "Übernehmen",
    intro: "Gilt ab dem nächsten Spiel in diesem Raum. Alle sehen die neuen Regeln in der Lobby." },
};

function setDialogMode(mode) {
  online.dialogMode = mode;
  const texts = DIALOG_TEXTS[mode];
  el.roomTitle.textContent = texts.title;
  el.roomIntro.textContent = texts.intro;
  el.createHead.textContent = texts.head;
  el.createBtn.textContent = texts.button;
  el.roomNameField.hidden = el.joinForm.hidden = mode !== "online";
  el.createSound.hidden = mode === "local";
  el.localNames.hidden = mode !== "local";
  setRoomInfo("");
}

function openRoomDialog(code, local = false) {
  if (online.seat) { showRoomStage(true); return; }
  setDialogMode(local ? "local" : "online");
  if (local) renderLocalNames();
  el.roomName.value = store.get("oz-player-name", "");
  el.joinCode.value = code || "";
  el.joinPreview.textContent = "";
  renderCreateEditions();
  renderCreateSettings(local ? Rooms.readSettings({ ...Rooms.DEFAULT_LOCAL_SETTINGS, ...store.get("oz-local-settings", {}) })
    : Rooms.readSettings(store.get("oz-room-settings", {})));
  el.roomDialog.showModal();
  if (code) {
    previewRoom();
    (el.roomName.value ? el.joinBtn : el.roomName).focus();
  }
  // Editionen noch nicht da (Start noch nicht fertig oder gescheitert): nachladen, loadEditions zeichnet die Liste.
  if (state.editions.size === 0) {
    setRoomInfo("Editionen werden geladen …");
    refreshEditions().then((ok) => {
      if (!el.roomDialog.open) return;
      if (ok && state.editions.size > 0) setRoomInfo("");
      else setRoomInfo("Die Editionen konnten nicht geladen werden. Bitte die Verbindung prüfen und den Dialog neu öffnen.", true);
    });
    return;
  }
  // Spielbare Karten können sich seit dem Laden geändert haben („Karten vorbereiten“ auf einem anderen Gerät).
  getJson("api/editions").then((list) => {
    for (const e of list) {
      const known = state.editions.get(e.slug);
      if (known) known.playableCount = e.playableCount;
    }
    if (el.roomDialog.open) renderCreateEditions();
  }).catch(() => {});
}

function setRoomInfo(text, warn = false) {
  el.roomInfo.textContent = text;
  el.roomInfo.classList.toggle("is-warn", warn);
}

// Spielleiter in der Lobby: Editionen und Regeln des Raums vorbelegt, „Übernehmen“ schickt UpdateRoom.
function openRoomEdit() {
  const room = online.room;
  if (!room || room.state !== "lobby") return;
  setDialogMode("edit");
  el.createEditions.replaceChildren();
  renderCreateEditions(new Set(room.editions));
  renderCreateSettings(Rooms.readSettings(room.settings));
  el.createSettings.closest("details").open = true;
  el.roomDialog.showModal();
}

// preset: diese Editionen ankreuzen (Lobby ändern); sonst bleibt die Auswahl, beim ersten Mal die aktiven.
function renderCreateEditions(preset = null) {
  const chosen = preset || new Set([...el.createEditions.querySelectorAll("input:checked")].map((b) => b.value));
  const first = chosen.size === 0;
  el.createEditions.replaceChildren(...[...state.editions.values()].map((edition) => {
    const li = document.createElement("li");
    li.className = "edition";
    li.style.setProperty("--ed", edition.color);
    const empty = !edition.playableCount;
    li.classList.toggle("is-empty", empty);
    const label = document.createElement("label");
    label.className = "edition-toggle";
    const box = document.createElement("input");
    box.type = "checkbox";
    box.value = edition.slug;
    box.disabled = empty;
    box.checked = !empty && (first ? state.active.includes(edition.slug) : chosen.has(edition.slug));
    const swatch = document.createElement("span");
    swatch.className = "edition-swatch";
    swatch.setAttribute("aria-hidden", "true");
    const name = document.createElement("span");
    name.className = "edition-name";
    name.textContent = edition.name;
    const meta = document.createElement("small");
    meta.textContent = Rooms.playableLine(edition, !!(state.files && state.files.unlocked)) +
      (empty ? " · erst „Karten vorbereiten“" : "");
    name.appendChild(meta);
    label.append(box, swatch, name);
    li.appendChild(label);
    return li;
  }));
}

// Namensfelder für „Mehrere an diesem Gerät“: gemerkte Namen, sonst der eigene Name und ein leeres Feld.
function renderLocalNames() {
  const saved = store.get("oz-local-names", null);
  const names = Array.isArray(saved) && saved.length ? saved : [store.get("oz-player-name", ""), ""];
  el.localNameList.replaceChildren();
  for (const name of names.slice(0, Rooms.MAX_PLAYERS)) addLocalName(name);
  while (el.localNameList.children.length < Rooms.MIN_PLAYERS) addLocalName("");
}

function addLocalName(value, focus = false) {
  if (el.localNameList.children.length >= Rooms.MAX_PLAYERS) return;
  const li = document.createElement("li");
  const input = document.createElement("input");
  input.maxLength = 40;
  input.autocomplete = "off";
  input.spellcheck = false;
  input.value = value || "";
  input.setAttribute("aria-label", "Name");
  const remove = document.createElement("button");
  remove.type = "button";
  remove.className = "link";
  remove.textContent = "Entfernen";
  remove.addEventListener("click", () => { li.remove(); updateLocalNames(); });
  li.append(input, remove);
  el.localNameList.appendChild(li);
  updateLocalNames();
  if (focus) input.focus();
}

// Nummern als Platzhalter, „Entfernen“ erst ab drei Feldern, „Spieler hinzufügen“ bis acht.
function updateLocalNames() {
  const rows = [...el.localNameList.children];
  rows.forEach((li, i) => {
    li.querySelector("input").placeholder = i === 0 ? "Spieler 1 (leitet)" : `Spieler ${i + 1}`;
    li.querySelector("button").hidden = rows.length <= Rooms.MIN_PLAYERS;
  });
  el.localAddName.hidden = rows.length >= Rooms.MAX_PLAYERS;
}

// saved: vollständige Einstellungen (Rooms.readSettings), mit denen das Formular vorbelegt wird.
function renderCreateSettings(saved) {
  const fields = SETTING_SELECTS.map(([key, text]) => {
    const label = document.createElement("label");
    label.className = "print-field";
    const span = document.createElement("span");
    span.textContent = text;
    const select = document.createElement("select");
    select.name = key;
    select.append(...Rooms.SETTING_CHOICES[key].map((v) => new Option(Rooms.choiceLabel(key, v), String(v))));
    select.value = String(saved[key]);
    label.append(span, select);
    return label;
  });
  const switches = SETTING_SWITCHES.map(([key, text]) => {
    const label = document.createElement("label");
    label.className = "print-check";
    const box = document.createElement("input");
    box.type = "checkbox";
    box.name = key;
    box.checked = saved[key];
    const span = document.createElement("span");
    span.textContent = text;
    label.append(box, span);
    return label;
  });
  el.createHostAudio.checked = saved.hostAudio;
  el.createOwnAudio.checked = !saved.hostAudio;
  const [turnCheck, turnField] = turnSecondsFields(saved);
  el.createSettings.replaceChildren(fields[0], turnField, ...fields.slice(1), turnCheck, ...switches);
}

// Zugfrist (SPEC 17.10): Häkchen „Zugfrist“ und frei wählbare Sekunden; ohne Häkchen ist das Zahlenfeld gesperrt.
function turnSecondsFields(saved) {
  const check = document.createElement("label");
  check.className = "print-check";
  const box = document.createElement("input");
  box.type = "checkbox";
  box.name = "turnLimit";
  box.checked = saved.turnSeconds > 0;
  const text = document.createElement("span");
  text.textContent = "Zugfrist ab Songstart (wer nicht rechtzeitig legt, verliert die Karte)";
  check.append(box, text);

  const field = document.createElement("label");
  field.className = "print-field";
  const span = document.createElement("span");
  span.textContent = `Zugfrist in Sekunden (${Rooms.TURN_SECONDS.min}–${Rooms.TURN_SECONDS.max})`;
  const input = document.createElement("input");
  input.type = "number";
  input.name = "turnSeconds";
  input.inputMode = "numeric";
  input.min = String(Rooms.TURN_SECONDS.min);
  input.max = String(Rooms.TURN_SECONDS.max);
  input.step = "1";
  input.value = String(saved.turnSeconds || Rooms.DEFAULT_SETTINGS.turnSeconds);
  input.disabled = !box.checked;
  box.addEventListener("change", () => { input.disabled = !box.checked; });
  field.append(span, input);
  return [check, field];
}

function readCreateSettings() {
  const values = {};
  for (const input of el.createSettings.querySelectorAll("select, input")) {
    values[input.name] = input.type === "checkbox" ? input.checked : input.value;
  }
  values.hostAudio = el.createHostAudio.checked;   // Wahl „Ton nur bei mir“ (SPEC 20.1), außerhalb von „Regeln anpassen“
  // Ungültige Zugfrist nicht still durch den Standard ersetzen: erst nachfragen (submitCreate prüft).
  if (values.turnLimit && Rooms.turnSecondsFrom(values.turnSeconds) === null) return null;
  return Rooms.readSettings(values);
}

// Name prüfen und merken; null mit Hinweis, wenn er nicht taugt.
function readPlayerName() {
  const name = Rooms.normalizeName(el.roomName.value);
  if (!name) {
    setRoomInfo(`Bitte deinen Namen eingeben (1 bis ${Rooms.MAX_NAME} Zeichen).`, true);
    el.roomName.focus();
    return null;
  }
  el.roomName.value = name;
  store.set("oz-player-name", name);
  return name;
}

// Kurzinfo zum eingegebenen Code (GET /api/rooms/{code}); unbekannte Codes zählen auf dem Server für die Bremse.
let previewToken = 0;
async function previewRoom() {
  const code = Rooms.parseRoomCode(el.joinCode.value);
  const mine = ++previewToken;
  el.joinPreview.classList.remove("is-warn");
  if (!code) { el.joinPreview.textContent = ""; return; }
  try {
    const room = await getJson(`api/rooms/${code}`);
    if (mine !== previewToken) return;
    const names = room.editions.map((slug) => (state.editions.get(slug) || { name: slug }).name).join(", ");
    el.joinPreview.textContent = `Raum ${room.code}: ${room.players} von ${room.maxPlayers} Spielern · ${names}`;
  } catch (err) {
    if (mine !== previewToken) return;
    el.joinPreview.textContent = errText(err);
    el.joinPreview.classList.add("is-warn");
  }
}

async function runRoomAction(call) {
  if (online.busy) return;
  online.busy = true;
  el.joinBtn.disabled = el.createBtn.disabled = true;
  setRoomInfo("Verbinde …");
  try {
    const reply = await call();
    if (reply.ok) {
      setRoomInfo("");
      enterRoom(reply);
    } else {
      setRoomInfo(reply.error, true);
    }
  } catch (err) {
    setRoomInfo("Keine Verbindung zum Server: " + errText(err), true);
  } finally {
    online.busy = false;
    el.joinBtn.disabled = el.createBtn.disabled = false;
  }
}

function submitJoin(e) {
  e.preventDefault();
  const code = Rooms.parseRoomCode(el.joinCode.value);
  if (!code) {
    setRoomInfo(`Bitte den Raumcode mit ${Rooms.CODE_LENGTH} Zeichen eingeben (Buchstaben und Ziffern, ohne I, O, 0, 1).`, true);
    el.joinCode.focus();
    return;
  }
  const name = readPlayerName();
  if (name) runRoomAction(() => invokeRoom("JoinRoom", code, name));
}

function submitCreate(e) {
  e.preventDefault();
  let names = null;
  if (online.dialogMode === "edit") {
    submitRoomEdit();
    return;
  }
  if (online.dialogMode === "local") {
    const read = Rooms.readLocalNames([...el.localNameList.querySelectorAll("input")].map((i) => i.value));
    if (read.error) { setRoomInfo(read.error, true); return; }
    names = read.names;
  }
  const name = names ? names[0] : readPlayerName();
  if (!name) return;
  const editions = [...el.createEditions.querySelectorAll("input:checked")].map((b) => b.value);
  if (editions.length === 0) {
    setRoomInfo("Bitte mindestens eine Edition mit spielbaren Karten wählen.", true);
    return;
  }
  const settings = readCreateSettings();
  if (!settings) {
    el.createSettings.closest("details").open = true;
    setRoomInfo(`Die Zugfrist muss eine ganze Zahl zwischen ${Rooms.TURN_SECONDS.min} und ${Rooms.TURN_SECONDS.max} Sekunden sein, oder das Häkchen „Zugfrist“ abwählen.`, true);
    return;
  }
  if (names) {
    store.set("oz-local-names", names);
    store.set("oz-local-settings", settings);
    // Das Spiel startet sofort: Autoplay und Anmeldung gleich mitschicken, sonst gälten sie erst ab dem zweiten Song.
    const device = { autoplay: autoplayHere(), fullSongs: !!(state.music && state.music.isAuthorized) };
    runRoomAction(() => invokeRoom("CreateLocalGame", { names, editions, settings, ...device }));
    return;
  }
  store.set("oz-room-settings", settings);
  runRoomAction(() => invokeRoom("CreateRoom", { name, editions, settings }));
}

async function submitRoomEdit() {
  const editions = [...el.createEditions.querySelectorAll("input:checked")].map((b) => b.value);
  if (editions.length === 0) {
    setRoomInfo("Bitte mindestens eine Edition mit spielbaren Karten wählen.", true);
    return;
  }
  const settings = readCreateSettings();
  if (!settings) {
    setRoomInfo(`Die Zugfrist muss eine ganze Zahl zwischen ${Rooms.TURN_SECONDS.min} und ${Rooms.TURN_SECONDS.max} Sekunden sein, oder das Häkchen „Zugfrist“ abwählen.`, true);
    return;
  }
  el.createBtn.disabled = true;
  try {
    const reply = await invokeRoom("UpdateRoom", { editions, settings });
    if (!reply.ok) { setRoomInfo(reply.error, true); return; }
    store.set("oz-room-settings", settings);
    el.roomDialog.close();
  } catch (err) {
    setRoomInfo("Keine Verbindung zum Server: " + errText(err), true);
  } finally {
    el.createBtn.disabled = false;
  }
}

// Knopf „Regeln“: ohne Raum alle Spielarten, im Raum nur die Regeln dieser Runde (SPEC 20.5).
function openRules() {
  const room = inRoom() ? online.room : null;
  const bonusTexts = room ? room.editions.map((slug) => (state.editions.get(slug) || {}).bonusText) : [];
  const sections = Rooms.rulesSections(room, { bonusTexts, apple: room ? roomApple(room) : true });
  el.rulesTitle.textContent = room ? "Regeln dieser Runde" : "Regeln";
  el.rulesBody.replaceChildren(...sections.flatMap(({ title, items }) => {
    const head = document.createElement("h4");
    head.className = "editions-head";
    head.textContent = title;
    const list = document.createElement("ul");
    list.append(...items.map((text) => {
      const li = document.createElement("li");
      li.textContent = text;
      return li;
    }));
    return [head, list];
  }));
  el.rulesDialog.showModal();
}

// Beim Start: gespeicherten Platz wieder einnehmen oder den Beitritt aus einem Raumlink anbieten.
function startOnline(fromLink, linkCode) {
  const seat = Rooms.validSeat(store.get("oz-room", null));
  if (!seat) store.remove("oz-room");
  if (seat && (!fromLink || linkCode === seat.code)) {
    online.seat = seat;
    el.roomCode.textContent = seat.code;
    showRoomStage(true);
    rejoinRoom();
    return;
  }
  if (fromLink) {
    if (linkCode) openRoomDialog(linkCode);
    else notice("Dieser Raumlink ist unvollständig. Bitte den Code beim Spielleiter erfragen.");
  }
}

/* ---------- QR-Scanner ---------- */

const SCAN_HINT = "QR-Code der Karte in den Rahmen halten";
const SCAN_SIZE = 600;       // Kantenlänge des ausgewerteten Bildausschnitts in Pixeln
const SCAN_INTERVAL = 120;   // ms zwischen zwei Auswertungen; jsQR blockiert sonst auf älteren iPhones die Oberfläche
let scanStream = null;
let scanStarting = false;
let scanLoop = 0;
let scanLastAt = 0;
let scanHintTimer = 0;
let scanReturnFocus = null;

function cameraError(err) {
  switch (err && err.name) {
    case "NotAllowedError":
    case "SecurityError":
      return "Kein Kamerazugriff. Die Kamera in den Einstellungen des Browsers für diese Seite erlauben oder die Nummer eintippen.";
    case "NotFoundError":
    case "OverconstrainedError":
      return "Keine Kamera gefunden. Bitte die Nummer eintippen.";
    case "NotReadableError":
      return "Die Kamera wird gerade von einer anderen App benutzt. Diese schließen oder die Nummer eintippen.";
    default:
      return `Die Kamera lässt sich nicht starten (${(err && (err.message || err.name)) || err}). Bitte die Nummer eintippen.`;
  }
}

async function openScanner() {
  if (scanStream || scanStarting) return;
  if (!window.isSecureContext) {
    notice("Die Kamera geht nur über HTTPS (oder localhost). Bitte die Nummer eintippen.");
    return;
  }
  if (!navigator.mediaDevices || !navigator.mediaDevices.getUserMedia) {
    notice("Die Kamera ist hier nicht verfügbar. Bitte die Nummer eintippen.");
    return;
  }
  if (typeof window.jsQR !== "function") {
    notice(navigator.onLine === false
      ? "Der QR-Scanner braucht beim ersten Mal Internet. Bitte die Nummer eintippen."
      : "Der QR-Scanner ist noch nicht geladen. Kurz warten und erneut versuchen.");
    return;
  }
  scanStarting = true;
  try {
    // Höhere Auflösung hilft bei kleinen QR-Codes auf Abstand; ausgewertet wird ohnehin nur ein Ausschnitt.
    scanStream = await navigator.mediaDevices.getUserMedia({
      video: { facingMode: { ideal: "environment" }, width: { ideal: 1280 }, height: { ideal: 720 } }, audio: false,
    });
  } catch (err) {
    notice(cameraError(err));
    return;
  } finally {
    scanStarting = false;
  }
  scanReturnFocus = document.activeElement;
  el.video.srcObject = scanStream;
  setScanHint(SCAN_HINT);
  el.scanner.hidden = false;
  el.scanClose.focus();
  await el.video.play().catch(() => {});
  if (!scanStream) return;   // während play() geschlossen
  scanLastAt = 0;
  scanLoop = requestAnimationFrame(scanFrame);
}

function closeScanner() {
  cancelAnimationFrame(scanLoop);
  clearTimeout(scanHintTimer);
  if (scanStream) scanStream.getTracks().forEach((t) => t.stop());
  scanStream = null;
  el.video.srcObject = null;
  if (el.scanner.hidden) return;
  el.scanner.hidden = true;
  if (scanReturnFocus && document.contains(scanReturnFocus)) scanReturnFocus.focus();
  scanReturnFocus = null;
}

// Hinweis im Scanner; Warnungen verschwinden nach kurzer Zeit wieder.
function setScanHint(text, warn) {
  clearTimeout(scanHintTimer);
  el.scanHint.textContent = text;
  el.scanHint.classList.toggle("is-warn", !!warn);
  if (warn) scanHintTimer = setTimeout(() => setScanHint(SCAN_HINT), 2500);
}

function scanFrame(now) {
  scanLoop = requestAnimationFrame(scanFrame);
  const v = el.video;
  if (now - scanLastAt < SCAN_INTERVAL || v.readyState < v.HAVE_ENOUGH_DATA || !v.videoWidth) return;
  scanLastAt = now;
  // Nur das mittlere Quadrat auswerten: Dort liegt der Rahmen, und auf dem kleineren Bild ist jsQR schneller.
  const side = Math.min(v.videoWidth, v.videoHeight);
  const size = Math.min(SCAN_SIZE, side);
  const c = el.canvas;
  if (c.width !== size) { c.width = size; c.height = size; }
  const ctx = c.getContext("2d", { willReadFrequently: true });
  ctx.drawImage(v, (v.videoWidth - side) / 2, (v.videoHeight - side) / 2, side, side, 0, 0, size, size);
  const code = window.jsQR(ctx.getImageData(0, 0, size, size).data, size, size, { inversionAttempts: "dontInvert" });
  if (!code || !code.data) return;
  const link = Ed.parseCardLink(code.data);
  if (!link) {
    setScanHint("Das ist kein Ohrenzeuge-Code. Bitte den QR-Code einer Karte scannen.", true);
    return;
  }
  if (navigator.vibrate) navigator.vibrate(60);
  closeScanner();
  openCardLink(link);
}

/* ---------- Favoriten (SPEC 19) ---------- */

// Zugriff auf /api/favorites. 401 heißt: nicht (mehr) angemeldet, das Gerät vergisst die Liste.
async function favFetch(method, url, body) {
  const res = await fetch(url, {
    method, cache: "no-store",
    headers: body ? { "Content-Type": "application/json" } : undefined,
    body: body ? JSON.stringify(body) : undefined,
  });
  let data = null;
  try { data = await res.json(); } catch { /* 204 oder kein JSON */ }
  // Bei der Anmeldung heißt 401 nur „PIN falsch“.
  if (res.status === 401 && url !== "api/favorites/login") forgetFavorites();
  return { ok: res.ok, status: res.status, data, error: (data && data.error) || `Server antwortet mit ${res.status}` };
}

function favItemUrl(slug, card) {
  return `api/favorites/${encodeURIComponent(slug)}/${card}`;
}

function forgetFavorites() {
  fav.name = null;
  fav.items = [];
  fav.keys = new Set();
  fav.removed.clear();
  updateHearts();
}

// Stand vom Server holen (beim Start, nach der Anmeldung, beim Öffnen der Liste). Liefert true, wenn angemeldet.
async function loadFavorites() {
  try {
    const res = await favFetch("GET", "api/favorites");
    if (!res.ok) {
      if (res.status === 401) forgetFavorites();
      return false;
    }
    fav.name = res.data.name;
    fav.items = res.data.items || [];
    fav.keys = Fav.keysOf(fav.items);
    fav.removed.clear();
    updateHearts();
    return true;
  } catch {
    return !!fav.name;   // offline: alter Stand bleibt
  }
}

// Angemeldet? Sonst den Anmeldedialog zeigen; true, sobald eine Liste offen ist.
async function ensureFavLogin() {
  if (!fav.name) await loadFavorites();
  if (fav.name) return true;
  return openFavLogin();
}

function openFavLogin() {
  if (fav.login) fav.login(false);
  fav.loginOk = false;
  el.favName.value = el.favName.value || store.get("oz-player-name", "");
  el.favPin.value = "";
  setFavLoginInfo("");
  el.favLoginDialog.showModal();
  (el.favName.value ? el.favPin : el.favName).focus();
  return new Promise((resolve) => { fav.login = resolve; });
}

function setFavLoginInfo(text, warn = false) {
  el.favLoginInfo.textContent = text;
  el.favLoginInfo.classList.toggle("is-warn", warn);
}

// Anmelden; gibt es den Namen nicht, erst nachfragen und dann anlegen (ein Tippfehler soll keine zweite Liste anlegen).
async function submitFavLogin(e) {
  e.preventDefault();
  const name = Rooms.normalizeName(el.favName.value);
  const pin = el.favPin.value.trim();
  const problem = Fav.loginProblem(name, pin);
  if (problem) {
    setFavLoginInfo(problem, true);
    (name ? el.favPin : el.favName).focus();
    return;
  }
  el.favLoginBtn.disabled = true;
  setFavLoginInfo("Einen Moment …");
  try {
    let res = await favFetch("POST", "api/favorites/login", { name, pin, create: false });
    if (res.status === 404 && res.data && res.data.unknown) {
      setFavLoginInfo("");
      if (!(await askConfirm(Fav.createQuestion(name), "Anlegen"))) return;
      res = await favFetch("POST", "api/favorites/login", { name, pin, create: true });
    }
    if (!res.ok) {
      setFavLoginInfo(res.error, true);
      el.favPin.select();
      return;
    }
    await loadFavorites();
    el.favPin.value = "";
    fav.loginOk = true;
    el.favLoginDialog.close();
  } catch (err) {
    setFavLoginInfo("Keine Verbindung zum Server: " + errText(err), true);
  } finally {
    el.favLoginBtn.disabled = false;
  }
}

// Herz für eine aufgedeckte Karte (Zeitleiste im Raum); den Zustand setzt updateHearts.
function heartButton(slug, card) {
  const button = document.createElement("button");
  button.type = "button";
  button.className = "fav-heart";
  button.dataset.fav = Fav.key(slug, card);
  paintHeart(button);
  button.addEventListener("click", () => toggleFavorite(slug, card));
  return button;
}

function paintHeart(button) {
  const on = fav.keys.has(button.dataset.fav);
  button.textContent = on ? HEART_ON : HEART_OFF;
  button.setAttribute("aria-pressed", String(on));
  button.setAttribute("aria-label", Fav.heartLabel(on));
  button.title = Fav.heartLabel(on) + (button === el.revFav && hasKeyboard() ? " (F)" : "");
}

function updateHearts() {
  for (const button of document.querySelectorAll(".fav-heart[data-fav]")) paintHeart(button);
}

// Herz im Auflösen-Block (Einzelspiel und Raum), erst nach dem Auflösen.
function setRevealFavorite(slug, card) {
  if (!slug || !card) return;
  fav.reveal = { slug, card };
  el.revFav.dataset.fav = Fav.key(slug, card);
  paintHeart(el.revFav);
  el.revFav.hidden = false;
}

function favNotice(text) {
  if (el.favDialog.open) el.favCount.textContent = text;
  else if (inRoom()) setStatus(text);
  else notice(text);
}

// Herz umschalten. Ohne Anmeldung erst der Dialog, danach wird das Herz gesetzt.
async function toggleFavorite(slug, card) {
  if (!(await ensureFavLogin())) return;
  const k = Fav.key(slug, card);
  const on = !fav.keys.has(k);
  setFavoriteKey(k, on);   // sofort zeigen, bei Fehler zurück
  try {
    const res = await favFetch(on ? "PUT" : "DELETE", favItemUrl(slug, card));
    if (res.ok) return;
    setFavoriteKey(k, !on);
    favNotice(res.status === 401 ? "Bitte bei den Favoriten neu anmelden." : res.error);
  } catch (err) {
    setFavoriteKey(k, !on);
    favNotice("Favorit nicht gespeichert: " + errText(err));
  }
}

function setFavoriteKey(k, on) {
  if (on) fav.keys.add(k);
  else fav.keys.delete(k);
  updateHearts();
}

// Liste außerhalb einer Runde (SPEC 19.5).
async function openFavorites() {
  if (inGame()) return;
  if (!(await ensureFavLogin())) return;
  await loadFavorites();
  if (!fav.name) return;
  el.favSearch.value = "";
  renderFavorites();
  el.favDialog.showModal();
}

function renderFavorites() {
  el.favTitle.textContent = Fav.title(fav.name);
  const left = fav.items.filter((i) => !fav.removed.has(Fav.key(i.edition, i.card))).length;
  el.favCount.textContent = Fav.countText(left);
  const shown = Fav.filter(fav.items, el.favSearch.value);
  const empty = shown.length ? "" : Fav.emptyText(fav.items.length, el.favSearch.value);
  el.favEmpty.textContent = empty;
  el.favEmpty.hidden = !empty;
  el.favSearch.hidden = fav.items.length === 0;
  el.favList.replaceChildren(...shown.map(favoriteItem));
}

function favoriteItem(item) {
  const k = Fav.key(item.edition, item.card);
  const removed = fav.removed.has(k);
  const li = document.createElement("li");
  li.className = "fav-item";
  li.classList.toggle("is-removed", removed);
  li.style.setProperty("--ed", Ed.ensureContrast(item.color, DARK_BACKGROUNDS, 4.5, "#E8B04A"));

  const year = document.createElement("span");
  year.className = "fav-year";
  year.textContent = item.year;
  const text = document.createElement("div");
  text.className = "fav-text";
  const title = document.createElement("strong");
  title.textContent = item.title;
  const sub = document.createElement("small");
  sub.textContent = Fav.subline(item);
  const code = document.createElement("small");
  code.className = "fav-code";
  code.textContent = [Fav.cardLabel(item), item.editionName, !item.current && Fav.STALE_TEXT].filter(Boolean).join(" · ");
  text.append(title, sub, code);

  const heart = document.createElement("button");
  heart.type = "button";
  heart.className = "fav-heart";
  heart.textContent = removed ? HEART_OFF : HEART_ON;
  heart.setAttribute("aria-pressed", String(!removed));
  heart.setAttribute("aria-label", `${item.title}: ${Fav.heartLabel(!removed)}`);
  heart.addEventListener("click", () => toggleListFavorite(item));

  const links = document.createElement("div");
  links.className = "fav-links";
  for (const link of Fav.links(item)) {
    const a = document.createElement("a");
    a.href = link.url;
    a.target = "_blank";
    a.rel = "noopener";
    a.textContent = link.label;
    a.setAttribute("aria-label", `${item.title} bei ${link.label}`);
    links.appendChild(a);
  }
  if (removed) {
    const undo = document.createElement("button");
    undo.type = "button";
    undo.textContent = "Rückgängig";
    undo.addEventListener("click", () => toggleListFavorite(item));
    links.appendChild(undo);
  }
  li.append(year, text, heart);
  if (links.childElementCount) li.appendChild(links);
  return li;
}

// In der Liste ohne Rückfrage entfernen; die Zeile bleibt bis zum Schließen ausgegraut und lässt sich zurückholen.
async function toggleListFavorite(item) {
  const k = Fav.key(item.edition, item.card);
  const restore = fav.removed.has(k);
  try {
    const res = await favFetch(restore ? "PUT" : "DELETE", favItemUrl(item.edition, item.card));
    if (!res.ok) {
      el.favCount.textContent = res.status === 404 && restore
        ? "Diese Karte gibt es nicht mehr, sie lässt sich nicht wieder merken."
        : res.error;
      return;
    }
    if (restore) fav.removed.delete(k);
    else fav.removed.add(k);
    setFavoriteKey(k, restore);
    renderFavorites();
  } catch (err) {
    el.favCount.textContent = "Keine Verbindung zum Server: " + errText(err);
  }
}

async function logoutFavorites() {
  try { await favFetch("POST", "api/favorites/logout"); } catch { /* Cookie verfällt sonst von selbst */ }
  forgetFavorites();
  el.favDialog.close();
}

// Ganze Liste löschen: Rückfrage mit erneuter PIN (SPEC 19.1).
async function deleteFavorites() {
  const pin = await askDialog({
    text: Fav.deleteQuestion(fav.name, fav.items.length), ok: "Löschen", input: { label: "PIN", type: "password" },
  });
  if (pin === null) return;
  try {
    const res = await fetch("api/favorites", {
      method: "DELETE", cache: "no-store", headers: { "Content-Type": "application/json" }, body: JSON.stringify({ pin: pin.trim() }),
    });
    if (!res.ok) {
      let data = null;
      try { data = await res.json(); } catch { /* kein JSON */ }
      el.favCount.textContent = (data && data.error) || `Server antwortet mit ${res.status}`;
      return;
    }
    forgetFavorites();
    el.favDialog.close();
    notice("Die Favoritenliste ist gelöscht.");
  } catch (err) {
    el.favCount.textContent = "Keine Verbindung zum Server: " + errText(err);
  }
}
