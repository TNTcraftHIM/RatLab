using System;
using System.Collections.Generic;
using HarmonyLib;
using RatLab.API;

namespace RatLab.Advanced;

/// <summary>只认实际吃完的食物。饱食度已满时照收，换位、伪装和其它饱食变化不产生力量。</summary>
[HarmonyPatch]
internal static class Strongman
{
    private static readonly Dictionary<ulong, float> Power = new();
    private static readonly HashSet<ulong> Meals = new();
    private static bool _changed;
    public const float MealSeconds = 15f;
    private static readonly Dictionary<ulong, (ulong Body, double Until)> MealsUntil = new();

    internal static double Until(RatController rat)
    {
        if (!rat || !rat.IsSpawned || !MealsUntil.TryGetValue(Plugin.Seat(rat), out var meal) ||
            meal.Body != rat.NetworkObjectId || meal.Until <= rat.NetworkManager.ServerTime.Time)
            return 0;
        return meal.Until;
    }

    internal static bool Fed(RatController rat) => Until(rat) > 0 && Jobs.HasJob(Plugin.Seat(rat), Job.Strongman);

    internal static void Feed(RatController rat)
    {
        ulong id = Plugin.Seat(rat);
        MealsUntil[id] = (rat.NetworkObjectId, rat.NetworkManager.ServerTime.Time + MealSeconds);
        // 一餐提供一次冲锋所需力量，不重置已有冷却。
        Gain(id, Tuning.Current.StrongCost);
    }

    private static void Gain(ulong id, float amount)
    {
        Power[id] = Math.Min(Tuning.MaxPower, Energy(id) + amount);
        _changed = true;
    }

    public static float Energy(ulong id) => Power.TryGetValue(id, out float value) ? value : 0f;

    // 即食和读条都在这里计数，随后才会松手。练习房的多只鼠共用网络所有者，按实际持有者查座位。
    [HarmonyPrefix, HarmonyPatch(typeof(RatEatable), nameof(RatEatable.IncrementFoodEatenServerRpc))]
    private static void Eat(RatEatable __instance, ulong clientId)
    {
        if (!Plugin.Active || !__instance.IsServer || !__instance.IsSpawned || !(__instance.FoodAmount > 0) ||
            !__instance.PickupInteractable || __instance.PickupInteractable.HeldBy is not RatController rat ||
            rat.OwnerClientId != clientId || rat.HeldObject != __instance.PickupInteractable)
            return;
        ulong id = Plugin.Seat(rat);
        bool mole = Shepherd.IsMole(id);
        if ((!mole && !Jobs.HasJob(id, Job.Strongman)) ||
            Round.ControlledPlayer(id) != rat || !Meals.Add(__instance.NetworkObjectId))
            return;
        if (mole)
        {
            _changed |= Shepherd.FinishMeal(rat, __instance.FoodAmount);
            return;
        }
        Gain(id, __instance.FoodAmount * 100f);
    }

    public static bool Charge(RatController rat, float? yaw)
    {
        ulong id = rat.OwnerClientId;
        float left = Energy(id) - Tuning.Current.StrongCost;
        if (left < 0 || !StrongRush.Begin(rat, yaw))
            return false;
        Power[id] = left;
        return true;
    }

    public static bool Pull(RatController rat)
    {
        ulong id = rat.OwnerClientId;
        float left = Energy(id) - Tuning.Current.PullCost;
        if (left < 0 || !Tug.Try(rat))
            return false;
        Power[id] = left;
        return true;
    }

    public static bool Tick()
    {
        StrongMeal.Tick();
        bool changed = Devour.Tick() || _changed;
        _changed = false;
        return changed;
    }

    public static void Reset()
    {
        Power.Clear();
        Meals.Clear();
        MealsUntil.Clear();
        Devour.Reset();
        StrongMeal.Reset();
        _changed = false;
        StrongRush.Reset();
        Tug.Reset();
    }
}
