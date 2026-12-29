using System.Collections;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class Exercises
{
    private static PickUpInteractable _moleFood;

    private static void ClearMoleFood()
    {
        if (!_moleFood)
            return;
        // 吃完后原版只停用物品，换课时也要回收已停用的空壳。
        if (_moleFood.IsSpawned)
            _moleFood.NetworkObject.Despawn();
        else
            Object.Destroy(_moleFood.gameObject);
        _moleFood = null;
    }

    private static void ServeMoleCheese()
    {
        if (Mole.HeldObject || Mole.IsStunnedOrDead() || Mole.IsHeldByChef || Mole.EnteredObject)
            return;
        ClearMoleFood();
        var prefab = PrefabManager.instance.CheeseTrianglePrefab;
        if (!prefab || !prefab.HoldableByRat || !prefab.GetComponent<RatEatable>())
        {
            Room.Toast(Room.Lessons["mole.no-cheese"]);
            return;
        }
        _moleFood = Object.Instantiate(prefab, Mole.GetItemPosition(), Quaternion.identity);
        _moleFood.NetworkObject.Spawn(destroyWithScene: true);
        _moleFood.StartInteract(Mole);
        if (_moleFood.HeldBy != Mole)
            Room.Toast(Room.Lessons["mole.retry-cheese"]);
    }

    internal static void MoleY()
    {
        if (!Room.MoleLesson || !Round.Active || !Mole || !Mole.IsSpawned || !Shepherd.IsMole(Plugin.Seat(Mole)))
            return;
        if (Mole.IsControlled)
        {
            if (!MoleDown)
                ServeMoleCheese();
            return;
        }
        if (!Chef.IsControlled || Mole.ControllingClientIdVar.Value != VesselSeat)
            return;
        if (Chef.IsHoldingItem)
        {
            Room.Toast(Room.Lessons["mole.free-hands"]);
            return;
        }
        if (!MoleDown && (Mole.HeldObject || !RatStatus.CanLocate(Mole)))
        {
            Room.Toast(Room.Lessons["mole.ready"]);
            return;
        }

        // 先找好乘客和另一只笼外活鼠，避免练习陷入死局。
        RatController next = null;
        foreach (var rat in Mice)
        {
            if (rat == Mole || !RatStatus.CanLocate(rat) || rat.ControllingClientIdVar.Value != VesselSeat ||
                Round.ControlledPlayer(Plugin.Seat(rat)) != rat)
                continue;
            if (!next)
            {
                next = rat;
                continue;
            }
            // 只让无人控制的旧身体死亡。换队和报点冷却由按下 Shift 时的正式逻辑裁定。
            if (!MoleDown)
                Mole.KillMeServerRpc();
            if (MoleDown && Shepherd.CanRecruit)
                Hold(next);
            if (Chef.HeldRat != next)
                Room.Toast(Room.Lessons["mole.retry"]);
            return;
        }
        Room.Toast(Room.Lessons["mole.more"]);
    }
}

internal static partial class RoomChecks
{
    private static IEnumerator CheckMoleFood()
    {
        var mole = Exercises.Mole;
        if (!mole.HeldObject)
            Room.HunterY();
        yield return Delay(.15f);
        var meal = mole.HeldObject ? mole.HeldObject.GetComponent<RatEatable>() : null;
        float expected = meal ? meal.FoodAmount * 10f : 0;
        bool ready = meal && meal.IsSpawned && !meal.InstantlyEat && meal.CanBeInteractedBy(mole) &&
            mole.IsControlled && expected > 0 && Jobs.State(mole).Wait > expected + meal.InteractionTime + 1;
        Check("Y serves a timed meal with room for the full portion discount", ready);
        if (!ready)
            yield break;

        // 比较服务器截止时刻，扣除读条和等待画面刷新本身经过的时间。
        double ReadyAt() => mole.NetworkManager.ServerTime.Time + Jobs.State(mole).Wait;
        double before = ReadyAt();
        meal.StartInteract(mole);
        yield return Delay(.28f);
        bool started = meal.FillAmountVar.Value is > 0 and < 1;
        meal.StopInteract(mole);
        yield return Delay(.15f);
        Check("cancelling a bite leaves the report deadline unchanged", started && !meal.IsTimingVar.Value &&
            System.Math.Abs(before - ReadyAt()) < .01);
        meal.StartInteract(mole);
        float limit = Time.time + meal.InteractionTime + 1;
        while (meal && meal.IsSpawned && Time.time < limit)
            yield return null;
        yield return Delay(.2f);
        var state = Jobs.State(mole);
        double saved = before - ReadyAt();
        Room.Trace($"Mole meal saved={saved:F3} expected={expected:F3} wait={state.Wait:F2}");
        Check("full hunger still counts one second per ten percent on the mole's report only", (!meal || !meal.IsSpawned) &&
            !mole.HeldObject && mole.HungerAmountVar.Value == 1 && System.Math.Abs(saved - expected) < .01 &&
            state.Energy == 0 && Jobs.State(Exercises.Chef).Wait == 0 && LocalView.TryGetState(mole, out var shown) &&
            Mathf.Abs(shown.Wait - state.Wait) < .5f);
    }
}
