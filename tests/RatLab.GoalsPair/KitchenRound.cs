using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object = UnityEngine.Object;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private const GameGoal Flour = (GameGoal)1010, Napkins = (GameGoal)1011;
    // This probe uses Easy on both themes. The stock restaurant has four flour sacks.
    private const int KitchenCuts = 2, KitchenBurns = 4;
    private static bool KitchenScenario => Scenario == "Kitchen";
    private static LevelTheme KitchenTheme => _round == 1 ? LevelTheme.Regular : LevelTheme.Holidays;
    private static int FlourMask => (Progress >> 16) & 15;
    private static int Burned => (Progress >> 20) & 15;
    private static int _kitchenRequests;
    private static readonly int FurId = Shader.PropertyToID("_FurColor"), SkinId = Shader.PropertyToID("_SkinColor");

    private static string VerifyKitchenWorld()
    {
        _kitchenRequests = 0;
        int cuts = (int)Read(_task.Assembly.GetType("RatLab.Advanced.FlourTask", true), "Required");
        int burns = (int)Read(_task.Assembly.GetType("RatLab.Advanced.NapkinTask", true), "Required");
        var open = Game.GetCurrentGoals().ToArray();
        int features = Convert.ToInt32(Read(Frame, "Features"));
        Log($"kitchen start keyboard={Keyboard.current != null} mouse={Mouse.current != null} theme={(int)Game.LevelThemeVar.Value} cuts={cuts} burns={burns} " +
            $"open={string.Join(",", open)} draws={_stockDraws}/{_draws}/{_poolVerified} features={features} lock={LockUntil} points={Points()}");
        Require(Game.LevelThemeVar.Value == KitchenTheme && cuts == KitchenCuts && burns == KitchenBurns && Deck().SequenceEqual(Expected) &&
            open.SequenceEqual(Expected.Take(2)) && _poolVerified == Host && _draws == (Host ? 1 : 0) &&
            _stockDraws == _draws, "kitchen opening cards and theme");
        Require(Targets[Flour]?.GetType() == _task && Targets[Napkins]?.GetType() == _task &&
            features == 0 && Progress == 0 && LockUntil == 0, "kitchen registry and unlocked task frame");
        Require(Score(0) && !Rat.HeldObject && !GameObject.Find("RatLab · Flour"), "kitchen score, hands and flour reset");
        string world = $"epoch={Epoch} theme={(int)Game.LevelThemeVar.Value} rat={Rat.OwnerClientId} chef={Chef.OwnerClientId} " +
            $"cuts={cuts} burns={burns} deck={string.Join(",", Deck().Select(g => (int)g))} stars={Game.RestaurantRatingVar.Value}";
        Log("KITCHEN_WORLD " + world);
        return world;
    }

    private static bool KitchenHeld(PickUpInteractable item) => item && item.IsSpawned &&
        Rat.HeldObject == item && item.HeldBy == Rat && item.OwnerClientId == Rat.OwnerClientId;

    // Use a real restaurant pickup and wait for ownership on both peers. No item or progress write.
    private static IEnumerable<Func<bool>> KitchenTake(PickUpInteractable item, string label)
    {
        Require(item && item.IsSpawned && item.HoldableByRat && !item.HeldBy && !Rat.HeldObject &&
            item.OwnerClientId == NetworkManager.ServerClientId, "unclaimed kitchen item " + label);
        yield return Gate("take-" + label, item.NetworkObjectId.ToString());
        Require(PeerData("take-" + label) == item.NetworkObjectId.ToString(), "same physical item " + label);
        if (!IsChef)
        {
            var at = item.transform.position;
            Rat.InFirstPersonVar.Value = true;
            Rat.TeleportTo(at + new Vector3(0, .05f, .21f), Quaternion.LookRotation(new Vector3(0, -.35f, -1)));
            Physics.SyncTransforms();
            Require(Vector3.Distance(Rat.CharacterController.transform.position, at) < .30f,
                "mouse in reach of " + label);
            Use(item, Rat);
        }
        yield return Until("replicated possession " + label, () => KitchenHeld(item) && item.LastHeldBy == Rat, 6);
        yield return Gate("held-" + label);
    }

    private static Interactable KitchenPrompt(Component target, int index) =>
        Rat.PossibleInteractables.FirstOrDefault(a => a && a.GetType().Name == "KitchenInteract" &&
            a.InteractionKey == InteractionKey.Use && (int)Read(a, "_sack") == index &&
            (index >= 0 || (Component)Read(a, "_target") == target) && a.CanBeInteractedBy(Rat));

    private static IEnumerable<Func<bool>> KitchenKey(string action, PickUpInteractable held, Component target, int index = -1)
    {
        yield return Gate("ready-" + action);
        if (IsChef)
            yield break;
        yield return Until("native prompt " + action, () => KitchenPrompt(target, index) && KitchenHeld(held) &&
            Rat.IsOwner && Rat.IsControlled && Rat.CanControlCharacter() && Rat.InFirstPerson() &&
            Rat.CharacterController.isGrounded && !Keyboard.current.eKey.isPressed, 4);
        ulong id = held.NetworkObjectId;
        Log($"kitchen contact={action} bag={index} at={Rat.CharacterController.bounds.center:F3} " +
            $"eye={Rat.FirstPersonCameraPosition.position:F3} use={KitchenPrompt(target, index).GetText(Rat)} held={id}");
        foreach (var step in TapUseKey("kitchen", action))
            yield return step;
        Log($"KITCHEN_KEY action={action} item={id} key=E");
    }

    private static IEnumerable<Func<bool>> TapUseKey(string scenario, string action)
    {
        InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.E));
        yield return Until(scenario + " E down", () =>
        {
            if (!Keyboard.current.eKey.wasPressedThisFrame)
                return false;
            bool use = InputController.instance.GetInteractionStartTriggered(InteractionKey.Use);
            Log($"{scenario} key={action} pressed=True use={use} frame={Time.frameCount}");
            return use;
        }, 2);
        InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
        yield return Until(scenario + " E up", () => !Keyboard.current.eKey.isPressed, 2);
    }

    // Shelf and sack colliders differ. Only accept a grounded position from which the game's real
    // Use candidate names this bag. Keeping the aim fixed gives the host time to observe it.
    private static IEnumerable<Func<bool>> FaceKitchenTarget(Component target, Collider hit, int index, Action found)
    {
        var bounds = hit.bounds;
        var eye = Rat.FirstPersonCameraPosition;
        foreach (var offset in CandleSides.Concat(new[] { Vector3.forward * .08f, Vector3.left * .08f, Vector3.right * .08f }))
        {
            var above = bounds.center + offset;
            above.y = bounds.max.y + .25f;
            var floor = Physics.RaycastAll(above, Vector3.down, bounds.size.y + .55f, ~0,
                    QueryTriggerInteraction.Ignore).Where(h => !h.rigidbody && h.normal.y > .65f &&
                    !h.collider.GetComponentInParent<PlayerController>()).OrderBy(h => h.distance).FirstOrDefault();
            if (!floor.collider || Physics.CheckSphere(floor.point + Vector3.up * .125f, .095f,
                    LayerMask.GetMask("Default", "DontPush"), QueryTriggerInteraction.Ignore))
                continue;
            Rat.TeleportTo(floor.point + Vector3.up * .125f, Quaternion.LookRotation(-offset));
            GameCamera.instance.HardsetPosition();
            yield return Delay(.32f);
            foreach (var point in new[] { bounds.center, bounds.ClosestPoint(eye.position) })
            {
                if ((point - eye.position).sqrMagnitude < .00001f)
                    continue;
                eye.LookAt(point);
                yield return Delay(.22f);
                if (Rat.CharacterController.isGrounded && KitchenPrompt(target, index))
                {
                    Log($"kitchen aim={target.name} eye={eye.position:F3} at={point:F3} feet={floor.point:F3}");
                    found();
                    yield break;
                }
            }
        }
    }

    private static (Color Fur, Color Skin)[] CoatColours()
    {
        var block = new MaterialPropertyBlock();
        return Rat.RatAnimation.RatRenderers.Where(mesh => mesh).Select(mesh =>
        {
            mesh.GetPropertyBlock(block);
            return (block.GetColor(FurId), block.GetColor(SkinId));
        }).ToArray();
    }

    private static bool WhiteMouse()
    {
        var colours = CoatColours();
        return colours.Length > 0 && colours.All(p => p.Fur == Color.white && p.Skin == Color.white);
    }

    private static float CoatUntil()
    {
        var dust = Read(_task.Assembly.GetType("RatLab.Advanced.FlourDust", true), "_current");
        var coat = ((IList)Read(dust, "_coats")).Cast<object>().Single(c => (RatController)Read(c, "Rat") == Rat);
        return (float)Read(coat, "Until");
    }

    private static bool KitchenScore(int count) => Fresh && Score(count) && Progress == (int)Read(Frame, "TaskProgress") &&
        LockUntil == 0 && Game.CurrentGameState.Value == GameState.InGame;

    // Both peers build the task text. Only the rat sees the short list and the Use prompt.
    private static IEnumerable<Func<bool>> BurnPage(int amount)
    {
        string caption = $"用火烧掉厕纸团 {amount}/{KitchenBurns}";
        bool done = amount == KitchenBurns;
        yield return Until("burn page " + amount, () => KitchenScore(done ? 2 : 1) && Burned == amount &&
            Screen.TodoText.isActiveAndEnabled == !IsChef && Screen.TodoText.text == Screen.GetGoalsText() &&
            (done ? Pages[1].GoalText.text == $"<s>• {caption}</s>" && !Screen.TodoText.text.Contains("厕纸团") :
            TaskLine(1, caption, Location.MainRestaurant, "厕纸团位置：卫生间")), 6);
        string row = $"KITCHEN_PAGE amount={amount} card={DumpText(Pages[1].GoalText.text)} short={DumpText(Screen.TodoText.text)}";
        Log(row);
        yield return Gate("burn-page-" + amount, row);
        Require(PeerData("burn-page-" + amount) == row, "matching burn text " + amount);
    }

    private static IEnumerable<Func<bool>> CutSacks(PickUpInteractable knife)
    {
        int mask = 0;
        for (int n = 1; n <= KitchenCuts; n++)
        {
            int bag = -1;
            if (!IsChef)
                for (int i = 0; i < 4 && bag < 0; i++)
                {
                    if ((mask & (1 << i)) != 0)
                        continue;
                    var sack = GameObject.Find(i == 0 ? "flour_sack" : $"flour_sack ({i})")?.GetComponent<Collider>();
                    if (!sack || !sack.enabled)
                        continue;
                    foreach (var wait in FaceKitchenTarget(sack, sack, i, () => bag = i))
                        yield return wait;
                }
            yield return Gate("bag-" + n, bag.ToString());
            if (IsChef)
                bag = int.Parse(PeerData("bag-" + n));
            Require(bag is >= 0 and < 4 && (mask & (1 << bag)) == 0 && KitchenHeld(knife),
                "selected distinct sack with original knife " + n);
            foreach (var wait in KitchenKey("cut" + n, knife, null, bag))
                yield return wait;
            mask |= 1 << bag;
            yield return Until("new sack, white coat and native credit " + n, () =>
                FlourMask == mask && Burned == 0 && WhiteMouse() && KitchenScore(n == KitchenCuts ? 1 : 0), 10);
            void Report(string stage) => Log($"KITCHEN_CUT stage={stage} bag={bag} knife={knife.NetworkObjectId} mask={FlourMask} " +
                $"white={WhiteMouse()} stars={Game.RestaurantRatingVar.Value} points={Points()}");
            Report(n == 1 ? "first" : "second");
            float until = CoatUntil();
            yield return Gate("cut-" + n);
            if (n != 1)
                continue;
            // The prompt is gone; another E would drop the knife. Replay the same request through the
            // normal sender to exercise the host's duplicate check independently of the local prompt.
            if (!IsChef)
            {
                Require(!KitchenPrompt(null, bag) && KitchenHeld(knife), "used sack no longer offered");
                AccessTools.Method(_session, "RequestKitchen").Invoke(null,
                    new object[] { (byte)1, Rat.NetworkObjectId, (ulong)bag, knife.NetworkObjectId });
            }
            yield return Gate("repeat-sent");
            yield return Delay(.5f);
            Require(FlourMask == mask && Burned == 0 && KitchenScore(0) && KitchenHeld(knife) &&
                WhiteMouse() && CoatUntil() == until, "duplicate cut awards nothing and does not refresh the white coat");
            Report("repeat");
            yield return Gate("repeat-checked");
        }
        if (!IsChef)
            knife.Drop(Rat);
        yield return Until("released knife", () => !Rat.HeldObject && !knife.HeldBy, 5);
        yield return Gate("knife-released");
    }

    private static IEnumerable<Func<bool>> PlaceTablePaper(PickUpInteractable paper)
    {
        // The stock table can use a child collider on Ignore Raycast. Check the same table on both peers.
        var table = GameObject.Find("/ReadyTable (6)").transform.Find("table_rectangular (3)");
        if (!IsChef)
        {
            // Release a real carried paper onto a clear part of the stock window table.
            var bounds = table.GetComponent<MeshRenderer>().bounds;
            var at = bounds.center;
            at.y = bounds.max.y;
            Vector3? spot = null;
            foreach (float z in new[] { -.5f, .5f, -.25f, .25f, 0f })
            {
                var p = at + Vector3.forward * z;
                if (Physics.Raycast(p + Vector3.up * .30f, Vector3.down, out var hit, .40f,
                        ~0, QueryTriggerInteraction.Ignore) &&
                    hit.collider.transform.IsChildOf(table) && hit.normal.y > .95f &&
                    !Physics.CheckSphere(hit.point + Vector3.left * .20f + Vector3.up * .125f, .10f,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    spot = hit.point;
                    break;
                }
            }
            Require(spot.HasValue, "open spot on dining table");
            foreach (var wait in Stand(spot.Value + Vector3.left * .20f, Vector3.right))
                yield return wait;
            Require(KitchenHeld(paper), "mouse still holds the fourth paper over the table");
            paper.Drop(Rat);
        }
        yield return Until("paper returned to the host on a real table", () =>
        {
            if (!paper || !paper.IsSpawned || paper.HeldBy || Rat.HeldObject ||
                paper.OwnerClientId != NetworkManager.ServerClientId)
                return false;
            var b = paper.GetComponent<Collider>().bounds;
            return Physics.Raycast(b.center, Vector3.down, out var hit, b.extents.y + 2f * Physics.defaultContactOffset,
                ~0, QueryTriggerInteraction.Ignore) && hit.normal.y >= .9f && hit.collider.transform.IsChildOf(table);
        }, 6);
        yield return Gate("paper-resting");
    }

    private static IEnumerable<Func<bool>> BurnPaper(PickUpInteractable paper, PickUpInteractable lighter, int amount)
    {
        bool atCandle = !lighter;
        string stage = !atCandle ? "lighter" : amount == 1 ? "candle" : "candle" + amount;
        ulong id = paper.NetworkObjectId;
        foreach (var wait in KitchenTake(paper, stage + "-paper"))
            yield return wait;
        if (!atCandle)
        {
            foreach (var wait in PlaceTablePaper(paper).Concat(KitchenTake(lighter, "lighter")))
                yield return wait;
        }

        CandleInteractable candle = null;
        if (atCandle)
        {
            var candles = Object.FindObjectsByType<CandleInteractable>(FindObjectsSortMode.None)
                .Where(c => c.IsSpawned && c.IsOnVar.Value && c.transform.root.name == "BigTable")
                .OrderBy(c => c.NetworkObjectId).ToArray();
            if (!IsChef)
                candle = candles.First(c => Seat(c, out _, out _));
            yield return Gate("lit-" + stage, IsChef ? "waiting" : candle.NetworkObjectId.ToString());
            if (IsChef)
                candle = candles.Single(c => c.NetworkObjectId == ulong.Parse(PeerData("lit-" + stage)));
            foreach (var wait in ApproachCandle(candle))
                yield return wait;
            if (!IsChef)
            {
                Rat.FirstPersonCameraPosition.LookAt(candle.transform.position + Vector3.up * .12f);
                yield return Delay(.3f);
            }
        }
        else if (!IsChef)
        {
            bool aimed = false;
            foreach (var wait in FaceKitchenTarget(paper, paper.GetComponent<Collider>(), -1, () => aimed = true))
                yield return wait;
            Require(aimed, "lighter aimed at a loose dining-table paper");
        }
        var tool = atCandle ? paper : lighter;
        var target = atCandle ? (Interactable)candle : paper;
        ulong source = atCandle ? candle.NetworkObjectId : lighter.NetworkObjectId;
        Require(KitchenHeld(tool) && paper.GetComponent<Cloggable>() && paper.IsSpawned &&
            (atCandle ? Flame(candle, true) : !paper.HeldBy && paper.OwnerClientId == NetworkManager.ServerClientId) &&
            Burned == amount - 1, "live paper and ignition source " + stage);
        foreach (var wait in KitchenKey(stage, tool, target))
            yield return wait;
        bool Gone() => (!paper || !paper.IsSpawned) && !Net.SpawnManager.SpawnedObjects.ContainsKey(id);
        bool Kept() => atCandle ? !Rat.HeldObject && Flame(candle, true) : KitchenHeld(lighter);
        yield return Until("consumed one actual paper " + stage, () =>
            Gone() && Kept() && Burned == amount && KitchenScore(amount == KitchenBurns ? 2 : 1), 10);
        Log($"KITCHEN_BURN stage={stage} paper={id} target={source} consumed={Gone()} kept={Kept()} " +
            $"amount={Burned} stars={Game.RestaurantRatingVar.Value} points={Points()}");
        foreach (var wait in BurnPage(amount))
            yield return wait;
    }

    private static IEnumerable<Func<bool>> ExerciseKitchen() =>
        IsChef ? KitchenActions() : WithUseDevices("kitchen", KitchenActions());

    // Batch mode can start without any native devices. Only the endpoint pressing E needs a binding.
    private static IEnumerable<Func<bool>> WithUseDevices(string scenario, IEnumerable<Func<bool>> steps)
    {
        var input = InputController.instance;
        var actions = input.PlayerInput.actions;
        var devices = actions.devices;
        var disabled = actions.Where(a => !a.enabled).ToArray();
        var scheme = input.SchemeOverride;
        Keyboard keyboard = null;
        Mouse mouse = null;
        try
        {
            if (Keyboard.current == null)
                keyboard = InputSystem.AddDevice<Keyboard>();
            if (Mouse.current == null)
                mouse = InputSystem.AddDevice<Mouse>();
            input.SchemeOverride = ControlScheme.KeyboardMouse;
            if (keyboard != null || mouse != null)
            {
                actions.devices = new InputDevice[] { Keyboard.current, Mouse.current };
                actions.Enable();
            }
            Log($"{scenario} devices addedKeyboard={keyboard != null} addedMouse={mouse != null} use={actions["Interact_Use"].enabled}");
            yield return Until(scenario + " keyboard and native use binding", () => Keyboard.current != null &&
                actions["Interact_Use"].enabled && !Keyboard.current.eKey.isPressed, 5);
            foreach (var step in steps)
                yield return step;
        }
        finally
        {
            if (Keyboard.current != null)
                InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
            input.SchemeOverride = scheme;
            actions.devices = devices;
            foreach (var action in disabled)
                action.Disable();
            if (mouse != null)
                InputSystem.RemoveDevice(mouse);
            if (keyboard != null)
                InputSystem.RemoveDevice(keyboard);
        }
    }

    private static IEnumerable<Func<bool>> KitchenActions()
    {
        var original = CoatColours();
        Require(original.Length > 0 && !WhiteMouse(), "mouse starts with its original skin");
        var items = Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None)
            .Where(i => i.IsSpawned && i.isActiveAndEnabled && !i.HeldBy && i.HoldableByRat &&
                i.OwnerClientId == NetworkManager.ServerClientId).OrderBy(i => i.NetworkObjectId).ToArray();
        var knife = items.First(i => i.ItemId == "knife");
        var lighter = items.First(i => i.ItemId == "lighter");
        var paper = items.Where(i => i.ItemId == "paper" && i.GetComponent<Cloggable>()).Take(KitchenBurns).ToArray();
        Require(paper.Select(p => p.NetworkObjectId).Distinct().Count() == KitchenBurns,
            "four distinct real paper balls");
        foreach (var wait in KitchenTake(knife, "knife").Concat(CutSacks(knife)).Concat(BurnPage(0)))
            yield return wait;
        for (int n = 1; n <= KitchenBurns; n++)
            foreach (var wait in BurnPaper(paper[n - 1], n == KitchenBurns ? lighter : null, n))
                yield return wait;
        yield return Until("white coat expires and restores the original skin", () =>
            CoatColours().SequenceEqual(original) && !WhiteMouse(), 20);
        Require(KitchenHeld(lighter) && KitchenScore(2) && Game.GoalCompleted(Flour) &&
            Game.GoalCompleted(Napkins) && !Game.GoalCompleted(GameGoal.PushBottle),
            "two completed kitchen goals and no extra credit");
    }

    private static void VerifyKitchenEnd()
    {
        Log($"KITCHEN_WIRE requests={_kitchenRequests} frames={_wireFrames} invalid={_wireBad}");
        Require(_wireBad == 0 && _kitchenRequests == (Host && IsChef ? KitchenCuts + KitchenBurns + 1 : 0) &&
            (Host ? _wireFrames == 0 : _wireFrames > 0 && _latestPacked == Progress && _observedEpoch == Epoch),
            "kitchen requests and replicated progress belong to this round");
        Log($"KITCHEN_END epoch={Epoch} clean={!WhiteMouse()} mask={FlourMask} amount={Burned} points={Points()} stars={Game.RestaurantRatingVar.Value}");
    }
}
