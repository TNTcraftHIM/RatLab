using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

/// <summary>
/// 沉船餐厅的老鼠浮在水上：水面下藏一张斜板，只挡老鼠，走跑跳还是原版那一套，不改速度。
/// 低头往前就从板上沉下去，潜到水底，起跳能穿回来。厨师、物品和射线都碰不到这张板。
/// </summary>
[HarmonyPatch]
internal static class NativeFloodFloat
{
    // 鼠高 0.2 米、眼睛离脚 0.13 米，脚在水面下 0.06 米时露出上半身，眼睛不进水。待试玩。
    internal const float Draft = .06f;
    // 板随水位慢慢抬，每个物理步不到 1 毫米。脚低过这个数就算在水下。
    private const float Slack = .02f;
    // 视线低过约 37 度还往前走，算要下潜。鼠最多能低头 70 度。待试玩。
    private const float DiveLook = -.6f;
    private const int RatLayer = 6, IgnoreRaycast = 2;
    private static readonly int Ceilings = LayerMask.GetMask("Default", "DontPush", "Cage");

    private static MeshCollider _deck;
    private static Mesh _mesh;

    internal static void Build(Transform parent)
    {
        // 朝上的一片，长到沉到底时也盖得住北墙。
        float width = NativeFloodSurface.East - NativeFloodSurface.West;
        const float length = 13f;
        _mesh = new Mesh { name = NativeFloodedBistro.DeckName, hideFlags = HideFlags.DontSave };
        _mesh.SetVertices(new[] { Vector3.zero, new(0f, 0f, length), new(width, 0f, length), new(width, 0f, 0f) });
        _mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
        var deck = new GameObject(NativeFloodedBistro.DeckName) { layer = IgnoreRaycast };
        deck.transform.SetParent(parent, false);
        _deck = deck.AddComponent<MeshCollider>();
        _deck.sharedMesh = _mesh;
        _deck.excludeLayers = ~(1 << RatLayer);
        Place();
    }

    // 南沿停在刚好贴地的那条线上，地板下的鼠道碰不到它。
    internal static void Place()
    {
        float slope = NativeFloodedBistro.SlopeAt(NativeFloodedBistro.Sunk);
        float edge = NativeFloodedBistro.ShoreAt(NativeFloodedBistro.Sunk) + Draft / slope;
        _deck.transform.SetPositionAndRotation(new Vector3(NativeFloodSurface.West, 0f, edge),
            Quaternion.FromToRotation(Vector3.up, NativeFloodedBistro.Up));
    }

    internal static void Reset()
    {
        _deck = null;
        if (_mesh)
            Object.Destroy(_mesh);
        _mesh = null;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(RatController), "FixedUpdate")]
    private static void Float(RatController __instance)
    {
        if (!_deck || !__instance.IsOwner)
            return;
        var body = __instance.CharacterController;
        Physics.IgnoreCollision(body, _deck, Under(__instance, body));
    }

    private static bool Under(RatController rat, CharacterController body)
    {
        var box = body.bounds;
        float deck = NativeFloodedBistro.Surface(box.center.z) - Draft;
        if (box.min.y < deck - Slack)
            return true;
        // 前半是玩家要下潜。后半是涨水把鼠顶在纸箱顶、笼顶或椅面下，放它沉下去，不然会被挤出去。
        return rat.IsControlled && rat.InFirstPersonVar.Value && InputController.instance.GetMove().y > 0f &&
                rat.FirstPersonCameraPosition.forward.y < DiveLook ||
            Physics.Raycast(box.center, Vector3.up, box.extents.y + Slack, Ceilings, QueryTriggerInteraction.Ignore);
    }
}
