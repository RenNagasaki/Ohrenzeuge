# Ohrenzeuge – Hinweise für Claude

- Die vollständige Spezifikation steht in `docs/SPEC.md`. Vor jeder Arbeit lesen und sich daran halten.
- Arbeite in den Meilensteinen aus Abschnitt 15 der Spezifikation. Nach jedem Meilenstein zusammenfassen und auf Freigabe warten.
- Das Projekt heißt **Ohrenzeuge**. Im Prototyp steht noch „HittingStar", das wird überall ersetzt.
- `reference/prototype/` ist die Grundlage für das Frontend: übernehmen und weiterentwickeln, nicht neu erfinden.
- Songs sind in Editionen organisiert (`data/editions/*.json`). Eine neue Edition darf keine Codeänderung erfordern. Kartennummern sind nur innerhalb einer Edition eindeutig.
- Editionsdateien nicht umformatieren oder Einträge ändern, ohne zu fragen. Keine eigenen Songlisten für neue Editionen erfinden.
- Backend in C# (ASP.NET Core Minimal API), Frontend in Vanilla HTML/CSS/JS ohne Build-Schritt.
- Oberfläche auf Deutsch, Code und Bezeichner auf Englisch.
- Niemals Geheimnisse (`*.p8`, Tokens, PINs) ins Repository schreiben.
- Bei NuGet-Fehler 401: Repository-`nuget.config` mit `<clear />` und nur nuget.org verwenden.
- Nur Apple Music als Quelle. Spotify und YouTube sind endgültig verworfen (SPEC §2), auch für den späteren Online-Multiplayer (Meilenstein 10, SPEC §17, erst nach Version 1).
- Wenn etwas aus der Spezifikation technisch nicht geht: Ursache erklären und Alternativen vorschlagen, statt still den Umfang zu ändern.

## Stand und Struktur

- Fertig: **Meilenstein 1** (Grundgerüst) und **Meilenstein 3** (Zuordnungen). **Meilenstein 2** (Wiedergabe-Durchstich): vom User am PC und auf dem iPhone in Safari mit Anmeldung bestätigt (Start dort 2–3 s nach Tipp, Sperrbildschirm zeigt nur „KS-…“). **Offen: Anmeldung in der installierten PWA** (SPEC §8.5) — der User testet sie bewusst erst nach allen Meilensteinen. Nächster: Meilenstein 4.
- Prüfkommando: `node .claude/verify.js` (Build, alle xUnit-Tests, `node --check` für `app.js`/`sw.js`).
- Ziel-Framework zentral in `Directory.Build.props` (zurzeit `net9.0`, weil nur das .NET-9-SDK installiert ist; LTS wäre `net10.0`).
- `src/Ohrenzeuge.Web/`
  - `Program.cs`: DI, `/api`-Middleware setzt `Cache-Control: no-store`, `/healthz`, JSON-404 für unbekannte `/api/*`.
  - `Configuration/`: `AppOptions` (`App:*`), `MusicKitOptions` (`MusicKit:*`), `ContentPaths` (relative Pfade gelten ab Content-Root = Projektordner).
  - `Editions/`: `EditionLoader` (statisch, parst + validiert, liefert Fehlerliste; fehlerhafte Edition wird übersprungen), `EditionCatalog` (Singleton, lädt beim Start), `EditionEndpoints` (`/api/editions`, `/api/editions/{slug}/cards`).
  - `Overrides/`: `JsonFileOverrideStore` (Singleton; `overrides.json` unter `App:DataPath`, im Speicher als unveränderlicher Stand, Schreiben unter `SemaphoreSlim` atomar über Temp-Datei + `File.Move`; kaputte Datei wird nach `overrides.kaputt-*.json` verschoben), `EffectiveAppleId` (Vorrang **manual > appleId der Edition > auto**), `AdminPinFilter` (Header `X-Admin-Pin`, nur wenn `App:AdminPin` gesetzt), `OverrideEndpoints` (PUT/DELETE `…/cards/{card}/apple-id`; PUT `auto` auf `manual` → 409 mit gültigem Stand; DELETE idempotent, liefert gültigen Stand).
  - `MusicKit/`: `MusicKitTokenSigner` (ES256 ohne JWT-Bibliothek), `MusicKitTokenService` (Cache, neu signieren bei < 24 h Restlaufzeit, `TimeProvider`), Endpoint liefert 503 + `{ error }` ohne Schlüssel.
  - `wwwroot/`: Frontend aus `reference/prototype/`. Lädt Editionen + Karten über die API, Token über `/api/musickit/token`. `localStorage`-Schlüssel mit Präfix `oz-` (`oz-played`, `oz-last-edition`, `oz-admin-pin`). Apple-IDs kommen nur vom Server: Suchtreffer per PUT `auto` (fire-and-forget), Picker per PUT `manual` (fragt bei 401 einmal nach der PIN), „Gespeicherte Zuordnung entfernen“ per DELETE.
- `tests/Ohrenzeuge.Tests/`: xUnit; `OhrenzeugeFactory` (`WebApplicationFactory`, Temp-Editions- und Datenordner, `AdminPin` überschreibbar → `PinProtectedFactory`). Eine Fixture je Testklasse; schreibende Tests einer Klasse nutzen verschiedene Karten. Test-Edition ohne `work` in `TestData/editions/`.
- Wiedergabe (`app.js`): `music.previewOnly` folgt dem Anmeldestatus (`syncAuthorization`). Ohne Anmeldung ist MusicKits Nutzer-Storefront `us`; ohne `previewOnly` wirft `setQueue` dann `CONTENT_EQUIVALENT`. `play()` immer ohne vorheriges `await` im Tipp-Handler. `queueSong` = `setQueue` + undokumentiertes `music._services.mediaItemPlayback.prepareToPlay(queue.items[0])` (holt Stream, DRM-Schlüssel, Puffer vorab; ohne das dauert der Start mit Anmeldung Sekunden; best-effort, im Vorschau-Modus übersprungen). Konsole meldet „Song vorbereitet in … ms“ und „Ton nach … ms“ (gemessen bis `currentPlaybackTime > 0`, `isPlaying` kommt sofort). Nach der Anmeldung kann das Konto-Land noch auf MusicKits Standard `us` stehen → `CONTENT_EQUIVALENT`; `refreshUserStorefront` lädt es über das undokumentierte `music._services.apiManager.store.storekit.requestStorefrontCountryCode()` nach (beim Start, nach Anmeldung und als einmaliger Retry in `queueSong`). Am Vorschau-Ende meldet MusicKit `stopped` (nicht `ended`). `configure()` klappt auch bei falscher Origin; erst Katalogaufrufe liefern `UNAUTHORIZED_ERROR`, deshalb ein Probe-Aufruf nach dem Start.
- Browser-Test ohne Pakete: Edge headless per CDP (Node 24 hat `WebSocket`), Ausdrücke per `Runtime.evaluate`; die top-level-Bindungen `state`, `loadFromInput`, `togglePlay`, `reveal` sind dort erreichbar.
- iPhone-Test: `cloudflared tunnel --url http://localhost:5080`; Tunnel-Origin in PowerShell per `$env:App__AllowedOrigins = "http://localhost:5080;https://<name>.trycloudflare.com"` vor `dotnet run` (Umgebungsvariable schlägt die lokale Datei). Nicht `dotnet run … -- "--App:…"` in PowerShell: kommt als `----App:…` an und wird ignoriert (in Bash geht es).
- Service-Worker-Cache-Version (`VERSION` in `sw.js`) bei jeder Frontend-Änderung hochzählen.

## Stolperfallen (lokal)

- Die Development-appsettings-Datei ist durch den globalen Secret-Hook für Claude gesperrt. Lokale Pfade (`App:EditionsPath`, `App:DataPath`) stehen deshalb als Umgebungsvariablen in `Properties/launchSettings.json`.
- Lokale Geheimnisse: gitignorte `appsettings.Local.json` im Projektordner (`Configuration/LocalSettings.cs`; optional, vor der LETZTEN Umgebungsvariablen-Quelle einsortiert, weil `WebApplicationBuilder` vorn schon `DOTNET_`/`ASPNETCORE_`-Quellen hat; im csproj von Build und Publish ausgeschlossen). Alternativ user-secrets. Für Claude per Hook und Berechtigung gesperrt — nie lesen, auch nicht per Umweg.
- Tests überschreiben `MusicKit:*` und `App:AdminPin`, damit echte lokale Geheimnisse des Entwicklers nicht einfließen.
