# Manueller Testplan

Was die automatischen Tests (`node .claude/verify.js`, siehe README) nicht abdecken: echte Geräte, Apple Music, Kamera, Drucker, Container, das Online-Spiel mit mehreren Geräten. Vor einem Release einmal komplett durchgehen, nach kleineren Änderungen die betroffenen Abschnitte.

Jeder Schritt nennt, was passieren soll. Weicht etwas ab: Gerät, Browser, Schritt und Meldung notieren (bei Wiedergabeproblemen auch die Konsole, am PC F12).

**Vorbereitung**

- Server erreichbar über HTTPS unter der echten Adresse (oder lokal per mkcert, README „Auf dem iPhone im WLAN testen“). Die Adresse steht in `App:AllowedOrigins`.
- `App:AdminPin` gesetzt, um den PIN-Schutz mitzutesten.
- Ein paar gedruckte Karten (Abschnitt 8) oder das PDF auf einem zweiten Bildschirm.
- iPhone mit Apple-Music-Abo; ein PC mit Edge oder Chrome und Webcam.
- Für das Online-Spiel (Abschnitte 12–17) mindestens drei Spieler: das iPhone und am PC zwei getrennte Browser-Profile (z. B. Edge und Edge InPrivate, oder Edge und Chrome; zwei Tabs desselben Profils teilen sich einen Platz). Wenn möglich ein zweites Handy ohne Apple-Music-Anmeldung. Die Edition ist vorbereitet (Abschnitt 7, „Karten vorbereiten“), sonst ist keine Karte spielbar.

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
- [ ] Autoplay: Nach dem ersten Tipp seit dem Öffnen (z. B. „Zufällige Karte ziehen“, „Laden“, Scan) startet jede neu geladene Karte von selbst, ohne Play. Seite über einen Kartenlink frisch öffnen → die Karte wartet auf Play.
- [ ] Pause und „Von vorn“ funktionieren.
- [ ] **Sperrbildschirm und Kontrollzentrum** während der Wiedergabe ansehen → möglichst nur „Kino & Serie · 0042 / Ohrenzeuge“ bzw. „KS-…“, kein Songtitel und kein Cover. Best-effort (SPEC 8.3): Abweichungen notieren, sie sind kein Abbruchgrund.

## 6. Auflösen

- [ ] „Auflösen“ → großes Jahr aus der Edition (nicht das Apple-Jahr), darunter Werkblock mit Typ · Werkjahr, Werkname und Titelbild (falls schon gefunden), dann Titel, Interpret, Album und Apple-Cover beim Song.
- [ ] Die Musik läuft beim Auflösen weiter.
- [ ] Eine Karte, deren Apple-Veröffentlichungsjahr abweicht (Soundtrack-Compilation) → angezeigt wird trotzdem das Jahr der Karte.
- [ ] „Nächste Karte“ stoppt die Wiedergabe und setzt die Ansicht zurück.
- [ ] Karte mit `youtube` (eigene kino-serie): vor dem Auflösen kein Hinweis auf ein Video; nach dem Auflösen steht das Video (16:9) direkt unter Cover und Songangaben und startet nicht von selbst. Video starten → der Song pausiert. Vollbild geht. Nächste Karte → Player ist weg. Karte ohne `youtube` → kein Video.
- [ ] Beim Auflösen steht „Quelle: eigene Musikdatei“ (mit Musik-Code) bzw. „Quelle: Apple Music“, ohne Anmeldung mit „· 30-Sekunden-Vorschau“.
- [ ] Im Online-Spiel dasselbe nach dem Auflösen; das Video zu starten pausiert nur das eigene Gerät, die anderen hören weiter. Die Quelle zeigt „· 30-Sekunden-Stück“, wenn der Raum Zufallsstücke spielt.

## 7. Falschen Treffer korrigieren

- [ ] Bei einer Karte „Falscher Song? Anderen Treffer wählen“ → Suche mit vorbelegtem Begriff, Liste mit Treffern.
- [ ] Einen anderen Treffer wählen → App fragt einmal nach der PIN; falsche PIN → Fehlermeldung, richtige PIN → gespeichert, der neue Song spielt.
- [ ] Dieselbe Karte am PC laden → dort spielt ebenfalls der gewählte Song (Zuordnung gilt auf allen Geräten).
- [ ] „Gespeicherte Zuordnung entfernen“ → die Karte nutzt wieder die automatische Suche.
- [ ] Sechs falsche PINs hintereinander (auf einem Testgerät, `oz-admin-pin` vorher aus dem Speicher löschen oder in einem privaten Fenster) → ab dem sechsten Versuch „Zu viele falsche PINs“, nach 15 Minuten geht es wieder.

- [ ] „Karten vorbereiten“ (unter der Editionsliste): Zähler „… von 602 Karten haben einen Treffer“, „Vorbereiten“ fragt einmal nach der PIN, Fortschritt läuft, kein Titel erscheint. Schließen bricht ab; ein neuer Lauf macht bei den noch fehlenden Karten weiter. Am Ende stehen Karten ohne Treffer als `KS-0042` da; eine davon laden und über „Anderen Treffer wählen“ zuordnen → Zähler steigt um eins.

## 8. Karten drucken

- [ ] Am PC „Karten drucken“: Edition wählen, Bereich `1` bis `24`, Spielregeln an → PDF öffnet in einem neuen Tab.
- [ ] Erste Seite Spielregeln, danach abwechselnd Vorder- und Rückseiten; 3 × 4 Karten je Seite mit Schnittmarken.
- [ ] Beidseitig über die **lange Kante** drucken → Vorder- und Rückseite liegen übereinander (Schnittmarken gegen das Licht prüfen), die QR-Codes gehören zur Rückseite derselben Karte.
- [ ] Gedruckten QR-Code mit der App scannen → richtige Karte; Rückseite zeigt dasselbe Jahr wie „Auflösen“.
- [ ] Im selben Dialog „Bilder herunterladen (ZIP)“ ohne Hintergrund (ggf. Admin-PIN eingeben) → ZIP mit `Front/` und `Back/`, je Karte `KS001-Front.png`/`KS001-Back.png`, 896 × 896 Pixel; auf beiden Seiten Rahmen in der Editionsfarbe bis an den Bildrand, Innenfläche mit abgerundeten Ecken (auch im PDF).
- [ ] Mit einem Foto als Hintergrund für die Vorderseite (und eins für die Rückseite) → Foto füllt das Bild, QR-Code und Nummer stehen auf einer weißen Fläche; QR-Code vom Bildschirm mit der App scannen → richtige Karte.
- [ ] Ganze Edition auf dem Server hinter dem Reverse Proxy → Download läuft ohne Abbruch durch (MB-Anzeige zählt hoch).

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

## 12. Online-Spiel: Raum und Lobby

Spieler im Folgenden: **A** = PC-Profil 1 (Spielleiter), **B** = PC-Profil 2, **C** = iPhone.

- [ ] A: „Online mit anderen spielen“ → Dialog mit Name, „Raum beitreten“ und „Neuen Raum eröffnen“. Je Edition steht „… von 602 Karten spielbar“.
- [ ] A: „Regeln anpassen“ zeigt Zielzahl, Zugfrist (Häkchen und Sekunden), Frist zum Anzweifeln, Chips, „Karte kaufen“, Bonus, „Song startet von selbst“ und „Nur 30-Sekunden-Vorschau“. Zugfrist `5` → verständliche Meldung, kein Raum.
- [ ] A: Name eingeben, „Raum eröffnen“ → Lobby mit dem Code groß auf dem Ticket, QR-Code, Link, Spielerliste mit A und „Spielleitung“, Editionen und Regeln wie gewählt.
- [ ] B: Code von Hand eingeben (klein geschrieben geht auch) → B steht bei allen in der Liste. Derselbe Name wie A (auch in anderer Groß-/Kleinschreibung) → Meldung, kein Beitritt.
- [ ] C: QR-Code aus der Lobby mit der iPhone-Kamera scannen → die App öffnet den Dialog mit eingetragenem Code; beitreten. Ohne Apple-Music-Anmeldung steht C mit „nur Vorschau“ in der Liste, darunter ein Hinweis mit Namen.
- [ ] Unbekannter Code → „Einen Raum mit diesem Code gibt es nicht (mehr).“ Elf unbekannte Codes in einer Minute → „Zu viele unbekannte Raumcodes …“, nach Ablauf der genannten Sekunden geht es wieder.
- [ ] **Wiederbeitritt:** B lädt die Seite neu → B ist sofort wieder im Raum, auf demselben Platz. C schließt die PWA ganz und öffnet sie neu → wieder im Raum. Solange C weg ist, steht C bei den anderen als „getrennt“.
- [ ] Denselben Raum in einem zweiten Tab von B öffnen → der neue Tab übernimmt, der alte meldet „… in einem anderen Fenster beigetreten“.
- [ ] A: „Entfernen“ bei B (Rückfrage auf der Seite, kein Browser-Fenster) → B sieht „Der Spielleiter hat dich aus dem Raum … entfernt.“ und ist draußen; B tritt neu bei.
- [ ] **Spielleitung wandert:** A tippt „Raum verlassen“ → sofort ist der nächste verbundene Spieler Spielleiter. A tritt als normaler Spieler neu bei. Optional: Der Spielleiter schließt den Browser ganz → nach 2 Minuten übernimmt der nächste verbundene Spieler.
- [ ] „Link teilen“ (Teilen-Menü) bzw. „Link kopieren“ in Browsern ohne Teilen-Funktion → der Link `…/r/CODE` öffnet auf einem anderen Gerät den Dialog mit dem Code.

## 13. Online-Spiel: Ziehen und gemeinsame Wiedergabe

Raum mit „Song startet von selbst“ an und Zugfrist 90 s.

- [ ] Spielleiter „Spiel starten“ (erst ab 2 Spielern) → alle sehen die ausgeloste Reihenfolge, je Spieler eine aufgedeckte Startkarte mit Jahr, „… ist am Zug“ und das Ticket mit Edition und Nummer. Ein neuer Beitritt per Code wird jetzt abgelehnt („In diesem Raum läuft das Spiel schon …“); Neuladen eines Mitspielers bringt ihn wieder ins Spiel.
- [ ] **Spoiler-Schutz:** Vor dem Auflösen steht nirgends Titel, Interpret oder Jahr der gezogenen Karte. Am PC in den Entwicklertools im DOM und unter Netzwerk › `/hub/rooms` › Nachrichten nach dem Titel suchen → kein Fund bis zur Auflösung. Sperrbildschirm des iPhones wie Abschnitt 5.
- [ ] **Autostart:** Ist ein PC am Zug, startet der Song nach etwa 2 s auf allen Geräten von selbst, ungefähr gleichzeitig. Die Zugfrist zählt erst, wenn beim Spieler am Zug Ton läuft; bis dahin steht „Die Zugfrist startet, sobald der Song … läuft.“
- [ ] **iPhone-Autoplay:** iPhone nach dem Laden einmal antippen (z. B. „Beitreten“) → danach starten neue Songs dort ohne weiteren Tipp. Ist das iPhone am Zug und hat es seit dem Laden noch nicht getippt, startet der Song nicht von selbst, sondern wartet auf sein Play.
- [ ] **„Mithören“:** iPhone neu laden, während ein Song läuft → statt Ton der Knopf „Mithören“; Tippen → das iPhone steigt an der gemeinsamen Stelle ein (nicht von vorn). Steht der Song gerade, schaltet der Tipp nur frei; beim nächsten Play des Spielers am Zug läuft das iPhone von selbst mit.
- [ ] **Play/Pause:** Nur der Spieler am Zug hat Play/Pause, auch der Spielleiter sonst nicht. Pause → alle anderen halten an („… hat pausiert.“); Play → alle laufen an derselben Stelle weiter.
- [ ] Raum mit „Song startet von selbst“ aus → jeder Song wartet auf das Play des Spielers am Zug; die anderen steigen dann von selbst bzw. per „Mithören“ ein.
- [ ] **Vorschau für alle:** Solange C (ein Spieler ohne Anmeldung) im Raum ist, spielen alle die 30-Sekunden-Vorschau, und jedes Gerät nennt den Grund. Raumeinstellung „Nur 30-Sekunden-Vorschau“ → ebenso, auch wenn alle angemeldet sind. Sind alle angemeldet und die Einstellung ist aus → ganze Songs (länger als 30 s).
- [ ] Spielleiter „Karte verwerfen“ → der Song endet auf allen Geräten, derselbe Spieler bekommt eine neue Karte, kein Chip weg.

## 14. Online-Spiel: Legen, Fristen, Auflösen

- [ ] Der Spieler am Zug sieht seine Zeitleiste mit Lücken („Hier: zwischen 1975 und 1983“). Antippen einer Lücke → bei den anderen „… überlegt: zwischen 1975 und 1983.“ und die gestrichelte Markierung in seiner Zeitleiste.
- [ ] „Karte legen: …“ → Schritt Anzweifeln (Abschnitt 15). Alle tippen „Kein Zweifel“ → Auflösung bei allen: Satz zum Ergebnis, Jahr, Titel, Interpret, Cover, bei Werken der Werkblock. Der Song läuft weiter.
- [ ] Richtig gelegt → die Karte bleibt in der Zeitleiste (hervorgehoben), „… von 10 Karten“ zählt hoch. Falsch → die Karte ist weg. Karte mit demselben Jahr wie ein Nachbar → beide Seiten zählen als richtig.
- [ ] „Nächster Zug“ sehen nur, wer gelegt hat, und der Spielleiter; die anderen einen Hinweis. Tippen → der Nächste in der Reihenfolge ist dran, neuer Song.
- [ ] **Zugfrist:** großer Countdown bei allen mit derselben Restzeit (zwei Geräte nebeneinander halten), beim Scrollen oben angeheftet; letzte 10 s rot, letzte 5 s pulsierend. Ablaufen lassen → Auflösung mit abgelaufener Zeit, die Karte ist weg, der Song wird trotzdem gezeigt.
- [ ] Spielleiter „Zug überspringen“ → Karte weg ohne Auflösung, der Nächste zieht.
- [ ] Gerät des Spielers am Zug während seines Zugs neu laden → wieder im Spiel, der Countdown läuft unverändert weiter.

## 15. Online-Spiel: Anzweifeln, Chips und Bonus

Raum mit 3 Chips zu Beginn, Frist zum Anzweifeln 15 s, „Karte kaufen“ und Bonus an.

- [ ] Nach dem Legen sehen alle die Zeitleiste des Spielers am Zug mit „… hat hier gelegt“, der Countdown zeigt „zum Anzweifeln“. Wer nicht am Zug ist, wählt eine freie Lücke und tippt „Anzweifeln: … (1 Chip)“ oder „Kein Zweifel“. Darunter „Noch unentschieden: …“.
- [ ] Zwei Spieler wollen dieselbe Lücke → nur der Erste bekommt sie, der Zweite liest „Diese Lücke ist schon vergeben …“; bei allen steht „… zweifelt hier an“. Der Chip ist sofort weg.
- [ ] Wer keine Chips hat, sieht beim Anzweifeln keine Knöpfe („Du hast keine Chips zum Anzweifeln.“) und steht nicht unter „Noch unentschieden“. Haben alle anderen keine Chips, kommt nach dem Legen gleich die Auflösung.
- [ ] Spielleiter: In der Spielerliste stehen neben jedem Spieler „−“ und „+“ (bei den anderen nicht). Ein Tipp ändert die Chips bei allen; bei 0 ist „−“ gesperrt, beim Höchstmaß „+“. Geht in jeder Phase bis zum Spielende, auch beim Anzweifeln: Gibt der Spielleiter einem Spieler ohne Chips einen, kann der noch anzweifeln.
- [ ] Haben alle entschieden → sofort Auflösung. Spielleiter „Jetzt auflösen“ → ebenso, wer noch nicht entschieden hat, zweifelt nicht mehr. Frist ablaufen lassen → ebenso.
- [ ] Falsch gelegt, der Anzweifler lag richtig → die Karte geht in **seine** Zeitleiste (dort hervorgehoben), die Auflösung nennt ihn. Richtig gelegt → die Anzweifler haben ihren Chip verloren.
- [ ] „Song überspringen (1 Chip)“ → neue Karte, derselbe Spieler, die Zugfrist startet mit dem neuen Ton neu.
- [ ] „Karte kaufen (3 Chips)“ → die Karte kommt sortiert in die eigene Zeitleiste, ohne Anzweifeln. Mit weniger als 3 Chips ist der Knopf gesperrt.
- [ ] **Bonus-Frage und Ansage:** Vor dem Legen gibt es keinen Bonus-Knopf. Nach „Hier legen“ (bzw. „Karte kaufen“) fragt das Spiel den Spieler am Zug „Kennst du Titel und Interpret?“ mit „Ja“ / „Nein“; die anderen sehen „Kennt … Titel und Interpret?“, noch ohne Anzweifeln und ohne Countdown. Spielleiter (nicht am Zug): „Ohne Bonus weiter“ (Rückfrage) geht ohne Bonus zum Anzweifeln. Nach „Ja“: Anzweifeln mit Countdown, darüber „Du sagst Titel und Interpret nach dem Anzweifeln an.“; danach großer Kasten „Sag jetzt Titel und Interpret laut an.“ bzw. bei den anderen „… sagt jetzt Titel und Interpret an.“, ohne Countdown. „Ansage fertig“ (oder Spielleiter „Ansage beenden“) → Auflösung, Spielleiter bestätigt oder lehnt ab. Nach „Nein“: Anzweifeln, dann gleich die Auflösung. Raum mit Regel „Bonus“ aus: keine Frage.
- [ ] Der Spielleiter sieht unter Titel und Interpret „Bonus bestätigen“ / „Ablehnen“ → bestätigt: +1 Chip in der Spielerliste. Beim Höchstmaß gibt es keinen Chip mehr. Ist der Spielleiter selbst am Zug, bestätigt er sich selbst.
- [ ] Die Spielerliste zeigt die Chips je Spieler.
- [ ] **Bonus je Edition:** Bei einer Karte aus „Kino & Serie“ fragt das Spiel „Kennst du Interpret und Film/Serie?“; Hinweis, Ansage und die Frage an den Spielleiter nennen ebenfalls „Interpret und Film/Serie“. Bei einer Edition ohne `bonusText` bleibt es bei „Titel und Interpret“. Lobby mit beiden Editionen: Regelzeile „Bonus-Chip für Titel und Interpret bzw. Interpret und Film/Serie (je nach Edition)“.

## 16. Online-Spiel: Sieg, Spielende, Lobby

- [ ] Zielzahl klein wählen (5). Wer sie zuerst erreicht (auch über eine angezweifelte Karte), gewinnt sofort: Siegertext über dem Ticket, Liste „Ergebnis“ mit dem Sieger oben, dort „gewonnen“.
- [ ] Spielleiter „Spiel beenden“ mitten im Spiel → alle sehen „Der Spielleiter hat das Spiel beendet.“, kein Sieger.
- [ ] Spielleiter „Zurück in die Lobby“ → alle sind wieder in der Lobby mit denselben Spielern; ein neuer Spieler kann beitreten, ein neues Spiel startet mit frischen Startkarten.
- [ ] Der Spieler am Zug tippt „Raum verlassen“ → der Nächste ist dran und bekommt eine neue Karte. Der letzte Spieler verlässt den Raum → der Raum ist weg, sein Code gilt danach als unbekannt.
- [ ] Nach dem Verlassen zeigt die App wieder das Einzelspiel; am PC funktionieren die Tastenkürzel dort wieder.

## 17. Online-Spiel auf dem Server hinter dem Reverse Proxy

Einmal auf dem echten Server (Ingress bzw. Reverse Proxy mit HTTPS, BETRIEB.md Abschnitte 3 und 9), mit mindestens einem Gerät außerhalb des Heimnetzes (iPhone im Mobilfunk).

- [ ] Das neue Image läuft: Version im Kopf („Ohrenzeuge v.…“) ist die erwartete, `/healthz` antwortet.
- [ ] **WebSockets:** am PC Entwicklertools › Netzwerk, Raum betreten → Anfrage `/hub/rooms?id=…` mit Status `101` (WebSocket), keine Serie von Long-Polling-Anfragen.
- [ ] **Lange Verbindung:** Lobby 5 Minuten offen lassen, ohne etwas zu tun → kein „Verbindung unterbrochen. Verbinde neu …“, niemand steht als „getrennt“ da. Danach einen Zug spielen → sofort bei allen sichtbar.
- [ ] **Besucher-IP kommt an:** Das iPhone im Mobilfunk eröffnet einen Raum, der PC im Heimnetz drei → alle vier gehen auf. Ein vierter Raum vom PC → „Von deinem Anschluss sind schon 3 Räume offen.“ Danach die Testräume verlassen. (Scheitert schon der vierte Raum insgesamt, kommt `X-Forwarded-For` nicht an.)
- [ ] **Raumlink und QR-Code** zeigen auf die öffentliche Adresse (`App:PublicBaseUrl`), nicht auf `http://` oder eine interne Adresse; Scan mit dem iPhone im Mobilfunk tritt bei.
- [ ] **Netzwechsel:** iPhone im Spiel von WLAN auf Mobilfunk wechseln bzw. kurz in den Flugmodus → kommt von selbst auf seinen Platz zurück.
- [ ] **App im Hintergrund:** iPhone sperren, 1 Minute warten, entsperren → wieder im Raum, Stand aktuell.
- [ ] **Ein ganzes Spiel** mit drei Geräten über den Server bis zum Sieg (Abschnitte 13–16 im Schnelldurchlauf), dabei mindestens einmal Anzweifeln, „Karte kaufen“ und Bonus.
- [ ] **Neustart beendet Räume:** `kubectl rollout restart deployment/ohrenzeuge -n ohrenzeuge` (bzw. `docker compose restart ohrenzeuge`) während eines Raums → die Geräte melden „Den Raum … gibt es nicht mehr.“ und zeigen das Einzelspiel; ein neuer Raum lässt sich eröffnen. Zuordnungen sind erhalten (Abschnitt 10).
- [ ] Log nach dem Lauf (`kubectl logs deployment/ohrenzeuge -n ohrenzeuge` bzw. `docker compose logs ohrenzeuge`): keine Ausnahmen aus `RoomHub` oder `RoomSweeper`.

## 18. Eigene Musikdateien im Einzelspiel

Vorbereitung: Musik-Code gesetzt (`App:MusicCode`, BETRIEB.md §11), eine Edition mit `audio`-Feldern und den MP3s auf dem Server, darunter eine Karte mit Bilddatei neben der MP3, eine mit Cover nur in den Tags und eine, deren Datei fehlt, die aber eine Apple-ID hat.

- [ ] Ohne Code: Oben erscheint der Knopf „Musik-Code“. Karten mit Datei laufen über Apple (falls Apple-ID) oder gar nicht.
- [ ] „Musik-Code“ antippen, falschen Code eingeben → „Der Musik-Code ist falsch.“, das Fenster bleibt offen. Richtigen Code eingeben → Knopf heißt jetzt „Eigene Musik ✓“ (golden), Hinweis „Musik-Code gespeichert …“. Tipp darauf → Hinweis „Eigene Musikdateien sind auf diesem Gerät freigeschaltet …“.
- [ ] iPhone **ohne** Apple-Music-Anmeldung: Karte mit Datei scannen → „Bereit.“ (ohne „Vorschau“), Play startet sofort den ganzen Song; Pause, „Von vorn“ und das Ende („Zu Ende. …“, danach Play von vorn) verhalten sich wie bei Apple.
- [ ] Sperrbildschirm und Kontrollzentrum zeigen nur „Edition · 0042“ und „Ohrenzeuge“, keinen Titel und kein Cover.
- [ ] Vor dem Auflösen stehen nirgends Titel oder Cover. Auflösen → Titel und Interpret aus der Edition, darunter Album und Jahr aus den Tags; kein „Falscher Song?“.
- [ ] Karte mit Bilddatei neben der MP3: Dieses Bild erscheint beim Auflösen.
- [ ] „Karten vorbereiten“ → unten „Cover aus den MP3-Dateien übernehmen“ → Zahlen ohne Titel (z. B. „Cover: 2 übernommen, 1 schon vorhanden.“). Danach zeigt die Karte mit Cover nur in den Tags dieses beim Auflösen.
- [ ] Karte, deren Datei fehlt: läuft über Apple wie bisher, „Falscher Song?“ ist da.
- [ ] Neuen `App:MusicCode` auf dem Server setzen und neu starten, dann eine Datei-Karte öffnen → Hinweis „Der Musik-Code gilt auf diesem Gerät nicht mehr …“, Knopf „Musik-Code“ ist wieder da, die Karte fällt auf Apple zurück.
- [ ] PC: Der Lautstärkeregler wirkt auch auf Datei-Karten.

## 19. Eigene Musikdateien im Online-Spiel

Vorbereitung wie Abschnitt 18. Spieler A hat den Musik-Code, B und C nicht; wenn möglich ist ein Gerät ein iPhone **ohne** Apple-Music-Anmeldung.

- [ ] A eröffnet einen Raum mit der Edition mit Dateien → in der Lobby steht „Mit eigenen Musikdateien“. Eröffnet B (ohne Code) einen Raum mit derselben Edition, steht dort „Nur Apple Music – Musik-Code fehlt“.
- [ ] Im Raum von A: Spiel starten. Eine Datei-Karte startet auf allen Geräten von selbst und ganz, auch auf dem iPhone ohne Apple-Konto (dort nach dem ersten Tipp seit dem Laden; sonst „Mithören“).
- [ ] Alle hören etwa dieselbe Stelle; Pause und Play des Spielers am Zug wirken für alle.
- [ ] Sperrbildschirm des iPhones: nur „Edition · 0042“.
- [ ] Vor dem Auflösen kein Titel und kein Cover; nach dem Auflösen Titel und Interpret aus der Edition, Cover und Album aus der Datei.
- [ ] Eine Karte ohne Datei (nur Apple-ID) läuft in derselben Runde über Apple wie bisher.
- [ ] iPhone mitten im Song neu laden → steigt an der gemeinsamen Stelle wieder ein (nach einem Tipp bzw. „Mithören“).
- [ ] Neuer Raum mit „Nur 30-Sekunden-Vorschau“: Bei Datei-Karten hören alle dasselbe Stück, nie den Song-Anfang; der Status zeigt „(30-Sekunden-Stück)“. Nach dem Stück „Stück zu Ende“; Play des Spielers am Zug spielt es noch einmal von vorn.

## 20. Favoriten

Zwei Geräte (z. B. PC und iPhone). Eine Edition mit Apple-IDs; für YouTube-Links eine Karte mit `youtube`.

- [ ] Oben im Kopf steht „♥ Favoriten“ (auf dem iPhone nur das Herz). Antippen ohne Anmeldung → Dialog mit Name und PIN.
- [ ] Neuer Name, PIN mit 3 Zeichen → Hinweis „4 bis 12 Zeichen“. Gültige PIN → Rückfrage „… gibt es noch nicht. Neu anlegen?“ → Anlegen → leere Liste „Noch keine Favoriten …“.
- [ ] Einzelspiel: Karte laden. Vor dem Auflösen ist kein Herz zu sehen; nach dem Auflösen rechts neben Titel und Interpret ein leeres Herz ♡. Antippen → volles Herz in der Editionsfarbe (kein rotes Emoji auf dem iPhone).
- [ ] PC: Taste `F` schaltet das Herz der aufgelösten Karte um; die Legende „Tastenkürzel“ nennt `F`.
- [ ] „Favoriten“ → neueste zuerst, je Eintrag Jahr, Titel, Interpret, Werk, Kürzel und Edition. Knöpfe „Apple Music“ und „YouTube“ nur, wo bekannt; jeder öffnet den richtigen Song in einem neuen Tab bzw. in der App.
- [ ] Suche „zimmer“ filtert; Herz in der Liste → Eintrag ausgegraut mit „Rückgängig“; „Rückgängig“ holt ihn zurück. Ohne Rückgängig ist er nach dem Schließen weg.
- [ ] Zweites Gerät: „Favoriten“ → derselbe Name in anderer Groß-/Kleinschreibung mit falscher PIN → „PIN falsch.“; mit richtiger PIN → dieselbe Liste. Herzen beim Auflösen stehen dort schon richtig.
- [ ] Online-Spiel: Während des Spiels ist „Favoriten“ im Kopf weg. Nach dem Auflösen hat die Karte ein Herz, und jede aufgedeckte Karte in allen Zeitleisten hat ein kleines Herz. Ein Herz dort setzen → nach dem Spiel in der Liste.
- [ ] Nach dem Spiel (Lobby bzw. Raum verlassen) ist „Favoriten“ wieder da.
- [ ] „Abmelden“ → nur dieses Gerät ist abgemeldet; das andere sieht die Liste weiter.
- [ ] „Liste löschen“ → Rückfrage mit PIN; falsche PIN → Meldung, richtige → Liste weg, das andere Gerät ist beim nächsten Herz wieder abgemeldet.

## 21. Online-Spiel: Ton nur beim Spielleiter

Spieler A am PC (oder iPhone an einer Box) eröffnet, B und C mit iPhones, B ohne Apple-Music-Anmeldung.

- [ ] Beim Eröffnen „Ton nur bei mir (alle im selben Raum …)“ wählen. Lobby: Regelzeile „Ton nur beim Spielleiter, alle sitzen zusammen“, bei A „Der Ton kommt nur aus deinem Gerät.“, bei B und C „… aus dem Gerät von A.“. „nur Vorschau“ steht höchstens bei A, nicht bei B.
- [ ] A ist angemeldet → „Es laufen ganze Songs.“, obwohl B nicht angemeldet ist.
- [ ] Spiel starten, B ist am Zug: Nur aus A kommt Ton (mit „Song startet von selbst“ und einem Tipp bei A vorher von selbst, sonst nach Play). Bei B und C bleibt es still; B sieht „Der Song läuft bei A.“ und den Pause-Knopf.
- [ ] B tippt Pause → A hält an, B sieht „Pausiert. Tippe auf Play, dann geht es bei A weiter.“, C „Der Song ist pausiert.“. B tippt Play → A spielt nach etwa 2 s weiter.
- [ ] A kann ebenfalls Play/Pause tippen, auch wenn B am Zug ist. C hat keinen Play-Knopf.
- [ ] Die Zugfrist startet erst, wenn bei A Ton kommt.
- [ ] Song bei A zu Ende → bei B wechselt der Knopf auf Play; Play spielt ihn bei A von vorn.
- [ ] Startet A nach dem Neuladen nicht von selbst, zeigt A „Mithören“; B und C sehen keinen „Mithören“-Knopf.
- [ ] A verlässt den Raum → B leitet, der Song kommt jetzt aus B (ggf. erst nach „Mithören“).

## 22. Mehrere an einem Gerät

Ein iPhone (oder PC) mit Apple Music, Namen A, B, C.

- [ ] Knopf „Mehrere an diesem Gerät“: Dialog ohne „Raum beitreten“ und ohne Ton-Wahl, zwei Namensfelder (das erste mit dem eigenen Namen), „Spieler hinzufügen“ bis acht, „Entfernen“ ab drei. Unter „Regeln anpassen“ steht die Frist zum Anzweifeln auf „ohne Frist“.
- [ ] Zwei gleiche Namen oder nur ein Name → Hinweis, nichts startet.
- [ ] „Spiel starten“ → das Spiel läuft sofort, kein Raumcode, kein QR-Code. Oben „B ist dran.“; der Song startet von selbst (der Tipp auf „Spiel starten“ genügt), die Zugfrist läuft ab dem Ton.
- [ ] Der Spieler am Zug legt wie im Online-Spiel; Bonus-Frage „Kennst du …?“ ohne „Ohne Bonus weiter“.
- [ ] Anzweifeln: je anderem Spieler eine Zeile mit Chips. „Kein Zweifel“ bei der ersten → der nächste ist gewählt; „Anzweifeln“ zeigt die Lücken für diesen Spieler, „Anzweifeln: …“ schickt ab. Haben alle entschieden, wird aufgelöst; „Jetzt auflösen“ geht jederzeit. Zeilen von Spielern ohne Chips zeigen „keine Chips“ ohne Knöpfe und werden übersprungen. „−“/„+“ in der Spielerliste ändern die Chips.
- [ ] Nach „Ja“ auf die Bonus-Frage: „Hat B … richtig angesagt? Entscheidet gemeinsam.“ mit Bestätigen/Ablehnen.
- [ ] „Nächster Zug“ → „C ist dran.“ In der Spielerliste kein „Spielleitung“, kein „nur Vorschau“ bei B und C; „Entfernen“ nur bei B und C.
- [ ] Seite neu laden mitten im Zug → das Spiel ist wieder da, am selben Stand.
- [ ] „Spiel beenden“ → „Das Spiel ist beendet.“, Knopf „Neue Runde“ startet mit denselben Namen neu.
- [ ] „Spiel schließen“ → Rückfrage, dann Einzelspiel. Ein zweites Gerät kommt mit dem alten Code nicht in die Runde („Dieser Raum wird an einem Gerät gespielt.“, solange sie läuft).

## 23. Regeln und Lobby-Einstellungen

- [ ] Kopf: Knopf „Regeln“ (auch auf dem iPhone). Auf der Hauptseite: Abschnitte für gedruckte Karten, online, Ton nur beim Spielleiter, mehrere an einem Gerät, dazu Zeitleiste, Chips, Fristen.
- [ ] Im Raum (Lobby und Spiel): „Regeln dieser Runde“ mit der Spielart, Ziel, Fristen und nur den eingeschalteten Chip-Regeln.
- [ ] Spielleiter in der Lobby: „Regeln und Editionen ändern“ → Dialog vorbelegt, Ziel und Zugfrist ändern, „Übernehmen“ → alle sehen die neue Regelzeile. Mitspieler haben den Knopf nicht; während des Spiels fehlt er. Nach „Zurück in die Lobby“ ist er wieder da, das nächste Spiel nutzt die neuen Regeln.
- [ ] Raum mit Musik-Code und einer Edition, deren Karten alle eine Datei haben: In der Spielerliste kein „nur Vorschau“ (auch bei Spielern ohne Apple Music), Hinweis „Alle hören ganze Songs aus den eigenen Musikdateien.“; in „Regeln“ unter „Ton“ kein Apple Music.

## 24. Song noch einmal hören, Ein Song je Werk

- [ ] Eröffnen → „Regeln anpassen“: Häkchen „Song noch einmal hören …“ (an) und „Ein Song je Film, Serie oder Spiel …“ (aus).
- [ ] Standard, B am Zug: Neben Play steht „Von vorn“ (nur bei B; bei Ton nur beim Spielleiter auch bei A). Mitten im Song tippen → bei allen springt der Song an den Anfang (beim Zufallsstück an dessen Anfang).
- [ ] Song läuft bei B zu Ende → bei allen „Der Song ist zu Ende.“, B zusätzlich „Tippe auf Play …“; Play spielt für alle von vorn.
- [ ] Neuer Raum mit „Song noch einmal hören“ aus: Lobby-Regelzeile „Jeder Song läuft vor dem Auflösen nur einmal“. Kein „Von vorn“; Pause und weiter gehen. Nach dem Ende kein Play, Text „Der Song ist zu Ende. Noch einmal hören ist in diesem Raum aus.“, kein „Mithören“. Nach dem Auflösen sind Play und „Von vorn“ wieder da.
- [ ] Dasselbe bei „Mehrere an diesem Gerät“.
- [ ] Raum mit kino-serie und „Ein Song je Film, Serie oder Spiel“: Regelzeile „Je Film, Serie oder Spiel nur ein Song“. Im Spiel kommt kein Werk zweimal vor (etwa Herr der Ringe oder ein Musical mit zwei Karten); „Neue Runde“ bzw. nächstes Spiel kann den anderen Song des Werks bringen.

## 25. Zeitleiste, Spielerfarben, Ansage-Leuchte

- [ ] Lobby mit A, B, C: Jeder hat eine andere Farbe (Punkt und Rand in der Spielerliste). In der eigenen Zeile Farbkreise: die eigene markiert, fremde gesperrt. Antippen einer freien Farbe → bei allen sofort umgefärbt.
- [ ] Spiel mit kino-serie (oder Videospiele): Aufgedeckte Karten in den Zeitleisten zeigen das Werk fett über „Titel – Interpret“.
- [ ] B wählt eine Lücke → bei A und C in Bs Zeitleiste „B überlegt hier“ in Bs Farbe. B legt → „B hat hier gelegt“ bleibt in der Bonus-Frage, beim Anzweifeln und bei der Ansage stehen; A zweifelt an → „A zweifelt hier an“ in As Farbe in Bs Zeitleiste (bei B: „Du hast hier gelegt“, bei A: „Du zweifelst hier an“). Nach dem Auflösen sind die Markierungen weg.
- [ ] Spielleiter: Chips und „−“/„+“ stehen oben in der Kopfzeile jedes Spielers neben dem Namen.
- [ ] Mit Bonus-Regel: „Ansage“ im Ticket ist grau. B sagt „Nein“ → bleibt grau. Nächster Zug, „Ja“ → leuchtet in der Editionsfarbe bis zum nächsten Zug. Raum ohne Bonus-Regel: keine Leuchte.
