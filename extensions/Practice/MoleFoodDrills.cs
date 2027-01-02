using System.Collections;
using System.Collections.Generic;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class Exercises
{
    private static readonly List<PickUpInteractable> MoleMeals = new();

    private static void ClearMoleFood(bool keepHeld = false)
    {
        // 只替换已放下或吃完的练习物，换课才收齐。
        for (int i = MoleMeals.Count - 1; i >= 0; i--)
        {
            var item = MoleMeals[i];
            if (keepHeld && item && item.IsSpawned && item.HeldBy)
                continue;
            MoleMeals.RemoveAt(i);
            if (item && item.IsSpawned)
                item.NetworkObject.Despawn();
            else if (item)
                Object.Destroy(item.gameObject);
        }
    }

    private static void ServeMoleCheese()
    {
        if (Mole.HeldObject || Mole.IsStunnedOrDead() || Mole.IsHeldByChef || Mole.EnteredObject)
            return;
        ClearMoleFood(keepHeld: true);
        var prefab = PrefabManager.instance.CheeseTrianglePrefab;
        if (!prefab || !prefab.HoldableByRat || !prefab.GetComponent<RatEatable>())
        {
            Room.Toast(Room.Lessons["mole.no-cheese"]);
            return;
        }
        var meal = Object.Instantiate(prefab, Mole.GetItemPosition(), Quaternion.identity);
        MoleMeals.Add(meal);
        meal.NetworkObject.Spawn(destroyWithScene: true);
        meal.StartInteract(Mole);
        if (meal.HeldBy != Mole)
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
        // Y 只帮厨师抱鼠。现任内鬼还活着时，Shift 不能再策反。
        RatController next = null;
        int available = 0;
        foreach (var rat in Mice)
        {
            if (!RatStatus.CanLocate(rat) || rat.ControllingClientIdVar.Value != VesselSeat ||
                Round.ControlledPlayer(Plugin.Seat(rat)) != rat)
                continue;
            available++;
            if (rat != Mole && !next)
                next = rat;
            if (next && available >= 2)
                break;
        }
        if (!next || available < 2)
        {
            Room.Toast(Room.Lessons["mole.more"]);
            return;
        }
        Hold(next);
        if (Chef.HeldRat != next)
            Room.Toast(Room.Lessons["mole.retry"]);
    }
}

#if !RATLAB_TEST_ROOM
internal static partial class RoomChecks
{
    private static IEnumerator CheckMoleFood()
    {
        var mole = Exercises.Mole;
        if (!mole.HeldObject)
            Room.HunterY();
        yield return Delay(.15f);
        var meal = mole.HeldObject ? mole.HeldObject.GetComponent<RatEatable>() : null;
        float initial = mole.HungerAmountVar.Value;
        float fed = meal ? Mathf.Min(1f, initial + meal.FoodAmount) : initial;
        bool ready = meal && meal.IsSpawned && !meal.InstantlyEat && meal.CanBeInteractedBy(mole) &&
            mole.IsControlled && meal.FoodAmount > 0 && Jobs.State(mole).Wait > meal.InteractionTime + 1;
        Check("Y serves a timed meal while the report is still cooling down", ready);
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
        Check("cancelling a bite leaves hunger and the report deadline unchanged", started && !meal.IsTimingVar.Value &&
            mole.HungerAmountVar.Value == initial &&
            System.Math.Abs(before - ReadyAt()) < .01);
        meal.StartInteract(mole);
        float limit = Time.time + meal.InteractionTime + 1;
        while (meal && meal.IsSpawned && Time.time < limit)
            yield return null;
        yield return Delay(.2f);
        var state = Jobs.State(mole);
        Room.Trace($"Mole meal fullness={initial:F3}->{mole.HungerAmountVar.Value:F3} deadline={before:F4}->{ReadyAt():F4}");
        Check($"meal at {initial:F3} fills to {fed:F3} and leaves the report deadline unchanged", (!meal || !meal.IsSpawned) &&
            !mole.HeldObject && Mathf.Abs(mole.HungerAmountVar.Value - fed) < .001f &&
            state.Wait > 0 && System.Math.Abs(before - ReadyAt()) < .01 &&
            state.Energy == 0 && Jobs.State(Exercises.Chef).Wait == 0 && LocalView.TryGetState(mole, out var shown) &&
            Mathf.Abs(shown.Wait - state.Wait) < .5f);
    }
}
#endif
