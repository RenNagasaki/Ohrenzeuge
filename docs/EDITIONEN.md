# Neue Edition anlegen

Eine Edition ist eine einzelne JSON-Datei. Es gibt zwei Ordner (SPEC 4.5):

- **Standard-Editionen** in `data/editions/` im Repository. Sie stecken fest im Image und gelten auf jedem Server (zurzeit „Kino & Serie“ und „Videospiele“). Im Image stehen sie ohne `audio` und `youtube`; die Fassung mit Musikdateien und Videos legt der Betreiber als eigene Edition gleichen slugs daneben (Abschnitt 8 und 9).
- **Eigene Editionen** je Server in einem eigenen Ordner (Compose: `docker/editions-custom/`, im Container `/data/editions-custom`). Für eine eigene Edition braucht es weder eine Codeänderung noch einen Neubau des Images: Datei ablegen, Server neu starten, fertig.

Das Format ist in beiden Ordnern dasselbe und in SPEC 4.1 festgelegt; diese Anleitung erklärt es für die Praxis.

## 1. Die Datei

Dateiname beliebig, Endung `.json`, Kodierung UTF-8. Am einfachsten heißt die Datei wie der `slug` (`weihnachten.json`). Der Server liest beim Start alle `*.json` des Ordners in alphabetischer Reihenfolge.

```json
{
  "slug": "beispiel",
  "code": "BSP",
  "name": "Beispiel-Edition",
  "description": "Ein Satz, der in der Editionsliste der App unter dem Namen steht.",
  "color": "#4A90E2",
  "cards": [
    { "card": 1, "title": "Erster Song", "artist": "Erste Band", "year": 1985 },
    { "card": 2, "title": "Zweiter Song", "artist": "Chor & Ensemble", "year": 1999, "cast": true },
    {
      "card": 3,
      "title": "Dritter Song",
      "artist": "Dritte Band feat. Gast",
      "year": 2012,
      "work": "Ein Film",
      "type": "Film",
      "workYear": 2011,
      "appleId": "1440833098"
    }
  ]
}
```

Die Feldnamen sind unabhängig von Groß- und Kleinschreibung. Kommentare (`//`, `/* */`) und ein Komma nach dem letzten Eintrag werden toleriert, sind aber kein gültiges JSON für andere Werkzeuge. Besser weglassen.

## 2. Felder der Edition

| Feld | Pflicht | Regel | Wofür |
|---|---|---|---|
| `slug` | ja | nur `a-z`, `0-9` und einzelne Bindestriche (`kino-serie`), über alle Editionen eindeutig | steht in den URLs und QR-Codes (`/c/{slug}/{card}`) und in den gespeicherten Zuordnungen |
| `code` | ja | 2 bis 3 Großbuchstaben (`KS`), über alle Editionen eindeutig | Eingabe in der App (`KS-42`), Ecke der Kartenrückseite im PDF (`KS 0042`) |
| `name` | ja | frei | Editionsliste, Ticket in der App, Vorderseite der Karte |
| `description` | nein | frei | Editionsliste |
| `color` | ja | `#RRGGBB` oder `#RGB` | Akzentfarbe (siehe Abschnitt 5) |
| `yearFrom` | nein | `song` (Standard) oder `work` | welches Jahr im Spiel zählt: das Songjahr (`year`) oder das Werkjahr (`workYear`, dann bei jeder Karte Pflicht). „Kino & Serie“ spielt mit dem Start des Films bzw. der Serie. Gilt für Kartenrückseite, Auflösung und Zeitleiste im Online-Spiel. |
| `bonusText` | nein | 3 bis 40 Zeichen, eine Zeile; Standard „Titel und Interpret“ | was man im Online-Spiel für den Bonus-Chip ansagen muss. Wird in Sätze eingesetzt („Ich kenne …“, „Sag jetzt … laut an.“), also ohne Artikel: „Kino & Serie“ setzt `"Interpret und Film/Serie"`. Das gedruckte Regelblatt ändert sich nicht. |
| `cards` | ja | mindestens eine Karte | |

## 3. Felder der Karte

| Feld | Pflicht | Regel | Wofür |
|---|---|---|---|
| `card` | ja | ganze Zahl größer 0, **innerhalb der Edition eindeutig** | Kartennummer, angezeigt vierstellig (`0042`). Lücken sind erlaubt. Andere Editionen dürfen dieselben Nummern haben. |
| `title` | ja | | Songtitel, Grundlage der Apple-Music-Suche |
| `artist` | ja | mehrere Interpreten mit `,`, `&`, `feat.`, `ft.`, `and` oder `vs.` trennen | Interpret; für die Suche zählt der erste |
| `year` | ja | ganze Zahl | Erscheinungsjahr des Songs; **zählt im Spiel**, außer die Edition setzt `"yearFrom": "work"`. Apple Music nennt bei Soundtracks und Remastern oft spätere Jahre; die App zeigt immer dieses hier. Die Apple-Suche nutzt es immer. |
| `work` | nein | | Film, Serie, Spiel … zum Song. Editionen ohne Werk (Weihnachten, K-Pop) lassen es weg, die App blendet den Werkblock dann aus. |
| `type` | nein | z. B. `Film`, `Serie`, `Anime`, `Spiel` | steht über dem Werknamen; hilft der Titelbild-Suche (Abschnitt 4) |
| `workYear` | nein (Pflicht bei `"yearFrom": "work"`) | ganze Zahl | Erscheinungsjahr des Werks (Kinostart, Serienstart), kann vom Songjahr abweichen. Weicht es ab, steht das jeweils andere Jahr klein über dem Werk („Film · 1994“ bzw. „Film · Song 1939“). |
| `cast` | nein | `true`/`false`, Standard `false` | `true`, wenn der Interpret ein Ensemble oder eine Synchronfassung ist („Deutscher Film-Cast“). Die Suche nutzt dann Titel + Werk statt Titel + Interpret und vergleicht den Werktitel mit dem Albumnamen. |
| `appleId` | nein | Apple-Music-Song-ID als Text | fester Treffer, die App sucht dann nicht selbst |
| `workImage` | nein | nur `https://…` | eigenes Titelbild für das Werk (Abschnitt 4) |
| `audio` | nein | relativer Pfad zu einer `.mp3`, mit `/` getrennt, ohne `..` | eigene Musikdatei auf dem Server; hat Vorrang vor Apple Music (Abschnitt 9) |
| `spotify` | nein | Spotify-Track-Adresse (`https://open.spotify.com/track/…`, auch `/intl-de/track/…?si=…`), `spotify:track:…` oder die 22-stellige Track-ID | Nur Link in der Favoritenliste, nie Tonquelle |
| `youtube` | nein | YouTube-Adresse (`https://www.youtube.com/watch?v=…`, `youtu.be/…`, `/embed/…`, `/shorts/…`) oder die 11-stellige Video-ID | Video zur Karte; die App zeigt es erst nach dem Auflösen unter dem Song, ohne Autoplay (nie als Tonquelle beim Raten) |

**`appleId` meist weglassen.** Ohne sie sucht die App beim ersten Laden einer Karte selbst im Katalog und speichert den Treffer auf dem Server; alle Geräte nutzen ihn danach. Falsche Treffer korrigiert man in der App mit „Falscher Song? Anderen Treffer wählen“. Eine `appleId` der Datei schlägt einen automatischen Treffer; eine in der App von Hand gewählte Zuordnung schlägt beides. Die ID steht in der Adresse eines Songs bei music.apple.com (`…?i=1440833098`).

## 4. Titelbilder (`workImage`)

Karten mit `work` zeigen beim Auflösen ein Titelbild des Werks. Normalerweise sucht der Server die Bilder selbst: beim Start im Hintergrund auf Wikipedia, je Werk einmal (gleicher Werkname, Typ und Werkjahr gilt als dasselbe Werk, auch über Editionen hinweg). Gefundene Bilder werden nie neu gesucht. Damit die Suche trifft:

- `work` so schreiben, wie der deutsche Wikipedia-Artikel heißt (deutscher Verleihtitel).
- `type` und `workYear` angeben. Ein Artikel zählt nur, wenn seine Kurzbeschreibung zum Typ passt und das Jahr höchstens 1 Jahr abweicht. Erkannte Typen: `Film`/`Kinofilm`/`Spielfilm`, `Serie`/`Fernsehserie`/`Miniserie`/`Anime`/`Cartoon`, `Spiel`/`Videospiel`/`Computerspiel`. Andere Typen werden ganz normal angezeigt; die Suche prüft dann nur, ob der Artikel überhaupt ein Werk beschreibt, und das Jahr.

`workImage` braucht man nur, wenn die Suche nichts oder das Falsche findet. Der Server lädt das Bild von dieser Adresse herunter und legt es im Datenordner ab. Nur `https://` ist erlaubt, eine andere Adresse ist ein Fehler und die ganze Edition wird übersprungen. Steht dasselbe Werk auf mehreren Karten, genügt `workImage` auf einer davon. Weitere Wege, ein falsches Bild zu ersetzen: `docs/BETRIEB.md`, Abschnitt 6.

## 5. Farbe und Kürzel

- **`color`** färbt in der App das Ticket (Rand, Editionsname, große Kartennummer), den Abspielknopf und das Jahr beim Auflösen, im PDF den Kartenrand sowie Name und Nummer auf der Vorderseite. Die App hellt die Farbe vor dem dunklen Samtrot auf bzw. dunkelt sie auf dem hellen Ticketpapier ab, bis der Kontrast reicht; im PDF wird sie für weißes Papier abgedunkelt. Jede Farbe funktioniert also, aber kräftige, mittelhelle Töne bleiben am nächsten am Original. Fast-Weiß oder Fast-Schwarz verlieren ihren Charakter.
- Die Farbe sollte sich von den anderen Editionen deutlich unterscheiden, damit man gemischte Karten auf dem Tisch auseinanderhält. Bisher vergeben: „Kino & Serie“ `#E8B04A` (Gold), „Videospiele“ `#4ADE80` (Grün).
- **`code`** ist nur zum Tippen und zum Zuordnen loser Karten da (Ecke der Rückseite). Es soll kurz und eindeutig sein; in der App steht es nur in der Eingabe und in der Editionsliste. Bisher vergeben: `KS`, `VS`.

## 6. Was man später nicht mehr ändern sollte

Sobald Karten gedruckt sind oder die App Treffer gespeichert hat:

- **`slug` nie ändern.** Er steht in jedem gedruckten QR-Code und ist der Schlüssel der gespeicherten Zuordnungen und der gespielten Karten auf den Geräten.
- **Kartennummern nie neu vergeben.** Eine gedruckte Karte zeigt auf ihre Nummer; eine gespeicherte Zuordnung gehört zur Nummer, nicht zum Song. Neue Songs bekommen neue Nummern, entfernte hinterlassen eine Lücke.
- Wird der Song einer Karte ausgetauscht, die alte Zuordnung in der App über „Anderen Treffer wählen“ › „Gespeicherte Zuordnung entfernen“ löschen, sonst spielt weiter der alte Song.
- `code`, `name`, `color` und `description` dürfen sich ändern. Ein neuer `code` gilt aber nicht für schon gedruckte Rückseiten.

## 7. Prüfen

Der Server prüft beim Start jede Datei und schreibt verständliche Fehler ins Log. Eine fehlerhafte Edition wird **komplett übersprungen**, die anderen laden trotzdem. Geprüft wird:

- gültiges JSON, Pflichtfelder der Edition (`slug`, `code`, `name`, `color`) und mindestens eine Karte,
- Format von `slug`, `code` und `color`,
- `slug` und `code` über alle Editionen eindeutig (innerhalb eines Ordners wird die alphabetisch spätere Datei übersprungen; zwischen Standard und eigenen Editionen gilt Abschnitt 8),
- Pflichtfelder jeder Karte (`card`, `title`, `artist`, `year`), Kartennummer größer 0 und nicht doppelt,
- `workImage` nur mit `https://`,
- `audio` als relativer Pfad zu einer `.mp3` (kein `..`, kein `\`, kein Laufwerk), keine Datei zweimal in derselben Edition. Fehlt die Datei auf dem Server, ist das kein Fehler, nur eine Warnung; die Karte läuft dann über Apple Music.

Lokal testen, bevor die Datei auf den Server geht:

1. Datei nach `src/Ohrenzeuge.Web/.localdata/editions-custom/` legen (lokaler Ordner für eigene Editionen, gitignored), bzw. nach `data/editions/`, wenn sie eine Standard-Edition werden soll.
2. `dotnet run --project src/Ohrenzeuge.Web` starten. Im Log steht je Edition `Edition geladen: beispiel (BSP) mit 3 Karten (eigene)` oder `Edition: eigene/beispiel.json: …` mit dem Fehler.
3. http://localhost:5080 öffnen: Die Edition steht in der Liste. Einige Karten laden, abspielen und auflösen, dabei falsche Treffer gleich korrigieren. Für schnelle Stichproben die Nummer eintippen (`BSP-3`).
4. Optional das PDF prüfen: „Karten drucken“ in der App oder http://localhost:5080/api/editions/beispiel/cards.pdf?from=1&to=12.

## 8. Auf den Server bringen

**Eigene Edition (nur dieser Server):** Datei in den Ordner für eigene Editionen kopieren, z. B. per `scp`. Bei Compose ist das `docker/editions-custom/` (bzw. `OZ_CUSTOM_EDITIONS_DIR`), in Kubernetes der Unterordner `editions-custom/` des Daten-Volumes. Der Ordner ist gitignored und nicht im Image; eine Sicherung der Datei liegt also beim Betreiber.

**Standard-Edition (alle Server):** Datei nach `data/editions/` im Repository, committen und pushen. Die Pipeline baut ein neues Image, das die Edition enthält; auf dem Server `docker compose pull && docker compose up -d`.

Danach (bei eigenen Editionen):

```sh
cd ohrenzeuge/docker
docker compose restart ohrenzeuge
docker compose logs ohrenzeuge | grep -i edition
```

`curl http://127.0.0.1:8080/healthz` zählt die geladenen Editionen. Die Titelbilder der neuen Werke sucht der Server danach im Hintergrund (je Werk etwa 3 bis 6 Sekunden). Die Geräte sehen die neue Edition beim nächsten Öffnen der App; sie ist dort zunächst nicht aktiviert, wenn schon eine Auswahl gespeichert ist.

**Eigene und Standard-Editionen zusammen:**

- **Gleicher `slug` wie eine Standard-Edition:** Die eigene Edition **ersetzt** sie ganz (Warnung „ersetzt die Standard-Edition“ im Log bei jedem Start). So lässt sich eine Standard-Edition auf einem Server anpassen, ohne neues Image; gedruckte QR-Codes und Zuordnungen bleiben gültig, weil sie am `slug` hängen. Aber: Updates der Standard-Edition aus neuen Images kommen auf diesem Server nicht mehr an, solange die eigene Datei dort liegt. Nur bewusst einsetzen, nicht aus Versehen eine Kopie von `kino-serie.json` hineinlegen.
- **Gleicher `code` bei anderem `slug`:** Fehler, die eigene Edition wird **übersprungen** (sonst wäre `KS-42` mehrdeutig). Für eigene Editionen also einen `code` wählen, den keine Standard-Edition hat (Abschnitt 5).
- Fehler in eigenen Dateien stehen mit `eigene/` vor dem Dateinamen im Log, geladene eigene Editionen mit „(eigene)“.

Mehr zum Betrieb, auch zur Umstellung von älteren Ständen mit `OZ_EDITIONS_DIR`: [`BETRIEB.md`](BETRIEB.md), Abschnitt 7.

## 9. Eigene Musikdateien (`audio`)

Statt über Apple Music kann eine Karte eine eigene MP3 vom Server spielen (SPEC 18). **Ist die Datei da, spielt immer sie**; eine `appleId` (oder ein gespeicherter Apple-Treffer) ist dann nur der Rückfall, etwa auf Servern ohne die Datei. Eine Edition darf Karten mit und ohne Datei mischen.

```json
{ "card": 7, "title": "Time", "artist": "Hans Zimmer", "year": 2010, "audio": "Hans Zimmer - Time.mp3", "appleId": "1440833098" }
```

- Der Pfad gilt relativ zum Ordner `{Musikordner}/{slug}/` auf dem Server, Unterordner sind erlaubt (`"cd1/07.mp3"`). Der Dateiname darf den Song nennen: Er geht nie an ein Gerät, und die Tags (Titel, Interpret, Cover) entfernt der Server beim Ausliefern.
- Nur MP3. Andere Formate vorher umwandeln.
- Cover: ein Bild mit gleichem Namen neben der MP3 (`Hans Zimmer - Time.jpg` oder `.png`), sonst das eingebettete Bild aus den Tags (in der App „Karten vorbereiten“ › „Cover aus den MP3-Dateien übernehmen“), sonst das Apple-Cover über die `appleId`.
- Album und Veröffentlichungsjahr beim Auflösen kommen aus den Tags (`TALB`, `TDRC`/`TYER`); fehlt eines, über die `appleId` von Apple. Jahr, Titel, Interpret und Werk kommen wie immer aus der Edition.
- Ohne Musik-Code auf dem Server bzw. auf dem Gerät laufen alle Karten über Apple Music.

Wo die Dateien auf dem Server liegen und wie der Musik-Code gesetzt wird: [`BETRIEB.md`](BETRIEB.md), Abschnitt 11.

**Dateien für eine bestehende Edition besorgen:** `node tools/youtube-media.js all` (aus der Repo-Wurzel; braucht yt-dlp und ffmpeg, `winget install yt-dlp.yt-dlp` bringt beides) sucht je Karte von `kino-serie` einen YouTube-Treffer, lädt dessen Tonspur als MP3 und trägt den Link als `youtube` in die eigene Edition ein (Videos lädt es nicht, die App bettet sie beim Auflösen ein). Andere Edition mit `--edition data/editions/<datei>.json`, Ausgabe standardmäßig `../Ohrenzeuge-Medien/` neben dem Repository (`--out`), Teilmengen mit `--cards 1-50,77`. Die Schritte `find`, `download`, `edition` gehen auch einzeln, jeder lässt sich abbrechen und setzt beim nächsten Aufruf fort.

- Tags der MP3 kommen aus der Karte, nie von YouTube: Titel, Interpret, Album = Werk, Jahr = `year` (sonst `workYear`), Genre „Soundtrack“ bei Karten mit Werk, Kommentar mit Edition und Kartennummer. Album und Jahr zeigt die App beim Auflösen. Für schon geladene Dateien (oder nach Änderungen an der Edition) schreibt `node tools/youtube-media.js tags` die Tags neu, ohne erneuten Download.
- Dateinamen: `Titel - Interpret (Werk).mp3`; Zeichen, die Windows oder die Edition verbieten (`: ? " / \ | * < >`), werden ersetzt; doppelte Namen bekommen `[KS-0042]` angehängt.
- `links.json` hält je Karte den gewählten Treffer, seine Punkte, die Herkunft (`topic` = automatisch erzeugte Originalaufnahme, `artist` = Kanal des Interpreten, `official`, `other`) und drei Alternativen. `review.md` listet die Karten ohne sicheren Treffer. Korrigieren: `"url"` ersetzen und `"manual": true` setzen, dann `download` und `edition` erneut; `"skip": true` lässt eine Karte aus.
- Ergebnis: Jede Karte mit Treffer bekommt `youtube`, jede mit MP3 `audio`. `audio/<slug>/` gehört auf den Server nach `{Musikordner}/<slug>/`, `editions-custom/<slug>.json` in den Ordner der eigenen Editionen. Sie hat denselben `slug` wie die Standard-Edition und **ersetzt** sie (Abschnitt 8): Zuordnungen und gedruckte Karten bleiben gültig. Nach Änderungen an der Standard-Edition `edition` erneut laufen lassen.
- Bei Topic-Treffern (Originalaufnahme ohne Musikvideo) zeigt der Player nur ein Standbild. Für ein richtiges Musikvideo dort `"youtube"` von Hand in der Edition setzen oder in `links.json` die `"url"` ersetzen (dann gilt dieselbe Adresse aber auch für die MP3).
