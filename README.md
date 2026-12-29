# DW2 Empire Overview

A Distant Worlds 2 mod that shows your empire as a web page you can keep open next to the game, for example on a second monitor. The game has no outside API, so the mod runs a small web server inside the game and serves the page and the data itself. Nothing else needs to be installed: open `http://localhost:4722` in any browser while the game is running.

The idea is a helper, not a second game: each screen answers "what needs me?" or "what is happening?", and anything you click takes you to it in the game.

> **BETA.** Every screen is in place and it is played with every day, but there may still be rough edges, and numbers that do not match the game in every case.
>
> A confession: I'm fairly new to Distant Worlds 2. I built this while learning the game (and learned more about it building this than in my first 40 hours of playing), so some things here may not make much sense to a seasoned player: a number read the wrong way, a screen that misses what really matters, an alert nobody needs. If something looks off, or you miss something you check all the time in the game, please [open an issue](https://github.com/xupisco/dw2-overview/issues) or comment on the [Steam Workshop page](https://steamcommunity.com/sharedfiles/filedetails/?id=3846464373). Feedback and suggestions are very welcome; a screenshot of the page next to the game's own screen helps the most.

Get it on the [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3846464373). Requires the [DW2 Mod Launcher](https://github.com/lucky-wolf/DW2-Mod-Launcher/releases). Tested with Distant Worlds 2 version 1.3.8.8.

## What it shows

The menu: **Dash**, **Ships**, **Economy** (Resources, Construction, Research), **Empire** (Colonies, Characters, Chronicle), **Relations** (Diplomacy, Wars), **Galaxy** and **Codex**. A group's name opens the page used last in it; its arrow, or a hover, lists them.

- **Dash:** cash, population, yards, the research in progress, idle ships and wars at a glance; **Needs attention** (advisor suggestions you can accept or decline right there, idle yards, an empty research queue, critical resources and whether anyone is already on them, unhappy colonies, low fuel); the **supply table** as the game shows it; what the yards are building. Blocks can be turned on, resized and dragged into another order.
- **Construction:** everything being built or queued in yards, bases built in place, construction ships on their way to build, bases ordered and still waiting for a ship, and idle yards. A mining base says what its site holds, coloured by how short the empire is of it. Filters by state, kind, work and role.
- **Ships:** every ship and base with its mission in the game's own words (the places in it are links), what it carries, and fuel or energy only when they are low. Grouped by role, mission, system or fleet (a fleet's name selects the whole fleet in the game); table or cards; inside each group idle ships, ships short of fuel and damaged ships first, or another order (mission, fuel, damage, name), either way.
- **Resources:** the supply table (Adequate / Low / Critical, matching the game's rule), each resource with its stock, how long it lasts at the current pace, and the next step: where it is mined, a station being built or ordered, the best known deposit, or none known. Mined and new mining locations (in the game's own priority, with who is already going there). Each list has its own order (priority, runs out, net rate; most needed, richest, system; name), either way. Table or cards; details in a modal.
- **Trends:** the mod records the empire every game month, page open or not (`data\Logs\DW2Overview\history`, one JSON Lines file per game; an earlier save drops the later months). Each resource has a 5-year line of its stock; a chart beside the supply table compares up to 8 resources as % of the level to keep, stock, net rate or price; a strip under the supply table shows how many were low or critical each month; a resource's details chart it over the whole game.
- **Galaxy:** the systems your empire knows on a map, beside an explorer where each system and each place is a folder (only what the empire has found: the stars it has not explored are just names, as in the game). The map answers one question at a time: Owners, Resources (where a resource you are short of, do not mine, pick, or that the open place has is known), Activity (your ships by what they do, idle ones in amber, your freighters' and mining ships' routes), Colonize (the best planet with no colony you know of), Danger and War (battles going on and before, your colonies under attack, enemy fleets known to be coming). Close in on a system and the map becomes the system's own: orbits, planets, moons, asteroids, bases and your ships, which glide as they move with a line to where each is going; the list then shows only what the map shows. A system lists its resources (the ones you do not mine fainter), your ships by fleet, your bases and its places, each saying who is on it; a place shows everything at its game location, as the game's overview does. Hovering a ship, base or place lights it on the other side; "Follow the game" opens what you select in the game. Optional effects: pulsing rings and a faint constellation.
- **Diplomacy:** the factions your empire has met, as the game's diplomacy screen shows them (only what your empire knows), with empires, pirates, independent colonies and threats apart. Each with how it feels about you and where that is heading, every reason with its own trend (the game's own figures), treaties, your strategy, its reputation and war weariness, the game's Empire Info (known colonies, people, revenue, military seen), trade both ways (what it can supply of your shortages and what you can supply of its, by the game's own rule) and its relations with the others you know. Who is ahead: the game's victory progress, the race to victory and each empire against you, with its race's own goals. "Who likes whom" puts every faction against every other; Over time charts them month by month. A faction that leaves the game stays under Destroyed.
- **Colonies:** cards with a planet drawn from the game's own colours, population and its growth, development, corruption, tax, approval, the planet's resources and the events going on there (plagues, disasters...) with the game's tooltip, and colonies in trouble first. **New colonies** is the game's own list of colonization targets, in its priority: suitability for your best race (with its band and stars, as the game shows it, and each race on hover), quality, an independent colony's people and the chance they join you, colony ships on the way, resources and danger.
- **Characters:** the leader, governors, admirals, generals, scientists, spies and ambassadors, by role: where each one is (a link to it in the game), skills with their progress, traits once the game shows them, a spy's mission, and their latest events.
- **Chronicle:** the story of the game as a timeline, across (a column per year) or down: colonizations, first contacts, wars and treaties, battles with losses, research breakthroughs, spy missions, the characters' lives, colony and population milestones and the galaxy's news, each with a link to where it happened. It starts full, from the characters' own histories (the game keeps them from the start), and is kept per game; an index of the years beside it jumps to any.
- **Wars:** what is happening now (battles going on, colonies under attack, enemy fleets coming), each adversary as a card (where things stand, the game's war score, battles and losses; a click shows only its battles, and the war's numbers for an empire), and a log of every battle your ships fought, recorded per game whether the page is open or not.
- **Research:** the numbers of the game's research panel (output against the potential and where the gap comes from, population and labs, funding, bonuses with their sources, a chart over time); the research tree's groups with how far you are in each; the whole tree, level by level, each line opening to its details and the projects that come after it, or what can be started now as cards; a component a project gives, as the Codex tells it, over the page; what was researched lately and what only you know; the queue with days left, the crash program and what each project gives, changed right there (+, the arrows, ✕); the project the game's "Recommend next project" picks; the shortest path to any project, step by step; research stations, places with research bonuses and your best component of each kind. A project's name opens it in the game's research screen, the book its entry in the Codex.
- **Codex:** a searchable manual of the game, beside your empire: resources (what they are, bonuses, which planet types have them and how often, the components that use them, your stock and where you mine them), planet types (quality, resources, how suitable each race finds them, your colonies there), races and governments (bonuses and features), components (the game's own stats at the first and the last tech level, what they need, the research that brings them), research projects (what they give, their hulls compared side by side, facilities, prerequisites, researched or not), and the Galactopedia's own articles. It reads the definitions the game has loaded, so other mods' changes show as the game uses them. The list folds by kind and subgroup (Recent and Your empire on top), its search looks in the kind picked, and Back and Forward walk through the entries.
- **Messages** (the message icon at the top right): the game's message log; a message opens whole in a modal, with the game's own buttons (Accept, Dismiss, "Take me to…"). The log drawer (`W`) has a search and the game's message preset. The lists can follow the game's own message filter, and its preset (All Types, Default, Focussed, Priority) can be picked from the page; it changes in the game too.

## Playing with it

- **Alerts:** new game messages as toasts (or Windows notifications while the page is in the background, if you turn them on), by priority, with mute per message type, or only for what the game's message filter shows. Offers that wait for your answer ("Accept Trade") get Accept and Decline until they expire, and a right-click on a toast also dismisses the message in the game when the game has it open. **Watch** rules alert you when something changes: the game paused itself, nothing is being researched, a yard ran out of work, a ship became idle, a colony is unhappy, a resource became critical, cashflow turned negative.
- **Agenda:** what is coming up, soonest first, grouped by real time at the game's speed (next minute, next 5 minutes, later): ships and fleets arriving, research, construction, accepted missions with their deadline, characters travelling or on a mission, colony events ending and resources running out. A filter per kind on top and the "Needs attention" alerts at the bottom. `Q` opens it on the side of the Overview; its window icon opens it in a small window of its own (`/#next`) to keep beside the game. A click selects the thing in the game or opens its tab, in one Overview window.
- **PiP:** a floating panel with live cards for what you pin (a ship, fleet, colony, research project or war). Your ships' battles show up in it by themselves (Auto): both sides by fleet, hull and shields, losses, and a bar of who is ahead; a new battle starts folded, and a finished one leaves after a minute, with a bar running down that time. Drag, resize or fold it; a double click on its title fits its height.
- **Command palette (Ctrl+K):** find any ship, base, colony, fleet, resource, page or anything the game knows, by name, kind, system or mission (accents ignored), and the Codex's entries by name; `>` runs the game's own commands (open screens, pause…).
- **Command palette in the game (Ctrl+K inside the game):** the same idea without leaving the game: ships, fleets, systems and planets you know, your characters, the empires you have met, research projects and the game's shortcuts (`>` for only those). Enter selects, opens or runs; Ctrl+Enter also takes the camera there; Tab lists only what is in the same system or of the same kind; Esc closes. Empty, it starts with the last ones you chose. In Portuguese with the pt-BR translation mod.
- **Help:** a `?` beside a tab's title opens the Galactopedia's article on the game's matching screen; a colony's planet type and races, and a resource's details, open their Codex entries.
- **Header:** the brand's diamond is lit while the page updates (a click freezes the page); at the right your empire (flag, name, cash), the date with play / pause (the page's edges glow while the game is paused), search, messages, alerts, mute, and a menu with music, theme and language.
- **From the game:** `Ctrl+Alt+9` opens the page in your default browser (the game says so the first time a save is loaded).
- **Keys on the page:** `Space` play / pause, `Q` the Agenda, `W` the message log, `Ctrl` + wheel the page's scale (also in the menu), `/` the search, `Esc` clears the filters.
- **Narrow windows:** a menu button, tables as cards (the server answers on this computer only, so a phone cannot reach it yet).

## Privacy and performance

- **Nothing leaves your computer.** The server answers only on this machine (`localhost`), so other machines cannot reach it, and the page loads nothing from the internet (fonts and scripts are in the mod). No telemetry, no accounts.
- **Other websites can't use it:** they cannot read its answers, and commands need a per-session token (details under [How it works](#how-it-works)).
- **Light on the game:** it reads the game at most once a second, and only while a page is open; with no page open it only records one small point a game month for the trends. Early in a game a read takes a few milliseconds (each list's time is in the log). Big late games are not measured yet: if you notice a slowdown, please [say so](https://github.com/xupisco/dw2-overview/issues).

## Install (development)

Requirements: .NET SDK (8 or newer) and the game installed.

```powershell
.\install.ps1 -LiveWeb
```

The script builds the mod, copies the DLL, `mod.json` and the `web\` folder to `<game>\mods\DW2Overview\`, and adds `mods/DW2Overview` to `mods.json` and to the launcher's `mods.<profile>.json` (keeping a backup copy).

Options:
- `-LiveWeb`: the installed mod serves the page straight from this repository's `web\` folder, so a page change only needs F5 in the browser, not a game restart. Without it, the installed page is served, as players get it.
- `-NoRegister`: copy only, without touching the mod lists.
- `-GameDir "..."`: another game folder.

While the game is running its DLL is locked: close the game to install a new DLL.

## Settings

In the DW2 Mod Launcher, the mod's settings have **Web page port** (4722 by default; a whole number from 1024 to 65535, used the next time the game starts) and **In-game command palette** (on by default).

For development, an optional `overview.json` in `<game>\data\Logs\DW2Overview\` (next to the log, outside the mod folder, so it is never published with the mod); the keys it has win over the launcher's:

```json
{ "port": 4722, "webRoot": "D:\\path\\to\\web" }
```

A `webRoot` without `index.html` is ignored (logged), and the mod's own `web\` folder is served.

## How it works

| Part | What it does |
|---|---|
| `src/Snapshot.cs` | A postfix on `DWGame.Update` reads the game's data on the game thread, at most once a second and only while a page has asked for it recently, and keeps it as ready-made JSON |
| `src/History.cs` | One point a game month (cash, population, and each resource's stock, rates, level to keep and price), recorded whether or not a page is open, in a JSON Lines file per game; an earlier save drops the later points |
| `src/Reference.cs` | The Codex's catalog: the game's loaded resources, planet types, races, governments and Galactopedia topics, built once per loaded game (the Galactopedia's text files when its topics are not loaded; they mix UTF-8 and Windows-1252) |
| `src/Galaxy.cs` | The Galaxy tab: the systems the empire knows (`VisibilityMap.GetKnownSystems`, the owner from the colonies it knows, its presence, resources, ships and supply routes), and one system's explored orbs, known colonies and bases, ships and positions, as the empire knows them |
| `src/Views.cs`, `src/Resources.cs` | What each list holds: colonies, research, messages, ships, the index for the palette, resources and deposits |
| `src/Follow.cs` | The PiP panel's live cards, and every battle of your ships: tracked each tick, kept in a log per game when it ends |
| `src/Wars.cs`, `src/Characters.cs`, `src/Chronicle.cs` | The Wars, Characters and Chronicle pages (the Chronicle keeps what it reads in a file per game) |
| `src/Flags.cs` | An empire's flag as a PNG, read back from the texture the game drew it with (the flags live in content bundles, not files) |
| `src/Server.cs` | `HttpListener` on `http://localhost:<port>/` only; serves `web\` and the JSON, never touches game objects |
| `src/Commands.cs` | Commands from the page are queued and run on the game thread in the next frame |
| `src/Audio.cs` | Mute (the game's audio sessions in the Windows mixer) and the music volume (the game's own setting) |
| `src/MessageFilter.cs` | The game's message filter: which messages it shows (`EmpireMessage.CheckMessagePassesFilters`) and its presets |
| `web/index.html` | The page (plain HTML and JavaScript, no build step) |

The page is one client of a small JSON API, so other front ends could use it too. Version in `/api/info`.

| Read (`GET`) | |
|---|---|
| `/api/info` | mod and API version, empire, date, economy, counts, game paused / speed, sound, session token |
| `/api/construction`, `/api/ships`, `/api/colonies`, `/api/research`, `/api/messages`, `/api/resources` | the lists behind each tab |
| `/api/index`, `/api/search?q=` | everything the palette can find; the game's own "search known items" |
| `/api/chronicle` | the Chronicle: the game's story as dated events (characters' histories, contacts, news, battles, milestones) and each year's colonies and population |
| `/api/characters` | the Characters page: the empire's characters with role, place, skills, traits, mission (with its end and chance) and latest events |
| `/api/quests` | the Agenda: the missions the empire accepted, with who offered them, deadline, reward, penalty and target |
| `/api/wars` | the Wars view: the game's war score for each side of each war (WarTracking), and the battle log the mod records |
| `/api/follow?keys=ship:12,fleet:3,colony:45,research:7` | the PiP panel: live cards for what is pinned, and the battles your ships are in (both sides, hull and shields, losses) |
| `/api/flag?empire=<id>` | an empire's flag as a PNG (yours when no id is given); 404 when the game's texture cannot be read |
| `/api/commands` | the game's key mappings, as commands |
| `/api/galaxy`, `/api/system?id=` (or `?orb=`) | the systems the empire knows; one system as it knows it |
| `/api/reference` | the game's definitions (resources, planet types, races, governments, components, research projects, hulls, planetary facilities) and Galactopedia articles, for the loaded game |
| `/api/researchview` | the Research page: the research panel's numbers, the queue and what is available with the game's tooltip facts, the tree's groups and projects, the game's recommendation, stations, places with bonuses, best components, what only you know |
| `/api/researchpath?id=` | the shortest path to a project from what is researched |
| `/api/refstate` | the empire's side of research: researched, started and closed projects, and the hulls each resolves to for it |
| `/api/history?since=&epoch=` | the empire over time, one point a game month (cash, cashflow, population, colonies, and per resource stock, rates, level to keep, price); with `since` and the `epoch` it last got, only the newer points |

| Commands (`POST`, header `X-Overview-Token`) | |
|---|---|
| `/api/goto` | `{"type": "ship" \| "orb" \| "fleet", "id": 123}`: select and center it in the game |
| `/api/key` | `{"id": 7}`: run one of the game's key mappings |
| `/api/suggestion` | `{"key": "...", "accept": true}` or `{"key": "...", "button": "yes" \| "no" \| "other" \| "show"}`: answer an advisor suggestion or press a button of the game's message dialog (a message from the log that waits for an answer, such as an "Accept Trade" offer, is opened in the dialog first) |
| `/api/research` | `{"id": 266}`: open a project in the research screen |
| `/api/researchqueue` | `{"ids": [266, 270], "mode": "append" | "front" | "up" | "down" | "remove"}`: change the research queue through the game's own task |
| `/api/audio` | `{"mute": true}` or `{"music": 0.5}` |
| `/api/msgpreset` | `{"id": 1}`: pick the game's message filter preset (the order of `gameFilter.presets` in `/api/messages`) |

Security: the server listens on localhost only, so other machines cannot reach it. Other websites open in your browser can send requests to localhost, but they cannot read the answers (no CORS headers), requests carrying another site's `Origin` are refused, and commands also need the per-session token, which forces a CORS preflight that the server never grants.

Development notes, in Portuguese: [PLAN.md](PLAN.md) (plan and decisions) and [FINDINGS.md](FINDINGS.md) (how the game works inside, as found while building this: the supply rule, missions, stock, and more).

## Credits

Made by Leandro with the help of Claude, Anthropic's AI assistant, which wrote much of the code and the documentation.

## License

MIT, see [LICENSE](LICENSE).
