# Rat Lab v24 · Experimental quick start

Unofficial preview for Rat Game · Steam on Windows x64 · Game Build 27255890 · Plugins 0.0.24

Use the same v24 build on every PC. See **Optional maps** below for the scope of local multiplayer testing.

**For Advanced Versus, install the same four v24 plugins on every PC.** Use **Mod status** in the lobby to compare versions. Missing reports and version differences never block a match. The network channel is `ratlab.advanced.v24`. For player limits and rescue options alone, only the host needs API, Config and QoL.

## Install or update

1. Close the game. Back up Rat Lab plugins outside the game folder. Move out duplicates and legacy files (`RatLab.dll`, `RatLab.Multiplayer.dll`). For v8 or earlier, move out all old Rat Lab plugins.
2. Extract **one** ZIP into the folder containing `Rat Game.exe`.
   - **First install** — `RatLab-v24.zip` includes BepInEx 5.4.23.5 and guides. Check for `winhttp.dll` beside the game executable.
   - **Compatible BepInEx 5 Windows x64 already installed** — use `RatLab-v24-Update.zip`. **Replace all** matching files regardless of date. Only the four plugins change. If you have older copies of MapLoader and Rooms, move them out or use the six-plugin map update below.
3. Check `BepInEx/plugins/` for one copy each of `RatLab.API.dll`, `RatLab.Config.dll`, `RatLab.QoL.dll` and `RatLab.Advanced.dll`. Launch through Steam. Missing menu or skills? Check each player's `BepInEx/LogOutput.log` for all four at 0.0.24.

The update keeps the previous guides. To refresh them, extract just `RatLab-Docs/` from `RatLab-v24.zip`. The four core plugins run without the optional map modules or the practice room.

## Optional maps

Use the same six-plugin build on every PC. Extract `RatLab-v24-WithMaps.zip` into the folder containing `Rat Game.exe`. If BepInEx is already installed, use `RatLab-v24-WithMaps-Update.zip` and **replace all** matching files. To add just the two map plugins to the current four-plugin build, use `RatLab-Maps.zip`.

The map channel is `ratlab.rooms.7.0.0.24`. Every host and guest needs the same v24 six-plugin package. Replace the older set on every PC before playing.

1. The host selects the original restaurant in Versus with one human chef. In the lobby, press **F8 → Mod status**. Check the four core plugins plus MapLoader and Rooms.
2. Under **Advanced Versus**, turn **Enable Advanced Versus** off for Room shuffle challenge or Remixed restaurant. You can leave it on for Restaurant shortcut.
3. Go back to **Maps → Map mode**. Select a mode with `<` and `>`, then set the option below it. Reselect after upgrading. Guests follow the host automatically. **Advanced Versus → Map & Goals** controls objectives and equipment in the original restaurant. Player counts include the chef.

| Map mode | Players | Next choice and goals |
| --- | --- | --- |
| **Restaurant shortcut** (Mode 1) | 2–16 | Choose Random, Stockroom or Staff office under **Shortcut room**. The passage connects the office and storage. With Advanced off, the normal task draw applies. Look inside the shortcut if the bell is drawn. |
| **Room shuffle challenge** (Mode 2) | 2–4 | Turn Advanced off. Under **Room map**, choose Generated, Quayside, Twin Locks, Switchback or Host drawing. Ring the service bell repeatedly and overflow the kitchen sink. |
| **Remixed restaurant** (Mode 3) | 2–4 | Turn Advanced off. Use a regular or holiday restaurant. Choose **Room layout**, ring the bell repeatedly and press the alarm when the timer shows the target digit. |

**Shortcut with Advanced Versus.** Choose the regular or holiday theme. Everyone needs matching map plugins and Advanced. Guests can leave their own Advanced preset off. Check that **Mod status** shows the same Advanced version reported by everyone. Only the passage is added. Advanced still determines bell placement, objective hints and the revive circle.

**Host drawing.** The three named maps are built into `RatLab.Rooms.dll`. To share a layout, open `RatLab-Docs/room-editor.html` from the full map bundle, or `room-editor.html` from the map kit, in a browser. Draw a layout or import a supported Tiled `.tmj` template. Check the routes and select **导出 Practice.room**. Only the host needs a file. Create the folders under the directory containing `Rat Game.exe` and save the export at this exact path.

`BepInEx/config/RatLab/Layouts/Practice.room`

Set **Maps → Map mode → Room shuffle challenge**, then **Room map → Host drawing** (`Drawing = 4`). The host reads the file once at the start of each round. Use a valid UTF-8 room layout of up to 1,024 bytes. Guests receive the layout in memory and need no local copy. A missing, oversized or invalid file leaves everyone in the original restaurant. Correct the file before starting the next round.

**Remixed layouts.** Random draws from A Staggered kitchens, B Side-by-side kitchens, C Opposite kitchens, D Staggered stockrooms and E Double Loop. Select F Rat Passage manually. The middle door in Double Loop serves both sides. The central opening in Rat Passage is for rats.

Choose **Original restaurant** (Mode 0) to restore the regular map. If a mode is incompatible with the current settings or not all clients acknowledge the map, the game keeps the original restaurant. Late joiners must wait until the lobby returns.

**Early return to the lobby.** v24 fixes a loading screen that could stay over a guest’s lobby when the host’s `Practice.room` was invalid and the game was forced back just as loading began. Whether this explains earlier reports of everyone seeing a black screen is unknown.

**Test coverage.** The v23 map baseline covered 30 groups and 52 rounds with two game processes on one PC, including interrupted loads and fallback cases. Separate checks in Staggered stockrooms covered a three-player capture, caging and rescue, and a short four-player session. v24 results are recorded separately.

**Roll back** — Close the game, move out the four core plugins and any installed RatLab.MapLoader.dll and RatLab.Rooms.dll files. Restore the previous set together. Keep BepInEx, settings and other mods. Recheck room rules.

## Check lobby rules and versions

With API and Config installed, **hosts and guests** can press **F8** while waiting in the lobby. You can also walk up to the **Mod settings** note on the wall in first person, aim at it and press **Use** (E by default).

- **Guests** see **Host rules (read-only)** on a separate local pause screen. Opening the regular pause menu still works as usual. Browse the host’s switches and values. Page titles, notes and option names use the host’s language. Navigation, On/Off labels and module status use your language. Press **F8** or click **×** to return. Your own settings stay unchanged. The main menu lists up to eight modules per page. Select **Back** to move up one level.
- **Everyone with the panel** can open **Mod status** to check the host’s API version, their own API version and how many players have reported. Look for **Host** and **You** in the list. Each page shows up to eight players. In **Module details**, use **Previous** and **Next** to review one player at a time.

**Match**, **Missing**, **Extra** and **Version mismatch** compare each player’s report with the host’s list. For a mismatch, the host’s version appears in parentheses. **Not detected** means the report needed for comparison is unavailable. The player may still have the mod. Reports cover loaded Rat Lab modules only. If you see **Waiting for host settings**, check that the host has the current API. **No additional host rules** means the page has arrived and there are no extra options to show.

## Host your first round

Open **RAT LAB → Room rules** on the title screen to set your own hosting defaults. In the lobby, only the host can edit the room’s rules. Open **Advanced Versus → Enable Advanced Versus** (off by default). You can set up the next round while it is off. Settings save automatically and lock at round start.

Versus has one human chef. Under **Room & Rescue**, **Player limit** includes the host (default 16, range 2–32). Large lobbies and Steam play across computers still need testing.

An 8-second tip at the top of the screen shows your role, controls and what to do. Keep playing without confirming it. The tip updates if you change bindings or devices and hides while you view the task list. Chefs see it after choosing a style. Recruited Moles get a new tip when they switch sides.

Each round, the chef can choose a style. Up to three rats receive a special role by default. On the **Advanced Versus** page, change **Skilled rat cap** (0–10) or enable **Roles for all** to ignore it. With all ten roles on, the default three slots give a team of three or more rats one Vanguard, one Ranger and one Support. With Roles for all, the game draws from all eligible roles without repeats until it has assigned every available role. Only Scout, Trickster and Glider may repeat. A lone rat cannot be a Puppeteer or Magician. A lone rat can play Strongman if the host enables only that role.

Under **Advanced Versus**, open **Rat Roles** or **Chef Styles**. The lobby estimates role counts for the current group. Roles are drawn at round start. Select a name for details. The switch on the right controls whether that role or style can be drawn. **Chef Utilities** covers cooldowns by rat count, carrying speed, holding your breath and moving cages.

**Reset this page** resets only the current page. On a role list it resets the switches. Open an individual role to reset its settings. **Apply balance (8 values)** on the Advanced Versus page restores eight values for Echo, Warden, Medium and Glider, leaving the other 33 synced values unchanged.

Three additional host settings under **Advanced Versus** take effect next round. Each changes in steps of 0.1 m or 0.1 seconds. These settings are separate from the 41 values synced each round.

| Page | Setting | Default | Range |
| --- | --- | ---: | ---: |
| Rat Roles → Strongman | Chef knockback (m) | 3.5 m | 0.5–5.0 m |
| Chef Styles → Bowler | Throw stun (s) | 3.5 s | 1.0–6.0 s |
| Chef Styles → Warden | Time to alert (s) | 0.6 s | 0.2–2.0 s |

**Upgrading keeps your existing settings.** Open **Chef Styles → Hunter** to check **Hunt duration** (20 s), **Trail speed** (25%) and **Drain per rat** (15%).

## Rat roles

Most skills use **Taunt** (F or D-pad Right). Follow on-screen prompts for custom bindings. Times below are defaults.

- **Trickster** — On the ground with empty hands, send a mirrored decoy and gain a burst of sprint acceleration.
- **Brawler** — Press **Taunt** (F by default) once to burst. Sprinting costs no stamina for 4 seconds. While held, press once to break free and trigger the same burst. Both actions share a 45-second cooldown. After a successful escape you have 0.5 seconds of protection. The chef cannot grab for 1.25 seconds and is immune to another Brawler escape for 10 seconds. This immunity does not block Strongman tugs.
- **Puppeteer** — Disguise yourself as a nearby teammate or corpse. The chef grabs them instead. A live teammate can only watch and talk until the disguise ends.
- **Strongman** — Finish eating to build Power, even when full. A meal worth half a Fullness bar gives 50 Power. Start at 0 and store up to 100. Empty your hands and press Taunt to rush up to 2 m in 0.28 seconds. You can rush alone. A normal rush shoves the chef up to 3.5 m by default without stunning them, or tosses a free teammate up to 2 m forward and 1.05 m upward. Walls stop you. A normal shove leaves the chef free to grab you. Each rush costs 35 Power by default and starts a 5-second cooldown, even if you miss.
  - **Eat a rat** — With empty hands, aim at a nearby live rat or corpse outside a cage and hold **Use** (E by default) for 1 second. Helping a stunned or trap-injured rat takes priority. A rescue stays a rescue even if the rat wakes up. To eat, start when the prompt says **Eat rat** or **Eat dead rat**. A live rat gets a warning and can run away. If eaten, the rat dies and the player becomes a ghost who can still revive at the altar.
  - **After eating a rat**, gain enough Power for one rush (35 by default, capped at 100 total). Your existing cooldown keeps running. For 15 seconds, sprinting costs no stamina and rushing into the chef also stuns them for 1 second. You cannot eat another rat during this time.
  - **Tug** — While held, press **Taunt** repeatedly to pull the chef sideways and turn their view. Each tug costs 5 Power by default, at least 0.2 seconds apart. You can tug while Rush is cooling down. By default, 20 successful tugs during the same grab cost 100 Power, free you and stun the chef for 1 second. Pausing keeps your progress. Being released resets it. If you can still tug but cannot afford to escape, the HUD shows how many tugs you have left. The host sees a warning if the total cost exceeds the 100 Power cap.
- **Scout** — See the chef through walls, even while the Phantom is invisible. You also see the nearest revealed, unfinished goal. Toggle off to save charge.
- **Glider** — Empty your hands. Walk into walls to climb, tap Jump to push off or hold Jump while falling to glide.
- **Wildcard** — Switch skills every 30 seconds. Some turns have no skill. You gain Power from eating only while your current skill is Strongman. Switching skills or reviving preserves Power and cooldowns. A new round resets them.
- **Medium** — Leave your body, even in the cage. Press Taunt near your purple outline before your reserve runs out (max 16 seconds) or your body dies.
- **Shaman** — While free, call lightning across the map to make the chef drop what they're holding.
- **Magician** — Spend 15% Fullness to swap with a random teammate, even while caught or caged. They take your place.

In the cage, only Medium and Magician can use their skills. Wildcard follows the current skill. While held, a Brawler can still break free, a Strongman can tug and a Magician can still swap.

## Chef styles

At the start, the chef has up to 8 seconds to choose from up to three eligible styles. Use the buttons shown on screen. If time runs out, the first option stays selected. A one-rat round excludes Shepherd. Use **Sprint** (Left Shift or RT). Tap for most styles. Hold to aim as the Bowler. Start empty-handed unless you're the Shepherd or Bowler. **Use** defaults to E. F controls the flashlight.

- **Echo** — After a 1.8-second warning, mark free rats still running. If you hit anyone, tap **Sprint** again with empty hands within 6 seconds of that first check. The second strike warns only the rats you marked. After 0.4 seconds, it roots those still detectable for 0.6 seconds and marks their new positions. Each marker lasts 1.5 seconds by default.
  - **As a rat**, stop to dodge the first strike. Stopping won’t save you from the second. Hide in a container before it lands. A new body after a revive is safe. While rooted you can still turn, fall and use nearby objects, but you can’t walk or jump.
- **Warden** — Tap Sprint with empty hands to place a robot chef scarecrow. It stays still for 10 seconds by default, faces the direction you placed it and cannot grab rats. It watches for free rats up to 10 m ahead. Picking something up or grabbing a rat ends the watch early.
  - **As a rat**, watch for the warning and countdown. Break line of sight to reset your timer. If the same rat stays in sight for the full delay (0.6 seconds by default), the scarecrow’s eyes turn red and stay red until it disappears. It alerts the chef once, marking only the scarecrow’s position.
  - **To return**, tap Sprint again while the scarecrow is still there. It shakes silently during the 0.8-second windup. You cannot grab until you land. Press Use as soon as you arrive. Earlier inputs do not queue a grab.
- **Phantom** — Tap **Sprint** with empty hands to fade out over 1.2 seconds. Tap **Sprint** or **Use** to reappear over 1.8 seconds. Two bell sounds mark your location as you fade out and three as you return. They add no camera shake. Footsteps, heartbeat and chase music sound normally during both transitions. Only full invisibility silences them. An active Scout can still see you.
  - Walking and crouch-walking acceleration drops to 20% during both transitions and rises to 130% while fully invisible. Once visible, press **Use** again to grab. The fixed 8-second cooldown starts when you finish reappearing.
- **Shepherd** — While holding a conscious rat, tap **Sprint** to release it and recruit it as your **Mole**. Every recruitment requires another connected rat who can act freely outside the cage. Only one Mole can serve at a time.
  - **Swap with your Mole.** You see your Mole outlined when in sight. If a ping finds at least one free rat, you can see the Mole through walls for up to 3 seconds. Tap **Sprint** with empty hands during that window to swap places with the Mole once. Both participants need safe destinations.
  - **Follow a ping.** With empty hands, face an active ping and move toward it on the ground. Walking and crouch-walking acceleration increase by 25%. The marker stays where the rat was seen and lasts 1.5 seconds by default. Multiple markers do not stack. The boost ends if you stop, move sideways, back up, leave the ground, pick something up or let the marker expire.
  - **Replace a Mole.** You can recruit again only after your Mole dies and before they revive. A disconnect alone does not count. If the Mole revives first, they keep their role. If you recruit someone else first, the former Mole rejoins the rat team and revives as a regular rat. The new Mole inherits the remaining ping cooldown.
  - **As the Mole**, you win with the chef and stay full. Press **Taunt** to ping visible free rats. You and the Shepherd see their fixed positions for 1.5 seconds by default. You also see their names. In tight spaces, only the direction icon may fit. A miss shows “No rats in sight” and still starts the cooldown.
  - **Eat to ping sooner.** Each 10% of Fullness a food normally restores cuts 1 second off the current ping cooldown. A 50% meal saves up to 5 seconds, even when you are full. Finish the food to get the benefit. Extra time never carries over.
- **Bowler** — Hold **Sprint** to aim and release to throw. Only you see the arc, the predicted point of contact and a thin ring showing the collision or splash radius. Turn to adjust your aim, up to 6 m. Holding longer adds no range. A live rat stuns itself and the first rat it hits for 3.5 seconds by default. A corpse, gun or food that restores Fullness stuns only the target for the same duration. The stun setting does not affect poison bottles. Poison affects at most one rat and costs a dose only on a hit. Throwing has no skill cooldown. Once the previous throw lands or hits, pick up another eligible item or rat to throw again. Dropping or switching items, losing your grip or opening the menu cancels aim.
- **Hunter** — Start a Hunt lasting 20 seconds by default. Look down and follow fresh pawprints with empty hands for a 25% acceleration boost. You can grab any rat. Crossing tracks, running against them or carrying something gives no trail boost. Prints stay on the ground and cannot be seen through walls.

Hunt starts its cooldown when activated. Echo, Warden, Hunter and the Mole’s ping use the opening rat count. The base cooldown is 30 seconds for 1–7 rats, 26 for 8–11 and 22 for 12 or more. Using Echo’s second strike extends the original cooldown by 5 seconds even if it misses. Skipping it costs nothing extra.

During Hunt the lower-left display shows the actual number of live rats in the cage. Only the first three count toward bonuses. Each adds 0.5 seconds to the 4-second pawprint history and 5 percentage points to the 25% trail acceleration boost. By default, each also raises normal Fullness drain and sprint cost for rats outside the cage by 15%, up to 45%. The Mole is exempt. Rat speed stays the same.

For example, four caged rats show as four, but the added cost stays at 45%. A sprint that normally costs 20% stamina per second now costs 29%. Rescuing one leaves three and the same bonus. Rescuing a second leaves two and drops sprint cost to 26% per second.

Under **Rat Roles → Strongman**, adjust **Rush cooldown** (1–60 s), **Rush cost** (10–100 Power), **Tug cost** (1–20 Power) and **Tugs to escape** (1–30, default 20). If an older configuration still charges 50 Power for a rush, set **Rush cost** to 35 to use the current default.

**Move empty cage** is off by default. If enabled, approach a closed, empty cage with empty hands. Aim at the door or the cage body. Follow the on-screen prompt and hold **Use** (E by default) for 0.8 seconds. Other regular interactions take priority. Releasing the key or looking away cancels the move. A successful move starts a 60-second cooldown.

## Map & Goals

Open **Advanced Versus → Map & Goals**. Select the name **Shuffle goal sites** or **More tasks** to see its options. The switch on the right turns the whole group on or off without clearing your choices.

Use the task book and the regular to-do list for task progress. The lower-left area shows ongoing effects. A short warning appears when a Hunt first increases your own costs. While held or sprinting without spending stamina, you see only the extra Fullness drain.

Press **Tab** for the rooms of revealed goals. With **Shuffle goal sites** on, the bell, phone and ring move as a set. You can also shuffle **Alarm and cable box**, **Coffee maker, TV and bottle**, and **Safe and code notes**. Fixing the equipment also fixes the safe and notes. There are six combinations of these switches. With all three on, the 384 restaurant layouts can move the coffee machine, sleeping pills, TV, tape, safe and wine bottle. Look in Storage, the bar or the dining room for the junction box. The computer stays in the office. The revive circle shuffles separately.

- **Enhanced traps** (on) — Check the translucent preview of the original trap, then press Place (right mouse button by default). Food that restores Fullness neither triggers the trap nor prevents a reset. Other loose items, such as paper balls, can still trigger it. The trap stays where it was triggered. An orange ring marks the spot for the chef for 3 seconds. Once clear, aim at it empty-handed and press Place to reset it. This does not heal the rat.
  - **If you’re injured**, you’ll let out a short squeak of pain after moving continuously for 0.4 seconds once awake. Squeaks are at least 2 seconds apart. Stop moving to stay quiet. Walk a total of 12 m to recover. Pausing keeps your progress. Only horizontal movement counts. Being carried, jumping, teleporting and swapping don’t count.
  - **To help a teammate**, approach with empty hands, aim at the injured rat and hold Use for 1 second. The prompt reads **Treat injury** or, if they’re still stunned, **Revive and treat injury**.
- **Mixed math puzzles** (on) — The office computer keeps the original number of problems. Aim at a digit and press Use once to wake the screen. Enter the missing number, then use Enter on the in-game keypad. Expect addition, subtraction, multiplication and missing terms. For `?+9 = 14`, enter 5. A wrong answer clears your input and keeps the problem.
- **Goal lock** (off) — Finish a main goal to pause the others for 30 seconds by default (range 1–60). Upgrades keep existing settings. If you still see 15 seconds, change the duration to 30 in the lobby. A notice appears when the pause begins. Check the lower-left countdown or aim at a nearby paused objective to see the remaining time in its interaction prompt. The final goal counts immediately. Rescues, skills and revives still work.
- **More tasks** (on) — Select **Both microwaves**, **Both toilets** and **Kitchen doors** individually. All three are on by default. Enabled tasks can appear when everyone reports the same Advanced version before the round starts. Turn them all off to keep the original goals. They replace existing slots, so the total stays the same. A round may include none, one or more. Check the task book and the regular to-do list. Each counts toward the main objective, costs a star on completion and follows Goal lock. The chef hears an alert and sees the direction of the device just used. Both sides briefly see where the action happened. This reveals neither the rat nor the next target.
  - **Run both microwaves at once.** Shut the doors on the kitchen and storage microwaves and make sure their running times overlap. If both were running when the task appeared, restart one.
  - **Drop four paper balls into each toilet.** Deliver eight in total, in any order. Check the separate counts for the men’s and women’s restrooms. The host supplies missing paper balls at the start. Once the task is revealed, the host replaces any shortfall between the number still needed and the number in play. Carried paper counts as available. You can still deliver it while the host waits for a clear spot to place additional paper balls.
  - **Keep two kitchen doors ajar for 8 seconds.** Pick any two of the east, north and west doors. Keep the same pair slightly open for the full 8 seconds. Fully open doors do not count. If prompted, close doors until only one is ajar, then crack another open.

## Separate practice room

The multiplayer ZIP does not include practice. Open `RatLab-Practice.lnk` in your separate practice copy. To build one, follow `extensions/Practice/README.md` in the source repository. Press **X** to try Magician, **H** for the menu or **R** to retry. These shortcuts only work in practice.

| Key | What to try |
| --- | --- |
| **O** (letter) | Hold the right mouse button to finish the cheese, then press **F** to rush. **T** switches targets. **G** gives you another piece when empty-handed. Press **Y** to be picked up, tap **F** to tug and press **Y** again to be released. Press **V** to switch to the chef’s escort view. **0** (digit) is Medium. |
| **6**, then **V** | Cycle to Warden. Tap **Left Shift** to place a scarecrow and again to return. **G** toggles movement. **Y** starts or exits the bait demonstration. |
| **6**, then **V** | Cycle to Hunter. Press **Left Shift** and follow the moving rat. Press **G** to cycle through 0–3 caged rats. |
| **6**, then **V** | Cycle to Shepherd. Press **Left Shift** to recruit a rat. As the Mole, press **F** to ping and return to the chef’s view. |
| Shepherd practice · Chef | If a ping finds a rat, press **Left Shift** with empty hands within 3 seconds to swap with your Mole once. To try recruiting again, press **Y** to simulate the Mole’s death and pick up a candidate. If you are still empty-handed, press **Y** again. Press **Left Shift** to recruit again. Check the new Mole’s remaining ping cooldown. |
| Shepherd practice · Mole | Press **G** to switch back to the Mole. With empty hands, press **Y** for a cheese wedge and hold the right mouse button to eat it. Press **G** to return to the chef. |
| **6** / **8** | Cycle to Echo in lesson **6**. Tap **Left Shift** to mark the running rat, press **G** to stop it and tap **Left Shift** again. In lesson **8**, keep running through the first warning to experience the root. |
| **6**, then **V** | Cycle to Bowler. Hold **Left Shift** to adjust the arc and release to throw. Press **G** to switch between a live rat, a corpse, a bottle, a gun and a piece of cheese. |
| **M** | Place a trap, then press **G** to trigger it. **T** cycles through the injured rat, a teammate and the chef. Hold **E** as the teammate to treat the injury. |
| **,** / **.** | Comma starts computer practice. Period starts the toilet challenge. Press **G** to get paper and **G** again to drop it. **T** switches sides. |
| **Semicolon** / **Apostrophe** | Semicolon starts door practice. Press **E** to push a door and **T** to switch doors. Apostrophe starts the escort drill. Press **G** for one tug or **T** for repeated tugs. |
| **Backtick** | Open a solo preview of Remixed restaurant. Press **G** to cycle through all six layouts. |
| **K** / **=** | **K** starts microwave practice. **=** starts the restaurant tour. Press **T** to visit the next station. |

For solo testing, put the export in `Layouts/Practice.room` under the practice copy and press **Backslash**. To share the same layout with friends, also place it under the host’s `BepInEx/config/RatLab/Layouts/` directory as described above. These drills are solo only.

- In the candle drill, blow out one candle at a table for two and one at a long table. Press **T** to switch tables.
- In the coffee drill, use the poison on the coffee machine. Press **G** to try the empty bottle on a trap, or **T** to try sleeping pills.
- In Last Call, open a beer tap. At 80%, aim at the stream and drink to help finish. A fully drunk rat gets no bonus. Press **T** to aim, **V** to switch sides and **R** to retry.

## Language

The four core plugins use Simplified Chinese for either Chinese game setting and English otherwise. Guest rule pages keep the host’s page titles and option names. Extended offline guides are in Chinese. The separate practice room isn't fully translated. Keep it out of your Steam installation.
