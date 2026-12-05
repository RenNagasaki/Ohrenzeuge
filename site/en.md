---
tagline: A music guessing game for your own server where you hear songs, guess the year and build a timeline.
summary: Ohrenzeuge is an open-source music guessing game in the browser, with printed cards or online with others. You host it yourself with Docker.
---

## features

- **Printed cards:** The server creates a card PDF with QR codes, and the app scans a card and plays the song without revealing it.
- **Online with others:** One player opens a room, and 2 to 8 people join by code, link or QR code, with no account and no printed cards.
- **Together at one table:** Take turns on one phone, tablet or PC, or let a room play the sound only on the game host's device.
- **Editions:** Songs are grouped into editions, currently "Kino & Serie" (film and TV) and "Videospiele" (video games); a new edition is just a new file.
- **Your own music:** Besides Apple Music, the server can play your own MP3 files, unlocked with a music code.
- **Favourites:** Keep the songs you like under a name and PIN and find them again later with links to Apple Music.

## how-it-works

1. **Hear a song:** A card is scanned or drawn online, and everybody hears the song without seeing its title or artist.
2. **Guess the year:** The player whose turn it is places the card where they think the year belongs in their timeline; the others may challenge with chips.
3. **Reveal:** Year, title, artist and work appear, and the first player with the agreed number of cards (10 by default) correctly in their timeline wins.

## install

1. Clone the repository onto a Linux server with Docker Engine and Compose v2.
2. Build the image in the repository root: `docker build -f docker/Dockerfile -t ohrenzeuge .`
3. In the `docker/` folder, copy `.env.example` to `.env` and set `OZ_IMAGE=ohrenzeuge`, your address and the MusicKit data.
4. Put the MusicKit key at `docker/secrets/musickit.p8`, readable for the user with UID 1654.
5. Start it with `docker compose up -d` and put a reverse proxy with HTTPS in front; all details are in `docs/BETRIEB.md` (German).

## requirements

- A Linux server with Docker Engine 25 or newer and Compose v2
- A reverse proxy with HTTPS, with WebSockets for the online game
- An Apple Developer account with a MusicKit key, key ID and team ID
- An Apple Music subscription for full songs from Apple Music, otherwise 30-second previews play
- A current browser on iPhone or desktop

## faq

### Do I need printed cards?

No. In the online game the server draws the cards and everybody plays in the browser. Printed cards are an additional way to play.

### Can I create my own song lists?

Yes. Your own edition is a JSON file that you put into a separate folder on the server; no code change is needed. Format and steps are in `docs/EDITIONEN.md` (German).

### Does the server store games?

No. Online rooms live only in the server's memory and disappear after the game, after a longer pause or on a restart.
