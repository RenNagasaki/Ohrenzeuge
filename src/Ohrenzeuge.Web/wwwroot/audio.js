"use strict";

/* Eigene Musikdateien (SPEC 18): Abspieler für ein <audio>-Element mit derselben Schnittstelle, die app.js von
   MusicKit nutzt, dazu die Zusatzangaben beim Auflösen. Ohne DOM-Zugriff außer über das übergebene Element, damit
   node:test es mit einer Attrappe prüfen kann (tests/js/audio.test.js). */
(function (root) {
  // Kurzer stummer Ton zum Freischalten (iOS spielt ohne Tipp nur über Elemente, die schon einmal im Tipp liefen).
  const SILENCE = "data:audio/wav;base64,UklGRiQAAABXQVZFZm10IBAAAAABAAEAQB8AAEAfAAABAAgAZGF0YQAAAAA=";

  const cardPath = (slug, card) => `api/editions/${encodeURIComponent(slug)}/cards/${card}`;
  const audioUrl = (slug, card) => `${cardPath(slug, card)}/audio`;
  const detailsUrl = (slug, card) => `${cardPath(slug, card)}/details`;
  const coversUrl = (slug) => `api/editions/${encodeURIComponent(slug)}/covers/extract`;

  // Ein Element für alle Songs (SPEC 18.6): neue Quelle, play(). onChange bei play/pause/ended (wie MusicKits
  // playbackStateDidChange), onTime bei timeupdate, onError, wenn die Quelle nicht lädt (Datei weg, Cookie abgelaufen).
  // Während des stummen Freischalt-Tons meldet er nichts.
  class FilePlayer {
    constructor(audio, { onChange = () => {}, onTime = () => {}, onError = () => {} } = {}) {
      this.audio = audio;
      this.previewOnly = false;   // Dateien laufen im Einzelspiel immer ganz (SPEC 18.6)
      this.hasEnded = false;
      this.unlocked = false;
      this.silent = false;
      audio.preload = "auto";
      for (const type of ["play", "pause", "ended"]) {
        audio.addEventListener(type, () => {
          // Freischalt-Ton: meldet sich mit play, pause und ended ab (erst ended beendet ihn); Stopp: mit pause.
          if (this.silent) {
            if (type === (this.silent === "unlock" ? "ended" : "pause")) this.silent = false;
            return;
          }
          if (type === "ended") this.hasEnded = true;
          onChange(type);
        });
      }
      audio.addEventListener("timeupdate", () => { if (!this.silent) onTime(); });
      audio.addEventListener("error", () => { if (!this.silent && this.hasSource) onError(audio.error); });
    }

    get hasSource() {
      const src = this.audio.getAttribute("src");
      return !!src && src !== SILENCE;
    }

    get isPlaying() { return this.hasSource && !this.audio.paused && !this.audio.ended; }

    get currentPlaybackTime() { return this.audio.currentTime || 0; }

    get volume() { return this.audio.volume; }
    set volume(v) { this.audio.volume = v; }

    // Quelle setzen und vorladen; gespielt wird erst mit play().
    load(url) {
      this.silent = false;
      this.hasEnded = false;
      this.audio.src = url;
      this.audio.load();
    }

    // Wie MusicKit: Promise. Nach dem Ende beginnt play() laut HTML-Standard von vorn.
    play() {
      this.hasEnded = false;
      try {
        return Promise.resolve(this.audio.play());
      } catch (err) {
        return Promise.reject(err);
      }
    }

    pause() {
      this.audio.pause();
      return Promise.resolve();
    }

    seekToTime(seconds) {
      this.audio.currentTime = seconds;
      return Promise.resolve();
    }

    stop() {
      if (!this.audio.getAttribute("src")) return Promise.resolve();
      this.hasEnded = false;
      if (!this.audio.paused) this.silent = "stop";   // das pause dieses Stopps gehört zu keinem Song mehr
      this.audio.pause();
      this.audio.removeAttribute("src");
      this.audio.load();
      return Promise.resolve();
    }

    // Im ersten Tipp seit dem Laden aufrufen. Nur ohne geladenen Song: Ein Song liefe sonst kurz hörbar los, und der
    // Tipp auf Abspielen fände ihn schon laufend vor. Liefert true, wenn freigeschaltet wurde.
    unlock() {
      if (this.unlocked || this.hasSource) return false;
      this.unlocked = true;
      this.silent = "unlock";
      this.audio.src = SILENCE;
      this.play().catch(() => { this.silent = false; });
      return true;
    }
  }

  // Zusatzangaben beim Auflösen einer Datei-Karte (SPEC 18.7): Album und Veröffentlichungsjahr aus den Tags,
  // fehlende feldweise von Apple (attributes eines Katalog-Songs); Cover aus der Datei, sonst von Apple.
  // details: Antwort von …/details oder null; apple: attributes oder null.
  function revealExtras(details, apple) {
    const d = details || {};
    const a = apple || {};
    const appleYear = a.releaseDate ? Number(String(a.releaseDate).slice(0, 4)) || null : null;
    const appleCover = a.artwork && a.artwork.url ? a.artwork.url.replace("{w}", "600").replace("{h}", "600") : null;
    const album = d.album || a.albumName || null;
    return {
      album,
      year: d.releaseYear || appleYear,
      yearFrom: d.releaseYear ? "file" : appleYear ? "apple" : null,
      cover: d.cover || appleCover,
      coverAlt: album ? `Cover von ${album}` : "Cover",
    };
  }

  // Braucht es Apple noch für eine der Angaben?
  function needsApple(details) {
    const d = details || {};
    return !d.album || !d.releaseYear || !d.cover;
  }

  // Zeile unter Titel und Interpret, z. B. „Titanic (Soundtrack), 1997“ bzw. „…, Apple Music: 1997“ wie bei Apple-Karten.
  function metaLine(extras) {
    const year = extras.year ? (extras.yearFrom === "apple" ? `Apple Music: ${extras.year}` : String(extras.year)) : "";
    return [extras.album, year].filter(Boolean).join(", ");
  }

  // Hinweis auf den Musik-Code: Der Server hat Dateien und einen Code, dieses Gerät ist noch nicht freigeschaltet.
  // Welche Karten eine Datei haben, verrät der Server ohne Code nicht (nur die Zahl je Edition).
  function codeOffer(music, editions) {
    if (!music || !music.configured || music.unlocked) return null;
    const files = [...editions].reduce((sum, e) => sum + (e.fileCount || 0), 0);
    return files > 0 ? { files } : null;
  }

  // „Karten vorbereiten“ › Cover: Ergebnis von covers/extract in Worten.
  function coverResultText(r) {
    const parts = [`${r.extracted} übernommen`];
    if (r.existing) parts.push(`${r.existing} schon vorhanden`);
    if (r.noPicture) parts.push(`${r.noPicture} ohne Bild in der Datei`);
    if (r.failed) parts.push(`${r.failed} nicht lesbar`);
    return `Cover: ${parts.join(", ")}.`;
  }

  const api = { SILENCE, FilePlayer, audioUrl, detailsUrl, coversUrl, revealExtras, needsApple, metaLine, codeOffer, coverResultText };
  if (typeof module === "object" && module.exports) module.exports = api;
  else root.OzAudio = api;
})(this);
