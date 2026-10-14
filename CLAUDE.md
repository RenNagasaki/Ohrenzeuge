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
- Wenn etwas aus der Spezifikation technisch nicht geht: Ursache erklären und Alternativen vorschlagen, statt still den Umfang zu ändern.

## Stand und Struktur

- Fertig: **Meilenstein 1** (Grundgerüst). Nächster: Meilenstein 2 (Wiedergabe-Durchstich).
- Prüfkommando: `node .claude/verify.js` (Build, alle xUnit-Tests, `node --check` für `app.js`/`sw.js`).
- Ziel-Framework zentral in `Directory.Build.props` (zurzeit `net9.0`, weil nur das .NET-9-SDK installiert ist; LTS wäre `net10.0`).
- `src/Ohrenzeuge.Web/`
  - `Program.cs`: DI, `/api`-Middleware setzt `Cache-Control: no-store`, `/healthz`, JSON-404 für unbekannte `/api/*`.
  - `Configuration/`: `AppOptions` (`App:*`), `MusicKitOptions` (`MusicKit:*`), `ContentPaths` (relative Pfade gelten ab Content-Root = Projektordner).
  - `Editions/`: `EditionLoader` (statisch, parst + validiert, liefert Fehlerliste; fehlerhafte Edition wird übersprungen), `EditionCatalog` (Singleton, lädt beim Start), `EditionEndpoints` (`/api/editions`, `/api/editions/{slug}/cards`).
  - `MusicKit/`: `MusicKitTokenSigner` (ES256 ohne JWT-Bibliothek), `MusicKitTokenService` (Cache, neu signieren bei < 24 h Restlaufzeit, `TimeProvider`), Endpoint liefert 503 + `{ error }` ohne Schlüssel.
  - `wwwroot/`: Frontend aus `reference/prototype/`. Lädt Editionen + Karten über die API, Token über `/api/musickit/token`. `localStorage`-Schlüssel mit Präfix `oz-`, Karten immer als `slug/karte`.
- `tests/Ohrenzeuge.Tests/`: xUnit; `ApiTests` nutzt `WebApplicationFactory` mit Temp-Editionsordner. Test-Edition ohne `work` in `TestData/editions/`.

## Stolperfallen (lokal)

- Die Development-appsettings-Datei ist durch den globalen Secret-Hook für Claude gesperrt. Lokale Pfade (`App:EditionsPath`, `App:DataPath`) stehen deshalb als Umgebungsvariablen in `Properties/launchSettings.json`.
- Tests überschreiben `MusicKit:*` mit leeren Werten, damit echte user-secrets des Entwicklers nicht einfließen.
