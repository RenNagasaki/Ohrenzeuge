#!/usr/bin/env node
// .claude/verify.js — das EINE Prüfkommando dieses Projekts.
//
// Aufruf:  node .claude/verify.js      (keine Argumente, aus dem Repo-Wurzelverzeichnis)
//
// Vertrag (global, siehe CLAUDE.md, 'Verify-Konvention'):
//   exit 0        = Build UND Tests grün
//   exit != 0     = kaputt; stdout/stderr enthalten den ersten echten Fehler
//
// Wozu: Subagenten (auch guenstige Modelle) pruefen ihre eigene Arbeit, ohne
// die Toolchain zu kennen. Deshalb NIE mit exit 0 aussteigen, wenn nichts
// geprueft wurde — 'nicht konfiguriert' ist ein FEHLER, kein Erfolg.
//
// Node und nicht PowerShell, damit dieselbe Datei auf Windows und macOS laeuft:
// node ist durch die Hooks ohnehin Pflicht, pwsh waere ein zweites Laufzeitsystem.
//

const { spawnSync } = require("child_process");
const fs = require("fs");
const path = require("path");

const root = path.resolve(__dirname, "..");

// Ein Aufruf. Die Ausgabe geht unveraendert durch, damit der erste echte
// Fehler im Klartext sichtbar bleibt statt in einem Puffer zu verschwinden.
function run(cmd, args) {
  // Windows loest npm/npx/yarn/pnpm nur ueber ihre .cmd-Wrapper auf.
  const win = process.platform === "win32";
  const bin = win && /^(npm|npx|yarn|pnpm)$/.test(cmd) ? `${cmd}.cmd` : cmd;
  const r = spawnSync(bin, args, { stdio: "inherit", cwd: root });
  if (r.error) {
    console.error(`verify: '${cmd}' nicht ausfuehrbar — ${r.error.message}`);
    return 127;
  }
  return r.status === null ? 1 : r.status;
}

// Ein Schritt, der gruen sein MUSS: beim ersten roten ist Schluss.
function step(cmd, args) {
  const code = run(cmd, args);
  if (code !== 0) process.exit(code);
}

function fail(msg) {
  console.error(`verify: ${msg}`);
  process.exit(2);
}

// .NET-Solution: Build (0 Fehler) und alle xUnit-Tests.
if (!fs.existsSync(path.join(root, "Ohrenzeuge.sln"))) fail("Ohrenzeuge.sln nicht gefunden");
// Eigener Ausgabeordner (unter obj/, also gitignored): Ein laufendes `dotnet run` sperrt bin/…/Ohrenzeuge.Web.exe,
// der normale Build bräche dann ab. Er muss im Repo liegen, weil die Tests die Wurzel über Ohrenzeuge.sln suchen.
const artifacts = ["--artifacts-path", path.join("obj", "verify-artifacts")];
step("dotnet", ["build", "Ohrenzeuge.sln", ...artifacts, "--nologo", "-v", "q", "-clp:ErrorsOnly"]);
step("dotnet", ["test", "Ohrenzeuge.sln", ...artifacts, "--no-build", "--nologo", "-v", "q"]);
// Frontend ohne Build-Schritt: zumindest Syntax der Skripte pruefen.
for (const f of ["version.js", "editions.js", "keys.js", "volume.js", "matching.js", "prepare.js", "audio.js", "rooms.js", "favorites.js", "app.js", "sw.js"]) step("node", ["--check", path.join(root, "src/Ohrenzeuge.Web/wwwroot", f)]);
// Reine Frontend-Logik: node:test unter tests/js (Dateien explizit, kein Glob-Verhalten je Node-Version).
const jsTests = path.join(root, "tests/js");
const jsFiles = fs.readdirSync(jsTests).filter((f) => f.endsWith(".test.js")).map((f) => path.join(jsTests, f));
if (jsFiles.length === 0) fail("keine JS-Tests unter tests/js gefunden");
step("node", ["--test", ...jsFiles]);
console.log("verify: gruen");
