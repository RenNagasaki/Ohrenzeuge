# Ohrenzeuge betreiben: Docker

Diese Anleitung bringt Ohrenzeuge per Docker auf einen eigenen Server. Das Image baut die GitLab-Pipeline und legt es in der Container-Registry des Projekts ab; der Server zieht es von dort. Der Container spricht nur HTTP und lauscht auf `0.0.0.0:8080` (SPEC 10). HTTPS, Domain und Weiterleitung übernimmt die vorhandene Umgebung davor (Reverse Proxy wie nginx, Ingress); die gehört nicht zu diesem Projekt. Lokal ohne Docker geht es weiterhin mit `dotnet run` (README).

```
git push ──> GitLab-Pipeline (Tests, Image bauen und prüfen) ──> Container-Registry
                                                                        │ docker compose pull
Browser / iPhone ──HTTPS──> Reverse Proxy / Ingress ──HTTP──> Container „ohrenzeuge“ (Port 8080)
                                                              ├─ Standard-Editionen: im Image (/app/data/editions)
                                                              ├─ Volume /data: overrides.json, work-images/
                                                              └─ /data/editions-custom: eigene Editionen (vom Server, schreibgeschützt)
```

## 0. GitLab-Pipeline

`.gitlab-ci.yml` im Wurzelverzeichnis, dazu zwei Vorlagen per `include` (Datenschutz-Gate und site-check):

| Job | Stufe | Was er tut |
|---|---|---|
| `test:verify` | test | voller Lauf von `node .claude/verify.js`: `dotnet build`, alle xUnit-Tests, `node --check` für die Frontend-Skripte, `node --test tests/js` (Image `mcr.microsoft.com/dotnet/sdk` plus feste Node-Version, gegen `SHASUMS256.txt` geprüft) |
| `build:image` | image | baut `docker/Dockerfile` mit Kaniko und lädt es als `:<commit-sha>` hoch (Merge-Requests: nur bauen) |
| `smoke:image` | smoke | startet genau dieses Image als Service, wartet auf `/healthz` und lädt ein Karten-PDF |
| `publish:image` | publish | setzt `:latest` bzw. `:<tag>` erst nach bestandenem Rauchtest auf dasselbe Image (crane, ohne neu zu bauen) |
| `deploy:cluster` | deploy | nur Standard-Branch: stößt die Renovate-Pipeline im Cluster-Repo an (CI-Variable `DEPLOY_TRIGGER_PROJECT`), die den neuen `:latest`-Digest pinnt; ArgoCD rollt ihn aus. Fehlt die Variable, schlägt der Job mit Meldung fehl. |
| `gitleaks` | privacy | sucht Geheimnisse in der ganzen Historie bis HEAD (`.gitleaks.toml`); startet sofort, hält Image und Deploy nicht auf |
| `privacy-gate` | privacy | Vorlage: prüft die Historie, die gespiegelt wird (Standard-Branch und Tags), auf Verweise auf Betreiber und Infrastruktur |
| `mirror-to-github` | mirror | Vorlage, Standard-Branch und Tags, erst nach `test:verify`, `gitleaks` und `privacy-gate`: schiebt `main` mit voller Historie nur vorwärts nach GitHub (Ziel aus `.github/about.json`), neue Tags ohne `--force`; einmaliges Überschreiben nur mit `MIRROR_FORCE=1` |
| `site-check`, `update-website` | .post | Vorlage: prüft `site/` und stößt den Neubau der Website an |

Hochgeladen wird nur vom Standard-Branch (`:<commit-sha>` und `:latest`) und von Git-Tags (`:<commit-sha>` und `:<tag>`, z. B. `:v1.0.0`). Merge-Requests bauen nur. Fällt der Rauchtest durch, bleibt `:latest` auf dem alten Stand; nur der `:<commit-sha>` liegt dann ungeprüft in der Registry.

Voraussetzungen in GitLab:

- Ein **Linux-Runner mit Kubernetes-Executor**. Kaniko baut ohne Docker-Daemon und ohne `privileged`. Der Rauchtest erreicht den Service unter `127.0.0.1:8080`, weil Job und Service im selben Pod liegen; auf einem Docker-Executor müsste dort der Alias `ohrenzeuge` stehen.
- Die **Container-Registry** muss für das Projekt aktiv sein (**Settings** > **General** > **Visibility** > **Container registry**). Anmeldedaten bekommt der Job automatisch (`CI_REGISTRY_*`), es sind keine eigenen CI-Variablen nötig.
- CI-Variablen: `DEPLOY_TRIGGER_PROJECT` (Cluster-Repo, URL-kodierter Pfad oder ID; dieses Projekt muss in dessen Job-Token-Allowlist stehen, **Settings** > **CI/CD** > **Job token permissions**), `GITHUB_USER`/`GITHUB_PAT` (maskiert; ist `GITHUB_PAT` geschützt, müssen auch die Tags `v*` geschützt sein) und `WEBSITE_PROJECT` (nicht geschützt). Das Website-Projekt steht in der Job-Token-Allowlist dieses Projekts, und dieses Projekt darf das Projekt mit den CI-Vorlagen lesen.
- Die .NET-Version steht in der Pipeline als `DOTNET_VERSION` und im Dockerfile als `ARG DOTNET_VERSION`; beide müssen zu `Directory.Build.props` passen.

Ohne Pipeline lässt sich das Image auch von Hand bauen: `docker build -f docker/Dockerfile -t ohrenzeuge .` im Wurzelverzeichnis, dann `OZ_IMAGE=ohrenzeuge`.

## 1. Voraussetzungen

- Linux-Server mit Docker Engine (ab Version 25) und Compose v2 (`docker compose version`). amd64; arm64 nur, wenn das Image für arm64 gebaut wird (die Pipeline baut für die Architektur ihres Runners).
- Von außen muss die App per **HTTPS** erreichbar sein. Ohne HTTPS funktionieren auf dem iPhone weder MusicKit noch Kamera noch Service Worker (nur `localhost` gilt ohne HTTPS als sicher).
- Der MusicKit-Schlüssel (`AuthKey_XXXXXXXXXX.p8`), die Key ID und die Team ID (SPEC 16).
- Ausgehend HTTPS zu `de.wikipedia.org`, `en.wikipedia.org` und `upload.wikimedia.org` für die Titelbilder der Werke (Abschnitt 6). Sonst braucht der Server keine ausgehende Verbindung; mit Apple spricht nur der Browser.

## 2. Einrichten

```sh
git clone <repository> ohrenzeuge
cd ohrenzeuge/docker
cp .env.example .env
nano .env                         # Werte eintragen (Tabelle unten)
mkdir -p secrets
cp ~/AuthKey_XXXXXXXXXX.p8 secrets/musickit.p8
sudo chown 1654:1654 secrets/musickit.p8 && sudo chmod 400 secrets/musickit.p8
docker login <registry>           # einmalig, mit einem Deploy-Token (siehe unten)
```

Vom Repository braucht der Server nur den Ordner `docker/`; ein `git clone` ist der einfachste Weg dahin. Die Standard-Editionen stecken im Image. Eigene Editionen des Servers kommen nach `docker/editions-custom/` (Abschnitt 7; der Ordner ist gitignored).

**Zugang zur Registry:** In GitLab unter **Settings** > **Repository** > **Deploy tokens** ein Token mit dem Recht `read_registry` anlegen. Beim `docker login` dient der Token-Name als Benutzer und der Token als Passwort. Die Registry-Adresse steht unter **Deploy** > **Container Registry**.

Der Container läuft als Benutzer `app` (UID 1654), nicht als root. Docker Compose reicht die Schlüsseldatei mit den Rechten vom Server durch; ohne `chown` kann die App sie nicht lesen (`/api/musickit/token` meldet das dann). Wer kein `sudo` hat, nimmt `chmod 444` – dann kann allerdings jeder Benutzer des Servers den Schlüssel lesen.

Die `.env` und `docker/secrets/` sind gitignored. Den Schlüssel nie ins Repository legen.

| Variable in `.env` | Bedeutung (SPEC 6) |
|---|---|
| `OZ_IMAGE` | **Pflicht.** Image aus der Registry, z. B. `<registry>/game-projects/ohrenzeuge:latest`; für einen festen Stand ein Git-Tag (`:v1.0.0`) oder einen Commit (`:<commit-sha>`) |
| `MUSICKIT_TEAM_ID`, `MUSICKIT_KEY_ID` | Apple Team ID und Key ID |
| `MUSICKIT_KEY_FILE` | Pfad zur `.p8` auf dem Server, Standard `./secrets/musickit.p8`; im Container immer `/run/secrets/musickit.p8` |
| `OZ_ALLOWED_ORIGINS` | **Pflicht.** Jede Adresse, unter der die App aufgerufen wird, z. B. `https://ohrenzeuge.example.de`. Mehrere mit `;` trennen. Fehlt eine, lehnt Apple den Token ab. |
| `OZ_PUBLIC_BASE_URL` | **Pflicht.** Adresse in den QR-Codes der gedruckten Karten. Nachträglich ändern heißt Karten neu drucken. |
| `OZ_ADMIN_PIN` | Schützt das Speichern von Song-Zuordnungen. Empfohlen, sobald die Adresse öffentlich ist (Abschnitt 8). |
| `OZ_TRUSTED_PROXIES` | Absender, deren `X-Forwarded-*`-Header gelten (Abschnitt 3). Standard: private Netze |
| `OZ_CUSTOM_EDITIONS_DIR` | Ordner mit eigenen Editionen auf dem Server, Standard `./editions-custom` (neben der Compose-Datei); im Container `/data/editions-custom` (Abschnitt 7) |
| `OZ_BIND`, `OZ_PORT` | Wo der Server den Container anbietet, Standard `0.0.0.0:8080` |
| `OZ_STOREFRONT`, `OZ_WORK_IMAGE_LOOKUP`, `OZ_CARD_SIZE_MM`, `MUSICKIT_TOKEN_LIFETIME_DAYS` | wie in SPEC 6, Standardwerte in `.env.example` |

Starten und prüfen:

```sh
docker compose pull
docker compose up -d
docker compose ps                            # STATUS „healthy“ nach etwa 20 Sekunden
curl http://127.0.0.1:8080/healthz           # {"status":"ok","editions":1}
docker compose logs -f ohrenzeuge            # geladene Editionen, Fehler, Werkbilder
```

Der Docker-Healthcheck ruft `/healthz` über die App selbst ab (`dotnet Ohrenzeuge.Web.dll --healthcheck`), weil das Image weder `curl` noch `wget` enthält. `/healthz` taugt genauso als Liveness- oder Readiness-Probe.

## 3. Hinter einem Reverse Proxy

Der Proxy davor nimmt HTTPS an und leitet per HTTP auf Port 8080 weiter. Die App braucht von ihm zwei Header:

- `X-Forwarded-Proto: https` – sonst hält sie die Verbindung für HTTP (wichtig für die QR-Adresse, falls `OZ_PUBLIC_BASE_URL` leer ist),
- `X-Forwarded-For` mit der Besucher-IP – für die Sperre nach falschen PINs (Abschnitt 8) und die Grenzen im Online-Spiel (Abschnitt 9).

Für das Online-Spiel (SPEC 17) muss der Proxy außerdem **WebSockets** unter `/hub/` durchleiten (`Upgrade`/`Connection`-Header, HTTP/1.1) und darf offene Verbindungen nicht nach kurzer Zeit kappen. Die App schickt alle 15 s ein Lebenszeichen über die Verbindung; ein Lese-Timeout von 60 s oder mehr genügt. Ohne WebSockets weicht SignalR auf Server-Sent Events bzw. Long Polling aus, das klappt auch, ist aber träger.

Beispiel nginx:

```nginx
# einmal im http-Block
map $http_upgrade $connection_upgrade {
    default upgrade;
    ''      close;
}

location / {
    proxy_pass http://127.0.0.1:8080;
    proxy_http_version 1.1;
    proxy_set_header Host $host;
    proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
    proxy_set_header X-Forwarded-Proto $scheme;
    proxy_set_header Upgrade $http_upgrade;
    proxy_set_header Connection $connection_upgrade;
    proxy_read_timeout 120s;
}
```

Die meisten Ingress-Controller setzen die Forwarded-Header von selbst und leiten WebSockets ohne weitere Einstellung durch (ingress-nginx: Standard-Timeout 60 s, reicht).

**Nur eine Instanz:** Räume leben im Speicher des Containers. Mit mehreren Replikaten landen Spieler eines Raums auf verschiedenen Instanzen und finden sich nicht. In Kubernetes deshalb `replicas: 1` (und beim Update `strategy: Recreate` oder in Kauf nehmen, dass laufende Räume enden).

Die App glaubt diesen Headern nur von Absendern aus `App:TrustedProxies` und von Loopback. Der Standard der Compose-Datei (`10.0.0.0/8;172.16.0.0/12;192.168.0.0/16`) deckt Docker-Netze, Pod-Netze und das Heimnetz ab. Hat der Proxy eine öffentliche Adresse, gehört sie in `OZ_TRUSTED_PROXIES` (einzelne Adressen oder CIDR-Netze, mit `;` getrennt). Ungültige Einträge stehen beim Start als Warnung im Log.

HTTPS-Weiterleitung und HSTS macht der Proxy, nicht der Container.

**Eigene Musikdateien** (Abschnitt 11): Die App liefert MP3s unter `/api/…/audio` mit Range-Anfragen (`206`) aus. Der Proxy soll diese Antworten nicht puffern und nicht in der Größe begrenzen (nginx z. B. `proxy_buffering off;` und kein knappes `proxy_max_temp_file_size`), sonst beginnt die Wiedergabe erst, wenn der Proxy die ganze Datei hat.

## 4. Cache-Header der App

Die App setzt passende `Cache-Control`-Header selbst; der Proxy soll sie nur durchreichen und nichts darüber hinaus zwischenspeichern.

| Pfad | Header | Grund |
|---|---|---|
| `/api/*`, `/healthz` | `no-store` | immer frisch, nie zwischenspeichern |
| `/`, `index.html`, `sw.js`, `manifest.webmanifest`, `*.js`, `*.css`, `/c/…`, `/r/…` | `no-cache` | Dateinamen ohne Version: bei jedem Abruf per ETag neu prüfen (meist `304`), damit nach einem Update nie neue und alte Dateien gemischt werden |
| `/icons/*` | `public, max-age=86400` | ändern sich praktisch nie |
| `/work-images/*` | `public, max-age=86400` | Adresse trägt eine Version (`?v=…`) |

Nach einem Update muss also kein Cache geleert werden.

## 5. Daten und Sicherung

Das Volume `ohrenzeuge_ohrenzeuge-data` (im Container `/data`) enthält alles Veränderliche:

- `overrides.json`: Song-Zuordnungen (gespeicherte Treffer und Korrekturen),
- `favorites.json`: Favoritenlisten der Spieler (Name, PIN-Hash, gemerkte Songs; siehe unten),
- `work-images/`: Titelbilder der Werke samt `sources.json`,
- `covers/`: aus MP3-Tags übernommene Cover (Abschnitt 11),
- `keys/`: Schlüssel für das Musik-Code- und das Favoriten-Cookie (gehen sie verloren, geben die Geräte den Musik-Code bzw. Name und PIN einfach neu ein).

Die MP3-Dateien selbst liegen nicht im Volume, sondern im eigenen Ordner `OZ_AUDIO_DIR` (Abschnitt 11); ihre Sicherung liegt beim Betreiber.

Es bleibt bei `docker compose down`, Updates und Neubau erhalten. Nur `docker compose down -v` löscht es.

Sichern und zurückspielen:

```sh
docker run --rm -v ohrenzeuge_ohrenzeuge-data:/data -v "$PWD":/backup alpine \
  tar czf /backup/ohrenzeuge-data-$(date +%F).tgz -C /data .
docker run --rm -v ohrenzeuge_ohrenzeuge-data:/data -v "$PWD":/backup alpine \
  sh -c 'tar xzf /backup/ohrenzeuge-data-JJJJ-MM-TT.tgz -C /data && chown -R 1654:1654 /data'
```

Eine kaputte `overrides.json` legt die App beim Start als `overrides.kaputt-*.json` beiseite und beginnt leer; die Datei bleibt also zum Retten im Volume. Für `favorites.json` gilt dasselbe (`favorites.kaputt-*.json`).

**Favoriten: PIN vergessen.** Die App kann eine PIN nicht zurücksetzen (gespeichert ist nur ein Hash). Der Betreiber löscht die Liste: Container anhalten, in `favorites.json` den Block mit dem `name` der Liste aus `lists` entfernen, Container starten. Danach legt die Person die Liste unter demselben Namen neu an; die gemerkten Songs sind dann weg. Grenzen: 2.000 Favoriten je Liste, 5.000 Listen je Server, 5 neue Listen je Anschluss und Tag, nach 5 falschen PINs 15 Minuten Sperre (je Anschluss und je Name).

## 6. Titelbilder der Werke

Beim Start sucht der Server im Hintergrund Titelbilder auf Wikipedia (SPEC 4.4). Der erste Abgleich von „Kino & Serie“ dauert etwa 30 bis 45 Minuten, „Videospiele“ (rund 350 Spiele) noch einmal etwa so lange (Wikipedia erlaubt anonym nur etwa 20 Anfragen pro Minute); die App ist währenddessen voll nutzbar, Werke ohne Bild zeigen einfach keins. Gefundene Bilder liegen im Volume und werden nie neu gesucht, fehlende bei jedem Start erneut.

Ohne ausgehenden Zugang zu Wikipedia stehen Warnungen im Log, sonst passiert nichts. Abschalten mit `OZ_WORK_IMAGE_LOOKUP=false`. Ein falsches Bild ersetzen: Datei im Volume unter `work-images/files/` gegen ein eigenes Bild mit demselben Namen tauschen, z. B. per `docker compose cp bild.jpg ohrenzeuge:/data/work-images/files/film-die-verurteilten-1994.jpg`.

## 7. Updates und neue Editionen

**App aktualisieren:**

Nach einem grünen Pipeline-Lauf auf dem Standard-Branch (bzw. nach einem neuen Tag, dann `OZ_IMAGE` anpassen):

```sh
cd ohrenzeuge/docker
docker compose pull
docker compose up -d
docker image prune -f        # alte Images aufräumen
```

`git pull` ist nur nötig, wenn sich die Compose-Datei geändert hat. Neue oder geänderte Standard-Editionen kommen mit dem Image. Zurück auf einen älteren Stand: `OZ_IMAGE` auf dessen `:<commit-sha>` setzen, `pull`, `up -d`.

Zuordnungen und Titelbilder bleiben erhalten (Volume). Die Geräte holen die neue Version beim nächsten Öffnen (Service Worker).

**Editionen: Standard und eigene** (SPEC 4.5)

- Die **Standard-Editionen** (`data/editions/` im Repository, z. B. „Kino & Serie“) stecken fest im Image und kommen mit jedem Update.
- **Eigene Editionen** dieses Servers liegen im Ordner `OZ_CUSTOM_EDITIONS_DIR` (Standard `docker/editions-custom/`), den Compose schreibgeschützt nach `/data/editions-custom` einbindet. Der Server lädt beide Ordner beim Start.
- Hat eine eigene Edition denselben `slug` wie eine Standard-Edition, **ersetzt** sie diese (Warnung im Log bei jedem Start). Updates dieser Standard-Edition aus neuen Images kommen dann nicht mehr an, bis die eigene Datei wieder entfernt wird.
- Hat sie denselben `code` wie eine Standard-Edition, aber einen anderen `slug`, wird sie **übersprungen** (Fehler im Log).

**Eigene Edition hinzufügen** (kein Neubau nötig, SPEC 4.3):

1. JSON-Datei nach dem Schema aus `docs/EDITIONEN.md` bzw. SPEC 4.1 nach `docker/editions-custom/` legen (bzw. in `OZ_CUSTOM_EDITIONS_DIR`). Der Container liest die Datei als UID 1654, also für alle lesbar lassen (`chmod 644`).
2. `docker compose restart ohrenzeuge`.
3. `docker compose logs ohrenzeuge | grep -i edition` zeigt „Edition geladen: … mit n Karten (eigene)“ oder verständliche Fehler mit `eigene/<datei>`. Eine fehlerhafte Edition wird übersprungen, die anderen laden weiter.

**In Kubernetes** (ohne Compose) setzt das Image `App__CustomEditionsPath=/data/editions-custom` schon selbst. Der Ordner ist also einfach ein Unterordner des Daten-Volumes (beim hostPath z. B. `<datenordner>/editions-custom/`). Am Manifest ändert sich nichts. Datei dort ablegen, Pod neu starten (`kubectl rollout restart deployment/ohrenzeuge -n ohrenzeuge`).

**Umstellen von einem älteren Stand** (bis Oktober 2026 band die Compose-Datei `OZ_EDITIONS_DIR`, Standard `../data/editions`, schreibgeschützt über `/app/data/editions` und ersetzte damit die Editionen im Image ganz):

Das neue Image läuft mit der alten Compose-Datei unverändert weiter. Der alte Mount verdeckt die Standard-Editionen wie bisher, und der Ordner für eigene Editionen ist leer. Umstellen, sobald es passt:

1. `cd ohrenzeuge && git pull` holt die neue `docker/docker-compose.yml`.
2. Zeigte `OZ_EDITIONS_DIR` auf einen eigenen Ordner: die eigenen Dateien daraus nach `docker/editions-custom/` verschieben, **ohne** `kino-serie.json` und andere Standard-Editionen. Eine Kopie davon würde die Standard-Edition aus dem Image ersetzen und deren Updates verdecken. Nur bewusst geänderte Standard-Editionen mitnehmen. Zeigte `OZ_EDITIONS_DIR` auf den Standard `../data/editions`, gibt es nichts zu verschieben.
3. `OZ_EDITIONS_DIR` aus der `.env` löschen; die neue Compose-Datei liest es nicht mehr.
4. `docker compose up -d` (nicht nur `restart`, sonst bleibt der alte Mount).
5. `docker compose logs ohrenzeuge | grep -i edition`: Standard-Editionen ohne, eigene mit „(eigene)“. Steht dort „ersetzt die Standard-Edition“, ist versehentlich eine Kopie mitgekommen (Schritt 2).

## 8. Apple-Schlüssel und Admin-PIN

**MusicKit-Schlüssel:** Die `.p8`-Datei selbst läuft nicht ab. Ablaufen tun nur die daraus signierten Tokens (Standard 7 Tage), und die erneuert die App selbst, sobald weniger als 24 Stunden übrig sind. Zu tun ist nur etwas, wenn der Schlüssel im Apple-Developer-Portal widerrufen wurde oder in falsche Hände geraten ist:

1. Unter **Certificates, IDs & Profiles** > **Keys** einen neuen MusicKit-Schlüssel mit derselben Media ID anlegen, `.p8` herunterladen, Key ID notieren.
2. Datei nach `docker/secrets/musickit.p8` (Rechte wie in Abschnitt 2), `MUSICKIT_KEY_ID` in `.env` ändern.
3. `docker compose up -d` (übernimmt die neue `.env`; ein bloßes `restart` tut das nicht).
4. Den alten Schlüssel im Portal widerrufen.

**Admin-PIN:** Mit `OZ_ADMIN_PIN` fragt die App beim Ändern einer Zuordnung einmal nach der PIN und merkt sie sich auf dem Gerät. Nach 5 falschen PINs innerhalb von 15 Minuten antwortet der Server dieser Besucher-IP bis zum Ende der 15 Minuten mit „Zu viele falsche PINs“ (`429`). Ein Neustart des Containers hebt die Sperre auf. Damit die Sperre den richtigen Besucher trifft, muss `X-Forwarded-For` ankommen (Abschnitt 3); sonst sieht die App nur die Adresse des Proxys und sperrt alle zugleich.

## 9. Online-Spiel: Grenzen

Räume (SPEC 17) liegen nur im Speicher; ein Neustart des Containers beendet alle. Eröffnen kann jeder ohne PIN, deshalb gelten Grenzen, einstellbar per Umgebungsvariable (`App__Rooms__…`, in Compose unter `environment:` ergänzen):

| Schlüssel | Standard | Bedeutung |
|---|---|---|
| `App:Rooms:MaxRooms` | `20` | Räume gleichzeitig auf dem Server |
| `App:Rooms:MaxRoomsPerIp` | `3` | offene Räume, die dieselbe Besucher-IP eröffnet hat |
| `App:Rooms:MaxUnknownCodesPerMinute` | `10` | unbekannte Raumcodes je IP und Minute, danach `429` bis zum Ende der Minute |
| `App:Rooms:IdleTimeout` | `00:30:00` | Raum endet nach dieser Zeit ohne Aktivität |
| `App:Rooms:MaxLifetime` | `06:00:00` | Raum endet spätestens nach dieser Zeit |
| `App:Rooms:HostGrace` | `00:02:00` | so lange darf der Spielleiter getrennt sein, dann übernimmt der nächste verbundene Spieler |
| `App:Rooms:PlayLead` | `00:00:02` | Vorlauf zwischen Ziehen einer Karte und dem gemeinsamen Start, damit die Geräte den Song vorbereiten können |

Auch hier gilt: Ohne `X-Forwarded-For` (Abschnitt 3) sehen alle Besucher wie der Proxy aus und teilen sich die Grenzen je IP.

## 10. Fehlersuche

| Beobachtung | Ursache und Abhilfe |
|---|---|
| App meldet, die Adresse sei bei Apple nicht freigegeben (`UNAUTHORIZED_ERROR`) | Die aufgerufene Adresse fehlt in `OZ_ALLOWED_ORIGINS` (genau so, mit `https://`, ohne `/` am Ende). Ändern, dann `docker compose up -d`. |
| `/api/musickit/token` liefert 503 | Team ID, Key ID oder Schlüsseldatei fehlen bzw. sind nicht lesbar; die genaue Meldung steht in der Antwort und im Log. Rechte der `.p8` prüfen (Abschnitt 2). |
| `docker compose ps` zeigt `unhealthy` | `docker compose logs ohrenzeuge`; häufig falsche Rechte am Volume nach einem Zurückspielen (`chown -R 1654:1654`). |
| Auf dem iPhone keine Wiedergabe, kein Scanner, keine Installation | Seite läuft nicht über HTTPS (Abschnitt 1). |
| Nach einem Update alte Oberfläche | App einmal schließen und neu öffnen; der Service Worker übernimmt die neue Version beim nächsten Start. Bleibt es dabei: Cacht der Proxy selbst? (Abschnitt 4) |
| Gedruckte QR-Codes zeigen `http://…` oder eine interne Adresse | `OZ_PUBLIC_BASE_URL` setzen. |
| Online-Spiel: Lobby zeigt dauernd „Verbinde neu …“, Spieler erscheinen ständig als getrennt | Proxy leitet WebSockets nicht durch oder kappt sie nach kurzer Zeit (Abschnitt 3). Im Browser unter Netzwerk nach `/hub/rooms` sehen: Statuscode `101` ist richtig. |
| Online-Spiel: „Von deinem Anschluss sind schon 3 Räume offen“, obwohl nur einer läuft | Alte Räume mit getrennten Spielern leben bis zu 30 min weiter; oder alle Besucher kommen mit der Proxy-Adresse an (Abschnitt 3). |
| Pipeline wird abgelehnt: „image name should be a string“ | Ein Job heißt wie ein globales Schlüsselwort (`image`, `services` …). Job umbenennen. |
| Pipeline-Job `build:image`: „UNAUTHORIZED“ beim Hochladen | Container-Registry im Projekt nicht aktiv (Abschnitt 0). |
| Pipeline-Job `smoke:image`: `curl` scheitert nach 60 s | Die App startet im Image nicht. Das Service-Log steht im Job-Protokoll (bei Kubernetes: `CI_DEBUG_SERVICES: "true"` als Variable setzen). |
| `docker compose pull`: „unauthorized“ / „denied“ | `docker login <registry>` mit Deploy-Token (`read_registry`) fehlt oder ist abgelaufen. |

## 11. Eigene Musikdateien

Neben Apple Music kann der Server eigene MP3-Dateien abspielen (SPEC 18). **Hat eine Karte eine Datei, spielt immer die Datei**; Apple Music ist dann nur der Rückfall. Die Dateien und ihre Rechte verantwortet der Betreiber (Privatkopien eigener CDs, DRM-freie Käufe). Sie gehören nie ins Repository und nie ins Image.

**Einrichten (Compose):**

1. In `.env` einen Musik-Code setzen: `OZ_MUSIC_CODE=…`. Ohne Code sind die Dateien gesperrt, und alles läuft über Apple Music (Warnung im Log). Der Code ist getrennt von der Admin-PIN.
2. MP3s nach `docker/audio/{slug}/` legen (bzw. in `OZ_AUDIO_DIR`), je Edition ein Unterordner mit dem `slug` der Edition, Unterordner darin erlaubt. Für UID 1654 lesbar lassen (`chmod -R a+rX docker/audio`).
3. In der Editionsdatei bekommt jede Karte mit Datei das Feld `"audio": "Dateiname.mp3"` (relativ zu `{slug}/`, Format in `docs/EDITIONEN.md`, Abschnitt 9).
4. Optional ein Cover je Song: Bild mit demselben Namen neben der MP3 (`Dateiname.jpg` oder `.png`). Sonst übernimmt „Karten vorbereiten“ › „Cover aus den MP3-Dateien übernehmen“ das eingebettete Bild aus den Tags (nach `/data/covers/`).
5. `docker compose up -d` (nicht nur `restart`, wenn sich `.env` geändert hat). Im Log steht je Edition „Musikdateien {slug}: n von m Karten mit audio gefunden“, fehlende oder unlesbare Dateien als Warnung mit Kartennummern. Neue Dateien gelten nach einem Neustart. Eingelesen wird im Hintergrund (Abschluss: „Musikdateien eingelesen in … s“), `/healthz` antwortet also sofort. Bis dahin warten Anfragen an `/api` und `/hub` bis zu 30 Sekunden (`App__AudioScanWait`, z. B. `00:01:00`) und bekommen danach `503` mit „Der Server liest gerade die Musikdateien ein …“.

**In Kubernetes** setzt das Image `App__AudioPath=/data/audio`; der Ordner ist ein Unterordner des Daten-Volumes (beim hostPath `<datenordner>/audio/{slug}/`). Den Musik-Code als Umgebungsvariable `App__MusicCode` aus einem Secret setzen.

**Format:** nur MP3; 128 kbit/s reichen fürs Raten. Andere Formate vorher selbst umwandeln (z. B. `ffmpeg -i song.flac -b:a 128k song.mp3`). Titel, Interpret und Cover in den Tags stören nicht: Der Server liefert die Datei ohne Tags aus. Album und Jahr aus den Tags zeigt die App beim Auflösen; fehlen sie, kommen sie über die Apple-ID der Karte von Apple.

**Musik-Code auf den Geräten:** Wer eine Karte mit Datei öffnet, gibt den Code oben über „Musik-Code“ einmal ein und bekommt ein Cookie für 180 Tage. Im Online-Spiel braucht ihn nur, wer den Raum eröffnet: Dann spielt der Raum Dateien, Mitspieler laden sie über eine Adresse mit Zufallswert, die nur für den aktuellen Song gilt. Ein neuer `OZ_MUSIC_CODE` macht alle alten Cookies ungültig. Nach 5 falschen Codes in 15 Minuten antwortet der Server dieser Besucher-IP mit `429` (wie bei der Admin-PIN, Abschnitt 8).

**Speicher und Bandbreite** bei 128 kbit/s: etwa 1 MB je Minute, ein Song rund 3,5 MB, 1.000 Songs rund 3,5 GB. Im Online-Spiel lädt jedes Gerät den Song selbst: 8 Spieler rund 28 MB je Zug, ein Spiel mit 40 Zügen bis rund 1,1 GB Upload vom Server; Mitspieler über Mobilfunk laden rund 140 MB je Spiel.
