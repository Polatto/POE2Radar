# Changelog

What changed in each version, newest first. Downloads are on the [Releases](https://github.com/Polatto/POE2Radar/releases) page.

## 0.30.0 (2027-01-02)

### Added

- **Battle guide.** Open a battle on the Atlas and a card beside it tells you which troops to place and how many, like *Place 45 Seraph of Blind Devotion*. It picks the least power that lets you in, because players found that enemy power follows the size of your last armies, and it prefers the troop that dies least against that enemy. Troops that come back after dying, such as the Execratus Poleaxe, come first. It is meant for players who kill the enemy army themselves. It reads your reserve from the game, so you don't need to open the army window. We only tested it with the Ezomytes, so tell us if a number looks wrong with the Karui or the Maraketh. Turn it off under *Atlas*, *Appearance*.
- **Prices for the league's crafting items**: the Irons, Hides, Golds, Bloodvials and the Sanguar items. For prices on the ground there is a new type to tick, *Forgemarks & Bloodmarks*, under *Prices*.
- **More campaign objectives are marked**, such as the cellar ladders in the Slums of Theopolis, the Survivor in the Grand Arena, Toxic Bloom in the Chimeral Wetlands, the boss and the Hidden Key in Utzaal, and the shipwreck in Kedge Bay.

### Changed

- NPCs without a portrait, such as town guards, show a silhouette instead of the game's X.

### Fixed

- The Jungle Ruins no longer show a Ravaged Camp, and the Apex of Filth no longer shows Golden Idols that are not there.

## 0.29.1 (2026-12-30)

### Fixed

- **Campaign objectives that did not show up.** Some rooms were not recognised, such as the *Forgotten Hollow* in Deshar and the *Imperilled Merchant* in Keth. They are now marked as soon as you enter the area.
- Asala shows her face on the Dreadnought, and so do 24 other places where a known NPC still had the X, such as Alva in the Machinarium.
- The exit from Deshar to the Ardura Caravan is marked again.

### Added

- The two gate mechanisms of The Halani Gates are marked.

### Changed

- The NPC that walks with you is drawn smaller than the map's mechanics. If you had picked a size for it, yours stays.

## 0.29.0 (2026-12-30)

### Added

- **NPC faces on the map.** An NPC with a portrait in the game's dialogue window now shows that face: Asala, Alva, Una, the Hooded One and dozens more. The rest, such as town guards, keep the game's X. To go back, pick another icon for the NPC rules under *Icons and rules*.
- **Campaign objectives in acts 1 to 6.** Bosses, secret rooms and caches added in the 1.0 are found by the shape of their room, so the mark is there before you get close. The reward shows next to the name when there is one, like *Faridun War Cache, Artificer's Orb*.
- **Hunt**, a button on each search of the *Market scout*, for items that sell in less than a minute. It repeats only that search every 15 seconds and stops after an hour. If it uses half of what the trade site allows, it slows down to the normal pace.
- **Area recorder** under *Diagnostics*, off by default. It saves on your PC what each area is made of, never other players, and it helps us find new objectives after a patch.

### Changed

- Campaign marks are small game icons that tell you what the place is (exit, boss, reward, gem, bench, vendor) with a dark label. They replace the pink diamond, unless you had changed it.
- The map icons match the game's patch of December 24: some were redrawn and 4 are new.

### Fixed

- The Atlas towers that reveal the map are marked again. Towers of the Breach league, which reveal nothing, no longer count as one.
- The boats that open islands on the Atlas are read from their new place in the 1.0. We have not met one since the fix, so tell us if yours does not show up.
- The price check reads the affinities on Pale Sovereign's Demand.

## 0.28.0 (2026-12-26)

### Changed

- The card beside the **Currency Exchange** is new. It tells you which currency sells your item for more, or buys it for less, counting only the whole coins your quantity really gets. The other currencies use the game's own average of the last hour. It needs the game in English.

### Fixed

- The Ritual guide no longer disappears after a defer that failed for lack of tribute.
- One reward that got much cheaper after being deferred no longer makes the guide think the hourglass is on.
- The Currency Exchange card no longer shows up with nonsense over other windows.

## 0.27.3 (2026-12-26)

### Fixed

- A map marked in another way by the game, such as a Corrupted Nexus, is read as open when you can run it. No more route around to a map right in front of you.
- With *Only to the nearest of each*, no route goes to a farther map while one of that kind is already open.

## 0.27.2 (2026-12-25)

### Changed

- Arrows to enemy castles only show during a **Castle hunt**, a switch on the *Home* page and under *Atlas*, *Appearance*. You can give it a key under *Hotkeys*. The circles stay.

### Fixed

- When the game closes or restarts, the radar notices and waits for it again. Before, it stayed attached to the old game, opening the program again did nothing, and it could crash.

## 0.27.1 (2026-12-25)

### Fixed

- The radar reads the area level again. It read zero, so a remnant listed every Thaumaturgic Flux level and told you to choose one that area cannot give.

## 0.27.0 (2026-12-25)

### Added

- **Enemy castles on the Atlas (still in testing).** The castles other factions hold are circled, even under the fog, and arrows lead to the three nearest. Each one shows who holds it and its strength, from GGG's public list. A wide circle marks the area, and it shrinks to the exact spot once the game loads the castle. If your own faction's castles get marked too, pick your faction under *Atlas*, *Appearance*, where you can also turn this off. Tell us if a circle or an arrow is in the wrong place.

### Fixed

- Arrows to maps far behind the view on the Atlas no longer point the opposite way.
- The price check now searches the skills that body armours grant without a level, such as *Grants Skill: Withering Presence*. They were left out, and the price came out too low.

## 0.26.1 (2026-12-24)

### Fixed

- Map presets made on the *Regex* page now show up in the F6 menu. Open that page once to bring yours.
- The expedition planner no longer takes a chat message for a map modifier.

## 0.26.0 (2026-12-24)

### Added

- **The radar updates itself.** When it opens, it looks for a newer version here on GitHub, checks the file against the SHA-256 GitHub publishes, installs it and opens again. *Not now* puts it off. If a version comes out while you play, the radar says so in the game and the panel gets an *Update now* button. The version it replaced stays in the same folder as `POE2Radar.Overlay.previous.exe`, and opening that one is the way back. Turn it off under *Diagnostics*, *Update when the radar opens*. This is the last version you need to download by hand.
- **Market scout.** Tell it the item, the stats and the most you would pay, and it repeats the search on the trade site while the game is open. When something shows up at your price, a small box on the left of the game shows it with a soft sound, and *View on site* opens that listing. While it only scans, the mouse goes through the box, and it nearly vanishes when the cursor gets close. With the game in the background, Windows shows a notice instead. It never buys, has no login and sends nothing to the game. It leaves most of the trade site's limit to your price checks, and waits while PoE2 Round Radar is scanning on the same computer. The new *Market scout* page has the list, takes an import code or a trade site link, and brings the searches of PoE2 Round Radar the first time.
- **Minimum quality** in a scout search. *Corrupted only* starts it at 20, because a corrupted item can no longer gain quality.
- **You choose whether to spend Liquid Verisium**, with one switch for maps and one for Grand Expeditions, both on: *Expedition*, *Planner*. Off, the planner never suggests a reroll there.

### Changed

- **F3 opens the control panel**, instead of F12, which is the Steam screenshot key.
- **Clearer expedition markings.** Every explosive is a numbered spot, only the next one is filled and shows its blast, and arrows lead to it. Off the screen, an arrow at the edge points to it. The lines to the remnants step aside while you place, and come back after the detonation. Remnants are now called by letters (A, B, C), on the panel and on the ground, so they are not mistaken for the explosives.
- **The temple entrance** (the waygate to the Vaal Ruins) shows up by that name, with an icon of its own, and no longer starts a route by itself. Pick it in the destination list to draw one.
- **Removed: prices on the stash and the inventory** (F3). The price of the item under the mouse and the price check are still there.

### Fixed

- **The expedition inside a map is planned with its own number of explosives** (5, or what your Atlas passives give: the radar keeps the last count it saw). It was planned with the 15 of a Grand Expedition, and the panel called it one.
- **The route of the expedition inside a map uses its real range and blast**, both smaller than in a Grand Expedition, so the spots are where the game lets you place them. The range grows on its own if your Atlas passives allow longer steps. The arrows go around what you can't walk through, such as a bridge.
- **The expedition route follows what changes before you place the first explosive**: the real count of explosives, new chests and remnants, prices and your settings. It used to stay as first drawn.
- **Taking your explosives back no longer hides the plan.** The radar took it for a detonation.
- **The breach you defend** is marked like a breach, with the word *Defend*, stays on the map after you walk away and turns gray once it is over. It used to show as a small plain point.

## 0.25.0 (2026-12-24)

### Added

- **Price check.** Point at an item, in any window or on the ground, and press **F2**: the radar reads it from memory (nothing is copied, no key goes to the game) and searches the trade site. Check or uncheck the mods to compare by. When mods are left out, it says the price is probably low. Resistances are compared by their totals, so the single resistance lines start unchecked. A belt always starts with its charm slots checked.
- **Regex menu.** **F6** lists your starred stash searches and one search per map preset. Pick one and paste it with Ctrl+F, Ctrl+V. The new *Regex* page creates and saves them. If PoE2 Round Radar is installed, its searches are brought over the first time.
- **Prices on your currency.** With the stash or the inventory open, press **F3**: each currency shows what one unit is worth, and a strip under the window adds up the open tab and names what is worth most. F3 again, or closing the window, hides it. Labels start at 1 chaos and the outline at 10, both under *Prices*, *Stash and inventory*.
- **Ground prices only on hover**, off by default: *Prices*, *Only with the mouse on the item*.
- **Mechanics from farther away.** Breaches, Abyss pits, supply chests, strongboxes, shrines and rare chests show up on the map, faded, before the game marks them, and stay there after you walk away. Turn it off under *Map*, *Mechanics from farther away*.
- **Finished mechanics turn gray**: Breach, Abyss, Ritual and the supply chest. The last ritual, where you buy the Favours, turns red instead. Strongboxes, shrines and chests disappear once used.
- Every ritual, breach, Abyss pit and supply chest still to do is in the destination list, so you can draw a route to it.

### Changed

- **The route to the nearest landmark moved from F6 to F5.**
- **A currency is never priced in itself.** A Divine Orb shows its value in chaos (or in exalted, with *Exalted and Divine*), a Chaos Orb in divine and an Exalted Orb in chaos. Applies to every price: tooltip, ground, Ritual, Runeforge, Expedition and hideout rewards.
- **Atlas marks say which map it is.** With the whole *Citadel* category marked, every one read "Citadel". Now it reads The Iron Citadel, The Copper Citadel or The Stone Citadel. Same for towers, unique maps and the other categories.
- **The menu in the game is now only its icon**, so it stops covering the stash tabs. Rest the cursor on it to open the bar with the corner buttons, click to drop the list, and it opens and closes smoothly.

### Fixed

- **The Jade Isles are no longer marked as a Citadel**, nor are the two Enigma Chambers of the quest: the game's internal names for them contain "Citadel". The category is now only Iron, Copper and Stone. To keep the Jade Isles marked, mark them by name under *Atlas*.
- Abyss pits have their own rule. They were drawn small, as a plain point of interest.
- The Breach rule works again. The game calls the breach by another name, so it was drawn small, as a plain point of interest, and ignored the rule's icon and size.

## 0.24.0 (2026-12-23)

### Added

- **Choose which player hideouts to mark, by reward.** *Atlas*, *Hideouts* has a table with the currencies and the best uniques, what each one is worth now and the smallest amount you care about. Add any of the 1,249 rewards the game can offer, or turn off everything that is not in the table.
- **Highlighted hideouts.** A star in that table draws the hideout in gold, larger, with an arrow and a route to it. Mirror of Kalandra, Mageblood, Headhunter and Hinekora's Lock start highlighted.

### Changed

- **New name: PoE2 Round Radar Plus.** The repository, the exe, your settings and your hotkeys stay where they are, so updating is still just replacing the exe.
- **New look**, in the panel and over the game: darker, with a single light blue, a new title font and a new icon. The mark in the panel lights up while the radar is reading the game.
- Tabs and pages of the panel change smoothly. With reduced motion turned on in Windows, they only fade.
- The seventh route color and the Expedition rumour lines on the Atlas changed, so they are easy to tell from the new blue.
- The whole interface is in English now: the control panel, the temple and ritual guides, the Expedition planner, the tray menu and the notices in the game.
- Numbers use the English format (0.39 and 1,000), whatever the region of your Windows.

### Fixed

- **Works with the December 23 game patch.** Atlas routes and the owner and reward of player hideouts had stopped working.

## 0.23.0 (2026-12-23)

### Added

- **Control panel in its own window.** It opens with the radar, waits for the game and has a search for every setting. F12 or the tray icon brings it back. The old dashboard is still at `http://localhost:7777/classic`.
- **Ritual guide.** With the Favours window open, it suggests what to click next: take an item, defer it, reroll or give the tribute to the king. It reads the exact cost of each item from the game. Turn it off under *Preços*, *Guia do Ritual*.
- **Temple guide.** With the Temple Console open, it points at the next card or Medallion and the cell it goes on, and explains why. Pick a goal under *Templo*: Currency Farm, Atziri Farm or Leveling.
- **The game's own map icons.** The radar now draws the 848 icons that Path of Exile 2 uses. Each rule can keep its icon, pick another one or go back to a drawn shape.
- **Prices in chaos.** Choose Exalted and Divine, Chaos and Divine, or a single currency. F11 switches between them in the game.

### Changed

- Everything drawn over the game has a new look, with curved routes, and it scales with the height of the game window.
- The panel and most of the text over the game are now in Portuguese. Game terms stay in English.
- *Nearest only* in the Atlas draws one route for each map you track. Before, it drew a single route for all of them.
- In the Ritual window, pointing at an item hides the prices of the others, so they no longer cover the game's tooltip.
- The Vaal Ruins with the Temple Console no longer start a route to the waygate on their own. F6 still does it.
- The radar has no console window any more. Run it with `--console` to see the live log.

### Removed

- **Auto-flask.** Pressing keys in the game was too risky. The radar no longer sends any key or click to Path of Exile 2, and F8 does nothing now.

### Fixed

- Ritual prices count the whole stack. Before, a stack of 5 showed the price of 1.
- Websites open in your browser can no longer change the radar's settings.

## 0.22.0 and earlier

These versions have no written notes. The commits of each one are linked on the [Releases](https://github.com/Polatto/POE2Radar/releases) page, and the *About this fork* section of the [README](README.md) lists the main features.
