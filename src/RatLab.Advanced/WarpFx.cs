using HarmonyLib;
using UnityEngine;

namespace RatLab.Advanced;

[HarmonyPatch]
internal static class WarpFx
{
    private static int _soundFrame = -1;
    private static Vector3 _soundAt;

    // 换位由房主结算一次。客机每只落地的鼠各收到一次位置，原版随后还会帮拥有者校正位置。
    [HarmonyPostfix, HarmonyPatch(typeof(RatController), nameof(RatController.MoveToCageClientRpc))]
    private static void Arrival(RatController __instance, Vector3 pos)
    {
        if (__instance.IsServer || !__instance.IsSpawned || !LocalView.HasRoles)
            return;
        var cage = GameManager.instance.RatCage;
        // 客机无法区分同一落点的送笼和倒吊人入笼，统一略过。容差与房主确认送笼一致。
        if (!cage || !cage.RatTargetTransform || (pos - cage.RatTargetTransform.position).sqrMagnitude <= .01f)
            return;
        At(pos);
    }

    internal static void Arrived(PlayerController player, Vector3 from, Vector3 point)
    {
        if (Session.Epoch != 0 && player && player.IsOwner && player.IsSpawned && player.CharacterController &&
            player.CharacterController.transform.position == point)
            Between(from, point);
    }

    internal static void Between(Vector3 from, Vector3 to)
    {
        if (from == to)
            return;
        At(from);
        At(to);
    }

    internal static void At(Vector3 position, float size = 1)
    {
        // 猜碗只在餐厅端出烟。回场时布景可能已经销毁，仍按房间范围排除真碗。
        if (BowlStage.InBounds(position) || !Puff(position, size))
            return;
        // SmokePuff 的原生最小衰减距离是 1 米。贴脸互换保留两团烟，声音只响一次。
        if (!GameCamera.instance || (_soundFrame == Time.frameCount && (_soundAt - position).sqrMagnitude < 1f))
            return;
        _soundFrame = Time.frameCount;
        _soundAt = position;
        FMODUnity.RuntimeManager.PathToEventReference("event:/Interactions/SmokePuff").Play(position);
    }

    /// <summary>只冒烟，不出声。原版这团烟只有二十厘米，size 是放大倍数。</summary>
    internal static bool Puff(Vector3 position, float size)
    {
        var prefabs = PrefabManager.instance;
        if (!prefabs || !prefabs.SmokeEatParticlesPrefab)
            return false;
        var smoke = Object.Instantiate(prefabs.SmokeEatParticlesPrefab, position, Quaternion.identity);
        smoke.transform.localScale *= size;
        FadedLit.Haze(smoke);
        return true;
    }
}
