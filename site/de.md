---
tagline: Ein Musik-Ratespiel für deinen eigenen Server, bei dem du Songs hörst, das Jahr rätst und eine Zeitleiste baust.
summary: Ohrenzeuge ist ein quelloffenes Musik-Ratespiel im Browser, mit gedruckten Karten oder online mit anderen. Du betreibst es selbst per Docker.
---

## features

- **Gedruckte Karten:** Der Server erzeugt ein Karten-PDF mit QR-Codes, die App scannt eine Karte und spielt den Song, ohne ihn zu verraten.
- **Online mit anderen:** Einer eröffnet einen Raum, 2 bis 8 Leute treten per Code, Link oder QR-Code bei, ohne Konto und ohne gedruckte Karten.
- **Zusammen an einem Tisch:** Ihr spielt reihum an einem Handy, Tablet oder PC, oder im Raum kommt der Ton nur aus dem Gerät des Spielleiters.
- **Editionen:** Die Songs sind in Editionen sortiert, zurzeit „Kino & Serie“ und „Videospiele“; eine neue Edition ist nur eine neue Datei.
- **Eigene Musik:** Neben Apple Music spielt der Server auch eigene MP3-Dateien ab, freigeschaltet über einen Musik-Code.
- **Favoriten:** Songs, die dir gefallen, merkst du dir mit Name und PIN und findest sie später mit Links zu Apple Music wieder.

## how-it-works

1. **Song hören:** Eine Karte wird gescannt oder online gezogen, und alle hören den Song, ohne Titel oder Interpret zu sehen.
2. **Jahr raten:** Wer am Zug ist, legt die Karte an die Stelle seiner Zeitleiste, an der er das Jahr vermutet; die anderen dürfen mit Chips anzweifeln.
3. **Auflösen:** Jahr, Titel, Interpret und Werk erscheinen, und wer zuerst die vereinbarte Zahl an Karten (standardmäßig 10) richtig in seiner Zeitleiste hat, gewinnt.

## install

1. Klone das Repository auf einen Linux-Server mit Docker Engine und Compose v2.
2. Baue im Wurzelverzeichnis das Image: `docker build -f docker/Dockerfile -t ohrenzeuge .`
3. Kopiere im Ordner `docker/` die Datei `.env.example` nach `.env` und trage `OZ_IMAGE=ohrenzeuge`, deine Adresse und die MusicKit-Daten ein.
4. Lege den MusicKit-Schlüssel als `docker/secrets/musickit.p8` ab, lesbar für den Benutzer mit der UID 1654.
5. Starte mit `docker compose up -d` und stell einen Reverse Proxy mit HTTPS davor; alle Details stehen in `docs/BETRIEB.md`.

## requirements

- Ein Linux-Server mit Docker Engine ab Version 25 und Compose v2
- Ein Reverse Proxy mit HTTPS, für das Online-Spiel mit WebSockets
- Ein Apple-Developer-Konto mit MusicKit-Schlüssel, Key ID und Team ID
- Für ganze Songs über Apple Music ein Apple-Music-Abo, sonst laufen 30-Sekunden-Vorschauen
- Ein aktueller Browser auf iPhone oder Desktop

## faq

### Brauche ich gedruckte Karten?

Nein. Im Online-Spiel zieht der Server die Karten, und alle spielen im Browser. Die gedruckten Karten sind eine zusätzliche Art zu spielen.

### Kann ich eigene Songlisten anlegen?

Ja. Eine eigene Edition ist eine JSON-Datei, die du auf dem Server in einen eigenen Ordner legst; eine Codeänderung ist dafür nicht nötig. Format und Weg stehen in `docs/EDITIONEN.md`.

### Speichert der Server Spielstände?

Nein. Online-Räume leben nur im Speicher des Servers und verschwinden nach Spielende, nach längerer Pause oder beim Neustart.
