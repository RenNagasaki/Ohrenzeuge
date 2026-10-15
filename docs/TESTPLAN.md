# Manueller Testplan

Was die automatischen Tests (`node .claude/verify.js`, siehe README) nicht abdecken: echte Geräte, Apple Music, Kamera, Drucker, Container. Vor einem Release einmal komplett durchgehen, nach kleineren Änderungen die betroffenen Abschnitte.

Jeder Schritt nennt, was passieren soll. Weicht etwas ab: Gerät, Browser, Schritt und Meldung notieren (bei Wiedergabeproblemen auch die Konsole, am PC F12).

**Vorbereitung**

- Server erreichbar über HTTPS unter der echten Adresse (oder lokal per mkcert, README „Auf dem iPhone im WLAN testen“). Die Adresse steht in `App:AllowedOrigins`.
- `App:AdminPin` gesetzt, um den PIN-Schutz mitzutesten.
- Ein paar gedruckte Karten (Abschnitt 8) oder das PDF auf einem zweiten Bildschirm.
- iPhone mit Apple-Music-Abo; ein PC mit Edge oder Chrome und Webcam.

## 1. iPhone: PWA installieren und starten

- [ ] In Safari die Adresse öffnen → die App lädt, oben steht „Ohrenzeuge“, darunter die Editionsliste.
- [ ] Teilen › „Zum Home-Bildschirm“ → Icon mit Ohr-und-Ticket-Motiv, Name „Ohrenzeuge“.
- [ ] App vom Home-Bildschirm starten → Vollbild ohne Safari-Leiste.
- [ ] Ohne Anmeldung steht ein Hinweis, dass nur 30-Sekunden-Vorschauen laufen; der Knopf oben zeigt „Nur Vorschau · Verbinden“.

## 2. Apple Music verbinden

- [ ] In der installierten PWA auf „Verbinden“ tippen → Apple-Anmeldung erscheint, nach der Anmeldung zeigt der Knopf „Apple Music verbunden“ und der Vorschau-Hinweis verschwindet. **Bekanntes Risiko (SPEC 8.5):** Klappt das Popup in der PWA nicht, Ergebnis genau notieren und denselben Schritt in Safari wiederholen.
- [ ] App komplett schließen (vom App-Umschalter wischen) und neu starten → weiterhin verbunden.
- [ ] Ein Song läuft länger als 30 Sekunden (ganzer Song statt Vorschau).

## 3. Edition wählen

- [ ] Mit nur einer Edition: Sie ist ohne Checkbox aktiv.
- [ ] Mit mehreren Editionen (Abschnitt 10): Name, Farbe und Kartenanzahl stehen in der Liste; die letzte aktive Edition lässt sich nicht abwählen.
- [ ] Auswahl ändern, App neu starten → Auswahl ist erhalten.

## 4. Karte laden

- [ ] **In-App-Scanner:** Scanner öffnen, Kamerazugriff erlauben, gedruckte Karte in den Rahmen halten → Scanner schließt, Ticket zeigt Editionsname und Nummer (`0042`) in der Editionsfarbe.
- [ ] Einen fremden QR-Code scannen (z. B. eine Website) → Warnung im Scanner, der Scanner bleibt offen.
- [ ] **iPhone-Kamera-App:** Karte scannen, Link öffnen → Safari öffnet die App direkt mit dieser Karte.
- [ ] **Eingabe:** `KS-42`, `KS42` und `42` laden dieselbe Karte. Mit mehreren aktiven Editionen, die alle eine 42 haben, fragt die App bei `42` nach der Edition.
- [ ] Unbekannte Nummer (`KS-9999`) → verständliche Meldung, nichts lädt.
- [ ] **Zufällige Karte:** mehrmals ziehen → keine Karte doppelt, solange noch ungespielte da sind; „gespielt“ zählt mit und lässt sich zurücksetzen.

## 5. Abspielen und Spoiler-Schutz

- [ ] Vor dem Auflösen steht nirgends Titel, Interpret oder Werk: nicht auf dem Ticket, nicht im Tab-Titel. (Am PC zusätzlich in den Entwicklertools im DOM nach dem Songtitel suchen → kein Fund.)
- [ ] Auf „Abspielen“ tippen → Ton nach wenigen Sekunden, Equalizer-Balken im Ticket-Abriss bewegen sich.
- [ ] Pause und „Von vorn“ funktionieren.
- [ ] **Sperrbildschirm und Kontrollzentrum** während der Wiedergabe ansehen → möglichst nur „Kino & Serie · 0042 / Ohrenzeuge“ bzw. „KS-…“, kein Songtitel und kein Cover. Best-effort (SPEC 8.3): Abweichungen notieren, sie sind kein Abbruchgrund.

## 6. Auflösen

- [ ] „Auflösen“ → großes Jahr aus der Edition (nicht das Apple-Jahr), darunter Werkblock mit Typ · Werkjahr, Werkname und Titelbild (falls schon gefunden), dann Titel, Interpret, Album und Apple-Cover beim Song.
- [ ] Die Musik läuft beim Auflösen weiter.
- [ ] Eine Karte, deren Apple-Veröffentlichungsjahr abweicht (Soundtrack-Compilation) → angezeigt wird trotzdem das Jahr der Karte.
- [ ] „Nächste Karte“ stoppt die Wiedergabe und setzt die Ansicht zurück.

## 7. Falschen Treffer korrigieren

- [ ] Bei einer Karte „Falscher Song? Anderen Treffer wählen“ → Suche mit vorbelegtem Begriff, Liste mit Treffern.
- [ ] Einen anderen Treffer wählen → App fragt einmal nach der PIN; falsche PIN → Fehlermeldung, richtige PIN → gespeichert, der neue Song spielt.
- [ ] Dieselbe Karte am PC laden → dort spielt ebenfalls der gewählte Song (Zuordnung gilt auf allen Geräten).
- [ ] „Gespeicherte Zuordnung entfernen“ → die Karte nutzt wieder die automatische Suche.
- [ ] Sechs falsche PINs hintereinander (auf einem Testgerät, `oz-admin-pin` vorher aus dem Speicher löschen oder in einem privaten Fenster) → ab dem sechsten Versuch „Zu viele falsche PINs“, nach 15 Minuten geht es wieder.

- [ ] „Karten vorbereiten“ (unter der Editionsliste): Zähler „… von 1.028 Karten haben einen Treffer“, „Vorbereiten“ fragt einmal nach der PIN, Fortschritt läuft, kein Titel erscheint. Schließen bricht ab; ein neuer Lauf macht bei den noch fehlenden Karten weiter. Am Ende stehen Karten ohne Treffer als `KS-0042` da; eine davon laden und über „Anderen Treffer wählen“ zuordnen → Zähler steigt um eins.

## 8. Karten drucken

- [ ] Am PC „Karten drucken“: Edition wählen, Bereich `1` bis `24`, Spielregeln an → PDF öffnet in einem neuen Tab.
- [ ] Erste Seite Spielregeln, danach abwechselnd Vorder- und Rückseiten; 3 × 4 Karten je Seite mit Schnittmarken.
- [ ] Beidseitig über die **lange Kante** drucken → Vorder- und Rückseite liegen übereinander (Schnittmarken gegen das Licht prüfen), die QR-Codes gehören zur Rückseite derselben Karte.
- [ ] Gedruckten QR-Code mit der App scannen → richtige Karte; Rückseite zeigt dasselbe Jahr wie „Auflösen“.

## 9. PC mit Tastatur

- [ ] Fenster breiter als 900 px → zwei Spalten, rechts der gestrichelte Platzhalter, nach dem Auflösen die dunkle Karte mit Rand in der Editionsfarbe.
- [ ] Ziffern tippen (ohne vorher ins Feld zu klicken) → landen im Nummernfeld; Enter lädt die Karte.
- [ ] Leertaste = Abspielen/Pause, `R` = von vorn, `A` = Auflösen, `N` = nächste Karte, `?` bzw. Knopf „Tastenkürzel“ = Legende, `Esc` schließt Scanner, Dialoge und Legende.
- [ ] Im Nummernfeld bzw. im Suchfeld des Trefferdialogs lösen Buchstaben und Leertaste keine Kürzel aus.
- [ ] Strg+R lädt die Seite neu (kein „von vorn“).
- [ ] Webcam-Scanner funktioniert mit einer gedruckten Karte.
- [ ] Fenster schmal ziehen → einspaltiges Handy-Layout ohne waagerechten Bildlauf.

## 10. Server: Neustart und neue Edition

- [ ] Eine Zuordnung von Hand setzen (Abschnitt 7), dann `docker compose restart ohrenzeuge` (oder `docker compose down && docker compose up -d`) → die Karte spielt weiter den gewählten Song; `GET /api/editions/kino-serie/cards` zeigt `appleIdSource: "manual"`.
- [ ] Titelbilder sind nach dem Neustart noch da und werden nicht neu gesucht (Log).
- [ ] Eigene Edition nach `docs/EDITIONEN.md` als Datei in den Ordner für eigene Editionen legen, Container neu starten → Log „Edition geladen: … mit n Karten (eigene)“, `/healthz` zählt eine Edition mehr, die App zeigt sie in der Liste (zunächst nicht aktiviert). Die Standard-Editionen aus dem Image sind weiter da.
- [ ] Absichtlich kaputte Edition (z. B. doppelte Kartennummer) dazulegen und neu starten → Fehler im Log, diese Edition fehlt, alle anderen laden.
- [ ] Die Kartennummer `1` der neuen Edition laden → Eingabe mit dem neuen Kürzel funktioniert, `1` allein fragt nach der Edition.

## 11. Randfälle

- [ ] Flugmodus, App starten → sie startet und zeigt einen klaren Hinweis statt einer leeren Seite.
- [ ] Server ohne MusicKit-Schlüssel starten → App zeigt einen verständlichen Hinweis, Editionen und PDF funktionieren trotzdem.
- [ ] Aufruf über eine Adresse, die nicht in `App:AllowedOrigins` steht → Hinweis nennt genau diese Adresse.
- [ ] Nach einem Update der App (neues Image) öffnet das iPhone beim nächsten Start die neue Version.
