# Rat Lab v28 · Experimental quick start

Unofficial build for Rat Game on Steam · Windows x64 · Game Build 27255890 · Plugins 0.0.28

## Start a round with friends

1. Install the **same v28 package on every PC**. The four core plugins cover roles, duels and tasks. To include maps, use the six-plugin `RatLab-v28-WithMaps.zip` for a fresh setup or `RatLab-v28-WithMaps-Update.zip` to upgrade from v25, v26 or v27.
2. Start through Steam. The host creates a Versus lobby in the original restaurant with one human chef and invites everyone. Player counts include the host and chef.
3. In the lobby, press **F8 → Mod status**. Wait for all players to report. Under **Module details**, check that each player has all four core plugins at **0.0.28**. For maps, check the two map plugins as well. Guests can leave their own presets alone.
4. From **Module details**, select **Back to mod status**, then **Back to room rules**. For a short round with 2–4 players and six plugins, go straight to **Maps & Rooms → Match type**. Choose **Remix challenge** or **Custom map challenge**, pick a layout or map and skip to step 6.
5. For the original restaurant, open **Roles & Tasks**. Select a name on the left to see its settings. Use the switches on the right to enable **Versus Roles**, **Vanilla Task Enhancements**, or both. Both start off. With six plugins, choose **Maps & Rooms → Match type → Original restaurant**. The defaults are **Restaurant expansion → Off** and **Dining divider → Original layout**.
6. Press **F8** to leave settings. Start the round as usual and press **Tab** for revealed goals.

Select **Don't show again** on the opening tutorial to skip it next time. Clear **Options → Skip intro** to bring it back. Your role and controls still appear each round in Versus Roles.

### Try Trickster and Hunter with two players

In the original restaurant, turn on **Versus Roles**. Leave only **Trickster** enabled under **Rat Roles** and only **Hunter** under **Chef Styles**. Set **Skilled rat cap** to at least 1.

As the rat, tap **F** in an open space, run sideways and double back through your six decoys. As the chef, tap **Left Shift** or **RT** to start a Hunt. Aim at a visible pawprint and tap the same button again. You’ll see where the rat is now, then get fresh positions 3 and 6 seconds later. Both players need empty hands to use these skills.

### Try Scout and Echo

Switch the two roles to **Scout** and **Echo**. Have the chef face the Scout. Check which edge of the rat’s screen lights up. Then tap **Left Shift** or **RT** as the chef. As the rat, run during the warning but stop before listening begins. Stay still for the full 1.5 seconds. Next time, take a step during listening to give the chef a chance to use the second strike.

### Try a Gunslinger duel

One human chef and one rat player can duel in the original restaurant. The four core plugins include this mode. The host enables **F8 → Roles & Tasks → Versus Roles**, opens **Chef Styles** and turns on **Gunslinger**. It starts off. To go straight into a round as the Gunslinger, leave just that style enabled.

Hold the restaurant gun, aim at a rat player and tap **Left Shift** or **RT** once. An empty gun works. Both players enter the duel room together. The chef has **3 shots in 10 seconds**. The rat can run, jump and dodge behind cover. See [Gunslinger](#gunslinger) for controls and rewards.

### More options

- Under **Versus Roles**, turn on **Rat Roles → Wisp** or **Poisoned bait alert**. Both start off.
- **Traps & injuries** keeps your old **Enhanced traps** setting. Electric shocks, hard falls and other stuns now leave rats injured. Chefs can reset a triggered trap while carrying a rat.
- Under **Vanilla Task Enhancements → More tasks**, enable **Don't spill it**. To try it early, select it as your only extra task and turn on **Prioritize extra tasks**. Both switches start off. If drawn, close the bar taps at 85–100 marks.
- In **More tasks**, enable **Both faucets**. It starts off. Run the kitchen and restroom faucets together for a total of 8 seconds.
- In **Original restaurant**, set **Restaurant expansion** to **Service pantry**. You need to select it manually.

## Install or update

Close the game. Find the Steam folder containing `Rat Game.exe`. Back up your Rat Lab plugins and settings outside the game folder. Remove duplicate copies and legacy plugins such as `RatLab.dll` and `RatLab.Multiplayer.dll`. For v8 or earlier, move out all old Rat Lab plugins. Player limits from the former Multiplayer plugin do not migrate.

Extract **one** archive directly into the folder containing `Rat Game.exe`. The archive already contains the `BepInEx/plugins/` path. Select **Replace all** when prompted, even if the files on disk have newer timestamps.

| What you want | First install | Compatible BepInEx 5 Windows x64 installed |
| --- | --- | --- |
| All six, including maps | `RatLab-v28-WithMaps.zip` | `RatLab-v28-WithMaps-Update.zip` |
| Four core plugins only | `RatLab-v28.zip` | `RatLab-v28-Update.zip` |

The full packages include BepInEx 5.4.23.5 and `RatLab-Docs/`. Check that `winhttp.dll` is beside the executable. Updates change only the listed plugins and keep your loader, settings, other mods and existing guides. To refresh the guides, extract just `RatLab-Docs/` from the matching full ZIP.

Check for one copy of each required file under `BepInEx/plugins/`.

| Package | Files |
| --- | --- |
| Four core plugins | `RatLab.API.dll`, `RatLab.Config.dll`, `RatLab.QoL.dll`, `RatLab.Advanced.dll` |
| Six plugins | All four above plus `RatLab.MapLoader.dll` and `RatLab.Rooms.dll` |

If everyone already has the four plugins from this exact build, add its `RatLab-Maps.zip` to get just the two map plugins. To go back to four, remove both map plugins before updating. Single-module ZIPs do not include the loader.

For player limits and rescue options alone, only the host needs API, Config and QoL. Friends can use the unmodified game. The separate practice room is for solo use.

## Lobby controls and language

Set your own hosting defaults from **RAT LAB → Room rules** on the title screen. While waiting in a lobby, press **F8** or approach the **Mod settings** wall note in first person, aim at the text and press **Use** (E by default).

- **Hosts** edit rules for the next round. Changes save automatically. To change hosts, leave the room and have a friend create a new lobby.
- **Guests** see **Host rules (read-only)**. Browsing does not change their own settings. Go back one level at a time, press **F8** to exit, or click **×** as a guest.
- **Language** follows your game setting. Either Chinese setting uses Simplified Chinese for the mod. Other settings use English. With matching plugins, guests can read F8 page titles, notes, options and selected map names in their own language. For example, a Chinese host sees **技能鼠上限** and an English guest sees **Skilled rat cap**. Changing your language refreshes the text without waiting for the host to resend anything. The host still controls the values, switches and selections.
- **If you see the host’s language**, check the plugin versions. A missing or mismatched plugin keeps the host's wording for that plugin. A missing translation keeps the original wording for that row. Player names, plugin IDs and file paths stay unchanged. Players without the mod have no F8 panel. The offline catalog and editor are mainly in Chinese.
- **Mod status** compares reported modules with the host's list. Select **Module details**, then **Previous** or **Next** to check each person. **Not detected** means a report is missing. If you see **Waiting for host settings**, check the host's API version. A missing report does not prevent the base game from starting, but it can disable some features. Wait for everyone to report the same Advanced version before starting.

The lobby still uses `ratlab.lobby.3`. The gameplay and map channels have changed. Use v28 throughout the room. If settings never arrive, check that everyone installed API and Config from the same v28 package.

### Room & Rescue

**Player limit** includes the host. It starts at 16 and can be set from 2 to 32. The upper end is experimental. Map modes have their own limits. You cannot shrink a room below its current connected or Steam lobby membership.

Both rescue switches are off by default. In Versus, **Faster rescue** cuts cage opening time by 25%, with a 1-second minimum, when at least half the living rats and at least two are caged. **Sudoku rescue** opens an occupied cage for 5 seconds on the first solve each round. Solving it while the cage is empty uses that chance.

## Roles & Tasks

The following settings apply in the original restaurant, with or without an expansion or dining divider. Both short challenges pause these features for that round and keep your presets.

| Versus Roles | Vanilla Task Enhancements | Result |
| --- | --- | --- |
| Off | Off | Standard abilities and tasks. Room, rescue and map settings still apply separately. |
| On | Off | Rat roles, chef styles, utilities, **Traps & injuries** and poisoned bait alerts follow the host’s settings. The regular tasks and their locations stay unchanged. |
| Off | On | Enhanced tasks only, with no role abilities, injuries or trap upgrades. If a matching Advanced report is missing at the start, the original tasks remain. |
| On | On | Both sets of rules apply. Without matching reports from everyone, roles, site and circle shuffles, math puzzles and Goal lock still follow the host settings. Extra goals, cable shuffling, variable bottle weight and the missing safe digit stay off. |

**Missing a style?** The host can offer Gunslinger only if everyone reports the same Advanced version before the round starts. If it is the only enabled style and a report is missing or out of date, the chef gets no main skill. Other styles and rat roles keep their usual rules.

**Upgrading from before v25?** In `BepInEx/config/ratlab.advanced.cfg`, `[Match] Enabled` now controls roles. The first time an older file without `Tasks` loads, the new setting takes the saved value of `Enabled`. Both switches may be on after upgrading. From then on, they save independently. The gameplay channel is `ratlab.advanced.v28`.

**Reset this page** affects only the page you are viewing. On **Roles & Tasks**, it turns both switches off and preserves the settings inside. You can edit those settings before enabling either switch.

## Vanilla Task Enhancements

In **Roles & Tasks**, switch on **Vanilla Task Enhancements**, then select its name. **Shuffle goal sites**, **Shuffle revive circle** and **More tasks** start on. **Goal lock** starts off. To change just the puzzles, turn off **Versus Roles**, both shuffles, **More tasks** and **Goal lock**, then open **Task Variants**.

### Locations and clues

Press **Tab** to find the rooms for revealed goals. **Shuffle goal sites** moves the bell, phone and ring box as a set. The computer stays in the office. Select the setting name to adjust **Alarm and cable box**, **Coffee maker, TV and bottle**, and **Safe and code notes**. The pill and tape move with the equipment draw. Fixing the equipment also fixes the safe and notes. An eligible object can still stay in place. The full pool has 384 combinations of task locations in the same restaurant. The revive circle uses a separate draw.

Look for the alarm at the entrance or by the west bookcase in the dining room. The cable box can be in storage, at the bar or in the dining room. The wine bottle can be at the bar, on the kitchen island or between the two chairs at the east end of the long dining table. Bottle placement and weight have separate controls.

### Task Variants

**Mixed math puzzles** starts on. The other three options start off and require everyone to report the same Advanced version at the start. Resetting this page restores those four defaults.

- **Mixed math puzzles.** Aim at a digit on the office computer and press **Use** to wake it. Enter the missing number on the in-game keypad, then press **Use** on Enter. A wrong answer clears the input, raises an alert and keeps the same question. Each group of up to five questions samples addition, subtraction, multiplication, exact division and missing terms without repeating a type. Short groups include multiplication, plus division when there are at least two questions. For `6x7 = ?`, enter 42. For `42/7 = ?`, enter 6. For `?+9 = 14`, enter 5.
- **Shuffle cable positions.** The wires swap colors. Their paths, aiming points and controls stay the same. Bite them in the color order shown on the note. If the host sees **Cable shuffle failed**, this round uses the original wire colors. **Shuffle goal sites** controls the location of the box.
- **Vary bottle weight.** Aim at the bottle and hold **Use**. Release to let a teammate continue from the same progress. The speed stays fixed for that round. Pushing together does not double the speed. With this option off, use the Normal column below.
- **Missing safe digit.** On Easy, both notes hide the same digit, so one note shows all three remaining digits. On Medium or Hard, combine the two notes. Once the safe goal is revealed, open the full task book with **Tab**, or aim at the safe keypad as a rat, to see the four-digit sum. The short list omits the sum. If you see `3 ? 5 4` and a total of 18, the missing digit is 18 − 3 − 5 − 4 = 6. Enter `3654`. If there is no question mark, use the original code.

The base game's **goal difficulty** determines the problem count and base pushing time. Switch from recommended to custom game rules to choose the difficulty yourself.

| Difficulty | Computer questions | Normal | Slow | Very slow |
| --- | ---: | ---: | ---: | ---: |
| Easy | 3 | 10 s | 12.5 s | 15 s |
| Medium | 4 | 15 s | 18.75 s | 22.5 s |
| Hard | 6 | 20 s | 25 s | 30 s |

### Goal lock and extra goals

- **Goal lock** (off) — Finish a main goal to pause the others for 30 seconds by default (range 1–60). Upgrades keep existing settings. If you still see 15 seconds, change the duration to 30 in the lobby. A notice appears when the pause begins. Check the lower-left countdown or aim at a nearby paused objective to see the remaining time in its interaction prompt. The final goal counts immediately. Rescues, skills and revives still work.
- **More tasks** (on) — The default selection is **3/6**. **Both microwaves**, **Both toilets** and **Kitchen doors** start on. **Candles at two tables**, **Don't spill it** and **Both faucets** start off. Each has its own switch. Enabled tasks can appear when everyone reports the same Advanced version before the round starts. Turn them all off to keep the original goals. They replace existing slots, so the total stays the same. A round may include none, one or more. Check the task book and the regular to-do list. Each costs one star on completion and follows Goal lock. Opening a beer tap or faucet triggers the usual alert. For the other four tasks, both sides briefly see the location of the action when an alert sounds.
  - **Prioritize extra tasks** (off) — If neither opening goal is an extra task, the game picks a random eligible extra task for one of those spots. The tape, sleeping pill and safe always keep their places. If both spots are protected, extra tasks can still appear later. Priority does not count toward the six tasks or guarantee a specific one.
  - **Run both microwaves at once.** Shut the doors on the kitchen and storage microwaves and make sure their running times overlap. If both were running when the task appeared, restart one.
  - **Drop four paper balls into each toilet.** Deliver eight in total, in any order. Check the separate counts for the men’s and women’s restrooms. The host supplies missing paper balls at the start. Once the task is revealed, the host replaces any shortfall between the number still needed and the number in play. Carried paper counts as available. You can still deliver it while the host waits for a clear spot to place additional paper balls.
  - **Keep two kitchen doors ajar for 8 seconds.** Pick any two of the east, north and west doors. Keep the same pair slightly open for the full 8 seconds. Fully open doors do not count. If prompted, close doors until only one is ajar, then crack another open.
  - **Candles at two tables.** In the dining room, blow out one candle on a table for two and one on the long table. Go in either order or split up. At **1/2**, check the task book or the short list for the table you still need. The rat that blows out the second candle gets the credit. Both candles together cost one star.
    Each table type counts once. Wait until the task is revealed and unlocked. Candles at the revive circle do not count. This task is skipped if the original candle goal is already in play or either table type has fewer than two lit candles at the start.

### Don't spill it

Enable this under **Vanilla Task Enhancements → More tasks**. It can replace a main goal if all three taps are ready and the original keg-draining goal is absent. Once revealed, go to the bar and aim at the handles to open or close the taps. Opening a tap sounds an alert. **All three taps fill one cup. Each open tap adds 5 marks per second. Close all taps at 85–100 marks.** The task book and the short list show your progress. One tap takes 17 seconds to reach 85. If you start with several, close all but one as you approach the target.

- **Below 85** — Closing the last tap holds the amount for 2 seconds. You then lose 5 marks per second. Reopen a tap to top it up. Goal lock pauses both the flow and the 2-second grace period.
- **85–100** — Closing the last tap costs the restaurant one star. The rat who closes it scores. The chef can only close taps. If the chef closes the last one in range, the rat who opened that tap scores.
- **Above 100** — Closing all taps empties the cup. Up to 115, a rat can drink from a running tap first to remove up to 15 marks. The amount depends on how much more intoxicated you become. A fully drunk rat cannot help. The tap keeps running, so aim back up at the handle and close it quickly. Above 115 the cup spills. Close all taps before trying again.

### Both faucets

Once the task appears, turn on the faucets in the kitchen and the restroom. Split up or visit both rooms yourself. Only time with both faucets running counts. After **8 seconds in total**, both shut off automatically. The restaurant loses one star and the rat that last got both faucets running scores.

The chef can only turn faucets off. Closing either one pauses the timer. Press **Tab** to see which faucet to reopen. If you already have 3 seconds, you only need 5 more. Goal lock pauses the timer and prevents both sides from using the faucets.

This task cannot appear alongside either original sink or toilet goal, the sleeping pill or **Both toilets**. A gas leak also rules it out if the cage is in the kitchen or its location is unknown. These checks include the reserve goal.

## Maps & Rooms · Six plugins

Use the same six-plugin build on every PC. Start in the original restaurant in Versus with one human chef. In the lobby, check **F8 → Mod status**, then return to **Maps & Rooms**. Use the arrows to select **Match type**. The controls below change with the selected type. Guests follow the host. The map channel is `ratlab.rooms.7.0.0.28`.

### Original restaurant

Use **Restaurant expansion** and **Dining divider** independently or together. Both require 2–16 players, including one human chef, and the regular or holiday theme. To keep the original map, set **Restaurant expansion** to **Off** and **Dining divider** to **Original layout**.

**Restaurant expansion** adds a passage between the office and storage that both sides can use. Choose **Random** or one of six rooms.

- **Stockroom** and **Staff office** route you past shelves or desks.
- **Sorting room** lets rats slip under two rows of shelves. The chef can go around either side or cut between the shelves.
- **Rotated stockroom** and **Rotated office** turn the interior around while keeping the entrances in place.
- **Service pantry** — Select this one manually. Rats can slip through the wall and under the kitchen shelves. The chef can flank them from the office or storage.

**Random** still draws from the first five rooms. Upgrading keeps your previous expansion and divider settings.

**Dining divider** starts at **Original layout**. Choose **Kitchen side**, **Window side** or **Random** to add a divider between the two rows of dining tables. Rats can slip through a hole near the floor. The chef has to go around either end. To try the divider alone, leave **Restaurant expansion** off. **Random** always adds a divider and picks which end has the hole. Check the start-of-round message for the location.

Both map options keep the restaurant’s main goals and leave the service bell in place. **Shuffle goal sites** controls whether the bell moves. You can combine either or both map options with roles and task enhancements. If either switch in **Roles & Tasks** is on, everyone must report the same Advanced version for the map changes to load.

### Two short challenges

With 2–4 players including one human chef, pick either challenge directly under **Match type**. You can leave both switches in **Roles & Tasks** on. Roles and task enhancements pause only when the challenge starts. Challenges use neither the expansion nor the divider. When you select **Original restaurant** again, your roles, tasks and divider settings still apply. Select an expansion again if you want one.

- **Remix challenge.** Choose a regular or holiday restaurant. Under **Room layout**, choose Staggered kitchens, Side-by-side kitchens, Opposite kitchens, Staggered stockrooms, Double Loop or Rat Passage. **Random** draws from the first five only. Both sides can use the middle door in Double Loop. Only rats fit through the central opening in Rat Passage. Ring the service bell repeatedly and press the alarm when the timer shows the target digit.
- **Custom map challenge.** Under **Room map**, choose Generated, Quayside, Twin Locks, Switchback or Host drawing. Ring the service bell repeatedly and overflow the sink. The three named maps are built in.

**Host drawing.** Open `RatLab-Docs/room-editor.html` from the full map package, or the matching editor from the map kit. Draw a map or import a supported Tiled `.tmj` template. Check the routes, then select **导出 Practice.room**. Only the host needs the file. Create the following path under the folder containing `Rat Game.exe` and save the export there.

`BepInEx/config/RatLab/Layouts/Practice.room`

Choose **Custom map challenge → Room map → Host drawing**. The host reads a valid UTF-8 layout of up to 1,024 bytes once at the start. Guests receive it in memory. Replacing the file takes effect next round.

A missing or invalid file, unsupported player count or theme, or incomplete map confirmation keeps everyone in the original restaurant. The host’s saved roles and tasks follow the usual version checks. If the map fails to load after confirmation, the group returns to the lobby.

Rounds with an expansion, a divider or a challenge lock out late joins and do not unlock achievements or hats. Wait for the host to return to the lobby to join. Use `RatLab-Docs/remix-paths.html` in the full map package to compare remix routes.

## Versus Roles

Open **Roles & Tasks → Versus Roles**. Select **Rat Roles** or **Chef Styles**. Select a name to edit its values. The switch on the right includes it in the draw. **Reset this page** on a list resets the switches. Open an individual role to reset its numbers. **Chef Utilities** covers shared cooldowns, carrying speed, holding your breath and moving the empty cage.

An 8-second tip at the top of the screen shows your role, controls and what to do. Keep playing without confirming it. The tip updates if you change bindings or devices and hides while you view the task list. Chefs see it after choosing a style. Recruited Moles get a new tip when they switch sides.

Up to three rats receive a special role by default. On **Versus Roles**, set **Skilled rat cap** (0–10) or enable **Roles for all** to ignore the cap. With the nine default roles and at least three rats, the default cap gives you one Vanguard, one Ranger and one Support. To play all ten roles at once, enable Wisp as well, bring ten rats and one chef and set the cap to 10.

With **Roles for all**, the game draws from eligible roles without repeats until it has assigned every available role. Only Scout, Trickster and Glider may repeat. A lone rat cannot be a Puppeteer or Magician. Extra rats remain ordinary if no enabled role can repeat. The lobby shows a preview for the current group. Final assignments happen at the start.

**Apply balance (8 values)** on the **Versus Roles** page only appears if one of those eight values differs. It restores Glider drain and descent, all three Medium values, both Echo values and Warden's scarecrow duration. It preserves the other 30 synced values.

Each round syncs 38 skill settings. Set **Rat Roles → Brawler → Presses to escape** to an even number from 2 to 30. The default is 10 presses, or 5 tugs.

The host also sets **Chef Styles → Warden → Time to alert (s)**. It defaults to 0.6 seconds. Adjust it in 0.1-second steps between 0.2 and 2.0 seconds for the next round.

**After upgrading**, check **Rat Roles → Trickster**. **Decoy duration** and **Sprint boost** each default to 3 seconds in v28. The first upgrade replaces the old defaults of 2.2 seconds for decoys and 2 seconds for the boost. It keeps any other values you set. **Chef Styles → Hunter** keeps your previous settings for **Hunt duration** (default 20 s), **Trail speed** (25%) and **Drain per rat** (15%).

Use the task book and the regular to-do list for task progress. The lower-left area shows ongoing effects. A short warning appears when a Hunt first increases your own costs. While held or sprinting without spending stamina, you see only the extra Fullness drain.

## Rat roles

Most skills use **Taunt** (F or D-pad Right). Follow on-screen prompts for custom bindings. Times below are defaults.

- **Trickster** — On the ground with empty hands, tap **Taunt** to create up to six decoys around you for 3 seconds. In each pair, one turns with you and the other turns the opposite way. They copy your stops, sprints and jumps. Strafe and double back to weave through them.
  - A wall or ledge can block individual decoys. Only the ones that lose their path vanish. The chef can grab only the real rat. You keep your own view and cannot swap places with a decoy.
  - Once the skill starts, you gain 35% more sprint acceleration for 3 seconds while empty-handed and with stamina left. Sprinting still costs stamina. Cooldown is 30 seconds.
- **Brawler** — While free, tap **Taunt** for 4 seconds of sprinting without spending stamina. Save it if you might need to escape. During a single grab, 10 valid presses by default let you break free and trigger the same burst. Both actions share a 45-second cooldown. After escaping, you have 0.5 seconds of protection. The chef can still move but cannot grab for 1.25 seconds. The chef is immune to another Brawler escape for 10 seconds.
- **Puppeteer** — With empty hands, disguise yourself as a nearby teammate or corpse. A living teammate can be carrying an item. They drop it where they stood when the disguise takes effect. The chef grabs them instead. A live teammate can only watch and talk until the disguise ends.
- **Scout** — **Vigilance** works automatically while you’re free. When the chef sees you, a faint glow on the edge of your screen tells you which way to look. A glow at the top means the chef is ahead. A glow at the bottom means the chef is behind you. It gives no distance and costs no reserve. The glow fades when the chef turns away or a wall blocks the view. A fully invisible Phantom won’t trigger it.
  - Tap **Taunt** to see the chef through walls, even while the Phantom is invisible, and mark the nearest revealed, unfinished goal. Tap again to stop. You start with 4 seconds of reserve. Each scan costs at least 1.5 seconds. With 1.5 seconds left you can scan again immediately.
  - Refill starts 12 seconds after you last stopped, at 1 second of reserve every 6 seconds. Two half-second scans leave 1 second in reserve, so you can scan again after 15 seconds. If you used it all, wait 21 seconds.
- **Glider** — Empty your hands. Walk into walls to climb, tap Jump to push off or hold Jump while falling to glide.
- **Wisp** — A Ranger, off by default. Enable it under **Versus Roles → Rat Roles**. Slow down to fade in the chef’s view. The **Visibility** meter at the lower left follows the fade. It settles at 10% when still and reaches 100% at 1.5 m/s. Vertical motion counts too. The full change takes about 0.15 seconds to become visible or 0.4 seconds to fade. Only your body and hat fade. Carried items stay visible. Footsteps and detection work as usual, and the chef can still grab you. No button or cooldown is needed.
  - You become fully visible as soon as a timed interaction starts, such as opening the cage, helping a teammate, pushing a bottle or eating. Finish or cancel it and you gradually fade again if you’re moving slowly. Aiming, picking up an item instantly or carrying it does not reveal you.
  - Fading stops while held, caged, stunned, dead, used as a Puppeteer disguise, in a container, in a pipe or in a duel. You can still struggle when conscious and held.
- **Wildcard** — Switch skills every 30 seconds. Wisp can appear if enabled and no one started as one. Some turns have no skill. Switching skills or reviving preserves cooldowns and remaining reserves.
- **Medium** — Leave your body, even in the cage. Press Taunt near your purple outline before your reserve runs out (max 16 seconds) or your body dies.
- **Shaman** — While free, call lightning across the map to make the chef drop what they're holding. A chef in a duel is unaffected.
- **Magician** — Spend 15% Fullness to swap with a random teammate, even while caught, caged or carrying an item. Rats in a duel cannot be chosen. Both rats drop any items at their own starting spots before they move. If the swap fails, you keep your items and Fullness.

In the cage, only Medium and Magician can use their skills. Wildcard follows the current skill.

### Struggling while held

With **Versus Roles** on, any conscious living rat you control can struggle when held by a human chef. This includes ordinary rats, Moles and Wildcards. A stunned rat, corpse or a body left behind by a Medium cannot struggle.

- Look for **Struggle** at the lower right. Tap **Taunt** (F or D-pad Right) twice. The rescue bar near the bottom center fills halfway on the first press and all the way on the second. Each pair tugs the chef left or right at random and turns their view. The pull eases off and the chef can steer back. Ordinary rats can slow the escort but cannot pull free.
- You can pause between taps. Holding the button does not repeat. Allow at least 0.2 seconds between tugs. If the second press comes too soon, the bar stays half full. Tap again a little later.
- A Magician who can **Swap** uses that skill first. If it is on cooldown or there is no eligible teammate, you can still struggle. Being released, swapping, changing skills or switching sides resets progress.
- **Brawlers** see an **Escape** count in the lower left when the skill is ready and the chef has no immunity. For example, **Escape 6/10** means four more valid presses. By default, fill the bar five times during the same grab. You break free and get a 4-second burst. During cooldown or chef immunity, you can still tug. Those taps do not count toward escape. A pair started during cooldown counts as a regular tug even if the skill becomes ready before the second tap.

## Chef styles

Five of the six chef styles start on. Gunslinger starts off. At the start, the chef has up to 8 seconds to choose from up to three eligible styles. Use the buttons shown on screen. Using your skill immediately or letting time run out keeps the first option. A one-rat round excludes Shepherd. Tap **Sprint** (Left Shift or RT) to use your skill. Gunslinger needs the gun. Shepherd needs a rat to recruit or empty hands to swap. The other four styles start empty-handed. **Use** defaults to E. F controls the flashlight.

- **Echo** — Tap **Sprint** to warn all free rats for 1.8 seconds by default. Then listen for 1.5 seconds. You get one marker for each warned rat you hear moving on the ground. It shows where you first heard that rat.
  - If you heard anyone, tap **Sprint** again with empty hands within 6 seconds after listening ends. Only rats you heard get a second warning. After 0.4 seconds, those still detectable are rooted for 0.6 seconds and you see their new positions. Each marker stays in place for 1.5 seconds by default.
  - **As a rat**, you can move during the first warning. Stop before listening starts and stay still until it ends. If the chef has already heard you, stopping won’t save you from the second strike. Hide in a container before it lands. A new body after a revive is safe. While rooted you can still turn, fall and use nearby objects, but you can’t walk or jump.
- **Warden** — Tap Sprint with empty hands to place a robot chef scarecrow. It stays still for 10 seconds by default, faces the direction you placed it and cannot grab rats. It watches for free rats up to 10 m ahead. Picking something up or grabbing a rat ends the watch early.
  - **As a rat**, watch for the warning and countdown. Break line of sight to reset your timer. If the same rat stays in sight for the full delay (0.6 seconds by default), the scarecrow’s eyes turn red and stay red until it disappears. It alerts the chef once, marking only the scarecrow’s position.
  - **To return**, tap Sprint again while the scarecrow is still there. It shakes silently during the 0.8-second windup. You cannot grab until you land. Press Use as soon as you arrive. Earlier inputs do not queue a grab.
- **Phantom** — Tap **Sprint** with empty hands to fade out over 1.2 seconds. Tap **Sprint** or **Use** to reappear over 1.8 seconds. Two bell sounds mark your location as you fade out and three as you return. They add no camera shake. Footsteps, heartbeat and chase music sound normally during both transitions. Only full invisibility silences them. An active Scout can still see you.
  - Walking and crouch-walking acceleration drops to 20% during both transitions and rises to 130% while fully invisible. Once visible, press **Use** again to grab. The fixed 8-second cooldown starts when you finish reappearing.
- **Shepherd** — While holding a conscious rat, tap **Sprint** to release it and recruit it as your **Mole**. Every recruitment requires another connected rat who can act freely outside the cage. Only one Mole can serve at a time.
  - **Swap with your Mole.** You see your Mole outlined when in sight. If a ping finds at least one free rat, you can see the Mole through walls for up to 3 seconds. Tap **Sprint** with empty hands during that window to swap places with the Mole once. Both participants need safe destinations. The Mole can carry an item and drops it at their original location only if the swap succeeds.
  - **Follow a ping.** With empty hands, face an active ping and move toward it on the ground. Walking and crouch-walking acceleration increase by 25%. The marker stays where the rat was seen and lasts 1.5 seconds by default. Multiple markers do not stack. The boost ends if you stop, move sideways, back up, leave the ground, pick something up or let the marker expire.
  - **Replace a Mole.** You can recruit again only after your Mole dies and before they revive. A disconnect alone does not count. If the Mole revives first, they keep their role. If you recruit someone else first, the former Mole rejoins the rat team and revives as a regular rat. The new Mole inherits the remaining ping cooldown.
  - **As the Mole**, you win with the chef and stay full. Press **Taunt** to ping visible free rats. You and the Shepherd see their fixed positions for 1.5 seconds by default. You also see their names. In tight spaces, only the direction icon may fit. A miss shows “No rats in sight” and still starts the cooldown.
  - **Eat to ping sooner.** Each 10% of Fullness a food normally restores cuts 1 second off the current ping cooldown. A 50% meal saves up to 5 seconds, even when you are full. Finish the food to get the benefit. Extra time never carries over.
- **Hunter** — Tap **Sprint** to start a Hunt lasting 20 seconds by default. Follow fresh pawprints with empty hands for a 25% acceleration boost. You can look straight ahead as you run. Crossing tracks, running against them or carrying something gives no trail boost. You can still grab any rat.
  - **Analyze track.** With empty hands, center a visible pawprint on screen and tap **Sprint** again. Walls block your view of prints. If you miss or the rat is already hiding, try again. You get one successful analysis per Hunt.
  - Only the chef sees the prints and markers. The first marker shows where the rat that left the print is **now**, even if it has rounded a corner. You get two more readings 3 and 6 seconds later. Each marker stays in place for about 1.5 seconds as the rat moves on. All readings stop when Hunt ends.
  - As the rat, you can avoid an individual reading by hiding in a container or entering a pipe. A stun also skips that reading. The readings stop if you get caught, enter the cage, switch bodies, die or leave. The Hunter cannot analyze a second rat during that Hunt.

Hunt starts its cooldown when activated. Echo, Warden, Hunter, Gunslinger and the Mole’s ping use the opening rat count. The base cooldown is 30 seconds for 1–7 rats, 26 for 8–11 and 22 for 12 or more. Using Echo’s second strike extends the original cooldown by 5 seconds even if it misses. Skipping it costs nothing extra.

During Hunt the lower-left display shows the actual number of live rats in the cage. Only the first three count toward bonuses. Each adds 0.5 seconds to the 4-second pawprint history and 5 percentage points to the 25% trail acceleration boost. By default, each also raises normal Fullness drain and sprint cost for rats outside the cage by 15%, up to 45%. The Mole is exempt. Rat speed stays the same.

For example, four caged rats show as four, but the added cost stays at 45%. A sprint that normally costs 20% stamina per second now costs 29%. Rescuing one leaves three and the same bonus. Rescuing a second leaves two and drops sprint cost to 26% per second.

### Gunslinger

**Get the gun.** Once you pick this style, the game gives you the restaurant’s existing gun. It starts empty. Any bullets already loaded during style selection stay in the gun. If your hands are full, someone else has the gun or you drop it, you’ll need to pick it up yourself. The game won’t give you a second one. Outside duels, load and fire it as usual.

**Start a duel.** Hold the gun, even if empty. Put your crosshair directly on a free, living rat controlled by another player. Tap **Sprint** once (Left Shift or RT by default). The host checks your aim and line of sight. You need a clear shot and the gun in your hands. Neither player can be in the middle of a timed interaction. Missing the target costs no cooldown. The cooldown starts when the duel begins. Wait for both the cooldown and the previous duel's result message to end before challenging again.

Both players leave a still, translucent image where they stood. Others can pass through the images but cannot interact with them. The rat drops its carried item at that spot. Everyone else keeps playing in the restaurant. In the duel room both players keep control of their characters. Neither can use role abilities.

- **Chef** — Press **Fire** (left mouse button or Y/△ by default). You have **10 seconds and 3 shots**. Watch the timer and ammo counter. These shots never use your regular bullets. Unused duel shots expire.
- **Rat** — You move faster. Jump, change direction at a fork or use cover to dodge all three shots or run out the clock.

A hit, even on the last shot, sends both players back alive to their original spots. The chef earns **one regular bullet**. It goes straight into the gun if held, with no magazine cap. With empty hands you get the bullet in hand. If you're holding something else, it lands at your feet. A duel hit grants no kill or kill achievement.

If all three shots miss or time runs out, both players return immediately. The chef is stunned for **1.25 seconds** and earns no bullet. A disconnect, a change of body or loss of the gun cancels the duel. No bullet or stun is applied, and the cooldown keeps running.

### Chef Utilities

- **Carry speed boost** starts on. With 6–7, 8–11 or 12+ rats at the start, carrying a rat gives a 15%, 25% or 35% boost respectively. Carrying an item does not grant this bonus.
- **Hold breath** starts on. Go prone with empty hands (C or L3) for 0.6 seconds to hide your heartbeat for up to 5 seconds. Standing up, picking something up or using your main skill ends the effect. The default cooldown is 20 seconds. Go prone again to restart it.
- **Move empty cage** starts off. Approach a closed, empty cage with empty hands. Aim at the door or the cage body. Follow the on-screen prompt and hold **Use** (E by default) for 0.8 seconds. Other regular interactions take priority. Releasing the key or looking away cancels the move. A successful move starts a 60-second cooldown.

## Traps & injuries

Open **F8 → Roles & Tasks → Versus Roles → Traps & injuries**. This setting is on by default and only applies in role rounds. Turn it off to use the original traps and stuns. Teammates can still wake you early, and waking up on your own leaves no injury.

With this setting on, any stun leaves you injured. You can get stunned by stepping on a trap, touching a faulty outlet, cutting the wrong wire, mistiming the alarm button or falling from a height. A trap going off while you’re already stunned won’t injure you again.

The fryer and microwave still drain health. If you get out alive, your health regenerates as usual. Losing health alone doesn’t cause an injury, and neither does Echo’s brief root.

- **Help a teammate.** Approach with empty hands, aim at the injured rat and hold **Use** (default **E**) for **1 second**. **Wake and treat teammate** ends the stun and treats the injury in one go. If they’re already awake, the prompt reads **Treat injury**. If they wake up during treatment, keep holding **Use** until the bar fills.
- **Recover on your own.** The injury remains when the stun wears off. Walk a total of **12 m** to recover. Check the remaining distance at the bottom left. Pausing keeps your progress. Only horizontal movement counts. Being carried, jumping, teleporting and swapping don’t count. Getting stunned again resets the distance to 12 m.
- **Stay quiet.** Outside the cage, an injured rat squeaks after moving continuously on the ground for **0.4 seconds**. Squeaks are at least **2 seconds** apart. Stop moving to stay quiet. Walking inside the cage counts toward recovery without making you squeak.

**As the chef**, check the translucent trap preview, then press **Place** (right mouse button by default). Food that restores Fullness neither triggers the trap nor prevents a reset. Other loose items, such as paper balls, can still trigger it. The trap stays in place. An orange ring marks the spot for the chef for 3 seconds. Once the trap is clear, aim at it and press **Place** to reset it. You can do this empty-handed or while carrying a rat. You keep your grip. Press **Use** to put the rat down. Caging takes priority. You cannot reset traps while cloaked or holding an item. Resetting a trap does not heal the rat.

## Poisoned bait alert

Enable **Versus Roles → Poisoned bait alert** separately from **Traps & injuries**. It starts off. The first time a free rat outside the cage picks up a piece of poisoned food, only the chef hears an alert and sees the pickup spot. The marker stays there. Passing the food along, picking it up again or adding more poison won’t trigger another alert for that piece.

## Separate practice room

The multiplayer ZIP does not include practice. Open `RatLab-Practice.lnk` in your separate practice copy. To build one, follow `extensions/Practice/README.md` in the source repository. Press **X** to try Magician. In regular lessons, **H** opens the menu and **R** restarts the current exercise. The practice HUD follows your game language. English and Simplified Chinese are available. The shortcut filenames are in Chinese. The practice README lists them by number in English.

| Key | What to try |
| --- | --- |
| **O** (letter) | Practice struggling. **G** switches between Brawler and an ordinary rat. **Y** toggles the chef’s grip. Tap **F** twice to tug. With Brawler ready, 10 valid presses during one grab break you free by default. **V** switches to the chef’s escort view and back. |
| **1** | Try Trickster’s **Live decoys** from multiplayer. Press **G** to cycle through A, B and Live decoys. **R** retries the current drill. Press **1** to return to Live decoys. A and B are solo drills. |
| **1**, then **G** | A · Mirror swap. Stand on the ground with empty hands. Press **F** to create a mirror decoy and switch to third-person view. Press **F** again within 4 seconds to swap with it once while it is still there. |
| **1**, then **G** twice | B · Six Decoys. Stand on the ground with empty hands and press **F**. You and up to six decoys form a ring. When you turn left, all of them turn right. Each decoy vanishes at a wall or ledge, or after 4 seconds. |
| **3** / **N** | As Scout, move out from behind the bookcase and back to test Vigilance. Tap **F** to scan. In lesson **N**, press **G** to cloak the chef and compare the glow with the scan. |
| **0** (digit) | Practice the Medium. |
| **6**, then **V** | Cycle to Warden. Tap **Left Shift** to place a scarecrow and again to return. **G** toggles movement. **Y** starts or exits the bait demonstration. |
| **6**, then **V** | Cycle to Hunter. Press **Left Shift** and follow the moving rat. Aim at a visible pawprint and tap **Left Shift** again to analyze it. Press **G** to cycle through 0–3 caged rats. |
| **6**, then **V** | Cycle to Shepherd. Press **Left Shift** to recruit a rat. As the Mole, press **F** to ping and return to the chef’s view. |
| Shepherd practice · Chef | If a ping finds a rat, press **Left Shift** with empty hands within 3 seconds to swap with your Mole once. To try recruiting again, press **Y** to simulate the Mole’s death and pick up a candidate. If you are still empty-handed, press **Y** again. Press **Left Shift** to recruit again. Check the new Mole’s remaining ping cooldown. |
| Shepherd practice · Mole | Press **G** to switch back to the Mole. With empty hands, press **Y** for a cheese wedge and hold the right mouse button to eat it. Press **G** to return to the chef. |
| **6** / **8** | Cycle to Echo in lesson **6**. Tap **Left Shift** and wait until the running rat’s position appears. Press **G** to stop it. Once listening ends, tap **Left Shift** again. In lesson **8**, move during listening to experience the root. |
| **M** | Place a trap, then press **G** to trigger it. **T** cycles through the injured rat, a teammate and the chef. Hold **E** as the teammate to treat the injury. |
| **,** / **.** | Comma starts computer practice. Period starts the toilet challenge. Press **G** to get paper and **G** again to drop it. **T** switches sides. |
| **Semicolon** / **Apostrophe** | Semicolon starts door practice. Press **E** to push a door and **T** to switch doors. Apostrophe starts the chef’s escort drill. Press **G** for one simulated tug or **T** to toggle repeated tugs. |
| **Backtick** | Preview the Remix challenge layouts offline. Press **G** to cycle through all six layouts. |
| **K** / **=** | **K** starts microwave practice. **=** starts the restaurant tour. Press **T** to visit the next station. |

For solo testing, put the export in `Layouts/Practice.room` under the practice copy and press **Backslash**. To share the same layout with friends, also place it under the host’s `BepInEx/config/RatLab/Layouts/` directory as described above. These drills are solo only.

- In the candle drill, blow out one candle at a table for two and one at a long table. Press **T** to switch tables in practice. In multiplayer, the host can enable **Candles at two tables** under **More tasks**.
- In the coffee drill, use the poison on the coffee machine. Press **G** to try the empty bottle on a trap, or **T** to try sleeping pills.
- **Last Call** is a separate solo drill with different rules from **Don't spill it**. Open a beer tap. At 80%, aim at the stream and drink to help finish. A fully drunk rat gets no bonus. Press **T** to aim, **V** to switch sides and **R** to retry.

## Troubleshooting and rollback

- **Missing menu or skills?** Check `BepInEx/LogOutput.log` for version 0.0.28 of each required plugin. Keep backup DLLs outside the plugins folder. Return to the lobby and check all reports before starting again.
- **Map unchanged?** Check the player count, theme, map plugin versions and the options below **Match type**. Check both **Restaurant expansion** and **Dining divider** in the original restaurant. For **Host drawing**, check the host’s file as well.
- **Black screen or stuck interaction?** Save `BepInEx/LogOutput.log` and `Player.log` before restarting. Note who hosted, how many people were present, which map was selected and what happened immediately beforehand.
- **Disable or roll back.** Close the game. Remove the four core plugins and both map plugins if present. Restore the previous version as a set, with its saved configuration if needed. Keep BepInEx and unrelated mods. Removing Rat Lab does not undo older standalone player-limit patches.

This is an experimental build. Same-PC tests do not establish stability in full lobbies or across Steam connections on different PCs. Try a private room with friends first.
