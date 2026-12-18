![Headline](docs/media/app/Images/headlineGIT.jpg)
[![Discord](https://img.shields.io/badge/Discord-Rust²%20|%20Rust%2B%20Desktop-5865f2?style=for-the-badge&logo=discord&logoColor=white)](https://discord.gg/v4X584wye4)
[![Cloud](docs/media/cloud.png)](https://rustplusdesktop.cloud)


# Rust+ Desktop App (Unofficial)

[Repository layout](docs/README.md) · [Build locally](docs/development/BUILDING.md) · [Changelog](docs/releases/CHANGELOG.md)


⚠️ **Note**: This is an **unofficial** project and is not affiliated with Facepunch Studios or the game *Rust*.  

It is open source so anyone can verify there is **no malware or hidden components**.

⚠️ **Note**: If you used it for a while and can't pair new servers anymore, simply click on the Pairing button with right mouse button and select to delete the config file.

---


## 🔍 What is this?



The **Rust+ Desktop App** is a Windows application built on the Rust+ Companion API. It utilizes the [RustPlusAPI by @HandyS11 ](https://github.com/HandyS11/RustPlusApi). 

It lets you pair Rust servers, monitor in-game events, control Smart Devices, and view dynamic map markers — all on your PC. 
Via Cloud access you can share devices, map overlays, wipe statistics and more with your entire team. Smart Home Integration via
Alexa and Google Home allows you to control your devices hands-free and receive raid alerts more reliably. Additionally we offer 
REST and Discord integrations as well as Telegram Calls via [CallMeBot](https://www.callmebot.com/) to make sure you'll never get offlined again :)

The app ships as a single installer (bundling .NET, WebView2 runtime, RustPlusAPI, etc.), 
so you don’t have to install dependencies manually.

---

### Facepunch's review
Recently, facepunch reviewed our app internally and asked us to remove some features to prevent unfair use. We complied and
removed and/or adjusted the features in question. Details can be found here:

[<img width="1672" height="941" alt="Image" src="https://github.com/user-attachments/assets/9f15a99f-76a3-4d8a-8063-bc53583d497f" />](https://www.youtube.com/watch?v=bJtCQMEbKaM)

### Cloud 24/7 and device control (since v12.1.1)
Facepunch no longer accepts connections from cloud servers to Rust servers. From now on:

- **Cloud 24/7** delivers raid alarms and oil rig notifications while the app is closed, including to Alexa.
- **Switching devices** with Alexa, Google Home, Home Assistant or Discord needs Rust+ Desktop running and connected to that server. The app carries out the command.
- **Discord commands** are answered by the running app. When it is closed, the bot says so. `/mapfull` still works without the app.

## 🚀 Latest Release



➡️ **[Download the latest RustPlusDesk-Setup.exe](../../releases/latest)**


*(I publish the signed/packaged installer as a GitHub Release asset for clean versioning and smaller repositories.)*
[![YouTube V12](https://raw.githubusercontent.com/Pronwan/rustplus-desktop/refs/heads/master/thumb_lidar_vs_3d.jpg)](https://www.youtube.com/watch?v=YfPxc2i0KhY)
[![YouTube V10](https://raw.githubusercontent.com/Pronwan/rustplus-desktop/refs/heads/master/RustPlusv10.jpg)](https://www.youtube.com/watch?v=TOKSoXduyCg)
[![YouTube V9](https://raw.githubusercontent.com/Pronwan/rustplus-desktop/refs/heads/master/Thumb_Version9.jpg)](https://www.youtube.com/watch?v=GMtWk4MOxQg)
[![YouTube V8](https://raw.githubusercontent.com/Pronwan/rustplus-desktop/refs/heads/master/Thumbnail2.jpg)](https://www.youtube.com/watch?v=Xw7JYkat5kQ)
[![YouTube V7](https://github.com/Pronwan/rustplus-desktop/blob/master/Thumbnail.png?raw=true)](https://www.youtube.com/watch?v=dajHSihKwQs)
[![YouTube V6](./RustPlusDesktop/Assets/Images/6.0%20Cloud%20Patch/Thumbnail_RustPlus6_V6.jpg?raw=true)](https://www.youtube.com/watch?v=Ywv0hjE8nAI)
[![YouTube V5](./RustPlusDesktop/Assets/Images/RustPlus_V5_Thumbnail.jpg?raw=true)](https://www.youtube.com/watch?v=wrqGoTCtAjs)

[![YouTube Video](./docs/media/app/Images/RustPlus_V4_Thumbnail.png)](https://youtu.be/tmbAn3lIKmM)
*(click the image to watch on YouTube)*

## ✨ Rust+ Desktop v13.0.0 — Official Rust+ API Switch

We're back! **Rust+ Desktop v13.0.0** has been rebuilt to run **exclusively on Facepunch's official Rust+ interface (read-only)**. All of your favourite features stay right where you expect them — while staying fully aligned with Facepunch's official API rules.

> **IMPORTANT — Recommended Upgrade Method:**
> Please close any running older version of Rust+ Desktop first, then download **`RustPlusDesk-Setup.exe`** below and install it directly over your existing installation. Updating via the installer prevents older versions from attempting legacy third-party connections on startup.

*A full release walkthrough video will follow tomorrow!*

---

### :closed_lock_with_key: Official API Only & Local-First Privacy

- **Official Login Flow:** Sign in directly through the official Rust+ login flow inside the app.
- **No Cloud Token Storage:** Your login session stays strictly on your own PC — no Rust+ tokens are stored in our cloud.
- **Read-Only Live Integration:** Rust+ Desktop does not automate in-game actions or send automated chat messages.

---

### :sparkles: What's Included

- **2D Map & 3D Map:** Live map view, monuments, heatmaps, building-blocked zones, and full 3D map support.
- **Cameras (LiDAR, 3D Lite & Full HD 3D):** Watch cameras in LiDAR, free 3D Lite, or Full HD 3D (with Facepunch Premium), plus camera markers and base scanning on the 3D map.
- **Smart Devices & Quick Switching:** Control your paired Smart Switches and Smart Alarms directly inside the app and through the new compact **Devices Widget** over your game (also reachable via `!switch`).
- **Widget Overlays & Minimap:** Keep your Minimap (hold-to-peek hotkey), server clock, team/clan chat, and the new transparent **Chat Alerts** widget right on screen.
- **Chat Commands → Widgets & Discord:** Commands like `!time`, `!pop`, `!oilrig`, and custom Logic Engine triggers continue to work seamlessly — answers are delivered to your **Discord** and/or **Chat Alerts widget**.
- **Oil Rig Alerts & Custom Sounds:** Dedicated **Oil Rig Alerts** (triggered via your RF Receiver + Smart Alarm) with timers and per-alarm custom audio files.
- **Alert Forwarding (Discord, Alexa & Smart Home):** Smart Alarm notifications continue to forward to Discord and Alexa/Smart Home while the desktop app is running. (Device toggling via Alexa not working at the moment)
- **All Offline Tools Included:** Base Builder, Ship Builder, Genetics Lab, Raid Calculator, AI Companion, Achievements, and more work without limits.

---

### :information_source: Important Changes & Current Limitations

Because Rust+ Desktop now operates strictly within the boundaries of the official Rust+ API:

- **No Automated In-Game Chat Replies or Automated Device Switching:** In-game chat alerts and automatic switch triggers have been removed. Instead, our **Widget Overlays** and **Discord integrations** work hand in hand so you still get instant answers and alerts without tabbing out.
- **Live Map vs. Device Switching:** Simultaneously toggling Smart Devices and receiving live map position updates is not supported by the official API. Rust+ Desktop handles this intuitively with a single click so you can switch smoothly back and forth between **Devices** and **Live Map** (both in the main app and in the Widget Overlay).
- **24/7 Offline Cloud Monitoring (Work in Progress):** Always-on cloud alert listening while your PC is turned off is currently still under development. In the meantime, keep one **Rust+ Desktop** client running to forward Smart Alarm alerts to Discord, Alexa, and your smart home.

---

### :busts_in_silhouette: Contributors

Special thanks to **@JawadYzbk**, **@Pronwan**, our testers, and everyone supporting Rust+ Desktop!

# v12.1.0 — A Scanned World That Stays: Base Outlines, Boats & LiDAR Overlay

What your cameras scan now stays on the map. Bases come back when you open the 3D map again, show as outlines on the 2D map, and are found and saved from one list. Scanned boats go to the Boat Builder. The HD camera window scans straight to the 3D map and can lay its LiDAR points over the picture. The map also keeps itself current: players, vehicles and trash piles disappear when the cameras no longer see them.

![Scanned bases kept on the 3D map](docs/media/app/Screenshots/12.1/scanned-world-3d-map.jpg)

## 🛰️ A Scanned World That Stays *(Cloud package)*
- **Kept between visits:** the bases your cameras scanned are saved when you leave the 3D map and built up again when you open it. You can turn this off under Bases → On map.
- **Snapshots:** save a copy of everything scanned on the map and restore it later, or go back to the map as you last left it.
- **Faster loading:** scanned bases load several times faster. Every piece first appears as a simple model and then sharpens. A bar next to the FPS counter shows how far loading has got.
- **Walk through them:** in Walk mode you can stand on the floors and stairs of scanned bases, and walls stop you.

## 🏠 Find, Save & Clean Up Scanned Bases
- **Every base in one list:** Bases → Scanned lists each base the cameras found, with its size, main grade and the cameras that saw it. Fly to it, or save it to your library with its doors, boxes and turrets.
- **Select & Eraser:** click a base on the map to jump to it in the list. The Eraser removes a single piece, or a whole base with Shift.
- **Sort out small builds:** a slider sets the smallest base the list shows. It starts at 10 pieces, so an outside tool cupboard or a 1x1 stays off the list.
- **Boats to the Boat Builder:** scanned boats get their own list (the Boats button on the left of the 3D map). Saving one puts it in the Boat Builder library, squared up on a Boat Building Station.
- **Base outlines on the 2D map:** every scanned base is outlined and coloured by its main grade. You don't need to open the 3D map first, and you can switch the outlines off under Layers.

## 👀 A Map That Stays Current
- **Gone means gone:** when a camera's LiDAR sees through the place where a piece stood, the piece is removed. Pieces that are only hidden behind a wall stay.
- **Players and aircraft** disappear 20 seconds after no camera sees them anymore. Helicopters that landed at a base count as part of it.
- **Vehicles and boats** disappear when a camera looks at their spot and doesn't see them, or at the latest after 10 minutes. At a base they stay until a camera shows they're gone. Vehicles nobody has seen for 2 minutes are drawn see-through.
- **Trash piles:** piles that respawned a few metres away no longer stack up on one spot. Only the newest pile stays.

## ✨ Players on the 3D Map
- **Player holo** *(new setting under View)*: players your cameras see get a soft glow: green for your team, red for others, orange when they're too far away for their name to come through.
- **Names over their heads** when they're close enough to a camera for the name to come through.

## 📹 HD Camera Window *(Facepunch HD)*
- **Scan to 3D map:** one switch sends what the camera sees straight to the 3D map while you watch the live picture *(Cloud package)*.
- **LiDAR overlay:** lay the camera's LiDAR points over the HD picture at 25 to 100 %.
- **Action button on the 3D map:** zoom PTZ cameras and fire turrets from the camera panel on the 3D map.

## 🗺️ 3D Map & Settings
- **New layers:** Trees and Assets (turrets, trash piles, barricades, boxes and more) can be switched separately. Bases and foundations now also hides scanned bases.
- **Opens where you left it:** the 3D map remembers your last view for each map. A new map or a wipe starts from above again.
- **Layers remembered:** the 2D map and the 3D map's Layers panel share the same switches and keep your choices.
- **Graphics presets work again.**

## 🏗️ Builders
- **Large Solar Panel** in the Base and Ship Builder. It stays when you import a base.
- The library no longer shows the map-only On map and Scanned tabs. Importing by share code or file is now at the top.

## 🐛 Fixes
- Linking Discord and adding or changing your password from the account window work again.
- Oil rig triggers pick up a changed alarm text right away. `!oilrig` and the event dock only answer for rigs whose trigger still exists.
- Grey copies of roads no longer appear on the 3D map.

# v12.0.0 — 🎥 Rust+ Desktop v12.0 — Cameras in 3D
## 🧊 3D Lite — free for every camera
* **From points to a world**: Instead of LiDAR dots, the camera window rebuilds the scene in 3D: Rust's own trees, terrain, roads and power poles, base walls, floors and roofs with their doors and windows, animated players with their names, and animals.
* **Nothing made up**: Only what the camera's rays really hit is drawn. If it's on screen, it's really there.
* **Daylight**: The sun follows the in-game time, with light clouds and soft shadows. Players face the way they walk.
* **No subscription needed**: 3D Lite builds on your server's parsed map. Not parsed yet? The camera window offers to do it for you.

## 🎬 HD Cameras (Facepunch HD Premium)
* **The real HD world**: Cameras with Facepunch's HD Premium show every model in its place, animated players with the weapon or tool in their hands, trees, grass, water, decor, world lights and shadows.
* **Smooth loading**: Models stream in without stutter, and the view fills in completely on slower PCs and 60 Hz screens too.
* **Camera switcher**: Jump between your cameras from a list in the camera window, with a preview of what each one saw last.

## 🗺️ Cameras & Drones on the 3D Map
* **Every camera in its place**: The new Cameras panel shows each camera where it really is, with a cone for where it looks. Click one to fly there and look through it.
* **Fly drones from the map** ⭐: Steer drones, PTZ cameras and turrets from a small panel with the sticks or your keyboard while the map stays around you. Switch the panel to 3D Lite to see the camera's 3D view right there. Works without HD too.
* **Live camera feed** ⭐: HD cameras draw what they see straight into the 3D map, live: bases, deployables, animals and players. Bases stay on the map after the camera moves on and only disappear once a camera shows they're really gone.

## 🏠 Scan Bases into the Base Builder ⭐
* **Scan & save**: Fly an HD drone around a base and watch it build up on the map piece by piece, turrets, high walls and embrasures included. One click saves it to your Base Builder library, with a picture taken automatically.
* **Build on it or watch it**: Walk through it in the Base Builder, check its upkeep, build on it, or keep watching it live on the map.

## 🌍 The 3D Map Looks Like Rust
* The game's own ground textures, sea and rivers, and roads, trails and rails built from Facepunch's own meshes and textures.

## 🎨 A Fresh Look
* Consistent design and Fluent icons across the app, calmer animations and easier-to-read small text.
* Community Hub and Tickets redesigned for the sidebar.

## 🔧 Fixes
* The app asks you to sign in again when your session runs out, keeps retrying a server that is restarting, and Smart App Control no longer blocks sign-in.
* Chat drafts stay with their channel, and the chat search clears when the chat closes.
* Genetics Lab offers a retry when it can't load. Group toggles carry on past unavailable switches. The Raid catalog stays reachable in narrow windows. View Players no longer opens the Cameras tab.

⭐ = Rust+ Desktop Premium

# v11.0.0 — The Base & Ship Builder: Build Your Base, Sail Your Ship, Build Together

Rust+ Desktop now has two builders. The **Base Builder** lets you design, furnish and walk through your base under the game's own building rules. The new **Ship Builder** does the same for boats on a Boat Building Station, and its **Ship Simulator** shows how fast your boat will be, whether it holds a straight course and what it takes to sink it. Then take the wheel and sail it. With the Cloud package, you can build both together with friends.

![The Ship Builder and Ship Simulator](docs/media/app/Screenshots/11.0/ship-builder-and-simulator.jpg)

## ⛵ The Ship Builder

- **Build on a Boat Building Station** — open the Ship Builder from Tools, pick a shore or open water, and build your hull, deck and walls on the station's netting, square to its grid as in the game. Every boat piece is in: hulls, floors, walls, stairs, steering wheel, sails, small engines, anchor, cannons, plank and small ramp.
- **Fit it out** — ladder hatches, doors, lockers, boxes, repair benches, barricades, batteries, switches, tesla coils and shotgun traps. While you place them, the tesla coil shows its shock radius and the shotgun trap its sensor cone. Sails face straight or at 45 degrees, and a blue arrow shows which way they will push.
- **The same rules as the game** — one connected hull, one steering wheel, up to 10 sails, 5 engines and one anchor, the build area, the netting and the height limit. The builder shows the boat's cost and health, and how many cannonballs, C4, rockets or HV rockets it takes to sink it.
- **Up to three ships per plot** — add more stations and build up to three boats side by side. The top bar always shows the ship you are on, with its health, top speed and course.

## 🧭 The Ship Simulator

- **How fast, how straight** — speed, drag and course come from the game's own boat physics. Sail and engine thrust, the boat's mass, your hull's shape (a pointed bow is faster than a flat one) and shallow water all count.
- **Course overlay** — a line on the water shows where the boat goes with the wheel left alone: green when it runs straight, orange when it pulls a little, red when it turns hard. A panel tells you why, for example which engine pulls it to one side or which sails get no wind.
- **Sails, engines, anchor & ramp** — set or furl the sails, start the engines and drop the anchor, all at once or one by one with E. Sails fill out in the wind and hang slack when blocked.
- **Take the wheel** — press E at the steering wheel and sail with W, S, A and D, at the speed the boat would really reach. It stops at the shore and bumps into other boats, so you can test whether two of your boats lock together.

## 👥 Build Together *(Premium)*

- **Bases and ships with friends** — start a session on the base or ship you have open and invite friends from your friends list or by Steam ID. The invite takes them straight into the right builder. Give each guest build rights or take them away, and every change appears for everyone as it happens. Guests join for free.
- **See each other** — everyone walks around as a player figure with a name tag. When someone takes the wheel, the others see them steering, and nobody can edit that boat until the driver lets go.

![Build Together](docs/media/app/Screenshots/11.0/Build-together.jpg)

## 🏗️ The Base Builder

- **Building like in-game** — the Building Plan, the Hammer and the building wheel under the game's rules for sockets, stability and collision. Every grade and DLC skin, the spray can, undo and redo, and a plot you can shape. Furnish your base with boxes, shelves, beds, workbenches, furnaces, batteries, traps and more, then walk through it on foot.
- **TC range & costs** — see where each tool cupboard reaches, what the base costs to build and what its upkeep takes per day.
- **God Rock, iceberg & cliff bases** — plan bases on the game's large rocks, cliffs and icebergs. Add them to your plot under *Scene › Structures*, or build against them on the 3D map, and the base keeps them.
- **Import, export & the real map** — open Builders Sanctuary designs and CopyPaste or Fortify files, and export bases as CopyPaste (uMod/Oxide) for real Rust servers.

![A God Rock base on the 3D map](docs/media/app/Screenshots/11.0/God-Rock-Base.jpg)

## 🗺️ Bases on Your Server's 3D Map

- **Place it and see whether it fits** — every piece is checked where it would stand, by the game's own building rules: terrain, rock, water, roads and monument zones. You see straight away whether the base can be placed or which pieces need adjusting.
- **Back onto the same rock** — a base built against a rock, cliff or iceberg gets a list of the same structures on the new map, the ones it fits first. *Show* flies you there with the base on it, *Place here* keeps it, and Shift+wheel fine-tunes the height.
- **Build right on the map** — each base you build on the map is a base of its own, with its own name, ready to save to your library and keep building in the Base Builder.

![Place a base on the 3D map](docs/media/app/Screenshots/11.0/place-in-3D-map.jpg)

# v10.0.0 — Widget Overlay, AI Companion, Map Layers & Global Chat

The mini-map has grown into a command centre you can build yourself. Alongside it: an AI companion you can talk to mid-raid, map layers that no longer need the 3D world built first, and chat that follows you around the app.

## 🧩 Widget Overlay

The feature formerly known as *Command Dock*.

- **Widgets around the map** — press `+` to add digital/analogue/Rust-styled clocks, any paired smart switch or alarm, team and clan chat, event timers, Logic Engine rules, session stats, server population, or a Discord line. Each lands in the first free cell and drags anywhere.
- **The map is a widget too** — move it, or remove it entirely for a bar of switches along your screen edge. Its five layers (texture, grid, drawings, icons, players) toggle separately; death markers have their own.
- **Styling** — text colour, size and transparency set once for the whole dock, overridable per widget. A near-invisible dock still reads over snow and water: the text keeps its shadow while the background fades.
- **Lock & arrangements** — lock the layout against accidental dragging; save the whole dock under a name and hover to preview it outlined in place before loading.
- **Translate tile** — paste a line from game chat and read it in your language, or type yours and read it in theirs. Microphone input transcribes and translates, via Windows' own recogniser or your AI model. Google/model is a per-tile choice; removing a key falls back to Google rather than failing.
- **Collapse button** — hides every tile in place and restores the arrangement unchanged on the second press. Optionally takes the mini-map with it (off by default). Survives a restart.

## 🎙️ AI Companion

- **Ask out loud, keep playing** — press the widget or hold push-to-talk. Answer appears under the tile or is read to you. Optional screenshot counts three down first and removes the app from the picture.
- **Your key, your model** — GPT, Gemini, Claude or OpenRouter. GPT and Gemini take the audio directly; Claude and OpenRouter transcribe on your PC first (slower, weaker on names). Gemini has a free allowance; the others need prepaid credit.
- **Local only** — keys are stored on your PC under your Windows account and never uploaded. Recordings go straight to your chosen provider, never through our servers. One key per provider.
- **Current patch data** — crafting recipes and raid costs travel with every question, so it answers with today's numbers.
- **`!ai` in team and clan chat** — answers come back in-game, kept to a line or two. Off for teammates until you allow it, with a per-teammate hourly limit, since every answer bills your key.
- **OpenRouter picker** — fetches free models automatically, searches the rest by name, provider or vision support, with price and context length shown up front. Reasoning effort, temperature, token ceiling, provider fallbacks and prompt-logging are all configurable.
- **Prompt rules** — your own rules ride along with every question. Replies are kept chat-length, the model's thinking is stripped, and raid questions are understood as being about a video game.

## 🗺️ Heatmaps Without the 3D Map

- **Just press Heatmaps** — the button now offers to read the server's map file directly and shows the layer. No 3D build, no rendered world. Keycard layers ask the same question, and Layers has a **Parse all map data** button to do it up front.
- **Extra monuments** — the same read surfaces what the server never reports: icebergs, oases, caves, water wells, ice lakes, jungle ruins, swamps, plus building-blocked zones. They appear on the 2D map immediately.
- **HQM nodes & player spawns** — High Quality Metal gets its own layer, and spawn zones show where a fresh spawn washes up (beach, tier 0/1, temperate or tundra, never on cliff, monument, road or river).

## 🔑 Keycards

- **Two questions, two layers** — *Card Readers* shows which cards the doors at a place want. *Keycards* shows which card you can walk away with. Most monuments do one and not the other (Launch Site has readers but holds nothing; a supermarket is the reverse), so they toggle separately.

## 💀 Who Killed You

- **Read off the death screen** — a tile appears the moment the game reports a death and files the killer's name and weapon using native Windows OCR.

## 🏆 Achievements & Fluent Interface

- **31 discoverable achievements** — earned by finding what the app can do: pairing devices, building the 3D map, arranging widgets. The trophy icon keeps your list, with unread badges.

---

# Rust+ Desktop 9.2.2

Alarms now tell you when they actually happened, and stop repeating themselves.

##🔔 Alarms & Notifications**
• **The time shown is the time it happened** — Google holds notifications while the app is closed and delivers them the moment it reopens. Every one of them used to be stamped with the moment it arrived, so a raid from two hours ago looked like it was happening right now.
• **No more replays at startup** — alarms you have already seen are remembered between sessions. The same alarm at a later time is a second raid, and still comes through.
• **Offline deaths counted once** — a queued death notification used to add another entry to your history at every start, each with the wrong time.
• **Alarm popup fits long server names** — the time has a line of its own instead of being pushed out of view.

##🔗 Smart Home**
• **A warning when the Alexa link dies** — Amazon invalidates the connection whenever the skill is disabled or linked again elsewhere. Voice control keeps working, so the only sign was that raid alerts silently stopped arriving. The app now says so on startup and tells you how to relink.

##💬 Community**
• **Chat and unread fixes** — Subscriber and public messages no longer leak into each other's feed, slow mode shows the remaining wait instead of a generic failure, and the unread badge settles on the right number after a burst of messages or a pending friend request.


# 🚀 RustPlus Desktop 9.1
The Community Hub is here — and the Wipe Tracker no longer floods your connection.

## 🌐 Community Hub
· Global chat, plus a separate Subscriber room
· Group finding with a Steam profile preview before you answer
· Friend list by Steam ID — the message request and the friend request are two separate decisions, so nobody can be spammed into a conversation
· Inbox with unread counts, blocking and reporting
· Replies to individual messages, with a quote and a jump back to the original
· Translate any message into your app language from the right-click menu
· SUbscriber name colours — eight of them, readable on both the dark and light theme

## 🗺️ Farm Routes on the Map
· Draw routes, name them, colour them, show or hide them
· Every route reports its length in metres and how long it takes at sprint speed
· Shared with your team — a teammate's route arrives under their name in brackets

## 🏰 Clan Chat Commands
· Commands now work in clan chat too, granted per clan role
· Door codes and smart switches stay out unless you deliberately include them
· Answers go back to the chat the command came from
· Chat alerts can target either team or clan chat

## 📊 Player Wipe Tracker — please read
· Cloud backup was re-sending the entire day on every observation, every 5 seconds, with a payload that grew until midnight. If your ping climbed while RustPlus Desktop was open, this was why. Only new observations go out now, once a minute.
· Long sessions were being rejected by the server past a certain size — the backup silently stopped partway through the day while still using all that bandwidth. Fixed on both ends.
· A new wipe no longer hits a wall: the oldest archive makes room, and you get a warning while there is still a free slot to choose differently.

## 🏠 Smart Home
· Home Assistant support over a REST endpoint
· Alexa: additional regional endpoints in review, for more reliable device discovery outside Europe
· Google Home is built and passes Google's full test suite — launching it requires a certification aimed at commercially available hardware. We'll keep you posted.

# v9.0.0 — Cloud Platform, Clan 2.0, Wipe Tracker & Genetics 2.0

A milestone release. The backend has moved to a unified cloud platform, the
CCTV and FCM subsystems were rebuilt natively, and two new tools ship with it.

> **This release requires an update if you use cloud features.** The new
> backend only talks to the new client.

---

## Migration notes

**Alexa.** The Smart Home skill is under review at Amazon while its new
authorization endpoints are certified. Existing account links continue to
work; new links are unavailable until certification completes. Should Alexa
misbehave after that, unlink and relink the skill once.

**Discord bot.** No action expected — settings, channels and role
configuration were carried over unchanged. If commands stop responding,
reconnect your account from the app.

---

## 🌐 Cloud Platform

- **Next-Gen Cloud Platform** — backend services migrated to a unified
  platform for better reliability, realtime sync and streamlined role
  entitlements.
- **Cloud Portal** at `rustplusdesktop.cloud` — servers, paired smart devices
  with reachability checks, wipe archives, death statistics and a full server
  map with monument filters and search, all in the browser.
- **Access Denied & HTTP 418 handling** — expired server credentials and
  revoked pairings are now detected and explained, with a clear re-pairing
  prompt instead of a silent failure.

## 📹 CCTV Cameras — rebuilt

- **Native camera engine.** Streaming, control and rendering were rebuilt on
  the native Rust+ camera API. The external Node.js process is gone entirely:
  lower latency, lower memory use, faster startup.
- **Multiple live cameras** — several windows at once, each on its own
  dedicated connection.
- **Analog joystick** replaces the arrow pad. Look and drone movement scale
  with how far the ball is pushed: fine control near the center, fast sweeps
  at the edge.
- **Capability-aware HUD** — auto-detects drones, auto-turrets, PTZ and static
  cameras and shows only the movement, mouse-look, zoom, fire and reload
  controls each one actually supports.
- **Add, name, edit and delete cameras** from a full-width list with inline
  popovers, saved per server.

## 🏰 Clan System 2.0

- **Accurate banner colors.** Banner color unpacking was re-engineered to
  match Facepunch's `0xRRGGBBAA` wire format, rendering all eight in-game
  cloth colors without tint distortion.
- **Large banner showcase** on hover — 270×170 with the true background
  color, drawn insignia, MOTD card and full clan statistics.
- **Pure native WPF context menus** across Clan, Team, Player Tracker and
  Server Manager, with vector icons for opening Steam profiles, copying Steam
  IDs and tracking players.
- **Clan chat** — fixed timestamp parsing and hardened history polling against
  phantom duplicates.

## 🧬 Genetics Lab 2.0

- **Pre-allocation admission solver.** Ground-up rewrite using 18-bit
  bit-packed genotypes, integer weights and zero-allocation candidate pruning.
  **24× to 40× faster**, dropping complex 100+ plant searches from minutes to
  seconds, with 99% less UI thread blocking.
- **Phone camera scanner & gene OCR (beta)** — scan gene sequences from screen
  or phone camera through a dual-recognizer pipeline combining template
  classification with Otsu-thresholded OCR, with shake tolerance and per-slot
  legibility confirmation.
- **Farm Operations Planner & Route Inspector** — step-by-step crossbreeding
  guides, plant inventory tracking and crop cycle management.
- **Fluid animations & accessibility** — FLIP grid animations, staggered result
  entry, interpolated progress and full WCAG support.
- Also available at `genetics.rustplusdesktop.cloud`.

## 👥 Player Wipe Tracker & Death Analytics

- **Native Fluent WPF redesign** of both the tracker and Death Stats, with
  smooth scrolling and modern typography.
- **Cloud wipe map & monument sync** — map upload is decoupled from tracking
  and syncs high-resolution maps, monuments and metadata on connect.
- **Offline wipe explorer** — switch between active and archived wipes, review
  historical encounter counts and inspect past maps with no connection.
- **Steam profile linking** and friendly server name resolution in activity
  timelines.

## ⌨️ Console Helper *(new)*

- **Command browser & keybind manager** — browse, edit, test and bind Rust
  console commands and convars, with built-in parameter guidance and key
  capture.
- **Item suggestions** with live autocomplete and parameter completion for
  rapid command entry.

## 🔑 Team Base Codes *(new)*

- Centralized vault for door codes and airlock PINs, stored per server and
  shared to team chat with `!code`.

## ⚡ Platform & stability

- **Native in-process FCM listener**, enabled by default. Instant pairing
  notifications, reduced memory use and no external Node process.
- **Startup diagnostics** — crash telemetry for failures during startup.
- Compiler warnings resolved; internal services, comments and logging fully
  translated to English

## RustPlusDesk 8.0.3 — Smart Alarm & Oil Rig hotfix

### Fixed

- **Smart Alarm socket subscription on pair.** Freshly paired Smart Alarms are now
  subscribed and queried immediately on the active WebSocket connection. This ensures
  oil-rig triggers and custom alerts recognize entity IDs straight away without
  needing to wait for a reconnect.

- **Cleanup of Oil Rig rules on alarm deletion.** Deleting a Smart Alarm now
  automatically cleans up any associated oil-rig timer rules in the Logic Engine,
  preventing orphaned rules from keeping rig timer status active.

## RustPlusDesk 8.0.2 — Clan chat & server switching hotfix

### Fixed

- **Clan chat stopped arriving after switching servers.** Returning to a server
  you had already connected to in the same session broke the live sync — in the
  app and in Discord — until a restart. Realtime channels are cached by name
  inside the Supabase client, so requesting the same channel again returned the
  instance that was already registered, and registering it a second time throws.
  Channels are now removed from the client rather than only unsubscribed,
  including on the failure path — which is why one failed subscription used to
  last for the rest of the session.

- **Same pattern fixed in two more places:** the audio event watcher, which would
  have failed on returning to a previous server, and the Discord bot listener, on
  listening to the same guild twice.

Thanks to **Makuko** for finding and diagnosing this one.

- **Large updates could never finish downloading.** The updater used no timeout of
  its own and fell back on the 100-second default, which covers the entire transfer
  rather than just establishing the connection. With 8.0.0 at roughly 500 MB split
  into four parallel chunks, each chunk had to move about 126 MB inside those 100
  seconds — around 40 Mbit/s sustained. Anyone on a slower connection was cancelled
  mid-download every time, however long they waited.

- **A failed download now says why.** The timeout was reported as a
  `TaskCanceledException`, which the code treated as though the user had pressed
  cancel, so nothing reached the log. The message read only "Download failed" and
  there was no way to tell a timeout from a network error or a full disk.
  Cancellations and real failures are now separated, and the reason is shown and
  logged.

### Still on 7.x and unable to update?

This fix ships *inside* the new version, so it cannot help an installation that is
already stuck. Download **RustPlusDesk-Setup.exe** from this release and run it
once — after that, updates work normally.

## RustPlusDesk 8.0.0 — Smart Home, Automation & Server Events

The largest release so far: a redesigned interface, new calculators, guided
tutorials, major 3D map work — and a complete answer to Facepunch removing
events and vending machines from the Rust+ API.

### 📡 Event tracking without the API

Facepunch removed dynamic events and vending-machine data from Rust+. Rust+ Desk
now falls back to what the game still tells you: sound.

- **Audio event detection.** The app listens for the server-wide monument cues
  (Oil Rig, Cargo, Deep Sea) and shares detections through the cloud, so everyone
  on the server benefits from anyone who heard it. Optional, on by default, and
  only runs while Rust is running.
- **Process Loopback capture** on Windows 20348+, which listens to Rust itself
  rather than the whole system and therefore cannot be fooled by a video.
- **Trust my own detections.** Shows an event as soon as your own machine hears
  it, without waiting for another player to confirm.
- **Your own Oil Rig crate timers.** Tune an RF receiver to a rig's frequency
  in-game, wire it to a Smart Alarm, and add a *Start Timer* step in the Logic
  Engine. The crate is drawn on the rig with a live countdown, and 15/10/5-minute
  warnings reach team chat and Discord exactly as they did over the API. Alarms
  used this way no longer raise raid alerts and are marked with a badge in the
  device list. A new tutorial covers the wiring.
- Event dock, chat alerts and chat commands adjusted so nothing promises data
  that can no longer arrive.

### ⚙️ Device Automations

- **Player proximity rules.** Switch devices based on where your team actually
  is. Pick a paired device as the anchor — its real in-game position is used —
  set a radius, and choose who counts: anyone online, everyone online, a specific
  team-mate, or the same conditions inverted.
- **In-game time rules**, so devices follow the Rust day rather than yours.
- Each rule defines what happens when the condition matches *and* when it stops,
  so a rule can arm, disarm, or only ever do one of the two.
- Positions are approximate — anchors use the pairing location and player
  positions come from the team map. Leave a margin.

### 💀 Death Stats

- New window with total deaths, average and longest survival, deadliest place
  and deadliest grid.
- Deaths are matched to the monument they happened at using the map's own names;
  base deaths are recognised from your in-game team map notes.
- Live search, per-player filtering, location and time filters, deaths-per-day
  sparkline.
- **Death heatmap layer** puts the same data straight on the map.

### 🎓 Guided tutorials

- A fully localised tutorial system covering the key pages, including inside the
  3D map, with a dedicated page for restarting individual guides.
- Improved overlay positioning for right-to-left languages.

### 🗺️ Map

- **Virtual Deep Sea map** with automatic view switching when entering or leaving
  Deep Sea coordinates, Floating City tracking and precise grid mapping.
- **3D map performance:** opens faster, uses considerably less memory and cleans
  up after closing. Asset initialisation and streaming rewritten.
- Custom HD map URLs.
- Better player-marker size and visibility, custom markers above monument icons,
  fixed day/night indicator.

### 🛡️ Clan integration

- Redesigned clan sidebar with announcements, score, founder, member count and a
  list/tile switcher.
- Member cards with roles, online status, last seen, Steam IDs and notes.
- Full Clan Chat reading and writing inside the app, with Discord forwarding.

### 🔔 Smart Home, Alexa & offline alerts

- Official Rust+ Desktop **Alexa Skill**: control devices and receive Smart
  Alerts even when the app is closed.
- **Offline cloud alerts** via Discord or Telegram calls while the app is shut
  down, with Discord-only webhooks.
- Alarms now record the in-game text of each Smart Alarm, so Alexa can tell two
  alarms apart. It is learned automatically on the first trigger, or typed by
  hand via right-click.
- **The alarm popup window is now off by default.** It steals Windows focus, and
  during a raid that is the worst possible moment. The in-app overlay and sound
  still fire; the window remains available for anyone who wants it.

### 🧮 Calculators & Logic Engine

- Brand new **Raid Calculator** workspace with a detailed item breakdown.
- Recycler calculator improvements.
- Refined Discord and Telegram triggers, actions and formatting; Alexa PIN
  generation.

### 🖥️ Interface

- Modernised left sidebar and general UI, animated startup splash.
- Completely redesigned settings menu and structure with a search bar and
  dedicated Alarms settings.

---

**Note for server admins and players:** on servers that no longer deliver
vending or event data, the shop panel and the affected chat commands are hidden
automatically. Nothing needs configuring — the app checks on connect and adapts.

# 🛠️ Update v7.3.3 | Discord Soft Connect Hotfix

- **Discord Interactions During Soft Connect:** Fixed Discord interactions only receiving a response after Full Connect. Configured Discord commands now work while the app is Soft Connected.

# 🛠️ Update v7.3.1 | Connection Recovery & 3D View Hotfix

- **Reliable Automatic Reconnect:** Fixed an issue where Rust+ could reconnect once but then remain stuck after another connection loss. Reconnect attempts now cancel stale map and shop requests, time out stalled device subscriptions, and recover cleanly.
- **Clearer 3D Map & Heatmap Access:** The 3D Map and Heatmap buttons now stay visible for connected and imported maps, explain when login or 3D map generation is required, and become available immediately after login.
- **Smoother 3D Footprint Building:** The placement preview now stays centered while moving the camera, rotates foundations correctly, and uses faster terrain detection for smoother building.

# 🚀 Update v7.3.0 | Connection, Map Cache & 3D View

- **Soft Connect Chat Commands:** Soft Connect now listens to team chat commands.
- **Connection Recovery:** Improved Rust+ reconnect and recovery when the socket silently times out.
- **Faster, Wipe-Safe Map Loading:** Local map and monument caching speeds up later loads while refreshing correctly after a server wipe.
- **Safer Full Connect:** Full Connect waits for device checks to finish and skips duplicate checks performed during Soft Connect.
- **Device Progress:** Added progress for faster device subscription and status checks.
- **Map Improvements:** The loading overlay clears sooner, wipe information is shown on the map, dynamic markers load sooner, and travelling vendor direction is fixed.
- **Reliable Discord Commands:** Slash commands acknowledge immediately and wait in the background for slower desktop and device responses.
- **Devices Empty State:** The empty state is centered in the device list without overlapping search and type filters.
- **3D View & MapParser:** Added a labeled Rust-style 3D grid, FPS display, adaptive resolution, improved camera defaults, orbit targeting, and clearer control-mode feedback.

# 🎛️ Update v7.2.0 | Devices UI & Recycler Calculator

- **Modern Device List:** Redesigned device rows for consistent sizing, compact groups, cleaner status pills, and responsive layouts.
- **Visual Drag Sorting:** Added a live drag preview, modern drop states, right-click cancellation, and safer item drops.
- **Commands & Hotkeys:** Smart switches now show their chat command and assigned hotkeys directly in the device list, with inline command editing.
- **Device Filters:** Added search and type filters for switches, alarms, storage monitors, and other devices.
- **Map Grid Polish:** Updated 2D grid styling and added zoom-aware line thickness.
- **Map Performance Settings:** Added controls for image scaling, GPU bitmap caching, render scale, and aliased edge mode.
- **Recycler Calculator Refresh:** Expanded the calculator layout and ensured plus-chance values appear for both Wild and Outpost yields.
- **Notification Layout:** Improved notification rows on narrow layouts.

# 🏢 Update v7.1.8 | Apartment Complex 3D Model

- **Apartment Complex Model:** Added the Apartment Complex monument model to the 3D map view.
- **Map Parser Monument Support:** The map parser now recognizes apartment complex prefab data so the 3D view can place the monument correctly.
- **2D Map Icon:** Apartment Complex monuments now use the proper apartments icon in the map view, with the icon bundled in release builds.

![Apartment Complex 3D model](./src/RustPlusDesktop/Assets/Screenshots/7.1.8/apartment_complex.png)

# 🧊 Update v7.1.7 | 3D Map Monuments & Build Surfaces

- **Iceberg Monument Meshes:** Added five iceberg `.glb` monument mesh assets, loaded from `Rust_Assets/Monuments/Mesh` and faded like other monuments.
- **Better Build Placement:** Build mode now raycasts against terrain plus buildable structure surfaces, including rock, cliff, coastal, and iceberg surfaces.
- **Smarter Ghost Placement:** Added `lastBuildSurface` state so ghost placement remembers whether it is on terrain or a structure.
- **Walkable Monument Surfaces:** Walking and camera ground snapping now support marked walkable rock and monument surfaces.
- **Patrol Heli Animation:** Patrol heli now animates both the main rotor and rear rotor.
- **Apartments Icon Matching:** Apartments complex icon matching now handles `apartments_complex`, and `apartments_complex_1` was added to `prefabs_map.json`.

# 🛠️ Update v7.1.6 | 3D Map Hotfix

- **3D Map Loading Fix:** Fixed an issue where the 3D map could open to a blank "Not Found" screen for some users.
- **Restored Missing 3D Assets:** Fixed missing water, grass, railroad, icon, rock, and nature assets in the 3D map.
- **Better Terrain Visuals:** Improved 3D terrain texture blending so biome transitions look smoother and less blocky.
- **Cleaner 3D Runtime:** Improved how the 3D map viewer is prepared and refreshed during updates.

# 🚀 Update v7.1.5 | Velopack Update Flow & Item Lists Update

- **Velopack Auto-Updates:** Integrated Velopack for modern, faster background auto-updates. Update package sizes are now much smaller thanks to delta patches.
- **Compiled MapParser Runtime:** Replaced raw viewer source files with compiled client assets for better 3D map loading and runtime performance.
- **New Item & Recycling Data:** Updated Rust items, stack sizes, and recycling yields in the item list and Recycler Calculator.
- **3D Map & UI Enhancements:** Improved 3D terrain rendering, nature assets, live markers, camera/follow behavior, Steam avatar caching, and chat sanitization.
- **Expanded Localization:** Added and improved translations across many supported languages.

# Update v7.1.0 | Resource Heatmaps (2D & 3D)

🗺️ Brand New Procedural Resource Heatmaps You can now visualize the exact spawn zones for all major resources directly on your map! Whether you're looking for the perfect spot to mine ores or want to know where to hunt animals.
**
🔹 Full 2D & 3D Integration:** The heatmaps are available both on your standard 2D map and as a beautiful, detailed overlay baked directly onto the terrain in the 3D map! 🔹 New Categories: Ores (metal, sulfur, stone), Junk/Trash piles, and all animals (Bears, Boars, Horses, Wolves, and even Chickens!).

⚠️ **IMPORTANT NOTICE FOR THE CURRENT WIPE:** ⚠️ The heatmaps are extracted directly from the map files (.map). If you have already generated a 3D map during this wipe, your local cache files are missing the newly added heatmap layers.

To get the heatmaps on your current map right now:

Close RustPlusDesktop.
Press Windows + R, type %appdata%\RustPlusDesk\3DMaps and hit Enter.
Delete the folder of your current map.
Restart the app and let it freshly extract your 3D map (which will now include the heatmaps). (Starting next wipe, this will happen automatically again!)

Happy farming and base planning! ❤️

# 🛠️ 7.0.2 Hotfixes & Improvements:

- **Seamless 3D Map Setup:** We bundled the .NET 8 Runtime directly into the MapParser.exe. It now works perfectly out-of-the-box on all PCs without requiring any manual framework installations!
- **3D Map Visuals:** Added new and improved ground textures for the 3D Maps. 🗺️
- **MapParser BufferOverflow:** Fixed a bug where the MapParser could get stuck in an endless loop due to a BufferOverflow.
- **3D Map Write Protection:** Fixed an issue where building the 3D Map failed due to Windows write protection. Map cache is now safely stored in %APPDATA%.
- **Storage Optimization:** Added automatic cleanup of temporary MapParser logs and cache files upon successful 3D map extraction to save your precious disk space. 🧹
- **Discord !heli Command:** The Attack Helicopter status command now automatically includes the current [Grid] where the Heli is located! 🚁
- **Account Verification & Password Reset:** Added an in-app password reset option and finally fixed the issue where account verification emails wouldn't send properly. 📧
- **☁️ Cloud Domain Migration:** We have officially merged our Cloud service to a new, dedicated domain: www.rustplusdesktop.cloud! Our new official support email is now: **mail@rustplusdesktop.cloud**
.

# 🚀 UPDATE v7.0.0 | 3D Maps, Base Footprint Builder & Enhanced 2D Maps
The new version is now available! Simply restart your app or download the latest update.

**🗺️ Interactive 3D Maps** Explore your Rust server like never before with our fully interactive 3D Maps! Includes live player positions and death markers to help you strategize and locate loot.

**🔍 Optional Map File Parsing** You can now optionally read your local .map files (safely, as read-only) by clicking the 3D Map button to extract precise in-game details. This brings exact Building Blocked Zones, Caves, Icebergs, and more directly to both your 3D and 2D maps! (And don't worry, the 3D map unloads completely from RAM when closed to save resources.)

**🏗️ 3D Base Footprint Builder** Planning a new base? Use the new Footprint Builder in the 3D map to preview exactly how your base will fit. Test if it fits between No-Build Zones, check slope steepness, or verify water depth before you build in-game.

**⚙️ Refined Logic Engine** Our Logic Engine has been further refined for better performance and stability when constructing custom automation rules.

**📍 Enhanced Map Features** In-game Team Markers are now natively displayed on the 2D map. Plus, we've added beautiful custom icons for all Smart Devices!

**♻️ Recycling Calculator** Recycling Calculator for your Components and more. See the difference between safe-zone and regular recycling right away.

# Rust+ Desktop Update — v6.3.1 :rocket:**
This update introduces a powerful new automation engine, optimized map controls, and massive optimizations to data usage and performance. 

:Warning: **NOTE:** **It's a mandatory update for cloud features because we changed overlay from polling to subscribing / streaming on demand.**

**:brain: 1. Smart Logic Engine (Beta) :control_knobs:**
The highlight of this update! Easily build your own automated workflows:

- IFTTT-Style Rule Builder: Construct rules using an intuitive logic editor with custom delays and conditional actions.
- Triggers: Activate rules via Smart Alarms, Smart Switches, or custom Chat Commands (e.g., !raid), which sync automatically with your Chat Settings overlay.
- Logical Gating: Subsequent steps in a rule function as gating conditions. Execution only continues if the condition (like checking device availability/state) is met. :bulb: 

**Pro-Tip:** This allows you to use unpowered Smart Switches as conditional inputs for your automation flow!
__Future Roadmap:__ Upcoming updates will feature even more triggers, advanced conditions, and cloud sharing to easily distribute rules within your team!

**:map: 2. Teammate Overlay Subscriptions & Left Dock :busts_in_silhouette:**
Managing your team's live map views is now easier than ever:

The new Subscription Dock is placed on the left side of the map sidebar.
- Visual Feeds: Pulse-glow indicators show active teammate map subscriptions.
- Quick Interactions: Updates will come via Live-Feed, Screenshots for Bases are now correctly shared and you can  subscribe to up to 5 Teammates at a time. 
- Hover Subscription Dock to quickly unsubscribe, and access the map drawing overlay mode.

**:chart_with_downwards_trend: 3. Adaptive Polling & Egress Optimization :zap:**
Massive traffic reduction for both the client and servers:

- Replaced static 3-second polling with an intelligent back-off strategy and Live Feeds

**:camera_with_flash: 4. Base Screenshot Indicators & Permission Fixes :european_castle:**
Improved base management on the map overlay:

- Screenshot Indicators: Bases on the map overlay that have screenshots attached now feature small visual indicators, allowing you to instantly identify which bases have uploaded references at a glance.
- Permissions Fix: Fixed a permission bug that was preventing team members from viewing screenshots uploaded to bases by their teammates.

# ⚙️ **RUST+ DESKTOP UPDATE — VERSION v6.3.0** ⚙️

A new update is here! This release brings long-awaited live camera & turret controls directly to your desktop, modernizes smart device management, and ensures maximum layout flexibility for all screen resolutions.

🎮 **NEW FEATURES & IMPROVEMENTS**

🔧 **Remote Camera & Turret Controls (Live Steering)**
* **Interactive Control:** Full remote control integration for Auto-Turrets and PTZ cameras directly within the desktop app.
* **Mouse Steering:** Smoothly pan and tilt cameras by dragging directly on the live image (sensitivity has been fine-tuned for precise adjustments).
* **Continuous Button Inputs:** Press and hold D-pad buttons for continuous steering or action execution (fire, reload, jump, duck).
* **New Borderless Window:** The camera view now opens in a sleek WPF borderless frame (fully draggable and dynamically resizable while preserving the image aspect ratio).
* **Interactive Tiles:** Simply click directly on the camera thumbnail in your dashboard to pop out the live stream window.

🎨 **Custom Smart Device Icons**
* You can now assign custom icons to your smart devices in the Device List for a cleaner overview and quicker identification at a glance.

📐 **Flexible Window Layout & Resolution Support (Stretched Res)**
* Drastically reduced minimum width constraints (Minimum window width: 1000px, Map side minimum width: 400px).
* This allows players using lower resolutions or stretched aspect ratios (like 4:3) to comfortably scale and fit the application on their displays.

📱 **Premium WPF Device List Layout**
* Overhauled the smart device dashboard with a modernized WPF-styled list design, providing a cleaner grid view and faster switch control access.

💤 **AFK Status & Command-Delay**
* Easily identify inactive players! Added AFK status indicators to player cards.
* Custom settings overlays for Team Chat styles alongside customizable command execution delays to prevent spam rate-limits.

🛡️ **Hardened Discord Polling Connection**
* Resolved a database keep-alive issue. Optimizations to the polling database connection now prevent the Discord bot integration from disconnecting after two hours of inactivity.

# **🚀 RustPlusDesktop — Patch v6.1.1 (Hotfix & Optimization)**




# Rust+ Desktop v6.0.2 - Hotfix Update
**🐛 Bug Fixes**

- Event Notifications: Fixed an issue where event notifications (e.g., Deep Sea, Cargo Ship, Patrol Heli) weren't showing up correctly. They now correctly appear in the Event Channel instead of just Oil Rig and Timers.
- Trade Alerts: Trade alerts are now loaded correctly.
- Hotkeys: Fixed an issue causing "ghost" hotkeys.
- Discord Bot: Fixed soft-connect Discord raid alerts.
- Server Optimization: Fixed a server-side memory leak by instantiating the Supabase clients globally in the edge functions.

**✨ New Features & Improvements**
- Player Direction Indicator: Added a direction indicator for the movement direction of players on the map. This feature can be toggled in the Team tab.
- Team Markers Settings: Added a new Team Markers section to the main application settings overlay.
- UI Improvements: Improved the layout of the UI timer section. Matched the events dock and custom timer button backgrounds to the in-game time overlay.
- Discord Bot: Translated various hardcoded bot error messages to English for better consistency.

# 🔥 Rust+ Desktop v6.0.1 Hotfix
- Added TTS support for Discord webhooks
- Reworked custom timers with configurable 1-minute countdown and time-up alerts
- Added a separate Advanced Bot channel for shop alerts
- Fixed stale Advanced Bot channel database entries
- Discord Raid Alerts now work during Soft Connect
- One !switch command can now trigger multiple devices
- Improved the Discord webhook setup window to prevent accidental closing

# 🚀 Rust+ Desktop v6.0.0 - The Cloud & Intelligence Update!

We are incredibly excited to announce our maybe biggest update ever! Version 6.0.0 (which includes all the great changes from our unreleased 5.5 update) brings a completely new Cloud Backend and Advanced Discord Integration to Rust+ Desktop.

IMPORTANT: Rust+ Desktop remains completely FREE! We want to assure everyone that the app and its core features, including the new basic cloud features, are entirely free to use. We have simply restructured how data is synced to open the path for all the amazing new team features to come.

Here is a quick breakdown of how the new tiers work:

**🏠 1. Local Setup (No Account - FREE)**
Your data stays 100% local on your PC. This is exactly how the app used to work if you were playing solo.

❌ No Cloud Sync or Backups
❌ No Device Sharing with teammates
❌ No Web Portal Access

**☁️ 2. Free Cloud Account (FREE)**
By simply creating a free account via Email or Discord, you unlock our new cloud synchronization! This replaces the old "Free Version" and gives you:

✔️ Device Sharing: Sync and share up to 10 smart devices across your team.
✔️ Map Sharing: Share your map overlay (300 KB, 2 Bases, 1 Base-Screenshot).
✔️ Basic Discord: Get basic webhook alerts sent straight to your Discord server.
✔️ Web Portal Access: Manage your account via our new dashboard at rustplusdesktop.onrender.com/dashboard.

**⭐ 3. Subscriber Cloud**
For clans, large groups, and power users, the Cloud Package Supporter Tier unlocks the ultimate Rust+ experience!

🌟 Pro Map Sharing: Up to 3 MB of overlay data, 10 Bases, limitless devices and 5 Screenshots per base.
🌟 Chat Master System: One person's client acts as the "Master" to prevent duplicate chat commands and raid alerts for the whole team. It intelligently hands off master status to another team member when the app is closed!
🌟 Advanced Discord Bot: A bidirectional Discord Bot with custom command permissions, raid alerts, and event queries directly from your Discord server.
🌟 Early Beta Access: Get early access to test versions via our Discord.

Here's our new [Rust+ Cloud Dashboard](https://rustplusdesktop.onrender.com/) for free and Subscriber Roles (you can also create an account or link discord through the app)


# Rust+ Desktop v5.5.0: Custom Timers & Shop Overhaul 🚀
Welcome to **v5.5.0**! This update introduces highly requested custom timers, a completely overhauled in-app shop, and several quality-of-life improvements for the mini map and death markers.

## ✨ New Features & Improvements
### ⏱️ Custom Timers & Chat Alerts
- **Create your own Timers:** Easily set up custom timers directly via the UI or by using the new `!timer [name],[minutes]` chat command.
- **Smart Chat Alerts:** Never miss a beat! Configure automated chat alerts that trigger at 60, 30, 10, or 3 minutes before a timer expires.
- **Active Timer Overview:** Running timers are displayed directly in your chat command window and on the map overlay for quick access.
### 🛒 Huge Shop Overhaul
- **Brand New Shop UI:** The in-app shop interface has been completely redesigned from the ground up.
- **Advanced Filtering:** You can now easily filter vending machine items by price and resource type.
- **New Trade Designs:** Enjoy the brand new "Profit Trade" and "Buy X" visual layouts, making it easier than ever to spot the best deals on the server.
### 🗺️ Map & Death Marker Upgrades
- **Local Death Markers:** You can now customize the exact amount of death markers shown for yourself and your teammates. Death markers are now always saved locally.
- **Background Mini Map:** The mini map will now continue to function and update perfectly even when the application is minimized to the background!
## 🌍 General
- All new UI elements and alerts are fully localized and available in most languages already.
---
*As always, thank you for your feedback and bug reports! Update directly in the app or download the latest release below.*

## 🚀 Patch 5.4.0 is live! 🌍 Global Localization & more
**30+ Languages:** The app now supports over 30 languages with instant, on-the-fly switching.


**🎨 UI Modernization & Overlays**
New Sidebars: Replaced bulky pop-up windows with sleek, modern sidebar overlays for settings.
Cleaner chat views: Chat commands and alerts now open in isolated views to prevent chat clutter.
Your own Map Marker is now slightly darker than your teammates' markers for better visibility.

**🚨 Smart Alert Rework**
Audio alerts can now loop! The mandatory in-app alert popup now acts as your "stop" button when closed.

**🛡️ Data Management & Security**
Backup & Restore: You can now easily backup and restore your server profiles, tracked players, and drawings to an encrypted file.
Granular Reset: Selectively wipe specific app data (e.g., just the cache or pairing config) without needing a full reinstall.
Improved background processes to eliminate UI freezes during state transitions.

**🏗️ Storage & Smart Home**
Fixed the annoying "0 items" Storage Monitor bug – upkeep and items now sync immediately upon connecting!
Improved accuracy for the !upkeep and !upkeepdetail commands.

**🛠️ Bug Fixes & Stability**
Fixed race condition crashes when rapidly switching servers or opening the player window.
Player lists now populate instantly upon "soft connecting".
Fixed infinite loading spinners, broken UI flags, and search filters.

## 🛠️ v5.1.0 🛠️

The "Game Changer" just got a lot more polish. This beta is all about workflow and stability.

What’s new in this version?

- **📦 Shop Integration:** No more popups! Arbitrage and "Buy X" are now built directly into the Shop Detail Panel.
- **⏳ Precise Timers:** Live countdowns for all events in the dock + chat commands to query event status.
- **🗺️ Minimap Upgrade:** Added Circle/Square/16:9 layouts, opacity slider, and a real-time server clock!
- **🏗️ Builder Heaven:** Added !upkeepdetail for granular 24h upkeep reports from your Storage Monitors.
- **🔔 Smart Alerts:** New In-App popup alerts and "Alarm to Team Chat" options.
- **🛡️ Lag Protection:** Increased handshake timeout (15s) and added a chat-alert delay to prevent spam on laggy API servers.
- **⚠️ Player Tracking Overhaul:** The player Tracking System has been changed completely. Please review the changes in Patch Notes in-app to understand what's happening.

## 🚀 Rust+ Desk v5.0  – Game Changer Update!
This release is packed with architectural hardening by @JawadYzbk & significant QoL upgrades.

**🛠️ Core & System**
- Auto-Update System: No more manual downloads! The app now features a background update checker with detailed progress reporting (speed, size, percentage).
- Centralized Runtime Management: More reliable detection and management of Node.js and background CLI processes.
- FCM Hardening: A complete architectural rewrite of background communication to eliminate UI freezes and crashes during connection transitions.

**🗺️ Interface & Map**
Modern Edge-to-Edge Design: A sleek, borderless layout for a truly modern look.
Interpolated Map Movement: Silky-smooth real-time tracking for players and map events.
BattleMetrics Refactor: The BM button has been upgraded to a clean icon and moved directly onto the server connection card.

**👤 Player & Team Tracking**
- Advanced Player List: Rebuilt from the ground up for better performance and styling.
- Custom Grouping: Organize your tracked players with custom Group Names and Colors.
- Live Indicators: Added "Is Online" status and Play Time counters directly to the player cards.

**🏠 Smart Home & Automation**
- Storage Monitor Support: Automatic recognition of Storage Monitors for chat commands.
- Enhanced !Upkeep: Now supports an arbitrary number of connected Tool Cupboards simultaneously.
- Smart Alarm Fix: Audio alerts for Smart Alarms are now working reliably again.

**🛡️ Security & Identity**
- FCM Token Expiry Tracking: The app now proactively warns you via a new sidebar InfoBar before your pairing expires.
- Steam Identity (Preview): New Steam profile integration in the sidebar, laying the groundwork for future account-linked features.

**🛠️ Bug Fixes:** We fixed a LOT of smaller bugs, issues, improved the UI dramatically, the Battlemetrics integration etc. 

## Update 4.5.1 — The Intelligence Update (May 12th) + Shop Polling Hotfix
<img width="595" height="331" alt="grafik" src="src/RustPlusDesktop/Assets/Screenshots/4.5.0.png" />

**📍 Smart Map Follow**
- **Player Tracking**: Lock the camera onto any teammate or yourself. The map smoothly centers on the target, making it ideal for tracking raids or roams in real-time.

**💬 Chat Command Automation**
- **Switch Control**: Control your base from anywhere by assigning aliases to Smart Switches. Use !toggle, !on, or !off in team chat.
- **Direct Setup**: Manage all your chat command bindings directly within the Team Chat Overlay.

**🛡️ Stability Overhaul**
- **Reliable Sync**: Fixed "ghost" devices and stale data by implementing a complete session reset on disconnect.
- **Fast Probing**: Optimized device checks to prevent UI hangs during server lag or when devices are missing.

## Update 4.2 — Cargo Ship Overhaul (May 5th)
<img width="595" height="331" alt="grafik" src="https://github.com/user-attachments/assets/5e19a7b3-9231-4dc3-8c3b-0a6d14bad1d3" />

**🚢 Smart Cargo Tracking**

- Route Learning: After the first full Cargo cycle, the app remembers docking times, total map life, and trigger points — saved per server and map wipe, resets automatically after a wipe.
- Docking Countdown: A live countdown appears below the Cargo Ship while it's anchored at harbor. Docking duration is learned per server; the default fallback is 8 minutes.
- Remaining On-Map Timer: Once a full cycle is tracked, a remaining-time countdown is shown in the Event Dock and on the Cargo Ship marker. 
<img width="503" height="326" alt="grafik" src="https://github.com/user-attachments/assets/471ed1f8-9af3-4d5b-b3f8-9909b398a217" />

**💬 Cargo Chat Notifications**
<img width="596" height="44" alt="grafik" src="https://github.com/user-attachments/assets/7ae05e27-65fe-48a3-b141-3e519762d37f" />
- Arrival Warning: Team chat alert ~5 minutes before Cargo docks at the next harbor (requires a learned route).
- Docking Alert: Notification when Cargo anchors at a harbor.
- Departure Warning: Notification 5 minutes before Cargo leaves.
- All three can be toggled individually via right-click on the Chat Alerts button.

**🛢️ Oil Rig Crate Countdown**
~~- The app detects when a Chinook hovers over an Oil Rig and automatically starts a crate countdown on the map.~~
<img width="651" height="223" alt="grafik" src="https://github.com/user-attachments/assets/1435999f-e06e-4f1e-9695-92d9df78e429" /> 
(fixed by FP - we'll try to bring it back in)


## Update 4.1.0 - Crosshair Editor (Right Click Crosshair icon to access) (May 1st)

**𖦏 Custom Crosshairs**
- **Draw your own**: intuitive pixel-art style editor. Supports drawing tools (Pen, Pixel, Line, Square, Circle), custom colors, adjustable thickness and opacity, and full Undo/Redo support.
- **Upload PNGs**: Upload existing PNG images to use as crosshairs. The editor automatically scales them to fit the pixel grid. You can also right-click to erase individual pixels and easily rename or delete your creations.
![CrosshairEditor](./docs/media/app/Screenshots/v4_5.png)
---

## Update 4.0.0 - The Evolution Update | Major Map & Stability Overhaul (April 30th)

**🚀 Key Highlights**
- **Rebuilt Core Architecture**: A massive refactoring of over 4,000 lines of code into a modular system, ensuring the app is faster and future-proof.
- **"Dead Reckoning" Resilience**: Markers and shops no longer disappear during brief server lags. The app now uses predictive interpolation to keep player and event icons moving smoothly even when data is delayed.
- **Interactive Event Dock**: A new real-time sidebar for active events (Patrol Heli, Cargo Ship, Chinook, etc.). Click any event to **auto-lock and track** it dynamically across the map.
- **Smart Shop Clustering**: Multiple vending machines in one base are now grouped into clean cluster icons. Hovering over them reveals a redesigned, scrollable list of all items without map clutter.

![V4 Map Overhaul](./docs/media/app/Screenshots/v4_map_overhaul.png)

**🛠 Improvements**
- **60 FPS Map Animations**: Butter-smooth zooming and panning with a new cinematic "Overview Dip" when jumping across the map.
- **Modern Shop Search**: Powered by WebView2, the new search interface is near-instant and includes advanced arbitrage (Profit Trades) and pathfinding tools.
- **Offline Icon Caching**: All item icons are now securely cached locally using SHA1 hashes, making map loads instant and saving massive bandwidth.
- **Flexible UI**: Added a GridSplitter for a resizable sidebar and the ability to hide the system console to maximize map space.

**🙌 Special Thanks**
This milestone release was made possible by the incredible contribution of **[JawadYzbk](https://github.com/JawadYzbk)**, who rebuilt the core architecture and implemented the advanced map features!

---

## Update 3.5.0 - Player Intelligence & Background Ops (April 22nd)
**🚀 New Features**
- **Advanced Activity Intelligence**: Introducing a full-scale player tracking system! View 12-week GitHub-style activity grids and 24-hour heatmaps to predict when your enemies (or friends) are most likely to be online or sleeping.
- **Background Operations**: The app can now reside in your System Tray. Collect player data 24/7 without having the main window open.
- **Single Instance Management**: Launching the app via `rustplus://` links or a second desktop shortcut now automatically focuses your already running instance.
- **Auto-Start**: New option to launch the app minimized with Windows, so your tracking database is always up to date.

**🛠 Improvements & Fixes**
- **Battlemetrics Accuracy**: Completely overhauled server identification. Fixed an issue where servers on shared IP ranges (like Rustoria) were sometimes incorrectly identified. 
- **Tray Menu**: Dynamic tray context menu showing current tracking status and last update time.

**🙌 Special Thanks**
A massive shout-out to [JawadYzbk](https://github.com/JawadYzbk) for contributing this entire intelligence system and background logic!

## Update 3.4.0 - Custom Alarms & Device Grouping (April 26)
**🚀 New Features**
- Customizable Smart Alarms: You can now set individual popup alerts and custom audio files. Perfect for turning up the volume and getting woken up specifically for Raids!
- Smart Device Groups: Organize your setup by merging devices into groups. You can rename these groups and control multiple devices simultaneously with a single click (bringing the power of hotkeys to the UI).

**🛠 Improvements**
- Enhanced Team Uploads: Device uploads for team members now fully support hierarchical group structures. No matter how many devices you manage, everything stays organized and easy to navigate.

## Update Notes 3.3.1 (February 16th 26)
~~- **New Pre Deep Sea Notification:** Before Deep Sea is triggered, you can get a notification in Team Chat (around 3 minutes ahead of actual spawn) -> note that the direction will always be shown in West - this is not the actual spawn location. It's just coming from the fact that Deep Sea shops have negative X-coordinates.~~
(Fixed by Facepunch)
- **Stability Patch:** Even on weak servers the connection should now be more stable and smart devices should work more reliably. Reduced duplicate chat fetches, made shop search and shops more stable with caching icons to local drive.

## Update Notes 3.3.0 (January 18th 26)
~~- **New Oilrig Countdown:** When Oilrig is triggered, a crate icon with the remaining time appears on the map. Optional Team Chat notifications remind your team every 5 minutes until the crate unlocks.~~ (Fixed by FP)
- **Leader Auto-Promote:** No more AFK leaders! Team members can now type `!leader` in chat to be instantly promoted to team leader (requires current leader to have the app open).

## Update Notes 3.2.1 (November 21st 25)
- You can now share Smart Devices with your team! No more pairing in-game needed. 
  One guy who pairs the devices is enough - rest of the team just imports with 1 click.

## Update Notes 3.1.2 (November 17th 25)
Version 3.1.2 brings full Storage Monitor integration and the following optimizations:
![Update](./docs/media/app/Screenshots/3.1.0.png)
- Shop alerts now also trigger when item was sold out and then comes back online
- Storage Monitor shows traffic light upkeep indicator (from 1 hr. and less)
- Map can be zoomed with NUM +/-
- No duplicate chat notifications when server had been desynced for a short amount of time

## Update Notes 3.0.0 (October 30th 25)
- FULL Shop Analytics Overhaul!
  This comes with instant check for profit trades, trade route check (Buy X for Y) and more
- Map Overlay
  You can draw, set markers, share your map markers with team mates
- Shop Alarm system
  Get alerts (in chat or audio alerts) when a new shop pops up or when a suspicious shop disappeared or when your desired item is back in stock
- new Patch Notes Button with all new features explained

... and more


## Update Notes 2.0.5 (October 6th 25)
- Global Device Hotkeys are here! Assign one key to multiple devices to group them together.
- new Update Button (Bug: reads current version as 0.0.0 so it will always find an update - will be fixed in the future)
- new Pairing possibility through Edge Browser + better Logs
- Mini Map Overlay for ingame use
- Crosshair Overlay
- Team Management
- Camera Support
- Promoting Teammember to Leader
- Death Markers
- Grid Corrections
- Notifications in Chat for Deaths, Spawns, Online, Offline
- added fetching icon symbols from rusthelp.com (including Blueprint Fragments)

![Update](./docs/media/app/Images/V2-1.png)
![Update](./docs/media/app/Images/V2-2.png)
![Update](./docs/media/app/Images/V2-3.png)

Enjoy! :) 
---



## ✨ Features



- Pair Rust servers via Steam + Rust+ Companion
- **Player Activity Intelligence: 12-week heatmaps & 24h activity forecasts**
- **Persistent Background Tracking & System Tray integration**
- **Single Instance Management (Named Pipes)**
- Share Smart Devices and device groups with your Team
- Track Storage Monitors and Upkeep Time 
- Auto-start listener when connecting to a server
- Dynamic map (Cargo, Patrol Heli, Chinook, Travelling Vendor, Players, …)
- Smart Devices (pair in-game while connected — shows up instantly)
- Local storage of paired servers & devices, map overlays
- Vending Machine Search System for Buy and Sell orders
- Profit Trade analytics and deep trade route search (buy X for Y) 
- Open-source for transparency and trust
- Team Chat support and event spawn posts to chat
- Camera Support (no pannable cams yet)
- Mini Map and Crosshairs as Rust Overlay
- Death Markers
- Profile Icons
- Chat-Notifications for spawns, shops, deaths, events and more

---



## 🐞 Known Issues


- **Mixed languages**: Some UI texts may still show in German if a translation was missed  

- **Server-Hopping:**: Hopping through servers too quickly can cause the Listener to crash

- **Many shops**: Hovering 8+ shops at once can cause the Tooltip to flicker

- Please report other issues in the [Issues section](../../issues)

---



## 🛠️ Installation & Setup



1. **Download & install**  

   - Get the installer from **[Releases](../../releases/latest)** and run it



2. **First run**

   - Click Pairing (Listening) to start the initial setup of the Listener.
   ⚠️ **IMPORTANT**: IF error message pops up, please restart the app, rightclick on the button and click on "Try Pairing with Edge".

   - A browser popup will ask you to **pair with Companion** (Facepunch)

     let it run until it's set up (needed only once)

   - Click on "**Login with Steam**" and authorize your local PC to Steam (localhost)  

   - Allow the connection → your Steam account is linked



4. **Pair a server**  

   - In the app, click **Listening (Pairing)**  

   - In *Rust*, click the **Rust+ Pairing Link**  

   - The server will appear automatically in the app



5. **Connect**  

   - Select the server and click **Connect**  

   - Future sessions won’t require another Steam login


6. **Smart Devices**  

   - While connected, pair a device or server in-game → it appears instantly in the app

7. **If the FCM Listener won't start after a while of using the app**
   - you probably have to do the Pairing Process again.
   - Rightclick the Pairing button and select "Delete Config + Pair".
   - That's it.

## 🛠️ Why initial FCM registration is required:
<details> 
   <summary>FCM Registration Explanation</summary>
On first launch, the app needs to establish a connection to the Rust+ Companion API.
The native registration flow opens a Chromium-based browser for Steam login, stores the resulting credentials, and then receives Rust+ notifications directly through FCM.

**Requirements for successful registration**

- A Chromium-based browser must be installed.
- Local loopback (`127.0.0.1`) must be accessible for the login callback.
- A valid Steam login is required.

**Outbound connections must be allowed on:**

- TCP 5228–5230 (Google FCM, mtalk.google.com)
- TCP 443 (HTTPS to Steam, Facepunch, Google)

**👉 After successful registration, the token is stored at**
`%APPDATA%\RustPlusDesk\rustplusjs-config.json`.
You only need to re-register if this file is missing or corrupted.
  </details>
  
<details>
<summary>🔧 Troubleshooting Registration</summary>

If the initial pairing does not work (no browser window opens, or it keeps restarting):

- **Check outbound connections**  
  Test if the required ports are open:  
  ```powershell
  Test-NetConnection mtalk.google.com -Port 5228
  Test-NetConnection companion-rust.facepunch.com -Port 443
  Test-NetConnection steamcommunity.com -Port 443
  ```

  All should return TcpTestSucceeded : True

- **Config reset**

If all else fails, close the app and delete:
`%APPDATA%\RustPlusDesk\rustplusjs-config.json`
On next launch the registration will run again.
  </details>
---



## 📸 Screenshots



### Main Screenshots

![Main Background](./docs/media/app/Images/rustplusbg.png)

![Background 2](./docs/media/app/Images/rustplusbg2.png)

![Background 3](./docs/media/app/Images/rustplusbg3.png)

![Background 4](./docs/media/app/Images/rustplusbg4.png)

![Background 5](./docs/media/app/Images/rustplusbg5.png)

![Background 6](./docs/media/app/Images/rustplusbg6.png)

![Background 7](./docs/media/app/Images/rustplusbg7.png)

![Background 8](./docs/media/app/Images/rustplusbg8.png)



### Video Overview

[![YouTube Video](./docs/media/app/Images/rustplusbg.png)](https://www.youtube.com/watch?v=4NlFuLPK4wk)

*(click the image to watch on YouTube)*



---



## 📜 License



This project is licensed under the [GNU GPLv3](./LICENSE).

SPDX-License-Identifier

GPL-3.0-or-later



## Release Checksum:

SHA256-Hash for current RustPlusDesk-Setup.exe 6.1.1:

sha256:6f43839d3350a8856937e2f9ce7412c10c830fe2c91c03e08f468545d5b92572

---



## 🙌 Contributing



Found a bug or want to help?  

Open an [Issue](../../issues) or create a Pull Request.



## Subscribe?



Sure, why not :) 

**https://rustplusdesktop.cloud/pricing**

