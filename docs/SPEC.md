# Ohrenzeuge – Spezifikation

Diese Datei beschreibt vollständig, was gebaut werden soll. Sie ist die verbindliche Grundlage für die Umsetzung. Wo etwas unklar ist oder sich als technisch unmöglich herausstellt: nachfragen, statt eigenmächtig den Umfang zu ändern.

## 1. Worum es geht

**Ohrenzeuge** ist ein eigenes Musik-Ratespiel: Song hören, Jahr raten, Zeitleiste bauen.

Spielprinzip: Auf jeder gedruckten Karte ist vorne nur ein QR-Code. Ein Spieler scannt die Karte mit der App, die App spielt den Song über **Apple Music** ab, **ohne** anzuzeigen, welcher Song läuft. Die Mitspieler raten, aus welchem Jahr der Song ist, und ordnen die Karte auf ihrer Zeitleiste ein. Ein Tipp auf „Auflösen" zeigt Jahr, Titel, Interpret und Details samt Cover von Apple Music an. Die Rückseite der gedruckten Karte zeigt dieselben Infos.

Die Songs sind in **Editionen** organisiert (Abschnitt 4). Die erste Edition ist **„Kino & Serie"** mit Soundtracks, Titelmelodien und Cartoon-Intros. Später kommen weitere dazu, zum Beispiel Weihnachten, Anime oder K-Pop. Eine neue Edition hinzuzufügen darf **keine Codeänderung** erfordern, nur eine neue Datei.

Hauptzielgerät ist das **iPhone** (als installierte PWA). Zusätzlich soll die App im **Desktop-Browser auf Windows** laufen.

## 2. Rahmenbedingungen und feste Entscheidungen

Diese Punkte sind entschieden und sollen nicht neu diskutiert werden.

- **Name:** Ohrenzeuge. Überall verwenden: App-Titel, Manifest, Karten-PDF, Projektnamen (`Ohrenzeuge.Web` usw.). Im Prototyp steht noch „HittingStar". Das ist überall zu ersetzen, auch bei `localStorage`-Schlüsseln (Präfix `oz-`).
- **Wiedergabe über MusicKit JS v3** (`https://js-cdn.music.apple.com/musickit/v3/musickit.js`). Der Nutzer hat ein Apple-Music-Abo und ein Apple-Developer-Konto (bezahlte Mitgliedschaft) für den MusicKit-Schlüssel. **Einzige zweite Quelle:** eigene MP3-Dateien des Servers (entschieden am 17.10.2026, Abschnitt 18). Hat eine Karte eine Datei, wird immer die Datei gespielt; Apple Music ist dann der Rückfall.
- **Kein Spotify, kein YouTube** (entschieden am 14.10.2026, auch für den Multiplayer). Spotify verbietet Spiele und Quizspiele in seiner Developer Policy, spielt im Browser nur mit Premium, liefert für neue Apps keine 30-Sekunden-Vorschauen mehr und verlangt im Entwicklungsmodus eine Freischaltliste je Nutzer. YouTube verbietet verstecktes Video bzw. reine Tonwiedergabe, der sichtbare Player würde den Song verraten. **Ausnahme (User-Entscheidung 18.10.2026):** Eine Karte darf einen YouTube-Link haben (Feld `youtube`, 4.1); die App zeigt das Video erst **nach dem Auflösen** als sichtbaren, eingebetteten Player (`youtube-nocookie.com`) unter den Songangaben; es startet nicht von selbst (User-Entscheidung 19.10.2026). Gespielt wird beim Raten weiter nur über Apple Music bzw. die eigene Datei, YouTube ist nie Wiedergabequelle. **Favoriten (User-Entscheidung 19.10.2026, Abschnitt 19):** Die Favoritenliste verlinkt nach Apple Music und YouTube (reine Links nach außen). Spotify-Links waren geplant und sind verworfen (19.6). Apple Music ist der einzige Streamingdienst (neben eigenen Dateien, Abschnitt 18): Ohne Abo laufen die 30-Sekunden-Vorschauen für jeden, ohne Konto und ohne installierte App.
- **Ohne Anmeldung bei Apple Music** spielt MusicKit nur 30-Sekunden-Vorschauen. Die App muss das erkennen, dem Nutzer anzeigen und trotzdem funktionieren.
- **Windows-PC:** Die installierte Apple-Music-App für Windows lässt sich aus einer Web-App heraus **nicht** steuern. Auf dem PC läuft die Wiedergabe deshalb ebenfalls über MusicKit JS im Browser (Edge oder Chrome). Bitte keine Versuche, die Windows-App fernzusteuern.
- **Backend: ASP.NET Core (C#)**, Minimal API. Der Nutzer programmiert hauptsächlich in C#. Ziel-Framework: aktuelle .NET-LTS-Version. Vorher mit `dotnet --list-sdks` prüfen, welche SDKs installiert sind, und den Nutzer informieren, falls ein SDK fehlt.
- **Frontend: Vanilla HTML, CSS und JavaScript ohne Build-Schritt**, ausgeliefert als statische Dateien aus `wwwroot` des Backends. Kein React, kein Bundler. Bibliotheken nur per `<script>` mit fest gepinnter Version.
- **Sprache:** Oberfläche komplett auf Deutsch. Code, Bezeichner und Commit-Nachrichten auf Englisch. Kommentare dürfen deutsch sein.
- **Betrieb:** Docker-Container auf einem eigenen Server. Der Container lauscht ganz normal auf `0.0.0.0:8080` und spricht nur HTTP; HTTPS, Domain und Weiterleitung übernimmt die vorhandene Umgebung des Nutzers davor (Reverse Proxy, Kubernetes). Das Projekt enthält keine Anbindung an CDN- oder Tunnel-Dienste (entschieden am 15.10.2026). Das Image baut eine GitLab-Pipeline (Abschnitt 10).
- **Lokal testbar ohne Docker** per `dotnet run`.

## 3. Ausgangsmaterial im Repository

- `data/editions/kino-serie.json`: die erste Edition mit 1.028 Karten. Maßgebliche Datenquelle.
- `data/editions/videospiele.json`: zweite Standard-Edition „Videospiele“ (Code `VS`, 478 Karten, 1985–2025, `"yearFrom": "work"`, `bonusText` „Spieltitel“; User-Entscheidung 19.10.2026). Werk = Spiel (`type` „Spiel“). Im Image ohne `audio`/`youtube`, die MP3-Fassung ist eine eigene Edition gleichen slugs auf dem Server.
- `data/Film_Serien_Soundtracks.xlsx`: dieselben Daten als Excel, nur zur Information für den Menschen. Die App liest die Excel nicht.
- `reference/prototype/`: ein funktionierender Frontend-Prototyp (HTML, CSS, JS, Service Worker, Manifest, Icons). Er enthält bereits Spiellogik, MusicKit-Anbindung, QR-Scanner, Trefferbewertung und das visuelle Design. **Als Grundlage übernehmen und weiterentwickeln, nicht von Null neu bauen.** Der Prototyp kennt noch keine Editionen, lädt eine flache `songs.json` und hat den Developer-Token statisch in `config.js`. Beides wird ersetzt (Abschnitte 4 und 7).
- `reference/MusicKitToken.Program.cs`: funktionierende Logik zum Signieren des Developer-Tokens (ES256-JWT). Für den Token-Dienst im Backend wiederverwenden.

## 4. Editionen

### 4.1 Dateiformat

Jede Edition ist eine JSON-Datei. Die Standard-Editionen liegen in `data/editions/` (im Image fest eingebaut), eigene Editionen eines Servers in einem eigenen Ordner (Abschnitt 4.5). Das Backend lädt beim Start alle `*.json` aus beiden Ordnern.

```json
{
  "slug": "kino-serie",
  "code": "KS",
  "name": "Kino & Serie",
  "description": "Soundtracks, Titelmelodien und Cartoon-Intros aus Filmen und Serien von 1960 bis heute.",
  "color": "#E8B04A",
  "yearFrom": "work",
  "bonusText": "Interpret und Film/Serie",
  "cards": [
    {
      "card": 1,
      "title": "End Title",
      "artist": "Thomas Newman",
      "work": "Die Verurteilten",
      "type": "Film",
      "workYear": 1994,
      "year": 1994,
      "cast": false,
      "appleId": null
    }
  ]
}
```

Edition:

- `slug`: technischer Name, nur Kleinbuchstaben, Ziffern und Bindestriche. Wird in URLs verwendet.
- `code`: Kürzel aus 2 bis 3 Großbuchstaben. Steht vor der Kartennummer, zum Beispiel `KS-0042`.
- `name`, `description`: Anzeige in der App.
- `color`: Akzentfarbe der Edition für App und gedruckte Karten.
- `yearFrom`: **optional**, `song` (Standard) oder `work`. Welches Jahr im Spiel zählt (Kartenrückseite, Auflösung, Zeitleiste). „Kino & Serie“ nutzt `work`: Gespielt wird mit dem Start des Films bzw. der Serie, nicht mit dem Songjahr (User-Entscheidung 15.10.2026 nach dem 10d-Test). Dann braucht jede Karte `workYear`. Das jeweils andere Jahr steht klein über dem Werk, wenn es abweicht.
- `bonusText`: **optional**, was man für den Bonus-Chip im Online-Spiel kennen muss (Abschnitt 17.11), Standard „Titel und Interpret“. Der Text wird in Sätze eingesetzt („Kennst du …?“, „Sag jetzt … laut an.“, „Hat Ben … richtig angesagt?“) und muss deshalb ohne Artikel hineinpassen. „Kino & Serie“ setzt „Interpret und Film/Serie“ (User-Entscheidung 18.10.2026). Das gedruckte Regelblatt (Abschnitt 11) bleibt davon unberührt, es gilt für das Spiel mit Papierkarten.

Karte:

- `card`: Kartennummer, **eindeutig innerhalb der Edition**, angezeigt vierstellig mit führenden Nullen und Kürzel (`KS-0042`).
- `year`: Erscheinungsjahr des Songs; zählt im Spiel, solange die Edition nicht `"yearFrom": "work"` setzt. Die Apple-Suche nutzt immer dieses Jahr. Immer dieses Jahr als „richtige" Antwort anzeigen, nicht das Veröffentlichungsdatum von Apple Music. Apple liefert bei Soundtrack-Alben und Remastern oft spätere Jahre.
- `work`, `type`, `workYear`: **optional.** Bei „Kino & Serie" stehen hier Film oder Serie, Typ und Erscheinungsjahr. Andere Editionen können sie weglassen (Weihnachten oder K-Pop haben kein Werk). Die Oberfläche blendet fehlende Felder einfach aus.
- `cast: true`: Interpret ist ein Ensemble oder eine Synchronfassung („Deutscher Film-Cast"). Die Suche läuft dann über Songtitel und Werktitel statt über den Interpreten.
- `appleId`: optional fest hinterlegte Apple-Music-Song-ID. Ist sie leer, sucht die App selbst (Abschnitt 8.2).
- `audio`: **optional**, Dateiname einer eigenen MP3 im Musikordner der Edition (Abschnitt 18). Ist die Datei da, hat sie Vorrang vor Apple Music.
- `youtube`: **optional**, YouTube-Adresse (`watch?v=`, `youtu.be/`, `/embed/`, `/shorts/`) oder Video-ID. Der Server gibt nur die ID weiter (`/cards` → `youTubeId`); die App bettet beim Auflösen den Player direkt unter Cover und Songangaben ein (Einzelspiel und Raum, ohne Autoplay). Startet man das Video, pausiert der Song auf diesem Gerät (Zustand per postMessage, `enablejsapi`); bei der nächsten Karte ist der Player weg (Abschnitt 2).
- `workImage`: **optional**, Adresse (`https://`) eines Titelbilds für das Werk. Normalerweise nicht nötig, weil der Server Titelbilder selbst findet (Abschnitt 4.4); ist sie gesetzt, lädt der Server genau dieses Bild statt zu suchen. Andere Adressen gelten als Fehler (Abschnitt 4.2).

### 4.2 Validierung beim Start

Das Backend prüft alle Editionen beim Laden und schreibt verständliche Fehlermeldungen ins Log: doppelte `slug` oder `code`, doppelte Kartennummern innerhalb einer Edition, fehlende Pflichtfelder (`card`, `title`, `artist`, `year`), ungültige Farbe, `bonusText` nicht 3 bis 40 Zeichen oder mit Zeilenumbruch, `workImage` ohne `https://`, ungültiges `audio` (Regeln in 18.3), `youtube`, das kein YouTube-Video bezeichnet. Eine fehlerhafte Edition wird übersprungen, die anderen laden trotzdem.

### 4.3 Neue Edition hinzufügen

In `docs/EDITIONEN.md` beschreiben: Datei nach obigem Schema anlegen, auf dem Server in den Ordner für eigene Editionen legen (Abschnitt 4.5), Container neu starten. Kein Code, kein Neubau nötig. Soll eine Edition für alle Server gelten, kommt sie nach `data/editions/` im Repository und damit ins nächste Image.

### 4.4 Titelbilder der Werke

Entschieden am 14.10.2026. Karten mit `work` zeigen beim Auflösen ein Titelbild des Werks (Poster, Serien-Logo, Spielcover). Das Albumcover von Apple Music ist dafür **kein** Ersatz: Viele Songs stammen von Compilations („Top 100 90s“), deren Cover nichts mit dem Werk zu tun hat. Es bleibt beim Song.

- Der Server gleicht die Bilder **beim Start im Hintergrund** ab; die App ist sofort nutzbar. Ein Werk, das auf mehreren Karten oder in mehreren Editionen vorkommt (gleicher Werkname, Typ und Werkjahr), bekommt ein Bild.
- Ablage unter `{App:DataPath}/work-images/files/{schlüssel}.{jpg|png|webp|gif}` (Schlüssel z. B. `film-die-verurteilten-1994`), Herkunft in `work-images/sources.json`. Damit liegen die Bilder im selben Volume wie `overrides.json` und nicht im Repository.
- **Vorhandene Bilder werden nie neu gesucht.** Werke ohne Bild werden bei jedem Start erneut gesucht.
- Quelle: Wikipedia ohne API-Schlüssel. Deutsche Wikipedia nach dem Werktitel durchsuchen, über den Sprachlink zum englischen Artikel (nur dort gibt es Poster und Spielcover), dessen Seitenbild oder das Bild aus der Infobox. Ein Artikel zählt nur, wenn seine Kurzbeschreibung zum Typ passt und genannte Jahre höchstens 1 Jahr vom Werkjahr abweichen. Wikipedia erlaubt anonym etwa 20 Anfragen pro Minute; der erste Abgleich von „Kino & Serie“ (586 Werke) dauert deshalb rund 30 bis 45 Minuten.
- `workImage` in der Edition hat Vorrang: Der Server lädt dieses Bild, sobald noch kein Bild von genau dieser Adresse abgelegt ist (auch wenn schon ein gefundenes da ist).
- Falsches Bild korrigieren: Datei im Ordner durch ein eigenes Bild mit demselben Namen ersetzen oder `workImage` setzen. Löschen der Datei führt beim nächsten Start zu einer neuen Suche.
- Abschaltbar mit `App:WorkImageLookup = false` (dann nur noch vorhandene Bilder und `workImage`).

### 4.5 Standard-Editionen und eigene Editionen

Entschieden am 15.10.2026.

- **Standard-Editionen** (`App:EditionsPath`): `data/editions/` aus dem Repository, im Image fest unter `/app/data/editions`. Sie kommen mit jedem Update des Images.
- **Eigene Editionen** (`App:CustomEditionsPath`): ein Ordner je Server, im Image `/data/editions-custom` (Unterordner des Daten-Volumes; Compose bindet dort einen Server-Ordner schreibgeschützt ein). Leer konfiguriert oder nicht vorhanden heißt: keine eigenen Editionen, kein Fehler.
- Beide Ordner werden für sich nach Abschnitt 4.2 geprüft und dann zusammengeführt:
  - **gleicher `slug` wie eine Standard-Edition:** Die eigene Edition ersetzt sie vollständig, mit einer Warnung im Log bei jedem Start. QR-Codes und Zuordnungen hängen am `slug` und bleiben gültig. Spätere Änderungen an dieser Standard-Edition aus neuen Images kommen auf dem Server dann nicht mehr an.
  - **gleicher `code` bei anderem `slug`:** Fehler, die eigene Edition wird übersprungen. Den `code` einer ersetzten Standard-Edition darf eine andere eigene Edition nutzen.
  - **zwei eigene Editionen mit gleichem `slug` oder `code`:** die alphabetisch spätere wird übersprungen (wie innerhalb der Standard-Editionen).
- Meldungen nennen eigene Dateien mit der Vorsilbe `eigene/`, und „Edition geladen“ hängt „(eigene)“ an.

## 5. Architektur

```
Browser / iPhone-PWA ──HTTPS──> Reverse Proxy ──HTTP──> Docker-Container (ASP.NET Core, Port 8080)
                                                     ├─ wwwroot/        statisches Frontend (PWA)
                                                     ├─ /api/...        kleine JSON-API
                                                     ├─ editions/       Editionsdateien (im Image oder gemountet)
                                                     ├─ /data (Volume)  overrides.json, work-images/
                                                     └─ /data/audio     eigene MP3-Dateien und Cover (Abschnitt 18)
Browser ──direkt──> Apple (MusicKit JS, Apple Music API, Audio-Streams)
```

Seit Abschnitt 18 liefert das Backend außerdem die eigenen MP3-Dateien aus (nur nach Musik-Code bzw. im Raum) und hat Vorrang vor Apple. Für Karten ohne Datei bleibt alles wie unten beschrieben.

Das Backend hat nur wenige Aufgaben:

1. Frontend ausliefern.
2. Den MusicKit-Developer-Token serverseitig erzeugen, damit der private Schlüssel nie im Frontend oder im Repository liegt.
3. Editionen und Karten ausliefern, zusammengeführt mit den gespeicherten Song-Zuordnungen.
4. Song-Zuordnungen speichern (Edition + Karte → Apple-ID), damit iPhone und PC dieselben Treffer und Korrekturen nutzen.
5. Das druckfertige Karten-PDF erzeugen.

Alle Aufrufe an Apple (Suche, Song-Details, Wiedergabe) macht der Browser direkt über MusicKit JS. Das Backend spricht nicht mit Apple, außer um den Token zu signieren (das passiert lokal ohne Netzwerk). Einzige ausgehende Verbindung des Backends: Wikipedia für die Titelbilder der Werke (Abschnitt 4.4).

### Vorgeschlagene Ordnerstruktur

```
Ohrenzeuge.sln
nuget.config                    nur nuget.org (siehe Abschnitt 14)
src/Ohrenzeuge.Web/             ASP.NET Core Minimal API + wwwroot
src/Ohrenzeuge.Web/wwwroot/     Frontend (aus reference/prototype übernommen)
tests/Ohrenzeuge.Tests/         xUnit-Tests
data/editions/                  eine JSON-Datei pro Edition
docker/Dockerfile
docker/docker-compose.yml
.gitlab-ci.yml                  Pipeline: Tests, Image bauen und prüfen, in die Registry
docs/SPEC.md                    diese Datei
docs/EDITIONEN.md               Anleitung neue Edition
docs/BETRIEB.md                 Anleitung Docker, Reverse Proxy, Apple-Schlüssel
docs/TESTPLAN.md                manueller Testplan
README.md                       Schnellstart lokal, iPhone-Test (mkcert), Tests, Verweis auf BETRIEB.md
```

## 6. Konfiguration

Konfiguration über `appsettings.json`, überschreibbar per Umgebungsvariablen (ASP.NET-Standard mit `__`). Lokal kommen Geheimnisse in `dotnet user-secrets`, im Container in Umgebungsvariablen bzw. ein gemountetes Secret.

| Schlüssel | Bedeutung | Beispiel |
|---|---|---|
| `MusicKit:TeamId` | Apple Team ID | `ABCDE12345` |
| `MusicKit:KeyId` | ID des MusicKit-Schlüssels | `XYZ987ABCD` |
| `MusicKit:PrivateKeyPath` | Pfad zur `.p8`-Datei | `/run/secrets/musickit.p8` |
| `MusicKit:TokenLifetimeDays` | Gültigkeit pro ausgegebenem Token | `7` |
| `App:AllowedOrigins` | Origins für den `origin`-Claim im Token | `https://ohrenzeuge.example.de;http://localhost:5080` |
| `App:PublicBaseUrl` | Basis-URL, die in die QR-Codes gedruckt wird | `https://ohrenzeuge.example.de` |
| `App:EditionsPath` | Ordner mit den Standard-Editionen (Abschnitt 4.5) | `data/editions` |
| `App:CustomEditionsPath` | optional; Ordner mit eigenen Editionen des Servers (Abschnitt 4.5), leer = keiner | `/data/editions-custom` |
| `App:DataPath` | Ordner für veränderliche Daten | `/data` |
| `App:AdminPin` | optional; schützt Schreibzugriffe | `4711` |
| `App:AudioPath` | optional; Ordner mit eigenen MP3-Dateien, je Edition `{slug}/` (Abschnitt 18), leer = keiner | `/data/audio` |
| `App:MusicCode` | optional; Musik-Code für eigene Musikdateien (Abschnitt 18.1), leer = Dateien gesperrt | (geheim) |
| `App:TrustedProxies` | Proxys, deren `X-Forwarded-*`-Header gelten (Adressen oder CIDR-Netze, Abschnitt 10); Loopback immer | `172.16.0.0/12;10.0.0.0/8` |
| `App:Storefront` | Apple-Music-Land | `de` |
| `App:WorkImageLookup` | Titelbilder beim Start auf Wikipedia suchen (Abschnitt 4.4) | `true` |
| `App:CardSizeMm` | Kantenlänge der gedruckten Karten in mm (Abschnitt 11) | `60` |
| `App:Rooms:*` | Grenzen des Online-Spiels (Abschnitt 17.6): `MaxRooms`, `MaxRoomsPerIp`, `MaxUnknownCodesPerMinute`, `IdleTimeout`, `MaxLifetime`, `HostGrace`, `PlayLead` | `20`, `3`, `10`, `00:30:00`, `06:00:00`, `00:02:00`, `00:00:02` |

Fehlt der Schlüssel oder ist er ungültig, startet die App trotzdem. `/api/musickit/token` liefert dann einen verständlichen Fehler, und das Frontend zeigt einen Hinweis statt abzustürzen.

## 7. Backend-API

Alle Antworten als JSON. Fehler als `{ "error": "deutscher Klartext" }` mit passendem Statuscode.

| Methode und Pfad | Zweck |
|---|---|
| `GET /api/musickit/token` | Liefert `{ token, expiresAt, storefront }`. Der Token wird im Speicher zwischengespeichert und erst neu signiert, wenn er weniger als 24 h gültig ist. Header `Cache-Control: no-store`. |
| `GET /api/editions` | Liste aller Editionen: `slug`, `code`, `name`, `description`, `color`, `bonusText` (immer ausgefüllt, Abschnitt 4.1), Kartenanzahl (`cardCount`) und Anzahl der Karten mit gültiger Apple-ID (`playableCount`, Abschnitt 17.6). Ohne Karten. Seit Abschnitt 18 zählt `playableCount` auch Karten mit eigener Datei (nur mit Musik-Cookie), dazu `fileCount`. |
| `GET /api/editions/{slug}/cards` | Alle Karten einer Edition, zusammengeführt mit `overrides.json`: Gibt es eine Zuordnung, steht sie in `appleId`, zusätzlich `appleIdSource: "auto" \| "manual"`. Seit Abschnitt 18 zusätzlich `hasAudio`, `durationMs` und `hasCover` (18.6, 18.7). |
| `PUT /api/editions/{slug}/cards/{card}/apple-id` | Body `{ appleId, source }`. Speichert eine Zuordnung. `source: "manual"` überschreibt alles, `source: "auto"` überschreibt nie eine manuelle Zuordnung. Ist `App:AdminPin` gesetzt, ist Header `X-Admin-Pin` Pflicht, sonst 401. Nach 5 falschen PINs in 15 Minuten antwortet der Server dieser Besucher-IP bis zum Ende des Zeitfensters mit 429 und `Retry-After`. |
| `DELETE /api/editions/{slug}/cards/{card}/apple-id` | Entfernt eine Zuordnung (gleicher PIN-Schutz). |
| `GET /api/editions/{slug}/cards.pdf?from=&to=&rules=1` | Druckfertiges Karten-PDF einer Edition (Abschnitt 11), `inline` ausgeliefert. |
| `POST /api/editions/{slug}/cards.zip?from=&to=` | Kartenbilder für Druckdienste als ZIP (Abschnitt 11.1), optional multipart mit `front`/`back` als Hintergrundbild; Admin-PIN, falls gesetzt. |
| `GET /api/music`, `POST /api/music/unlock` | Musik-Code: Stand `{ configured, unlocked }` bzw. Code prüfen und Cookie setzen (Abschnitt 18.1). |
| `GET /api/editions/{slug}/cards/{card}/audio` | Eigene MP3 ohne Tags, mit Range (Abschnitt 18.5); nur mit Musik-Cookie. |
| `GET /api/editions/{slug}/cards/{card}/cover`, `…/details` | Cover bzw. `{ album, releaseYear, cover }` zur eigenen Datei (Abschnitt 18.7); nur mit Musik-Cookie. |
| `POST /api/editions/{slug}/covers/extract` | Cover aus den MP3-Tags übernehmen (Abschnitt 18.7), Admin-PIN wie beim Speichern von Zuordnungen. |
| `GET /work-images/{datei}` | Abgelegte Titelbilder (Abschnitt 4.4). In `/cards` steht die Adresse samt Version (`?v=…`) in `workImage`, solange kein Bild da ist `null`. |
| `GET /api/rooms/{code}` | Vorschau eines Raums vor dem Beitritt: `code`, `state`, `editions`, `players`, `maxPlayers` (Abschnitt 17). Unbekannter Code → 404 und zählt für die Beitritts-Bremse, danach 429 mit `Retry-After`. |
| `GET /api/rooms/{code}/qr.svg` | QR-Code mit dem Beitrittslink `{PublicBaseUrl}/r/{code}`. |
| `/hub/rooms` | SignalR-Hub des Online-Spiels (Abschnitt 17.8). |
| `GET /healthz` | `200 OK` mit `{ status: "ok", editions: n }`, für Docker-Healthcheck. |

`overrides.json` liegt unter `App:DataPath`, gegliedert nach Edition (`{ "kino-serie": { "42": { "appleId": "...", "source": "manual" } } }`). Schreibzugriffe atomar (in temporäre Datei schreiben, dann umbenennen) und per Lock gegen gleichzeitige Zugriffe schützen. Fehlt die Datei, wird sie angelegt.

**Token-Erzeugung:** ES256-JWT mit Header `{ alg: "ES256", kid: KeyId }` und Payload `{ iss: TeamId, iat, exp, origin: [...] }`. Höchstgültigkeit laut Apple 15.777.000 Sekunden; hier kürzer (Standard 7 Tage), weil der Token ohnehin dynamisch ausgegeben wird. `origin` enthält die Einträge aus `App:AllowedOrigins`. Logik aus `reference/MusicKitToken.Program.cs` übernehmen (`ECDsa.ImportPkcs8PrivateKey`, `SignData` liefert bereits das für JWT nötige IEEE-P1363-Format). Keine externen JWT-Bibliotheken nötig.

## 8. Frontend: Funktionen

Grundlage ist `reference/prototype/`. Was dort schon funktioniert, bleibt erhalten. Folgende Anforderungen gelten:

### 8.1 Spielablauf

1. **Editionen wählen:** Auf dem Startbildschirm alle Editionen mit Name, Farbe und Kartenanzahl. Eine oder mehrere lassen sich aktivieren, die Auswahl wird pro Gerät gespeichert. Ist nur eine Edition vorhanden, wird sie automatisch aktiviert und die Auswahl dezent gehalten.
2. **Karte laden** per In-App-QR-Scanner, Eingabe einer Kartennummer oder „Zufällige Karte ziehen". Der Zufall zieht aus allen aktivierten Editionen und bevorzugt noch nicht gespielte Karten. Gespielte Karten werden pro Gerät und Edition in `localStorage` gemerkt, mit Möglichkeit zum Zurücksetzen.
3. **Manuelle Eingabe:** akzeptiert `KS-42`, `KS42` oder nur `42`. Bei reiner Zahl gilt die zuletzt verwendete Edition, bei mehreren aktivierten Editionen fragt die App nach.
4. Die App zeigt **nur Edition und Kartennummer**: klein den Editionsnamen, groß die Nummer (`0042`), beides in der Farbe der Edition. Das Kürzel (`KS`) steht in der App nicht auf dem Ticket; es dient nur der Eingabe (entschieden am 14.10.2026). Titel, Interpret und Werk dürfen vor dem Auflösen **nirgends im DOM stehen**, auch nicht versteckt, nicht im `<title>` und nicht in `aria`-Attributen.
5. Im Hintergrund: Apple-ID ermitteln (Reihenfolge: `appleId` aus der API, sonst Katalogsuche), dann `setQueue` ohne Abspielen.
6. **Abspielen** startet von selbst, sobald der Song bereit ist (User-Entscheidung 19.10.2026), wenn auf diesem Gerät seit dem Öffnen der Seite schon einmal getippt wurde (wie im Raum, 17.9: iOS erlaubt Ton nur nach einer Nutzeraktion). Eine Karte, die direkt über einen Kartenlink die Seite öffnet, wartet deshalb auf Play. Verweigert der Browser den Start, bleibt es bei „Bereit … abspielen“ und bis zum Neuladen bei Play per Tipp. Knöpfe: Abspielen/Pause, von vorn, Auflösen.
7. **Auflösen** zeigt groß das `year` aus der Edition, dazu Titel, Interpret, Album, Cover und Veröffentlichungsjahr von Apple Music. Hat die Karte ein Werk (Film, Serie, Anime, Spiel …), steht es als zweiter Blickfang direkt unter dem Jahr: Werkname groß, darüber Typ und Werkjahr, daneben das Titelbild (Abschnitt 4.4; breite Bilder wie Serien-Logos über volle Breite darüber; ohne Bild nur der Text). Das Apple-Cover steht immer klein beim Song. Editionen ohne Werk zeigen nur die Song-Angaben. Darunter steht die Quelle des Tons („Quelle: Apple Music“ bzw. „Quelle: eigene Musikdatei“, ggf. „· 30-Sekunden-Vorschau“/„-Stück“, User-Entscheidung 19.10.2026), bei Karten mit `youtube` darunter das Video (4.1). Die Musik läuft dabei weiter.
8. **„Falscher Song? Anderen Treffer wählen"** öffnet eine Katalogsuche mit vorbelegtem Suchbegriff. Die Auswahl wird per `PUT … source: "manual"` gespeichert und gilt danach auf allen Geräten.
9. **Nächste Karte** stoppt die Wiedergabe und setzt die Ansicht zurück.

### 8.2 Automatische Trefferbewertung

Ohne gespeicherte `appleId` sucht die App im Apple-Music-Katalog (`/v1/catalog/{storefront}/search`, `types=songs`). Bewertungslogik wie im Prototyp (`scoreCandidate`):

- Titelähnlichkeit nach Normalisierung (Kleinschreibung, Klammerzusätze und „ - Remastered"-Anhänge entfernen, Diakritika entfernen): exakt 1,0; Anfang gleich 0,9; enthalten 0,8; sonst Jaccard der Wörter. Unter 0,6 verwerfen.
- Interpretenähnlichkeit, mehrere Interpreten getrennt bei `,`, `&`, `feat.`, `ft.`, `and`, `vs.`. Bei `cast: true` zählt alternativ die Ähnlichkeit von Werktitel und Albumname.
- Gesamt: normal 0,6 × Titel + 0,4 × Interpret; bei `cast` 0,7 × Titel + 0,3 × Interpret/Album. Plus 0,1, wenn das Apple-Jahr höchstens 1 Jahr vom `year` abweicht. Minus 0,5 für Karaoke-, Tribute-, Cover-, Remix-, Spieluhr- und ähnliche Versionen, sofern das Gesuchte diese Wörter nicht selbst enthält.
- Mindestens 0,6, sonst „kein Treffer".
- Suchreihenfolge: „Titel + erster Interpret" (bzw. „Titel + Werk" bei `cast`), danach nur „Titel".
- Gefundene Treffer per `PUT … source: "auto"` speichern, damit nicht jedes Gerät neu sucht.
- Die Logik muss auch für Editionen ohne `work` funktionieren (dann gibt es bei `cast` keinen Werktitel-Abgleich).

Außerdem gilt: Ohne `cast` muss auch der Interpret mindestens 0,5 erreichen, sonst scheidet der Kandidat aus. Die Abzugswörter zählen nur am Wortanfang („Covers“ ja, „Discovery“ nein).

**Entschieden am 15.10.2026 (Meilenstein 9): Die Bewertung gibt es nur in JS** (`wwwroot/matching.js`, ohne DOM), getestet mit node:test (`tests/js/matching.test.js`, echte Karten aus `kino-serie.json`, u. a. ein Karaoke-Treffer, der verliert, und `cast`-Fälle). Begründung:

- Bewertet wird ausschließlich im Browser, denn nur der spricht mit Apple (Abschnitt 5). Eine C#-Kopie würde nie ausgeführt; ihre Tests prüften Code, der nicht läuft, und sagten über die echte Bewertung nichts.
- Zwei Fassungen müssten dauerhaft gleich gehalten werden. Jede Abweichung bliebe unbemerkt, weil die C#-Seite keine Folgen hätte.
- node:test läuft ohne Pakete in `verify.js` und in der Pipeline mit, wie schon die Editions- und Tastaturlogik.

Sollte der Server später selbst bewerten müssen (Multiplayer, Abschnitt 17.5), wird die Logik dann portiert und die Testfälle beider Seiten aus einer gemeinsamen Datei gespeist.

### 8.3 Spoiler-Schutz

- Media Session: nach jedem Wechsel des Wiedergabestatus `navigator.mediaSession.metadata` auf „Kino & Serie · 0042 / Ohrenzeuge" setzen, damit Sperrbildschirm und Kontrollzentrum möglichst nicht den Songtitel zeigen. MusicKit überschreibt das teilweise. Best-effort, kein Muss.
- Keine MusicKit-Web-Components verwenden, die Titel oder Cover anzeigen.
- QR-Codes enthalten nur `{PublicBaseUrl}/c/{slug}/{card}` (Abschnitt 11), also keinen Songnamen.

### 8.4 QR-Scanner und Kartenlinks

- In-App-Scanner über `getUserMedia` (Rückkamera) und **jsQR** (gepinnte Version, wie im Prototyp).
- QR-Inhalt `…/c/{slug}/{card}`: Edition und Nummer daraus lesen. Unbekannte Edition → klare Meldung.
- Route **`/c/{slug}/{card}`**: lädt die App direkt mit dieser Karte. Damit funktioniert auch das Scannen mit der normalen iPhone-Kamera (öffnet dann Safari statt der PWA, was als Ausweg genügt). Das Backend liefert für `/c/*` die `index.html` aus.
- Am PC funktioniert der Scanner mit Webcam. Die Nummerneingabe ist dort der Normalfall.

### 8.5 Anmeldung bei Apple Music

- Knopf „Apple Music verbinden" ruft `music.authorize()` auf. Zustand sichtbar anzeigen (verbunden / nur Vorschau).
- **Bekanntes Risiko:** In einer installierten iOS-PWA (Standalone-Modus) kann das Anmelde-Popup von Apple fehlschlagen. Das ist früh zu testen (Meilenstein 2). Falls es nicht funktioniert: Ursache beschreiben und Alternativen vorschlagen, zum Beispiel einmalige Anmeldung in Safari, Anmeldung über einen eigenen Weiterleitungs-Flow oder Nutzung der App in Safari statt als PWA. Nicht still auf Vorschau-Modus ausweichen, ohne es zu melden.

### 8.6 PWA

- `manifest.webmanifest` (Name „Ohrenzeuge"), Icons und Apple-Meta-Tags wie im Prototyp. Neues Icon passend zum Namen (Ohr bzw. Schallwellen kombiniert mit dem Ticket-Motiv), als PNG in 180, 192 und 512 px.
- Service Worker: App-Dateien network-first mit Cache-Fallback; jsQR und Schriften cache-first; **alle Anfragen an Apple-Domains und `/api/*` nie cachen**. Cache-Version bei jeder Änderung hochzählen.
- Offline ohne Netz ist keine Anforderung (MusicKit braucht ohnehin Netz). Die App soll offline aber sauber starten und einen klaren Hinweis zeigen.

### 8.7 Desktop (Windows, Edge oder Chrome)

- Responsives Layout: auf breiten Bildschirmen Ticket links, Auflösung rechts nebeneinander. Maximalbreite begrenzen.
- Tastaturkürzel: Leertaste = Abspielen/Pause, `R` = von vorn, `A` = Auflösen, `N` = nächste/zufällige Karte, Eingabe + Enter = Karte laden, `Esc` = Scanner/Dialog schließen. Kurze Legende einblendbar.
- Kürzel nicht auslösen, während ein Eingabefeld den Fokus hat.
- Umgesetzt (Meilenstein 6): Ab 900 px Breite zwei Spalten (Ticket, Steuerung, Eingabe und Editionen links; Auflösung rechts als dunkle Karte mit Rand in der Editionsfarbe, vorher ein gestrichelter Platzhalter im selben Umriss), Bühne höchstens 1120 px. Ziffern ohne Fokus springen ins Nummernfeld, `?` oder der Knopf „Tastenkürzel“ (nur mit Maus und Tastatur sichtbar) zeigt die Legende, `Esc` im Nummernfeld leert und verlässt es. Mit Strg/Alt/Cmd bleibt jede Taste beim Browser. Hat ein Knopf per Tab den Fokus, bedient die Leertaste ihn wie gewohnt; nach einem Mausklick gilt sie fürs Abspielen.
- Lautstärkeregler im Kopf (User-Wunsch 15.10.2026), für Einzelspiel und Raum: nur mit Maus und Tastatur und nur, wenn der Browser Webseiten die Lautstärke ändern lässt. iOS lässt das nicht zu (dort nur die Tasten am Gerät), auf Handys gelten ohnehin die Tasten. Der Wert bleibt im Gerät (`oz-volume`) und geht an MusicKit (`volume`).

### 8.8 Design

Das Design des Prototyps übernehmen: Ticket-Look, Samtrot und Ticketpapier mit Gold-Akzent. Das Ticket passt auch für andere Editionen (Eintrittskarte zum Konzert, zur Weihnachtsfeier usw.).

- Grundfarben: `--velvet #3A0F1A`, `--velvet-deep #22070F`, `--ticket #F1E3C8`, `--ink #2B1410`, `--rose #C98A93`.
- **Akzentfarbe kommt aus der Edition** (`color`, bei „Kino & Serie" `#E8B04A`): Play-Knopf, Jahr bei der Auflösung, Editionsname und Kartennummer auf dem Ticket. Bei schlechtem Kontrast zum Hintergrund automatisch aufhellen oder abdunkeln.
- Schriften: „Big Shoulders Display" für Kartennummer und Jahr, „Atkinson Hyperlegible" für Text (Google Fonts mit Fallbacks).
- Das Ticket mit der riesigen Kartennummer (in der Editionsfarbe, darüber klein der Editionsname) ist das eine laute Element. Das Jahr gehört nicht aufs Ticket, es erscheint erst beim Auflösen darunter. Alles andere bleibt ruhig.
- Einzige Daueranimation: Equalizer-Balken im Ticket-Abriss, nur während Musik läuft. `prefers-reduced-motion` respektieren.
- Gut bedienbar mit einer Hand und in dunkler Umgebung. Große Touch-Ziele, sichtbarer Tastaturfokus.

## 9. Lokale Entwicklung (ohne Docker)

- `dotnet run --project src/Ohrenzeuge.Web` startet auf `http://localhost:5080`. `localhost` gilt im Browser als sicherer Kontext; MusicKit, Kamera und Service Worker funktionieren dort am PC.
- Geheimnisse lokal per `dotnet user-secrets` (TeamId, KeyId, PrivateKeyPath). `App:AllowedOrigins` enthält standardmäßig `http://localhost:5080`.
- `App:DataPath` lokal standardmäßig `./.localdata` (in `.gitignore`).
- **Test auf dem iPhone im WLAN:** Das iPhone braucht HTTPS. In `README.md` eine Anleitung mit **mkcert** beschreiben: lokales Zertifikat für die LAN-IP erzeugen, Kestrel zusätzlich auf HTTPS lauschen lassen (nur in Development, per Konfiguration), Root-Zertifikat von mkcert auf dem iPhone installieren und unter Einstellungen > Allgemein > Info > Zertifikatsvertrauenseinstellungen aktivieren. Die LAN-Origin muss dann in `App:AllowedOrigins` stehen.

## 10. Betrieb mit Docker

### Container

- Multi-Stage-`Dockerfile` (SDK-Image zum Bauen, ASP.NET-Runtime-Image zum Ausführen). Läuft als Nicht-Root-Benutzer (Standardbenutzer `app` der .NET-Images). Lauscht auf Port **8080** über HTTP.
- `HEALTHCHECK` gegen `/healthz`. Das ASP.NET-Image enthält kein `curl`, deshalb ruft `dotnet Ohrenzeuge.Web.dll --healthcheck` das eigene `/healthz` ab.
- `docker-compose.yml` mit:
  - Port `0.0.0.0:8080` (über `OZ_BIND`/`OZ_PORT` änderbar),
  - Volume für `/data` (Song-Zuordnungen und Titelbilder bleiben bei Updates erhalten),
  - Standard-Editionen fest im Image; Bind-Mount eines Server-Ordners (schreibgeschützt) nach `/data/editions-custom` für eigene Editionen, die ohne Neubau des Images hinzukommen (Abschnitt 4.5),
  - der `.p8`-Datei als Docker-Secret oder schreibgeschütztem Bind-Mount nach `/run/secrets/musickit.p8`,
  - Umgebungsvariablen für alle Werte aus Abschnitt 6,
  - `restart: unless-stopped`,
  - dem Image aus der GitLab-Container-Registry (`OZ_IMAGE`), nicht auf dem Server gebaut.

### GitLab-Pipeline

Entschieden am 15.10.2026: Das Image baut eine GitLab-Pipeline (`.gitlab-ci.yml`) auf einem Linux-Runner mit Kubernetes-Executor.

- Stufe `test`: `dotnet build` + `dotnet test` im SDK-Image, `node --check` + `node --test` im Node-Image.
- Stufe `image` (Job `build:image`): Image mit Kaniko bauen (kein Docker-Daemon, kein privilegierter Runner) und als `:<commit-sha>` in die Registry des Projekts schieben. Merge-Requests bauen nur.
- Stufe `smoke`: genau dieses Image als Service starten, `/healthz` und ein Karten-PDF prüfen.
- Stufe `publish`: erst danach `:latest` (Standard-Branch) bzw. `:<tag>` (Git-Tag) auf dasselbe Image setzen, ohne neu zu bauen.

### Hinter einem Reverse Proxy

- Kein HTTPS-Redirect und kein HSTS im Container. Das übernimmt die Umgebung davor.
- `UseForwardedHeaders` für `X-Forwarded-For` und `X-Forwarded-Proto` aktivieren. Die Header gelten nur von bekannten Proxys/Netzen (`App:TrustedProxies`, Loopback immer; die Compose-Datei vertraut den privaten Netzen).
- Cache-Header setzen:
  - `/api/*`, `sw.js`, `index.html`, `manifest.webmanifest`: `Cache-Control: no-store` bzw. `no-cache`,
  - versionierte statische Dateien (CSS, JS, Icons): lange Cachezeit ist erlaubt, wenn Dateinamen oder Query-Strings bei Änderungen wechseln. Sonst kurze Cachezeit.
  - Umgesetzt: CSS und JS tragen keine Version und bekommen deshalb ebenfalls `no-cache` (Prüfung per ETag), damit nach einem Update nie neue und alte Dateien gemischt werden; Icons und Titelbilder (`?v=`) einen Tag.
- `docs/BETRIEB.md` beschreibt: Einrichten mit Compose, welche Header der Proxy davor setzen muss, Cache-Header, Sicherung des Volumes, Updates, Erneuern der Apple-Schlüssel (der `.p8`-Schlüssel selbst läuft nicht ab, nur die daraus erzeugten Tokens, und die erneuert das Backend automatisch), neue Edition auf dem Server hinzufügen.

## 11. Karten-PDF

`GET /api/editions/{slug}/cards.pdf?from=&to=&rules=1` erzeugt ein druckfertiges A4-PDF mit **QuestPDF** (Community-Lizenz im Code aktivieren) und **QRCoder**. `from`/`to` begrenzen die Kartennummern (beide optional, Lücken in der Nummerierung sind egal), `rules=1` stellt die Spielregeln voran.

- Kartengröße konfigurierbar (`App:CardSizeMm`), Standard 60 × 60 mm, 3 × 4 Karten pro A4-Seite, mit dünnen Schnittmarken. Kleinere Karten ergeben automatisch mehr pro Seite (8 mm Mindestrand).
- Abwechselnd Vorderseiten-Seite und Rückseiten-Seite für **beidseitigen Druck über die lange Kante**. Die Spalten der Rückseiten-Seite sind dafür horizontal gespiegelt, damit Vorder- und Rückseite übereinanderliegen; das Raster steht dazu horizontal mittig.
- **Vorderseite:** QR-Code mit `{PublicBaseUrl}/c/{slug}/{card}`, darunter wie auf dem Ticket der App klein der Editionsname und groß die Nummer (`0042`), beides in der Editionsfarbe (für weißes Papier auf lesbaren Kontrast abgedunkelt), darunter klein der Schriftzug „Ohrenzeuge", ein schmaler Rand in der Editionsfarbe. Kein Songname, kein Kürzel (entschieden am 15.10.2026, wie in der App). So erkennt man auf dem Tisch sofort, aus welcher Edition eine Karte stammt.
- **Rahmen (2026-10-18, User-Wunsch):** beide Seiten haben den Rahmen in der Editionsfarbe, die Innenfläche (weiß bzw. Jahrzehnt-Tönung) hat abgerundete Ecken (2,5 mm × Maßstab).
- **Rückseite:** Jahr groß, darunter Titel, Interpret und, falls vorhanden, Werk mit Typ und Werkjahr. Hintergrundtönung nach Jahrzehnt (dezent, gut lesbar beim Druck auf Weiß), Editionskürzel und Nummer (`KS 0042`) klein in einer Ecke, damit sich lose Karten zuordnen lassen.
- Schrift im PDF: dieselben Schriften wie im Frontend, als TTF im Projekt eingebettet (beide unter SIL Open Font License, Lizenztexte daneben). Keine Systemschriften; Zeichen, die die Schriften nicht kennen, erscheinen als Ersatzzeichen statt eines Fehlers.
- Optional eine Seite mit Spielregeln am Anfang, gefolgt von einer leeren Rückseite.
- Ist `App:PublicBaseUrl` leer, gilt die Adresse, unter der das PDF abgerufen wird.
- In der App einen Bereich „Karten drucken" (unter der Editionsliste) mit Editionsauswahl, Nummernbereich und Spielregeln, der das PDF in einem neuen Tab öffnet.

### 11.1 Kartenbilder für Druckdienste (2026-10-18)

Für Druckdienste, die je Karte ein Bild pro Seite wollen (Vorlage „2.75" Square“ von Printerstudio): `POST /api/editions/{slug}/cards.zip?from=&to=` liefert ein ZIP mit den Ordnern `Front/` und `Back/`, darin je Karte `KS001-Front.png` und `KS001-Back.png` (Kürzel + Nummer, mindestens drei Stellen, bei Editionen mit Nummern ab 1000 entsprechend mehr).

- **Format:** PNG, 896 × 896 Pixel bei 300 dpi = 2,99″ mit Anschnitt. Geschnitten wird bei 825 Pixeln (2,75″ = 69,85 mm), Wichtiges bleibt in den inneren 765 Pixeln (2,55″). Die Größe ist fest und hängt nicht an `App:CardSizeMm`.
- **Design wie im PDF** (gemeinsamer Code `CardFaces`), auf 69,85 mm skaliert. Der Rahmen läuft auf beiden Seiten durch den Anschnitt und ist nach dem Schnitt 2,2 × Maßstab mm breit (im PDF 1,1), damit er bei Schnitttoleranz nicht verschwindet.
- **Hintergrundbild (optional), je Seite eins:** multipart-Felder `front` und `back` (PNG, JPEG, WebP, höchstens 20 MB). Das Bild füllt die abgerundete Innenfläche im Rahmen (zugeschnitten wie CSS „cover“), darauf liegen QR-Code und Texte. Damit Code und Text lesbar und scanbar bleiben, stehen sie dann auf einer abgerundeten Fläche: vorn weiß, hinten in der Jahrzehnt-Tönung, leicht durchscheinend. Die App schneidet das Bild vor dem Hochladen auf 896 × 896 Pixel zu (JPEG), damit die Anfrage auch hinter einem Reverse Proxy mit kleiner Grenze für die Anfragegröße durchgeht. Die Bilder werden nicht gespeichert.
- **Auslieferung:** Der Server zeichnet in Häppchen zu 10 Karten und schreibt das ZIP währenddessen in die Antwort (PNG ungepackt im ZIP). Ganze Edition mit 602 Karten: rund 30 s, 45 MB ohne Hintergrund; mit Fotos als Hintergrund deutlich größer (bis etwa 1 MB je Bild).
- **Zugriff:** Admin-PIN (`X-Admin-Pin`), falls `App:AdminPin` gesetzt ist, weil das Zeichnen den Server eine Weile beschäftigt.
- **In der App:** im Dialog „Karten drucken“ der Abschnitt „Bilder für den Druckdienst“ mit zwei Dateifeldern und dem Knopf „Bilder herunterladen (ZIP)“; Edition und Nummernbereich gelten wie fürs PDF. Fortschritt in MB, danach speichert der Browser die Datei.

## 12. Nicht Teil von Version 1

Nur notieren, nicht bauen: Benutzerkonten (die Favoritenlisten aus Abschnitt 19 mit Name und PIN sind bewusst keine: kein Profil, keine E-Mail, kein Zurücksetzen), Bearbeiten von Editionen in der Oberfläche, Import aus Excel, native App. Spotify und YouTube sind endgültig verworfen (Abschnitt 2). Eigene Musikdateien kommen erst nach Version 1 als Meilenstein 11 (Abschnitt 18).

Der **Online-Multiplayer** ist ebenfalls nicht Teil von Version 1, kommt aber als Meilenstein 10 danach (Abschnitt 17).

Die Editionen Weihnachten, Anime und K-Pop werden später vom Nutzer als Dateien geliefert. Bitte keine eigenen Songlisten dafür erfinden.

## 13. Qualität und Tests

- xUnit-Tests für: Token-Erzeugung (mit einem im Test erzeugten EC-Schlüssel, Signatur prüfen), Laden und Validieren von Editionen (doppelte Slugs, Codes und Kartennummern, fehlende Pflichtfelder, Edition ohne `work`), Zusammenführen von Karten und Zuordnungen, Vorrang `manual` vor `auto`, PIN-Schutz. Die Trefferbewertung mit konkreten Beispielen aus `kino-serie.json` (u. a. ein Karaoke-Treffer, der verlieren muss, und ein `cast`-Fall) wird mit node:test geprüft (Entscheidung in Abschnitt 8.2).
- Eine kleine Test-Edition (2 bis 3 Karten, ohne `work`) in den Testdaten, um das Mehr-Editionen-Verhalten zu prüfen.
- Ein kurzer manueller Testplan in `docs/TESTPLAN.md`: iPhone-PWA installieren, Apple Music verbinden, Edition wählen, Karte scannen, abspielen, auflösen, falschen Treffer korrigieren, Sperrbildschirm prüfen, PC mit Tastaturkürzeln, Container-Neustart behält Zuordnungen, neue Edition per Datei hinzufügen.
- Keine Geheimnisse ins Repository. `.gitignore` für `*.p8`, `.localdata/`, `bin/`, `obj/`.

## 14. Bekannte Stolperfallen

- **NuGet 401:** Auf dem Rechner des Nutzers ist eine NuGet-Quelle mit Anmeldung eingetragen, die den Restore abbricht. Im Repository-Root eine `nuget.config` mit `<clear />` und nur `https://api.nuget.org/v3/index.json` anlegen.
- **iOS spielt Ton nur nach Nutzeraktion.** `setQueue` darf vorbereiten, `play()` muss direkt im Tipp-Handler laufen.
- **Anmelde-Popup in der iOS-PWA** (siehe 8.5).
- **Token-Origin:** Jede Adresse, unter der die App aufgerufen wird, muss in `App:AllowedOrigins` stehen. Sonst lehnt Apple den Token ab. Die Fehlermeldung im Frontend soll genau darauf hinweisen.
- **Aggressives Caching** vor dem Container (siehe 10).
- **Apple-Jahr ≠ Spiel-Jahr** (siehe 4.1).
- **Kartennummern sind nur innerhalb einer Edition eindeutig.** Überall, wo Karten gespeichert oder verlinkt werden, gehört die Edition dazu.

## 15. Vorgehen in Meilensteinen

Nach jedem Meilenstein kurz zusammenfassen, was fertig ist, wie man es testet und was offen ist. Dann auf Freigabe warten.

1. **Grundgerüst:** Solution, `nuget.config`, ASP.NET-Projekt, Konfiguration, Laden und Validieren der Editionen, `/healthz`, `/api/editions`, `/api/editions/{slug}/cards`, `/api/musickit/token`, Prototyp nach `wwwroot` übernehmen, auf Ohrenzeuge umbenennen und auf die neuen Endpunkte umstellen. Lokal mit `dotnet run` lauffähig.
2. **Wiedergabe-Durchstich:** Anmeldung, Karte laden, abspielen, auflösen am PC und auf dem iPhone (Safari und installierte PWA). Ergebnis zur Anmeldung in der PWA berichten.
3. **Zuordnungen:** `overrides.json`, PUT/DELETE, PIN, Trefferauswahl im Frontend, automatische Treffer speichern.
4. **Editionen im Frontend:** Editionsauswahl, Kürzel und Farbe, Eingabe mit Kürzel, Zufall über mehrere Editionen, gespielte Karten pro Edition.
5. **Scanner und Kartenlinks:** `/c/{slug}/{card}`, Scanner-Feinschliff.
6. **Desktop:** Layout für breite Bildschirme und Tastaturkürzel.
7. **Karten-PDF** inklusive „Karten drucken" in der App.
8. **Docker:** Dockerfile, Compose, Forwarded Headers, Cache-Header, `docs/BETRIEB.md`.
9. **Tests und Doku:** Unit-Tests, `README.md`, `docs/EDITIONEN.md`, `docs/TESTPLAN.md`.

Damit ist Version 1 (die App für gedruckte Karten) fertig. Erst danach:

10. **Online-Multiplayer** nach Abschnitt 17, in den Schritten 10a bis 10g aus 17.7 (10f entfällt). Jeder Schritt wird einzeln abgenommen.
11. **Eigene Musikdateien** nach Abschnitt 18, in den Schritten 11a bis 11c aus 18.9. Jeder Schritt wird einzeln abgenommen.
12. **Favoriten** nach Abschnitt 19, in den Schritten 12a und 12b aus 19.7 (12c entfällt). Jeder Schritt wird einzeln abgenommen.
13. **Weitere Spielarten** (Ton nur beim Spielleiter, mehrere an einem Gerät) nach Abschnitt 20, in den Schritten 13a bis 13c aus 20.4. Jeder Schritt wird einzeln abgenommen.

## 16. Vorbereitung durch den Nutzer (nicht Aufgabe von Claude)

Im Apple-Developer-Portal unter „Certificates, IDs & Profiles":

1. Unter **Identifiers** eine neue **Media ID** anlegen.
2. Unter **Keys** einen neuen Schlüssel mit **MusicKit** erstellen und mit der Media ID verknüpfen. Die `.p8`-Datei herunterladen (nur einmal möglich) und die **Key ID** notieren.
3. Die **Team ID** steht unter „Membership".

Die `.p8`-Datei gehört **nicht** ins Repository.

## 17. Ausblick: Online-Multiplayer (Meilenstein 10, nach Version 1)

Version 1 ist abgenommen (15.10.2026). Die offenen Punkte sind am 15.10.2026 entschieden (17.6), umgesetzt wird in den Schritten aus 17.7.

### 17.1 Ziel

Mehrere Spieler an verschiedenen Orten spielen eine Runde Ohrenzeuge gemeinsam, jeder an seinem eigenen Gerät (iPhone, Android, PC). Gedruckte Karten sind dafür nicht nötig. Der bisherige Modus mit gedruckten Karten bleibt unverändert.

### 17.2 Ton

- Jedes Gerät spielt selbst über MusicKit JS. **Spieler mit Apple-Music-Abo** können den ganzen Song hören, **alle anderen die 30-Sekunden-Vorschau** (kein Konto, keine App nötig). **Sobald ein Spieler im Raum nur die Vorschau hat, spielen alle die Vorschau** (User-Entscheidung 15.10.2026: Ganzer Song und Vorschau laufen an verschiedenen Stellen, gemeinsames Mithören klappt sonst nicht). Das Gerät zeigt an, was es spielt und warum.
- Der Server schickt nur das Startsignal, keine Audiodaten und keine Weiterleitung von Streams. Ausnahme seit Abschnitt 18: Karten mit eigener Datei holt jedes Gerät als MP3 vom Server (Vorrang vor Apple); Startsignal und gemeinsame Wiedergabe bleiben gleich. „Vorschau für alle“ gilt nur für Karten, die über Apple laufen.
- Genaue Gleichzeitigkeit ist nicht nötig, weil jeder für sich hört. Ein grober Start (Signal mit Serverzeit) genügt.
- Vorschauen sind ein Ausschnitt aus der Songmitte. Das ist im Spiel in Ordnung.

### 17.3 Raum und Teilnahme

- Ein Spieler eröffnet einen **Raum** und wird Spielleiter. Er wählt die Editionen und das Ziel (Standard: 10 Karten in der Zeitleiste).
- Beitritt über einen kurzen **Raumcode**, einen Link `{PublicBaseUrl}/r/{code}` oder einen QR-Code. Nur ein Anzeigename, keine Benutzerkonten.
- 2 bis 8 Spieler. Wer die Verbindung verliert, kommt über einen im Gerät gespeicherten Wiederbeitritts-Schlüssel auf seinen Platz zurück.
- Räume leben nur im Speicher des Servers und verschwinden nach Spielende, nach längerer Inaktivität oder beim Neustart des Containers.

### 17.4 Spielablauf

1. Jeder Spieler bekommt eine aufgedeckte Startkarte (Jahr sichtbar) als Beginn seiner Zeitleiste. Die Reihenfolge der Spieler lost der Server beim Start aus.
2. Reihum ist ein Spieler **am Zug**. Der Server zieht eine Karte aus den gewählten Editionen (gespielte Karten nicht doppelt, nur Karten mit Apple-ID, siehe 17.6). Alle hören den Song.
3. Der Spieler am Zug legt die verdeckte Karte in seiner Zeitleiste an die Stelle, an der er das Jahr vermutet. Statt zu legen kann er 3 Chips abgeben („Karte kaufen“): Die Karte kommt dann ohne Anzweifeln an die richtige Stelle.
4. Nach dem Legen kommt ein eigener Schritt zum **Anzweifeln**: Die anderen können eine andere Lücke in der Zeitleiste des Spielers am Zug wählen (kostet einen Chip) oder „Kein Zweifel“ tippen. Wer keinen Chip hat, muss nicht entscheiden; hat keiner der anderen einen Chip, wird gleich aufgelöst (User-Entscheidung 23.10.2026, ersetzt „immer, aus Fairness auch ohne Chips“ vom 15.10.2026). Jede Lücke kann nur einer wählen; wer zuerst zweifelt, wählt zuerst. Der Schritt endet, wenn alle entschieden haben, der Spielleiter „Jetzt auflösen“ tippt oder die Frist (falls eingestellt) abläuft.
5. **Auflösen** zeigt allen Jahr, Titel, Interpret und Cover. Richtig gelegt → Karte bleibt beim Spieler am Zug. Falsch gelegt → sie geht an den ersten Anzweifler mit richtiger Lücke (wegen „gleiches Jahr“ können zwei Lücken richtig sein), sonst ist sie weg.
6. Optional: Wer Titel und Interpret nennt, bekommt einen Chip. Das läuft mündlich; der Spielleiter bestätigt per Tipp.
7. Wer zuerst die Zielzahl an Karten hat, gewinnt (geprüft am Ende jedes Zugs, auch für Anzweifler).

Die Werte aus 17.6 sind Einstellungen des Raums mit den dort genannten Standards.

### 17.5 Technik

- **Echtzeit über SignalR** im bestehenden ASP.NET-Core-Backend, im selben Container. Der Reverse Proxy davor muss WebSockets durchleiten.
- Der Server hält den Spielstand und entscheidet über richtig und falsch. Die Geräte zeigen nur an. Die Spielregeln stecken in einer reinen C#-Klasse ohne SignalR (Zeit über `TimeProvider`), damit sie sich mit xUnit vollständig testen lassen; der Hub reicht nur weiter.
- **Spoiler-Schutz:** Titel, Interpret und Jahr gehen erst beim Auflösen an die Geräte. Vorher bekommen sie nur die Apple-ID zum Abspielen. Wer schummeln will, kann die ID nachschlagen; für private Runden ist das hinnehmbar.
- Die Song-Zuordnungen (`overrides.json`, gültige ID über `EffectiveAppleId`) werden wiederverwendet. Der Server spricht weiterhin nie mit Apple, die Trefferbewertung bleibt nur in JS (8.2).
- **Ton auf dem iPhone:** iOS spielt nur nach einem Tipp. Ob ein Startsignal vom Server nach dem ersten Tipp ohne neuen Tipp abspielen darf, hängt davon ab, ob MusicKit sein Audio-Element wiederverwendet (nicht dokumentiert). Das wird in 10c zuerst auf dem iPhone geprüft. Die Raumeinstellung „Sofort abspielen“ (17.6) steuert das Verhalten: an → das Gerät spielt beim Startsignal selbst los; aus → beim Startsignal ist der Song schon vorbereitet (`queueSong`), und jedes Gerät zeigt einen großen Knopf „Mithören“. Verweigert ein Gerät den Start ohne Tipp, zeigt es denselben Knopf. Der Server wartet nicht auf das Gerät.

### 17.6 Entscheidungen (15.10.2026)

**Regeln und Standardwerte** (alles Einstellungen des Raums):

| Einstellung | Standard | Spielraum |
|---|---|---|
| Zielzahl (Startkarte zählt mit) | 10 | 5–15 |
| Zugfrist ab Songstart; wer bis dahin nicht gelegt hat, verliert die Karte (sie ist weg) | 90 s | aus oder frei 15–600 s (User 15.10.2026, vorher 60/90/120) |
| Frist zum Anzweifeln nach dem Legen | 15 s | aus oder 10–30 s (User 15.10.2026; ohne Frist endet der Schritt, wenn alle entschieden haben oder der Spielleiter auflöst) |
| Chips zu Beginn / höchstens | 2 / 5 | 0–5 / 3–10 |
| Anzweifeln | 1 Chip | — |
| Song überspringen (Spieler am Zug, neue Karte, Zug bleibt) | 1 Chip | — |
| Karte kaufen (Spieler am Zug, vor dem Legen) | 3 Chips | an/aus, Standard an |
| Bonus für Titel + Interpret | an, +1 Chip | an/aus |
| Sofort abspielen beim Startsignal (sonst Knopf „Mithören“ auf jedem Gerät, 17.5) | an | an/aus |
| Nur 30-Sekunden-Vorschau, auch wenn alle Apple Music haben (schwerer; ergänzt 15.10.2026) | aus | an/aus |

- **Gleiches Jahr:** Liegt eine Karte mit demselben Jahr daneben, zählen beide Seiten als richtig.
- **Bonus:** Nach dem Legen fragt das Spiel den Spieler am Zug „Kennst du Titel und Interpret?“ (Ja/Nein, seit 2026-10-20, vorher ein Knopf „Ich kenne …“); bei Ja sagt er es nach dem Anzweifeln an, und nach dem Auflösen bestätigt der Spielleiter per Tipp. Ist der Spielleiter selbst am Zug, bestätigt er sich selbst. Keine Texteingabe, kein Textabgleich auf dem Server. Mehr als das Höchstmaß an Chips gibt es nicht.

**Karten ohne Apple-ID:** Der Server zieht nur Karten, für die eine gültige Apple-ID feststeht; die anderen werden übersprungen. Neues Werkzeug „Karten vorbereiten“ im Einzelspiel (mit Admin-PIN, falls gesetzt): sucht für alle fehlenden Karten einer Edition mit `matching.js` und speichert Treffer per `PUT … source: "auto"`, gebremst, mit Fortschritt und Abbruch. Umgesetzt in 10a: Dialog „Karten vorbereiten“ unter der Editionsliste, Ablauf in `wwwroot/prepare.js` (300 ms Pause je Karte, nach Fehlern 5 s, nach 5 Fehlern in Folge Schluss; falsche oder fehlende PIN beendet den Lauf), Karten ohne Treffer werden als Kürzel-Nummer aufgelistet. Beim Eröffnen eines Raums steht je Edition „812 von 1.028 Karten spielbar“. Kein C#-Port der Bewertung; der Spielleiter bekommt keine Songdaten, und Zuordnungen entstehen weiterhin nur über die bestehenden, PIN-geschützten Endpunkte.

**Spielleiter-Rechte:** Spieler entfernen (auch in der Lobby), Zug überspringen (z. B. Spieler abwesend), Karte verwerfen (der Song spielt nicht; neue Karte, derselbe Spieler, kein Chip), jederzeit Chips geben oder nehmen (User-Wunsch 23.10.2026: nach einer Fehlbedienung oder für eigene Sonderregeln; 0 bis Höchstmaß), Spiel beenden. Ist der Spielleiter länger als 2 min getrennt, geht die Rolle an den nächsten verbundenen Spieler.

**Missbrauchsschutz** (Grenzen per Konfiguration `App:Rooms:*`):

- Raumcode aus 4 Zeichen, Alphabet ohne verwechselbare Zeichen (`ABCDEFGHJKLMNPQRSTUVWXYZ23456789`, 32⁴ ≈ 1 Mio.). Groß- und Kleinschreibung egal.
- Eröffnen kann jeder, ohne PIN. Höchstens 20 Räume gleichzeitig, 3 je IP.
- Beitritt: nach 10 unbekannten Codes je Minute und IP antwortet der Server mit 429 (Muster wie `PinAttemptLimiter`).
- Wiederbeitritts-Schlüssel mit 128 Bit Zufall, nur im Gerät (`localStorage`, Präfix `oz-`).
- Anzeigename 1–20 Zeichen, eindeutig im Raum; 2 bis 8 Spieler.
- Ein Raum endet nach 30 min ohne Aktivität, spätestens nach 6 h, sonst nach Spielende.

**Tisch-Ansicht und Ton am Tisch:** Entfällt (User-Entscheidung 17.10.2026: kein Anwendungsfall). Ursprünglich als Schritt 10f geplant: ein PC oder Fernseher als „Tisch“ (kein Spieler) mit Großanzeige aller Zeitleisten und der Raumeinstellung „Ton nur am Tisch“. Umgesetzt wurde davon nichts.

### 17.7 Schritte (jeder einzeln abnehmbar)

- **10a Karten vorbereiten:** Werkzeug im Einzelspiel (17.6), dazu `GET /api/editions` mit Anzahl der Karten mit Apple-ID. Unabhängig vom Multiplayer nützlich. Abnahme: Edition einmal vorbereiten, Zahl steigt, Einzelspiel unverändert.
- **10b Raum und Beitritt:** SignalR-Hub, Raum eröffnen (Editionen, Einstellungen aus 17.6), Code, Link `/r/{code}` und QR-Code, Lobby mit Namen, Wiederbeitritt nach Verbindungsverlust, Spieler entfernen, Rolle wandert, Grenzen und Ablauf aus 17.6, WebSockets in `docs/BETRIEB.md`. Abnahme: zwei Browser am PC und ein iPhone in einer Lobby, Neuladen behält den Platz.
- **10c Ziehen und Start:** Spiel starten, Startkarten, Reihenfolge, Server zieht (nur Karten mit Apple-ID, nicht doppelt), Startsignal, jedes Gerät bereitet vor und spielt; Raumeinstellung „Sofort abspielen“ (Standard an, sonst Knopf „Mithören“; Rückfall auf den Knopf, wenn ein Gerät den Start verweigert), iPhone-Test zum Start ohne Tipp (17.5). Karte verwerfen. Abnahme: alle hören denselben Song, niemand sieht vorher Titel oder Jahr.
- **10d Zeitleiste, Legen und Auflösen:** Zeitleiste je Spieler, Legen in eine Lücke, Zugfrist, Auflösen mit Jahr/Titel/Interpret/Cover, richtig/falsch, gleiches Jahr, nächster Zug, Zug überspringen, Sieg bei Zielzahl, Spiel beenden. Abnahme: ganzes Spiel ohne Chips bis zum Sieg.
- **10e Chips:** Anzweifeln als eigener Schritt (Frist optional) mit einmaligen Lücken, Karte an den richtigen Anzweifler, Song überspringen, Karte kaufen, Bonus mit Bestätigung, Höchstmaß. Abnahme: alle Chip-Fälle in einer Runde.
- **10f Tisch-Ansicht:** entfällt (User-Entscheidung 17.10.2026, siehe 17.6).
- **10g Abschluss:** `docs/TESTPLAN.md` um Multiplayer ergänzen, README und CLAUDE.md nachziehen, Testlauf auf dem Server hinter dem Reverse Proxy. Umgesetzt (17.10.2026): TESTPLAN Abschnitte 12–16 (Online-Spiel) und 17 (Checkliste für den Testlauf auf dem Server), README mit Kurzfassung; den Testlauf macht der User.

Tests in jedem Schritt: Spielregeln und Raumverwaltung mit xUnit (ohne Netz), Hub mit einem echten SignalR-Client gegen `WebApplicationFactory`, reine Frontend-Logik als node:test.

### 17.8 Umsetzung Raum und Beitritt (10b)

**Hub `/hub/rooms`** (SignalR, JSON). Jeder Aufruf antwortet mit `{ ok, errorCode?, error?, room?, you?, retryAfter? }`; `error` ist deutscher Klartext, `errorCode` eine feste Kennung (`invalid-name`, `name-taken`, `room-full`, `unknown-room`, `unknown-seat`, `too-many-rooms`, `too-many-rooms-ip`, `invalid-settings`, `invalid-editions`, `not-host`, `not-in-room`, `already-in-room`, `unknown-player`, `rate-limited`).

| Aufruf | Wirkung |
|---|---|
| `CreateRoom({ name, editions, settings })` | Raum eröffnen, Aufrufer wird Spielleiter. Editionen müssen existieren und zusammen mindestens eine spielbare Karte haben. Fehlende Einstellungen gelten mit Standard. |
| `JoinRoom(code, name)` | Beitreten (nur in der Lobby). Unbekannter Code zählt für die Bremse. |
| `Rejoin(code, key)` | Zurück auf den eigenen Platz. Ein zweites Fenster mit demselben Schlüssel übernimmt den Platz, das erste bekommt `Removed("elsewhere")`. |
| `LeaveRoom()` | Platz freigeben. Geht der Spielleiter, übernimmt sofort der nächste (verbundene) Spieler; der letzte Spieler beendet den Raum. |
| `KickPlayer(playerId)` | Nur Spielleiter, auch für getrennte Spieler. |

Ereignisse an die Geräte: `RoomUpdated(room)` an alle im Raum bei jeder Änderung (auch Trennen und Wiederkommen, Wechsel der Leitung), `RoomClosed(reason)` (`idle`, `lifetime`), `Removed(reason)` (`kicked`, `elsewhere`).

`room` enthält `code`, `state` (`lobby`), `hostId`, `editions`, `settings`, `players` (`id`, `name`, `connected`, `isHost`), `minPlayers`, `maxPlayers`, nie Schlüssel. `you` = `{ playerId, key }`; `key` sind 128 Bit Zufall (Base64url), gespeichert nur im Gerät unter `oz-room` zusammen mit dem Code. Getrennte Spieler behalten ihren Platz (und ihren Namen), bis der Raum endet oder der Spielleiter sie entfernt.

**Frontend:** Knopf „Online mit anderen spielen“ öffnet den Dialog (Name, Beitreten per Code, Eröffnen mit Editionen und „Regeln anpassen“). Im Raum ersetzt die Lobby die Einzelspiel-Ansicht: Code groß auf dem Ticket, QR-Code und Link (Teilen bzw. Kopieren), Spieler mit Spielleitung und „getrennt“, für den Spielleiter „Entfernen“, Editionen, Regeln, „Raum verlassen“. Beim Laden und nach jedem Wiederverbinden tritt das Gerät mit dem gespeicherten Schlüssel automatisch wieder bei; `/r/{code}` öffnet den Dialog mit dem Code. Die Einstellungen werden in 10b nur gespeichert und angezeigt.

### 17.9 Umsetzung Ziehen und Start (10c)

**Hub:** `StartGame()` (nur Spielleiter, nur in der Lobby, ab 2 Spielern; Fehler `not-host`, `game-running`, `not-enough-players`, `not-enough-cards`) und `DiscardCard()` (nur Spielleiter; `not-playing`, ab 10d vor dem Legen, sonst `wrong-phase`; ein leerer Stapel beendet das Spiel). Nach dem Start antwortet `JoinRoom` mit `game-running`; `Rejoin` geht weiter. Ein eigenes Startsignal-Ereignis gibt es nicht: `RoomUpdated` trägt den Spielstand, und eine neue Ziehungsnummer ist das Startsignal.

**`room`** bekommt `state` = `lobby` | `playing`, `serverTime` (Unix-ms, Notbehelf zum Abgleich der Geräteuhr bis zur ersten Messung über `ServerTime()`) und `game`:

- `order`: Spieler-Ids in der ausgelosten Reihenfolge, `turn`: wer am Zug ist, `cardsLeft`.
- `startCards`: je Spieler `{ playerId, edition, number, year, title, artist }`. Startkarten sind aufgedeckt. Seit 10d ersetzt durch `timelines` (17.10); die Startkarte ist die erste Karte der Zeitleiste.
- `draw`: `{ seq, playerId, edition, card, appleId, startsAt }` oder `null` (Stapel leer). **Nur das** geht vor dem Auflösen an die Geräte, nie Titel, Interpret oder Jahr (Hub-Test prüft die rohen Nachrichten). `startsAt` = Ziehzeit + `App:Rooms:PlayLead` (2 s).

**Ablauf auf dem Server:** `Rooms/Game.cs` (reine Klasse, `TimeProvider`, Zufall über `IGameRandom`, im Betrieb kryptografisch). Der Stapel (`GameDeck.Build`) entsteht beim Start aus den Editionen des Raums: nur Karten mit gültiger Apple-ID (`EffectiveAppleId`), derselbe Song aus zwei Editionen nur einmal. Gezogene Karten verlassen den Stapel, also kommt im Raum keine Karte zweimal. Reihenfolge per Fisher-Yates, dann je Spieler eine Startkarte, dann die erste Karte für den ersten Spieler. Verwerfen: neue Karte, derselbe Spieler. Verlässt der Spieler am Zug den Raum oder wird entfernt, ist der Nächste dran und bekommt eine neue Karte. `NextTurn` (der Nächste zieht) steckt schon in der Klasse; der Hub ruft es ab 10d nach dem Auflösen auf.

**Gerät:** Neue `seq` → laufenden Song stoppen, neuen vorbereiten (`queueSong`). Mit „Sofort abspielen“ startet das Gerät zum Zeitpunkt `startsAt` (Geräteuhr abgeglichen, siehe unten; wer später fertig ist, startet sofort) ohne Tipp. Lehnt `play()` ab oder kommt nach 6 s kein Ton, hält das Gerät an und zeigt den Knopf „Mithören“. Ohne „Sofort abspielen“ und bei einem Start, der mehr als 10 s zurückliegt (Neuladen, Wiederbeitritt), gibt es gleich den Knopf. **Vorschau für alle:** Jedes Gerät meldet per `SetFullSongs(bool)`, ob es bei Apple Music angemeldet ist (beim Betreten des Raums, nach `setupMusic` und bei jedem Wechsel der Anmeldung). Bis zur Meldung gilt „nur Vorschau“. `room.previewOnly` ist wahr, wenn die Raumeinstellung „Nur 30-Sekunden-Vorschau“ (`settings.alwaysPreview`) an ist oder sobald ein Spieler (auch ein getrennter) nicht gemeldet hat, ganze Songs zu können; `players[].fullSongs` zeigt es je Spieler („nur Vorschau“ in der Liste, Hinweis mit Namen unter der Liste). Das Gerät setzt `previewOnly` von MusicKit in der Lobby sofort, im Spiel erst beim nächsten Song; ein laufender Song behält seinen Modus. **Uhrabgleich** (Befund aus der 10e-Abnahme, 16.10.2026): Der Hub liefert mit `ServerTime()` seine Uhr in Unix-ms. Das Gerät misst beim Betreten des Raums dreimal, danach alle 20 s, rechnet wie NTP mit der Mitte zwischen Senden und Empfang und nimmt von den letzten 8 Messungen die mit dem kürzesten Umlauf. Bis zur ersten Messung gilt `serverTime` des letzten Stands; der allein reicht nicht, weil ein beschäftigtes Gerät (Autoplay, MusicKit lädt) den Stand Sekunden zu spät liest und seine Restzeit dann um genau so viel danebenläge. So zeigen alle Geräte dieselbe Restzeit wie der Server, und die Frist hängt nur am Ton beim Spieler am Zug. Anzeige im Spiel: wer am Zug ist, Ticket mit Edition und Nummer, Wiedergabe-Steuerung, für den Spielleiter „Karte verwerfen“, in der Spielerliste die Startkarten in Spielreihenfolge.

**Gemeinsame Wiedergabe** (User-Entscheidung 16.10.2026, damit alle möglichst gleichzeitig hören; ersetzt das freie Abspielen je Gerät): Der Server führt je Ziehung `game.playback` = `{ playing, startsAt, position }` (läuft seit `startsAt` Serverzeit bzw. steht bei `position` ms; keine Songdaten, nach Spielende `null`). **Nur der Spieler am Zug** startet und pausiert ihn für alle (Hub `PlaySong(position)`, `PauseSong(position)`, sonst `only-turn-plays`), auch der Spielleiter nicht; „Von vorn“ gibt es seit v.53 auch im Raum (20.6). Er meldet „Play“ erst, wenn sein eigener Ton läuft (das iPhone braucht nach dem Tipp 2–3 s), und „Pause“ mit seiner Stelle. Nach dem Ende spielt Play von vorn. Ein neuer Song startet **von selbst** zum Startsignal, wenn die Raumeinstellung „Song startet von selbst“ an ist **und** das Gerät des Spielers am Zug Autoplay kann (`room.autoStart`, je Ziehung; User-Entscheidung 16.10.2026, vorher mussten es alle Geräte können); sonst wartet er auf dessen Play. Geräte anderer Spieler ohne Autoplay steigen per „Mithören“ ein. Jedes Gerät meldet per `SetAutoplay` (`players[].autoplay`), ob es Autoplay kann: erst nach dem ersten Tipp auf die Seite seit dem Laden (Beitreten, Spiel starten, irgendein Knopf; dabei lädt MusicKits undokumentiertes `deferPlayback()` seine Audio-Elemente im Tipp vor, dazu ein stummer Ton) und nur bis zur nächsten Verweigerung; der nächste Tipp danach („Mithören“, Play, irgendein Knopf) schaltet neu frei (User-Befund 2026-10-20: vorher galt die Verweigerung bis zum Neuladen, und ein iPhone, das nach dem Neuladen oder aus dem Hintergrund einmal verweigert hatte, startete am Zug nie mehr von selbst). Die Regel gilt für alle Geräte gleich, gemerkt wird nichts (das frühere `oz-autoplay-refused` wird beim Laden gelöscht); ohne Meldung gilt „kein Autoplay“. Die anderen Geräte folgen dem Stand: Läuft er, steigen sie an der gemeinsamen Stelle ein (Start ohne Tipp, verweigert iOS das, Knopf „Mithören“; beides springt nach dem Start an die Stelle), steht er, halten sie an („Ben hat pausiert.“). Ein Gerät, das seit dem Laden noch nicht getippt hat (Neuladen, Rückkehr in den Raum), versucht den Start ohne Tipp gar nicht erst (ebenso eines, das seit seinem letzten Tipp schon verweigert hat), sondern zeigt als Mitspieler gleich „Mithören“ (User-Befund 16.10.2026): Läuft der Song, steigt es damit ein; steht er, schaltet der Tipp nur frei, und das Gerät startet beim Play des Spielers am Zug von selbst mit. Danach meldet es wieder Autoplay. Abgeglichen wird nur beim Start, nicht laufend (User-Entscheidung). MusicKits eigener Fehlerdialog ist beim Start ohne Tipp aus (undokumentiert `_playbackErrorDialog`), sonst meldet das iPhone „The request is not allowed …“.

### 17.10 Umsetzung Zeitleiste, Legen und Auflösen (10d)

**Zug in Phasen** (`game.phase`): `guess` (Song läuft, der Spieler am Zug legt) → `reveal` (aufgelöst, der Song läuft weiter) → nächster Zug. Das Spiel endet in `over`. Seit 10e liegt der Schritt `challenge` (Anzweifeln) zwischen `guess` und `reveal` (17.11).

**Hub** (Antwort und Fehlerkennungen wie 17.8, neu: `not-your-turn`, `wrong-phase`, `invalid-gap`):

| Aufruf | Wer, wann | Wirkung |
|---|---|---|
| `SelectGap(gap)` | Spieler am Zug, `guess` | Gewählte, noch nicht gelegte Lücke (`null` = keine) für alle sichtbar machen (User-Wunsch 15.10.2026: alle sehen die Überlegungen). Steht in `game.selection`, verfällt beim Legen und bei jeder neuen Karte. |
| `PlaceCard(gap)` | Spieler am Zug, `guess` | Karte in Lücke `gap` der eigenen Zeitleiste (0 = vor der ersten Karte, Anzahl = nach der letzten). Der Server prüft und löst sofort auf. |
| `NextTurn()` | wer gerade gelegt hat oder Spielleiter, `reveal` | Der Nächste zieht; neue Ziehung = Startsignal (17.9). User-Entscheidung 15.10.2026: Knopf „Nächster Zug“ statt automatischer Pause, damit Zeit zum Lesen und Reden bleibt. Nach dem 10d-Test: tippen darf, wer gelegt hat (vorher der Nächste). |
| `SkipTurn()` | Spielleiter, `guess` | Die Karte ist weg, ohne Auflösung; der Nächste zieht. |
| `EndGame()` | Spielleiter, nicht `over` | `over` ohne Sieger. |
| `BackToLobby()` | Spielleiter, `over` | Spiel verwerfen, `state` = `lobby`; Beitreten und ein neues Spiel gehen wieder. |

**Regeln** (`Rooms/Game.cs`): Richtig, wenn die linke Nachbarkarte nicht später und die rechte nicht früher ist; ein gleiches Jahr daneben zählt also auf beiden Seiten. Richtig → die Karte wird an der Lücke eingefügt (die Zeitleiste bleibt aufsteigend), falsch → sie ist weg. Zugfrist: `turnSeconds` ab dem Ton beim Spieler am Zug (aus bei 0). Sein Gerät meldet den Ton per Hub `SongHeard(seq)` (`Game.Heard`, nur die erste Meldung je Ziehung zählt); Vorbereiten, ein verweigerter Autostart oder „Mithören“ kosten also keine Zeit (User-Befund beim 10d-Test: die Frist lief, bevor Musik kam). Bis dahin ist `deadline` leer und alle sehen „Die Zugfrist startet, sobald der Song (bei Ben) läuft.“ Hängt der Ton ganz, überspringt der Spielleiter den Zug; `RoomManager.Sweep` löst eine abgelaufene Frist auf (`outcome` = `timeout`, die Karte ist weg, der Song wird trotzdem gezeigt). Der `RoomSweeper` läuft dafür jede Sekunde. Sieg: Wer nach richtigem Legen die Zielzahl erreicht (Startkarte zählt mit), gewinnt sofort (`reason` = `target`). Leerer Stapel beim Ziehen: `reason` = `deck-empty`, Sieger sind alle mit den meisten Karten. Verlässt der Spieler am Zug den Raum nach dem Auflösen, tippt der Spielleiter „Nächster Zug“, und es geht beim Spieler nach ihm weiter. Gespielt wird mit dem Spieljahr der Karte (`Card.PlayYear`, siehe `yearFrom` in 4.1).

**`room.game`** zusätzlich: `phase`, `timelines` (`[{ playerId, cards: [{ edition, number, year, title, artist }] }]`, aufgedeckt), `deadline` (Unix-ms, nur in `guess` mit Zugfrist und erst nach `SongHeard`), `selection` (Lücke, an der der Spieler am Zug überlegt, nur in `guess`), `reveal` und `result` (`{ reason, winners }`, nur in `over`). **`reveal`** ist ein eigenes Objekt neben `draw`: `{ seq, playerId, edition, card, appleId, year, title, artist, gap, outcome }` mit `outcome` = `correct` | `wrong` | `timeout` (`gap` dann `null`). Erst hier stehen Jahr, Titel und Interpret der gezogenen Karte. `draw` bleibt unverändert und während `reveal` stehen (der Song läuft weiter). Der Hub-Test prüft über ein ganzes Spiel: Jahr, Titel und Interpret stehen nur unter `timelines` und `reveal`, und von der gezogenen Karte steht nichts in einer Nachricht, solange sie nicht aufgelöst ist.

**Gerät:** Der Spieler am Zug sieht seine Zeitleiste mit Lücken-Knöpfen („Hier: zwischen 1975 und 1983“); Antippen wählt (und meldet die Wahl per `SelectGap`), „Karte legen: …“ legt. Die anderen sehen „Ben überlegt: zwischen 1975 und 1983.“ (vorher „Ben überlegt noch.“) und in Bens Zeitleiste die gestrichelte Markierung „Ben überlegt hier“. Zugfrist im Formular „Regeln anpassen“: Häkchen „Zugfrist“ und Sekundenfeld (15–600); ein ungültiger Wert wird gemeldet, nicht still ersetzt. Restzeit für alle als großer Countdown unter „… ist am Zug“ (Ziffern, darunter „zum Legen“ bzw. „für Ben“, Balken; beim Scrollen oben angeheftet). Die letzten 10 s rot und größer, die letzten 5 s pulsierend; wer gerade entscheiden muss, bekommt zusätzlich Rahmen und Leuchten (ohne Bewegung bei „Bewegung reduzieren“). Die Auflösung nutzt den Block aus dem Einzelspiel (im Raum in den Spielbereich umgehängt): Jahr, Titel und Interpret vom Server, Cover und Albumdaten von Apple über die Apple-ID, Werk und Titelbild nur aus der Edition (`workImage`), darüber ein Satz zum Ergebnis; „Falscher Song?“ gibt es im Raum nicht. „Nächster Zug“ sehen, wer gerade gelegt hat, und der Spielleiter, die anderen einen Hinweis. Die Spielerliste zeigt alle Zeitleisten mit „3 von 10 Karten“, die gerade richtig gelegte Karte hervorgehoben. Spielende: Siegertext über dem Ticket, Liste „Ergebnis“ mit dem Sieger oben, für den Spielleiter „Zurück in die Lobby“, für alle „Raum verlassen“.

### 17.11 Umsetzung Chips (10e)

**Zug in Phasen:** `guess` → (`bonus`, nur mit der Bonus-Regel, siehe unten) → `challenge` → (`announce`, nur nach „Ja“ auf die Bonus-Frage) → `reveal`. `PlaceCard` löst nicht mehr sofort auf, sondern öffnet den Schritt `challenge`; hat keiner der anderen einen Chip, wird sofort aufgelöst (User-Entscheidung 23.10.2026, ersetzt „immer, auch ohne Chips“ vom 15.10.2026). Ohne Anzweifeln lösen nur „Karte kaufen“ (`outcome` = `bought`) und eine abgelaufene Zugfrist (`timeout`, gelegt ist ja nichts) auf. Der Schritt endet,
- sobald alle anderen Spieler mit mindestens einem Chip angezweifelt oder „Kein Zweifel“ getippt haben (wer keinen Chip hat, muss nicht entscheiden und sieht keine Knöpfe dafür),
- wenn der Spielleiter „Jetzt auflösen“ tippt (etwa wenn jemand nicht reagiert oder getrennt ist), oder
- wenn die Frist zum Anzweifeln abläuft (`challengeSeconds` ab dem Legen, nicht ab Ton; 0 = ohne Frist). `RoomManager.Sweep` löst dann auf wie bei der Zugfrist.

Die Zugfrist gilt nur in `guess`; nach dem Legen läuft nur noch die Frist zum Anzweifeln. `game.deadline` ist in `challenge` deren Ende.

**Hub** (neue Fehlerkennungen: `no-chips`, `gap-taken`, `already-decided`, `own-card`, `rule-off`, `no-bonus`):

| Aufruf | Wer, wann | Wirkung |
|---|---|---|
| `ChallengeCard(gap)` | alle außer dem Spieler am Zug, `challenge`, ≥ 1 Chip, noch nicht entschieden | Lücke in der Zeitleiste des Spielers am Zug anzweifeln. Nicht die gelegte, keine schon gewählte (`gap-taken`). Der Chip ist sofort weg. Reihenfolge = Eingang beim Server (ein Lock). |
| `PassChallenge()` | wie oben, ohne Chip | „Kein Zweifel“. |
| `ResolveChallenges()` | Spielleiter, `challenge` | Sofort auflösen. |
| `SkipSong()` | Spieler am Zug, `guess`, ≥ 1 Chip | Neue Karte, der Zug bleibt; die Zugfrist startet mit dem neuen Ton neu. Ein angesagter Bonus verfällt mit der alten Karte. |
| `BuyCard()` | Spieler am Zug, `guess`, Regel an, ≥ 3 Chips | Karte sortiert in die eigene Zeitleiste (hinter Karten gleichen Jahres), auflösen ohne Anzweifeln. |
| `AnswerBonus(bool)` | Spieler am Zug (Ja/Nein) oder Spielleiter (nur Nein = „Ohne Bonus weiter“), `bonus` | Antwort auf „Kennst du Titel und Interpret?“. Ja → `bonus` = `claimed`, vor dem Auflösen kommt der Schritt `announce`. Danach weiter mit `challenge` (nach dem Legen) bzw. dem Auflösen (nach dem Kauf). |
| `EndAnnouncement()` | Spieler am Zug oder Spielleiter, `announce` | Ansage fertig: jetzt wird aufgelöst. |
| `ConfirmBonus(bool)` | Spielleiter, `reveal`, nach „Ja“ auf die Bonus-Frage | Bestätigt: +1 Chip, nie über das Höchstmaß. Wer bis „Nächster Zug“ nicht entscheidet, lässt den Bonus verfallen. |
| `AdjustChips(playerId, delta)` | Spielleiter, jede Phase außer `over` | Chips geben (`delta` > 0) oder nehmen (User-Wunsch 23.10.2026). Ergebnis muss zwischen 0 und dem Höchstmaß liegen, sonst `chip-limit`. Beim Anzweifeln: Wer dadurch keinen Chip mehr hat, muss nicht mehr entscheiden (haben dann alle entschieden, wird aufgelöst); wer einen bekommt, darf noch. Gerät: „−“/„+“ neben jedem Spieler in der Spielerliste, nur beim Spielleiter. |

**Auflösen nach dem Anzweifeln:** Richtig gelegt → die Karte bleibt beim Spieler am Zug, die Anzweifler haben ihren Chip verloren. Falsch gelegt → die Karte geht an den ersten Anzweifler mit richtiger Lücke und kommt sortiert in **seine** Zeitleiste; ohne richtigen Anzweifler ist sie weg. Wer die Karte bekommt und damit die Zielzahl erreicht, gewinnt. Verlässt der Spieler am Zug während `challenge` das Spiel, bekommen die Anzweifler ihre Chips zurück und der Nächste zieht. Geht ein Anzweifler, zählt sein Zweifel nicht mehr (der Chip ist mit ihm weg); haben dann alle anderen entschieden, wird aufgelöst.

**`room.game`** zusätzlich: je Zeitleiste `chips`; `placedGap` (nur `challenge`; die Karte steht noch nicht in der Zeitleiste), `challenges` (`[{ playerId, gap }]`, nur `challenge`), `passed` (Spieler-Ids, nur `challenge`), `bonus` (`null` | `claimed` | `confirmed` | `rejected`). `reveal` zusätzlich: `takenBy` (wer die Karte bekommen hat, `null` = weg) und `challenges` (`[{ playerId, gap, correct }]`). `draw` bleibt unverändert; in `challenge` steht nirgends etwas über den gezogenen Song (Hub-Test über alle Chip-Fälle mit `Spoilers.AssertNone`).

**Gerät:** Der Spieler am Zug sieht vor dem Legen „Du hast 2 Chips.“ mit „Song überspringen (1 Chip)“ und „Karte kaufen (3 Chips)“ (nur mit der Regel); Knöpfe ohne genug Chips sind gesperrt. Der Countdown oben zeigt „zum Anzweifeln“ (wer noch entscheiden muss, am lautesten), „bis zur Auflösung“ (schon entschieden) bzw. „Die anderen zweifeln an“ (Spieler am Zug). Im Schritt Anzweifeln sehen alle die Zeitleiste des Spielers am Zug mit „Ben hat hier gelegt“, vergebenen Lücken („Cleo zweifelt hier an“) und, wer darf, freien Lücken zum Wählen; „Anzweifeln: vor 1985 (1 Chip)“ schickt ab, „Kein Zweifel“ verzichtet. Darunter „Noch unentschieden: …“, für den Spielleiter „Jetzt auflösen“. Die Auflösung nennt das Ergebnis mit Anzweifler bzw. Kauf; die Karte ist in der Zeitleiste dessen hervorgehoben, der sie bekommen hat. **Bonus-Frage als eigener Schritt** (User-Entscheidung 2026-10-20, ersetzt den Knopf „Ich kenne Titel und Interpret“): Mit der Bonus-Regel kommt nach `PlaceCard` bzw. `BuyCard` die Phase `bonus`. Der Spieler am Zug sieht den Kasten „Kennst du Titel und Interpret?“ mit „Ja“ / „Nein“ (Hinweis: „Bei Ja sagst du es nach dem Anzweifeln laut an. Stimmt es, gibt es einen Chip.“), die anderen „Kennt Ben Titel und Interpret?“, der Spielleiter zusätzlich „Ohne Bonus weiter“ (mit Rückfrage; für den Fall, dass niemand antwortet). Ohne Frist (`deadline` = `null`); die Frist zum Anzweifeln beginnt erst nach der Antwort. `placedGap` steht schon im Stand, `challenges`/`passed` sind leer; Anzweifeln, „Jetzt auflösen“ und alles andere außer `AnswerBonus` sind gesperrt (`wrong-phase`). Eine abgelaufene Zugfrist fragt nicht (gelegt ist nichts), sie löst wie ohne Bonus auf. Geht der Spieler am Zug während der Frage, zieht der Nächste. Ohne Bonus-Regel gibt es den Schritt nicht. **Ansage als eigener Schritt** (User-Entscheidung 16.10.2026, damit der Spieler in Ruhe ansagen kann): Nach „Ja“ kommt **nach dem Anzweifeln, direkt vor dem Auflösen** die Phase `announce`; nach „Nein“ wird wie bisher sofort aufgelöst. Die Ansage kommt nach dem Anzweifeln, damit Titel und Interpret den Anzweiflern nicht helfen. `announce` folgt auf jedes Auflösen nach „Ja“ (alle entschieden, „Jetzt auflösen“, Frist zum Anzweifeln um, Karte gekauft) und hat keine Frist (`game.deadline` = `null`). Die Karte steht noch in keiner Zeitleiste, `reveal` fehlt; `placedGap`/`challenges`/`passed` bleiben im Stand. Alles außer `EndAnnouncement` ist gesperrt (`wrong-phase`). „Ansage fertig“ (Spieler am Zug) bzw. „Ansage beenden“ (Spielleiter) löst auf, so wie es vor der Ansage feststand. Geht in der Ansage ein Anzweifler, zählt sein Zweifel nicht; geht der Spieler am Zug, zieht der Nächste. Gerät: großer Kasten „Sag jetzt Titel und Interpret laut an.“ bzw. „Ben sagt jetzt Titel und Interpret an.“; beim Anzweifeln steht davor „Du sagst Titel und Interpret nach dem Anzweifeln an.“ bzw. „Ben sagt nach dem Anzweifeln … an.“ Die Bonus-Frage mit „Bonus bestätigen“ / „Ablehnen“ steht für den Spielleiter unter Titel und Interpret, alle anderen sehen nur den Hinweis. Die Spielerliste zeigt die Chips je Spieler. Im Formular „Regeln anpassen“ gibt es für die Frist zum Anzweifeln „ohne Frist“.

**Bonus je Edition** (User-Entscheidung 18.10.2026): Was man ansagen muss, richtet sich nach der Edition der gezogenen Karte (`bonusText`, Abschnitt 4.1, gefunden über `draw.edition`, nach dem Auflösen `reveal.edition`). „Titel und Interpret“ in den Texten oben steht für diesen Text: Bonus-Frage („Kennst du Interpret und Film/Serie?“), Hinweis, Kasten in der Ansage und die Frage an den Spielleiter („Hat Ben Interpret und Film/Serie richtig angesagt?“). Kennt das Gerät die Edition nicht, gilt der Standardtext. Der Server braucht den Text nicht (kein Textabgleich, `draw` bleibt unverändert); er kommt mit `/api/editions`. Beim Bestätigen bleibt der Auflösen-Block, wie er ist (Werk und Interpret stehen dort schon). Gemischte Editionen im Raum: Der Text gilt je Karte. Nur die Regelzeile der Lobby fasst zusammen: ein gemeinsamer Text → „Bonus-Chip für Titel und Interpret“, verschiedene → „Bonus-Chip für Titel und Interpret bzw. Interpret und Film/Serie (je nach Edition)“, jeder Text einmal.

## 18. Eigene Musikdateien (Meilenstein 11, nach Version 1)

Entschieden am 17.10.2026 (Grundsatzentscheidung, Idee vom 15.10.2026; überarbeitet am selben Tag nach Rückmeldung des Users). Neben Apple Music kann der Server eigene MP3-Dateien ausliefern. **Gibt es zu einer Karte eine Datei, wird immer die Datei gespielt; Apple Music ist nur noch der Rückfall.** Spotify und YouTube bleiben verworfen (Abschnitt 2).

### 18.1 Rechte und Zugang

- Die Dateien besorgt und verantwortet der Betreiber des Servers (Privatkopien eigener CDs, DRM-freie Käufe; Downloads aus Apple Music sind DRM-geschützt und taugen nicht). **Musikdateien und daraus gewonnene Cover kommen nie ins Repository und nie ins Image**, nur in Ordner auf dem Server (18.4). `.gitignore` und `.dockerignore` schließen `*.mp3` aus.
- Weil jeder ohne PIN einen Raum eröffnen kann, wären die Dateien ohne Sperre für jeden im Internet hörbar (öffentliche Zugänglichmachung, über das private Spiel hinaus). Deshalb gibt es einen **Musik-Code** `App:MusicCode`, getrennt von der Admin-PIN (wer Musik hören darf, darf nicht automatisch Zuordnungen ändern). Der Code ist frei wählbarer Text: Buchstaben, Ziffern und Sonderzeichen sind erlaubt (User-Wunsch 17.10.2026), Groß- und Kleinschreibung zählt, Leerzeichen am Rand werden ignoriert. Das Eingabefeld der App ist deshalb ein normales Textfeld ohne Ziffernblock. Leer heißt: Dateien sind gesperrt (nicht: offen), alle Karten laufen über Apple; gibt es dann Karten mit Datei, steht beim Start eine Warnung im Log.
- Wer den Code einmal eingibt (`POST /api/music/unlock`), bekommt ein Cookie (HttpOnly, Secure hinter HTTPS, SameSite=Strict, signiert über ASP.NET Data Protection, 180 Tage, Name `oz-music-access`, Pfad `/`, damit es auch beim Raum-Hub `/hub/rooms` ankommt; das erste Cookie `oz-music` unter `/api` aus 11a/11b erreichte den Hub nicht und wird beim Freischalten gelöscht). Ein Cookie statt Header, weil ein `<audio>`-Element keine eigenen Header schickt. Die Schlüssel der Data Protection liegen unter `{App:DataPath}/keys`, damit das Cookie einen Neustart des Containers übersteht. Falsche Codes bremst eine Sperre wie `PinAttemptLimiter` (5 in 15 min je IP).
- **Ohne Cookie** gilt eine Karte mit Datei so, als hätte sie keine: Sie läuft über Apple, falls sie eine Apple-ID hat, sonst ist sie nicht spielbar. Das Gerät zeigt dann einen Hinweis mit Eingabe des Musik-Codes (`askDialog`, kein `prompt()`).
- **Raum:** Ob ein Raum Dateien spielt, entscheidet das Musik-Cookie dessen, der ihn eröffnet (`room.files`, in der Lobby angezeigt: „Mit eigenen Musikdateien“ bzw. „Nur Apple Music – Musik-Code fehlt“). Mitspieler brauchen den Code nicht; sie sind vom Spielleiter eingeladen, und ihr Zugriff gilt nur für die jeweils aktuelle Ziehung (18.6). Wandert die Spielleitung, bleibt `room.files`, wie es beim Eröffnen war.

### 18.2 Datei zuerst, Apple als Rückfall (je Karte)

- Jede Karte jeder Edition kann eine Datei haben (Feld `audio`, 18.3). Kein Feld `source` an der Edition; Editionen mit und ohne Dateien sowie gemischte Editionen funktionieren gleich.
- **Reihenfolge je Karte:** Datei vorhanden (und Zugriff, 18.1) → Datei. Sonst gültige Apple-ID (`EffectiveAppleId`) → Apple Music wie bisher. Sonst nicht spielbar.
- Für Karten, die über die Datei laufen, entfallen Apple-Anmeldung, Katalogsuche und „Falscher Song?“. Zuordnungen und Apple-Suche bleiben für den Rückfall bestehen; „Karten vorbereiten“ sucht Apple-IDs nur noch für Karten ohne Datei (18.7).
- `/api/editions` meldet zusätzlich zu `playableCount` (jetzt: Datei oder Apple-ID) die Zahl `fileCount` (Karten mit vorhandener Datei); die Raum-Eröffnung zeigt je Edition „900 von 1.028 Karten spielbar (300 als Datei)“. `GameDeck.Build` nimmt eine Karte, wenn sie im Raum spielbar ist (mit `room.files` auch über die Datei); derselbe Song aus zwei Editionen nur einmal (gleiche Apple-ID oder gleiche Datei).

### 18.3 Zuordnung und Validierung

- Eine Karte nennt ihre Datei im Feld `audio`, z. B. `"audio": "Hans Zimmer - Time.mp3"`, relativ zum Ordner `{App:AudioPath}/{slug}/`. Unterordner sind erlaubt (`"cd1/07.mp3"`). Originale Dateinamen gehen also; sie verlassen den Server nie (18.5). Eine Zuordnung über die Kartennummer ohne Feld gibt es nicht. `audio` und `appleId` dürfen beide gesetzt sein (die ID ist dann der Rückfall).
- Fehler (Edition wird übersprungen, 4.2): `audio` absolut, mit `..`, mit `\` oder ohne Endung `.mp3`, zwei Karten derselben Edition mit derselben Datei.
- Datei fehlt: **kein** Fehler, nur eine Warnung je Edition mit Anzahl und den ersten Kartennummern; die Karte fällt auf Apple zurück. Der Dateiabgleich passiert einmal beim Start (Dauer und Tag-Bereiche, 18.5); neue Dateien gelten nach einem Neustart, wie neue Editionen.
- `audio`-Felder in Standard-Editionen (`data/editions/`) sind erlaubt; auf Servern ohne die Dateien fällt die Karte still auf Apple zurück. Ob und wann die vorhandenen Editionsdateien `audio`-Felder bekommen, entscheidet der User (Editionsdateien nicht ungefragt ändern).

### 18.4 Ablage und Format

- Ordner `App:AudioPath`, im Image `/data/audio` (Unterordner des Daten-Volumes); Compose bindet einen Server-Ordner schreibgeschützt ein (wie `editions-custom`, Abschnitt 4.5), Kubernetes nutzt einen Unterordner im vorhandenen hostPath. Leer konfiguriert oder nicht vorhanden: keine Dateien, alle Karten über Apple, nur Info im Log.
- **Nur MP3** (läuft in jedem Browser, auch auf dem iPhone). Empfehlung für die Doku: 128 kbit/s, das reicht fürs Raten. Andere Formate (M4A, FLAC …) wandelt der Betreiber vorher selbst um; im Image gibt es kein ffmpeg.
- **Cover-Dateien** neben der MP3: gleicher Name mit `.jpg` oder `.png` (`Hans Zimmer - Time.jpg`), Vorrang `.jpg`. Aus Tags gewonnene Cover (18.7) liegen beschreibbar unter `{App:DataPath}/covers/{slug}/{card}.{jpg|png}`, weil der Musikordner schreibgeschützt ist.
- Speicher: bei 128 kbit/s etwa 1 MB je Minute, ein Song rund 3,5 MB; eine Edition mit 1.000 Karten rund 3,5 GB (bei 192 kbit/s rund 5 GB).

### 18.5 Spoiler-Schutz

- **Keine Tags an die Geräte:** Der Server überspringt beim Ausliefern ID3v2 am Dateianfang (samt Footer) sowie ID3v1 und APEv2 am Ende und liefert nur die MPEG-Daten dazwischen. Die Dateien auf dem Server bleiben unverändert. Titel, Interpret und Cover aus den Tags kommen damit weder in den Browser noch auf den Sperrbildschirm. Bereiche und Dauer (aus dem Xing/Info- bzw. VBRI-Kopf, sonst aus der Bitrate des ersten Frames; Frames zu zählen hieße, beim Start jede Datei ganz zu lesen) ermittelt der Server beim Start und hält sie im Speicher.
- **Keine sprechenden Adressen:** Der Dateiname geht nie an ein Gerät. Im Einzelspiel lautet die Adresse `/api/editions/{slug}/cards/{card}/audio` (die Nummer steht ohnehin auf der gedruckten Karte), im Raum enthält sie nur einen Zufallswert je Ziehung (18.6). Cover analog unter `…/cover` (Einzelspiel) bzw. `/api/rooms/audio/{token}/cover`, im Raum erst ab dem Auflösen abrufbar (vorher 404).
- **Antwort:** `Content-Type: audio/mpeg`, kein `Content-Disposition` mit Namen, `Cache-Control: no-store` (wie alle `/api`-Antworten), Range-Anfragen mit 206 (Safari spielt sonst nicht). Der Service Worker cacht `/api/*` ohnehin nie.
- **Sperrbildschirm:** Ohne MusicKit gehört die Media Session der App allein; dort steht zuverlässig nur „Kino & Serie · 0042 / Ohrenzeuge“ (8.3, für Datei-Karten kein Best-effort mehr).
- Grenze wie bei Apple (17.5): Wer schummeln will, schlägt die Kartennummer in `/api/editions/{slug}/cards` nach. Für private Runden hinnehmbar.

### 18.6 Wiedergabe

- **Abspieler:** ein einziges `<audio>`-Element der App statt MusicKit, für Datei-Karten im Einzelspiel und im Raum. Es wird beim ersten Tipp seit dem Laden freigeschaltet (im Tipp kurz stumm abgespielt) und danach für jeden Song wiederverwendet (neue Quelle, `play()`); so darf iOS auch ohne neuen Tipp starten. Das ist dokumentiertes Safari-Verhalten und ersetzt für Datei-Karten die undokumentierten MusicKit-Kniffe (`deferPlayback`, `_playbackErrorDialog`, `prepareToPlay`). Vorbereiten = Quelle setzen mit `preload="auto"`. Der Lautstärkeregler (8.7) wirkt auf beide Abspieler. Eine gemeinsame Schnittstelle in `app.js` kapselt beide, damit Spielablauf, Auflösen und Raum nicht doppelt verzweigen.
- **Einzelspiel:** `/api/editions/{slug}/cards` meldet je Karte `hasAudio` (Datei vorhanden und Cookie gültig) und `durationMs`; damit entscheidet das Gerät zwischen Datei und Apple. Keine Apple-Anmeldung nötig, solange die Karte über die Datei läuft; der Hinweis „nur Vorschau“ gilt nur für Apple-Karten.
- **Raum:** Der Server entscheidet je Ziehung. `draw` bekommt für Datei-Karten statt der `appleId` (dann `null`) das Feld `audio` = `/api/rooms/audio/{token}`; `token` sind 128 Bit Zufall je Ziehung, gültig nur, solange diese Ziehung die aktuelle ist (bis zur nächsten Ziehung oder bis der Raum endet), ohne Cookie und ohne Platz-Schlüssel in der Adresse (der stünde sonst in Proxy-Logs). Die Adresse verrät nichts über das hinaus, was `draw` ohnehin enthält. `DrawView` ändert sich damit bewusst; `GameTests.DrawView_CarriesNoSongData` und `Spoilers.AssertNone` werden um `audio` und `clip` erweitert und prüfen, dass darin nichts aus Titel, Interpret, Jahr oder Dateiname steht.
- **Gemeinsame Wiedergabe** (17.9) bleibt unverändert: Startsignal `startsAt`, `game.playback`, `SongHeard`, „Mithören“, Uhrabgleich. Jedes Gerät lädt die Datei, sobald die Ziehung ankommt, und startet zu `startsAt`.
- **„Vorschau für alle“** (17.2, `room.previewOnly`) gilt nur für Karten, die über Apple laufen; Datei-Karten hören alle ganz, auch ohne Apple-Konto.
- **30 Sekunden bei Dateien** (User-Entscheidung 17.10.2026): Wo bei Apple die 30-Sekunden-Vorschau liefe (Raumregel „Nur 30-Sekunden-Vorschau“, `alwaysPreview`), spielt eine Datei-Karte ein **zufälliges 30-Sekunden-Stück**, nie in den ersten und letzten 5 s (Ein- und Ausblenden). Start gleichverteilt in [5 s, Dauer − 35 s]; Songs unter 40 s spielen von 5 s bis Dauer − 5 s bzw. ganz, wenn sie kürzer als 15 s sind. Jede Ziehung würfelt neu, auch dieselbe Karte in einem späteren Spiel. Im Raum würfelt der Server (Dauer aus 18.5, `IGameRandom`) und schickt `draw.clip` = `{ startMs, endMs }` (sonst `null`); alle Geräte spielen dasselbe Stück, `game.playback.position` zählt ab Song-Anfang. Am Stück-Ende hält das Gerät an; „Play“ danach beginnt wieder beim Stück-Anfang. Für Apple-Karten bleibt die Vorschau von Apple. Das Einzelspiel kennt keine Vorschau-Regel und spielt Dateien immer ganz.
- **Karten-PDF, QR-Codes, Kartenlinks** bleiben unverändert.

### 18.7 Cover und Songdetails beim Auflösen

- Das Cover soll beim Auflösen möglichst immer sichtbar sein. Reihenfolge je Karte: Cover-Datei neben der MP3 (`.jpg`, dann `.png`, 18.4) → aus den Tags gewonnenes Cover unter `{DataPath}/covers/` → Apple-Cover, falls die Karte eine Apple-ID hat → ohne Cover. Das Werk-Titelbild (4.4) bleibt davon unberührt.
- Beim Auflösen bekommt das Gerät die Cover-Adresse (Einzelspiel: `/cards` meldet `hasCover`; Raum: `reveal.cover`), nie vorher.
- **Songdetails** (User-Entscheidung 17.10.2026): Jahr, Titel, Interpret und Werk kommen wie immer aus der Edition (sie sind die „richtige“ Antwort). Die Zusatzangaben, die bei Apple-Karten von Apple kommen (Album, Veröffentlichungsjahr), liest der Server bei Datei-Karten beim Start aus den Tags (ID3v2 `TALB`, `TDRC` bzw. `TYER`; ID3v1 als Notbehelf). **Fehlt ein Tag und hat die Karte eine Apple-ID, kommt diese Angabe von Apple** über MusicKit, wie bei Apple-Karten (gilt feldweise; dafür braucht das Gerät nur den Developer-Token, keine Anmeldung). Ohne Tag und ohne Apple-ID entfällt die Angabe. Ausgeliefert wird erst beim Auflösen: im Einzelspiel über `GET /api/editions/{slug}/cards/{card}/details` (`{ album, releaseYear, cover }`, Musik-Cookie nötig), im Raum in `reveal` (`album`, `releaseYear`, `cover`).
- **„Karten vorbereiten“ bekommt eine zweite Option** „Cover aus den MP3-Dateien übernehmen“ (mit Admin-PIN, falls gesetzt): Der Server liest für alle Karten mit Datei und ohne Cover-Datei das eingebettete Bild aus den Tags (ID3v2 `APIC`, bevorzugt Typ „Front Cover“, sonst das erste) und legt es unter `{DataPath}/covers/{slug}/{card}.{jpg|png}` ab. Vorhandene werden nicht überschrieben. Endpunkt `POST /api/editions/{slug}/covers/extract`, Antwort mit Zahlen (übernommen, schon vorhanden, ohne Bild in der Datei); das Gerät zeigt sie wie den Apple-Lauf, ohne Titel. Läuft auf dem Server ohne Netz, deshalb ohne Bremse.
- Die bisherige Option des Werkzeugs (Apple-IDs suchen) überspringt Karten mit Datei.

### 18.8 Bandbreite

- Ausgeliefert wird per normalem HTTP (Range), kein Audio über SignalR, kein Livestream (HLS/Icecast): Abgeglichen wird ohnehin nur beim Start (17.9), ein Livestream brächte nur Aufwand.
- Richtwerte bei 128 kbit/s: ein Song an 8 Geräte rund 28 MB, ein Spiel mit 40 Zügen bis rund 1,1 GB Upload vom Server; bei 40 Mbit/s Upload sind 28 MB in etwa 6 s übertragen, die Wiedergabe beginnt schon nach den ersten paar hundert KB. Mitspieler über Mobilfunk laden rund 140 MB je Spiel. Mit einem 30-Sekunden-Stück laden die Geräte per Range nur ab dessen Anfang (Safari lädt dennoch oft bis zum Ende vor). Steht später in `docs/BETRIEB.md`.
- Der Reverse Proxy davor soll diese Antworten nicht puffern oder in der Größe begrenzen (Hinweis in BETRIEB.md, generisch).

### 18.9 Schritte (jeder einzeln abnehmbar)

- **11a Server:** `audio` in `EditionLoader` samt Validierung und Dateiabgleich (Dauer, Tag-Bereiche), `App:AudioPath`, `App:MusicCode`, Unlock mit Cookie und Bremse, Ausliefern ohne Tags mit Range, Cover-Endpunkte samt Reihenfolge, `covers/extract`, Album/Veröffentlichungsjahr aus den Tags und `…/details`, `playableCount`/`fileCount`, `hasAudio`/`durationMs`/`hasCover` in `/cards`; Compose, Dockerfile, `.gitignore`/`.dockerignore`, `docs/BETRIEB.md`, `docs/EDITIONEN.md`. Tests mit kleinen erzeugten MP3-Dateien samt ID3v1/ID3v2 (mit `APIC`)/APE (Tags weg, Range stimmt, Dauer stimmt, ohne Cookie 401, Pfad mit `..` abgelehnt, Cover übernommen). Abnahme: Testedition mit drei Dateien, ausgelieferte Datei ohne Tags (Prüfung mit einem Tag-Leser).
- **11b Einzelspiel:** Abspieler-Schnittstelle, `<audio>`-Abspieler, Datei vor Apple, Musik-Code-Dialog, Cover und Songdetails beim Auflösen (Tags, sonst Apple über die Apple-ID), „Karten vorbereiten“ mit Cover-Option. Abnahme auf PC und iPhone: Karte scannen, Datei spielt ohne Apple-Anmeldung, Sperrbildschirm zeigt nur „… · 0042“, Cover erscheint erst beim Auflösen.
- **11c Raum:** `room.files`, `draw.audio` mit Token, `draw.clip` mit Zufallsstück, Stapel mit Datei oder Apple-ID, `previewOnly` nur für Apple-Karten, `reveal.cover`/`album`/`releaseYear`, Spoiler-Tests erweitert, TESTPLAN ergänzt. Abnahme: gemischte Runde mit einem iPhone ohne Apple-Konto (Datei-Karten laufen dort ganz und starten von selbst), dann mit „Nur 30-Sekunden-Vorschau“ (alle hören dasselbe Zufallsstück, nie den Anfang). Umgesetzt 2026-10-17: Das Token ist die Berechtigung (`/api/rooms/audio/{token}`, Cover unter `…/cover` erst nach dem Auflösen); `game.playback` zählt auch beim Zufallsstück ab Song-Anfang (zum Startsignal steht die Position an dessen Anfang); `RevealView.file` kennzeichnet Datei-Karten. Das `<audio>`-Element schaltet der erste Tipp frei, auch wenn nach dem Neuladen schon ein Song geladen ist (stumm anspielen und an derselben Stelle anhalten). 11b und 11c vom User auf dem Server abgenommen (2026-10-17).

## 19. Favoriten (Meilenstein 12)

Idee und Entscheidungen des Users vom 19.10.2026: Wer einen Song mag, setzt nach dem Auflösen ein Herz. Außerhalb einer Runde sieht man alle eigenen Favoriten mit Links zu Apple Music und YouTube, jeweils nur, wo der Song dort bekannt ist. Gespeichert wird auf dem Server, damit die Liste auf jedem Gerät dieselbe ist.

### 19.1 Liste mit Name und PIN

- Es gibt keine Benutzerkonten (Abschnitt 12). Eine **Favoritenliste** gehört zu einem **Namen** und einer **PIN**. Der Name wird wie ein Spielername normalisiert (`RoomManager.NormalizeName`) und ist je Server eindeutig ohne Rücksicht auf Groß/klein. Vorbelegt mit dem Spielernamen (`oz-player-name`), aber unabhängig davon.
- **PIN:** 4 bis 12 Zeichen, frei wählbar (Ziffern genügen; das Feld zeigt eine normale Tastatur, wie beim Musik-Code). Gespeichert wird nur ein Hash (PBKDF2-SHA256, 16 Byte Salz je Liste, 100.000 Runden), nie die PIN.
- **Anmelden und Anlegen in einem Dialog** (`#favLoginDialog`, kein `prompt()`): Name und PIN. Gibt es den Namen noch nicht, fragt die App „Neue Favoritenliste für „Jan“ anlegen?“ (damit ein Tippfehler im Namen keine zweite Liste anlegt) und legt sie erst nach Ja an. Falsche PIN → „PIN falsch“.
- **Bremse:** 5 falsche PINs in 15 Minuten je Besucher-IP **und** je Name → 429 mit `Retry-After` (eigene `PinAttemptLimiter`-Instanzen als Keyed Services; die Sperre je Name schützt gegen Raten von vielen Adressen aus, eine 15-Minuten-Sperre fremder Namen ist hinnehmbar). Eine richtige PIN setzt nur den Zähler des Namens zurück, nicht den der Adresse (sonst könnte man mit der eigenen Liste die Sperre fürs Raten fremder PINs aufheben). Neue Listen höchstens 5 je IP und Tag.
- **Angemeldet bleiben:** Nach der Anmeldung bekommt das Gerät ein Cookie `oz-favorites` (HttpOnly, Secure hinter HTTPS, SameSite=Strict, Pfad `/api/favorites`, 365 Tage, signiert über die vorhandene Data Protection wie `oz-music-access`). Inhalt: Ausstellzeit und Listen-ID; wird die Liste gelöscht, ist das Cookie ungültig (die ID wird nie wieder vergeben). Mehrere Geräte dürfen gleichzeitig angemeldet sein. „Abmelden“ löscht nur das Cookie dieses Geräts.
- **PIN vergessen:** Kein Zurücksetzen in der App. Der Betreiber kann die Liste in der Datei löschen (19.3); das steht in `docs/BETRIEB.md`. PIN ändern gibt es in diesem Meilenstein nicht.
- **Liste löschen:** in der Favoritenansicht; eine Rückfrage (`askDialog`) nennt Name und Anzahl und verlangt zur Bestätigung die PIN.

### 19.2 Herz setzen

- **Wann:** erst nach dem Auflösen, nie vorher.
- **Wo:**
  - im Auflösen-Block (`#reveal`) neben Titel und Interpret, Einzelspiel und Raum;
  - im Raum zusätzlich auf jeder aufgedeckten Karte jeder Zeitleiste (auch bei Mitspielern), als kleines Herz an der Karte.
- **Darstellung:** leeres Herz ♡ = nicht gemerkt, volles Herz ♥ in der Akzentfarbe = gemerkt; Tipp schaltet um. Beschriftung für Screenreader „Zu Favoriten“ bzw. „Aus Favoriten entfernen“. Ohne Anmeldung öffnet der erste Tipp den Anmeldedialog und setzt das Herz danach.
- Das Gerät hält die gemerkten Karten (`slug` + Nummer) nach der Anmeldung im Speicher (aus `GET /api/favorites`), damit die Herzen sofort richtig stehen. Keine Speicherung in `localStorage`.
- **Tastatur** (8.6): `F` schaltet das Herz der aufgelösten Karte im Einzelspiel; Legende ergänzt.
- Das volle Herz ist `U+2665 U+FE0E` (Textdarstellung), sonst zeigt iOS ein rotes Emoji statt der Akzentfarbe.

### 19.3 Speicher auf dem Server

- Datei `{App:DataPath}/favorites.json`, gebaut wie `overrides.json` (`JsonFileOverrideStore`): Stand im Speicher, Schreiben unter einem `SemaphoreSlim` atomar über Temp-Datei und `File.Move`, kaputte Datei wird nach `favorites.kaputt-*.json` verschoben. Liegt im Daten-Volume, übersteht also Updates des Images.
- Je Liste: `id` (16 Byte Zufall, Base64url), `name`, `salt`, `hash`, `iterations`, `created`, `items`. Sortiert nach Namen geschrieben, damit der Betreiber eine Liste von Hand findet.
- Je Eintrag: `edition` (slug), `card`, `added` und eine **Momentaufnahme** beim Merken: `title`, `artist`, `year` (= `PlayYear`), `work`, `type`, `editionName`, `code`, `color`, `appleId` (`EffectiveAppleId`), `youTubeId`. Die Momentaufnahme braucht es, weil Editionen umnummeriert oder entfernt werden können (wie kino-serie am 18.10.2026).
- **Beim Abrufen** gelten die aktuellen Daten der Karte, wenn es sie noch gibt und Titel und Interpret (ohne Groß/klein, Leerzeichen am Rand) noch zur Momentaufnahme passen; so erscheinen später ergänzte Links (Apple-ID per „Karten vorbereiten“, `youtube`) auch bei alten Favoriten. Passt die Karte nicht mehr oder fehlt die Edition, zeigt die Liste die Momentaufnahme.
- Grenzen: 2.000 Einträge je Liste, 5.000 Listen je Server (Fehler mit deutscher Meldung). Dieselbe Karte derselben Edition nur einmal je Liste; derselbe Song aus zwei Editionen darf zweimal vorkommen.

### 19.4 API

Alle unter `/api/favorites`, JSON, deutsche Fehlermeldungen in `{ error }` wie sonst:

- `POST /api/favorites/login` `{ name, pin, create }` → 200 `{ name, count }` und Cookie. Unbekannter Name und `create` false → 404 `{ error, unknown: true }` (dann fragt die App nach dem Anlegen); `create` true bei vorhandenem Namen → wie normale Anmeldung (PIN muss passen). Falsche PIN → 401. Bremse → 429.
- `POST /api/favorites/logout` → 204, Cookie gelöscht.
- `GET /api/favorites` → `{ name, items: [...] }`, neueste zuerst. Je Eintrag: `edition`, `editionName`, `code`, `color`, `card`, `title`, `artist`, `year`, `work`, `type`, `added`, `appleMusicUrl`, `youTubeUrl` (je `null`, wenn unbekannt), `current` (false = Momentaufnahme, 19.3). Ohne gültiges Cookie 401.
- `PUT /api/favorites/{slug}/{card}` → 200 mit dem Eintrag; der Server nimmt die Daten aus dem Katalog (das Gerät schickt keine Songdaten). Unbekannte Karte 404. Schon vorhanden: 200 ohne Änderung.
- `DELETE /api/favorites/{slug}/{card}` → 204, idempotent; geht auch für Karten, die es im Katalog nicht mehr gibt.
- `DELETE /api/favorites` `{ pin }` → 204, löscht die ganze Liste.

Links:

- **Apple Music:** `https://music.apple.com/de/song/{appleId}` (die Oberfläche ist deutsch; Apple leitet in andere Länder weiter).
- **YouTube:** `https://www.youtube.com/watch?v={youTubeId}` aus dem Kartenfeld `youtube`. Ohne Feld kein Link (keine Suchlinks, User-Entscheidung).

### 19.5 Favoritenansicht

- **Knopf ♥ „Favoriten“ im Kopf**, im Einzelspiel und in der Lobby sichtbar, während eines laufenden Spiels im Raum ausgeblendet („außerhalb einer Runde“). Ohne Anmeldung öffnet er den Anmeldedialog.
- Ansicht als Dialog `#favoritesDialog` (wie „Karten drucken“): Kopf „Favoriten von Jan“ mit Anzahl, „Abmelden“ und „Liste löschen“. Darunter je Eintrag eine Zeile: Jahr groß, Titel, Interpret, Werk (falls vorhanden) und Kürzel `KS-0042` in Editionsfarbe; rechts die Links als Knöpfe „Apple Music“ und „YouTube“ (`target="_blank"`, `rel="noopener"`), nur die vorhandenen, und das volle Herz zum Entfernen (ohne Rückfrage; die Zeile bleibt bis zum Schließen ausgegraut mit „Rückgängig“).
- Sortierung neueste zuerst; ein Suchfeld filtert nach Titel, Interpret und Werk (nur im Gerät). Leere Liste: „Noch keine Favoriten. Setz nach dem Auflösen ein Herz.“
- Ein Eintrag mit `current: false` trägt den Hinweis „Karte gibt es so nicht mehr“.
- Reine Logik (Sortieren, Filtern, Texte) in `wwwroot/favorites.js` (`window.OzFavorites`, ohne DOM, Tests in `tests/js/favorites.test.js`), DOM in `app.js`. Neues Skript auch in `verify.js` und `.gitlab-ci.yml`.

### 19.6 Spotify verworfen

Geplant war ein Link „Spotify“ aus einem Kartenfeld `spotify`, befüllt über song.link (Odesli) aus der Apple-ID (Werkzeug `tools/song-links.js`, Schritt 12c). Beim Umsetzen am 19.10.2026 zeigte sich: song.link beantwortet Anfragen ohne Schlüssel nicht mehr (`401 PUBLIC_API_ACCESS_DEPRECATED`), einen Schlüssel gibt es nur auf Anfrage. **User-Entscheidung 19.10.2026: Spotify komplett weglassen**, auch das Kartenfeld. Ein `spotify`-Feld in einer Editionsdatei ist kein Fehler, es wird ignoriert. Alte Einträge in `favorites.json` mit `spotifyId` laden weiter (das Feld wird ignoriert).

### 19.7 Schritte (jeder einzeln abnehmbar)

- **12a Server:** `Favorites/` (Store, Hash, Cookie, Bremsen, Endpunkte, Links, Momentaufnahme und Abgleich), `docs/BETRIEB.md` (Datei; Liste löschen bei vergessener PIN). xUnit-Tests: Anmelden/Anlegen/falsche PIN/Bremse je IP und je Name, Cookie ungültig nach gelöschter Liste, Herz setzen/entfernen idempotent, Momentaufnahme bei umnummerierter Karte, Links nur wo bekannt, Datei übersteht Neustart.
- **12b Frontend:** Herz im Auflösen-Block und in den Zeitleisten, Anmeldedialog, Favoritenansicht, Taste `F`, `favorites.js` mit Tests, Version hochzählen, TESTPLAN (Einzelspiel und Raum). Abnahme auf PC und iPhone: Herz im Einzelspiel und im Raum setzen, Liste auf dem anderen Gerät nach Anmeldung gleich, Links öffnen die richtigen Songs.
- **12c Werkzeug:** entfällt (19.6).

## 20. Weitere Spielarten ohne gedruckte Karten (Meilenstein 13)

Wunsch des Users vom 20.10.2026, Entscheidungen vom selben Tag. Zwei neue Spielarten neben dem Einzelspiel mit gedruckten Karten und dem Online-Spiel (Abschnitt 17). **Beide nutzen den vorhandenen Raum** (`RoomManager`, `Game`, Hub, Raum-Ansicht): dieselben Regeln, Einstellungen, Chips, Bonus-Frage, Zeitleisten und dasselbe Auflösen. Die Spielregeln werden nicht ein zweites Mal gebaut, auch nicht in JS. Beide brauchen deshalb wie das Online-Spiel eine Verbindung zum Server.

### 20.1 Ton nur beim Spielleiter (alle im selben Raum)

Alle sitzen zusammen, jeder tippt auf seinem eigenen Gerät, aber **nur das Gerät des Spielleiters spielt den Ton** (etwa an einer Box). Das ähnelt der verworfenen Idee „Ton nur am Tisch“ (17.6), nur ohne eigenes Tisch-Gerät: Der Spielleiter spielt mit.

- **Einstieg:** Beim Eröffnen eines Online-Raums wählt der Spielleiter „Jeder hört auf seinem Gerät“ (Standard, wie bisher) oder „Ton nur bei mir (alle im selben Raum)“. Neue Raumeinstellung `hostAudio` (Standard aus). Sie steht in der Lobby in der Regelzeile („Ton nur bei Jan“) und ist nach dem Eröffnen nicht mehr änderbar (wie die anderen Einstellungen).
- **Wer spielt:** nur das Gerät, das gerade Spielleiter ist. Alle anderen Geräte laden und spielen nichts. Sie zeigen statt der Wiedergabe-Steuerung den Stand („Läuft bei Jan“, „Pausiert“) und brauchen weder Apple-Music-Anmeldung noch Musik-Code. Wandert die Spielleitung (17.6: Trennen > 2 min, Verlassen), wandert der Ton mit. Das neue Gerät steigt wie bei „Mithören“ an der gemeinsamen Stelle ein (mit Knopf, falls es ohne Tipp nicht darf).
- **Play und Pause** (User-Entscheidung): der **Spieler am Zug und der Spielleiter**. Der Spielleiter meldet Play wie bisher erst, wenn sein Ton läuft. Drückt der Spieler am Zug auf seinem Gerät Play, ist das ein Auftrag: Der Server setzt `game.playback` auf „läuft ab jetzt + `PlayLead`“, und das Gerät des Spielleiters folgt (Start ohne Tipp; verweigert iOS das, erscheint dort der Knopf „Mithören“). Pause geht von beiden; die Stelle kommt aus dem gemeinsamen Stand.
- **Song startet von selbst:** wie 17.9, aber es zählt das Autoplay des **Spielleiter-Geräts**, nicht das des Spielers am Zug (`RoomManager.AutoStart`).
- **Zugfrist:** startet beim Ton am Spielleiter-Gerät. `SongHeard` zählt nur von dort und gilt für den Spieler am Zug (`Game.Heard` bekommt die Erlaubnis vom Manager statt des Vergleichs mit `Turn`).
- **Ganze Songs oder Vorschau:** Es zählt nur die Anmeldung des Spielleiters (`room.previewOnly` = `alwaysPreview` oder Spielleiter ohne ganze Songs). Die Liste zeigt „nur Vorschau“ deshalb nur beim Spielleiter. **Eigene Dateien:** wie bisher über den Musik-Code des Eröffnenden (`RoomView.Files`).
- **Spoiler-Schutz:** unverändert (`DrawView` ohne Songdaten). Die anderen Geräte bekommen `draw` wie bisher, nutzen `appleId`/`audio` nur nicht.
- **Auflösen:** auf allen Geräten wie bisher. Cover und Albumdaten über die Apple-ID holen die Geräte weiter selbst (Katalogaufruf ohne Anmeldung), das YouTube-Video bleibt unverändert.

### 20.2 Mehrere Spieler an einem Gerät

Zwei bis acht Spieler teilen sich ein Gerät (das Handy wird weitergereicht, oder ein PC oder Tablet steht auf dem Tisch). Keine gedruckten Karten, kein Raumcode für andere.

- **Einstieg:** neuer Knopf „Mehrere an diesem Gerät“ neben „Online mit anderen spielen“ (User-Entscheidung). Dialog: Namen der Spieler (2–8 Felder, „Spieler hinzufügen“, Entfernen; Regeln für Namen wie 17.6: 1–20 Zeichen, eindeutig ohne Groß/klein), Editionen und „Regeln anpassen“ wie beim Eröffnen eines Raums (ohne die Wahl aus 20.1, der Ton kommt ohnehin nur aus diesem Gerät). „Spiel starten“ eröffnet den Raum und startet das Spiel in einem Schritt. Eine Lobby mit Code, Link und QR-Code gibt es nicht.
- **Server:** Hub `CreateLocalGame({ names, editions, settings })` legt einen Raum mit `kind` = `local` an. Alle Plätze gehören zu dieser einen Verbindung; der erste Name ist Spielleiter (das zählt nur für die Liste). `JoinRoom` auf diesen Raum liefert die neue Fehlerkennung `local-room` („Dieser Raum wird an einem Gerät gespielt.“), die Vorschau unter `/api/rooms/{code}` liefert ihn nicht. `Rejoin` mit dem gespeicherten Schlüssel (`oz-room`) holt nach dem Neuladen das ganze Spiel zurück. Getrennt ist immer das Gerät, nie ein einzelner Spieler; die Spielleitung wandert nicht. Die Grenzen (20 Räume, 3 je IP, Ende nach 30 min ohne Aktivität) gelten wie für jeden Raum.
- **Wer handelt:** Das Gerät darf alles. Aktionen des Spielers am Zug (`PlaceCard`, `SelectGap`, `SkipSong`, `BuyCard`, `AnswerBonus`, `EndAnnouncement`, `NextTurn`, `PlaySong`/`PauseSong`, `SongHeard`) gelten für den Spieler am Zug, Aktionen des Spielleiters (`ConfirmBonus`, `ResolveChallenges`, `DiscardCard`, `SkipTurn`, `EndGame`, `KickPlayer`, `BackToLobby`) für das Gerät. Nur beim Anzweifeln muss das Gerät sagen, wer: neue Hub-Aufrufe `ChallengeCardFor(playerId, gap)` und `PassChallengeFor(playerId)` (nur in `local`-Räumen, sonst `not-local`; Regeln sonst wie `ChallengeCard`/`PassChallenge`). Umgesetzt im `RoomManager` an einer Stelle, die den handelnden Platz bestimmt; `Game` bleibt unverändert.
- **Anzweifeln reihum** (User-Entscheidung): Nach dem Legen zeigt das Gerät die Zeitleiste des Spielers am Zug und darunter je anderem Spieler eine Zeile „Cleo (2 Chips): Anzweifeln / Kein Zweifel“. „Anzweifeln“ klappt für diesen Spieler die freien Lücken auf; Wahl und „Anzweifeln: vor 1985 (1 Chip)“ schicken ab. Spieler ohne Chip stehen mit „keine Chips“ ohne Knöpfe da und müssen nicht entscheiden (23.10.2026). Entschiedene Zeilen zeigen „zweifelt vor 1985 an“ bzw. „kein Zweifel“. Frist, „Jetzt auflösen“ und Auflösen wie 17.11. Standard der Frist zum Anzweifeln in dieser Spielart: **ohne Frist** (am geteilten Gerät nacheinander zu entscheiden dauert länger); im Formular weiter einstellbar.
- **Weitergeben:** Bei jedem neuen Zug steht oben groß „Cleo ist dran“ mit der Zeitleiste von Cleo; Wiedergabe, Chips und Legen wie für den Spieler am Zug im Online-Spiel. Kein Sichtschutz zwischen den Zügen: Geheim ist nur der Song, und den kennt vor dem Auflösen niemand.
- **Ton:** dieses Gerät, mit seiner Anmeldung und seinem Musik-Code; Autoplay wie im Einzelspiel nach dem ersten Tipp. `SetFullSongs`/`SetAutoplay` gelten für den Raum, nicht je Spieler.
- **Bonus-Frage und Ansage:** wie 17.11. „Bonus bestätigen“ tippt, wer das Gerät hält (die Runde entscheidet gemeinsam). „Ohne Bonus weiter“ entfällt, weil der Spieler am Zug ohnehin am Gerät ist.
- **Ende:** „Spiel beenden“, danach „Neue Runde“ (gleiche Spieler und Regeln, `BackToLobby` + Start) oder „Schließen“ (`LeaveRoom`, zurück ins Einzelspiel). Das Favoriten-Herz gibt es wie überall (eine Liste je Anmeldung am Gerät).

### 20.3 Was gleich bleibt

Einzelspiel und Online-Spiel ohne `hostAudio` verhalten sich unverändert; bestehende Hub-Aufrufe behalten Namen und Antwortform (17.8). Neue Felder in `room`: `kind` (`online` | `local`) und `settings.hostAudio`. `DrawView` bekommt keine Felder (Spoiler-Test).

### 20.4 Schritte (jeder einzeln abnehmbar)

- **13a Ton nur beim Spielleiter:** Einstellung `hostAudio`, Regeln für Play/Pause, Autostart, Zugfrist, Vorschau und Wechsel der Spielleitung im `RoomManager`; Frontend (Wahl beim Eröffnen, Geräte ohne Ton, Steuerung als Auftrag); xUnit (Manager und Hub), node:test für die reine Logik in `rooms.js`; TESTPLAN. Abnahme: PC als Spielleiter mit Ton, iPhone ohne Ton legt und startet den Song, Spielleitung wandert. Umgesetzt (20.10.2026, v.49): Ein Gerät ohne Ton setzt bei jeder Ziehung nur den Stand um (`online.silent`); Play vom Spieler am Zug ist ein Auftrag mit Vorlauf (`Game.PlaySong(…, delayed)`), und das Gerät des Spielleiters meldet das Ende des Songs per `PauseSong` (Stelle = Anfang des Songs bzw. Zufallsstücks), damit die anderen Geräte Play wieder anbieten.
- **13b Mehrere an einem Gerät:** Umgesetzt (20.10.2026, v.50): Das Gerät zeigt alles aus Sicht des Spielers am Zug (`Rooms.localView`: `me` = Spieler am Zug, `hostId` in der Ansicht ebenso, nach Spielende niemand); beim Anzweifeln wählt die Zeile „Anzweifeln“ den Spieler, für den die Lücken und der Knopf darunter gelten, „Kein Zweifel“ schickt direkt ab, danach ist der nächste Offene gewählt. `CreateLocalGame` nimmt zusätzlich `autoplay` und `fullSongs` des Geräts mit (das Spiel startet sofort, schon der erste Song hängt daran). In der Spielerliste kein „Spielleitung“-Etikett, „Entfernen“ nur für die anderen Namen. Plan: `CreateLocalGame`, `kind` = `local`, handelnder Platz, `ChallengeCardFor`/`PassChallengeFor`, `local-room`; Frontend (Knopf, Namensdialog, „Cleo ist dran“, Anzweifeln reihum, Neue Runde); Tests wie oben; TESTPLAN. Abnahme: ganzes Spiel mit drei Namen auf dem iPhone, Neuladen mitten im Zug holt das Spiel zurück.
- **13d Ergänzungen (20.5):** Umgesetzt (20.10.2026, v.51).
- **13c Abschluss:** README-Kurzfassung, CLAUDE.md, Versionsnummer. Mit 13b erledigt (20.10.2026).

### 20.5 Ergänzungen (User-Wunsch 20.10.2026, Schritt 13d)

- **Apple Music nur erwähnen, wo es mitspielt:** Spielt ein Raum eigene Musikdateien und hat jede Karte seiner Editionen eine Datei (`fileCount` = `cardCount` aus `/api/editions`), läuft nichts über Apple Music. Dann zeigt die Spielerliste kein „nur Vorschau“, und der Hinweis unter der Liste lautet „Alle hören ganze Songs aus den eigenen Musikdateien.“ bzw. mit der Regel „Nur 30-Sekunden-Vorschau“ „… ein zufälliges 30-Sekunden-Stück …“ (`Rooms.appleInPlay`). Hat eine Edition Karten ohne Datei, bleibt alles wie bisher (vorsichtshalber, das Gerät kennt nicht jede Apple-ID).
- **Knopf „Regeln“** im Kopf neben „Tastenkürzel“, immer sichtbar. Auf der Hauptseite zeigt der Dialog `#rulesDialog` alle Spielarten (gedruckte Karten, online, Ton nur beim Spielleiter, mehrere an einem Gerät) und die gemeinsamen Regeln mit den Standardwerten; im Raum „Regeln dieser Runde“: Spielart, Ziel, Zeitleiste, Fristen, nur die eingeschalteten Chip-Regeln, Ton. Texte in `Rooms.rulesSections`.
- **Regeln in der Lobby ändern:** Der Spielleiter hat in der Lobby (auch nach „Zurück in die Lobby“) den Knopf „Regeln und Editionen ändern“. Er öffnet den Eröffnen-Dialog im Modus „Regeln ändern“ (Editionen, Ton-Wahl, „Regeln anpassen“ vorbelegt mit dem Raum, Knopf „Übernehmen“). Hub `UpdateRoom({ editions, settings })` (Editionen wie beim Eröffnen geprüft) → `RoomManager.Update`: nur der Spielleiter (`not-host`), nur ohne laufendes Spiel (`game-running`), Einstellungen wie beim Eröffnen geprüft; alle bekommen den neuen Stand. Der Musik-Code des Raums (`files`) bleibt, wie er beim Eröffnen war. An einem Gerät gibt es den Knopf nicht (dort startet „Neue Runde“ gleich).

### 20.6 Song noch einmal hören, Ein Song je Werk (User-Wunsch 28.10.2026, v.53)

Zwei neue Raumregeln unter „Regeln anpassen“, für Online-Räume und „Mehrere an diesem Gerät“; das Einzelspiel bleibt unverändert (es hat „Von vorn“ schon und kennt keine Runde).

- **„Song noch einmal hören“** (`settings.replay`, Standard an): Wer Play/Pause hat (17.9, 20.1), bekommt im Raum den Knopf **„Von vorn“** links neben Play. Er setzt den Song für alle an den Anfang (beim Zufallsstück an dessen Anfang), auch mitten im Lied: Läuft der eigene Ton, springt das Gerät und meldet `PlaySong(Anfang)` sofort, sonst wie Play erst mit hörbarem Ton; Geräte, die schon spielen, springen nur. Das ersetzt „,Von vorn‘ gibt es im Raum nicht“ aus 17.9. Nach dem Ende spielt Play wie bisher von vorn. **Aus:** Jeder Song läuft vor dem Auflösen nur einmal. Kein „Von vorn“, und ist er zu Ende, gibt es weder Play noch „Mithören“, bis aufgelöst ist („Der Song ist zu Ende. Noch einmal hören ist in diesem Raum aus.“). Pause und weiter gehen. Nach dem Auflösen gilt die Regel nicht mehr.
- **Ende melden:** Das Gerät, dessen Ton für den Spieler am Zug zählt (bei `hostAudio` das des Spielleiters, sonst das des Spielers am Zug, an einem Gerät das Gerät), meldet per Hub `SongEnded(seq)` das Ende. `Game.SongEnded` setzt den Stand auf „steht am Anfang“ und `game.playback.ended` = true (bis zum nächsten Start oder Zug); ohne `replay` lehnt `PlaySong` bis zum Auflösen mit `song-ended` ab. Das ersetzt das `PauseSong(Anfang)` am Ende aus 20.1. Geräte, die etwas hinterherhinken, halten damit eine Spur früher an.
- **„Ein Song je Film, Serie oder Spiel“** (`settings.onePerWork`, Standard aus): Beim Start jedes Spiels bleibt von den Karten desselben Werks (Schlüssel wie bei den Titelbildern, `WorkRef.KeyFor`: Typ, Werk, Werkjahr; auch über Editionen hinweg) per Zufall genau eine im Stapel (`GameDeck.OnePerWork`, `IGameRandom`). Karten ohne Werk bleiben alle. Jedes neue Spiel (auch „Neue Runde“) würfelt neu. Die Zahl spielbarer Karten beim Eröffnen zählt weiter alle Karten; reicht der gefilterte Stapel nicht, kommt `not-enough-cards`.
- Regelzeile der Lobby und der Dialog „Regeln“ nennen beide Regeln, wenn sie vom Standard abweichen.

### 20.7 Zeitleiste, Spielerfarben, Ansage-Leuchte (User-Wunsch 28.10.2026, v.54)

- **Werk in der Zeitleiste:** Aufgedeckte Karten mit Werk (Film, Serie, Spiel) zeigen in allen Raum-Zeitleisten das Werk über „Titel – Interpret“ (`TimelineCardView.Work` aus `DeckCard.WorkName` = Kartenfeld `work`). Karten ohne Werk bleiben „Titel – Interpret“. Das Werk einer aufgedeckten Karte ist kein Spoiler.
- **Spielerfarben:** Jeder Platz hat eine Farbe aus acht festen (`PlayerColors.All` = `OzRooms.PLAYER_COLORS`), im Raum eindeutig; beim Beitritt die erste freie. In der Lobby wählt jeder seine Farbe in der eigenen Zeile (Hub `SetColor`, Fehler `invalid-color`/`color-taken`). An einem Gerät gibt es keine Lobby: Die Farben werden in Namensreihenfolge vergeben. Die Farbe steht als Rand und Punkt in der Spielerliste und färbt die Markierungen in Zeitleisten.
- **Gelegte Lücke und Anzweifler bis zum Auflösen:** In der Zeitleiste des Spielers am Zug (Spielerliste) stehen beim Überlegen die gewählte Lücke (für die Zuschauer), nach dem Legen in den Schritten `bonus`, `challenge` und `announce` seine Lücke („… hat hier gelegt“) und die Lücken der Anzweifler („… zweifelt hier an“), jeweils in der Farbe dessen, der sie gesetzt hat. Mit dem Auflösen verschwinden sie (`OzRooms.lineMarks`). Die Anzweifeln-Ansicht färbt ihre Markierungen ebenso.
- **Chips:** Die Chipzahl steht in der Kopfzeile des Spielers rechts neben dem Namen, die „−“/„+“ der Spielleitung direkt daneben.
- **Ansage-Leuchte:** Im Spiel-Ticket steht über dem Equalizer „Ansage“, solange eine Karte gezogen ist und die Bonus-Regel an ist. Ausgegraut, bis der Spieler am Zug „Ja“ auf die Bonus-Frage gesagt hat (auch nach „Nein“ oder abgelehntem Bonus); danach leuchtet sie in der Editionsfarbe bis zum Ende des Zugs (auch nach bestätigtem Bonus). Nur Anzeige, kein Bedienelement (`OzRooms.announceLamp`).
