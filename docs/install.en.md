# Rat Lab v54 · Internal development build

Unofficial build for Rat Game on Steam · Windows x64 · Game Build 27255890 · Plugins 0.0.54

## Start a round with friends

1. Close the game on every PC. Use the same full package, `RatLab-v54-WithMaps.zip`, for new installations and upgrades. If you already have Rat Lab, back up its plugins and settings outside the game folder. Extract the entire ZIP beside `Rat Game.exe` and choose **Replace all**. Your existing configuration stays in place.
2. Start through Steam. The host creates a Versus lobby in the original restaurant with one human chef and invites everyone. Player counts include the host and chef.
3. In the lobby, press **F8 → Mod status**. Wait for all players to report. Under **Module details**, check that each player has all six plugins at **0.0.54**. Guests can leave their own presets alone.
4. From **Module details**, select **Back to mod status**, then **Back to room rules**. For a short round with 2–4 players, go straight to **Maps & Rooms → Match type**. Choose **Remix challenge** or **Custom map challenge**, pick a layout or map and skip to step 6.
5. For the original restaurant, open **Roles & Tasks**. Select a name on the left to see its settings. Use the switches on the right to enable **Versus Roles**, **Vanilla Task Enhancements**, or both. Both start off. Choose **Maps & Rooms → Match type → Original restaurant**. The defaults are **Restaurant expansion → Off** and **Dining divider → Original layout**.
6. Press **F8** to leave settings. Start the round as usual and press **Tab** for revealed goals.

**Finding clues.** Press **Tab** and match the task location to the room name on the map. In a **Rotated office** expansion, for example, the computer stays in the **Main office**. See [How to read a starting location](#how-to-read-a-starting-location).

All **11 rat roles and 8 chef styles** start enabled in the draw. The host can change the selection under **Rat Roles** and **Chef Styles**. Upgrades preserve saved choices.

To tune any of the 19 roles and styles, open **F8 → Roles & Tasks**. Select **Rat Roles** or **Chef Styles** directly, then select a name. Find Mole settings under **Chef Styles → Shepherd**. Host changes apply next round. Gameplay examples below use the defaults.

**Changing only the Gambler timer?** Upgrades keep saved settings. Open **F8 → Roles & Tasks → Chef Styles → Gambler** and set **Guess time limit (s)** to **6**. After the chef lifts the right bowl and puts it down, the catch window stays at 2 seconds.

**Cage hunger multiplier** starts on in Versus Roles with a human chef. The host can change it under **F8 → Roles & Tasks → Versus Roles → Chef Utilities**. When the chef cages you, your Fullness drains at **2×** the first time, **4×** the second and **6×** from the third time onward. Leave the cage to stop the extra drain. Revival after death resets your count. Returning to your living body or changing bodies while alive keeps it. With the door closed, picking up the same rat and putting it back leaves the multiplier unchanged.

**Upgrading a saved host preset?** Open **F8 → Roles & Tasks → Rat Roles**. Select **Medium** and set **Spirit refill delay (s)** to **0**. Go back, select **Scout** and set **Scan refill delay (s)** to **6**. Both accept 0–60 seconds. Editing just these two values keeps your other settings intact.

**Older presets may also need three Echo checks.** Open **F8 → Roles & Tasks → Chef Styles** and select **Echo**. Check **Echo warning (s)** at **0.5** and **Listening time (s)** at **2.5**, then open **Second strike** and check **Root duration (s)** at **1.2**. Change only values that differ. Changes apply next round. **Echo mark time (s)** stays at **1.5**.

**Apply balance.** Open **F8 → Roles & Tasks** in the lobby. With all twelve values at their defaults, the top of the page says “All 12 balance values are up to date.” When any of these values differs from its default, only the host sees **Apply balance (12 values)**. Changes apply next round. Guests have read-only access.

**Scale ritual uses** is a host setting under **F8 → Roles & Tasks → Versus Roles**. It only affects role rounds. It starts off, leaving the usual **3 shared uses** of the revive circle. Turn it on for one shared use per two starting rats, rounded down. The chef is excluded. One rat gets no uses, five rats share two and eight share four. Departures don’t change the starting allowance. Revivals by **The Angel** or the Medium’s **Second life** cost no circle uses. **Shuffle revive circle** only changes the location.

### Rat controls

- **Medium** — Leaving your body costs at least 3 seconds of reserve. Refilling starts when you return or possess a corpse while alive. You can leave again with 4 seconds left. After your first death, you can press **F** near another rat’s unoccupied corpse to return to life once. Reviving at the circle or through **The Angel** first uses up that chance.
- **Scout** — Refilling starts 6 seconds after you stop scanning. You can scan again immediately with 1.5 seconds left.
- **Read the timers separately.** “Recharge starts in” tells you when the reserve starts filling. “Ready in” tells you when you can use the skill again. Both count from now. If you see “Ready now”, you can use it before the refill starts.
- **Puppeteer** — Aim at a free item and press **F** when **Wear item** appears. You can move but cannot interact. Aim away from items to use a nearby rat or corpse as a stand-in and keep interacting. Gain 35% horizontal acceleration for 2 seconds when the chef takes the item, grabs your stand-in or lifts your bowl.
- **While held** — Tap **F** twice to tug the chef. An ordinary rat can disrupt the escort. A Brawler who can break free sees how many more presses are needed.

Select **Don't show again** on the opening tutorial to skip it next time. Clear **Options → Skip intro** to bring it back. Your role and controls still appear each round in Versus Roles.

### Try Tarot Reader and Gambler with two players

In the original restaurant, enable **Versus Roles** and allow at least one skilled rat. Select only **Tarot Reader** under **Rat Roles** and only **Gambler** under **Chef Styles**. Wait for matching Advanced reports from everyone.

As the rat, press **F** with empty hands to draw for yourself, even in the cage. Among the 15 cards, **Death** can kill you and **The Hierophant** can open an occupied cage even when you’re outside. The chef cannot see your card. **The Tower** still alerts the chef to your location.

As the chef, get close and tap **Left Shift** with empty hands. In the small kitchen, one of three upside-down bowls hides the rat. Watch for the bowl moving. By default, you have **6 seconds** to approach a bowl and press **E** to lift it. If you find the rat, wait for the bowl to go down automatically. Aim at the rat and press **E** again within **2 seconds** to catch it.

### Try an item disguise with three players

Start with one chef and two rats. Turn on **Versus Roles**, allow at least one skilled rat and select only **Puppeteer** under **Rat Roles**. As the Puppeteer, aim at a piece of cheese with empty hands and press **F**. Have the chef approach empty-handed and pick it up. The chef gets the original cheese. Use the 2-second boost to escape.

### Try Trickster and Hunter with two players

In the original restaurant, turn on **Versus Roles**. Leave only **Trickster** enabled under **Rat Roles** and only **Hunter** under **Chef Styles**. Set **Skilled rat cap** to at least 1.

As the rat, tap **F** in an open space, run sideways and double back through your six decoys. As the chef, tap **Left Shift** or **RT** to start a Hunt. Move close to a visible pawprint and aim near it. When **Analyze track** appears, tap **Use** (E by default). You’ll see where the rat is now, then get fresh positions 3 and 6 seconds later. Both players need empty hands to use these skills.

On your next try, hide under an empty upside-down bowl with **E**. Once grounded, press **F**. Up to six decoy bowls appear around the real one for 3 seconds. See if the chef can pick out the real bowl.

### Try Warden next

Enable only **Warden** under **Chef Styles**. With empty hands, press **Left Shift** or **RT** to deploy the robot chef. As the rat, duck behind a wall, then run close enough for it to catch you. As the Warden, approach empty-handed, aim at the rat and press **E** to take it. Next time, tap **Left Shift** or **RT** again to return to the robot. If the robot still holds the rat when you land, you take it automatically.

### Try Scout and Echo

Switch the two roles to **Scout** and **Echo**. Have the chef face the Scout. Check which edge of the rat’s screen lights up. Then tap **Left Shift** or **RT** as the chef. As the rat, stop as soon as the 0.5-second warning starts. Stay still through the full 2.5 seconds of listening. Next time, take one step during listening. As soon as the chef hears it, they can strike again. Doing so ends listening immediately.

### Try gun recall and a duel in multiplayer

One human chef and one rat player can duel in the original restaurant. Under **F8 → Roles & Tasks**, the host turns on **Versus Roles**, opens **Chef Styles** on the same page and turns on **Gunslinger**. To go straight into a round as the Gunslinger, leave just that style enabled.

With empty hands, tap **Left Shift** or **RT** to recall the restaurant gun if nobody is holding it. It keeps its regular bullets. With the gun in hand, aim at a rat player and tap the same button to duel. An empty gun works. The default **3 shots in 10 seconds** use separate duel ammo. The rat can run under the long prep table in the center or double back around the barrels and stacked crates on either side. A hit earns the chef two regular bullets. Both players return alive to their original spots. See [Gunslinger](#gunslinger) for the recall cooldown and rewards.

### Try Exiler next

Leave only **Exiler** enabled in **Chef Styles**. Aim at a free rat player with empty hands and tap **Left Shift** or **RT**. The chef stays in the restaurant while the rat plays [Gap Jump or a Direction Challenge](#exiler).

### Try Shepherd with three players

Leave only **Shepherd** enabled in **Chef Styles**. Hold an awake rat and tap **Left Shift** or **RT** to recruit a Mole. Press **E** to let the rat go. Have the Mole face another free rat and press **F** to ping it. The Shepherd has 3 seconds by default to tap **Sprint** empty-handed and teleport near the closest usable ping. Keep the Mole free outside the cage. Have the Shepherd grab the other awake rat and tap **Sprint** to swap Moles, then press **E** to release the new Mole.

### More options

- To try **Wisp**, stand still and hold **Sprint** to disappear from view for both your teammates and the chef. **Poisoned bait alert** is a separate switch under **Versus Roles** and starts off.
- **Traps & injuries** starts on in role rounds. After waking, follow the arrows to escape a ground trap. Stand still with empty hands and hold **Q** to bandage yourself. A teammate can take over with **E**. Chefs can reset an empty trap while carrying a rat.
- In the original restaurant, open **Vanilla Task Enhancements → More tasks**. The default is **4/4**. Press **Tab** to check which tasks appeared. You may need to run both microwaves, drop four paper balls into each toilet, steal the ring and reserved sign, or blow out and relight the two candles on the long table.
- To try the microwaves early, select only **Both microwaves** and turn on **Prioritize extra tasks**. Priority starts off and needs a replaceable opening goal.
- In **Original restaurant**, set **Restaurant expansion** to **Service pantry**. You need to select it manually.

## Install the full package

Close the game and find the Steam folder containing `Rat Game.exe`. If you already have Rat Lab, back up its plugins and configuration outside that folder. Move duplicate plugin copies out of the game folder. Keep your existing configuration files.

Extract the entire ZIP into the folder containing `Rat Game.exe`. The archive already contains the `BepInEx/plugins/` path. Select **Replace all** even if files on disk have newer timestamps.

The package includes BepInEx 5.4.23.5 for Windows x64, all six plugins and `RatLab-Docs/`. Check that `winhttp.dll` is beside the executable and each file below appears once under `BepInEx/plugins/`.

In `RatLab-Docs/`, `THIRD-PARTY-NOTICES.txt` contains the third-party licenses and notices. `UnityDoorstop-4.5.0-source.zip` is the original source archive for the bundled loader component. Leave it in that folder. No extraction or setup is needed for the source.

| Function | Files |
| --- | --- |
| Lobby and settings | `RatLab.API.dll`, `RatLab.Config.dll` |
| Room options, rescue, roles and tasks | `RatLab.QoL.dll`, `RatLab.Advanced.dll` |
| Maps | `RatLab.MapLoader.dll`, `RatLab.Rooms.dll` |

The solo practice room is separate.

## Lobby controls and language

Set your own hosting defaults from **RAT LAB → Room rules** on the title screen. While waiting in a lobby, press **F8** or approach the **Mod settings** wall note in first person, aim at the text and press **Use** (E by default).

- **Hosts** edit rules for the next round. Changes save automatically. To change hosts, leave the room and have a friend create a new lobby.
- **UI plugins** can add or replace the F8 panel while the host collects room rules. The lobby uses the new panel immediately. If a plugin removes the panel, the lobby stops showing it.
- **Guests** see **Host rules (read-only)**. Browsing does not change their own settings. Go back one level at a time, press **F8** to exit, or click **×** as a guest.
- **Language** follows your game setting. Either Chinese setting uses Simplified Chinese for the mod. Other settings use English. With matching plugins, guests can read F8 page titles, notes, options and selected map names in their own language. For example, a Chinese host sees **技能鼠上限** and an English guest sees **Skilled rat cap**. Changing your language refreshes the text without waiting for the host to resend anything. The host still controls the values, switches and selections.
- **Chinese text** uses a cache to fill in missing characters. If a box still appears, note the menu and surrounding text.
- **If you see the host’s language**, check the plugin versions. A missing or mismatched plugin keeps the host's wording for that plugin. A missing translation keeps the original wording for that row. Player names, plugin IDs and file paths stay unchanged. Players without the mod have no F8 panel. The offline catalog and editor are mainly in Chinese.
- **Mod status** compares each report with the host’s list. Open **Module details**, then use **Previous** and **Next**. **Reports match** covers only the entries sent. **Not reported** means one entry is missing. **Not detected** means the report is missing. Long lists prioritize the six bundled plugins and show the local player how many entries were omitted. Wait for everyone to report the same Advanced version before starting.
- **Missing settings?** When the host’s settings exceed the display limit, the bundled plugins’ pages take priority. Ask the host about any missing rules.

The lobby still uses `ratlab.lobby.3`. Everyone needs plugins from this build, even if the reported versions match. If settings never arrive, check that everyone installed API and Config from the same v54 package.

### Room & Rescue

**Player limit** includes the host. It starts at 16 and can be set from 2 to 32. The upper end is experimental. Map modes have their own limits. You cannot shrink a room below its current connected or Steam lobby membership.

Both rescue switches are off by default. In Versus, **Faster rescue** cuts cage opening time by 25%, with a 1-second minimum, when at least half the living rats and at least two are caged. **Sudoku rescue** opens an occupied cage for 5 seconds on the first solve each round. Solving it while the cage is empty uses that chance.

## Roles & Tasks

The following settings apply in the original restaurant, including single-room expansions, dining dividers and the ten experimental layouts. Both short challenges pause these features for that round and keep your presets.

| Versus Roles | Vanilla Task Enhancements | Result |
| --- | --- | --- |
| Off | Off | Standard abilities and tasks. Room, rescue and map settings still apply separately. |
| On | Off | Rat roles, chef styles, utilities, **Traps & injuries**, **Cage timing check**, **Scale ritual uses** and poisoned bait alerts follow the host’s settings. The regular tasks and their locations stay unchanged. |
| Off | On | Enhanced tasks only, with no role abilities, injuries, trap upgrades or cage timing checks. The team shares the usual three circle uses. If a matching Advanced report is missing at the start, the original tasks remain. |
| On | On | Both sets of rules apply. Without matching reports from everyone, Tarot Reader, Warden, Gambler, Gunslinger, Exiler, random phone numbers, cage timing checks and extra goals are skipped. Other roles, site and circle shuffles and Goal lock still follow the host’s settings. |

**Missing a role or style?** Tarot Reader, Warden, Gambler, Gunslinger and Exiler require matching Advanced reports from every player before the round starts, even with task enhancements off. If no enabled style is eligible, the chef gets no main skill.

The two switches are saved independently in `BepInEx/config/ratlab.advanced.cfg`. If an older file lacks `[Match] Tasks`, **Vanilla Task Enhancements** starts off. The host can enable it under **F8 → Roles & Tasks**.

**Use plugins from the same ZIP on every PC.** Roles & Tasks still uses `ratlab.advanced.v53`. Role updates still carry 379 bytes, or 383 with the round ID. All sizes below include the round ID. Task updates are 33 bytes and effect messages are 40. A guest sends 30 bytes for treatment or a trap release check, 17 for a trap escape input and 21 for a cage check result.

A guest Medium sends a 5-byte request. Action 5 covers returning to life after death. Action 0 handles returning or changing bodies while alive. A guest Puppeteer sends 52 bytes to wear an item. In Three Bowls, setup and phase notices are 54 bytes each. A guest’s ready confirmation is 16 bytes. Matching version numbers alone cannot confirm identical files. Steam play across separate PCs still needs testing.

**Reset this page** affects only the page you are viewing. On **Roles & Tasks**, it turns both switches off and preserves the settings inside. You can edit those settings before enabling either switch.

## Vanilla Task Enhancements

In **Roles & Tasks**, switch on **Vanilla Task Enhancements**, then select its name. **Shuffle goal sites**, **Shuffle revive circle**, **Random phone number** and **More tasks** start on. **Goal lock** starts off. To try just the extra tasks, leave **More tasks** on and turn off **Versus Roles**, both shuffles, **Random phone number** and **Goal lock**.

### Random phone number

The host opens **F8 → Roles & Tasks**, turns on **Vanilla Task Enhancements**, selects its name and enables **Random phone number**. This switch works independently of **Versus Roles**, **Shuffle goal sites** and **More tasks**. Once all human players report the same Advanced version, the phone and its note use the same number drawn for that round. Dial the digits on the note beside the phone, including any leading zero. **Shuffle goal sites** still controls where the phone sits.

### Locations and clues

Press **Tab** to find the rooms for revealed goals. **Shuffle goal sites** moves the bell, phone and ring box as a set. The computer stays in the office. Select the setting name to adjust the alarm and cable box, equipment, or safe and code notes. The pill and tape move with the equipment draw. Fixing the equipment also fixes the safe and notes. An eligible object can still stay in place. With all sites enabled, F8 shows 384 base combinations. Layouts 8, 9 and 10 use 256 of these. The revive circle uses a separate draw.

Look for the alarm at the entrance or by the west bookcase in the dining room. The cable box can be in storage, at the bar or in the dining room. The wine bottle can be at the bar, on the kitchen island or between the two chairs at the east end of the long dining table. When the long table turns, check only the bar and the kitchen for the bottle. The controls stay the same.

### How to read a starting location

Press **Tab** after a goal appears. Its location tells you where to use the item. A second line such as **Code notes start in Main office** tells you where the item began. The sleeping pill, tape and code notes may have moved since then.

- **Staff office** or **Rotated office** — Both rooms have desks. The expansion is labeled **Staff office** on the map. Look for the computer in the **Main office**. If the code notes start there, check the left sofa cushion and the floor beside the low cabinet, then take the code to the safe at the task location.
- **Stockroom**, **Rotated stockroom**, **Sorting room** or **Service pantry** — **Main storage** labels the original room. The added room has its own name. Both stockroom variants use **Stockroom**.

**Where is the second microwave?** The kitchen microwave stays put. Only expansions 1 (Stockroom), 3 (Sorting room), 4 (Rotated stockroom) and 6 (Service pantry) can receive the second microwave. The host must enable **Vanilla Task Enhancements** and **Shuffle goal sites**, then select **Shuffle goal sites** to allow equipment to move. Look for the second microwave in either **Main storage** or on a crate in the added room. There is only one between them. If the equipment is incomplete, the microwave stays in its original spot.

### Original goals

Solve addition problems on the computer, bite wires in the color order on the note and read the safe code from the notes. Hold **Use** (default **E**) to push the bottle. Old experimental options have no effect. You can keep your configuration.

Pushing the bottle in multiplayer has no timing check. To practice timing at the bottle, choose **Tasks → Task locations** in the separate solo build.

**Gas leak.** The spray effect uses fewer resources. Its impact on frame rate has not been measured.

The base game’s goal difficulty controls the number of computer questions and the time to push the bottle. Switch from recommended to custom rules to choose the difficulty yourself.

### Goal lock and extra goals

- **Goal lock** (off) — Finish a main goal to pause the others for 30 seconds by default (range 1–60). Check the host’s duration in the lobby. A notice appears when the pause begins. Look in the upper left, below the short to-do list. The countdown stays in that corner when the list is hidden. A nearby paused objective also shows the time in its interaction prompt. The final goal counts immediately. Rescues, skills and revives still work.
- **More tasks** (on) — The default selection is **4/4**. Switch **Both microwaves**, **Both toilets**, **Steal the ring and reserved sign** and **Relight the long table** on or off independently. If an older configuration lacks `[Match] GoalRelight`, **Relight the long table** starts on. Selected tasks can appear when everyone reports the same Advanced version before the round starts. Turn all four off to keep the original goals. Extra tasks replace existing slots, so the total stays the same. You may draw none or several. Check the task book and the regular to-do list. Each costs one star on completion and follows Goal lock. When a microwave or toilet alert sounds, both sides briefly see where the action took place.
  - **Prioritize extra tasks** (off) — If neither opening goal is an extra task, the game picks a random eligible extra task for one of those spots. The tape, sleeping pill and safe always keep their places. If both spots are protected, extra tasks can still appear later. Priority is separate from the four task switches and does not guarantee a specific task.
  - **Run both microwaves at once.** Check both rooms with **Tab**. Close the doors and start the microwaves so their running times overlap. Once one is on, the short task list names the remaining room. If both were running when the task appeared, restart one.
  - **Drop four paper balls into each toilet.** Deliver eight in total, in any order. Check the separate counts for the men’s and women’s restrooms. The host supplies missing paper balls at the start. Once the task is revealed, the host replaces any shortfall between the number still needed and the number in play. Carried paper counts as available. You can still deliver it while the host waits for a clear spot to place additional paper balls.
    The toilet task is skipped if the original goals already include clogging a toilet or overflowing the restroom sink, or if there is too little paper at the start and the host cannot supply more.
  - **Steal the ring and reserved sign.** Bring both items back to the rat nest. One rat can make two trips in either order. Leave the first item in the nest while fetching the second. Both items must be there at the same time to complete the goal for **one star total**.
    As a guest, you might click another item while waiting for the host to confirm the pickup. Once the host confirms you’re carrying the sign, late requests to pick up or drop other items can’t make you lose it. Put the sign down before picking up anything else.
  - **Relight the long table.** With empty hands, blow out both candles on the long dining table. Once both are out, carry a lighter and relight those same two candles, one at a time. Relighting both costs the restaurant one star. If the original candle task is anywhere in the round’s task list, even unrevealed, the game skips **Relight the long table**.

## Maps & Rooms · Six plugins

Use the same six-plugin build on every PC. Start in the original restaurant in Versus with one human chef. In the lobby, check **F8 → Mod status**, then return to **Maps & Rooms**. Use the arrows to select **Match type**. The controls below change with the selected type. Guests follow the host. The map channel is `ratlab.rooms.7.0.0.54`.

### Original restaurant

You can add a room, use a dining divider, combine the two or try an experimental layout. These options require 2–16 players, including one human chef, and the regular or holiday theme. To keep the original map, set **Restaurant expansion** to **Off** and **Dining divider** to **Original layout**.

**Single-room expansions** add a passage between the office and storage that both sides can use. Under **Restaurant expansion**, choose **Random** or one of six rooms. Decorative copies of computers and microwaves have been removed from these rooms.

- **Stockroom** and **Staff office** route you past shelves or desks.
- **Sorting room** lets rats slip under two rows of shelves. The chef can go around either side or cut between the shelves.
- **Rotated stockroom** and **Rotated office** turn the interior around while keeping the entrances in place.
- **Service pantry** — Select this one manually. Rats can slip through the wall and under the kitchen shelves. The chef can flank them from the office or storage.

**Random** still draws from the first five rooms.

**Dining divider** starts at **Original layout**. Choose **Kitchen side**, **Window side** or **Random** to add a divider between the two rows of dining tables. Rats can slip through a hole near the floor. The chef has to go around either end. To try the divider alone, leave **Restaurant expansion** off. **Random** always adds a divider and picks which end has the hole. Check the start-of-round message for the location.

The single-room expansions and divider keep the restaurant’s main goals and leave the service bell in place. **Shuffle goal sites** controls whether the bell moves. You can combine either or both map options with roles and task enhancements. If either switch in **Roles & Tasks** is on, everyone must report the same Advanced version for the map changes to load.

### Ten experimental restaurant layouts

**For testing only.** We recommend the original layout for your first game. Use the same six-plugin build on every PC. Choose the regular or holiday theme with 2–16 players, including one human chef.

1. In the lobby, the host opens **F8 → Maps & Rooms** and sets **Match type** to **Original restaurant**. The **Remix challenge** is a separate two-goal mode.
2. On the **Restaurant expansion** row, click the right arrow past **Service pantry**. Pick a layout by name. The numbers below are for reference. Press **F8** to close settings, then start the round. Guests follow the host.

| Room | Menu option | What changes |
| --- | --- | --- |
| 7 | **Swap office and storage** | The two back rooms trade places along with their furniture and task sites. The computer stays in the office. After a language change, both fixed signs update to match the swapped rooms. |
| 8 | **Turn the long table** | The long table turns 90°. The window and entrance tables trade places, and the small tables sit at an angle. The back rooms stay put. |
| 9 | **Swap rooms and turn table** | Combines the dining room changes in 8 with the room swap in 7. |
| 10 | **Long table in the center** | The long table moves across the center of the dining room. Two small tables take its old spot. The office and storage room trade places. |
| 11 | **Random restaurant layout** | Each round, the host draws from layouts 7–10, 16 and 17. Each of the six has a 1 in 6 chance. Layouts 12–15 are manual only. |
| 12 | **Four-table shuffle** | Manual selection only. Four tables move with their chairs, candles and food. The long table and back rooms stay put. |
| 13 | **Two rooms, four tables** | Manual selection only. The four tables move as in 12. The long table stays put. From the kitchen, head west to storage and south to the office. |
| 14 | **Three-door packing room** | Manual selection only. Hold **Tab** to find **Packing room**. Enter through the south door of the office. On the east wall, the north door leads to the kitchen and the south door to storage. Rats can slip under the shelves. The chef has to go around. |
| 15 | **Glasswash passage** | Manual selection only. The east door of storage leads through the passage to the restroom entrance. The north office door leads to the dining room bookcase. The west vent stays open. The chef starts just inside the east kitchen door. |
| 16 | **Open kitchen** | Select by name or draw at random. Arches open to the north and east. Slip under the prep island. The bell is behind the screen on its west side. With **Shuffle goal sites** on, press **Tab** to check its location. The south alley connects storage to the restroom. |
| 17 | **Gravity hall** | Select by name or draw at random. Tables and chairs hang upside down above the dining room. Climb the east ramp and jump across floating tables and crates. As chef, circle the overturned tables to intercept the rat. |

All ten layouts use the usual task draw and the host’s goal count. Selecting a layout leaves both **Roles & Tasks** switches unchanged. The host can adjust **Vanilla Task Enhancements** separately. **Random** only picks from the first five single-room expansions. All ten layouts hide and disable **Dining divider** while preserving your previous choice.

**Multiplayer route checks are pending.** Test both doors in Glasswash passage while carrying a rat. Check Open kitchen and Gravity hall from both sides on separate PCs.

**Finding the bell in layout 14.** Selecting **Three-door packing room** alone leaves the service bell in place. With **Vanilla Task Enhancements → Shuffle goal sites** on, only a bell drawn for the office moves to the lower shelf on the north side of the packing room. The phone and ring box stay at their drawn locations. Once the task appears, hold **Tab** to check the location.

To restore the original map, return to the lobby and set **Restaurant expansion** to **Off**, then **Dining divider** to **Original layout**. If **Open kitchen** or **Gravity hall** is missing after **Random restaurant layout**, check that everyone installed all six plugins from this build.

### Two short challenges

With 2–4 players including one human chef, pick either challenge directly under **Match type**. You can leave both switches in **Roles & Tasks** on. Roles and task enhancements pause only when the challenge starts. Challenges skip room expansions, experimental layouts and the divider. When you select **Original restaurant** again, your roles, tasks and divider settings still apply. Select an expansion again if you want one.

- **Remix challenge.** Choose a regular or holiday restaurant. Under **Room layout**, choose Staggered kitchens, Side-by-side kitchens, Opposite kitchens, Staggered stockrooms, Double Loop or Rat Passage. **Random** draws from the first five only. Both sides can use the middle door in Double Loop. Only rats fit through the central opening in Rat Passage. Ring the service bell repeatedly and press the alarm when the timer shows the target digit.
  - Press **Tab** to check the four room labels. With two kitchens, find **East kitchen** or **West kitchen** first, then check which wall the clue names. In **Staggered stockrooms**, the map marks **SE office**, **NW office**, **NE stockroom** and **SW stockroom**. Follow the bell clue to the southeast office coffee table or northeast stockroom shelf. The alarm is on the south wall of the southwest stockroom.
- **Custom map challenge.** Under **Room map**, choose Generated, Quayside, Twin Locks, Switchback or Host drawing. Ring the service bell repeatedly and overflow the sink. The three named maps are built in.

**Host drawing.** Open `RatLab-Docs/room-editor.html` from the full package. Draw a map or import a supported Tiled `.tmj` template. Check the routes, then select **导出 Practice.room**.

You can also use the `Practice.room` file from `examples/TwinTurns` or `examples/CageFork` in the source repository. These two examples are separate from the multiplayer ZIP.

Only the host needs the file. Under the folder containing `Rat Game.exe`, create any missing folders, back up your previous map and save the file here.

`BepInEx/config/RatLab/Layouts/Practice.room`

Choose **Custom map challenge → Room map → Host drawing**. The host reads a valid UTF-8 layout of up to 1,024 bytes once at the start. Guests receive it in memory. Replacing the file takes effect next round.

A missing or invalid file, unsupported player count or theme, or incomplete map confirmation keeps everyone in the original restaurant. The host’s saved roles and tasks follow the usual version checks. If the map fails to load after confirmation, the group returns to the lobby.

Rounds with an expansion, an experimental layout, a divider or a challenge lock out late joins and do not unlock achievements or hats. Wait for the host to return to the lobby to join. Use `RatLab-Docs/remix-paths.html` in the full map package to compare remix routes.

## Versus Roles

Open **F8 → Roles & Tasks**. Go straight to **Rat Roles** or **Chef Styles** and select a name to edit its values. The switch on the right includes it in the draw. **Reset this page** on either list selects every entry on that page. Open an individual role to reset its numbers. Open **Versus Roles** for the skilled rat cap and **Chef Utilities**. The latter covers carrying speed, cage hunger, holding your breath and moving the empty cage.

Open **Chef Utilities → Base cooldowns** to set a cooldown for each range of starting rat counts. Upgrading keeps your saved values. **Reset this page** restores seven settings on **Chef Utilities** and three on **Base cooldowns**. Each page leaves the other unchanged. To restore all ten, reset both pages.

An 8-second tip at the top of the screen shows your role, controls and what to do. Keep playing without confirming it. The tip updates if you change bindings or devices and hides while you view the task list. Chefs see it after choosing a style. Recruited Moles get a new tip when they switch sides.

Up to three rats receive a special role by default. On **Versus Roles**, set **Skilled rat cap** (0–11) or enable **Roles for all** to ignore the cap. With the 11 default roles and at least three rats, the default cap gives you one Vanguard, one Ranger and one Support. To play all 11 rat roles at once, bring at least 11 rats and one chef. Enable all rat roles and set the cap to 11.

With **Roles for all**, the game still draws only from enabled, eligible roles without repeats until it has assigned every available role. Only Scout, Trickster and Glider may repeat. A lone rat cannot be a Puppeteer or Magician. Extra rats remain ordinary if no enabled role can repeat. The lobby shows a preview for the current group. Final assignments happen at the start.

**Apply balance (12 values)** resets the Gambler’s guess time limit to **6 seconds**, the Scout refill delay, four Echo timings (warning, listening, mark and root), Glider drain and descent, all three Medium values and Warden’s robot chef duration. The other 55 synced values stay unchanged, including all three base cooldowns, Gambler’s selection range and guess cooldown. The host’s Warden alert delay also stays unchanged.

The guide lists 136 room rules. Roles & Tasks has 128, Room & Rescue has 3 and Maps & Rooms has 5. The 54 entries under **Rat Roles** include 15 `[Tarot]` draw chances. The host sets these separately. Of the 68 skill settings, 67 still sync at the start of role rounds. Set **Rat Roles → Brawler → Presses to escape** to an even number from 2 to 30. The default is 10 presses, or 5 tugs.

The host also sets **Chef Styles → Warden → Time to alert (s)**. It defaults to 0.6 seconds. Adjust it in 0.1-second steps between 0.2 and 2.0 seconds for the next round.

Under **Rat Roles → Trickster**, **Decoy duration** and **Sprint boost** each default to 3 seconds. Under **Chef Styles → Hunter**, **Hunt duration** defaults to 20 seconds, **Trail speed** to 25% and **Drain per rat** to 15%.

### Selected skill settings and defaults

The host can adjust these defaults for the next round. Installing the full package preserves existing settings.

| Role or style | Defaults |
| --- | --- |
| Tarot Reader | Card draw cooldown is 30 s (range 10–120). |
| Gambler | Rat selection range is 6 m (range 2–12). Guess time limit defaults to 6 s (range 2–10), followed by 2 s to catch the rat if you lift the right bowl. Guess cooldown is 30 s (range 15–120). |
| Wisp | Visibility at rest is 10%. Full visibility starts at 1.5 m/s. |
| Phantom | Fading out and reappearing take 1.5 s each. Fading out causes no slowdown. Full invisibility grants a 30% boost. Reappearing slows you by up to 65%, followed by a 1 s burst that peaks at +50%. Cooldown is 8 s. |
| Gunslinger | A duel lasts 10 s with 3 shots. A hit earns 2 regular bullets. Losing stuns the chef for 3 s. Gun recall has a separate 90 s cooldown. |
| Exiler | The challenge lasts up to 30 s. Each mistake costs 20% Fullness. |
| Shepherd | **Teleport window after ping (s)** defaults to 3 (range 1–10). Each 10% Fullness worth of food reduces the Mole’s ping cooldown by 1 s. **Speed to ping, hands free (%)** defaults to 25%. |
| Echo | Warn for 0.5 s and listen for up to 2.5 s. Strike again from the first footstep until 6 s after listening was due to end. The second strike warns for 0.4 s, roots for 1.2 s and adds 5 s to cooldown. |
| Hunter | Readings repeat at 3 s intervals. Each marker lasts 1.5 s. |
| Warden | The robot chef patrols at 1.6 m/s and chases at 2.8 m/s. |

The skill bar shows your rat role or chef style on the left and your current action or status on the right. Use the task book and the regular to-do list for task progress. The lower-left area shows ongoing effects. A short warning appears when a Hunt first increases your own costs. While held or sprinting without spending stamina, you see only the extra Fullness drain.

## Rat roles

Most skills use **Taunt** (F or D-pad Right). Follow on-screen prompts for custom bindings. Times below are defaults.

- **Trickster** — On the ground with empty hands, tap **Taunt** to create up to six decoys around you for 3 seconds. In each pair, one turns with you and the other turns the opposite way. They copy your stops, sprints and jumps. Strafe and double back to weave through them.
  - A wall or ledge can block individual decoys. Decoys stay upright in first-person view. If you are stunned, all of them disappear. The chef can grab only the real rat. You keep your own view and cannot swap places with a decoy.
  - **Under a bowl.** Use **E** to hide under an empty upside-down bowl. Once grounded, tap **F** for up to six matching decoy bowls. The real bowl stays over you. The copies follow your movement, have no collision and cannot be picked up or entered. A blocked copy disappears on its own. Leaving or switching bowls, having the chef lift yours, being stunned or being caged ends the group. Both types of decoy share the 30-second cooldown and 3-second sprint boost.
  - Once the skill starts, you gain 35% more sprint acceleration for 3 seconds while empty-handed and with stamina left. Sprinting still costs stamina. If you run out, release **Sprint** and press it again once you recover some stamina. Cooldown is 30 seconds.
- **Brawler** — While free, tap **Taunt** for 4 seconds of sprinting without spending stamina. Save it if you might need to escape. During a single grab, 10 valid presses by default let you break free and trigger the same burst. Both actions share a 45-second cooldown. After escaping, you have 0.5 seconds of protection. The chef can still move but cannot grab for 1.25 seconds. The chef is immune to another Brawler escape for 10 seconds.
- **Puppeteer** — With empty hands and no timed action in progress, press **F** to disguise yourself. By default, you need more than 5% Fullness. A successful disguise costs 5 percentage points, drains an extra point per second and starts a shared 20-second cooldown. Press **F** again to remove it.
  - **Wear an item.** Aim at an unclaimed item within pickup range that both rats and chefs can hold, such as cheese, a tomato, a poison bottle or a bullet. Wait for **Wear item**. A valid item takes priority over nearby rats. If someone takes the item before the host confirms your choice, no Fullness is spent, no cooldown starts and nearby rats are unaffected. The ring, reserved sign and paper balls cannot be worn.
  - The camera switches to third person. You can move but cannot eat, throw, pick up items, unlock the cage or enter a bowl. Press **F** to drop the item at your feet. If the chef grabs you with empty hands, they take that exact item and you get away.
  - **Use a rat or corpse.** Aim away from items and press **F** near an eligible teammate or corpse within 0.75 m. A living stand-in drops its item. An eligible Mole or stunned teammate can serve as a stand-in. Carrying a stunned rat leaves injuries and the stun timer unchanged. Start once both of you are out of pipes and bowls. You can still interact, eat, enter pipes and hide under a bowl. With no eligible target, the original **Taunt** prompt stays at the lower right.
  - **Escape boost.** Gain **35% horizontal acceleration for 2 seconds** when the chef takes your item, grabs your stand-in or lifts the bowl you are hiding under. A rat stand-in stays with you after the bowl is lifted. If the chef puts down the bowl and grabs the stand-in, the 2 seconds start over. Pressing **F** under a bowl removes the rat disguise and makes you exit. Leaving or cancelling on your own gives no new boost. Neither does dropping the item because of a Magician swap or **The Tower**.
- **Tarot Reader** — Draw with empty hands while awake and between timed actions, even in the cage. Tap **Taunt** (F or D-pad Right) to draw for yourself. To draw for a living teammate, aim at them within 0.75 m with a clear path. Check their name before pressing. If they move out of range, the draw fails. A successful draw starts a 30-second cooldown. A living Mole can receive a card, share Fullness and be affected by team cards.
  - All rats and ghosts, including the Mole, see the card and the names of the reader and recipient. The chef cannot see the card.
  - The host sets **F8 → Roles & Tasks → Rat Roles → Tarot Reader → Draw chances** before the round. Guests can view the settings. All three pages share 100%. Editing a card fixes its percentage. Automatic cards divide the rest in their usual ratios. The last automatic card takes the balance. **Reset all chances** restores the defaults. **Apply balance (12 values)** leaves card chances unchanged.
  - In the `[Tarot]` section of `ratlab.advanced.cfg`, use `-1` for automatic or `0`–`100` for a fixed percentage. Invalid totals use the defaults. A card set to 0% cannot be drawn, but **The Fool** can still show its face.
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
  - **The World** completes one random revealed task, removes one restaurant star and credits the recipient. The game draws again during Goal lock or while a completed task awaits scoring.
  - In a normal draw, **The Fool** can appear only on the first attempt. It briefly shows one of the other 14 cards, each equally likely, before revealing itself. The displayed card has no effect.
  - **One chance to revive yourself.** If you are the Tarot Reader on your first actual death of the round, press **F** once as a ghost. **The Angel** revives you at your ghost’s current position without using the revive circle. Your chance is the host’s first-draw chance for **The Angel**, **2%** by default. Otherwise you get **The Fool**. Reviving another way first ends this opportunity.
- **Scout** — **Vigilance** is automatic when you are conscious and free outside the cage. At least two points on your body must be visible and unobstructed in the human chef’s actual camera view. The edge of your screen toward the chef glows. Top means ahead and bottom means behind. The glow costs no reserve.
  - In multiplayer the host relays the chef’s sight report. The glow fades if the chef loses sight of you, becomes fully invisible or stops sending fresh reports. Network delay may affect the timing.
  - Tap **Taunt** to see the chef through walls, even while the Phantom is invisible, and mark the nearest revealed, unfinished goal. Tap again to stop. You start with 4 seconds of reserve. Each scan costs at least 1.5 seconds. With 1.5 seconds left you can scan again immediately.
  - Refilling starts 6 seconds after your last scan ends. Each 6 seconds of refilling restores 1 second of reserve. Two half-second scans leave 1 second in reserve, so you can scan again after 9 seconds. Starting from empty takes 15 seconds.
- **Glider** — With empty hands, walk into a wall to climb and tap **Jump** to push off. Hold **Jump** while falling to glide. Look down to dive, look up or pull back to climb, and hold **Sprint** for speed. Dive to recover from a stall. Release **Jump** to fold your wings.
- **Wisp** — Slow down to fade. All teammates and the chef see the same visibility level. Check **Visibility** at the lower left. It settles at 10% when still and reaches 100% at 1.5 m/s. Stand still on the ground and hold **Sprint** (Left Shift or RT) to spend stamina and reach 0%. Releasing Sprint, moving or running out of stamina restores speed-based visibility. Carried items stay visible. Footsteps, detection and grabs still work.
  - While opening the cage, waking a teammate or treating injuries, your minimum visibility is the square root of rescue progress. At one quarter, you are at least 50% visible. At halfway, the minimum is about 70.7%, so the display reads at least 71%. Other timed actions such as eating or pushing a bottle reveal you immediately. When the action ends, you can fade again.
  - Fading stops while held, caged, stunned, dead, used as a Puppeteer disguise, in a container, in a pipe or in a duel. You can still struggle when conscious and held.
- **Wildcard** — Switch skills every 30 seconds. Wisp and Tarot Reader can appear if enabled and no one started with that role. Some turns have no skill. Switching skills or reviving preserves cooldowns and remaining reserves.
- **Medium** — With empty hands, tap **Taunt** (F) to leave your body, even in the cage. Your own body is purple. Eligible corpses glow teal through walls. Move within 0.75 m with a clear path and tap **F** to return or possess a corpse. Your own body takes priority. Possession or timeout kills your original body. Changing bodies while alive preserves your current Fullness, reserve and cage count. You start with 16 seconds by default. Each use requires 4 seconds to start and costs at least 3 seconds. Refilling starts immediately on return or possession, restoring 1 second every 3 seconds. With **4 seconds or more** left you can leave again immediately. With 3 seconds left, wait 3 seconds.
  - **Second life.** If you are a Medium at your first death of the round, wait until you control the ghost. Fly within **0.75 m** of another rat’s unoccupied teal corpse with a clear path, then press **F**. You cannot use your own corpse. You return there with a new rat’s starting Fullness. You spend no spirit reserve and the revive circle keeps all its remaining uses.
  - Reviving at the circle or through **The Angel** first uses up this one chance. If you die a second time, you cannot use **Second life** again. Returning to your living body or changing bodies while alive preserves the chance. Dying when your spirit reserve runs out counts as a death. A Wildcard must have the Medium skill at the first death.
- **Shaman** — While free, call lightning across the map to make the chef drop what they're holding. A chef in a duel is unaffected.
- **Magician** — Spend 15% Fullness to swap with a random teammate, even while caught, caged or carrying an item. An eligible Mole can be chosen. Rats in a duel cannot. Both rats drop any items at their own starting spots before they move. If the swap fails, you keep your items and Fullness.

In the cage, Medium, Magician and Tarot Reader can use their skills. Wildcard follows the current skill.

### Cage hunger multiplier

This switch is on by default under **Chef Utilities** (`[Match] CageHunger`). It applies in Versus Roles with a human chef. Cage deliveries are counted separately for each player and each life. Fullness drains at **2×, 4×, then 6×** while caged by the chef, capped at 6×. A Medium’s living body still counts in spirit form. The same cage drain applies to the Mole. Hunt affects rats outside the cage only.

While the door stays closed, picking up and returning the same rat counts as one cage stay. Fullness drains at the normal rate while held. The previous multiplier resumes when the rat goes back in. Opening the door alone does not end the multiplier. Leaving the cage restores normal drain without refunding Fullness. Going in or out does not reset the original 30-second grace period at zero Fullness.

Walking into the cage or swapping in through a Magician adds no capture or multiplier. If you return through the circle, **The Angel** or the Medium’s **Second life**, only your own count resets. Your next cage stay starts at **2×**. Returning to your living body or changing bodies while alive keeps the count. A different body does not inherit the previous stay’s multiplier.

### Struggling while held

With **Versus Roles** on, any conscious living rat you control can struggle when held by a human chef. This includes ordinary rats, Moles and Wildcards. A stunned rat, corpse or a body left behind by a Medium cannot struggle.

- Ordinary rats see **Tap F twice to struggle**. Tap **Taunt** twice (F or D-pad Right by default). The rescue bar near the bottom center fills halfway on the first press and all the way on the second. Each pair tugs the chef left or right at random and turns their view. The pull eases off and the chef can steer back. Ordinary rats can slow the escort but cannot pull free.
- You can pause between taps. Holding the button does not repeat. Allow at least 0.2 seconds between tugs. If the second press comes too soon, the bar stays half full. Tap again a little later.
- A Magician who can **Swap** uses that skill first. If it is on cooldown or there is no eligible teammate, you can still struggle. Being released, swapping, changing skills or switching sides resets progress.
- **Brawlers** see how many more valid presses they need when the skill is ready and the chef has no immunity. For example, **Escape 6/10** means four more valid presses. By default, fill the bar five times during the same grab. You break free and get a 4-second burst. During cooldown or chef immunity, you can still tug. Those taps do not count toward escape. A pair started during cooldown counts as a regular tug even if the skill becomes ready before the second tap.

## Chef styles

All eight chef styles start on. At the start, the chef has up to 8 seconds to choose from up to three eligible styles. Use the buttons shown on screen. Using your skill immediately or letting time run out keeps the first option. A one-rat round excludes Shepherd. Tap **Sprint** (Left Shift or RT) to use your skill. Gunslinger recalls the gun empty-handed and starts a duel with the gun in hand. Shepherd needs a rat to recruit or empty hands to teleport after a successful ping. The other six styles start empty-handed. **Use** defaults to E. F controls the flashlight.

- **Gambler** — With empty hands and no timed action in progress, tap **Sprint** (Left Shift or RT). You challenge one random rat in **Three Bowls**. The rat must be free, outside the cage and within 6 m horizontally, with a clear path to you. Rats in timed actions and the Mole are excluded. You do not need to aim. The rat drops its item in place. The two of you enter a small kitchen while everyone else keeps playing. The game’s voice settings stay the same. The 30-second cooldown starts when Three Bowls begins, regardless of rat count. If no rat qualifies, the skill stays ready.
  - **Entry.** The rat sees “The Gambler picked you. Don’t give away your bowl.” Setup takes up to **5 seconds** and does not count toward the choice timer.
  - **Rat.** Only you see your bowl number. Moving under the bowl gives away your position. If you’re still holding a direction as you enter, a prompt asks you to release the keys or center the stick. Move again to push the bowl. Once uncovered, you can run immediately.
  - **Chef.** Once both players are ready, you have 6 seconds by default to walk up to one bowl, aim and tap **Use** (E). You can lift only one bowl. If the rat is underneath, you put the bowl down automatically. Release **Use**, aim at the rat and tap **Use** again within **2 seconds** of putting the bowl down.
  - Catch the rat to return to the restaurant carrying it. Lift an empty bowl, run out of time or miss the catch and you both return to your starting positions with empty hands.
- **Echo** — Tap **Sprint** to warn all free rats for 0.5 seconds by default. Then listen for 2.5 seconds. You get one marker for each warned rat you hear moving on the ground. It shows where you first heard that rat.
  - As soon as you hear the first rat, you can tap **Sprint** again with empty hands. Striking early stops listening. You can also keep listening and strike up to 6 seconds after the original listening period ends. Only rats heard before the second strike get the warning. After 0.4 seconds, those still detectable are rooted for 1.2 seconds and you see their new positions. Each marker stays in place for 1.5 seconds by default.
  - **As a rat**, you can move during the first warning. Stop before listening starts and stay still until it ends. If the chef has already heard you, stopping won’t save you from the second strike. Hide in a container before it lands. A new body after a revive is safe. While rooted you can still turn, fall and use nearby objects, but you can’t walk or jump.
- **Warden** — Tap **Sprint** with empty hands to deploy a robot chef for 10 seconds by default. It patrols and chases free rats it sees up to 10 m ahead. It can hold one rat per deployment. Both chefs make footstep and heartbeat sounds. You can pick up an item or grab a rat while the robot stays active.
  - **As a rat**, break line of sight to reset the timer. After watching the same rat for 0.6 seconds by default, the robot must get within reach to grab it. The rat drops its item. The robot stops and alerts the Warden once, marking its own position. The original timer keeps running. The robot lets go on expiry and never cages the rat.
  - **As the Warden**, approach empty-handed, aim at the held rat and press **Use** to take it. Or tap **Sprint** again with empty hands to return to the robot. It stops searching during the 0.8-second windup. If the robot still holds the rat when you land, you take it automatically without pressing **Use**. Picking up an item or a blocked landing spot cancels the return.
- **Phantom** — Tap **Sprint** with empty hands to fade out over 1.5 seconds. Tap **Sprint** or **Use** to reappear over 1.5 seconds. Two bell sounds mark your location as you fade out and three as you return. They add no camera shake. Footsteps, heartbeat and chase music sound normally during both transitions. Only full invisibility silences them. An active Scout can still see you.
  - You keep your normal pace while fading out and gain a 30% boost when fully invisible. As you reappear, you slow to a minimum of 35% of normal (a 65% reduction). Once fully visible, you get a 1-second burst that peaks at +50%. Press **Use** again to grab. The cooldown starts when you finish reappearing. It defaults to 8 seconds and can be set from 0 to 90 seconds under **Chef Styles → Phantom**.
- **Shepherd** — While holding a conscious rat, tap **Sprint** to recruit it as your **Mole**. You keep holding the rat. Press **Use** (default **E**) to release it. Every recruitment requires another connected rat who can act freely outside the cage. The current Mole counts if they meet this requirement. Only one Mole can serve at a time.
  - **Teleport to a ping.** After a successful ping, tap **Sprint** empty-handed within 3 seconds by default. You can teleport once. The game checks the nearest ping first, then tries the next if the landing area is blocked. You land facing the selected ping. The Mole stays put and keeps any carried item.
  - If no spot is safe, try again before the original window closes. A marker can outlast the teleport window.
  - **Follow a ping.** With empty hands, face an active ping and move toward it on the ground. Walking and crouch-walking acceleration increase by 25%. The marker stays where the rat was seen. Multiple markers do not stack. The boost ends if you stop, move sideways, back up, leave the ground, pick something up or let the marker expire.
  - **Replace a Mole.** Hold a different conscious rat and tap **Sprint**. The new Mole stays in your hands and inherits the remaining ping cooldown. Press **E** to let them go. The old pings can no longer be used to teleport. The former Mole returns to the rat team with their original role and its remaining cooldown.
  - **If the Mole dies**, the Shepherd gets a notice. The ping cooldown resets immediately and any pending teleport ends. A disconnect or stun does not count as death. If the Mole revives before being replaced, they keep the role.
  - **As the Mole**, you win or lose with the chef. You can still be caged, get hurt, go hungry and die. While free outside the cage, press **Taunt** (F or D-pad Right) to ping visible free rats. You and the Shepherd see fixed markers for the longest of three durations — 3 seconds, **Teleport window after ping (s)** or Echo’s **Echo mark time (s)**. You also see their names. In tight spaces, only the direction icon may fit. A miss shows “No rats in sight” and still starts the cooldown.
  - **Eat to ping sooner.** Each 10% of Fullness a food normally restores cuts 1 second off the current ping cooldown. A 50% meal saves up to 5 seconds, even when you are full. Finish the food to get the benefit. Extra time never carries over.
- **Hunter** — Tap **Sprint** to start a Hunt lasting 20 seconds by default. Follow fresh pawprints with empty hands for a base acceleration boost of 25% by default. You can look straight ahead as you run. Crossing tracks, running against them or carrying something gives no trail boost. You can still grab any rat.
  - **Analyze track.** With empty hands, move close to a visible pawprint and aim near it. When **Analyze track** appears, tap **Use** (E by default). Follow the prompt if you changed your controls or use a gamepad. If you see an object prompt, aim away from that object. Walls block prints. If you miss or the rat is already hiding, try again. You get one successful analysis per Hunt.
  - Only the chef sees the prints and markers. The first marker shows where the rat that left the print is **now**, even if it has rounded a corner. You get two more readings 3 and 6 seconds later. Each marker stays in place for about 1.5 seconds as the rat moves on. All readings stop when Hunt ends.
  - As the rat, you can avoid an individual reading by hiding in a container or entering a pipe. A stun also skips that reading. The readings stop if you get caught, enter the cage, switch bodies, die or leave. The Hunter cannot analyze a second rat during that Hunt.

Hunt starts its cooldown when activated. Echo, Warden, Hunter, Exiler, the Gunslinger’s duel and the Mole’s ping use the opening rat count. The default base cooldown is 30 seconds for 1–7 rats, 26 for 8–11 and 22 for 12 or more. Using Echo’s second strike extends the original cooldown by 5 seconds even if it misses. Skipping it costs nothing extra.

During Hunt, the lower-left display shows the current number of live rats in the cage. With **0, 1, 2 or 3+** caged rats, tracks last **4, 7, 7.5 or 8 seconds** respectively. Having at least one caged rat adds 15 percentage points to trail acceleration, from 25% to 40% by default. With at least three caged, the Hunter’s footsteps, heartbeat and proximity music go silent. Rats can still see the chef. Letting rats out changes these effects immediately. A bell sounds near the chef when silence starts or ends. It neither counts toward the bell task nor triggers an alarm.

Starting Hunt with at least **two** caged rats cuts that cooldown by up to 25%. The game tries to leave 4 seconds after Hunt ends without extending a shorter cooldown. At default settings, the three cooldowns change from 30, 26 and 22 seconds to 24, 24 and 22. Later rescues do not change the active cooldown.

By default, each caged rat adds 15% to hunger drain and sprint cost for free rats during Hunt, up to 45%. The Mole doesn’t count toward Hunt bonuses and is exempt from this drain. At three or more, a sprint that normally costs 20% stamina per second costs 29%. For an injured rat, it costs 32%. Rat speed stays the same.

### Gunslinger

**Get the gun.** When you select Gunslinger, the game tries to give you the restaurant’s only gun. Any regular bullets already loaded stay in the gun.

**Recall the gun in multiplayer.** With empty hands, tap **Left Shift** or **RT**. The original gun returns with its regular bullets. You cannot recall it while someone else holds it, while carrying an item or a rat, during a timed interaction or duel, or while stunned after losing a duel.

Only a successful recall starts the separate **90-second cooldown**. The host can set it to **30–180 seconds** under **F8 → Roles & Tasks → Chef Styles → Gunslinger → Gun recall cooldown (s)**. Duel cooldown is independent.

**Load in the restaurant.** Aim the gun at a loose bullet on the floor and follow the reload prompt.

**Start a duel.** Hold the gun, even if empty. Aim at a free rat player and tap **Sprint** once (Left Shift or RT by default). A small ring appears around your crosshair when you can select a target. The center takes priority. At close range you can aim up to 2° off target. Aim more precisely at a distance. Walls block selection. Neither player can be in a timed interaction. Missing costs no cooldown. The cooldown starts when the duel begins. Wait for the cooldown and the result message to end before challenging again.

Both players leave a still, translucent image where they stood. Others can pass through the images but cannot interact with them. The rat drops its carried item at that spot. Everyone else keeps playing in the restaurant. In the duel room both players keep control of their characters. Neither can use role abilities.

- **Chef** — Press **Fire** (left mouse button or Y/△ by default). By default you have **10 seconds and 3 shots**. Aim precisely. Shots follow the center of your crosshair. These shots never use your regular bullets. Unused duel shots expire.
- **Rat** — You run at 3 m/s. Slip under the long prep table in the center or double back around the barrels and stacked crates on either side. Dodge every shot or run out the clock to win.

A hit, even on the last shot, sends both players back alive to their original spots. The chef earns **2 regular bullets**. They load directly into the gun if held. Duel hits do not kill rats or count toward kill achievements.

If all shots miss or time runs out, both players return immediately. The chef **drops the gun and is stunned** for 3 seconds by default. The gun keeps its regular bullets. The chef earns no extra bullet. A disconnect, a change of body or loss of the gun cancels the duel. No bullet or stun is applied, and the cooldown keeps running.

### Exiler

With empty hands, aim near a free rat player and tap **Sprint** (Left Shift or RT). The same small targeting ring appears when you can select a rat. Aim within 2° up close and closer to the center at a distance. Walls block selection. Missing costs no cooldown. The chef keeps playing in the restaurant. By default, each banishment gives the rat up to **30 seconds** in one of two equally likely challenges.

- **Gap Jump** — Press **Jump** (Space by default) to pass between the two ropes. Each collision counts as a mistake.
- **Direction Challenge** — Release all movement keys or let the stick return to center between inputs. You can then enter the next direction immediately. In **Memory**, watch the sequence and repeat it after it disappears. In **Tempo**, follow each direction as it appears. Wrong inputs and missed beats count as mistakes.

You return after clearing the challenge, running out of time or making **three mistakes**. A timeout in Direction Challenge adds one mistake. Gap Jump only counts rope collisions. With default settings, each mistake costs **20% Fullness**, up to 60%, even if you finish.

If you clear the trial, only the Exiler gets the message **The rat is back.** It gives no location. If you make three mistakes or time runs out after you enter, the Exiler sees a fixed **3-second marker** at your return point. The remaining cooldown for this banishment is halved. With 12 seconds left, the Exiler now waits 6. If the skill is already ready, the next use still costs the full cooldown. You return without a stun. An interruption gives no marker or cooldown reduction.

### Chef Utilities

- **Carry speed boost** starts on. With 6–7, 8–11 or 12+ rats at the start, carrying a rat gives a 15%, 25% or 35% boost respectively. Carrying an item does not grant this bonus.
- **Hold breath** starts on. Go prone with empty hands (C or L3) for 0.6 seconds to hide your heartbeat for up to 5 seconds. Standing up, picking something up or using your main skill ends the effect. The default cooldown is 20 seconds. Go prone again to restart it.
- **Move empty cage** starts on in Versus Roles, including when an older preset lacks `[Match] MoveEmptyCage`. An existing off setting stays off. The host can change it under **F8 → Roles & Tasks → Versus Roles → Chef Utilities**. When enabled, a reminder appears in the lower left during the chef’s role intro. Approach a closed, empty cage with empty hands. Aim at the door or the cage body. Hold **Use** (E by default) for 0.8 seconds. The lower-right prompt follows your current binding. Other regular interactions take priority. Releasing the key or looking away cancels the move.
  - If the bar fills and no spot is available, keep aiming at the cage. Only the chef sees “No open spot. Release and try again.” in the lower left. There’s no cooldown for this attempt. Release **Use**, then hold it again for 0.8 seconds to retry.
  - A successful move marks the new cage location and starts a 60-second cooldown by default. If a guest sees the notice before the cage moves on their screen, the minimap updates when the new position arrives. The notice appears only once.

## Cage timing check

Open **F8 → Roles & Tasks → Versus Roles → Cage timing check**. It starts on and requires matching Advanced reports from everyone. **Traps & injuries** is a separate switch. Task enhancements alone won’t enable the check.

Aim at the cage door and hold **E**. The check appears at **40% progress**. About **0.35 seconds before the check appears**, only the rat opening the cage hears the game’s exclamation sound once. This cue does not alert the chef. Keep holding **E** and wait for the marker to enter the **0.3-second** green zone before tapping **C**. Follow the prompt if you use a gamepad or changed your bindings. A miss alerts the chef to the cage’s location. You keep your progress. Faster rescue can leave too little time for the check, in which case it’s skipped. Eating and waking a teammate require no timing input.

## Traps & injuries

Open **F8 → Roles & Tasks → Versus Roles → Traps & injuries**. This setting is on by default and only applies in role rounds. Turn it off to use the original traps and stuns. Teammates can still wake you early, and waking up on your own leaves no injury.

With this setting on, any stun leaves you injured. You can get stunned by stepping on a trap, touching a faulty outlet, cutting the wrong wire, mistiming the alarm button or falling from a height. A trap going off while you’re already stunned won’t injure you again.

The fryer and microwave still drain health. If you get out alive, your health regenerates as usual. Losing health alone doesn’t cause an injury, and neither does Echo’s brief root.

- **Escape a ground trap.** After you wake, follow four direction prompts. Release the key or center the stick between inputs. A wrong input leaves the same prompt in place. The trap opens 30 seconds after you first wake. A second stun won’t extend the timer. A chef picking you up also releases you.
- **Free or wake a teammate.** Aim with empty hands and hold **Use** (default **E**) for **4 seconds** to release a trapped rat or **1 second** to wake an untrapped rat. The injury remains in either case.
- **Treat an injury.** Once awake and free, stand still with empty hands and aim away from other interactions. Check the bottom right for the key. Hold **Secondary Use** (default **Q**) for **8 seconds** to bandage yourself. An empty-handed teammate can aim at you and hold **Use** for **4 seconds**. The bottom left shows progress. Pausing and switching helpers keep that progress. If you stop halfway, a teammate needs only 2 seconds to finish.
- **Check your timing.** Releasing a ground trap and treating an injury each get one check at **40% progress**. Only the rat disarming the trap, bandaging themselves or treating a teammate hears the exclamation sound once, about **0.35 seconds before the check appears**. The cue does not alert the chef. Keep holding **E** or **Q** and wait for the marker to enter the **0.4-second** green zone before tapping **C**. A miss makes the injured rat squeak once without losing progress. A hit doesn’t speed up the action. Self-care and teammate treatment share one check, even if you switch helpers.
- **Moving while injured.** Walking won’t heal you. After 0.4 seconds of continuous movement on the ground outside the cage, you squeak at most once every 2 seconds. Stop moving to stay quiet. Sprinting costs an extra 15% on top of any Hunt penalty. Your speed stays the same.

**As the chef**, check the translucent trap preview, then press **Place** (right mouse button by default). Food that restores Fullness neither triggers the trap nor prevents a reset. Other loose items, such as paper balls, can still trigger it. The trap stays in place. An orange ring marks the spot for the chef for 3 seconds. Once the trap is clear, aim at it and press **Place** to reset it. You can do this empty-handed or while carrying a rat. You keep your grip. Press **Use** to put the rat down. Caging takes priority. You cannot reset traps while cloaked or holding an item. Resetting a trap does not heal the rat.

## Poisoned bait alert

Enable **Versus Roles → Poisoned bait alert** separately from **Traps & injuries**. It starts off. The first time a free rat outside the cage picks up a piece of poisoned food, only the chef hears an alert and sees the pickup spot. The marker stays there. Passing the food along, picking it up again or adding more poison won’t trigger another alert for that piece.

## Separate practice room

The v54 multiplayer ZIP does not include the solo practice room. Double-click `进入练习房.lnk` in the separate practice copy. When the restaurant loads, choose a category on the left and a lesson on the right. The v54 solo build has 78 lessons in 51 rows across 8 categories. Choose **H → Full restaurant → Page Down**, then **Glasswash passage**, **Open kitchen** or **Gravity hall**. Press **V** to switch sides. Choose **H → Rat roles → Page Down** for Tarot Reader, or **H → Chef skills → Page Down** for Gambler. In Tarot Reader practice, press **T** to pick a card and restart. Press **G** to move your teammate away or call them back. With **The Hanged Man** or **The Hierophant** selected, **Y** moves you and your teammate into or out of the cage together. During solo Three Bowls, press **T** to control the rat, use **WASD** to move the bowl and press **T** again to control the chef. In multiplayer each player controls their own character. The multiplayer draw settings do not affect these lessons.

In **Rat roles → Medium · Possession**, press **G** while alive and empty-handed to practice dying. Wait for the ghost, press **Y** to reach a teammate’s corpse, then **F** to return to life. Press **R** to restart.

Choose **Catch & rescue → Traps & rescue → Traps & first aid** to practice ground traps and treatment. Place a trap, press **G** to trigger it and **T** to switch roles. Try handing off treatment halfway. Placing a trap on the cage lock is a separate solo lesson. Multiplayer traps go on the ground.
For **Puppeteer · Item disguise**, press **G** to have the chef take the item. In **Trickster · Six Decoys**, press **Y** to hide under a bowl, then **F** to send out decoy bowls.

The menu paths and drills below apply to the original v43 practice copy, with **70 lessons in 9 categories**. Press **H** to browse them. **R** restarts the lesson. The practice HUD follows your game language and supports English and Simplified Chinese. For setup, see `extensions/Practice/README.md` in the source repository. Keep the practice plugin out of your Steam installation.

| Choose from the menu | What to try |
| --- | --- |
| **New modes → Gunslinger · Solo range** | A hit awards 2 regular bullets, used first. Restarting with **R** or leaving the drill removes unused rewards. After a loss, wait out the 3-second stun and tap **Left Shift** or **RT** empty-handed to recall the unheld gun. **R** resets the 90-second cooldown. Only multiplayer allows challenging a rat player. |
| **Chefs → Hunter** | Let the rat leave a trail. Tap **Left Shift** with empty hands. Move close to a visible pawprint and tap **Use** (E by default) when **Analyze track** appears. **G** cycles through 0–3 caged rats. **T** resets the target. |
| **v43 Chefs → Warden** | With empty hands, tap **Left Shift** to send out the robot chef. Watch it patrol, chase and alert. Empty your hands and tap again to return. **G** toggles movement. **Y** starts or exits the bait demonstration. |
| **Chefs → Echo** | Tap **Left Shift**, wait for the running rat’s marker, then press **G** to stop it. Once listening ends, tap **Left Shift** again. For the rat’s perspective, choose **Field drills → Dodge Echo**. |
| **Chefs → Shepherd** | Recruit with **Left Shift**. As the Mole, press **F** to ping. As the chef, tap **Left Shift** empty-handed to teleport near the closest usable ping. **G** switches sides. **T** resets the target. |
| **Rats** | Solo practice skips cage hunger and estimates **Scout** sight locally. In spirit form, press **Y** to prepare a corpse, then approach it and tap **F**. In **Puppeteer · Ally**, press **Y** to stun your partner and **F** to carry or release them. For **Trickster · Six Decoys**, tap **F** empty-handed on the ground. **G** cycles variants. |
| **New modes → Glider · Dive and Climb** | Press **Y** in solo practice to compare the new and previous flight controls. Multiplayer flight is unchanged. |
| **Catch & rescue → Struggle** | Tap **F** twice per tug. **G** switches between Brawler and an ordinary rat. **Y** toggles the chef’s grip. **V** switches to the chef’s view. |
| **Restaurant tasks** | Try the microwaves, toilets, PC or task locations. **T** switches targets or takes you back to the PC. |
| **Restaurant tasks → Last Four Digits** | Remember the last four digits on the note by the office lamp. Walk to the bar and hold **Tab** for the first six. Aim at each phone key and press **Use** to dial all ten digits, including any leading zero. A 4-second pause clears the input. **R** draws a new number. In multiplayer, read the note by the phone. |
| **Restaurant tasks → Bring the ring home** | Pick the sixth lesson. You start at the bar as a rat with no role skills. Jump onto the beer crate and sprint-jump to the back counter. Aim at the ring and press **Use** (**E** by default). Walk straight into an open tube to the nest. The connections can change each round. Keep holding the ring. When it enters the nest, the restaurant loses one star. Only one delivery counts. **R** restarts at the same spot. **G** switches to the other spot and restarts. In the kitchen, jump onto the trash bag, then the bin rim and the south counter. Only this lesson uses these two ring locations and reminds you to pick the ring back up if you drop it outside the nest. |
| **v43 Field drills → Traps & first aid** | Right-click to place a trap. **G** triggers it and **T** switches roles. As a teammate, hold **Use** for 1 second with empty hands. |
| **Field drills → Trap the cage lock** | Choose the sixth drill. As the chef, aim at the closed cage door and right-click when the trap preview appears. Press **T** to switch to the rescuer. Aim at the door, right-click to disarm the trap, then hold **Use** (**E** by default) to free all three rats. If you skip disarming, the trap stuns you at **25%** and resets the bar. Hold **Use** again when you wake up. This drill is solo only. |
| **v43 Full restaurant** | Press **H** to choose from **10 lessons across 9 layouts**. Wait for the restaurant to reload, then press **V** to switch roles. These individual routes use the v43 solo menu. In v54 multiplayer, layouts 12–17 keep the usual task draw. Layout 15 includes both the north office passage and Glasswash passage. Only solo practice uses the fixed task lists below. |
| **Pantry loop (test)** | The rat can slip under the kitchen shelf into the service pantry. The chef goes around through the office or main storage. |
| **North passage (test)** | Leave through the north door beside the office computer and turn right toward the dining room bookcase. Both sides can take this route. |
| **Kitchen south door (test)** | Press **Page Down** in **Full restaurant** and choose the first item. Walk from storage to the sink through the doorway, now 2 m farther west. Look for the hiding box by the serving hatch. |
| **Four-table shuffle (test)** | Choose the second item on page two. Hop from a chair onto the round table by the aisle near the north windows. Press **V** to try the aisles as chef. The reserved sign and cage may be elsewhere. |
| **Two rooms, four tables (test)** | Choose the third item on page two. The office and storage swap places and four tables move. Hack the computer or chew the wires first. The candles and then the reserved sign appear on your task list as you progress. Complete any three tasks to win. **R** keeps the same task order. |
| **Ring or wires?** | Choose the fourth item on page two. Lesson 10 uses the same layout as lesson 9. Only two tasks are visible at first. Go south to steal the ring from the office or west to chew the wires in storage. The candles and then the reserved sign appear as you progress. The ring and sign each cost the restaurant one star when delivered to the nest. Complete any three of the four tasks to win. |
| **New modes → Random exile** | Practice draws Lava Jump Rope or Memory & tempo. **R** draws again. Multiplayer Exiler still sends rats to Gap Jump or a Direction Challenge. |

To test a drawing, save the export as `Layouts/Practice.room` in the practice copy and choose **Extra rooms & maps → Your map**. To play it with friends, the host also needs the file under `BepInEx/config/RatLab/Layouts/` in the multiplayer installation.

## Troubleshooting and rollback

- **Missing menu or skills?** Check `BepInEx/LogOutput.log` for version 0.0.54 of each required plugin. Keep backup DLLs outside the plugins folder. Return to the lobby and check all reports before starting again.
- **Map unchanged?** Check the player count, theme, map plugin versions and the options below **Match type**. Check **Restaurant expansion** in the original restaurant. The divider row disappears for options 7–17. For **Host drawing**, check the host’s file as well.
- **Black screen or stuck interaction?** Save `BepInEx/LogOutput.log` and `Player.log` before restarting. Note who hosted, how many people were present, which map was selected and what happened immediately beforehand.
- **Rolling back to v41–v49?** Close the game. Move the v54 copy of `BepInEx/config/ratlab.rooms.cfg` outside the game folder and restore the matching older backup if you have one. The maximum `[Match] Room` value is 15 in v45–v49, 14 in v44, 13 in v43 and 11 in v41 and v42. At startup, those versions save larger values at their own maximum even if you changed **Match type**. Restore your v54 copy before launching v54 again.
- **Disable or roll back.** Close the game. Move all six Rat Lab plugins out of the game folder. Restore the previous version as a set, with its saved configuration if needed. Keep BepInEx and unrelated mods. Removing Rat Lab does not undo older standalone player-limit patches.

Testing is still pending for full lobbies and Steam sessions across different PCs.
