"use strict";

/* Ohrenzeuge – Online-Raum (SPEC 17.3–17.6, Schritte 10b–10e), ohne DOM: Raumcode und Beitrittslink, Anzeigename,
   Einstellungen mit Auswahlwerten, Texte für Lobby und Spiel, der Plan, wann ein Gerät den gezogenen Song startet,
   Zeitleisten mit Lücken, Restzeit, Anzweifeln, Chips, Auflösung und Spielende. Entscheiden tut der Server (RoomManager, Game); hier steht
   nur, was die Oberfläche vorher prüfen oder anzeigen muss. Im Browser als window.OzRooms, in Node per require(). */

(function (root) {
  const ALPHABET = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";   // wie RoomCode.Alphabet: ohne I, O, 0, 1
  const CODE_LENGTH = 4;
  const MAX_NAME = 20;

  // Standards aus SPEC 17.6; Schlüssel wie RoomSettings im Backend (camelCase über SignalR).
  const DEFAULT_SETTINGS = Object.freeze({
    target: 10, turnSeconds: 90, challengeSeconds: 15, startChips: 2, maxChips: 5,
    buyCard: true, bonus: true, autoPlay: true, alwaysPreview: false, hostAudio: false, replay: true, onePerWork: false,
  });

  // Mehrere an einem Gerät (SPEC 20.2): Anzweifeln standardmäßig ohne Frist, nacheinander am Gerät dauert länger.
  const DEFAULT_LOCAL_SETTINGS = Object.freeze({ ...DEFAULT_SETTINGS, challengeSeconds: 0 });
  const MIN_PLAYERS = 2;
  const MAX_PLAYERS = 8;

  const range = (from, to, step = 1) => Array.from({ length: Math.floor((to - from) / step) + 1 }, (_, i) => from + i * step);

  // Auswahlwerte der Zahlen-Einstellungen (die Grenzen prüft der Server noch einmal).
  const SETTING_CHOICES = Object.freeze({
    target: range(5, 15),
    challengeSeconds: [0, ...range(10, 30, 5)],   // 0 = ohne Frist (User 15.10.2026)
    startChips: range(0, 5),
    maxChips: range(3, 10),
  });

  const SECONDS = new Set(["challengeSeconds"]);

  // Zugfrist: aus (0) oder frei in Sekunden, wie RoomSettings.MinTurnSeconds/MaxTurnSeconds.
  const TURN_SECONDS = Object.freeze({ min: 15, max: 600 });

  // Startsignal (SPEC 17.5): Liegt der gemeinsame Start länger als das zurück (Wiederbeitritt, Neuladen), startet das
  // Gerät nicht mehr von selbst, sondern zeigt „Mithören“. Kommt nach einem Start ohne Tipp so lange kein Ton, gilt
  // der Start als verweigert (iOS) und das Gerät zeigt ebenfalls „Mithören“. Auf dem iPhone dauert der Start 2–3 s.
  const LATE_MS = 10000;
  const AUTOPLAY_TIMEOUT_MS = 6000;
  const STOPPED = -1;   // lastSeq, nachdem „stop“ umgesetzt ist (Stapel leer)

  // Spielerfarben wie PlayerColors.All im Backend (User-Wunsch 2026-10-28): je Platz eine, in der Lobby wählbar.
  const PLAYER_COLORS = Object.freeze(["#F87171", "#60A5FA", "#FBBF24", "#34D399", "#C084FC", "#F472B6", "#22D3EE", "#FB923C"]);

  // Kosten in Chips wie GameRules im Backend (SPEC 17.6).
  const COSTS = Object.freeze({ challenge: 1, skipSong: 1, buyCard: 3, bonus: 1 });

  // Text einer Auswahl: Sekunden mit Einheit, 0 Sekunden = ohne Frist.
  const choiceLabel = (key, value) => (!SECONDS.has(key) ? String(value) : value === 0 ? "ohne Frist" : `${value} s`);

  const chipText = (n) => (n === 1 ? "1 Chip" : `${n} Chips`);

  // Zugfrist aus einer Eingabe: ganze Sekunden im erlaubten Bereich oder 0 (aus), sonst null (ungültig).
  function turnSecondsFrom(value) {
    if (value === "" || value == null || typeof value === "boolean") return null;
    const n = Number(value);
    if (!Number.isInteger(n)) return null;
    return n === 0 || (n >= TURN_SECONDS.min && n <= TURN_SECONDS.max) ? n : null;
  }

  // Raumcode aus Eingabe, Beitrittslink oder Pfad /r/{code}; Groß- und Kleinschreibung und Leerraum egal.
  // null, wenn es kein gültiger Code sein kann.
  function parseRoomCode(text) {
    if (typeof text !== "string") return null;
    let raw = text.trim();
    const link = raw.match(/(?:^|\/)r\/([^/?#]*)\/?(?:[?#].*)?$/i);
    if (link) raw = link[1];
    const code = raw.replace(/[\s-]/g, "").toUpperCase();
    if (code.length !== CODE_LENGTH || [...code].some((c) => !ALPHABET.includes(c))) return null;
    return code;
  }

  // Ist der Pfad ein Beitrittslink (auch ein kaputter)?
  const isRoomPath = (pathname) => /^\/r(\/|$)/.test(pathname || "");

  const roomLink = (origin, code) => `${String(origin).replace(/\/+$/, "")}/r/${code}`;

  // Wie RoomManager.NormalizeName: Leerraum gekürzt, 1–20 Zeichen (ein Emoji zählt als eins), keine Steuerzeichen.
  function normalizeName(name) {
    const trimmed = String(name == null ? "" : name).normalize("NFC").split(/\s+/).filter(Boolean).join(" ");
    if (!trimmed || /\p{Cc}/u.test(trimmed)) return null;
    return graphemeCount(trimmed) <= MAX_NAME ? trimmed : null;
  }

  function graphemeCount(text) {
    if (typeof Intl === "object" && Intl.Segmenter) return [...new Intl.Segmenter("de", { granularity: "grapheme" }).segment(text)].length;
    return [...text].length;
  }

  // Eingaben des Formulars (Texte aus <select> und Zahlenfeld, Häkchen) → Einstellungen; Unbekanntes fällt auf den
  // Standard zurück. turnLimit = false (Häkchen „Zugfrist“ aus) heißt keine Zugfrist, egal was im Zahlenfeld steht.
  function readSettings(values) {
    const result = { ...DEFAULT_SETTINGS };
    for (const key of Object.keys(SETTING_CHOICES)) {
      const n = Number(values && values[key]);
      if (SETTING_CHOICES[key].includes(n)) result[key] = n;
    }
    const turn = turnSecondsFrom(values && values.turnSeconds);
    if (values && values.turnLimit === false) result.turnSeconds = 0;
    else if (turn !== null) result.turnSeconds = turn;
    for (const key of ["buyCard", "bonus", "autoPlay", "alwaysPreview", "hostAudio", "replay", "onePerWork"]) {
      if (values && typeof values[key] === "boolean") result[key] = values[key];
    }
    return result;
  }

  // Namen für „Mehrere an diesem Gerät“: leere Felder zählen nicht, sonst wie normalizeName und eindeutig ohne
  // Groß/klein. Liefert { names } oder { error } mit Meldung.
  function readLocalNames(values) {
    const filled = (values || []).map((v) => String(v == null ? "" : v)).filter((v) => v.trim());
    const names = [];
    for (const value of filled) {
      const name = normalizeName(value);
      if (!name) return { error: `Bitte Namen mit 1 bis ${MAX_NAME} Zeichen eingeben.` };
      if (names.some((n) => n.toLowerCase() === name.toLowerCase())) return { error: `Den Namen „${name}“ gibt es zweimal.` };
      names.push(name);
    }
    if (names.length < MIN_PLAYERS) return { error: `Bitte mindestens ${MIN_PLAYERS} Namen eingeben.` };
    if (names.length > MAX_PLAYERS) return { error: `Höchstens ${MAX_PLAYERS} Spieler.` };
    return { names };
  }

  const isLocal = (room) => !!room && room.kind === "local";

  // Ansicht an einem Gerät (SPEC 20.2): Das Gerät zeigt alles so, als hielte es der Spieler am Zug, und darf, was
  // der Spielleiter darf. Nach Spielende spricht es niemanden an (me = null). Sonst unverändert.
  function localView(room, seatId) {
    if (!isLocal(room)) return { room, me: seatId };
    const game = room.game;
    const me = !game ? seatId : game.phase === "over" ? null : game.turn || seatId;
    return { room: me ? { ...room, hostId: me } : room, me };
  }

  // Anzweifeln an einem Gerät: eine Zeile je anderem Spieler in Spielreihenfolge nach dem Spieler am Zug.
  // status: "open" | "pass" | "challenge"; selected = gerade am Gerät (entscheidet als Nächstes).
  function localDeciders(room, selected) {
    const game = room && room.game;
    if (!game || game.phase !== "challenge") return [];
    const start = game.order.indexOf(game.turn);
    const others = game.order.slice(start + 1).concat(game.order.slice(0, Math.max(0, start)));
    const line = timelineOf(game, game.turn);
    return others.map((id) => {
      const own = (game.challenges || []).find((c) => c.playerId === id);
      const passed = (game.passed || []).includes(id);
      const chips = chipsOf(game, id);
      const status = own ? "challenge" : passed ? "pass" : chips < COSTS.challenge ? "none" : "open";
      const text = own ? `zweifelt an: ${gapLabel(line, own.gap)}` : passed ? "kein Zweifel"
        : status === "none" ? "keine Chips" : "";
      return { id, name: playerName(room, id), chips, status, text, selected: id === selected };
    });
  }

  // Wer am Gerät als Nächstes entscheidet: der gewählte, solange er offen ist, sonst der erste Offene; null = alle fertig.
  function nextDecider(room, current) {
    const rows = localDeciders(room, current);
    const chosen = rows.find((r) => r.id === current && r.status === "open");
    const first = rows.find((r) => r.status === "open");
    return (chosen || first || { id: null }).id;
  }

  // Was man für den Bonus-Chip kennen muss, steht je Edition (`bonusText` aus /api/editions, SPEC 17.11).
  const DEFAULT_BONUS_TEXT = "Titel und Interpret";

  // Text der Edition, deren Karte gerade dran ist (nach dem Auflösen die aufgelöste). findEdition(slug) liefert die
  // Edition aus /api/editions oder nichts; unbekannt → Standardtext.
  function bonusTextFor(room, findEdition) {
    const game = room && room.game;
    const slug = game && ((game.reveal && game.reveal.edition) || (game.draw && game.draw.edition));
    const edition = slug && findEdition ? findEdition(slug) : null;
    return (edition && edition.bonusText) || DEFAULT_BONUS_TEXT;
  }

  // Regelzeile der Lobby: ein Text für alle Editionen oder alle verschiedenen, je einmal.
  function bonusLine(texts) {
    const unique = [...new Set((texts || []).filter(Boolean))];
    if (unique.length <= 1) return `Bonus-Chip für ${unique[0] || DEFAULT_BONUS_TEXT}`;
    return `Bonus-Chip für ${unique.join(" bzw. ")} (je nach Edition)`;
  }

  // Kurzfassung der Regeln für die Lobby, eine Zeile je Punkt. bonusTexts: `bonusText` der Raum-Editionen.
  function settingsSummary(s, bonusTexts) {
    const lines = [
      `Ziel: ${s.target} Karten in der Zeitleiste`,
      s.turnSeconds ? `Zugfrist: ${s.turnSeconds} s` : "Keine Zugfrist",
      s.challengeSeconds ? `Anzweifeln: ${s.challengeSeconds} s` : "Anzweifeln ohne Frist",
      `Chips: ${s.startChips} zu Beginn, höchstens ${s.maxChips}`,
    ];
    if (s.buyCard) lines.push("Karte kaufen für 3 Chips");
    if (s.bonus) lines.push(bonusLine(bonusTexts));
    if (s.hostAudio) {
      lines.push("Ton nur beim Spielleiter, alle sitzen zusammen");
      lines.push(s.autoPlay ? "Song startet von selbst, wenn das Gerät des Spielleiters das kann" : "Der Spieler am Zug oder der Spielleiter startet jeden Song");
    } else {
      lines.push(s.autoPlay ? "Song startet von selbst, wenn das Gerät des Spielers am Zug das kann" : "Der Spieler am Zug startet jeden Song");
    }
    if (s.alwaysPreview) lines.push("Nur 30-Sekunden-Vorschau");
    if (s.replay === false) lines.push("Jeder Song läuft vor dem Auflösen nur einmal");
    if (s.onePerWork) lines.push("Je Film, Serie oder Spiel nur ein Song");
    return lines;
  }

  // Zeile unter der Spielerliste.
  function lobbyStatus(room) {
    const n = room.players.length;
    const seats = `${n} von ${room.maxPlayers} Plätzen belegt.`;
    const missing = room.minPlayers - n;
    if (missing > 0) return `${seats} Es fehlt noch ${missing === 1 ? "mindestens ein Spieler" : `mindestens ${missing} Spieler`}.`;
    const away = room.players.filter((p) => !p.connected).length;
    return away ? `${seats} ${away === 1 ? "Ein Spieler ist" : `${away} Spieler sind`} gerade getrennt.` : seats;
  }

  // „812 von 1.028 Karten spielbar“ beim Eröffnen (SPEC 17.6).
  // files: Dieses Gerät hat den Musik-Code; dann zählt playableCount die Dateien mit, und ihre Zahl steht dabei.
  function playableLine(edition, files = false) {
    const fmt = (n) => n.toLocaleString("de-DE");
    const line = `${fmt(edition.playableCount || 0)} von ${fmt(edition.cardCount)} Karten spielbar`;
    return files && edition.fileCount ? `${line} (${fmt(edition.fileCount)} als Datei)` : line;
  }

  // Lobby: Spielt der Raum eigene Musikdateien (SPEC 18.1)? Nur erwähnt, wenn eine seiner Editionen Dateien hat.
  // editions: die Editionen des Raums (mit fileCount aus /api/editions).
  function filesLine(room, editions) {
    if (room.files) return "Mit eigenen Musikdateien";
    return editions.some((e) => e && e.fileCount > 0) ? "Nur Apple Music – Musik-Code fehlt" : null;
  }

  // Zufallsstück einer Datei-Karte (draw.clip, SPEC 18.6): Anfang in ms (0 = ganzer Song) und ob es vorbei ist.
  function clipStartMs(draw) {
    return draw && draw.clip ? draw.clip.startMs : 0;
  }

  function clipEnded(draw, positionMs) {
    return !!(draw && draw.clip) && positionMs >= draw.clip.endMs;
  }

  // Warum das Gerät nicht (mehr) im Raum ist.
  function goneText(reason, code) {
    switch (reason) {
      case "kicked": return `Der Spielleiter hat dich aus dem Raum ${code} entfernt.`;
      case "elsewhere": return `Du bist dem Raum ${code} in einem anderen Fenster beigetreten. Hier bist du nicht mehr dabei.`;
      case "idle": return `Der Raum ${code} wurde nach 30 Minuten ohne Aktivität beendet.`;
      case "lifetime": return `Der Raum ${code} wurde nach 6 Stunden beendet.`;
      case "unknown-room": return `Den Raum ${code} gibt es nicht mehr.`;
      case "unknown-seat": return `Dein Platz im Raum ${code} ist nicht mehr frei. Du kannst neu beitreten.`;
      default: return `Der Raum ${code} ist beendet.`;
    }
  }

  // Abstand Serveruhr − Geräteuhr aus serverTime eines Stands; die Laufzeit der Nachricht fällt dabei unter den Tisch.
  // Nur ein Notbehelf bis zum ersten Abgleich: Ein beschäftigtes Gerät (Autoplay, MusicKit lädt) liest den Stand
  // Sekunden zu spät, und seine Restzeit läuft dann um genau so viel daneben.
  const clockOffset = (serverTime, receivedAt) => (Number.isFinite(serverTime) ? serverTime - receivedAt : 0);

  // Uhrabgleich wie bei NTP (Hub ServerTime): Der Server las seine Uhr irgendwann zwischen Senden und Empfang, im
  // Mittel in der Mitte. Je kürzer der Umlauf (rtt), desto genauer.
  const CLOCK_SAMPLES = 8;        // so viele Abgleiche merken, der mit dem kürzesten Umlauf gilt
  const CLOCK_SYNC_MS = 20_000;   // Abstand der Abgleiche im Raum
  const clockSample = (sentAt, serverTime, receivedAt) =>
    ({ offset: serverTime - (sentAt + receivedAt) / 2, rtt: Math.max(0, receivedAt - sentAt) });

  // Neue Messung dazu, älteste raus (eine verstellte Geräteuhr fällt so nach einigen Abgleichen heraus).
  const addClockSample = (samples, sample) => [...samples, sample].slice(-CLOCK_SAMPLES);

  // Bester Abstand aus den Messungen, null ohne Messung.
  function bestOffset(samples) {
    if (!samples || !samples.length) return null;
    return samples.reduce((best, s) => (s.rtt < best.rtt ? s : best)).offset;
  }

  // Was das Gerät mit dem gezogenen Song tun soll.
  //  "keep":  dieselbe Ziehung wie bisher (Stand hat sich nur sonst geändert)
  //  "stop":  keine Karte (Stapel leer); danach lastSeq = STOPPED, damit es bei „keep“ bleibt
  //  "queue": neue Karte vorbereiten; auto = beim Startsignal selbst losspielen (nach delay ms), sonst Knopf „Mithören“.
  //           late = der Start ist schon länger vorbei (deshalb Knopf statt Selbststart).
  function playPlan({ lastSeq, draw, autoPlay, offset = 0, now }) {
    if (!draw) return { action: lastSeq === STOPPED ? "keep" : "stop" };
    if (draw.seq === lastSeq) return { action: "keep" };
    const delay = draw.startsAt - offset - now;
    if (-delay > LATE_MS) return { action: "queue", auto: false, late: true, delay: 0 };
    return { action: "queue", auto: !!autoPlay, late: false, delay: Math.max(0, delay) };
  }

  // Gemeinsame Wiedergabe (User-Entscheidung 16.10.2026): Der Server führt game.playback; nur der Spieler am Zug
  // startet und pausiert, alle anderen Geräte folgen und springen nur beim Start an die gemeinsame Stelle.
  const playbackKey = (pb) => (!pb ? "" : pb.playing ? `play:${pb.startsAt}` : `pause:${pb.position}`);

  // Stelle des Songs in ms auf diesem Gerät; negativ = das Startsignal liegt noch in der Zukunft.
  function playbackPosition(pb, offset, now) {
    if (!pb) return 0;
    return pb.playing ? now + offset - pb.startsAt : pb.position;
  }

  // Startet dieses Gerät Ton ohne Tipp? Jedes Gerät erst, nachdem seit dem Laden einmal auf die Seite getippt wurde
  // (unlocked; iOS verlangt das, Desktop-Browser erlauben Ton ab dem ersten Klick), und nur bis zur ersten
  // Verweigerung seit dem Laden (refusedNow). Beides gilt bis zum Neuladen (User-Entscheidung 16.10.2026: eine Regel
  // für alle, nichts Gemerktes, das den Autostart dauerhaft abschaltet).
  function canAutoplay({ unlocked = false, refusedNow = false } = {}) {
    return unlocked && !refusedNow;
  }

  // Knopf „Mithören“ für Mitspieler (nicht am Zug), deren Gerät erst nach einem Tipp Ton startet: das iPhone nach dem
  // Neuladen ohne Tipp (unlockHelps, User-Befund 16.10.2026). Läuft der Song, steigen sie damit ein; steht er,
  // schaltet der Tipp den Ton frei, damit sie beim Start mitkommen. Liefert den Hinweis oder "" (kein Knopf).
  function listenOffer(room, me, { unlockHelps = false } = {}) {
    const game = room && room.game;
    const pb = game && game.playback;
    if (!pb || !unlockHelps || game.phase === "over" || !game.draw || game.turn === me || !soundHere(room, me) || replayBlocked(room)) return "";
    if (pb.playing) return "Der Song läuft. Tippe auf „Mithören“, dann hörst du mit.";
    return `${playbackText(room, me)} Tippe vorher auf „Mithören“, sonst bleibt es bei dir still.`;
  }

  // Ton nur beim Spielleiter (SPEC 20.1): Nur sein Gerät spielt; die anderen zeigen nur den Stand.
  const hostAudio = (room) => !!(room && room.settings && room.settings.hostAudio);
  // Ton aus einem Gerät: bei Ton nur beim Spielleiter und an einem Gerät (SPEC 20); es gehört dem Spielleiter.
  const soundAtHost = (room) => hostAudio(room) || isLocal(room);
  const soundHere = (room, me) => !soundAtHost(room) || room.hostId === me;

  // Play/Pause im Raum: nur der Spieler am Zug, solange es eine Karte gibt. Auch der Spielleiter nicht, außer bei Ton
  // nur beim Spielleiter (dort steuern beide, SPEC 20.1). Ist der Song zu Ende und Noch-einmal-hören aus, gar nicht.
  function playControl(room, me) {
    const game = room.game;
    return !!(game && game.phase !== "over" && game.draw && game.playback && !replayBlocked(room)
      && (game.turn === me || (hostAudio(room) && room.hostId === me)));
  }

  // Raumregel „Song nach dem Ende noch einmal hören“ (Standard an, User-Wunsch 28.10.2026). Nach dem Auflösen gilt sie
  // nicht mehr, dann ist das Geheimnis gelüftet.
  const canReplay = (room) => !(room.settings && room.settings.replay === false) || (!!room.game && room.game.phase === "reveal");

  // Song ist zu Ende (game.playback.ended) und darf nicht noch einmal laufen.
  const replayBlocked = (room) => !!(room.game && room.game.playback && room.game.playback.ended) && !canReplay(room);

  // Knopf „Von vorn“: wer Play/Pause hat, solange noch einmal hören erlaubt ist.
  const restartControl = (room, me) => playControl(room, me) && canReplay(room);

  // Meldet dieses Gerät das Ende des Songs (Hub SongEnded)? Das Gerät, dessen Ton für den Spieler am Zug zählt: bei Ton
  // nur beim Spielleiter seins, sonst das des Spielers am Zug (an einem Gerät also das Gerät selbst, localView).
  function reportsEnd(room, me) {
    const game = room && room.game;
    if (!game || !game.draw) return false;
    return hostAudio(room) ? room.hostId === me : game.turn === me;
  }

  // Zusatz zu „Zu Ende.“ auf dem Gerät, dessen Song gerade ausgelaufen ist.
  function endedHint(room, me) {
    if (!canReplay(room)) return room.game && room.game.turn === me ? "Noch einmal hören ist in diesem Raum aus." : "";
    return playControl(room, me) ? "Tippe auf Play, dann hören alle ihn noch einmal." : "";
  }

  // Zeile, solange der Song für alle steht.
  function playbackText(room, me) {
    const game = room.game;
    const pb = game && game.playback;
    if (!pb) return "";
    const name = playerName(room, game.turn);
    if (hostAudio(room)) return hostAudioText(room, me, pb, name);
    if (pb.playing) return "";
    const mine = game.turn === me;
    if (pb.ended) return endedText(room, mine);
    if (pb.position > 0) return mine ? "Pausiert. Tippe auf Play, dann geht es für alle weiter." : `${name} hat pausiert.`;
    return mine ? "Tippe auf Play, dann hören alle den Song." : `${name} startet gleich den Song.`;
  }

  // Wie playbackText bei Ton nur beim Spielleiter: Geräte ohne Ton sehen auch, dass er läuft.
  function hostAudioText(room, me, pb, turnName) {
    const here = room.hostId === me;
    const at = here ? "" : ` bei ${playerName(room, room.hostId)}`;
    if (pb.playing) return here ? "" : `Der Song läuft${at}.`;
    const control = playControl(room, me);
    if (pb.ended) return endedText(room, control);
    if (pb.position > 0) return control ? `Pausiert. Tippe auf Play, dann geht es${at} weiter.` : "Der Song ist pausiert.";
    if (!control) return `${turnName} startet gleich den Song.`;
    if (!here) return `Tippe auf Play, dann startet der Song${at}.`;
    return room.game.turn === me ? "Tippe auf Play, dann hören alle den Song." : `Tippe auf Play oder warte, bis ${turnName} startet.`;
  }

  // Song zu Ende: control = dieses Gerät darf ihn noch einmal starten.
  function endedText(room, control) {
    if (!canReplay(room)) return "Der Song ist zu Ende. Noch einmal hören ist in diesem Raum aus.";
    return control ? "Der Song ist zu Ende. Tippe auf Play, dann hören alle ihn noch einmal." : "Der Song ist zu Ende.";
  }

  const playerName = (room, id) => (room.players.find((p) => p.id === id) || { name: "Ein Spieler" }).name;

  // Zeile über dem Ticket im Spiel.
  function turnText(room, me) {
    const game = room.game;
    if (!game || !game.turn) return "";
    if (game.phase === "over") return "Spiel vorbei.";
    if (isLocal(room)) return `${playerName(room, game.turn)} ist dran.`;   // Gerät weitergeben (SPEC 20.2)
    return game.turn === me ? "Du bist am Zug." : `${playerName(room, game.turn)} ist am Zug.`;
  }

  const timelineOf = (game, id) => ((game.timelines || []).find((t) => t.playerId === id) || { cards: [] }).cards;

  // Wer nach dem Spieler am Zug drankommt (wie Game.NextPlayer).
  function nextPlayer(game) {
    const i = game.order.indexOf(game.turn);
    return i < 0 || !game.order.length ? null : game.order[(i + 1) % game.order.length];
  }

  // Knopf „Spiel starten“: nur der Spielleiter in der Lobby sieht ihn; startbar ab minPlayers.
  function startState(room, me) {
    if (room.state !== "lobby") return { show: false, ok: false };
    if (room.hostId !== me) return { show: false, ok: false, hint: "Der Spielleiter startet das Spiel." };
    const missing = room.minPlayers - room.players.length;
    return missing > 0
      ? { show: true, ok: false, hint: `Zum Starten braucht es mindestens ${room.minPlayers} Spieler.` }
      : { show: true, ok: true, hint: "" };
  }

  // Spieler in der Reihenfolge des Spiels (in der Lobby in Beitrittsreihenfolge) mit Zeitleiste und „am Zug“.
  // Nach Spielende nach Kartenzahl, Sieger zuerst (Ende-Anzeige mit allen Zeitleisten).
  function seatingOrder(room) {
    const game = room.game;
    if (!game) return room.players.map((player) => ({ player, timeline: null, isTurn: false, isWinner: false }));
    const byId = new Map(room.players.map((p) => [p.id, p]));
    const over = game.phase === "over";
    const winners = new Set(over && game.result ? game.result.winners : []);
    const seats = game.order.filter((id) => byId.has(id)).map((id) => ({
      player: byId.get(id), timeline: timelineOf(game, id), isTurn: !over && id === game.turn, isWinner: winners.has(id),
    }));
    if (over) seats.sort((a, b) => (b.isWinner - a.isWinner) || (b.timeline.length - a.timeline.length));
    return seats;
  }

  // Lücke in einer Zeitleiste (aufsteigend nach Jahr): 0 = vor der ersten Karte, Anzahl = nach der letzten.
  function gapLabel(cards, gap) {
    if (!cards.length) return "in die Zeitleiste";
    if (gap <= 0) return `vor ${cards[0].year}`;
    if (gap >= cards.length) return `nach ${cards[cards.length - 1].year}`;
    return `zwischen ${cards[gap - 1].year} und ${cards[gap].year}`;
  }

  // Karten und (zum Legen) Lücken im Wechsel: Lücke 0, Karte 0, Lücke 1, …, Lücke n.
  // fresh = { edition, number } markiert die gerade richtig gelegte Karte. marks = Markierungen aus lineMarks (wo der
  // Spieler am Zug überlegt bzw. gelegt hat, wo angezweifelt wird), nur ohne Lücken-Knöpfe; deren kind steht in type.
  function timelineSlots(cards, { gaps = false, fresh = null, marks = [] } = {}) {
    const slots = [];
    const gap = (i) => slots.push({ kind: "gap", gap: i, label: gapLabel(cards, i) });
    const mark = (i) => {
      if (!gaps) marks.filter((m) => m.gap === i).forEach((m) => slots.push({ ...m, kind: "mark", type: m.kind, label: gapLabel(cards, i) }));
    };
    cards.forEach((card, i) => {
      if (gaps) gap(i);
      mark(i);
      const isFresh = !!fresh && fresh.edition === card.edition && fresh.number === card.number;
      slots.push({ kind: "card", card, fresh: isFresh });
    });
    if (gaps) gap(cards.length);
    mark(cards.length);
    return slots;
  }

  // Lücke, an der der Spieler am Zug überlegt; null für ihn selbst (er sieht seine Knöpfe) und außerhalb der Legephase.
  function pendingGap(room, me) {
    const game = room.game;
    return game && game.phase === "guess" && game.turn !== me && Number.isInteger(game.selection) ? game.selection : null;
  }

  // Farbe eines Spielers (null = unbekannt, die Oberfläche nimmt dann die Akzentfarbe).
  const playerColor = (room, id) => (room.players.find((p) => p.id === id) || {}).color || null;

  // Markierungen in der Zeitleiste des Spielers playerId (Spielerliste), jeweils in der Farbe dessen, der sie gesetzt
  // hat (User-Wunsch 2026-10-28): beim Überlegen die gewählte Lücke (für die Zuschauer), nach dem Legen bis zum
  // Auflösen seine Lücke und die Lücken der Anzweifler. kind: "pending" | "placed" | "challenge".
  function lineMarks(room, playerId, me) {
    const game = room.game;
    if (!game || game.turn !== playerId) return [];
    const local = isLocal(room);
    const mark = (gap, by, kind, own, other) =>
      ({ gap, by, kind, color: playerColor(room, by), text: !local && by === me ? own : `${playerName(room, by)} ${other}` });
    if (game.phase === "guess") {
      const gap = pendingGap(room, me);
      return gap === null ? [] : [mark(gap, playerId, "pending", "Du überlegst hier", "überlegt hier")];
    }
    if (!["bonus", "challenge", "announce"].includes(game.phase) || !Number.isInteger(game.placedGap)) return [];
    return [
      mark(game.placedGap, playerId, "placed", "Du hast hier gelegt", "hat hier gelegt"),
      ...(game.challenges || []).map((c) => mark(c.gap, c.playerId, "challenge", "Du zweifelst hier an", "zweifelt hier an")),
    ];
  }

  // Farbwahl in der Lobby (nicht an einem Gerät): alle Farben, meine markiert, die der anderen vergeben.
  function colorChoices(room, me) {
    if (!room || room.state !== "lobby" || isLocal(room)) return [];
    const mine = room.players.find((p) => p.id === me);
    if (!mine) return [];
    return PLAYER_COLORS.map((color) => ({
      color, mine: mine.color === color, taken: room.players.some((p) => p.id !== me && p.color === color),
    }));
  }

  // Leuchte „Ansage“ auf dem Ticket (User-Wunsch 2026-10-28): leuchtet in der Editionsfarbe, sobald der Spieler am Zug
  // auf die Bonus-Frage „Ja“ gesagt hat (bis zum Ende des Zugs, auch bestätigt); vorher, bei „Nein“ oder abgelehntem
  // Bonus ausgegraut. Nur mit Bonus-Regel und gezogener Karte.
  function announceLamp(room) {
    const game = room && room.game;
    const s = (room && room.settings) || DEFAULT_SETTINGS;
    if (!game || !s.bonus || !game.draw || game.phase === "over") return { show: false, on: false, label: "" };
    const on = game.bonus === "claimed" || game.bonus === "confirmed";
    const name = playerName(room, game.reveal ? game.reveal.playerId : game.turn);
    return { show: true, on, label: on ? `${name} will ansagen` : `${name} hat keine Ansage angemeldet` };
  }

  // Zeile für die Zuschauer: Wo überlegt der Spieler am Zug gerade?
  function thinkingText(room, me) {
    const game = room.game;
    if (!game || game.phase !== "guess" || !game.draw || game.turn === me) return "";
    const name = playerName(room, game.turn);
    const gap = pendingGap(room, me);
    return gap === null ? `${name} überlegt noch.` : `${name} überlegt: ${gapLabel(timelineOf(game, game.turn), gap)}.`;
  }

  // Darf ich jetzt legen? Nur der Spieler am Zug, nur vor dem Auflösen, nur mit Karte.
  const canPlace = (room, me) => !!(room.game && room.game.phase === "guess" && room.game.turn === me && room.game.draw);

  // Restzeit einer Frist in ganzen Sekunden (aufgerundet), null ohne Frist. offset wie bei playPlan.
  function remainingSeconds(deadline, offset, now) {
    if (!Number.isFinite(deadline)) return null;
    return Math.max(0, Math.ceil((deadline - offset - now) / 1000));
  }

  // Ab hier wird die Restzeit auffälliger: „soon“ in den letzten 10 s, „urgent“ in den letzten 5 s, „over“ bei 0.
  const DEADLINE_SOON = 10;
  const DEADLINE_URGENT = 5;
  const deadlineLevel = (seconds) =>
    (seconds <= 0 ? "over" : seconds <= DEADLINE_URGENT ? "urgent" : seconds <= DEADLINE_SOON ? "soon" : "");

  // Anzeige der Frist (für alle gleich, weil die Frist auf dem Server läuft und mit dem Ton beim Spieler am Zug
  // startet). Beim Legen die Restzeit oder vorher ein Hinweis; beim Anzweifeln die Restzeit, falls der Raum eine
  // Frist hat. time = große Ziffern („0:12“, null vor dem Start), label = Zeile darunter, fraction = Anteil der
  // Frist für den Balken, level siehe deadlineLevel, act = ich muss vor Ablauf entscheiden (dann am lautesten).
  function deadlineState(room, me, offset, now) {
    const game = room.game;
    const settings = room.settings || {};
    let total, act, label, mine;
    if (game && game.phase === "challenge" && Number.isFinite(game.deadline)) {
      mine = game.turn !== me;
      total = settings.challengeSeconds;
      act = mine && game.order.includes(me) && !decided(game, me);
      label = !mine ? "Die anderen zweifeln an" : act ? "zum Anzweifeln" : "bis zur Auflösung";
    } else {
      if (!game || game.phase !== "guess" || !game.draw || !(settings.turnSeconds > 0)) return null;
      mine = game.turn === me;
      if (!Number.isFinite(game.deadline)) {
        const text = mine ? "Die Zugfrist startet, sobald der Song läuft." : `Die Zugfrist startet, sobald der Song bei ${playerName(room, game.turn)} läuft.`;
        return { seconds: null, text, time: null, label: text, fraction: null, level: "", act: false };
      }
      total = settings.turnSeconds;
      act = mine;
      label = mine ? "zum Legen" : `für ${playerName(room, game.turn)}`;
    }
    const seconds = remainingSeconds(game.deadline, offset, now);
    const left = Math.max(0, game.deadline - offset - now);
    return {
      seconds,
      text: remainingText(seconds, mine, game.phase === "challenge" ? "zum Anzweifeln" : "zum Legen"),
      time: clockText(seconds),
      label: seconds <= 0 ? "Die Zeit ist um." : label,
      fraction: total > 0 ? Math.min(1, left / (total * 1000)) : null,
      level: deadlineLevel(seconds),
      act,
    };
  }

  // Ton beim Spieler am Zug melden (SongHeard)? Nur für die laufende Ziehung, solange die Frist noch nicht läuft.
  function shouldReportHeard(room, me, seq) {
    const game = room && room.game;
    const mine = hostAudio(room) ? room.hostId === me : !!game && game.turn === me;   // SPEC 20.1: der Ton beim Spielleiter zählt
    return !!(game && game.phase === "guess" && mine && game.draw && game.draw.seq === seq && !Number.isFinite(game.deadline));
  }

  // mine: mit Zweck („zum Legen“), sonst nur die Zeit.
  function remainingText(seconds, mine, what = "zum Legen") {
    if (seconds == null) return "";
    if (seconds <= 0) return "Die Zeit ist um.";
    const time = clockText(seconds);
    return mine ? `Noch ${time} ${what}.` : `Noch ${time}.`;
  }

  const clockText = (seconds) => `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, "0")}`;

  const chipsOf = (game, id) => ((game.timelines || []).find((t) => t.playerId === id) || { chips: 0 }).chips || 0;

  // Muss der Spieler beim Anzweifeln nicht (mehr) entscheiden? Angezweifelt, „Kein Zweifel“ getippt oder ohne Chip
  // (User-Entscheidung 2026-10-23: wer keinen Chip hat, muss nicht „Kein Zweifel“ tippen; wie Game.AllDecided).
  const decided = (game, id) => (game.passed || []).includes(id) || (game.challenges || []).some((c) => c.playerId === id)
    || chipsOf(game, id) < COSTS.challenge;

  // Darf ich gerade anzweifeln? Nicht meine Karte, noch nicht entschieden, mindestens ein Chip.
  function canChallenge(room, me) {
    const game = room.game;
    return !!(game && game.phase === "challenge" && game.turn !== me && game.order.includes(me)
      && !decided(game, me) && chipsOf(game, me) >= COSTS.challenge);
  }

  // Zeitleiste des Spielers am Zug beim Anzweifeln: Karten und alle Lücken. Jede Lücke ist
  //  "placed" (dort hat er gelegt), "taken" (by = Anzweifler) oder "free" (selectable, wenn ich anzweifeln darf).
  // picked = Lücke, die ich gerade ausgewählt, aber noch nicht abgeschickt habe.
  function challengeSlots(room, me, picked = null) {
    const game = room.game;
    if (!game || game.phase !== "challenge") return [];
    const cards = timelineOf(game, game.turn);
    const taken = new Map((game.challenges || []).map((c) => [c.gap, c.playerId]));
    const can = canChallenge(room, me);
    const slots = [];
    for (let gap = 0; gap <= cards.length; gap++) {
      const state = gap === game.placedGap ? "placed" : taken.has(gap) ? "taken" : "free";
      const by = state === "placed" ? game.turn : taken.get(gap) || null;
      slots.push({
        kind: "gap", gap, label: gapLabel(cards, gap), state, by, byName: by ? playerName(room, by) : "", color: by ? playerColor(room, by) : null,
        selectable: can && state === "free", picked: can && state === "free" && picked === gap,
      });
      if (gap < cards.length) slots.push({ kind: "card", card: cards[gap], fresh: false });
    }
    return slots;
  }

  // Schritt „Anzweifeln“ (SPEC 17.4, 10e): Text für mich, wer noch überlegt, was ich tun kann.
  function challengeState(room, me) {
    const game = room.game;
    if (!game || game.phase !== "challenge") return { show: false };
    const mine = game.turn === me;
    const name = playerName(room, game.turn);
    const line = timelineOf(game, game.turn);
    const where = gapLabel(line, game.placedGap);
    const own = (game.challenges || []).find((c) => c.playerId === me);
    let text;
    if (mine) text = `Du hast gelegt: ${where}. Jetzt dürfen die anderen anzweifeln.`;
    else if (own) text = `${name} hat gelegt: ${where}. Du zweifelst an: ${gapLabel(line, own.gap)}.`;
    else if (!game.order.includes(me)) text = `${name} hat gelegt: ${where}.`;
    else if ((game.passed || []).includes(me)) text = `${name} hat gelegt: ${where}. Du zweifelst nicht.`;
    else if (chipsOf(game, me) < COSTS.challenge) text = `${name} hat gelegt: ${where}. Du hast keine Chips zum Anzweifeln.`;
    else text = `${name} hat gelegt: ${where}. Zweifelst du? Wähle eine andere Lücke (${chipText(COSTS.challenge)}).`;
    const open = game.order.filter((id) => id !== game.turn && !decided(game, id));
    return {
      show: true, mine, text,
      can: canChallenge(room, me),
      canPass: !mine && game.order.includes(me) && !decided(game, me),
      resolve: room.hostId === me,
      waiting: open.length ? `Noch unentschieden: ${names(room, open)}.` : "",
    };
  }

  // „−“/„+“ neben den Chips eines Spielers (User-Wunsch 2026-10-23): Die Spielleitung gibt oder nimmt jederzeit bis
  // zum Spielende Chips, etwa nach einer Fehlbedienung oder für eigene Sonderregeln; 0 bis Höchstmaß wie Game.AdjustChips.
  function chipAdjust(room, me, playerId) {
    const game = room && room.game;
    const none = { show: false, minus: false, plus: false };
    if (!game || game.phase === "over" || room.hostId !== me || !game.order.includes(playerId)) return none;
    const chips = chipsOf(game, playerId);
    const max = (room.settings || DEFAULT_SETTINGS).maxChips;
    return { show: true, minus: chips > 0, plus: chips < max };
  }

  // Chip-Knöpfe des Spielers am Zug, nur vor dem Legen: Song überspringen und Karte kaufen. Den Bonus fragt das Spiel
  // nach dem Legen ab (bonusAsk).
  function chipActions(room, me) {
    const game = room.game;
    const s = room.settings || DEFAULT_SETTINGS;
    const none = { show: false, chips: 0, text: "", skip: { show: false, ok: false }, buy: { show: false, ok: false } };
    if (!game || game.turn !== me || !game.draw || game.phase !== "guess") return none;
    const chips = chipsOf(game, me);
    return {
      show: true, chips,
      text: `Du hast ${chipText(chips)}.`,
      skip: { show: true, ok: chips >= COSTS.skipSong },
      buy: { show: !!s.buyCard, ok: !!s.buyCard && chips >= COSTS.buyCard },
    };
  }

  // Bonus-Frage (Schritt bonus, User-Entscheidung 2026-10-20, ersetzt den Knopf „Ich kenne …“): Nach dem Legen bzw.
  // Kaufen fragt das Spiel den Spieler am Zug, ob er Titel und Interpret (bzw. den bonusText der Edition) kennt. Ja
  // heißt: nach dem Anzweifeln ansagen. Ohne Frist; die Spielleitung kann ohne Bonus weitermachen.
  function bonusAsk(room, me, what = DEFAULT_BONUS_TEXT) {
    const game = room.game;
    const none = { show: false, text: "", hint: "", answer: false, skip: false };
    if (!game || game.phase !== "bonus") return none;
    if (game.turn === me) {
      return { show: true, text: `Kennst du ${what}?`,
        hint: "Bei Ja sagst du es nach dem Anzweifeln laut an. Stimmt es, gibt es einen Chip.", answer: true, skip: false };
    }
    const host = room.hostId === me;
    return { show: true, text: `Kennt ${playerName(room, game.turn)} ${what}?`,
      hint: host ? "Gleich geht es mit dem Anzweifeln weiter. Kommt keine Antwort, mach ohne Bonus weiter."
        : "Gleich geht es mit dem Anzweifeln weiter.",
      answer: false, skip: host };
  }

  // Ansage (Schritt announce, User-Entscheidung 16.10.2026): nur nach „Ja“ auf die Bonus-Frage (Titel und Interpret
  // bzw. bonusText der Edition), nach dem Anzweifeln, direkt vor dem Auflösen. Ohne Frist; weiter geht es, wenn
  // der Spieler am Zug oder der Spielleiter tippt.
  function announceState(room, me, what = DEFAULT_BONUS_TEXT) {
    const game = room.game;
    if (!game || game.phase !== "announce") return { show: false, text: "", hint: "", canEnd: false, button: "" };
    if (game.turn === me) {
      return { show: true, text: `Sag jetzt ${what} laut an.`,
        hint: "Lass dir Zeit. Tippe „Ansage fertig“, dann wird aufgelöst.", canEnd: true, button: "Ansage fertig" };
    }
    const host = room.hostId === me;
    return { show: true, text: `${playerName(room, game.turn)} sagt jetzt ${what} an.`,
      hint: host ? "Danach wird aufgelöst. Du kannst die Ansage auch beenden." : "Danach wird aufgelöst.",
      canEnd: host, button: "Ansage beenden" };
  }

  // Bonus (what = bonusText der Edition): Hinweis für alle, für den Spielleiter nach dem Auflösen die Bestätigung.
  function bonusState(room, me, what = DEFAULT_BONUS_TEXT) {
    const game = room.game;
    if (!game || !game.bonus) return { text: "", confirm: false };
    const player = game.reveal ? game.reveal.playerId : game.turn;
    const mine = player === me;
    const name = playerName(room, player);
    const host = room.hostId === me;
    switch (game.bonus) {
      case "claimed":
        if (game.phase === "announce") return { text: "", confirm: false };   // steht groß in announceState
        if (game.phase !== "reveal") {
          return { text: mine ? `Du sagst ${what} nach dem Anzweifeln an.` : `${name} sagt nach dem Anzweifeln ${what} an.`, confirm: false };
        }
        if (isLocal(room)) return { text: `Hat ${name} ${what} richtig angesagt? Entscheidet gemeinsam.`, confirm: true };
        if (host) return { text: mine ? `Hast du ${what} richtig angesagt? Bestätige selbst.` : `Hat ${name} ${what} richtig angesagt?`, confirm: true };
        return { text: mine ? "Der Spielleiter bestätigt gleich deinen Bonus." : `Der Spielleiter bestätigt gleich den Bonus von ${name}.`, confirm: false };
      case "confirmed":
        return { text: mine ? "Bonus bestätigt: +1 Chip (nicht über das Höchstmaß)." : `Bonus für ${name} bestätigt.`, confirm: false };
      case "rejected":
        return { text: mine ? "Bonus abgelehnt." : `Bonus für ${name} abgelehnt.`, confirm: false };
      default:
        return { text: "", confirm: false };
    }
  }

  // Ergebnis der Auflösung in einem Satz.
  function revealText(room, me) {
    const reveal = room.game && room.game.reveal;
    if (!reveal) return "";
    const mine = reveal.playerId === me;
    const name = playerName(room, reveal.playerId);
    const challenged = (reveal.challenges || []).length > 0;
    const taker = reveal.takenBy;
    switch (reveal.outcome) {
      case "correct": {
        const lead = mine ? "Richtig! Die Karte bleibt in deiner Zeitleiste." : `Richtig! ${name} behält die Karte.`;
        return challenged ? `${lead} Anzweifeln ging daneben.` : lead;
      }
      case "wrong":
        if (taker === me) return `${name} lag falsch, du hast richtig angezweifelt. Die Karte gehört dir!`;
        if (taker) return `${mine ? "Leider falsch." : "Falsch gelegt."} ${playerName(room, taker)} hat richtig angezweifelt und bekommt die Karte.`;
        return mine ? "Leider falsch. Die Karte ist weg." : `Falsch gelegt. Die Karte von ${name} ist weg.`;
      case "bought": return mine ? "Gekauft! Die Karte liegt an der richtigen Stelle." : `${name} hat die Karte für ${chipText(COSTS.buyCard)} gekauft.`;
      case "timeout": return mine ? "Die Zeit ist um. Die Karte ist weg." : `${name} hat nicht rechtzeitig gelegt. Die Karte ist weg.`;
      default: return "";
    }
  }

  // Knopf „Nächster Zug“ nach dem Auflösen: für den, der gerade gelegt hat, und den Spielleiter, sonst ein Hinweis.
  function nextState(room, me) {
    const game = room.game;
    if (!game || game.phase !== "reveal" || !game.reveal) return { show: false, hint: "" };
    const player = game.reveal.playerId;
    if (player === me || room.hostId === me) return { show: true, hint: "" };
    const who = player === room.hostId ? playerName(room, player) : `${playerName(room, player)} oder der Spielleiter`;
    return { show: false, hint: `Weiter geht es, wenn ${who} „Nächster Zug“ tippt.` };
  }

  const names = (room, ids) => {
    const list = ids.map((id) => playerName(room, id));
    return list.length > 1 ? `${list.slice(0, -1).join(", ")} und ${list[list.length - 1]}` : list[0] || "";
  };

  // Überschrift der Ende-Anzeige.
  function resultText(room, me) {
    const game = room.game;
    const result = game && game.result;
    if (!result) return "";
    const winners = result.winners;
    const n = winners.length ? timelineOf(game, winners[0]).length : 0;
    const count = n === 1 ? "1 Karte" : `${n} Karten`;
    switch (result.reason) {
      case "target":
        return winners[0] === me ? `Du hast gewonnen! ${count} in der Zeitleiste.` : `${names(room, winners)} hat gewonnen!`;
      case "deck-empty": {
        const lead = winners.length > 1 ? `Gleichstand: ${names(room, winners)} mit je ${count}.`
          : winners[0] === me ? `Du gewinnst mit ${count}.` : `${names(room, winners)} gewinnt mit ${count}.`;
        return `Keine Karten mehr. ${lead}`;
      }
      default: return isLocal(room) ? "Das Spiel ist beendet." : "Der Spielleiter hat das Spiel beendet.";
    }
  }

  // Läuft im Raum überhaupt etwas über Apple Music (SPEC 20.5)? Nicht, wenn der Raum eigene Musikdateien spielt und
  // jede Karte seiner Editionen eine Datei hat; dann verwirren Hinweise auf Apple Music nur. editions: die Editionen
  // des Raums aus /api/editions (cardCount, fileCount); unbekannt → vorsichtshalber ja.
  function appleInPlay(room, editions) {
    if (!room || !room.files) return true;
    return !editions.length || editions.some((e) => !e || (e.fileCount || 0) < e.cardCount);
  }

  // Vorschau oder ganzer Song (SPEC 17.2): Im Raum spielen alle die Vorschau, sobald einer nur sie hat, damit alle
  // denselben Ausschnitt hören. Ohne Raum entscheidet allein die Anmeldung.
  const usePreview = (room, authorized) => !authorized || !!(room && room.previewOnly);

  // Hinweis unter der Spielerliste, warum der Raum ganze Songs oder nur die Vorschau spielt.
  // Mit eigenen Musikdateien (room.files, SPEC 18.6) gilt die Vorschau nur für Apple-Karten; die Regel des Raums
  // macht aus jeder Datei ein zufälliges 30-Sekunden-Stück.
  function playbackNote(room, me, apple = true) {
    if (!apple) {
      return room.settings && room.settings.alwaysPreview
        ? "Alle hören ein zufälliges 30-Sekunden-Stück aus den eigenen Musikdateien (Regel des Raums)."
        : "Alle hören ganze Songs aus den eigenen Musikdateien.";
    }
    if (!room.previewOnly) return soundAtHost(room) ? "Es laufen ganze Songs." : "Alle hören ganze Songs.";
    if (room.settings && room.settings.alwaysPreview) {
      return room.files
        ? "Alle hören die 30-Sekunden-Vorschau, bei eigenen Musikdateien ein zufälliges 30-Sekunden-Stück (Regel des Raums)."
        : "Alle hören die 30-Sekunden-Vorschau (Regel des Raums).";
    }
    if (soundAtHost(room)) {
      const host = room.hostId === me && !isLocal(room) ? "du nicht mit Apple Music verbunden bist" : `${playerName(room, room.hostId)} nicht mit Apple Music verbunden ist`;
      return `Es läuft die 30-Sekunden-Vorschau, weil ${host}.${room.files ? " Eigene Musikdateien laufen trotzdem ganz." : ""}`;
    }
    const without = room.players.filter((p) => !p.fullSongs);
    const reason = without.length > 1 ? `${without.length} Spieler nicht mit Apple Music verbunden sind`
      : without.length === 1 && without[0].id === me ? "du nicht mit Apple Music verbunden bist"
      : without.length === 1 ? `${without[0].name} nicht mit Apple Music verbunden ist`
      : "noch nicht alle Geräte gemeldet haben";
    const files = room.files ? " Eigene Musikdateien laufen trotzdem ganz." : "";
    return `Alle hören die 30-Sekunden-Vorschau, weil ${reason}.${files}`;
  }

  // Hinweis im Raum, woher der Ton kommt (SPEC 20.1); "" ohne Ton nur beim Spielleiter.
  function hostAudioNote(room, me) {
    if (!hostAudio(room)) return "";
    return room.hostId === me ? "Der Ton kommt nur aus deinem Gerät." : `Der Ton kommt nur aus dem Gerät von ${playerName(room, room.hostId)}.`;
  }

  // Regeln zum Nachlesen (Knopf „Regeln“, SPEC 20.5). Ohne Raum alle Spielarten, im Raum nur, was dort gilt.
  // Liefert [{ title, items }]. bonusTexts: bonusText der Editionen des Raums; apple: appleInPlay.
  const TIMELINE_RULES = [
    "Jeder beginnt mit einer aufgedeckten Startkarte; sie ist der Anfang seiner Zeitleiste.",
    "Reihum läuft ein Song. Wer am Zug ist, legt ihn in die Lücke seiner Zeitleiste, in der er das Jahr vermutet.",
    "Richtig ist eine Lücke, wenn die Karte links nicht später und die rechts nicht früher ist. Ein gleiches Jahr daneben zählt also.",
    "Richtig gelegt: Die Karte bleibt. Falsch gelegt: Sie ist weg (oder geht an einen Anzweifler, der richtig lag).",
  ];

  function chipRules(s, bonusTexts) {
    const items = [
      `Jeder hat zu Beginn ${chipText(s.startChips)}, höchstens ${chipText(s.maxChips)}.`,
      `Anzweifeln (${chipText(COSTS.challenge)}): Nach dem Legen wählen die anderen eine andere Lücke. Liegt der Spieler am Zug falsch, bekommt der erste Anzweifler mit richtiger Lücke die Karte. Wer keinen Chip hat, muss nicht entscheiden.`,
      `Song überspringen (${chipText(COSTS.skipSong)}): Der Spieler am Zug bekommt eine neue Karte, der Zug bleibt.`,
    ];
    if (s.buyCard) items.push(`Karte kaufen (${chipText(COSTS.buyCard)}): Die Karte kommt ohne Anzweifeln an die richtige Stelle.`);
    if (s.bonus) items.push(`${bonusLine(bonusTexts)}: Nach dem Legen fragt das Spiel, ob du es weißt; bei Ja sagst du es nach dem Anzweifeln an, stimmt es, gibt es einen Chip.`);
    items.push("Die Spielleitung kann jederzeit Chips geben oder nehmen, etwa nach einem Fehltipp oder für eigene Sonderregeln.");
    return items;
  }

  function rulesSections(room, { bonusTexts = [], apple = true } = {}) {
    if (!room) {
      const s = DEFAULT_SETTINGS;
      return [
        { title: "Mit gedruckten Karten", items: [
          "Karte scannen oder ihre Nummer eingeben, Song hören, Karte umdrehen und auflösen.",
          "Gespielt wird am Tisch: Jeder legt die Karte in seine Zeitleiste, wer zuerst 10 Karten hat, gewinnt.",
        ] },
        { title: "Online mit anderen", items: [
          "Einer eröffnet einen Raum, die anderen treten per Code, Link oder QR-Code bei (2 bis 8 Spieler).",
          "Jeder hört den Song auf seinem eigenen Gerät; der Spieler am Zug startet und pausiert ihn für alle und kann ihn jederzeit von vorn starten.",
          "Ohne Apple-Music-Abo laufen 30-Sekunden-Vorschauen; dann hören alle die Vorschau.",
        ] },
        { title: "Ton nur beim Spielleiter", items: [
          "Alle sitzen zusammen und tippen auf dem eigenen Gerät, der Ton kommt nur aus dem Gerät des Spielleiters.",
          "Play und Pause dürfen der Spieler am Zug und der Spielleiter.",
        ] },
        { title: "Mehrere an diesem Gerät", items: [
          "2 bis 8 Spieler teilen sich ein Gerät; es zeigt, wer dran ist.",
          "Beim Anzweifeln entscheidet jeder andere Spieler nacheinander am Gerät.",
        ] },
        { title: "Zeitleiste", items: [...TIMELINE_RULES, `Wer zuerst die Zielzahl erreicht (Standard ${s.target} Karten, die Startkarte zählt mit), gewinnt.`] },
        { title: "Wählbar beim Eröffnen", items: [
          "Song nur einmal: Ist er zu Ende, läuft er bis zum Auflösen nicht noch einmal, und „Von vorn“ gibt es nicht (Standard: noch einmal hören erlaubt).",
          "Ein Song je Film, Serie oder Spiel: Von mehreren Songs desselben Werks kommt in einem Spiel nur einer vor, per Zufall (Standard: aus).",
        ] },
        { title: "Chips", items: chipRules(s, []) },
        { title: "Fristen", items: [
          `Zugfrist (Standard ${s.turnSeconds} s): Sie startet, sobald der Song läuft. Wer bis dahin nicht gelegt hat, verliert die Karte.`,
          `Anzweifeln (Standard ${s.challengeSeconds} s, an einem Gerät ohne Frist): Danach wird aufgelöst.`,
        ] },
      ];
    }
    const s = room.settings || DEFAULT_SETTINGS;
    const mode = isLocal(room) ? "Mehrere an diesem Gerät: Ihr spielt reihum an einem Gerät."
      : s.hostAudio ? "Ton nur beim Spielleiter: Ihr sitzt zusammen, der Ton kommt nur aus seinem Gerät."
      : "Online: Jeder hört den Song auf seinem eigenen Gerät.";
    const sound = [
      s.autoPlay ? "Ein neuer Song startet von selbst, wenn das Gerät das kann (ein iPhone erst nach einem Tipp)." : "Jeder Song startet erst mit Play.",
      s.replay === false
        ? "Jeder Song läuft vor dem Auflösen nur einmal: kein „Von vorn“, nach dem Ende kein Neustart. Pause geht."
        : "Wer Play hat, kann den Song jederzeit von vorn starten, auch nach dem Ende.",
    ];
    if (!apple) sound.push(s.alwaysPreview ? "Es läuft je Song ein zufälliges 30-Sekunden-Stück aus den eigenen Musikdateien." : "Es laufen ganze Songs aus den eigenen Musikdateien.");
    else if (s.alwaysPreview) sound.push("Es läuft nur die 30-Sekunden-Vorschau (bei eigenen Musikdateien ein zufälliges Stück).");
    else sound.push("Ganze Songs laufen nur mit Apple-Music-Abo; sonst hören alle die 30-Sekunden-Vorschau.");
    return [
      { title: "Diese Runde", items: [mode, `Ziel: ${s.target} Karten in der Zeitleiste (die Startkarte zählt mit).`,
        ...(s.onePerWork ? ["Je Film, Serie oder Spiel kommt nur einer seiner Songs vor (per Zufall)."] : [])] },
      { title: "Zeitleiste", items: TIMELINE_RULES },
      { title: "Fristen", items: [
        s.turnSeconds ? `Zugfrist: ${s.turnSeconds} s ab dem Moment, in dem der Song läuft. Danach ist die Karte weg.` : "Keine Zugfrist.",
        s.challengeSeconds ? `Anzweifeln: ${s.challengeSeconds} s, danach wird aufgelöst.` : "Anzweifeln ohne Frist: aufgelöst wird, wenn alle entschieden haben.",
      ] },
      { title: "Chips", items: chipRules(s, bonusTexts) },
      { title: "Ton", items: sound },
    ];
  }

  // Karte der Zeitleiste neben dem Jahr: „Titel – Interpret“ (aufgedeckt, SPEC 17.4), bei Film, Serie oder Spiel mit
  // dem Werk davor (User-Wunsch 2026-10-28).
  const songText = (card) => `${card.title} – ${card.artist}`;
  const cardText = (card) => (card.work ? `${card.work}: ${songText(card)}` : songText(card));

  // Gespeicherter Platz aus localStorage; nur mit gültigem Code und Schlüssel.
  function validSeat(stored) {
    if (!stored || typeof stored !== "object") return null;
    const code = parseRoomCode(stored.code);
    return code && typeof stored.key === "string" && stored.key ? { code, key: stored.key, playerId: stored.playerId || null } : null;
  }

  const api = {
    ALPHABET, CODE_LENGTH, MAX_NAME, DEFAULT_SETTINGS, DEFAULT_LOCAL_SETTINGS, MIN_PLAYERS, MAX_PLAYERS, readLocalNames, isLocal,
    localView, localDeciders, nextDecider, appleInPlay, rulesSections, SETTING_CHOICES, TURN_SECONDS, COSTS, chipText, chipsOf, chipAdjust, canChallenge,
    challengeSlots, challengeState, chipActions, bonusAsk, announceState, bonusTextFor, bonusLine, DEFAULT_BONUS_TEXT, playbackKey, playbackPosition, canAutoplay, soundHere, hostAudioNote, listenOffer, playControl, playbackText, canReplay, replayBlocked, restartControl, reportsEnd, endedHint, bonusState, turnSecondsFrom, pendingGap, thinkingText, LATE_MS, AUTOPLAY_TIMEOUT_MS, STOPPED,
    choiceLabel, parseRoomCode, isRoomPath, roomLink, normalizeName, readSettings, settingsSummary, lobbyStatus,
    playableLine, filesLine, clipStartMs, clipEnded, goneText, validSeat, clockOffset, CLOCK_SAMPLES, CLOCK_SYNC_MS, clockSample, addClockSample, bestOffset,
    DEADLINE_SOON, DEADLINE_URGENT, playPlan, turnText, startState, seatingOrder, cardText, songText,
    PLAYER_COLORS, playerColor, lineMarks, colorChoices, announceLamp,
    usePreview, playbackNote, nextPlayer, gapLabel, timelineSlots, canPlace, remainingSeconds, remainingText, deadlineState, shouldReportHeard, revealText,
    nextState, resultText,
  };
  if (typeof module === "object" && module.exports) module.exports = api;
  else root.OzRooms = api;
})(this);
