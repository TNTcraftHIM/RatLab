using HarmonyLib;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>厨师拿着药瓶对准鼠夹，按给食物下药的同一个键、读同样长的条，把药抹在夹子上。</summary>
/// <remarks>鼠夹没有原版的下药组件，这里借它自带的放置交互读条。药痕是原版的下药贴花，
/// 挂在鼠夹下面跟着走，房主和客机都靠它判断这只夹子有没有药。鼠夹的材质不吃贴花，
/// 药痕只落在夹子底下的地板上，所以各端再把夹子本身染成药痕的颜色。</remarks>
[HarmonyPatch]
internal static class TrapCoat
{
    private static readonly TextTable Copy = new(typeof(TrapCoat), "traps");
    // 原版 Poisonable.InteractionTime。开了「快速下药」时两处一起缩短。
    private const float VanillaSeconds = 3f;

    internal static float Seconds => Plugin.FastPoison ? PoisonGuard.Seconds : VanillaSeconds;

    private static ChefController LocalChef =>
        GameManager.instance ? GameManager.instance.GetControlledPlayerController() as ChefController : null;

    private static uint _decal;

    private static NetworkObject Smear(Mousetrap trap)
    {
        if (_decal == 0)
            _decal = PrefabManager.instance.PoisonDecalPrefab.GetComponent<NetworkObject>().PrefabIdHash;
        foreach (Transform child in trap.NetworkObject.transform)
            if (child.TryGetComponent<NetworkObject>(out var mark) && mark.IsSpawned && mark.PrefabIdHash == _decal)
                return mark;
        return null;
    }

    internal static bool Coated(Mousetrap trap) => trap && trap.IsSpawned && Smear(trap);

    private static bool Offered(ChefController chef, Placeable place, out Mousetrap trap)
    {
        trap = null;
        return Plugin.PoisonTraps && chef && chef.IsSpawned && !chef.HeldRat && chef.HeldObject is RatPoison bottle &&
            bottle.UsesLeftVar.Value > 0 && place.TryGetComponent(out trap) && trap.Placeable == place &&
            trap.IsSpawned && !trap.Pickup.HeldBy && !Smear(trap);
    }

    // 有人在对这只夹子读条就看那个人，否则看本机操作的厨师。键位、读条方式和时长都跟着这一个判断走。
    private static bool Coating(Placeable place) =>
        Offered(place.IsTimingVar.Value ? place.InteractingPlayer as ChefController : LocalChef, place, out _);

    /// <summary>房主收到读条请求时用：这次是抹药，要让原版把条读完，不能当成复位当场结清。</summary>
    internal static bool Holding(Placeable place) => Offered(place.InteractingPlayer as ChefController, place, out _);

    [HarmonyPostfix, HarmonyPatch(typeof(Placeable), nameof(Placeable.CanBeInteractedBy))]
    private static void Offer(Placeable __instance, PlayerController po, ref bool __result)
    {
        if (!__result && po is ChefController chef && Offered(chef, __instance, out _) && !LocalView.Cloaked(chef) &&
            (!__instance.IsTimingVar.Value || __instance.InteractingPlayer == chef))
            __result = true;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Placeable), nameof(Placeable.InteractionKey), MethodType.Getter)]
    private static void Key(Placeable __instance, ref InteractionKey __result)
    {
        if (Coating(__instance))
            __result = InteractionKey.LeftMouseButton;
    }

    // Placeable 没有重写下面三项，只能接在基类上，再按类型筛出鼠夹。
    [HarmonyPostfix, HarmonyPatch(typeof(Interactable), nameof(Interactable.InteractionType), MethodType.Getter)]
    private static void Kind(Interactable __instance, ref InteractionType __result)
    {
        if (__instance is Placeable place && Coating(place))
            __result = InteractionType.Status_RequireInteraction;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Interactable), nameof(Interactable.InteractionTime), MethodType.Getter)]
    private static void Duration(Interactable __instance, ref float __result)
    {
        if (__instance is Placeable place && Coating(place))
            __result = Seconds;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Interactable), nameof(Interactable.GetStatusBarText))]
    private static void Progress(Interactable __instance, ref string __result)
    {
        if (__instance is Placeable place && Coating(place))
            __result = Copy["trap.coating"];
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Placeable), nameof(Placeable.GetText))]
    private static void Caption(Placeable __instance, PlayerController po, ref string __result)
    {
        if (po is ChefController chef && Offered(chef, __instance, out _))
            __result = Copy["trap.coat"];
    }

    // 读满的那一下由房主结算，原版随后自己清掉读条。扣药和贴花各写一次。
    [HarmonyPrefix, HarmonyPatch(typeof(Interactable), nameof(Interactable.CompleteStatusInteraction))]
    private static void Finish(Interactable __instance, PlayerController po)
    {
        if (__instance is not Placeable place || !place.IsServer || !place.IsTimingVar.Value ||
            !(place.FillAmountVar.Value >= 1f) || po is not ChefController chef || place.InteractingPlayer != chef ||
            !Offered(chef, place, out var trap))
            return;
        var bottle = (RatPoison)chef.HeldObject;
        if (chef.IsBotVar.Value || Round.ControlledPlayer(Plugin.Seat(chef)) != chef || !PropPickup.Held(chef, bottle) ||
            !TrapSnare.InReach(chef, trap))
            return;
        var mark = Object.Instantiate(PrefabManager.instance.PoisonDecalPrefab).GetComponent<NetworkObject>();
        mark.transform.position = trap.transform.position;
        mark.Spawn(destroyWithScene: true);
        if (!mark.TrySetParent(trap.NetworkObject))
        {
            mark.Despawn();
            Debug.LogWarning("[RatLab] Poison smear could not be attached to the trap. The dose was not used.");
            return;
        }
        bottle.UsesLeftVar.Value--;
    }

    // 药痕由原版联网生成，到各端的时刻不同。每只夹子在自己的原版 Update 里看一眼，新药痕挂上染色。
    [HarmonyPostfix, HarmonyPatch(typeof(Mousetrap), "Update")]
    private static void Show(Mousetrap __instance)
    {
        if (Plugin.PoisonTraps && __instance.IsSpawned && Smear(__instance) is { } mark && !mark.GetComponent<Stain>())
            mark.gameObject.AddComponent<Stain>().Tint(__instance);
    }

    // 跟着药痕生灭：药痕在，夹子是粉的。夹子弹起、药痕撤掉时还原。
    private sealed class Stain : MonoBehaviour
    {
        // 目测接近原版药痕的粉色，待试玩。
        private static readonly Color Pink = new(1f, .35f, .7f);
        private Renderer[] _parts;

        internal void Tint(Mousetrap trap)
        {
            _parts = trap.GetComponentsInChildren<Renderer>();
            var paint = new MaterialPropertyBlock();
            paint.SetColor("_BaseColor", Pink);
            foreach (var part in _parts)
                part.SetPropertyBlock(paint);
        }

        private void OnDestroy()
        {
            foreach (var part in _parts)
                if (part)
                    part.SetPropertyBlock(null);
        }
    }

    /// <summary>夹子弹起时由房主调用。不管夹到的是鼠还是纸团，药都用掉。</summary>
    internal static bool Use(Mousetrap trap)
    {
        var mark = Smear(trap);
        if (!mark)
            return false;
        mark.Despawn();
        return true;
    }
}
