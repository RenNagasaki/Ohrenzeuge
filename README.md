<p align="center"><img src="site/images/icon.png" width="96" height="96" alt=""></p>
<h1 align="center">Ohrenzeuge</h1>

Ein eigenes Musik-Ratespiel: Song hören, Jahr raten, Zeitleiste bauen. Auf jeder gedruckten Karte ist vorne nur ein QR-Code. Die App scannt ihn und spielt den Song über **Apple Music** ab, ohne zu verraten, welcher es ist. Alle raten das Jahr; „Auflösen“ zeigt Jahr, Titel, Interpret und Werk.

Die Songs sind in Editionen organisiert (`data/editions/*.json`, zurzeit „Kino & Serie“ und „Videospiele“). Eine neue Edition ist nur eine neue Datei, keine Codeänderung. Die App läuft als PWA auf dem iPhone und im Desktop-Browser. Der Server (ASP.NET Core) liefert Editionen, Song-Zuordnungen, MusicKit-Token und das Karten-PDF zum Drucken.

**Online-Spiel:** Über „Online mit anderen spielen“ eröffnet einer einen Raum, die anderen treten per Code, Link oder QR-Code bei (2 bis 8 Spieler, ohne Konto, ohne gedruckte Karten). Der Server zieht die Karten, hält den Spielstand und sorgt dafür, dass alle den Song gemeinsam hören; jedes Gerät spielt ihn selbst über Apple Music. Reihum legt jeder den Song in seine Zeitleiste, die anderen dürfen mit Chips anzweifeln; wer zuerst 10 Karten hat, gewinnt. Gespielt werden nur Karten, denen schon ein Song zugeordnet ist („Karten vorbereiten“). Räume leben nur im Speicher des Servers. Sitzt ihr zusammen, kann der Ton auch nur aus dem Gerät des Spielleiters kommen („Ton nur bei mir“); mit „Mehrere an diesem Gerät“ spielen 2 bis 8 Leute reihum an einem Handy, Tablet oder PC (SPEC Abschnitt 20). Regeln und Ablauf: SPEC Abschnitt 17, Betrieb hinter einem Reverse Proxy: BETRIEB.md Abschnitte 3 und 9.

| Datei | Inhalt |
|---|---|
| [`docs/SPEC.md`](docs/SPEC.md) | vollständige Spezifikation (Funktionen, API, Konfiguration, Meilensteine) |
| [`docs/BETRIEB.md`](docs/BETRIEB.md) | Betrieb auf einem Server mit Docker, GitLab-Pipeline, Updates, Sicherung |
| [`docs/EDITIONEN.md`](docs/EDITIONEN.md) | neue Edition anlegen: Dateiformat, Pflichtfelder, Titelbilder, Farbe, Weg auf den Server |
| [`docs/TESTPLAN.md`](docs/TESTPLAN.md) | manueller Testplan für iPhone, PC, Drucker, Server und Online-Spiel |

## Voraussetzungen

- **.NET-SDK 9** (`dotnet --version`; Ziel-Framework in `Directory.Build.props`).
- **Node.js** ab Version 22, nur für die Tests (`node --version`).
- **Apple-Developer-Konto** mit einem MusicKit-Schlüssel (`AuthKey_XXXXXXXXXX.p8`), dessen **Key ID** und der **Team ID**. Anlegen: SPEC Abschnitt 16. Ohne Schlüssel startet die App auch, kann aber nichts abspielen.

## Lokal starten

Die Apple-Zugangsdaten gehören nicht ins Repository. Am einfachsten über `dotnet user-secrets`, einmalig:

```sh
dotnet user-secrets --project src/Ohrenzeuge.Web set "MusicKit:TeamId" "ABCDE12345"
dotnet user-secrets --project src/Ohrenzeuge.Web set "MusicKit:KeyId" "XYZ987ABCD"
dotnet user-secrets --project src/Ohrenzeuge.Web set "MusicKit:PrivateKeyPath" "C:/Pfad/zu/AuthKey_XYZ987ABCD.p8"
```

Die `.p8` am besten außerhalb des Repositorys ablegen. Ein relativer Pfad gilt ab dem Projektordner `src/Ohrenzeuge.Web`. `*.p8` ist gitignored, aber nur außerhalb ist sie sicher vor einem versehentlichen `git add -f`.

Statt `user-secrets` geht auch die gitignorte Datei `src/Ohrenzeuge.Web/appsettings.Local.json`. Sie wird weder gebaut noch veröffentlicht:

```json
{
  "MusicKit": { "TeamId": "ABCDE12345", "KeyId": "XYZ987ABCD", "PrivateKeyPath": "C:/Pfad/zu/AuthKey_XYZ987ABCD.p8" },
  "App": { "AdminPin": "4711" }
}
```

Starten:

```sh
dotnet run --project src/Ohrenzeuge.Web
```

Die App läuft dann auf **http://localhost:5080**. `localhost` gilt im Browser als sicher; MusicKit, Kamera und Service Worker funktionieren dort ohne HTTPS. Die Standard-Editionen kommen aus `data/editions/`, eigene Editionen zum Ausprobieren aus `src/Ohrenzeuge.Web/.localdata/editions-custom/` (SPEC 4.5), veränderliche Daten (Song-Zuordnungen, Titelbilder) landen in `src/Ohrenzeuge.Web/.localdata/` (gitignored).

Das Online-Spiel lässt sich am selben Rechner mit zwei Browser-Profilen ausprobieren (z. B. Edge und ein InPrivate-Fenster; zwei Tabs desselben Profils teilen sich einen Platz). Lokal kommen alle mit derselben IP, also gilt die Grenze von 3 Räumen für alle zusammen; ein Neustart hebt sie auf.

Alle Einstellungen stehen in SPEC Abschnitt 6. Jede lässt sich als Umgebungsvariable mit `__` statt `:` überschreiben, z. B. `App__AdminPin`.

## Auf dem iPhone im WLAN testen

Das iPhone verlangt HTTPS. Mit [mkcert](https://github.com/FiloSottile/mkcert) bekommt der Entwicklungsrechner ein Zertifikat, dem das iPhone vertraut.

1. **Zertifikat erzeugen** (einmalig; LAN-IP des Rechners mit `ipconfig` nachsehen, hier als Beispiel `192.0.2.20`, dort die eigene LAN-IP einsetzen):

   ```sh
   mkcert -install
   mkcert -cert-file ohrenzeuge-lan.pem -key-file ohrenzeuge-lan-key.pem 192.0.2.20 localhost
   ```

   Beide Dateien außerhalb des Repositorys ablegen.

2. **Root-Zertifikat aufs iPhone:** `mkcert -CAROOT` zeigt den Ordner mit `rootCA.pem`. Die Datei per AirDrop oder Mail aufs iPhone schicken und öffnen. Dann unter **Einstellungen › Profil geladen** installieren und unter **Einstellungen › Allgemein › Info › Zertifikatsvertrauenseinstellungen** für mkcert einschalten.

3. **App mit HTTPS starten** (PowerShell, im Repository-Wurzelverzeichnis). Sobald Endpunkte konfiguriert sind, gilt die Adresse aus dem Startprofil nicht mehr. Deshalb steht `localhost:5080` hier noch einmal:

   ```powershell
   $env:Kestrel__Endpoints__Http__Url = "http://localhost:5080"
   $env:Kestrel__Endpoints__Https__Url = "https://0.0.0.0:5443"
   $env:Kestrel__Endpoints__Https__Certificate__Path = "C:\Pfad\zu\ohrenzeuge-lan.pem"
   $env:Kestrel__Endpoints__Https__Certificate__KeyPath = "C:\Pfad\zu\ohrenzeuge-lan-key.pem"
   $env:App__AllowedOrigins = "http://localhost:5080;https://192.0.2.20:5443"
   dotnet run --project src/Ohrenzeuge.Web
   ```

   `App__AllowedOrigins` muss die Adresse enthalten, die das iPhone aufruft. Sonst lehnt Apple das Token ab (`UNAUTHORIZED_ERROR`). Die Windows-Firewall fragt beim ersten Start, ob die App im privaten Netz erreichbar sein darf.

4. Auf dem iPhone in Safari **https://192.0.2.20:5443** öffnen.

Gedruckte Testkarten zeigen per QR-Code auf `App:PublicBaseUrl`. Für Karten, die im WLAN funktionieren sollen, zusätzlich `$env:App__PublicBaseUrl = "https://192.0.2.20:5443"` setzen.

## Projektaufbau

| Ordner | Inhalt |
|---|---|
| `src/Ohrenzeuge.Web/` | ASP.NET-Core-Server (Minimal API): Editionen, Song-Zuordnungen, MusicKit-Token, Titelbilder, Karten-PDF; in `Rooms/` das Online-Spiel (SignalR-Hub `/hub/rooms`, Spielregeln in `Game.cs`) |
| `src/Ohrenzeuge.Web/wwwroot/` | Frontend ohne Build-Schritt: `app.js` (Oberfläche), reine Logik in `editions.js`, `keys.js`, `matching.js` (Trefferbewertung), `prepare.js` (Karten vorbereiten), `rooms.js` (Online-Spiel), `volume.js` und `version.js` |
| `data/editions/` | Standard-Editionen, eine JSON-Datei je Edition (im Image; eigene Editionen je Server: `docs/EDITIONEN.md`) |
| `tests/Ohrenzeuge.Tests/` | xUnit-Tests für den Server |
| `tests/js/` | node:test-Tests für die reine Frontend-Logik |
| `docker/`, `.gitlab-ci.yml` | Image, Compose-Datei, Pipeline (siehe BETRIEB.md) |

## Tests

```sh
node .claude/verify.js
```

Das ist das einzige Prüfkommando. Es baut die Solution, führt die xUnit-Tests (`tests/Ohrenzeuge.Tests`) aus, prüft die Frontend-Skripte mit `node --check` und führt die node:test-Tests aus `tests/js/` aus. Grün heißt Exit-Code 0. Die GitLab-Pipeline führt dieselben Prüfungen aus.

Einzeln: `dotnet test` für den Server, `node --test tests/js/*.test.js` für das Frontend. Was sich nur von Hand prüfen lässt (Apple Music, Kamera, Druck, Container, Online-Spiel mit mehreren Geräten), steht in [`docs/TESTPLAN.md`](docs/TESTPLAN.md).

## Betrieb auf dem Server

Kurz: Jeder Push auf den Standard-Branch lässt die GitLab-Pipeline testen, das Image bauen, einen Rauchtest fahren und das Image als `:latest` in die Container-Registry des Projekts legen. Der Server zieht es per `docker compose pull` und läuft hinter einem Reverse Proxy, der HTTPS übernimmt. Der MusicKit-Schlüssel kommt als Secret dazu und steckt nie im Image.

Die vollständige Anleitung steht in [`docs/BETRIEB.md`](docs/BETRIEB.md): Runner und Registry, Deploy-Token, `.env`, Schlüssel, Reverse Proxy, Sicherung, Updates, Schlüsselwechsel, Fehlersuche.

## Lizenz

[GNU Affero General Public License v3.0](LICENSE.md), nur Version 3 (SPDX `AGPL-3.0-only`)
