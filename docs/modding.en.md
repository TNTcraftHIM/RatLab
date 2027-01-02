# Extending Rat Lab

[中文](modding.md)

Rat Lab is an unofficial BepInEx mod for Rat Game. This page is for people who know a little C#, have used BepInEx mods and have never seen this project. Work from top to bottom. Get a sample running first, then turn it into your own mod.

- **What works today.** React to round start, rat taunts and round end. Add a settings page or nest it under another mod’s tab. Register new rat roles, chef styles or [individual restaurant tasks](#add-a-restaurant-task).
- **What the public API doesn’t cover.** Registering maps in the multiplayer menu or changing the role draw. See [Section 6](#6-what-is-not-possible-yet).

This guide uses `RatLab.API.dll` from the Rat Lab 1.0.0 release on GitHub. The repository includes six sample plugins (TeaBreak, PepperRat, BellChef, BringALight, VehicleBase and CheeseCart). The examples have yet to be tested across PCs. The linked reference pages are in Chinese.

## 1. Set up

You need Rat Game on Windows x64, BepInEx 5.4.23.5, the five Rat Lab DLLs and the [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0). Install the first three using the [1.0.0 install guide](https://github.com/TNTcraftHIM/RatLab/blob/e7c0a61bd9f5bc4e5dd191436af87b402adbb9d9/docs/install.en.md) and check that the game starts. If you build against `RatLab.API.dll` from the [1.0.1 release candidate](install.en.md), the sample plugins will require Rat Lab 1.0.1 or later.

These are the DLLs you compile against. The game folder is the one with `Rat Game.exe` in it. The profile folder belongs to the profile selected in your mod manager. You can open it from the settings page in r2modman. The mod manager column follows r2modman's install rules. The Rat Lab package has not been tested with a mod manager yet, so go by where the files really are on your PC.

| DLL | Manual install | Mod manager install |
| --- | --- | --- |
| `BepInEx.dll` | `BepInEx\core\` in the game folder | `BepInEx\core\` in the profile folder |
| `RatLab.API.dll` | `BepInEx\plugins\` in the game folder | `BepInEx\plugins\TNTcraftHIM-RatLab\` in the profile folder |
| `Assembly-CSharp.dll`, `Unity.Netcode.Runtime.dll`, `UnityEngine.dll`, `UnityEngine.CoreModule.dll`, plus `UnityEngine.PhysicsModule.dll` whenever your code touches `CharacterController`, colliders or raycasts (as in PepperRat and BellChef) | `Rat Game_Data\Managed\` in the game folder | Same place, still in the game folder |

**Build the Tea Break sample first.** Copy the whole [examples/TeaBreak](../examples/TeaBreak) folder out of the repository, for example to `D:\Mods\TeaBreak`. Inside the repository it would pick up the repository's own build settings. Then open PowerShell.

~~~powershell
cd D:\Mods\TeaBreak
# Manual install
dotnet build ./TeaBreak.csproj -c Release "-p:GameDir=D:\SteamLibrary\steamapps\common\rat game"

# Mod manager install. Replace all three paths with your own
$game = 'D:\SteamLibrary\steamapps\common\rat game'
$mods = 'D:\r2modman\RatGame\profiles\Default'
dotnet build ./TeaBreak.csproj -c Release "-p:GameDir=$game" "-p:BepCore=$mods\BepInEx\core" "-p:ApiDll=$mods\BepInEx\plugins\TNTcraftHIM-RatLab\RatLab.API.dll"
~~~

**Then check that it loaded.**

1. Close the game. Copy `bin\Release\netstandard2.1\Example.TeaBreak.dll` into the `BepInEx\plugins\` folder from the table.
2. Start the game. Open `LogOutput.log` in the same `BepInEx` folder and search for `Loading [Tea Break 1.1.0]`. If that line is there, the plugin loaded. If not, search for `Could not load [Tea Break`. That line names the missing GUID and the lowest version it accepts.
3. Host a normal Versus lobby and open **F8 → More**. The list has an entry called **Tea Break**.

## 2. React to a round and add a settings page

This is a complete plugin. Each time a rat held by the chef taunts (**F** by default), it has a one in N chance to slip out. You set N on the settings page. With N at 1 the first press always works, which is handy for testing. Make another copy of the TeaBreak folder, delete `TeaBreak.cs` and create `SlipperyRats.cs`. In the `.csproj`, change `AssemblyName` to `YourName.SlipperyRats` and `Version` to `1.0.0`. The build command stays the same. If the compiler reports CS0012, a type in an assembly you don't reference, add the DLL it names from `Rat Game_Data\Managed\` to the `.csproj` in the same way.

~~~csharp
using System;
using BepInEx;
using BepInEx.Configuration;
using RatLab.API;

namespace YourName;

[BepInPlugin(Id, "Slippery Rats", Version)]
[BepInDependency(Panel.Id, Panel.Version)]
public sealed class SlipperyRats : BaseUnityPlugin
{
    public const string Id = "yourname.slipperyrats", Version = "1.0.0";
    private ConfigEntry<int> _setting;
    private IDisposable _page;
    private int _odds;

    private void Awake()
    {
        _setting = Config.Bind("Rules", "Odds", 5, "A held rat slips out once in this many taunts, 0 = off");
        _page = Panel.RegisterOptions(Id, "Slippery Rats", Draw);
        Round.Started += OnStarted;
        Round.Taunted += OnTaunted;
    }

    private void OnDestroy()
    {
        Round.Taunted -= OnTaunted;
        Round.Started -= OnStarted;
        _page?.Dispose();
    }

    private void Draw(Panel panel)
    {
        int odds = panel.Step("Slip out once in N taunts (0 = off)", _setting.Value, 0, 20);
        if (odds != _setting.Value)
            _setting.Value = odds;
    }

    private void OnStarted(GameManager game)
    {
        _odds = _setting.Value;
        Logger.LogInfo($"Round {Round.Id} started, odds 1 in {_odds}");
    }

    private void OnTaunted(RatController rat)
    {
        if (_odds > 0 && rat.IsHeldByChef && UnityEngine.Random.Range(0, _odds) == 0)
            Capture.TryEscape(rat, 1.25f, 0.5f);
    }
}
~~~

**Which code runs on whose PC**

- `Round.Started`, `Round.Taunted` and `Round.Ended` **fire on the host's PC only**, and only in a normal Versus round. Guests (the players who join), co-op, Party and test rounds never get them. On a guest, `Round.Active` is always `false`.
- The host also owns the settings page. Guests who press F8 see text sent by the host. They never run your `Draw` and don't need your plugin for it.
- In the lobby, `Draw` is called several times a second, even when the page is closed. Write a setting only when it changed and do nothing else there. Copy your settings when the round starts and use that copy for the whole round.
- `Capture.TryEscape` uses the game's own drop action. The two numbers mean the chef can't grab anyone for 1.25 seconds and this rat can't be grabbed for 0.5 seconds. It returns `true` only when both sides have really let go.
- Rat Lab's own roles use the taunt key too. To test your plugin alone, turn off **Versus roles** under **F8 → Match**.

For more controls, subpages and text in two languages, see the [settings reference](api.md#设置与规则的归属) and the [translation example](localization.md#给扩展作者的最小例子). Event order and restarts are covered in [round events](api.md#房主对局事件).

## 3. Multiplayer

Everyone needs the same version of all five Rat Lab plugins. The table below covers the event plugin from Section 2. A missing copy won’t block the round. Plugins that register roles or [tasks](#add-a-restaurant-task) report their versions automatically. The task draw also checks which tasks each PC registered.

| Who has your plugin | What happens |
| --- | --- |
| Only the host | Events and the settings page work. Everyone sees actions the game syncs by itself, such as the drop above. Only the host gets visuals, sounds and UI you made yourself |
| Only a guest | The `Round` events never fire. It is as if the plugin weren't there |
| Everyone | Your code is now on the guests' PCs, but it doesn't know what happened on the host until you send a message |

**What `[LobbyModule]` does.** Put it on your plugin class. Each player who has the plugin then reports its GUID and version to the host on entering the lobby, and everyone can see it under **F8 → Players**. It doesn't install anything for anyone and doesn't keep anyone out. Leave it off if your plugin only matters on the host, only adds a settings page or only changes your own screen. Each player's list holds 2 KiB, shared by all mods. Entries that don't fit are dropped and count as missing.

**How to check versions.** If your event plugin needs everyone to have it, add `[LobbyModule]` to the class, check once in `OnStarted` and keep the answer.

~~~csharp
string issue = Panel.MatchVersionIssue(Id, Version);
_everyoneReady = issue == null; // a bool field you add, used for the whole round
if (issue != null)
    Panel.Notify("Slippery Rats is off this round · " + issue);
~~~

`null` means everyone reported the same version of the Rat Lab Core API and of your plugin. Otherwise you get the first player with a problem and the reason. Only the host can ask. The reports are cleared once `Round.Started` has finished, so asking later always fails. Each PC reports its own version, so a match does not prove the DLLs are identical.

**How to show effects to guests.** For non-role plugins, Rat Lab has no call that sends messages for you. Use [custom messages](https://docs.unity3d.com/Packages/com.unity.netcode.gameobjects@2.4/manual/advanced-topics/message-system/custom-messages.html) from Netcode for GameObjects, which the game already includes. Start the channel name with your own GUID and change its number when the contents change, for example `yourname.slipperyrats.2`. Guests have no round-start event, so your messages also have to tell them when to begin and stop. On arrival, check that the host sent the message and that the length is right. [LobbySync](../src/RatLab.API/LobbySync.cs) shows how Rat Lab does it. That file is internal, so learn from it but don't call it. If your mode can't handle players joining midway, implement [`IOpeningRoster`](api.md#锁定开局名单) on your plugin class. (For roles, see [Section 4](#4-add-a-role): roles join lobby version checks automatically and have built-in signals, so they don't need `[LobbyModule]` or raw NGO custom messages.)

## 4. Add a role

Start with the Pepper Rat sample in [examples/PepperRat](../examples/PepperRat) ([README](../examples/PepperRat/README.md), [PepperPlugin.cs](../examples/PepperRat/PepperPlugin.cs), [PepperRat.csproj](../examples/PepperRat/PepperRat.csproj), [Text/pepper.tsv](../examples/PepperRat/Text/pepper.tsv)). It registers an active rat role that tosses pepper at the aimed chef — or the nearest chef within range — blocking grabs for a few seconds and showing a localized notice on that chef's screen.

**1. Copy outside the repo and build**

Copy the whole `examples/PepperRat` folder (including `Text/`) outside the repository, for example to `D:\Mods\PepperRat`, and build it:

~~~powershell
cd D:\Mods\PepperRat
dotnet build ./PepperRat.csproj -c Release "-p:GameDir=D:\SteamLibrary\steamapps\common\rat game"
~~~

For a mod manager install, pass `-p:BepCore=...` and `-p:ApiDll=...` as in Section 1. Copy `bin\Release\netstandard2.1\Example.PepperRat.dll` into `BepInEx\plugins\` on every PC alongside matching Rat Lab plugins. Host a normal Versus lobby and open **F8 → Rats** to find **Pepper Rat** and its `cooldown`, `range` and `block` sliders.

**2. How the three pieces fit together**

An external role consists of a `RoleInfo` registration plus three callbacks. Call `Roles.Register(this, ...)` in `Awake` and dispose the handle in `OnDestroy`:

~~~csharp
private void Awake() => _role = Roles.Register(this,
    new RoleInfo("pepper", new TextTable(typeof(PepperPlugin), "pepper"))
    {
        Side = RoleSide.Rats,
        Duty = RoleDuty.Support,
        Cooldown = new RoleNumber("cooldown", initial: 45, min: 15, max: 120, step: 5),
        Numbers = new[] { Range, Block },
        Logic = () => new PepperLogic(),
        View = () => new PepperView(),
        Received = OnReceived
    });

private void OnDestroy()
{
    _role?.Dispose();
    _role = null;
}
~~~

- **`RoleLogic` (host-only).** One instance is created per player who draws the role, per round, on the host's PC only, so round state lives in plain fields. `OnUse(in RoleUse use)` runs when the player presses the skill key and cooldown/situation checks pass; call `Refuse(key)` first when only the host knows why, then return `false` to cancel without spending cooldown. `PepperLogic` checks `use.Target` first, falls back to the nearest chef in range, calls `Capture.GuardThisRound()` and `Capture.BlockGrabs(near, Number(PepperPlugin.Block))`, sends `SignalTo(near, PepperPlugin.CodeSneeze)` to the chef, and calls `Say("pepper.hit")` for the caster.
- **`RoleView` (player-only).** Runs on the role owner's PC and cannot read `RoleLogic` fields directly — send signals for anything the view needs. `Target()` uses `Nearest(60f, range, ...)` to highlight a target and pass it as `use.Target`; `Blocked()` returns a TSV key such as `"pepper.nobody"` when the button should show as blocked (display-only; `OnUse` must still validate on the host).
- **`Received` (recipient PC).** Static callback `Action<RoleSignal>` invoked on whichever PC receives `SignalSelf`, `SignalTo` or `SignalAll` (and before `RoleView.OnReceive` if sent to the owner). Always check `signal.Code` first before reading a payload or calling `signal.Say("pepper.sneeze")`.
- **Bilingual table.** `Text/pepper.tsv` is UTF-8 and tab-separated with `key`, `Chinese (Simplified)` and `English` columns, supplying `pepper`, `pepper.use`, optional `pepper.tip`, each `pepper.<number-key>` and in-round notices. Placeholders like `{key}`, `{cooldown}`, `{range}` and `{block}` are filled automatically using the round's scaled values.

**3. Traps we hit while writing the samples**

- **Missing `UnityEngine.PhysicsModule.dll` causes `CS0012`.** Whenever code touches `CharacterController` (such as `rat.CharacterController` or `chef.CharacterController`), colliders or raycasts, add `$(Managed)/UnityEngine.PhysicsModule.dll` (`Private="false"`) to `.csproj`.
- **Remove wildcard `.tsv` items and embed with `LogicalName`.** Put both lines in `.csproj`:
  ~~~xml
  <EmbeddedResource Remove="Text/*.tsv" />
  <EmbeddedResource Include="Text/pepper.tsv" LogicalName="RatLab.pepper.tsv" />
  ~~~
  `LogicalName` must be `RatLab.<name>.tsv` (case-sensitive) matching `new TextTable(typeof(PepperPlugin), "pepper")`. The table name does not have to match the role name.
- **If registration fails, check the exception in `Awake`.** `Roles.Register` lists the problems found by `RoleCheck` in one `ArgumentException`.
  - The plugin GUID can be up to 64 characters long and the role name up to 63. Role names and number keys allow only lowercase `a-z`, `0-9` and `-`.
  - Number keys cannot be `key`, `target`, `distance`, `use`, `tip`, `note` or `card`. Only `Cooldown` can use the key `cooldown`.
  - Each `RoleNumber` must reach both its initial and maximum values in whole steps from the minimum. Check that `(Initial - Min) % Step == 0` and `(Max - Min) % Step == 0`.
  - The TSV must include `<role>` and a `<role>.<number>` row for each registered number. Active roles also need `<role>.use`.
- **Guard grabs before blocking, and check `SpawnManager` before `TryGet`.** Call `Capture.GuardThisRound()` before `Capture.BlockGrabs(...)` (doing it in `OnUse`, as PepperRat does, is fine). Before calling `NetworkObjectReference.TryGet(...)` inside `Received`, check `NetworkManager.Singleton && NetworkManager.Singleton.SpawnManager != null` to guard against disconnect/teardown races.
- **Always filter `Situation.Away`, and don't gate `View.OnReceive` on `Active`.** When picking targets, check `(SituationOf(target) & Situation.Away) == 0` (test only the flags you care about rather than comparing the whole enum against `Situation.None`). Also, when the host plays the role, a `SignalSelf`/`SignalAll` sent inside `OnUse` is delivered synchronously to `View.OnReceive` **before** `OnUse` returns and flips `Active` to `true`; record the signal state in `View.OnReceive` and check `Active` in `OnTick`, `Status` or `Hint` instead.
- **Lobby checks are automatic, and settings stay in your own `.cfg`.** Plugins calling `Roles.Register` join lobby version checks automatically without `[LobbyModule]`. If any player lacks the mod or runs a different version, only that plugin's roles are omitted from the draw while all other roles work normally. Role toggles and `RoleNumber` values are saved in `BepInEx\config\<guid>.cfg` (such as `example.pepperrat.cfg`), leaving nothing behind in Rat Lab's configs if uninstalled.

For the full member-by-member reference, `Situation` flags, reserve roles and callback ordering, see the [role API reference](api.md#职业接口).

### Chef styles

For a stateful chef style, see [Bell Chef](../examples/BellChef/README.md) ([BellPlugin.cs](../examples/BellChef/BellPlugin.cs)). It sets `Side = RoleSide.Chef` and shows several features beyond Pepper Rat:

- **`Cooldown = null` inherits the universal chef cooldown** (scaled by starting rat count and readable via `RoleLogic.Cooldown`). No `bell.cooldown` row is needed in the TSV, while `{cooldown}` still expands to the round's universal cooldown.
- **`Duration` and `AllowWhile = Situation.Carrying`** give the skill an active window that can be cast while holding a rat or item.
- **Distinguishing manual cancel from automatic stops.** `OnAgain` sets `_manualCancel = true` and calls `Stop()`. Inside `OnStop()`, only `manualCancel && Left > 0f` refunds `Wait`, so automatic stops (target hiding, stun or round end) do not refund cooldown.
- **`NetworkObjectReference` payload and full `RoleView`.** `BellLogic` packs `NetworkObjectReference` into a `[StructLayout(LayoutKind.Sequential)]` unmanaged struct for `SignalAll<T>`, and `Received` checks `NetworkManager.Singleton && NetworkManager.Singleton.SpawnManager != null`, `TryGet` and `obj.IsOwner` so only the marked rat gets the warning. `BellView` combines `Target`, `Blocked`, `Hint`, `Status` and `Boost` (`Boost` resets automatically when the role changes or ends).

### Base frameworks and nested add-ons

Non-role plugins can still cooperate with roles and split into a base plugin plus add-ons, as in [Vehicle Base](../examples/VehicleBase/README.md) and [Cheese Cart](../examples/CheeseCart/README.md):

- **To check that everyone has the same version** of a non-role plugin, add `[LobbyModule]` to its class and have the host call `Panel.MatchVersionIssue(Id, Version)` in `Round.Started`. Both samples just log the result.
- **Use `Round.Occupy` to mark a body as away.** On the host during an active round, check `Round.SituationOf(rat)` against `Away | Held | Caged | Trapped | Ghost`, verify `rat && rat.IsSpawned` (never pass `null`, which throws `ArgumentNullException`), and hold the `IDisposable` returned by `Round.Occupy(rat)`. While held, the body carries `Situation.Away`, blocking its own role skill and preventing other roles from targeting it; dispose the handle on dismount, expiry, stun/death/capture, `Round.Ended` or plugin unload. Keep two details in mind:
  1. `Round.Occupy` replicates `Situation.Away` to guests through `RatLab.Advanced` while **Versus roles** are enabled; if `RatLab.Advanced` is not installed or **Versus roles** are turned off, guests do not receive `Away` (only the host sees it).
  2. Native chef grabs (`Capture.PickUp`) do not automatically avoid `Situation.Away` bodies; a vehicle or mini-game plugin that leaves the body in-world must move or disable its pickup collider, or dismount on grab (as `VehicleBase` does in `Update()`).
- **Nest add-on settings under the base plugin's F8 tab.** Build and install the base DLL first, then compile the add-on referencing it and register its page with `Panel.RegisterOptions(Id, Text, "title", DrawPage, BasePlugin.Id)` (`VehicleBasePlugin.Id` in Cheese Cart). Once an add-on registers under the base plugin, the base promotes to its own top-level F8 tab listing the base and its add-ons on the left, while each plugin keeps its own `.cfg`.

## Add a restaurant task

Rat Lab includes **seven extra tasks**. [Bring a Light Home](../examples/BringALight/README.md#how-it-works) is a separate sample plugin. Copy the entire [BringALight](../examples/BringALight) folder outside the repository and build [BringALight.csproj](../examples/BringALight/BringALight.csproj) using the paths from Section 1. Everyone installs the same `Example.BringALight.dll` in `BepInEx\plugins\` and restarts the game.

**1. Get into the draw**

Host a restaurant Versus lobby. Enable **F8 → Match → Task variants** and **Tasks → More tasks**. The seven built-in switches stay on the Tasks tab. Find plugin tasks under **More → Roles & Tasks**. Each switch defaults to on and lives in the author’s own configuration file. For this example, look for `Enabled` under `[Task.bring-light]` in `BepInEx/config/example.bringalight.cfg`.

Register on every PC. Registration handles the lobby report, so you can omit `[LobbyModule]`. The host checks [each plugin’s version and registered task names](protocol.md#外部任务编号). A missing report, a version mismatch or a different set of task names under the same version excludes only that plugin’s tasks. Register the same tasks everywhere and let the host choose which ones to enable. Enabled tasks that pass the scene check enter the draw. A selected task replaces an available slot and leaves the star count unchanged.

**2. Register the task**

Keep the API dependency from Section 1 and check that your copy of `RatLab.API.dll` includes the task API. The [sample plugin](../examples/BringALight/BringALightPlugin.cs) calls [`Tasks.Register`](../src/RatLab.API/Tasks.cs) in `Awake`, saves the returned `IDisposable` in the plugin’s `_registration` field and calls `_registration?.Dispose()` in `OnDestroy`.

~~~csharp
var words = new TextTable(typeof(BringALightPlugin), "bringlight");
_registration = Tasks.Register(this, new TaskInfo("bring-light", words)
{
    Logic = () => new BringALight(),
    CanOffer = BringALight.CanOffer,
    Location = Location.Multiple,
    Nearest = Nearest
});
~~~

- **Identity and text.** The plugin GUID and task name determine the task ID. Keep both stable after release. Use a unique name within your plugin, 1–63 characters drawn from `a-z`, `0-9` and hyphens. The [text table](../examples/BringALight/Text/bringlight.tsv) needs a title (`bring-light`), instructions (`bring-light.detail`) and a completion message (`bring-light.complete`). Each nonempty translation of the completion message must include `{0}` for the player’s name.
- **Eligibility.** Registration copies [`TaskInfo`](../src/RatLab.API/TaskInfo.cs). The host calls the optional `CanOffer` before the draw. Inspect the scene without changing it. This sample checks for an unheld lighter a rat can pick up.
- **Mutually exclusive tasks.** When tasks compete for the same base-game item, use its `ItemId` as the group name, for example `ExclusiveGroups = new[] { "lighter" }`. For tasks competing for fire sources, share `ratlab.fire` with **Relight the candles** and **Burn paper balls**. Tasks sharing any group cannot be drawn together, even in reserve slots. Group names are case-sensitive and follow the same character and length limits as plugin GUIDs. This sample only moves a lighter. Players can still use it afterward, so it needs no exclusive group.
- **Finding targets.** This sample uses `Location.Multiple` for targets in several places. Each PC may call `Nearest` every frame. To avoid scanning the entire scene each time, the sample refreshes its local list of lighters at most once per second. Each call rechecks positions and availability, returning the usable lighter closest to the observer or `null` if none is available. The sample clears the cache when the scene or plugin unloads.
- **Event-driven progress.** The host calls the required `Logic` factory only for a selected task, creating a fresh [`TaskLogic`](../src/RatLab.API/TaskLogic.cs) for the round. The task may still be in reserve. If you subscribe to game events, check the protected `CanProgress` property at the start of each handler with `if (!CanProgress) return;`. Count progress only while the task is revealed, unlocked and unfinished.
- **Completion.** Once the task is revealed and unlocked, the host polls `TryComplete(game, out completedBy)` in `ServiceTask.Tick`, outside the game’s scoring loop. Return `false` until the task is done, then set the actual finisher and return `true`. Rat Lab remembers the first success. The game reads that result, deducts the star and awards credit. Avoid changing the score or querying the current goal list inside the callback.
- **Cleanup.** The host disposes of the rule after the game confirms completion, including when the tarot card **The World** completes the task. If `TryComplete` throws while the task is unfinished, the host restores the original task in that slot without deducting a star or awarding points. Replacement and round exit also release the rule. Use `TaskLogic.Dispose()` to unsubscribe, remove temporary objects and clear round state. See the [task API reference](api.md#单任务接口).

**3. Try it as a guest**

The game notifies both the chef and the rats when a task is complete. While the task is in progress, the task API does not automatically mark its location for the chef. If your task needs an early warning, decide when and how your plugin should send it.

Wait for the task to appear. Return empty-handed and check that it stays open. Then have a guest pick up a lighter outside the nest and carry it home. **Hold on until the completion message appears.** The host must see the same rat carrying the same lighter outside the nest and then inside. Check the completion message on both PCs, the star deduction and the guest’s score. This example uses the game’s synchronized item ownership. Your plugin must [send its own messages](#3-multiplayer) for custom state, progress updates and effects.

<a id="4-make-a-map"></a>
<a id="5-make-a-map"></a>

## 5. Restaurant layouts in multiplayer

The first release includes five plugins — API, Config, QoL, Advanced and Rooms. Hosts choose a built-in layout under **F8 → Maps → Restaurant layout**. Rooms offers six choices covering fifteen restaurant layouts, plus room extensions and dining dividers. The host sends the [layout code and seed](protocol.md#消息与编号) to guests.

<a id="maps-from-a-plugin"></a>

The first release has no map loader, scene snapshot API or drawing importer. Multiplayer rounds do not read a local `Practice.room` file. If your plugin used the map API in earlier development builds, remove the references, dependency declarations and calls before rebuilding. Support for custom maps and assets is still under consideration for future releases.

<a id="5-what-is-not-possible-yet"></a>

## 6. What is not possible yet

| What you want | Why not | What you can do today |
| --- | --- | --- |
| Add a map to the multiplayer menu | `RatLab.Rooms` has no public map registration API | To contribute a built-in layout, see the [development guide](adding-content.md) |
| Change how roles are drawn | The draw is internal code | The host chooses eligible roles under **F8 → Rats** and **Chef**, and can toggle **Roles for all** under **Match → Versus roles** |
| Replace every goal through `Tasks.Register` | Registration adds a candidate to the draw | To manage the entire set of goals, keep using [`IGoalOverride`](api.md#谁接管本局任务). Rat Lab pauses its roles and task variants for that round |

If you need an API that’s missing, describe what you want to do on [GitHub Issues](https://github.com/TNTcraftHIM/RatLab/issues).

<a id="6-publish-your-plugin"></a>

## 7. Publish your plugin

**Pick your own GUID.** Use `author.modname` with only English letters, digits, dots, hyphens and underscores, up to 64 characters. Don't change it after release, because your settings file and other mods' dependencies use it. Don't start it with `ratlab.`. That prefix marks Rat Lab's own modules and is added to the lobby list automatically. `eng/new-module.ps1` in this repository creates names like that and is meant for this repository only.

**Declare the dependency.** Keep `[BepInDependency(Panel.Id, Panel.Version)]` in the code. `Panel.Version` is written into your DLL when you compile, so it is the version you built against. If a player's Rat Lab is older, BepInEx skips your plugin and logs the minimum version, for example `ratlab.api (v1.0.0 or newer)` for the build in this guide. Starting with the 1.0.0 release, changes to the public members of `RatLab.API` are additive. Plugins built against an older public release can load on newer Rat Lab releases without recompiling. **Everyone in the same lobby still needs matching Rat Lab and plugin versions.**

**Publishing on Thunderstore.** The package ID for [Rat Lab 1.0.0](https://thunderstore.io/c/rat-game/p/TNTcraftHIM/RatLab/) is `TNTcraftHIM-RatLab-1.0.0`. If you built your plugin against this version, declare both Rat Lab and BepInEx in your `manifest.json`.

~~~json
"dependencies": ["BepInEx-BepInExPack-5.4.2305", "TNTcraftHIM-RatLab-1.0.0"]
~~~

The other fields and the icon are described in [Thunderstore's package guide](https://wiki.thunderstore.io/mods/creating-a-package). Put your DLL in `plugins/` inside the ZIP and leave out the DLLs of Rat Lab, BepInEx and the game. Say in your README whether everyone needs the mod and which Rat Lab version you tried it with.

**What you can use and what to leave alone**

- Use the public types in the `RatLab.API` namespace in `RatLab.API.dll`. The [compatibility rules](compatibility.md) exclude development builds from before the first public release.
- Leave alone: anything `internal`, including through reflection. Don't reference classes in the Config, QoL, Advanced and Rooms DLLs, don't send or read on network channels whose names start with `ratlab.`, and don't edit the `ratlab.*.cfg` files from code.
- The samples use the [MIT license](../LICENSE), like the rest of the repository. You can copy and change them. Keep the license notice.
