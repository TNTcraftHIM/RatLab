# Rat Lab v15 · Quick start

Unofficial mod for Rat Game · Steam on Windows x64 · Game Build 27255890 · Plugins 0.0.15

**Advanced Versus needs all four plugins at the same version on every PC.** For player limits, chef rotation and rescue options alone, only the host needs API, Config and QoL.

## Install or update

1. Close the game. Back up Rat Lab plugins outside the game folder. Move out duplicates and legacy files (`RatLab.dll`, `RatLab.Multiplayer.dll`). For v8 or earlier, move out all old Rat Lab plugins.
2. Extract **one** ZIP into the folder containing `Rat Game.exe`.
   - **First install** — `RatLab-v15.zip` includes BepInEx 5.4.23.5 and guides. Check for `winhttp.dll` beside the game executable.
   - **Compatible BepInEx 5 Windows x64 already installed** — use `RatLab-v15-Update.zip`. **Replace all** matching files regardless of date. Only the four plugins change.
3. Check `BepInEx/plugins/` for one copy each of `RatLab.API.dll`, `RatLab.Config.dll`, `RatLab.QoL.dll` and `RatLab.Advanced.dll`. Launch through Steam. Missing menu or skills? Check each player's `BepInEx/LogOutput.log` for all four at 0.0.15.

**Roll back** — Close the game, move out all four plugins and restore the previous set together. Keep BepInEx, settings and other mods. Recheck room rules.

## Host your first round

Open **RAT LAB → Room rules** on the title screen. In the waiting lobby, only the host can press **F8** or use the **Mod settings** note to edit rules. Turn on **Advanced Versus** (off by default). Settings save automatically and lock at round start.

Versus has one human chef. **Player limit** includes the host (default 16, range 2–32). Large lobbies and Steam play across computers still need testing.

Each round, the game draws one chef style and gives up to three rats a special role by default. In **Rat Roles**, change **Skilled rat cap** (0–9) or enable **Roles for all** to ignore it.

## Rat roles

Most skills use **Taunt** (F or D-pad Right). Follow on-screen prompts for custom bindings. Times below are defaults.

- **Trickster** — On the ground with empty hands, send a mirrored decoy and gain a burst of sprint acceleration.
- **Brawler** — Sprint without spending stamina for 4 seconds or tap Taunt 10 times to escape a grab. Both share a 45-second cooldown.
- **Puppeteer** — Disguise yourself as a nearby teammate or corpse. The chef grabs them instead. A live teammate can only watch and talk until the disguise ends.
- **Scout** — See the chef and nearest revealed, unfinished goal through walls. Toggle off to save charge.
- **Glider** — Empty your hands. Walk into walls to climb, tap Jump to push off or hold Jump while falling to glide.
- **Wildcard** — Switch skills every 30 seconds. Some turns have no skill.
- **Medium** — Leave your body, even in the cage. Press Taunt near your purple outline before your reserve runs out (max 16 seconds) or your body dies.
- **Shaman** — While free, call lightning across the map to make the chef drop what they're holding.
- **Magician** — Spend 15% Fullness to swap with a random teammate, even while caught or caged. They take your place.

## Chef styles

Tap **Sprint** (Left Shift or RT). Start empty-handed unless you're the Shepherd or Bowler. **Use** defaults to E. F controls the flashlight.

- **Echo** — After a 1.8-second warning, mark rats still running. Rats can stop to avoid detection.
- **Scarecrow** — Leave a decoy. Tap Sprint again within 6 seconds to return to it.
- **Phantom** — Two bells hide you. Tap Sprint again for three bells. Once visible, press Use to grab.
- **Lunge** — Dash toward the crosshair, then grab when you stop.
- **Tripwire** — Set an alarm on flat ground. Rats and loose items can trigger it.
- **Shepherd** — Release a conscious rat you're holding to recruit one **Mole** per round. Another active rat must be outside the cage. The Mole wins with the chef and uses Taunt to ping visible free rats.
- **Bowler** — Throw a live rat or corpse to stun another rat, or a poison bottle to poison one.

## Map & Goals

Press **Tab** to check goal locations. Goal sites and the revive circle shuffle by default. The computer stays in the office.

- **Goal lock** (optional) — Finish a main goal to pause the others for 15 seconds (range 1–60). The final goal counts immediately. Rescues, skills and revives still work.
- **Bonus goals** (optional) — Run the Kitchen and Storage microwaves simultaneously. This challenge doesn't affect victory.

The four plugins use Simplified Chinese for either Chinese game setting and English otherwise. Extended offline guides are in Chinese. The separate practice room isn't fully translated. Keep it out of your Steam installation.
