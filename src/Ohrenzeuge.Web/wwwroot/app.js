"use strict";

/* Ohrenzeuge – Musik-Ratespiel mit Apple Music (MusicKit JS v3) */

const APP_NAME = "Ohrenzeuge";
const $ = (sel) => document.querySelector(sel);
const pad = (n) => String(n).padStart(4, "0");
const Ed = window.OzEditions;     // reine Editionslogik aus editions.js
const Keys = window.OzKeys;       // Tastaturkürzel aus keys.js
const Match = window.OzMatching;   // Trefferbewertung aus matching.js
const Prep = window.OzPrepare;     // „Karten vorbereiten“ aus prepare.js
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
  connect: $("#connectBtn"), notice: $("#notice"),
  cardEdition: $("#cardEdition"), cardNo: $("#cardNo"), cardStatus: $("#cardStatus"),
  play: $("#playBtn"), restart: $("#restartBtn"), reveal: $("#revealBtn"),
  revealBox: $("#reveal"), revYear: $("#revYear"), revArt: $("#revArt"), revBody: $("#revBody"),
  revTitle: $("#revTitle"), revArtist: $("#revArtist"), revAlbum: $("#revAlbum"),
  revWorkBox: $("#revWorkBox"), revWork: $("#revWork"), revWorkKicker: $("#revWorkKicker"), revPoster: $("#revPoster"),
  wrong: $("#wrongBtn"),
  scanBtn: $("#scanBtn"), manualForm: $("#manualForm"), manualInput: $("#manualInput"), random: $("#randomBtn"),
  scanner: $("#scanner"), video: $("#scanVideo"), canvas: $("#scanCanvas"), scanClose: $("#scanClose"), scanHint: $("#scanHint"),
  picker: $("#picker"), pickerSearch: $("#pickerSearch"), pickerInput: $("#pickerInput"), pickerList: $("#pickerList"),
  pickerInfo: $("#pickerInfo"), pickerReset: $("#pickerReset"),
  editionsBox: $("#editions"), editionsHead: $("#editionsHead"), editionList: $("#editionList"),
  ask: $("#editionAsk"), askTitle: $("#askTitle"), askList: $("#askList"),
  keysBtn: $("#keysBtn"), keysHelp: $("#keysHelp"),
  printBtn: $("#printBtn"), printDialog: $("#printDialog"), printForm: $("#printForm"), printEditionField: $("#printEditionField"),
  printEdition: $("#printEdition"), printFrom: $("#printFrom"), printTo: $("#printTo"), printRules: $("#printRules"),
  printInfo: $("#printInfo"), printLink: $("#printLink"),
  prepareBtn: $("#prepareBtn"), prepareDialog: $("#prepareDialog"), prepareEditionField: $("#prepareEditionField"),
  prepareEdition: $("#prepareEdition"), prepareCount: $("#prepareCount"), prepareProgress: $("#prepareProgress"),
  prepareInfo: $("#prepareInfo"), prepareStart: $("#prepareStart"), prepareMissing: $("#prepareMissing"),
};

const state = {
  music: null,
  storefront: "de",
  editions: new Map(),  // slug -> { slug, code, name, description, color, cardCount, cards: Map(card -> Karte) }
  active: [],           // Slugs der aktivierten Editionen (pro Gerät gespeichert)
  edition: null,        // zuletzt verwendete Edition
  current: null,        // aktuelle Karte aus der API
  appleId: null,        // aufgelöste Apple-Music-ID der aktuellen Karte
  loadToken: 0,         // verhindert, dass alte Ladevorgänge neue überschreiben
  stopping: false,      // eigenes stop() läuft (kein "Song zu Ende")
  playRequestedAt: 0,   // Zeitpunkt des Tipps auf Abspielen (Messung in der Konsole)
  playFrom: 0,          // Abspielzeit beim Tipp; erst wenn sie darüber hinausläuft, ist Ton zu hören
  audible: false,       // Ton kommt wirklich (isPlaying meldet MusicKit schon vorher)
  hasPlayed: false,     // aktuelle Karte lief seit dem Laden bzw. seit dem letzten Ende
  preparing: null,      // AbortController, solange „Karten vorbereiten“ läuft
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

function setStatus(text) { el.cardStatus.textContent = text; }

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
  music.previewOnly = !music.isAuthorized;
  updateConnectChip();
  if (!music.isAuthorized) {
    notice(PREVIEW_NOTICE);
  } else if (music.storefrontCountryCode && music.storefrontCountryCode !== state.storefront) {
    notice(`Dein Apple-Music-Konto gehört zum Land „${music.storefrontCountryCode}“, die App sucht im Katalog „${state.storefront}“. ` +
      "Songs können deshalb fehlen. Auf dem Server App:Storefront anpassen.");
  } else {
    notice("");
  }
}

// Geladene Karte neu einreihen: nach einem Wechsel des Anmeldestatus (richtiger Modus) und nach dem Ende
// des Songs (sonst steht die Warteschlange hinter dem Titel und der nächste Tipp spielt nichts).
async function requeueCurrent(statusText) {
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

function readyText() {
  const preview = state.music && state.music.previewOnly ? " (30-Sekunden-Vorschau)" : "";
  return hasKeyboard()
    ? `Bereit${preview}. Abspielen mit der Leertaste.`
    : `Bereit${preview}. Handy umdrehen und abspielen.`;
}

function enableControls(on) {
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

init();

async function init() {
  if ("serviceWorker" in navigator) {
    navigator.serviceWorker.register("sw.js").catch(() => {});
  }

  bindEvents();

  // Kartenlink /c/{slug}/{card} (QR-Code mit der normalen Kamera gescannt): Karte merken und die Adresse auf
  // die Startseite zurücksetzen, damit Neuladen nach „Nächste Karte“ nicht wieder die alte Karte öffnet.
  const isCardPath = /^\/c(\/|$)/.test(location.pathname);
  const link = isCardPath ? Ed.parseCardLink(location.pathname) : null;
  if (isCardPath) {
    history.replaceState(null, "", "./");
    if (link) setStatus("Karte wird geöffnet …");
  }

  try {
    await loadEditions();
  } catch (err) {
    notice(navigator.onLine === false
      ? "Keine Internetverbindung. Ohrenzeuge braucht Netz für die Karten und Apple Music."
      : "Die Editionen konnten nicht geladen werden: " + errText(err));
    return;
  }

  await setupMusic();

  if (link) openCardLink(link);
  else if (isCardPath) notice("Dieser Kartenlink ist unvollständig. Bitte die Karte scannen oder die Nummer eintippen.");
}

// Kartenlink aus Adresszeile oder Scanner öffnen. Wie beim Kürzel gilt die Edition auch, wenn sie nicht aktiv ist.
function openCardLink({ slug, card }) {
  if (!state.editions.has(slug)) {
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
    state.music.addEventListener("playbackStateDidChange", onPlaybackChange);
    state.music.addEventListener("nowPlayingItemDidChange", maskNowPlaying);
    state.music.addEventListener("playbackTimeDidChange", onPlaybackTime);
    state.music.addEventListener("authorizationStatusDidChange", async () => {
      syncAuthorization();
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
    reset.addEventListener("click", () => {
      if (confirm(`Gespielte Karten von „${edition.name}“ zurücksetzen? Der Zufall zieht dann wieder aus allen Karten.`)) {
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
  el.connect.addEventListener("click", connect);
  el.play.addEventListener("click", togglePlay);
  el.restart.addEventListener("click", restart);
  el.reveal.addEventListener("click", reveal);
  el.wrong.addEventListener("click", openPicker);
  el.revPoster.addEventListener("error", onPosterError);
  el.revPoster.addEventListener("load", onPosterLoad);
  el.scanBtn.addEventListener("click", openScanner);
  el.scanClose.addEventListener("click", closeScanner);
  el.keysBtn.addEventListener("click", toggleKeysHelp);
  el.printBtn.addEventListener("click", openPrint);
  el.printForm.addEventListener("input", updatePrint);
  el.printEdition.addEventListener("change", () => {
    // Andere Edition, anderer Nummernbereich: die Grenzen der vorigen gelten nicht mehr.
    el.printFrom.value = "";
    el.printTo.value = "";
    updatePrint();
  });
  el.printForm.addEventListener("submit", (e) => e.preventDefault());
  el.prepareBtn.addEventListener("click", openPrepare);
  el.prepareEdition.addEventListener("change", updatePrepare);
  el.prepareStart.addEventListener("click", togglePrepare);
  el.prepareDialog.addEventListener("close", () => { if (state.preparing) state.preparing.abort(); });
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
  document.addEventListener("visibilitychange", () => {
    if (document.visibilityState === "hidden") closeScanner();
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
  el.prepareCount.textContent = `${fmtCount(total - missing)} von ${fmtCount(total)} Karten haben einen Treffer`;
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

const isStandalone = () =>
  navigator.standalone === true || (window.matchMedia && matchMedia("(display-mode: standalone)").matches);

// authorize() öffnet Apples Anmeldefenster und muss deshalb direkt im Tipp-Handler starten (kein await davor).
// Bekanntes Risiko (SPEC 8.5): In der installierten iOS-PWA kommt das Ergebnis oft nicht zurück, das Promise
// bleibt dann einfach offen. Deshalb nach der Rückkehr in die App nachsehen und es klar melden.
async function connect() {
  if (!state.music) return;
  if (state.music.isAuthorized) {
    if (confirm("Verbindung zu Apple Music trennen?")) await state.music.unauthorize();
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
function loadFromInput(text) {
  if (state.editions.size === 0) return;
  const parsed = Ed.parseCardInput(text);
  if (!parsed) {
    setStatus(`Bitte eine Kartennummer eingeben, zum Beispiel 42 oder ${state.editions.get(state.active[0]).code}-42.`);
    return;
  }
  const result = Ed.resolveEdition(parsed, [...state.editions.values()], state.active, state.edition && state.edition.slug);
  if (result.error === "unknown-code") {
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

    await queueSong(id);
    if (myLoad !== state.loadToken) return;
    setState("ready");
    setStatus(readyText());
    enableControls(true);
  } catch (err) {
    if (myLoad !== state.loadToken) return;
    setState("idle");
    setStatus("Fehler beim Laden: " + errText(err));
  }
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
  if (!state.music || !state.appleId) return;
  try {
    if (state.music.isPlaying) {
      await state.music.pause();
    } else {
      requestPlay(state.music.currentPlaybackTime);
      await state.music.play();
    }
  } catch (err) {
    setStatus("Wiedergabe nicht möglich: " + errText(err));
  }
}

// iOS erlaubt Ton nur direkt aus der Nutzeraktion: play() deshalb ohne vorheriges await aufrufen.
async function restart() {
  if (!state.music || !state.appleId) return;
  try {
    const seek = state.music.seekToTime(0);
    if (!state.music.isPlaying) {
      requestPlay(0);
      await state.music.play();
    }
    await seek;
  } catch (err) {
    setStatus("Wiedergabe nicht möglich: " + errText(err));
  }
}

async function stopPlayback() {
  if (!state.music) return;
  state.stopping = true;
  try { await state.music.stop(); } catch { /* nichts geladen */ } finally { state.stopping = false; }
}

function onPlaybackChange() {
  if (!state.current) return;
  const PS = window.MusicKit && MusicKit.PlaybackStates;
  // Am Ende einer Vorschau meldet MusicKit "stopped", sonst "ended"/"completed". Das eigene stop() beim
  // Kartenwechsel zählt nicht.
  const ended = PS && !state.stopping && [PS.completed, PS.ended, PS.stopped].includes(state.music.playbackState);
  if (!state.music.isPlaying) setAudible(false);
  if (state.music.isPlaying) {
    state.hasPlayed = true;
    setState("playing");
    setStatus(playingText());
  } else if (ended && state.hasPlayed) {
    state.hasPlayed = false;
    setState("ready");
    requeueCurrent(state.music.previewOnly
      ? "Vorschau zu Ende. Noch einmal abspielen oder auflösen."
      : "Zu Ende. Noch einmal abspielen oder auflösen.");
  } else if (document.body.dataset.state === "playing") {
    setState("ready");
    setStatus("Pausiert.");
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
  return state.music.previewOnly ? "Läuft … (30-Sekunden-Vorschau)" : "Läuft …";
}

function onPlaybackTime() {
  if (state.audible || !state.music.isPlaying || !(state.music.currentPlaybackTime > state.playFrom)) return;
  setAudible(true);
  if (state.playRequestedAt) {
    console.info(`Ohrenzeuge: Ton nach ${Math.round(performance.now() - state.playRequestedAt)} ms`);
    state.playRequestedAt = 0;
  }
  if (state.current) setStatus(playingText());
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
  for (const node of [el.revYear, el.revTitle, el.revArtist, el.revWork, el.revWorkKicker, el.revAlbum]) node.textContent = "";
  for (const img of [el.revArt, el.revPoster]) setImage(img, null);
  el.revWorkBox.classList.remove("is-wide");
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

  clearReveal();
  el.revYear.textContent = song.year || "";
  if (song.work) {
    el.revWork.textContent = song.work;
    el.revWorkKicker.textContent = [song.type, song.workYear].filter(Boolean).join(" · ");
    el.revWorkKicker.hidden = !el.revWorkKicker.textContent;
    if (song.workImage) setImage(el.revPoster, { src: song.workImage, alt: `Titelbild von ${song.work}` });
    showPoster(!!song.workImage);
    el.revWorkBox.hidden = false;
  }
  el.revTitle.textContent = song.title;
  el.revArtist.textContent = song.artist;
  const fromApple = !!(state.appleId && state.music);
  showArt(fromApple);   // dunkler Platzhalter, bis das Cover da ist
  el.revealBox.hidden = false;
  setStatus(state.music && state.music.isPlaying ? playingText() : "Aufgelöst.");

  if (!fromApple) return;
  let cover = null;
  try {
    const item = await getCatalogSong(state.appleId);
    if (!item || state.current !== song) return;
    const a = item.attributes;
    el.revTitle.textContent = a.name;
    el.revArtist.textContent = a.artistName;
    const appleYear = (a.releaseDate || "").slice(0, 4);
    el.revAlbum.textContent = [a.albumName, appleYear && `Apple Music: ${appleYear}`].filter(Boolean).join(", ");
    if (a.artwork && a.artwork.url) {
      cover = { src: a.artwork.url.replace("{w}", "600").replace("{h}", "600"), alt: `Cover von ${a.albumName}` };
    }
  } catch { /* Details sind optional */ } finally {
    if (state.current === song) {
      setImage(el.revArt, cover);
      showArt(!!cover);
    }
  }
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
  if (!confirm(`Gespeicherte Zuordnung für Karte ${cardLabel(edition, song.card)} entfernen?`)) return;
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
