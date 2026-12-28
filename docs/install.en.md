# Rat Lab v16 · Quick start

Unofficial preview for Rat Game · Steam on Windows x64 · Game Build 27255890 · Plugins 0.0.16

**For Advanced Versus, install the same four v16 plugins on every PC.** Use **Mod status** in the lobby to compare versions. Missing reports and version differences never block a match. The network channel is `ratlab.advanced.v16`. For player limits, chef rotation and rescue options alone, only the host needs API, Config and QoL.

## Install or update

1. Close the game. Back up Rat Lab plugins outside the game folder. Move out duplicates and legacy files (`RatLab.dll`, `RatLab.Multiplayer.dll`). For v8 or earlier, move out all old Rat Lab plugins.
2. Extract **one** ZIP into the folder containing `Rat Game.exe`.
   - **First install** — `RatLab-v16.zip` includes BepInEx 5.4.23.5 and guides. Check for `winhttp.dll` beside the game executable.
   - **Compatible BepInEx 5 Windows x64 already installed** — use `RatLab-v16-Update.zip`. **Replace all** matching files regardless of date. Only the four plugins change.
3. Check `BepInEx/plugins/` for one copy each of `RatLab.API.dll`, `RatLab.Config.dll`, `RatLab.QoL.dll` and `RatLab.Advanced.dll`. Launch through Steam. Missing menu or skills? Check each player's `BepInEx/LogOutput.log` for all four at 0.0.16.

The update keeps the previous guides. To refresh them, extract just `RatLab-Docs/` from `RatLab-v16.zip`. The four plugins run without the optional map experiments or the practice room.

**Roll back** — Close the game, move out all four plugins and restore the previous set together. Keep BepInEx, settings and other mods. Recheck room rules.

## Check lobby rules and versions

With API and Config installed, **hosts and guests** can press **F8** while waiting in the lobby. You can also walk up to the **Mod settings** note on the wall in first person, aim at it and press **Use** (E by default).

- **Guests** see **Host rules (read-only)** on a separate local pause screen. Opening the regular pause menu still works as usual. Browse the host’s switches and values. Page titles and option names use the host’s language. Navigation, On/Off labels and module status use your language. Press **F8** or click **×** to return. Your own settings stay unchanged.
- **Everyone with the panel** can open **Mod status** to check the host’s API version, their own API version and how many players have reported. Look for **Host** and **You** in the list. Each page shows up to eight players. In **Module details**, use **Previous** and **Next** to review one player at a time.

**Match**, **Missing**, **Extra** and **Version mismatch** compare each player’s report with the host’s list. For a mismatch, the host’s version appears in parentheses. **Not detected** means the report needed for comparison is unavailable. The player may still have the mod. Reports cover loaded Rat Lab modules only. If you see **Waiting for host settings**, check that the host has the current API. **No additional host rules** means the page has arrived and there are no extra options to show.

## Host your first round

Open **RAT LAB → Room rules** on the title screen to set your own hosting defaults. In the lobby, only the host can edit the room’s rules. Turn on **Advanced Versus** (off by default). Settings save automatically and lock at round start.

Versus has one human chef. **Player limit** includes the host (default 16, range 2–32). Large lobbies and Steam play across computers still need testing.

Each round, the game draws one chef style and gives up to three rats a special role by default. In **Rat Roles**, change **Skilled rat cap** (0–10) or enable **Roles for all** to ignore it. With all ten roles on, the default three slots give a team of three or more rats one Vanguard, one Ranger and one Support. With Roles for all, the game draws from all eligible roles without repeats until it has assigned every available role. Only Scout, Trickster and Glider may repeat. A lone rat cannot be a Puppeteer or Magician. A lone rat can play Strongman if the host enables only that role.

The host can adjust 41 skill settings across **Chase Settings** (15), **Scouting & Support** (10), **Chef Settings** (11) and **Rush & Hunt** (5). **Reset this page** affects just that page. **Apply balance update** restores eight values for Echo, Scarecrow, Medium and Glider. It leaves the other 33 values alone. If an older configuration still gives Scarecrow 6 seconds, you can change just its duration to 10 seconds.

## Rat roles

Most skills use **Taunt** (F or D-pad Right). Follow on-screen prompts for custom bindings. Times below are defaults.

- **Trickster** — On the ground with empty hands, send a mirrored decoy and gain a burst of sprint acceleration.
- **Brawler** — Sprint without spending stamina for 4 seconds or tap Taunt 10 times to escape a grab. Both share a 45-second cooldown.
- **Puppeteer** — Disguise yourself as a nearby teammate or corpse. The chef grabs them instead. A live teammate can only watch and talk until the disguise ends.
- **Strongman** — Finish eating to build Power, even when full. A meal worth half a Fullness bar gives 50 Power. Start at 0 and store up to 100. Empty your hands and press Taunt to rush up to 1 m in the direction you face. You can rush alone. The first hit shoves the chef or tosses a free teammate forward. Walls stop you. The chef keeps their grip and can still grab you. Each rush costs 50 Power and starts a 5-second cooldown, even if you miss.
- **Scout** — See the chef and nearest revealed, unfinished goal through walls. Toggle off to save charge.
- **Glider** — Empty your hands. Walk into walls to climb, tap Jump to push off or hold Jump while falling to glide.
- **Wildcard** — Switch skills every 30 seconds. Some turns have no skill. You gain Power from eating only while your current skill is Strongman. Switching skills or reviving preserves Power and cooldowns. A new round resets them.
- **Medium** — Leave your body, even in the cage. Press Taunt near your purple outline before your reserve runs out (max 16 seconds) or your body dies.
- **Shaman** — While free, call lightning across the map to make the chef drop what they're holding.
- **Magician** — Spend 15% Fullness to swap with a random teammate, even while caught or caged. They take your place.

In the cage, only Medium and Magician can use their skills. Wildcard follows the current skill. While held, a Brawler can still break free and a Magician can still swap.

## Chef styles

The chef draws one of six styles. A one-rat round excludes Shepherd. Use **Sprint** (Left Shift or RT). Tap for most styles. Hold to aim as the Bowler. Start empty-handed unless you're the Shepherd or Bowler. **Use** defaults to E. F controls the flashlight.

- **Echo** — After a 1.8-second warning, mark free rats still running. If you hit anyone, tap **Sprint** again with empty hands within 6 seconds of that first check. The second strike warns only the rats you marked. After 0.4 seconds, it roots those still detectable for 0.6 seconds and marks their new positions. Each marker lasts 1.5 seconds by default.
  - **As a rat**, stop to dodge the first strike. Stopping won’t save you from the second. Hide in a container before it lands. A new body after a revive is safe. While rooted you can still turn, fall and use nearby objects, but you can’t walk or jump.
- **Scarecrow** — Leave a robot chef decoy with your proximity music. Tap Sprint again within 10 seconds to return to it. You cannot grab during the 0.8-second windup or for 1 second after landing.
- **Phantom** — Two bells fade you out in 0.7 seconds. Tap Sprint or Use while invisible to fade back in over 1.05 seconds with three bells. Walking and crouch-walking acceleration drops to 70% of normal during either transition, rises to 130% while fully invisible and returns to normal once visible. Going prone is unchanged. Press Use again to grab. There is no cooldown.
- **Shepherd** — Release a conscious rat you're holding to recruit one **Mole** per round. Another active rat must be outside the cage. The Mole wins with the chef and uses Taunt to ping visible free rats. Even when full, the Mole can finish a meal to take 3 seconds off the current ping cooldown, down to zero. Interrupted meals give no reduction. Nothing carries over to the next ping.
- **Bowler** — Hold **Sprint** to aim and release to throw. Only you see the arc and predicted first contact. Turn to adjust your aim, up to 6 m. Holding longer adds no range. A live rat stuns itself and the first rat it hits for 2 seconds. A corpse only stuns the target. Poison affects at most one rat and costs a dose only on a hit. A successful throw starts cooldown, even if you miss. Dropping or switching items, losing your grip or opening the menu cancels aim without a cooldown.
- **Hunter** — Start an 8-second Hunt. Look down and follow fresh pawprints with empty hands for a 25% movement boost. You can grab any rat. Crossing tracks, running against them or carrying something gives no trail boost. Prints stay on the ground and cannot be seen through walls.

Hunt starts its cooldown when activated. Echo, Scarecrow, Bowler, Hunter and the Mole’s ping use the opening rat count. The base cooldown is 30 seconds for 1–7 rats, 26 for 8–11 and 22 for 12 or more. Using Echo’s second strike extends the original cooldown by 5 seconds even if it misses. Skipping it costs nothing extra.

During Hunt, each live caged rat counts immediately, up to three. Prints last 4 seconds plus 0.5 seconds per caged rat. Each adds 5 percentage points to the trail boost and increases other rats’ normal Fullness drain and sprint cost outside the cage by 10% of the original cost. With two caged, the chef gains 35% acceleration on the trail and sprinting costs rats 24% stamina per second instead of 20%. Rat speed stays the same. Rescues reduce the bonus immediately. The Mole is exempt.

**Rush & Hunt** lets the host set Rush cooldown (1–60 s), Rush cost (10–100 Power), Hunt duration (2–20 s), Trail speed (5–60%) and Drain per rat (0–20%).

**Move empty cage** is off by default. If enabled, approach a closed, empty cage with empty hands. Aim at the door or the cage body. Follow the on-screen prompt and hold **Use** (E by default) for 0.8 seconds. Other regular interactions take priority. Releasing the key or looking away cancels the move. A successful move starts a 60-second cooldown.

## Map & Goals

Press **Tab** for the rooms of revealed goals. Goal sites and the revive circle shuffle independently by default. Eight layouts for the bell, phone and ring box combine with two alarm positions and two junction box positions for 32 arrangements. Check the entrance or the west bookcase in the dining room for the alarm. The junction box stays in Storage, sometimes on the east wall. Doors and rat tunnels stay put.

- **Enhanced traps** (on) — Check the translucent preview of the original trap, then press Place (right mouse button by default). The trap stays where it was triggered. An orange ring marks the spot for the chef for 3 seconds. Once clear, aim at it empty-handed and press Place to reset it. This does not heal the rat.
  - **If you’re injured**, you’ll let out a short squeak of pain after moving continuously for 0.4 seconds once awake. Squeaks are at least 2 seconds apart. Stop moving to stay quiet. Walk a total of 12 m to recover. Pausing keeps your progress. Only horizontal movement counts. Being carried, jumping, teleporting and swapping don’t count.
  - **To help a teammate**, approach with empty hands, aim at the injured rat and hold Use for 1 second. The prompt reads **Treat injury** or, if they’re still stunned, **Revive and treat injury**.
- **Mixed math puzzles** (on) — The office computer keeps the original number of problems. Aim at a digit and press Use once to wake the screen. Enter the missing number, then use Enter on the in-game keypad. Expect addition, subtraction, multiplication and missing terms. For `?+9 = 14`, enter 5. A wrong answer clears your input and keeps the problem.
- **Goal lock** (off) — Finish a main goal to pause the others for 15 seconds (range 1–60). The final goal counts immediately. Rescues, skills and revives still work.
- **Bonus goals** (off) — The game picks one shared challenge, with equal odds when both are available. Run both microwaves in Kitchen and Storage at the same time with the doors closed, or have rats drop one paper ball into each restroom toilet. Dropping two in the same toilet only counts once. The game falls back to microwaves if restroom goals conflict or paper runs short. If both challenges are unavailable, the progress display stays hidden. Neither challenge costs a star or changes victory conditions.

## Separate practice room

Practice starts on **X** (Magician). Use a standalone practice copy only. Press **H** for the menu or **R** to retry. These shortcuts only work in practice.

| Key | What to try |
| --- | --- |
| **O** (letter) | Hold the right mouse button to finish the cheese, then press **F** to rush. **T** switches targets. **G** gives you another piece when empty-handed. **0** (digit) is Medium. |
| **6**, then **V** | Cycle to Hunter. Press **Left Shift** and follow the moving rat. Press **G** to cycle through 0–3 caged rats. |
| **6**, then **V** | Cycle to Shepherd. Press **Left Shift** to recruit the rat, then **F** to ping. Switch back to the Mole with **G**, press **Y** for a cheese wedge and hold the right mouse button to finish it. |
| **6** / **8** | Cycle to Echo in lesson **6**. Tap **Left Shift** to mark the running rat, press **G** to stop it and tap **Left Shift** again. In lesson **8**, keep running through the first warning to experience the root. |
| **6**, then **V** | Cycle to Bowler. Hold **Left Shift** to adjust the arc and release to throw. Press **G** to switch between a live rat, a corpse and a bottle. |
| **M** | Place a trap, then press **G** to trigger it. **T** cycles through the injured rat, a teammate and the chef. Hold **E** as the teammate to treat the injury. |
| **,** / **.** | Comma starts computer practice. Period starts the toilet challenge. Press **G** to get paper and **G** again to drop it. **T** switches sides. |
| **K** / **=** | **K** starts microwave practice. **=** starts the restaurant tour. Press **T** to visit the next station. |

## Language

The four plugins use Simplified Chinese for either Chinese game setting and English otherwise. Guest rule pages keep the host’s page titles and option names. Extended offline guides are in Chinese. The separate practice room isn't fully translated. Keep it out of your Steam installation.
