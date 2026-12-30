namespace RatLab.Advanced;

// 房主只记一次打包的截止时间。期间新拿起、松口和转手都按原版当前持有关系判断。
internal static class Pack
{
    internal static double Until { get; private set; }

    internal static PickUpInteractable Cargo(RatController rat)
    {
        if (!rat || !rat.IsSpawned)
            return null;
        var item = rat.HeldObject;
        if (!item || !item.IsSpawned || !item.isActiveAndEnabled || item.HeldBy != rat ||
            item.OwnerClientId != rat.OwnerClientId || !RatStatus.CanLocate(rat) ||
            Shepherd.IsMole(Plugin.Seat(rat)) || Projection.IsBody(rat) || Puppet.IsPropActor(rat) ||
            !(rat.IsServer ? RatStatus.CurrentBody(rat) : rat.ControllingClientIdVar.Value == rat.OwnerClientId))
            return null;

        if (item is RingInteractable or StealInteractable { GameGoal: GameGoal.StealRing or GameGoal.StealReservedSign })
            return item;
        // 下药不改变食物的资格。香烟也有 RatEatable，但不会补充饱食。
        return item.TryGetComponent<RatEatable>(out var food) && food && food.IsSpawned &&
            food.PickupInteractable == item && food.FoodAmount > 0f && !food.IsTimingVar.Value ? item : null;
    }

    internal static bool CanUse(RatController rat) => Cargo(rat);

    internal static bool Start(RatController rat, double now)
    {
        if (!rat || !rat.IsServer || now < Until || !CanUse(rat))
            return false;
        Until = now + Tuning.Current.PackSeconds;
        return true;
    }

    internal static void Reset() => Until = 0;
}
