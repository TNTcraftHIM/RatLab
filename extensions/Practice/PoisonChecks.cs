using System.Collections;
using System.Linq;
using RatLab.Advanced;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace RatLab.Practice;

internal static partial class Exercises
{
    // 只摆视角。实际命中由厨师原版射线和遮挡决定。
    internal static void LookAtBait(Vector3 point) => AimChef(point);
}

internal static partial class RoomChecks
{
    private static IEnumerator AimAtBait(Interactable action)
    {
        var chef = Exercises.Chef;
        var solid = action.GetComponentsInChildren<Collider>().Where(c => c.enabled && !c.isTrigger)
            .OrderByDescending(c => c.bounds.size.sqrMagnitude).FirstOrDefault();
        for (int i = 0; i < 5; i++)
        {
            Exercises.LookAtBait(solid ? solid.bounds.center : action.transform.position);
            yield return Delay(.08f);
            if (chef.PossibleInteractables.Contains(action))
                break;
        }
        var eye = chef.CameraPositionTransform;
        Room.Trace($"Poison aim {action.GetType().Name} eye={eye.position:F3} target={action.transform.position:F3} " +
            $"distance={Vector3.Distance(eye.position, action.transform.position):F3} reach={chef.MaxGrabDistance:F3}");
        Check($"poison the native chef ray offers {action.GetType().Name}", chef.CanControlCharacter() &&
            chef.PossibleInteractables.Contains(action) && action.CanBeInteractedBy(chef));
    }

    private static IEnumerator TakePracticePoison()
    {
        var chef = Exercises.Chef;
        var bottle = PoisonDrill.Bottle;
        yield return AimAtBait(bottle);
        if (_failed != 0)
            yield break;
        yield return HubKey(Key.E);
        yield return Delay(.18f);
        Room.Assist(Key.G);
        Check("poison E picks up this bottle and the rat shortcut cannot replace it", !chef.HeldRat &&
            PropPickup.Held(chef, bottle) && bottle.UsesLeftVar.Value == 1 && bottle.LiquidRenderer.gameObject.activeSelf);
        if (_failed == 0)
            yield return AimAtBait(PoisonDrill.Target);
    }

    private static IEnumerator CheckPoison()
    {
        var game = GameManager.instance;
        Check("poison needs isolated solo rehearsal", Room.LegacyChecks && Isolation.LocalProfile &&
            game.InTestModeVar.Value && PoisonDrill.Requested && !Plugin.FastPoison);
        if (_failed != 0)
            yield break;
        var keyboard = Keyboard.current == null ? InputSystem.AddDevice<Keyboard>() : null;
        var mouse = Mouse.current == null ? InputSystem.AddDevice<Mouse>() : null;
        var chef = Exercises.Chef;
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        uint prefab = PrefabManager.instance.PoisonDecalPrefab.GetComponent<Unity.Netcode.NetworkObject>().PrefabIdHash;
        int Marks() => game.NetworkManagerReal.SpawnManager.SpawnedObjects.Values
            .Count(obj => obj && obj.IsSpawned && obj.PrefabIdHash == prefab);
        int initialMarks = Marks();
        var stockBottles = Object.FindObjectsByType<RatPoison>(FindObjectsSortMode.None)
            .Where(b => b.IsSpawned).Select(b => (Bottle: b, Uses: b.UsesLeftVar.Value)).ToArray();
        var stockFood = Object.FindObjectsByType<RatEatable>(FindObjectsSortMode.None)
            .Where(f => f.IsSpawned).Select(f => (Food: f, Poison: f.IsPoisonedVar.Value)).ToArray();
        var normal = stockFood.Select(p => p.Food.GetComponent<Poisonable>()).FirstOrDefault(p => p && p.IsSpawned);
        Check("poison the ordinary lesson uses the native three seconds", normal && normal.InteractionTime == 3f);
        bool StockIntact() =>
            stockBottles.All(p => p.Bottle && p.Bottle.IsSpawned && p.Bottle.UsesLeftVar.Value == p.Uses) &&
            stockFood.All(p => p.Food && p.Food.IsSpawned && p.Food.IsPoisonedVar.Value == p.Poison);
        bool Fresh() => Plugin.FastPoison && chef.IsControlled && !chef.IsHoldingItem &&
            PoisonDrill.Bottle && PoisonDrill.Bottle.IsSpawned && PoisonDrill.Bottle.UsesLeftVar.Value == 1 &&
            PoisonDrill.Cheese && PoisonDrill.Cheese.IsSpawned && !PoisonDrill.Cheese.HeldBy && !PoisonDrill.Mark &&
            PoisonDrill.Target && PoisonDrill.Target.IsSpawned && !PoisonDrill.Target.IsTimingVar.Value &&
            !PoisonDrill.Cheese.GetComponent<RatEatable>().IsPoisonedVar.Value && Marks() == initialMarks && StockIntact();
        static void Press(bool held)
        {
            var state = new MouseState { position = Mouse.current.position.ReadValue() };
            InputSystem.QueueStateEvent(Mouse.current, state.WithButton(MouseButton.Left, held));
        }

        try
        {
            Room.Select(Course.Capture);
            yield return Delay(.7f);
            Check("poison two fresh native props keep the middle rat in reach", Fresh() &&
                chef.PossibleInteractables.Any(grip => grip is RatPickupInteractable));
            if (_failed != 0)
                yield break;
            Snapshot("poison-start");
            var bottle = PoisonDrill.Bottle;
            var cheese = PoisonDrill.Cheese;
            var food = cheese.GetComponent<RatEatable>();
            var action = PoisonDrill.Target;
            yield return TakePracticePoison();
            if (_failed != 0)
                yield break;
            Check("poison left mouse targets only the paired food with a 0.8 second hold",
                action.InteractionKey == InteractionKey.LeftMouseButton && Mathf.Abs(action.InteractionTime - .8f) < .001f &&
                stockFood.All(p => !p.Food.TryGetComponent<Poisonable>(out var other) || !other.CanBeInteractedBy(chef)));
            Press(true);
            yield return Delay(.27f);
            float partial = action.FillAmountVar.Value;
            Check("poison native hold displays partial progress", Mouse.current.leftButton.isPressed &&
                action.IsTimingVar.Value && action.InteractingPlayer == chef && chef.GetCurrentInteractable() == action &&
                partial is > .1f and < .85f && screen.StatusBar.fillAmount > 0 &&
                screen.StatusBarText.text == action.GetStatusBarText() && !food.IsPoisonedVar.Value);
            Press(false);
            yield return Delay(.15f);
            Check("poison releasing cancels with no charge or decal", !action.IsTimingVar.Value &&
                PropPickup.Held(chef, bottle) && bottle.UsesLeftVar.Value == 1 && !food.IsPoisonedVar.Value &&
                !PoisonDrill.Mark && Marks() == initialMarks);
            if (_failed != 0)
                yield break;

            // 厨师射线和物件计时都在 LateUpdate。用第一帧实际增加的进度计时，不假定二者的执行顺序。
            float elapsed = 0, lastStep = 0, start = -1, firstFill = 0;
            bool reset = false;
            void Advanced(float before, float after)
            {
                if (before > 0 && after == 0 && start < 0)
                    reset = true;
                if (after <= 0 || start >= 0)
                    return;
                firstFill = after;
                start = Time.time - Time.deltaTime;
            }
            void Applied(bool before, bool after)
            {
                if (!before && after)
                {
                    elapsed = Time.time - start;
                    lastStep = Time.deltaTime;
                }
            }
            action.FillAmountVar.OnValueChanged += Advanced;
            food.IsPoisonedVar.OnValueChanged += Applied;
            try
            {
                float limit = Time.time + 1.5f;
                Press(true);
                while (!food.IsPoisonedVar.Value && Time.time < limit)
                    yield return null;
            }
            finally
            {
                action.FillAmountVar.OnValueChanged -= Advanced;
                food.IsPoisonedVar.OnValueChanged -= Applied;
                Press(false);
            }
            Check("poison a new press starts at zero", reset && start >= 0 && firstFill > 0);
            yield return Delay(.16f);
            var mark = PoisonDrill.Mark;
            bool Spent() => !action.IsTimingVar.Value && food.IsPoisonedVar.Value && bottle.UsesLeftVar.Value == 0 &&
                PropPickup.Held(chef, bottle) && !bottle.LiquidRenderer.gameObject.activeSelf &&
                mark && mark.IsSpawned && PoisonDrill.Mark == mark && Marks() == initialMarks + 1;
            Room.Trace($"Poison actual={elapsed:F4}s lastFrame={lastStep:F4}s remaining={bottle.UsesLeftVar.Value} " +
                $"poisoned={food.IsPoisonedVar.Value} held={PropPickup.Held(chef, bottle)} mark={mark != null}");
            Check("poison reaches 0.8 seconds in the completion frame and uses exactly one dose",
                elapsed >= .799f && elapsed - lastStep < .801f && Spent() && StockIntact());
            if (_failed != 0)
                yield break;
            Snapshot("poison-empty");
            Press(true);
            yield return Delay(.95f);
            Press(false);
            yield return null;
            // 也重放已到达服务端的原请求。无读条、空瓶和已经下药的食物均不能再生一张贴花。
            action.PoisonFoodServerRpc(new(bottle));
            Check("poison a repeat click and a repeated RPC spend nothing", !action.CanBeInteractedBy(chef) && Spent());
            yield return HubKey(Key.E);
            Check("poison the empty bottle can still be put down with E", !chef.IsHoldingItem && !bottle.HeldBy &&
                bottle.IsSpawned && bottle.UsesLeftVar.Value == 0 && food.IsPoisonedVar.Value && PoisonDrill.Mark == mark);
            Room.Retry();
            yield return Delay(.65f);
            Check("poison retry replaces both items and removes only their decal", Fresh() &&
                (!mark || !mark.IsSpawned) && (!bottle || !bottle.IsSpawned) && (!cheese || !cheese.IsSpawned));
            if (_failed != 0)
                yield break;
            yield return TakePracticePoison();
            if (_failed != 0)
                yield break;
            bottle = PoisonDrill.Bottle;
            cheese = PoisonDrill.Cheese;
            Press(true);
            yield return Delay(.24f);
            Check("poison the replacement bottle starts an independent timer", PoisonDrill.Target.IsTimingVar.Value);
            Room.Select(Course.Sprint);
            Press(false);
            yield return Delay(.25f);
            Check("poison leaving during a hold clears the pair, grip and timing without affecting stock",
                !Plugin.FastPoison && !PoisonDrill.Target && !PoisonDrill.Mark && !chef.HeldObject &&
                normal && normal.InteractionTime == 3f &&
                (!bottle || !bottle.IsSpawned) && (!cheese || !cheese.IsSpawned) && StockIntact() && Marks() == initialMarks);
        }
        finally
        {
            Press(false);
            if (Room.Current == Course.Capture)
                Room.Select(Course.Sprint);
            if (keyboard != null)
                InputSystem.RemoveDevice(keyboard);
            if (mouse != null)
                InputSystem.RemoveDevice(mouse);
        }
    }
}
