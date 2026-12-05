# Betrieb hinter dem Proxy (`Hosting/`) – Hinweise für Claude

Ausgelagert aus der Root-`CLAUDE.md` (Regeln, Struktur und Verweise stehen dort).

  - `Hosting/` (SPEC 10): `TrustedProxies` (`App:TrustedProxies` → `ForwardedHeadersOptions`, XFF + XFP, `ForwardLimit = null`, Loopback immer; ungültige Einträge als Warnung beim Start), `StaticCachePolicy` (wwwroot ohne Dateiversionen → `no-cache`, nur `/icons/` 1 Tag; `/api` und `/healthz` → `no-store` per Middleware), `HealthCheckCommand` (`--healthcheck` am Anfang von `Program.cs`: fragt `/healthz` auf dem ersten Port aus `ASPNETCORE_HTTP_PORTS` ab, weil das ASP.NET-Image kein curl hat). `Overrides/PinAttemptLimiter`: 5 falsche PINs in 15 min je Besucher-IP → 429 mit `Retry-After` (nur im Speicher; fehlende PIN zählt nicht).
