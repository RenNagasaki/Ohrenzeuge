# Song-Zuordnungen (`Overrides/`) – Hinweise für Claude

Ausgelagert aus der Root-`CLAUDE.md` (Regeln, Struktur und Verweise stehen dort).

  - `Overrides/`: `JsonFileOverrideStore` (Singleton; `overrides.json` unter `App:DataPath`, im Speicher als unveränderlicher Stand, Schreiben unter `SemaphoreSlim` atomar über Temp-Datei + `File.Move`; kaputte Datei wird nach `overrides.kaputt-*.json` verschoben), `EffectiveAppleId` (Vorrang **manual > appleId der Edition > auto**), `AdminPinFilter` (Header `X-Admin-Pin`, nur wenn `App:AdminPin` gesetzt), `OverrideEndpoints` (PUT/DELETE `…/cards/{card}/apple-id`; PUT `auto` auf `manual` → 409 mit gültigem Stand; DELETE idempotent, liefert gültigen Stand).
