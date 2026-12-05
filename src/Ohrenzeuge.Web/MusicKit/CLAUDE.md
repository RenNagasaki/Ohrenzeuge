# MusicKit-Token (`MusicKit/`) – Hinweise für Claude

Ausgelagert aus der Root-`CLAUDE.md` (Regeln, Struktur und Verweise stehen dort).

  - `MusicKit/`: `MusicKitTokenSigner` (ES256 ohne JWT-Bibliothek), `MusicKitTokenService` (Cache, neu signieren bei < 24 h Restlaufzeit, `TimeProvider`), Endpoint liefert 503 + `{ error }` ohne Schlüssel.
