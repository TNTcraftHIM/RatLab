# Rat Lab v1.0.1 · Installation and first game

Steam edition of Rat Game · Windows x64 · Game Build 27255890 · Plugins 1.0.1

[简体中文](install.md) · [1.0.0 installation guide](https://github.com/TNTcraftHIM/RatLab/blob/e7c0a61bd9f5bc4e5dd191436af87b402adbb9d9/docs/install.en.md) · [Download 1.0.0](https://github.com/TNTcraftHIM/RatLab/releases/tag/v1.0.0)

**Everyone in the lobby needs all five Rat Lab plugins from the same build.** Press **F8 → Players** and select each name. All five versions should read **1.0.1**. This screen only shows reported versions, so it can’t distinguish different builds with the same version number.

## Upgrade from an earlier version

Everyone should update together. Don’t mix 1.0.0 and 1.0.1. Close the game. Back up your Rat Lab plugins and `BepInEx/config/ratlab.*.cfg` files outside the game folder. **When upgrading from 1.0.0, leave the original configuration files in place to keep valid settings.** Keep your loader and other mods.

- **Mod manager** — Update in the same profile. Don’t add a manual copy.
- **Manual install** — Check `BepInEx/plugins/` and its subfolders. Move all five old DLLs and any duplicates outside the game folder. If you find `RatLab.MapLoader.dll`, `RatLab.dll` or `RatLab.Multiplayer.dll` from early test builds, move those out too. Then choose [one package below](#install-once-on-each-pc) and install all five DLLs together.

Start the game, check your settings and compare versions in the lobby.

## Install once on each PC

Close the game. In Steam, browse the local files for Rat Game and find `Rat Game.exe`.

**All three Rat Lab plugin packages require a separate loader.** For a manual install, get [BepInEx 5.4.23.5 for Windows x64](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5) first. Extract `BepInEx_win_x64_5.4.23.5.zip` beside `Rat Game.exe` and check that `winhttp.dll` sits beside the executable. Skip this step if you already have that version of BepInEx.

| Plugin package (choose one) | Manual installation |
| --- | --- |
| [GitHub](https://github.com/TNTcraftHIM/RatLab/releases/tag/v1.0.1) (`RatLab-v1.0.1.zip`) | Extract the ZIP beside `Rat Game.exe` and merge the `BepInEx/` folders. The ZIP contains only five DLLs under `BepInEx/plugins/` and `LICENSE` at the root. |
| [Nexus Mods](https://www.nexusmods.com/ratgame/mods/10?tab=files) | Merge the ZIP’s `BepInEx/` folder into the folder containing `Rat Game.exe`. |
| [Thunderstore](https://thunderstore.io/c/rat-game/p/TNTcraftHIM/RatLab/) | Copy the five DLLs from the ZIP’s `plugins/` folder into the game’s `BepInEx/plugins/`. |

**Using a mod manager?** Refresh the game list while online, select **Rat Game**, then search for **RatLab**. If this is your first install and you can’t find the game, use the manual steps above. If you already installed through a manager, update in the same profile to avoid duplicates.

The Thunderstore manifest lists `BepInEx-BepInExPack-5.4.2305` as a dependency. We haven’t verified a full installation through a manager.

After a manual install, check that each of the five DLLs appears exactly once across `BepInEx/plugins/` and its subfolders.

| Function | Files |
| --- | --- |
| Lobby and settings | `RatLab.API.dll`, `RatLab.Config.dll` |
| Room options, rescue, roles and tasks | `RatLab.QoL.dll`, `RatLab.Advanced.dll` |
| Maps | `RatLab.Rooms.dll` |

The guides are available separately. This build supports only built-in maps. Read the [role guide](guide/roles.md) and [map guide](guide/maps.md) on GitHub.

## Start a round with friends

1. If you installed manually, start the game through Steam. If you used a mod manager, check that RatLab and BepInExPack are enabled in the same profile, then launch from the manager. One player hosts a **Versus** lobby in the restaurant with the regular theme and one human chef. Invite everyone.
2. Wait in the lobby until everyone has joined. Rat Lab compares versions by itself, so nobody has to confirm anything. If the API or Advanced version check fails, this round uses the original roles and tasks. The host sees which player to check and why. To check early, open **F8 → Players**.
3. **Versus roles** and **Task variants** are on by default, so you can start right away. To change them, the host presses **F8** and uses the switches on the **Match** tab.
4. Open **F8 → Maps**. Set **Restaurant layout** to **Original layout** and **Dining divider** to **No divider**. Press **F8** to close the menu and start the game.
5. Rats can hold **Tab** to check revealed tasks and room names. If you get the phone task, dial all ten digits from the note beside the phone, including any leading zero.
6. Nobody can join a modded round after it starts, and a player who disconnects cannot return to it. Wait for the host to return to the lobby.

**Round summary.** With Advanced installed, each completed Versus round adds one `[RatLab.Round]` line to the host’s local `BepInEx/LogOutput.log` by default. It records the winning side, duration and totals for completed tasks, grabs and rescues. The summary includes no player names or connection IDs.

### Choose your next round

- **Pick abilities.** Press **F8** and open the **Rats** or **Chef** tab. The switches in the list on the left decide which [rat roles](#rat-roles) and [chef styles](#chef-styles) can be drawn. Select a name to change its settings on the right. All 11 rat roles and 8 chef styles start enabled.
- **Play only one part.** Turn **Task variants** off to keep the original task list, or **Versus roles** off to keep the original characters. In either case, you can turn off [Chef sabotage](#chef-sabotage) separately.
- **Try Three Bowls with two players.** Keep **Versus roles** on. Leave only **Tarot Reader** on under **Rats** and only **Gambler** under **Chef**. The chef holds **Left Shift** empty-handed to preview the range, then releases it to place the ring. The rat can run out while it’s lit. To try the bowl game, stay inside until the ring fades, then release the movement keys or center the stick. The chef has 6 seconds by default to lift a bowl with **E**. If you find the rat, release **E**. Once the bowl drops, aim at the rat and press **E** again within 2 seconds.
- **Try another route.** Under **F8 → Maps**, set **Restaurant layout** to **Random overhaul** or **Pick a map**.

Select **Don't show again** on the opening tutorial to skip it next time. Clear **Options → Skip intro** to bring it back. Your role and controls still appear each round in Versus roles.

## Lobby controls and language

Set your own hosting defaults from **Mod settings** on the title screen. While waiting in a lobby, press **F8** or approach the **Mod settings** wall note in first person, aim at the text and press **Use** (E by default).

- **Hosts** edit rules for the next round. Changes save automatically. To change hosts, leave the room and have a friend create a new lobby.
- **Guests** see **Host rules (read-only)**. Browsing does not change their own settings. Press **F8** again or click **×** to close the board. It works with a mouse, keyboard or controller. The keys are listed just below the board.
- **Six tabs** hold everything: Match, Rats, Chef, Tasks, Maps and Players. The board reopens on the tab you last used.
- **Changed settings** get a pin on the tab and on the row. **Changes** on the **Match** tab lists what differs and what the default is.
- **Language** follows your game setting. Either Chinese setting uses Simplified Chinese for the mod. Other settings use English. With matching plugins, guests can read F8 page titles, notes, options and selected map names in their own language. For example, a Chinese host sees **全员职业** and an English guest sees **Roles for all**. Changing your language refreshes the text without waiting for the host to resend anything. The host still controls the values, switches and selections.
- **Chinese text** uses a cache to fill in missing characters. If a box still appears, note the menu and surrounding text.
- **If you see the host’s language**, check the plugin versions. A missing or mismatched plugin keeps the host's wording for that plugin. A missing translation keeps the original wording for that row. Player names, plugin IDs and file paths stay unchanged. Players without the mod have no F8 panel.
- **Players** lists everyone in the lobby. Select a name to see the version of each plugin and how it compares with the host’s list. The bottom of every tab shows how many players have reported and the first difference. **Reports match** covers only the entries sent. **Not reported** means one entry is missing. **Not detected** means the report is missing. Long lists prioritize the five bundled plugins and show the local player how many entries were omitted.
- **Missing settings?** When the host’s settings exceed the display limit, the bundled plugins’ pages take priority. Ask the host about any missing rules.

The lobby uses the network channel `ratlab.lobby.4`. If you keep seeing a waiting message, check that the host and guests use the same build of API and Config.

### Player limit and rescue

Both are on the **Match** tab. **Player limit** includes the host. It starts at 16 and can be set from 2 to 32. The upper end is experimental. Map modes have their own limits. You cannot shrink a room below its current connected or Steam lobby membership.

The two rescue switches are under **Cage** and start on. In Versus, **Faster rescue** cuts cage opening time by 25%, with a 1-second minimum, when at least half the living rats and at least two are caged. **Sudoku rescue** opens an occupied cage for 5 seconds on the first solve each round. Solving it while the cage is empty uses that chance.

**Large room doors in 1.0.1.** When the chef pushes a door fully open, walks into the doorway or stands on the threshold, a dead rat’s ghost can’t shut that door on them. Once the door is fully open, the ghost can close it if the chef stops short of the threshold, backs away or walks clear. The usual prompt stays on screen. There’s no fixed cooldown. Living rats, a Medium in spirit form, cabinet doors and cage doors are unaffected.

## Roles and tasks

The following settings apply in the original restaurant, including single-room expansions, dining dividers and the six overhauls.

| Versus roles | Task variants | Result |
| --- | --- | --- |
| Off | Off | Standard abilities and tasks. Room, rescue and map settings still apply separately. |
| On | Off | Rat roles, chef styles, utilities, **Traps & injuries**, **Cage timing check**, **Poisoned bait alert** and **Quick poisoning** follow the host’s settings. The regular task list and locations stay unchanged. |
| Off | On | Task variants only, with no role abilities, injuries, trap upgrades, quick poisoning or cage timing checks. |
| On | On | Both sets of rules apply. This is the default. |

In every case the team shares three revive circle uses. **Shuffle revive circle** only moves the circle.

**Everyone needs the same version.** With either switch on, the host’s PC checks API and Advanced for every player at the start. If a report or either plugin is missing, or a version differs, the round still starts, but without roles, task variants, extra rooms, overhauls or dividers. Only the host sees **Original roles and tasks this round**, followed by the first player who failed the check and the reason. The player limit and both rescue switches still apply.

Role and task settings are stored in `BepInEx/config/ratlab.advanced.cfg`. The two switches are saved independently. The host can turn either one off under **F8 → Match**.

Roles and tasks use the network channel `ratlab.advanced.1.0.1`. Everyone needs the same build. Check **F8 → Players** for the plugin version, **1.0.1**.

**There are three ways to reset.** **Reset** beside a role restores that role only. **Reset this tab** at the bottom restores every switch and number on the tab. **Reset everything**, under **Changes** on the **Match** tab, covers all tabs. The last two ask you to press again. You can still edit settings while their main switch is off.

### Chef sabotage

The host can change **Chef sabotage** under **F8 → Chef → Chef utilities**. It starts on and works with **Versus roles**, **Task variants** or both. The chef can sabotage a revealed task and set back its progress before it reaches its goal. Tasks on pause keep their progress.

- **Kitchen bell, paper towel dispenser or computer.** When the task is active, revealed, has progress and can still be reduced, aim at the target with empty hands. When **Sabotage** appears, hold **Use** (default **E**) for **1 second**. A short click sounds at the station when sabotage takes effect. Releasing the button or looking away before the **Sabotaging** bar fills cancels the action. Release and hold again to repeat. On the computer, this also clears the answer being typed.
- **Faucets and beer taps.** Shutting one off automatically sabotages some progress. The kitchen and toilet sinks count separately. All three beer taps share progress and count as one task.

On each task, you set back half the **current progress** the first time, a quarter the second time, an eighth the third time and so on. For bell rings, towels and questions, the game rounds the amount removed down to a whole number. If that comes to zero, the attempt doesn’t count. For example, using **Sabotage** twice in a row takes 10 towels down to 5, then 4.

## Task variants

Turn on **Task variants** under **F8 → Match**. The details are under **F8 → Tasks**. **More tasks**, **Shuffle task sites**, **Shuffle revive circle**, **Random phone number** and **Task lock** all start on. To change only the task pool, keep **More tasks** on and turn the other four options off.

### Random phone number

The host turns on **Random phone number** under **F8 → Tasks**. **Task variants** must be on too. This switch works independently of **Versus roles**, **Shuffle task sites** and **More tasks**. The phone and its note use the same number, drawn again each round. Dial the digits on the note beside the phone, including any leading zero. **Shuffle task sites** still controls where the phone sits.

### Locations and clues

Press **Tab** to find the rooms for revealed tasks. **Shuffle task sites** moves the bell, phone and ring box as a set. The computer stays in the office. The switches below it cover the alarm and cable box, equipment, and the safe and code notes. The pill and tape move with the equipment draw. Fixing the equipment also fixes the safe and notes. An eligible object can still stay in place. With all sites enabled there are 384 base combinations. Under **Different Every Night**, layouts that turn the long table or the kitchen island (**Open Kitchen** and **Closing Time**) use 256 of these. The revive circle uses a separate draw.

Look for the alarm at the entrance or by the west bookcase in the dining room. The cable box can be in storage, at the bar or in the dining room. The wine bottle can be at the bar, on the kitchen island or between the two chairs at the east end of the long dining table. When the long table turns, check only the bar and the kitchen for the bottle. The controls stay the same.

### How to read a starting location

Press **Tab** after a task appears. Its location tells you where to use the item. A second line such as **Code notes start in Main office** tells you where the item began. The sleeping pill, tape and code notes may have moved since then.

- **Staff office** or **Rotated office** — Both rooms have desks. The expansion is labeled **Staff office** on the map. Look for the computer in the **Main office**. If the code notes start there, check the left sofa cushion and the floor beside the low cabinet, then take the code to the safe at the task location.
- **Stockroom**, **Rotated stockroom**, **Sorting room** or **Service pantry** — **Main storage** labels the original room. The added room has its own name. Both stockroom variants use **Stockroom**.

**Where is the second microwave?** The kitchen microwave stays put. Only expansions 1 (Stockroom), 3 (Sorting room), 4 (Rotated stockroom) and 6 (Service pantry) can receive the second microwave. The host must enable **Task variants** and **Shuffle task sites**, then select **Shuffle task sites** to allow equipment to move. Look for the second microwave in either **Main storage** or on a crate in the added room. There is only one between them. If the equipment is incomplete, the microwave stays in its original spot.

### Original tasks

Solve addition problems on the computer, bite wires in the color order on the note and read the safe code from the notes. Hold **Use** (default **E**) to push the bottle.

Pushing the bottle in multiplayer has no timing check. To practice timing at the bottle, choose **Tasks → Task locations** in the separate solo build.

**Gas leak.** The spray effect uses fewer resources. Its impact on frame rate has not been measured.

The base game’s goal difficulty controls the number of computer questions and the time to push the bottle. Switch from recommended to custom rules to choose the difficulty yourself.

### Task lock and extra tasks

- **Task lock** starts on. When enabled, finishing a main task pauses the others, scaled automatically from a 30-second base at 7 starting rats.
  - For each rat above or below seven at the start, the game adds or subtracts 1/60 of 30 seconds (0.5 s). It rounds to the nearest second (half seconds round up) and limits the pause to 1–60 seconds. For 1, 7 and 15 rats, the pauses are 27, 30 and 34 seconds respectively.
  - A notice appears when the pause begins. Look in the upper left, below the short to-do list. The countdown stays in that corner when the list is hidden. A paused task you aim at also shows the time in its interaction prompt. The final task counts immediately. Rescues, skills and revives still work.
- **More tasks** (on) — All seven tasks below are selected by default (**7/7**). Switch each one on or off independently. Selected tasks join the regular draw. Turn all seven off to keep the original goals. Extra tasks replace non-protected slots (the tape, sleeping pill and safe always keep their places), so the total stays the same. You may draw none or several. Check the task book and the regular to-do list. Each costs one star on completion and follows Task lock. When a microwave or toilet alert sounds, both sides briefly see where the action took place.
  - **Run both microwaves at once.** Check both rooms with **Tab**. Close the doors and start the microwaves so their running times overlap. Once one is on, the short task list names the remaining room. If both were running when the task appeared, restart one.
  - **Drop four paper balls into each toilet.** Deliver eight in total, in any order. Check the separate counts for the male and female toilets. The host supplies missing paper balls at the start. Once the task is revealed, the host replaces any shortfall between the number still needed and the number in play. Carried paper counts as available. You can still deliver it while the host waits for a clear spot to place additional paper balls.
    The toilet task is skipped if the original tasks already include clogging a toilet or overflowing the toilet sink, or if there is too little paper at the start and the host cannot supply more.
  - **Steal the ring and reserved sign.** Bring both items back to the rat nest. One rat can make two trips in either order. Leave the first item in the nest while fetching the second. Both items must be there at the same time to complete the task for **one star total**.
    As a guest, you might click another item while waiting for the host to confirm the pickup. Once the host confirms you’re carrying the sign, late requests to pick up or drop other items can’t make you lose it. Put the sign down before picking up anything else.
  - **Pull paper from the dispenser.** Hold **Tab** to find the dispenser. It’s usually at the toilet entrance. Some layouts move it to the Back hall or South Alley. Jump onto the bin lid and pull **20 sheets**. Each rat can pull once every 0.5 seconds, and several rats can share the work. Once the task is revealed, each pull counts and shows the chef the dispenser’s location. The rat with the last pull gets the credit.
    - With **More tasks** on and this task selected, you can get paper balls even when the task wasn’t drawn. Use them to clog toilets or burn them. The dispenser pauses during Task lock. Up to **4 paper balls** from the dispenser can be in play at once. Existing paper balls and automatic task supplies don’t count toward that limit. Use one up to make room for another. At the limit, pulls still count toward the revealed task.
  - **Relight the candles.** With empty hands, blow out **3, 4 or 5 candles** on any dining tables on Easy, Medium or Hard. When the task list tells you to relight them, carry a lighter and light those candles again. Relighting all of them costs the restaurant one star. If the original candle task is on the list, even as the reserve, the game skips **Relight the candles**.
  - **Cut flour sacks.** Carry a knife, aim at a sack and press **Use** (default **E**). Each sack counts once. In 1.0.0, with four sacks available, cut **3 on Easy** or **4 on Medium or Hard**. Flour turns rats within **1.5 metres** white for **15 seconds**. Water washes it off sooner.
    - **1.0.1** With the game's recommended settings, **1–3 players** need 2 sacks, **4–5** need 3 and **6 or more** need 4. Count everyone, including the chef. Choosing Easy, Medium or Hard manually sets the target to 2, 3 or 4, capped at the available sacks. The short task list shows your progress. Hold **Tab** to see which rooms still have sacks.
  - **Burn paper balls.** Use the same paper balls as for clogging toilets. Burn **4, 5 or 6** on Easy, Medium or Hard. Carry a paper ball, aim at a lit table candle and press **E**. Or put the paper ball directly on a dining table, aim a lighter at it and press **E**. Each use consumes one paper ball. This task and **Relight the candles** never appear in the same round.

**Where to find tools.** Knives start on the bar cutting board and under the storage room shelves. Look under the kitchen prep table for a lighter. The tunnel below the north window also has a lighter and paper balls. In 1.0.0, the task book shows where tools start and won’t track them after someone moves them. In 1.0.1, the task book omits knife locations from the flour task.

Cutting a sack or burning a paper ball alerts the chef to the spot. The same task at the same spot triggers at most one alert every 3 seconds.

## Maps

In the lobby, the host sets **Restaurant layout** and **Dining divider** under **F8 → Maps**. Guests follow the host. The map channel is `ratlab.rooms.7.1.0.1`.

### Restaurant

Use the regular or holiday theme and 2–16 players, including one human chef, for expansions, dividers and overhauls. To keep the original map, set **Restaurant layout** to **Original layout** and **Dining divider** to **No divider**.

**Add a room.** Set **Restaurant layout** to **Add a room**, then choose **Random** or a specific room under **Extra room**. Both sides get a shortcut between the office and storage.

- **Stockroom** and **Staff office** route you past shelves or desks.
- **Sorting room** lets rats slip under two rows of shelves. The chef can go around either side or cut between the shelves.
- **Rotated stockroom** and **Rotated office** turn the interior around while keeping the entrances in place.
- **Service pantry** — Select this one manually. Rats can slip through the wall and under the kitchen shelves. The chef can flank them from the office or storage.

**Random** still draws from the first five rooms.

**Dining divider** is available with **Original layout** and **Add a room**. Pick **Kitchen side**, **Window side** or **Random** to add a divider between the rows of tables. Rats can slip through the opening. The chef can go around either end. **Random** changes which side has the opening.

Adding a room or divider leaves the bell in place. **Task variants → Shuffle task sites** controls whether it moves. If **Versus roles** or **Task variants** is on and the version check fails, the map stays original too.

<a id="fifteen-restaurant-overhauls"></a>

### Six restaurant overhauls

Under **F8 → Maps → Restaurant layout**, choose **Random overhaul** or **Pick a map**. The six maps offer 15 layouts in total.

- **Random overhaul** (11) picks from the six maps below with equal odds, excluding the last overhaul played. **Different Every Night** gets a second draw for its layout.
- **Pick a map** starts on **Gravity Hall** the first time you select it. The table follows menu order and uses the room numbers from the configuration file.

We tested layouts **18, 20, 21, 22 and 23** with two copies of the game on one PC across two development builds. In the seven-round test of 18, 21 and 23, both players returned to the lobby. The guest’s game [crashed on exit](#troubleshooting-and-rollback). We haven’t tested these layouts over Steam on separate PCs.

| Room | Menu option | What changes |
| --- | --- | --- |
| 17 | **Gravity Hall** | Tables and chairs hang upside down above the dining hall. Run up the east ramp and hop across five floating platforms all the way to the north window. As chef, circle the overturned tables to intercept the rat. |
| 7 | **Different Every Night** | Draws one of 10 layouts without back-to-back repeats. The options are five table shuffles, an office and storage swap, Three-Door Packing Room, Ring Corridor, Open Kitchen and Closing Time. |
| 18 | **Blood Moon** | The usual restaurant, until thunder strikes. Then the lights go out, a red moon shines in and candles float overhead. |
| 20 | **Mirror Hall** | A second dining room hangs upside down overhead. Look up to see reflections and spot anyone behind the bar. Follow the crossing aisles on the floor to intercept rats. |
| 21 | **Sinking Bistro** | The north end is deep and the south stays dry. Each completed task raises the water. Rats walk along the bottom. When the camera dips below the waves, the view takes on a blue-green tint and gently ripples. The chef splashes when wading. In 1.0.1, water reaches the tunnels under the east and north windows, the west hall and the kitchen as the shoreline moves. Look up through both holes in the oil bottle room to see ripples. |
| 23 | **Unfinished Diner** | A crack splits the dining hall in two, leaving half blank white. Rats can slip through the sides and undersides of white furniture and still stand on top, while the chef walks around. The halves swap at irregular intervals, heralded by the sound of shifting furniture. |

All six maps keep the usual task draw and the host’s goal count. **Dining divider** is hidden and inactive until you return to **Original layout** or **Add a room**. Its previous setting is saved.

**Different Every Night.** Old settings for rooms 8–10, 12–16 and 22 now select room 7. In Open Kitchen, rats can slip under the prep island. The bell sits behind the screen on its west side. With **Shuffle task sites** on, press **Tab** to find it. In Closing Time, climb the loading ramp onto the long table. Both layouts have two kitchen arches and a south alley to the toilet.

**Finding the bell in the three-door packing room.** Drawing the three-door packing room under **Different Every Night** leaves the kitchen bell in place by itself. With **Task variants → Shuffle task sites** on, only a bell drawn for the office moves to the lower shelf on the north side of the packing room. The phone and ring box stay at their drawn locations. Once the task appears, hold **Tab** to check the location.

To restore the original map, return to the lobby. Set **Restaurant layout** to **Original layout** and **Dining divider** to **No divider**.

If the player count or theme is unsupported or map confirmation is incomplete at launch, the host sees **This map couldn't be used. Playing the original restaurant.** The host’s roles and tasks still depend on the version check. If the map fails to load after confirmation, the group returns to the lobby.

Rounds with an expansion, an overhaul or a divider do not unlock achievements or hats.

**No late joins.** While roles, task variants or any map feature is active, nobody can join and a disconnected player cannot return. Wait for the host to return to the lobby.

## Versus roles

Press **F8** and open the **Rats** or **Chef** tab. The switch beside a name includes it in the draw. Select the name to read about it and edit its values on the right. **All on** and **All off** change the switches and leave the numbers alone.

The shared rules are here:

- **Match → Versus roles** has **Roles for all** and the lobby role preview.
- **Match → Cage** has the timing check, cage hunger, faster rescue and Sudoku rescue.
- **Match → Injuries & poison** has traps, poison-coated traps, the bait alert and quick poisoning.
- **Chef → Chef utilities** has **Carry speed boost**, **Move empty cage** and [Chef sabotage](#chef-sabotage). All three start on.

**Base cooldown**, also under **Chef utilities**, sets the time for up to 7 starting rats (default 30 seconds, range 5–120) and shortens automatically with more rats.

An 11-second tip at the top of the screen shows your role, controls and what to do. Keep playing without confirming it. The tip updates if you switch between keyboard and controller and hides while you view the task list. Chefs see it after choosing a style. Recruited Moles get a new tip when they switch sides.

**Roles for all** under **Match → Versus roles** starts on for new installs (existing configs that saved it off keep their setting), giving every rat a role. The game draws only from enabled, eligible roles without repeats until it has assigned every available role. Only Scout, Trickster and Glider may repeat. A lone rat cannot be a Puppeteer or Magician. Extra rats remain ordinary if no enabled role can repeat. To play all 11 rat roles at once, bring at least 11 rats and one chef and keep all rat roles enabled.

Turning **Roles for all** off switches to automatic scaling: 40% of starting rats (rounded, at least one) receive a special role — for example, 3 skilled rats at 7 rats (one Vanguard, one Ranger and one Support with the 11 default roles), 4 at 10 rats and 6 at 15 rats — and the rest stay ordinary. The lobby shows a preview for the current group. Final assignments happen at the start.

To undo your changes to one role, select it and press **Reset**. To undo a whole tab, press **Reset this tab** at the bottom, then press it again. Both apply next round.

When you reset **Tarot Reader**, the **Rats** tab or all settings, cards fixed above or below their default chances return to automatic. Cards fixed at their defaults stay fixed. This applies only if the total is valid.

Under **Rats → Brawler → Presses to escape**, choose an even number from 2 to 30. The default is 8 valid presses, or 4 tugs.

Under **Rats → Trickster**, **Decoy duration** and **Sprint boost** each default to 3 seconds. Under **Chef → Hunter**, **Hunt duration** defaults to 20 seconds, **Trail speed** to 25% and **Drain per rat** to 15%.

### Selected skill settings and defaults

The host can adjust these defaults for the next round.

| Role or style | Defaults |
| --- | --- |
| Tarot Reader | Card draw cooldown is 30s (range 10–120). |
| Gambler | Rat selection range is 6 m (range 2–12). Guess time limit defaults to 6s (range 2–10), followed by 2s to catch the rat if you lift the right bowl. The cooldown starts on entry and defaults to 30s (range 15–120). |
| Wisp | Visibility at rest is 10%. |
| Shaman | Lightning cooldown is 90s (range 10–180). After dropping something, the chef is stunned for 1s (range 0–2). |
| Phantom | Fading out and reappearing take 1.5s each. Fading out causes no slowdown. Full invisibility grants a 30% boost. Reappearing slows you by up to 65%, followed by a 1s burst that peaks at +50%. Cooldown is 8s. |
| Gunslinger | A duel lasts 10s with 4 shots. A hit earns 2 regular bullets and halves the remaining duel cooldown. On defeat the chef drops the gun and is stunned for 1.5s. Gun recall has a separate 90s cooldown. |
| Exiler | The ring is 2 rat widths across and stays for 0.5s. The challenge lasts up to 30s. Each mistake costs 20% Fullness. |
| Shepherd | **Teleport window after ping (s)** defaults to 3 (range 1–10). **Speed to ping, empty-handed (%)** defaults to 25%. Version 1.0.1 adds **Ping cooldown at 7 rats (s)** under **Chef → Shepherd**. |
| Echo | Warn for 0.5s and listen for up to 2.5s. Strike again from the first footstep until 6s after listening was due to end. The second strike warns for 0.4s, roots for 1.2s and adds 5s to cooldown. |
| Hunter | Readings repeat at 3s intervals. Each marker lasts 1.5s. |
| Warden | The robot chef patrols at 1.6 m/s and chases at 2.8 m/s. |

The skill bar shows your rat role or chef style on the left and your current action or status on the right. When **Move empty cage** is enabled, chefs also see a **Move cage** bar directly above the style bar showing the Interact keycap and whether it is ready (**Hold on empty cage**), needs empty hands or is cooling down. Use the task book and the regular to-do list for task progress. The lower-left area shows ongoing effects. A short warning appears when a Hunt first increases your own costs. While held or sprinting without spending stamina, you see only the extra Fullness drain.

## Rat roles

Most skills use **Taunt** (F or D-pad Right). A controller uses other buttons, so follow the prompts on your screen. Times below are defaults.

- **Trickster** — On the ground with empty hands, tap **Taunt** to create decoys for 3 seconds. They copy your stops, sprints and jumps. Strafe and double back to weave through them. In 1.0.0, you get up to six decoys. Three turn with you and three turn the other way.
  - **1.0.1** You get up to five decoys. On open ground, all six rats form an evenly spaced ring. Neighbors turn in opposite directions. Turn left and the decoys on either side of you turn right. That makes three rats turning each way, including you.
  - A wall or ledge can block individual decoys. Decoys stay upright in first-person view. If you are stunned, all of them disappear. The chef can grab only the real rat. You keep your own view and cannot swap places with a decoy.
  - **Under a bowl.** Use **E** to hide under an empty upside-down bowl. Once grounded, tap **F** to send out matching bowls in the same formation as the decoy rats. The real bowl stays over you. The copies follow your movement, have no collision and cannot be picked up or entered. A blocked copy disappears on its own. Leaving or switching bowls, having the chef lift yours, being stunned or being caged ends the group. Both types of decoy share the 30-second cooldown and 3-second sprint boost.
  - Once the skill starts, you gain 35% more sprint acceleration for 3 seconds while empty-handed and with stamina left. Sprinting still costs stamina. If you run out, release **Sprint** and press it again once you recover some stamina. Cooldown is 30 seconds.
- **Brawler** — While free, tap **Taunt** for 4 seconds of sprinting without spending stamina. During a single grab, 8 valid presses by default let you break free. Burst and escape each have their own 45-second cooldown, so using one never costs you the other. After escaping, you have 0.5 seconds of protection. The chef is stunned for 1 second and cannot grab for 1.25 seconds. The chef is immune to another Brawler escape for 10 seconds.
- **Puppeteer** — With empty hands and no timed action in progress, press **F** to disguise yourself. By default, you need more than 5% Fullness. A successful disguise costs 5 percentage points, drains an extra point per second and starts a shared 20-second cooldown. Press **F** again to remove it.
  - **Wear an item.** Aim at an unclaimed item within pickup range that both rats and chefs can hold, such as cheese, a tomato, a poison bottle or a bullet. Wait for **Wear item**. A valid item takes priority over nearby rats. If someone takes the item before the host confirms your choice, no Fullness is spent, no cooldown starts and nearby rats are unaffected. The ring, reserved sign and paper balls cannot be worn.
  - The camera switches to third person. You can move but cannot eat, throw, pick up items, unlock the cage or enter a bowl. Press **F** to drop the item at your feet. If the chef grabs you with empty hands, they take that exact item and you get away.
  - **Use a rat or corpse.** In 1.0.0, aim away from items to select the nearest eligible body within 0.75 m with a clear path. In **1.0.1**, get close and aim directly at the body. Press **F** when you see **Disguise**. Range depends on body size, normally 0.25 m from center to center. If the target becomes unavailable, the disguise is canceled without switching targets. A living stand-in drops its item. An eligible Mole or stunned teammate can serve as a stand-in. Carrying a stunned rat leaves injuries and the stun timer unchanged. Start once both of you are out of pipes and bowls. You can still interact, eat, enter pipes and hide under a bowl. With no eligible target, the original **Taunt** prompt stays at the lower right.
  - **Escape boost.** Gain **35% horizontal acceleration for 2 seconds** when the chef takes your item, grabs your stand-in or lifts the bowl you are hiding under. A rat stand-in stays with you after the bowl is lifted. If the chef puts down the bowl and grabs the stand-in, the 2 seconds start over. Pressing **F** under a bowl removes the rat disguise and makes you exit. Leaving or cancelling on your own gives no new boost. Neither does dropping the item because of a Magician swap or **The Tower**.
- **Tarot Reader** — Draw with empty hands while awake and between timed actions, even in the cage. Tap **Taunt** (F or D-pad Right) to draw for yourself. A successful draw starts a 30-second cooldown by default. A living Mole can receive a card, share Fullness and be affected by team cards.
  - **Draw for an ally.** Aim at a living teammate with a clear line of sight and check their name before pressing. In 1.0.0, the range is 0.75 m. In **1.0.1**, get close and aim directly at the rat’s body. Range depends on body size, normally **0.25 m** from center to center. Farther away, the prompt shows **Draw for self**. If the teammate moves out of range after you press, the draw is canceled. No one gets a card and the skill stays ready.
  - All rats and ghosts, including the Mole, see the card and the names of the reader and recipient. The chef cannot see the card.
  - The host sets the chances under **F8 → Rats → Tarot Reader** before the round. Guests can view them. All three groups share 100%. Editing a card fixes its percentage. Automatic cards divide the rest in their usual ratios. The last automatic card takes the balance. **Reset all chances** sets every card to automatic and leaves other settings alone.
  - In the `[Tarot]` section of `ratlab.advanced.cfg`, omit a card or use `-1` for automatic. Use `0`–`100` for a fixed percentage. If the total is invalid, the game uses default chances and keeps your saved values. Press **Reset all chances** to edit them again. A card set to 0% cannot be drawn, but **The Fool** can still show its face.
  - **Default first draw.** **The World**, **The Hierophant**, **The Angel** and **Death** each have a 2% chance. **The Fool** has 4%. **The Sun** and **The Moon** each have 6%. **Wheel of Fortune** has 12% upright and 10% reversed. **The Tower** and **The Devil** each have 3%. **The Hanged Man** has 8%, **The Magician** has 16%, and **The Lovers** and **The Star** each have 12%.
  - On the first draw, 24% of outcomes help, 24% hurt, 48% depend on the situation and 4% have no effect. Redraws can change these proportions.
  - If a card cannot take effect, the game excludes it and **The Fool** from this draw and tries again using the remaining weights. Each failed card is removed in turn. If no cards remain, the skill stays ready.
  - **The Sun** fills the recipient’s stomach. **The Moon** empties it. The usual starvation grace period still applies.
  - **Wheel of Fortune · Upright** adds 25 percentage points of Fullness to every living rat. **Wheel of Fortune · Reversed** subtracts 25 points. Fullness stays between 0% and 100%.
  - **The Lovers · Split Fullness** shares Fullness equally between the recipient and one random living rat. Each partner sees how much they gave or received. If the change rounds to zero, the message simply says the pair are equally full. Other viewers see both names without numbers. With no partner, the game draws again.
  - **The Tower** makes the recipient drop their item and alerts the chef to their location, even if the rat is empty-handed.
  - **The Hanged Man** moves a caged recipient outside or sends a free one into the cage. Only that rat moves. This does not count as a cage delivery by the chef.
  - **The Hierophant** opens a closed, occupied cage for 5 seconds, even if the recipient is outside. An empty cage or an open door triggers a redraw.
  - **The Magician** swaps the recipient with a random eligible teammate. Both drop their items first. Two caged rats cannot swap with each other.
  - **The Star** takes the recipient to a random teammate outside the cage. **The Devil** puts the recipient within the chef’s reach. The rat drops any held item before moving.
  - **Death** makes the recipient drop their item and die. They can still be revived.
  - **The Angel** revives one random dead teammate without spending a circle use. The revived player sees the card even when they return in the same frame as the draw. If no one qualifies, the game draws again.
  - **The World** completes one random revealed task, removes one restaurant star and credits the recipient. The game draws again during Task lock or while a completed task awaits scoring.
  - In a normal draw, **The Fool** can appear only on the first attempt. It briefly shows one of the other 14 cards, each equally likely, before revealing itself. The displayed card has no effect.
  - **Draw as a ghost.** If you have the Tarot Reader skill on your first death of the round, press **F** as soon as you control your ghost. **The Angel** revives you at your ghost’s position without using the revive circle. Each attempt uses the host’s first-draw chance for **The Angel**, **2%** by default. Otherwise you get **The Fool**.
  - In 1.0.0, you get one attempt. In **1.0.1**, if you draw **The Fool**, wait for the card draw cooldown set by the host and press **F** again. You can keep trying after each cooldown until you revive or the round ends. Ghost draws have a separate timer and leave your living rat’s cooldown unchanged. You can’t draw after a second death.
- **Scout** — **Vigilance** is automatic when you are conscious and free outside the cage. At least two points on your body must be visible and unobstructed in the human chef’s actual camera view. The edge of your screen toward the chef glows. Top means ahead and bottom means behind. The glow costs no reserve.
  - In multiplayer the host relays the chef’s sight report. The glow fades if the chef loses sight of you, becomes fully invisible or stops sending fresh reports. Network delay may affect the timing.
  - Tap **Taunt** to see the chef through walls, even while the Phantom is invisible, and mark the nearest revealed, unfinished task. Tap again to stop. You start with 4 seconds of reserve. Each scan costs at least 1.5 seconds. With 1.5 seconds left you can scan again immediately.
  - Refilling starts 6 seconds after your last scan ends. Each 6 seconds of refilling restores 1 second of reserve. Two half-second scans leave 1 second in reserve, so you can scan again after 9 seconds. Starting from empty takes 15 seconds.
- **Glider** — With empty hands, walk into a wall to climb and tap **Jump** to push off. Hold **Jump** while falling to glide. Look down to dive, look up or pull back to climb, and hold **Sprint** for speed. If you slow down, dive to regain speed. Release **Jump** to fold your wings.
- **Wisp** — Slow down to fade. All teammates and the chef see the same visibility level. Check **Visibility** at the lower left. It is 10% at rest, 5% after 1.5 seconds, 44% when walking and 100% when sprinting or falling. Press **C** or L3 to tread quietly at half speed, with no footsteps and 16% visibility. Press it again to stop. Holding any action makes you clearer the longer it takes, from about 27% to 100%. Carried items stay visible. Detection and grabs still work.
  - At halfway through any timed action you are about 58% visible, reaching 100% at completion. Simply aiming, tapping to pick up an item or carrying one does not reveal you, and you fade again once the action ends.
  - Fading stops while held, caged, stunned, dead, used as a Puppeteer disguise, in a container, in a pipe or in a duel. You can still struggle when conscious and held.
- **Wildcard** — Switch skills every 30 seconds. Wisp and Tarot Reader can appear if enabled and no one started with that role. Some turns have no skill. Switching skills or reviving preserves cooldowns and remaining reserves.
- **Medium** — With empty hands, tap **Taunt** (F) to leave your body, even in the cage. Your own body is purple. Eligible corpses glow teal through walls. Move within 0.75 m with a clear path and tap **F** to return or possess a corpse. Your own body takes priority. Possession or timeout kills your original body. Changing bodies while alive preserves your current Fullness, reserve and cage count. You start with 16 seconds by default. Each use requires 4 seconds to start and costs at least 3 seconds. Refilling starts immediately on return or possession, restoring 1 second every 3 seconds. With **4 seconds or more** left you can leave again immediately. With 3 seconds left, wait 3 seconds.
  - **Second life.** If you are a Medium at your first death of the round, wait until you control the ghost. Fly within **0.75 m** of another rat’s unoccupied teal corpse with a clear path, then press **F**. You cannot use your own corpse. You return there with a new rat’s starting Fullness. You spend no spirit reserve and the revive circle keeps all its remaining uses.
  - Reviving at the circle or through **The Angel** first uses up this one chance. If you die a second time, you cannot use **Second life** again. Returning to your living body or changing bodies while alive preserves the chance. Dying when your spirit reserve runs out counts as a death. A Wildcard must have the Medium skill at the first death.
- **Shaman** — While free, call lightning across the map to make the chef (and any robot chef) drop what they're holding. A chef who drops an item or rat is stunned for 1s by default (0–2s) and cannot move or grab again until it ends. Every stunned rat wakes up, and one that was stunned in a trap breaks loose too. Injuries and poison stay. A chef in a duel is unaffected.
- **Magician** — Spend 15% Fullness to swap with a random teammate, even while caught, caged or carrying an item. An eligible Mole can be chosen. Rats in a duel cannot. Both rats drop any items at their own starting spots before they move. If the swap fails, you keep your items and Fullness.

In the cage, Medium, Magician and Tarot Reader can use their skills. Wildcard follows the current skill.

### Cage hunger multiplier

This switch is on by default under **F8 → Match → Cage** (`[Match] CageHunger`). It applies in Versus roles with a human chef. Cage deliveries are counted separately for each player and each life. Fullness drains at **2×, 4×, then 6×** while caged by the chef, capped at 6×. A Medium’s living body still counts in spirit form. The same cage drain applies to the Mole. Hunt affects rats outside the cage only.

While the door stays closed, picking up and returning the same rat counts as one cage stay. Fullness drains at the normal rate while held. The previous multiplier resumes when the rat goes back in. Opening the door alone does not end the multiplier. Leaving the cage restores normal drain without refunding Fullness. Going in or out does not reset the original 30-second grace period at zero Fullness.

Walking into the cage or swapping in through a Magician adds no capture or multiplier. If you return through the circle, **The Angel** or the Medium’s **Second life**, only your own count resets. Your next cage stay starts at **2×**. Returning to your living body or changing bodies while alive keeps the count. A different body does not inherit the previous stay’s multiplier.

### Squeezing out of the cage

**In 1.0.1**, with **Versus roles** on, any conscious rat that can move freely inside a closed cage can [try to squeeze out](design.md#笼内怎么钻缝). Aim away from other interactions. When **Try your luck squeezing out** appears, hold **Use** (default **E**) to keep trying. If you succeed, only you get out. The door stays closed. This option is unavailable in 1.0.0 and solo practice.

### Struggling while held

With **Versus roles** on, any conscious living rat you control can struggle when held by a human chef. This includes ordinary rats, Moles and Wildcards. A stunned rat, corpse or a body left behind by a Medium cannot struggle.

- For a regular tug, tap **Taunt** twice (F or D-pad Right by default). The first tap fills half the bar. The second fills it and pulls the chef left or right, turning their view. In 1.0.0, ordinary rats can only slow the escort. In 1.0.1, each regular tug gives you a small chance of [slipping free](design.md#被抱时怎么挣扎). Run as soon as you land. The chef can grab you again immediately.
- You can pause between taps. Holding the button does not repeat. Allow at least 0.2 seconds between tugs. An early second tap does not count. You keep your progress. Tap again a little later.
- A Magician who can **Swap** uses that skill first. If it is on cooldown or there is no eligible teammate, you can still struggle. Being released, swapping, changing skills or switching sides resets progress.
- **Brawlers** see how many more valid presses they need when the skill is ready and the chef has no immunity. In 1.0.0, **Escape 6/8** means two more valid presses. The default is four tugs in one grab. A new grab resets the count. You break free and the chef is stunned for 1 second. During cooldown or chef immunity, you can still tug. Those taps do not count toward escape. A pair started during cooldown counts as a regular tug even if the skill becomes ready before the second tap.
- **1.0.1** The game's center progress bar shows how many taps you still need. A regular tug takes two taps. When a Brawler can break free, the bar tracks the full target for this round (8 taps by default). If another action uses the bar, check the lower left instead.

## Chef styles

All eight chef styles start on. At the start, the chef has up to 8 seconds to choose from up to three eligible styles. Use the buttons shown on screen. Using your skill immediately or letting time run out keeps the first option. Shepherd needs at least 3 rats at the start. If no enabled style is eligible, the chef gets no main skill. The skill key is **Sprint** (Left Shift or RT). Exiler, Gambler and an armed Gunslinger hold it to preview and release to cast. Only the chef sees the preview. An empty-handed Gunslinger taps it to recall the gun. Shepherd can recruit a held rat or teleport to a ping while carrying a gun or another item. The other six styles start empty-handed. **Use** defaults to E. F controls the flashlight.

- **Gambler** — With empty hands and no timed action in progress, hold **Sprint** (Left Shift or RT) to see the range. The outline moves with you until you release the button. The ring then lights up and stays where you released it. Its default radius is 6 m. Rats can run out while it’s lit. When it fades, one eligible rat still inside is picked at random. The rat must be free, outside the cage and in clear view of the center. Rats in timed actions and the Mole are excluded. You do not need to aim. The rat drops its item in place. The two of you enter a small kitchen while everyone else keeps playing. The game’s voice settings stay the same. The full cooldown starts when setup begins. It defaults to 30 seconds regardless of rat count. In 1.0.0, you can cast again immediately if no rat qualifies.
  - **1.0.1** Canceling a preview leaves the skill ready. If the ring picks no rat or the cast is interrupted after placement, the cooldown drops to **one sixth** of the host’s setting. By default, you wait **5 seconds** from when the ring closes. Everyone can still see the ring. Only eligible rats inside it get an exclamation mark and a warning sound. Leaving and re-entering the same ring won’t play the sound again.
  - **Entry.** The rat sees “The Gambler picked you. Don’t give away your bowl.” Setup takes up to **5 seconds** and does not count toward the choice timer.
  - **Rat.** Only you see your bowl number. Moving under the bowl gives away your position. If you’re still holding a direction as you enter, a prompt asks you to release the keys or center the stick. Move again to push the bowl. Once uncovered, you can run immediately.
  - **Chef.** Once both players are ready, you have 6 seconds by default to walk up to one bowl, aim and tap **Use** (E). You can lift only one bowl. If the rat is underneath, you put the bowl down automatically. Release **Use**, aim at the rat and tap **Use** again within **2 seconds** of putting the bowl down.
  - Catch the rat to return to the restaurant carrying it. Lift an empty bowl, run out of time or miss the catch and you both return to your starting positions with empty hands.
- **Echo** — Tap **Sprint** to warn all free rats for 0.5 seconds by default. Then listen for 2.5 seconds. You get one marker for each warned rat you hear moving on the ground. It shows where you first heard that rat.
  - As soon as you hear the first rat, you can tap **Sprint** again with empty hands. Striking early stops listening. You can also keep listening and strike up to 6 seconds after the original listening period ends. Only rats heard before the second strike get the warning. After 0.4 seconds, those still detectable are rooted for 1.2 seconds and you see their new positions. Each marker stays in place for 1.5 seconds by default.
  - **As a rat**, you can move during the first warning. Stop before listening starts and stay still until it ends. If the chef has already heard you, stopping won’t save you from the second strike. Hide in a container before it lands. A new body after a revive is safe. While rooted you can still turn, fall and use nearby objects, but you can’t walk or jump.
- **Warden** — Tap **Sprint** with empty hands to deploy a robot chef for 15 seconds by default. It patrols on its own and can see free rats up to 10 m ahead. It chases rats on sight and can only grab one within reach. It can hold one rat per deployment. Both chefs make footstep and heartbeat sounds. You can pick up an item or grab a rat while the robot stays active.
  - **As a rat**, duck behind a wall or run out of sight when you see the warning. The robot only alerts the Warden when it catches you. It stops and marks its position, and you drop what you’re carrying. The robot lets go when the original patrol time runs out. It never takes you to the cage.
  - **As the Warden**, approach empty-handed, aim at the held rat and press **Use** to take it. Or tap **Sprint** again with empty hands to return to the robot. It stops searching during the 0.8-second windup. If the robot still holds the rat when you land, you take it automatically without pressing **Use**. Picking up an item or a blocked landing spot cancels the return.
- **Phantom** — Tap **Sprint** with empty hands to fade out over 1.5 seconds. Tap **Sprint** or **Use** to reappear over 1.5 seconds. Two bell sounds mark your location as you fade out and three as you return. They add no camera shake. Footsteps, heartbeat and chase music sound normally during both transitions. Only full invisibility silences them. An active Scout can still see you.
  - You keep your normal pace while fading out and gain a 30% boost when fully invisible. As you reappear, you slow to a minimum of 35% of normal (a 65% reduction). Once fully visible, you get a 1-second burst that peaks at +50%. Press **Use** again to grab. The cooldown starts when you finish reappearing. It defaults to 8 seconds and can be set from 0 to 90 seconds under **F8 → Chef → Phantom**.
- **Shepherd** — While holding a conscious rat, tap **Sprint** to recruit it as your **Mole**. You keep holding the rat. Press **Use** (default **E**) to release it. Every recruitment requires another connected rat who can act freely outside the cage. Only one Mole can serve at a time.
  - **Teleport to a ping.** Tap **Sprint** within 3 seconds of a successful ping. You can take a gun or an ordinary item with you. Release any rat and finish any timed action first. You land facing the nearest safe ping. The Mole stays put and keeps any carried item.
  - If no spot is safe, try again before the original window closes. A marker can outlast the teleport window.
  - Teleporting costs no Fullness. In **1.0.1**, landing sends up smoke at both ends of the jump. If they’re less than 1 m apart, you hear just one puff.
  - **Follow a ping.** With empty hands, face an active ping and move toward it on the ground. Walking and crouch-walking acceleration increase by 25%. The marker stays where the rat was seen. Multiple markers do not stack. The boost ends if you stop, move sideways, back up, leave the ground, pick something up or let the marker expire.
  - **Replace a Mole.** Hold a different conscious rat and tap **Sprint**. Press **E** to let them go. The former Mole rejoins the rat team with their original role and its remaining cooldown. Old pings can no longer be used to teleport. If the Mole revives before being replaced, they keep the role.
    - **1.0.0** allows you to replace a living Mole. A free Mole can count as the other rat outside the cage. The new Mole inherits the remaining ping cooldown. Death resets it.
    - **1.0.1** You can recruit another Mole only after yours dies or disconnects. Being stunned or temporarily losing control doesn’t count. The ping cooldown keeps running through death, replacement and revival.
  - **As the Mole**, you win or lose with the chef. You can still be caged, get hurt, go hungry and die. While free outside the cage, tap **Taunt** (F or D-pad Right) to ping visible free rats immediately. You and the Shepherd see fixed markers for the longest of three durations — 3 seconds, **Teleport window after ping (s)** or Echo’s **Echo mark time (s)**.
    - **1.0.0** pings cost no Fullness. A miss shows “No rats in sight”, starts no cooldown and keeps any active teleport window.
    - **1.0.1** You need at least **50% Fullness** to ping. Sending a ping immediately costs **50 percentage points** and starts the cooldown, even if you mark several rats. If no rat qualifies, you ping your own location for the same cost and cooldown. Only you see “Pinged your location.” The Shepherd gets a regular ping and can teleport as usual.
    - In 1.0.1, every ping makes your eyes glow red for the length of the teleport window, 3 seconds by default. Other players can see the glow. As the Mole, you lose the task list, progress indicators and task highlights. You keep the map and public messages.
  - **Eating.** In 1.0.1, food restores Fullness and the ping timer keeps counting down as usual. In 1.0.0, finishing food also shortens your remaining cooldown by half the food’s Fullness value, even when you’re full. A 40% meal takes 20 seconds down to 16. You can’t save the reduction for the next ping.
- **Hunter** — Tap **Sprint** to start a Hunt lasting 20 seconds by default. Follow fresh pawprints with empty hands for a base acceleration boost of 25% by default. You can look straight ahead as you run. Crossing tracks, running against them or carrying something gives no trail boost. You can still grab any rat.
  - **Analyze track.** With empty hands, move close to a visible pawprint and aim near it. When **Analyze track** appears, tap **Use** (E by default). Follow the prompt if you use a controller. If you see an object prompt, aim away from that object. Walls block prints. If you miss or the rat is already hiding, try again. You get one successful analysis per Hunt.
  - Only the chef sees the prints and markers. The first marker shows where the rat that left the print is **now**, even if it has rounded a corner. You get two more readings 3 and 6 seconds later. Each marker stays in place for about 1.5 seconds as the rat moves on. All readings stop when Hunt ends.
  - As the rat, you can avoid an individual reading by hiding in a container or entering a pipe. A stun also skips that reading. The readings stop if you get caught, enter the cage, switch bodies, die or leave. The Hunter cannot analyze a second rat during that Hunt.

Hunt starts its cooldown when activated. Echo, Warden, Hunter, Exiler, the Gunslinger’s duel and the Mole’s ping use the starting rat count, including ordinary rats. This count stays fixed for the round.

For 7–13 rats, the chef’s default base cooldowns are **30, 29, 27, 26, 25, 23 and 22 seconds** respectively. From the host’s **Base cooldown** setting (7 rats or fewer), each extra rat up to 13 cuts 2/45 of that base, rounded to the nearest second. Below 7 rats it stays at the base setting. Above 13 it stays at the 13-rat value.

In 1.0.0 the Mole’s ping uses the same base cooldown. In **1.0.1**, set **Ping cooldown at 7 rats (s)** separately under **F8 → Chef → Shepherd**. Its default is 45 seconds (range 5–120). The same scaling gives 45, 39 and 33 seconds at 7, 10 and 13 rats.

Using Echo’s second strike extends the original cooldown by 5 seconds even if it misses. With 8 starting rats, that brings the default cooldown from 29 to 34 seconds, counted from the first strike. Skipping it costs nothing extra.

During Hunt, the lower-left display shows the current number of live rats in the cage. With **0, 1, 2 or 3+** caged rats, tracks last **4, 7, 7.5 or 8 seconds** respectively. Having at least one caged rat adds 15 percentage points to trail acceleration, from 25% to 40% by default. With at least three caged, the Hunter’s footsteps, heartbeat and proximity music go silent. Rats can still see the chef. Letting rats out changes these effects immediately. A bell sounds near the chef when silence starts or ends. It neither counts toward the bell task nor triggers an alarm.

Starting Hunt with at least **two** caged rats cuts its cooldown by up to 25%. The game tries to leave 4 seconds after Hunt ends without extending a shorter cooldown. With the defaults, 8 starting rats bring the cooldown from 29 to 24 seconds. At 12 rats it stays at 23 seconds. Later rescues do not change the active cooldown.

By default, each caged rat adds 15% to hunger drain and sprint cost for free rats during Hunt, up to 45%. The Mole doesn’t count toward Hunt bonuses and is exempt from this drain. At three or more, a sprint that normally costs 20% stamina per second costs 29%. For an injured rat, it costs 32%. Rat speed stays the same.

### Gunslinger

**Get the gun.** When you select Gunslinger, the game tries once to give you the restaurant’s only gun. Your hands must be empty and no one can be holding the gun. Any regular bullets already loaded stay in the gun.

**Recall the gun in multiplayer.** With empty hands, tap **Left Shift** or **RT**. The original gun returns with its regular bullets. Everyone sees a puff of smoke where the gun was and another by your hand. You cannot recall it while carrying an item or a rat, during a timed interaction or duel, or while the duel result is on screen.

In 1.0.0, you must wait for anyone holding the gun to drop it. In **1.0.1**, you can recall it directly from a ghost, including a Medium’s spirit. A living rat must still let go first.

Only a successful recall starts the separate **90-second cooldown**. The host can set it to **30–180 seconds** under **F8 → Chef → Gunslinger → Gun recall cooldown (s)**. Duel cooldown is independent.

**Load in the restaurant.** Aim the gun at a loose bullet on the floor and follow the reload prompt.

**Start a duel.** Hold the gun, even if it’s empty. When the duel is ready, hold **Sprint** (Left Shift or RT by default) and a thin red line runs from the muzzle to your crosshair. A faint white ring marks the rat in your sights. Only you can see the line and ring. The preview hides the ring for a nearly invisible Wisp or a Puppeteer disguised as an item. Release to challenge. Your aim is about three rats wide. A rat in the center takes priority. Walls, furniture and other rats block your aim. Decoys don’t count. A miss leaves a puff of smoke and costs no cooldown. Try again once the flash ends.

**If the chef locks onto you,** you’ll hear a short warning and see the edges of the screen flash red. Turning off flashes keeps the sound. Both players can still move during the **0.25-second** lock. The duel cooldown starts when you enter the room.

Neither player can be in a timed interaction. Wait for the cooldown and the result message to end before challenging again.

A yellow wet-floor sign stands where each player left, with the time remaining around its icon. Others can pass through the signs but cannot interact with them. The rat drops its carried item at that spot. Everyone else keeps playing in the restaurant. In the duel room both players keep control of their characters. Neither can use role abilities.

- **Chef** — Press **Fire** (left mouse button or Y/△ by default). By default you have **10 seconds and 4 shots**. A shot that just misses the rat still counts, but cover blocks it. These shots never use your regular bullets. Unused duel shots expire.
- **Rat** — You run at 3 m/s. Slip under the long prep table in the center or double back around the barrels and stacked crates on either side. Dodge every shot or run out the clock to win.

A hit wins the duel, even on the last shot. Both players stop for **0.3 seconds** and the chef can’t fire again. Then both return alive to their starting spots. The chef earns **2 regular bullets**. They load directly into the gun if held. The chef's remaining duel cooldown is cut in half. Duel hits do not kill rats or count toward kill achievements.

If all shots miss or time runs out, both players return immediately. The chef **drops the gun and is stunned** for 1.5 seconds by default. The gun keeps its regular bullets. The chef earns no extra bullet. A disconnect, a change of body or loss of the gun cancels an undecided duel. No bullet or stun is applied, and the cooldown keeps running.

### Exiler

With empty hands, hold **Sprint** (Left Shift or RT) and aim at a spot within 12 m. A faint ring follows your crosshair and shows where the ring will land. Release to drop it there.

- **If a rat is in the ring**, it is taken at once. With several, the one closest to the center goes.
- **If the ring is empty**, it stays for 0.5 seconds and takes the first rat that touches it. An exclamation mark stands above it, and players nearby hear a warning sound.
- **If nobody touches it**, the remaining cooldown is halved. The cooldown starts when the ring lands.

The ring is 2 rat widths across, about 0.4 m. Touching the edge counts, and everyone can see it. Furniture doesn’t block it, but walls do. You can’t drop a ring while holding something or with no spot within 12 m.

The chef keeps playing in the restaurant while the rat takes its challenge alone. A yellow wet-floor sign stands where the rat was. By default, each banishment gives the rat up to **30 seconds** in one of two equally likely challenges.

- **Gap Jump** — Press **Jump** (Space by default) to pass between the two ropes. Each collision counts as a mistake.
- **Direction Challenge** — Release all movement keys or let the stick return to center between inputs. You can then enter the next direction immediately. In **Memory**, watch the sequence and repeat it after it disappears. In **Tempo**, follow each direction as it appears. Wrong inputs and missed beats count as mistakes.

You return after clearing the challenge, running out of time or making **three mistakes**. A timeout in Direction Challenge adds one mistake. Gap Jump only counts rope collisions. With default settings, each mistake costs **20% Fullness**, up to 60%, even if you finish.

If you clear the trial, only the Exiler gets the message **The rat cleared the trial and is back.** It gives no location. If you make three mistakes or time runs out after you enter, the Exiler sees a fixed **3-second marker** at your return point. The remaining cooldown for this banishment is halved. With 12 seconds left, the Exiler now waits 6. If the skill is already ready, the next use still costs the full cooldown. You return without a stun. An interruption gives no marker or cooldown reduction.

### Chef utilities

- **Carry speed boost** starts on. It increases walking and crouch-walking acceleration only while you carry a rat. The bonus is zero for up to 3 starting rats, 15% at 6, 25% at 8 and 35% at 12 or more. In between, the bonus rises linearly, rounded to the nearest whole percentage point. It has no effect when you’re empty-handed or carrying an item.
- **Move empty cage** starts on in Versus roles. The host can change it under **F8 → Chef → Chef utilities**. When enabled, a **Move cage** status bar stays directly above the chef style bar at the lower left (hidden if turned off), showing the Interact keycap (E by default, following rebinds and controller prompts) and whether it is ready (**Hold on empty cage**, green), needs empty hands or is cooling down (grey). Approach a closed, empty cage with empty hands. Aim at the door or the cage body. Hold **Use** (E by default) for 0.8 seconds. The lower-right prompt updates if you use a controller. Other regular interactions take priority. When aiming at a cage you cannot move, the lower-left hint line shows only cage blockers (a rat is inside, the door is open, someone is unlocking it, or move closer) without repeating cooldown or empty-hand messages. Releasing the key or looking away cancels the move.
  - If the bar fills and no spot is available, keep aiming at the cage. Only the chef sees “No open spot. Release and try again.” in the lower left. There’s no cooldown for this attempt. Release **Use**, then hold it again for 0.8 seconds to retry.
  - A successful move marks the new cage location and starts a 60-second cooldown by default. If a guest sees the notice before the cage moves on their screen, the minimap updates when the new position arrives. The notice appears only once.

## Cage timing check

Open **F8 → Match → Cage → Cage timing check**. It starts on. **Traps & injuries** is a separate switch. **Task variants** alone won’t enable the check.

Aim at the cage door and hold **E**. The check appears at **40% progress**. About **0.35 seconds before the check appears**, only the rat opening the cage hears the game’s exclamation sound once. This cue does not alert the chef. Keep holding **E** and wait for the marker to enter the **0.3-second** green zone before tapping **C**. Follow the prompt if you use a controller. A miss alerts the chef to the cage’s location. You keep your progress. Faster rescue can leave too little time for the check, in which case it’s skipped. Eating and waking a teammate require no timing input.

## Traps & injuries

Open **F8 → Match → Injuries & poison → Traps & injuries**. This setting is on by default and only applies in role rounds. Turn it off to use the original traps and stuns. Teammates can still wake you early, and waking up on your own leaves no injury.

With this setting on, any stun leaves you injured. You can get stunned by stepping on a trap, touching a faulty outlet, cutting the wrong wire, mistiming the alarm button or falling from a height. A trap going off while you’re already stunned won’t injure you again.

The fryer and microwave still drain health. If you get out alive, your health regenerates as usual. Losing health alone doesn’t cause an injury, and neither does Echo’s brief root.

- **Escape a ground trap.** After you wake, follow four direction prompts. Release the key or center the stick between inputs. A wrong input leaves the same prompt in place. The trap opens 30 seconds after you first wake. A second stun won’t extend the timer. A chef picking you up also releases you.
- **Free or wake a teammate.** Aim with empty hands and hold **Use** (default **E**) for **4 seconds** to release a trapped rat or **1 second** to wake an untrapped rat. The injury remains in either case.
- **Treat an injury.** Once awake and free, stand still with empty hands and aim away from other interactions. Check the bottom right for the key. Hold **Secondary Use** (default **Q**) for **8 seconds** to bandage yourself. An empty-handed teammate can aim at you and hold **Use** for **4 seconds**. The bottom left shows progress. Pausing and switching helpers keep that progress. If you stop halfway, a teammate needs only 2 seconds to finish.
- **Check your timing.** Releasing a ground trap and treating an injury each get one check at **40% progress**. Only the rat disarming the trap, bandaging themselves or treating a teammate hears the exclamation sound once, about **0.35 seconds before the check appears**. The cue does not alert the chef. Keep holding the interaction button. When the marker enters the **0.4-second** green zone, tap the button shown (**C** by default on keyboard). If no button is free, the check is skipped. A miss makes the injured rat squeak once without losing progress. A hit doesn’t speed up the action. Self-care and teammate treatment share one check, even if you switch helpers.
- **Moving while injured.** Walking won’t heal you. After 0.4 seconds of continuous movement on the ground outside the cage, you squeak at most once every 2 seconds. Stop moving to stay quiet. Sprinting costs an extra 15% on top of any Hunt penalty. Your speed stays the same.

**As the chef**, check the translucent trap preview, then press **Place** (right mouse button by default). Food that restores Fullness neither triggers the trap nor prevents a reset. Other loose items, such as paper balls, can still trigger it. The trap stays in place. An orange ring marks the spot for the chef for 3 seconds. The alert says **Trap sprung** underneath. Rats and loose objects trigger the same alert. Check the trap to see what set it off. Once the trap is clear, aim at it and press **Place** to reset it. You can do this empty-handed or while carrying a rat. You keep your grip. Press **Use** to put the rat down. Caging takes priority. You cannot reset traps while cloaked or holding an item. Resetting a trap does not heal the rat.

**Poisoned traps.** It starts on and also needs **Traps & injuries**. Holding a bottle with poison left, the chef aims at a trap on the ground and holds the left mouse button. The trap turns pink. A rat caught in it can’t treat itself and dies unless a teammate treats it within 45 seconds by default. The host can set 20–90 seconds. The revive circle still works afterwards. We tested coating a trap, catching a rat and treating it with three clients on one PC in an earlier build. Testing across PCs is still pending.

## Quick poisoning

The host sets **Quick poisoning** under **F8 → Match → Injuries & poison**. This switch starts on. Turning it off restores the usual 3-second hold.

With the switch on, pick up rat poison, aim at food nobody is holding or eating and hold the left mouse button for **0.8 seconds**. Only a completed action spends a dose. An empty bottle shows no prompt and you cannot poison the same food twice.

## Poisoned bait alert

**Poisoned bait alert**, also under **F8 → Match → Injuries & poison**, is a separate switch and starts on. It works independently of **Quick poisoning** and **Traps & injuries**. The first time a free rat outside the cage picks up a piece of poisoned food, only the chef hears an alert and sees the pickup spot. The marker stays there. Passing the food along, picking it up again or adding more poison won’t trigger another alert for that piece.

## Separate practice room

No package includes solo practice. You have to [build it from source](../extensions/Practice/README.md#本机重建). In a separate practice copy, open `进入练习房.lnk`. Press **H** for the menu and **R** to retry. Practice shortcuts and role switching work only in that copy.

**Tasks → Phone relay** is a solo drill. Multiplayer keeps the regular phone task.

## Troubleshooting and rollback

- **Missing menu or skills?** Check `BepInEx/LogOutput.log` for version 1.0.1 of each required plugin. If only some files were updated, the plugins that don't match stay off, and `Player.log` or `LogOutput.log` names the older one. Replace all five DLLs with the same version. Keep backup DLLs outside the plugins folder. If the host saw **Original roles and tasks this round**, have the named player install the same plugins. Then start again from the lobby.
- **Map unchanged?** Check the player count, theme and plugin versions. Check **Restaurant layout** and **Dining divider** under **F8 → Maps**.
- **Black screen or stuck interaction?** Save `BepInEx/LogOutput.log` and `Player.log` locally before restarting. Report the problem on [GitHub Issues](https://github.com/TNTcraftHIM/RatLab/issues), or leave a comment on the page where you downloaded Rat Lab. Include the version, map, player count, whether you hosted and steps to reproduce the issue. If needed, share only the relevant log lines after removing names, account and lobby IDs, and local paths.
- **Crash only when quitting?** This can happen in the base game too. Right-click Rat Game in your Steam library, open **Properties → General → Launch Options**, add `-force-d3d11` and restart the game. Remove that option if it doesn’t help.
- **Guides.** The [role guide](guide/roles.md) covers every rat role and chef style. The [map guide](guide/maps.md) covers the built-in restaurant layouts.
- **Disable.** Close the game. Move the five Rat Lab DLLs out of the game folder or disable Rat Lab in your manager. Keep unrelated mods and the loader.
- **Update.** See [Upgrade from an earlier version](#upgrade-from-an-earlier-version). If you update the loader separately, back up any custom `doorstop_config.ini` first.
- **Played an early test build?** If you used the separate player limit plugin, set the limit again. Old guides may remain in `RatLab-Docs/`. Use the guides for your version on GitHub.
- **Roll back or reset.** To roll back, restore the previous plugins and matching settings together. To use the new defaults, move the files in `BepInEx/config/` that start with `ratlab.` outside the game folder before you start the game.

Testing is still pending for full lobbies and Steam sessions across different PCs.
