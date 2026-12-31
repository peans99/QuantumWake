# Privacy policy

Quantum Wake is a fan-made companion for Star Citizen. It runs on your own
computer, has no account and no server of its own, and sends nothing about you
to its author. This page says what it reads, what it keeps, and every
occasion on which it talks to the internet, with the switch that controls each
one.

In force from version 1.0 (November 2026); reading the screen live was added
in 1.1 (November 2026), and the record of fights, off unless you turn it on,
in 1.2.21 (November 2026); the record of rocks worked in 1.2.23. Changes to this page are dated in
the project's history on GitHub. Questions go to the project's issue tracker,
<https://github.com/peans99/QuantumWake/issues>.

Quantum Wake is not made by, endorsed by or affiliated with Cloud Imperium
Games or Roberts Space Industries.

---

## In one paragraph

Everything the app learns, it learns from files already on your machine - and,
only if you say yes when it asks, from the game's screen while you play - and
it keeps what it learns in your own user profile. It collects no telemetry, no
analytics, no crash reports and no identifier of any kind. It reaches the
internet only for the optional features listed below. Each one is off until you
turn it on or press its button, except the two that only fetch public files and
send nothing about you.

## What it reads on your computer

- **The game's logs**: `Game.log` and the `logbackups` folder in each Star
  Citizen channel (LIVE, PTU and the others). This is where your sessions,
  contracts, trips, purchases and party come from. Your in-game handle appears
  in these logs, and the app shows it back to you.
- **The game's own files**: `Data.p4k`, read but never changed, for item names,
  ships, missions and the 3D models.
- **The RSI launcher's log**, to find where each game channel is installed.
- **Screenshots and the clipboard**, only if you turn on screen reading in its
  settings. They are read on your machine by Windows' own text recognition, or
  by the open models described under "Text recognition models" below. No image
  leaves your computer.
- **The game's screen, live**, only if you said yes when the app asked (it
  asks once, at start) or turned it on later on the Log page. While Star
  Citizen is the window in front, the app copies the pixels of the game's
  window about every two seconds - every second while a ship is targeted -
  the same pixels a screenshot would hold, and reads them on your machine
  like a screenshot. Each frame is overwritten by the next and deleted when
  reading stops. What is kept is the reading - never the picture - of the
  screens a screenshot would have been taken of: a mining scan panel, one
  per rock, and since 1.1.21 the Fleet Manager, the map, a loadout, a
  commodity kiosk, a refinery and the Contracts and Rep apps, one reading per
  screen while it stays up, in the same reading log screenshots go to, and
  since 1.1.22 your balance from the bar of any other mobiGlas screen -
  not while the game's telemetry is giving it, when no balance is taken off
  any screen. Item
  tooltips and screens the app cannot read are not kept. The ship you have
  targeted is read only if you also said yes to **Identify the ship you
  target** (1.2.47), asked at start beside reading and a switch of its own
  under the live reading one; a yes to reading given before 1.2.47 does not
  count for it, and the question is put again. Its name, signatures, speed
  and whether it is marked hostile are held in memory for the combat page and not
  written down, unless you turn on **Keep a record of fights** under the
  live reading switch (1.2.21, off by default). With it on, each lock is
  written down when it ends, for the debrief on the Sessions page: the hull's
  name only when it is a ship in the game's files - a player's ship is
  labelled with the player, and that label is never kept - the hull the
  signature points to when it was not named, the faction only when it is one
  of the game's own, its stance, closest range and top speed, how damaged its
  hologram looked and whether it stopped; and each fight callout, such as a
  missile warning or an objective's health. No picture is kept. The MFD's Target page draws that ship from the game files, the
  same pictures as the Garage, not from your screen. A frame can show anything the game does, other players' names
  included, and none of it leaves your computer. The app never opens the
  game's process, reads its memory or sends it input; voice commands and the
  Stream Deck plugin, below, are each a choice of their own and the only parts
  that press keys.
- **AI assistants**, only if you turn them on in Settings → AI assistants
  (1.2.48, off by default). An assistant on this PC - Claude Code, Claude
  Desktop (since 1.2.53), Codex or another MCP client - can then ask about your sessions, ships and their fit,
  items and loadout, plans, purchases and ledger, earnings, contracts,
  reputation, events, Wikelo trades, refinery orders, deaths, the game's
  catalogue, prices and routes (since 1.2.50 the money, Garage, contract and
  history pages too). Since 1.2.51 each part of your own data has its own box
  and can be kept from it; the people you have played with - other players'
  names - start unticked and are unticked again whenever access goes off.
  Only with **Let it make plans and lists** on as well can it add flight
  plans, shopping lists, checklists and stops, pin a list to Now, tick a line
  off, or track a plan or an event. It never deletes anything or rewrites
  what you wrote. Other machines and web pages are
  refused. What a tool answers is sent by the assistant to its own service,
  under that service's terms; Quantum Wake itself sends nothing anywhere. The
  last calls are listed in Settings, in memory only. See [mcp.md](mcp.md).
- **Spoken callouts**, only if you turn on the voice on the Log page: the
  app says things like "Target identified" with the speech voice Windows
  already has, on your PC. The sentence is not sent anywhere.
- **Your microphone**, only if you ticked Listen for voice commands when the
  app asked at start (1.2.47; it asks once, and a no is kept) or turned on
  Voice commands in Settings → Voice & callouts. It is heard by the speech recogniser Windows carries, on
  your PC, told only the copilot's few dozen phrases. The app never gets the
  audio: it sees the phrase matched and how sure the recogniser was, keeps the
  last 40 in memory for the page, and writes none of them down. A command
  presses the game's key for it, and only while Star Citizen is the window in
  front. See [voice-commands.md](voice-commands.md).
- **Joysticks and the game's key bindings**, on the Controls page, to show and
  back up your bindings, and on the Stream Deck page to build a profile.
- **A Stream Deck profile**, only when you build one in Settings → Stream Deck.
  It is made on your PC from your key bindings and either downloaded or, with
  Open in Stream Deck, written to a temporary file and handed to the Stream
  Deck app on this PC. The Star Citizen Commands plugin that comes with the app
  runs inside Stream Deck, not inside Quantum Wake; it presses a key only when
  you press its button, and by default only while Star Citizen is the window in
  front. Nothing about either is sent anywhere. See
  [stream-deck.md](stream-deck.md).

## What it writes, and where

- **Its own data folder**, `%LOCALAPPDATA%\Quantumwake` on Windows. This holds
  what it has summarised from your logs, what you typed into it (goals, notes,
  plans, prices you entered), caches of the game files, and its settings.
  Uninstalling the app does not delete this folder, so your history survives a
  reinstall; delete the folder to remove it.
  The Microsoft Store edition uses this same folder when it is already there,
  which it is if you ran the downloaded app first, and uninstalling leaves it
  in place too. If the Store edition is the only copy you have had, Windows
  keeps its folder inside the Store app instead, under
  `%LOCALAPPDATA%\Packages\Nehkron.QuantumWake_6pqy8hx358xcy\LocalCache\Local\Quantumwake`,
  and **uninstalling the Store edition deletes it**. Settings → What was read
  shows which folder is in use; copy it out before uninstalling to keep your
  history.
- **One frame of the game's screen**, while live reading is on:
  `live\frame.bmp` in the data folder, replaced every couple of seconds and
  deleted when reading is switched off or the app closes. With a power
  screen marked (1.3.53), `live\power.bmp` beside it is that screen drawn
  flat for the text engine, replaced and deleted the same way. Marking it
  shows you the last frame in the page; that picture is made in memory and
  not written anywhere. The marks themselves are `power-screens.json`: a
  ship's name and four corners as numbers.
  Beside it, `live\frames-<date>.csv` notes when each frame was taken, what
  kind of screen it was and how long reading it took - no text from the
  screen - one file a day, a week of them kept. Since 1.2.24 a screen the
  app could not read is noted with a shape from a fixed list of the app's
  own words, such as "chat" or "no text", so you can see on the Log page
  what the reader keeps missing; still no text from the screen. It also
  notes when the mining readers start or stop and why, with the mode the
  game's telemetry gives ("COMBAT", "MINING") when that is on, and when the
  balance and the map check are left to the telemetry - that it had them,
  never the figure or the place.
- **The record of rocks worked**, while live reading is on (1.2.23):
  `rocks\<date>.jsonl` in the data folder - for each mining charge window,
  when it opened and closed, how long the charge sat in it, how often it
  went over, and whether the rock broke. Worked out from the bar's colours;
  no text from the screen is in it. One file a day, kept until you delete
  the folder.
- **Pictures of false mining bars**, only while Keep pictures of false
  mining bars is on (1.2.58): `live\stray-bars\` in the data folder. When
  the live reader followed something as the mining charge bar and the
  charge never did anything, two PNGs of the frame it was first seen on -
  a third of the screen each way around it, with the box it followed
  outlined, and the whole screen 640 pixels wide. These are pictures of the
  screen and can show whatever was on it, chat included; they are the one
  exception to "never the picture", made only on that switch. A real rock
  is never pictured: the pictures are held in memory until the window
  closes and written only if the charge never filled, entered the window or
  went over. At most 20 windows, then no more are taken. Kept until you
  delete the folder; nothing is sent anywhere.
- **The record of fights**, only while Keep a record of fights is on:
  `combat\<date>.jsonl` in the data folder, one file a day, kept until you
  delete the folder.
- **The game folder, only when you ask**: installing item labels writes a text
  table into `Data\Localization\english` and, when `user.cfg` names no
  language, adds `g_language = english` to it. Removing the labels takes back
  only what was added, and the files they replaced are kept in a backup in the
  app's data folder.
- **Files you save on purpose**: a bug report, an export to share with a
  friend, a picture from the 3D view. Each is handed to your browser to save
  and goes nowhere else unless you send it yourself.

## When it talks to the internet

Every request identifies itself only as `QuantumWake`. None carries an
identifier for you, your machine or your install, except the UEX submission
described below, which carries your own UEX credentials because UEX requires
them.

| feature | who it contacts | what is sent | when |
|---|---|---|---|
| **New versions** | GitHub (`api.github.com`) | the request for the newest release, nothing else | when you press Check now, or at start if you tick "Check when the app starts" (off by default) |
| **Installing an update** | GitHub | the download request for the release file, which is then checked against GitHub's published SHA-256 | only when you accept the offered update |
| **UEX live prices** | UEX Corp (`api.uexcorp.space`) | requests for public price lists | when you turn UEX on or press Refresh; while the app is open only if you also turn on its automatic refresh |
| **Reporting prices to UEX** | UEX Corp | for each kiosk sale you choose: the terminal, the commodity, the sale price, and your UEX application token and secret key | only when you press the button, after the app has shown you exactly what will be sent; needs credentials you created on UEX and pasted in |
| **Community ship and trade reference** | GitHub (`raw.githubusercontent.com`) and the Star Citizen Wiki (`api.star-citizen.wiki`, `starcitizen.tools`) | requests for public data files, and for an item's picture the item's name or id | only after you turn the community reference on |
| **Pictures of sticks** | GitHub (the joystick-diagrams project) | requests for public picture files | only after you turn the template feed on |
| **StarStrings** | GitHub | the download request for that project's latest release | only when you press its install button |
| **Text recognition models** | Hugging Face (`huggingface.co`) | the download request for two pinned, hash-checked model files | the first time screen reading needs them: on Linux, or on a Windows install without an English language pack |

Each of these services has its own privacy policy, which applies to what
they receive: GitHub's, UEX Corp's, the Star Citizen Wiki's and Hugging Face's.
They will see your IP address, as any website does.

## Your UEX credentials

If you use price reporting, the token and secret key you paste in are stored in
`%LOCALAPPDATA%\Quantumwake\uex\credentials.json`, as plain text. Anything that
runs as you on your computer can read that file. They are sent only to UEX,
only with a report you pressed the button for. Saving the two fields empty in
Settings → UEX live prices deletes the file, as does deleting it yourself.

## On your local network

The dashboard listens only on your own computer (`127.0.0.1`). If you turn on
access from your local network, to use a tablet as a second screen, other
devices on that network can open it. It is off by default.

## Children

The app has no accounts and collects nothing from anyone, so it collects
nothing from children. Star Citizen's own age rules apply to the game it
reads.

## What it will not do

It does not send your logs, your handle, your history, your screenshots or
anything read from your screen anywhere. It does not show advertising. It does not sell or share data, because
it has none to share: what it knows stays in the folder above, on your
machine.
