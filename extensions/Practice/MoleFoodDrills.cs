using System.Collections;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class Exercises
{
    internal static void MoleY()
    {
        if (Room.MoleLesson && Mole && Mole.IsControlled)
            ServeCheese(Mole, PrefabManager.instance.CheeseTrianglePrefab, "Y");
    }
}

internal static partial class RoomChecks
{
    private static IEnumerator CheckMoleFood()
    {
        var mole = Exercises.Mole;
        Exercises.MoleY();
        yield return Delay(.15f);
        var meal = mole.HeldObject ? mole.HeldObject.GetComponent<RatEatable>() : null;
        bool ready = meal && meal.IsSpawned && !meal.InstantlyEat && meal.CanBeInteractedBy(mole);
        Check("Y serves a timed meal to the recruited rat", ready && mole.IsControlled && Jobs.State(mole).Wait > 6);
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
        Room.Trace($"Mole meal saved={saved:F3} wait={state.Wait:F2}");
        Check("finishing at full hunger saves three seconds on the mole's report only", (!meal || !meal.IsSpawned) &&
            !mole.HeldObject && mole.HungerAmountVar.Value == 1 && System.Math.Abs(saved - 3) < .01 &&
            state.Energy == 0 && Jobs.State(Exercises.Chef).Wait == 0 && LocalView.TryGetState(mole, out var shown) &&
            Mathf.Abs(shown.Wait - state.Wait) < .5f);
    }
}
