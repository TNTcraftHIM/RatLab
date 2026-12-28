using System.Collections.Generic;
using RatLab.API;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace RatLab.Advanced;

// 只由餐厅房主补原版纸团。占用的落点跳过，已被拿走的纸不追回、不另补。
internal static class ToiletSupply
{
    private static readonly PaperSupply Budget = new();
    private static readonly List<PickUpInteractable> Added = new();
    private static readonly Vector3[] Free = new Vector3[PaperSupply.Target];
    private static readonly HashSet<Vector3> Reserved = new();
    private static int _frame = -1;
    private static bool _spawnFailed;
    private static GameObject _prefab;
    private static readonly (float X, float Z)[] Sites =
    {
        (7.60f, -13.57f), (8.66f, -13.64f), (9.47f, -13.65f), (7.20f, -13.18f), (8.32f, -13.21f),
        (7.00f, -12.54f), (7.54f, -12.54f), (8.08f, -12.54f), (8.62f, -12.54f), (9.16f, -12.54f),
        (9.70f, -12.54f), (7.47f, -14.04f), (8.90f, -14.04f), (9.88f, -13.17f), (8.02f, -13.67f)
    };

    private static bool Host => Round.Active && GameManager.instance.IsServer &&
        GameManager.instance.CurrentLevel.Id == LevelId.Restaurant && !GameManager.instance.InTestModeVar.Value;

    internal static bool CanSupply(int nearby) => Host && nearby >= 0 &&
        (nearby >= PaperSupply.Target || (Prefab() && FindSpace(PaperSupply.Target - nearby, Free)));

    internal static bool Ensure(int needed) => Host && Budget.Begin(needed, n => Spawn(n, null));

    internal static bool Recover(int missing, Dictionary<ulong, PickUpInteractable> paper) =>
        Host && paper != null && Budget.Replace(missing, n => Spawn(n, paper));

    private static bool Prefab()
    {
        if (_prefab)
            return true;
        foreach (var area in Object.FindObjectsByType<TrashSpawnArea>(FindObjectsSortMode.None))
        {
            foreach (var p in area.ObjectsToSpawn)
            {
                if (!p || !p.TryGetComponent<NetworkObject>(out _) || !p.TryGetComponent<Cloggable>(out _) ||
                    !p.TryGetComponent<PickUpInteractable>(out var item) || !item.HoldableByRat || item.ItemId != "paper" ||
                    !p.TryGetComponent<Collider>(out var hit) || !hit.enabled || p.layer != LayerMask.NameToLayer("Item"))
                    continue;
                _prefab = p;
                return true;
            }
        }
        return false;
    }

    internal static bool FindSpace(int count, Vector3[] free)
    {
        if (count <= 0 || free == null || free.Length < count)
            return false;
        // 同帧内多个刚体归位或补给时，物理查询可能还看不到前一团纸。
        if (_frame != Time.frameCount)
        {
            Reserved.Clear();
            _frame = Time.frameCount;
        }
        int found = 0;
        foreach (var (x, z) in Sites)
        {
            var point = new Vector3(x, .28f, z);
            if (Reserved.Contains(point) ||
                !Physics.Raycast(point, Vector3.down, out var floor, .36f, Physics.AllLayers, QueryTriggerInteraction.Ignore) ||
                floor.normal.y < .9f || Mathf.Abs(floor.point.y) > .035f ||
                Physics.CheckCapsule(floor.point + Vector3.up * .12f, point, .11f, Physics.AllLayers, QueryTriggerInteraction.Ignore))
                continue;
            free[found++] = point;
            if (found == count)
                return true;
        }
        return false;
    }

    private static bool Spawn(int count, Dictionary<ulong, PickUpInteractable> paper)
    {
        if (_spawnFailed || !Prefab() || !FindSpace(count, Free))
            return false;
        int first = Added.Count;
        try
        {
            for (int i = 0; i < count; i++)
            {
                Reserved.Add(Free[i]);
                var item = Object.Instantiate(_prefab, Free[i], Quaternion.identity).GetComponent<PickUpInteractable>();
                Added.Add(item);
                item.NetworkObject.Spawn(destroyWithScene: true);
                if (!item.IsSpawned || !item.isActiveAndEnabled || (paper != null && paper.ContainsKey(item.NetworkObjectId)))
                {
                    _spawnFailed = true;
                    Rollback(first);
                    return false;
                }
            }
        }
        catch (System.Exception error)
        {
            Debug.LogException(error);
            _spawnFailed = true;
            Rollback(first);
            return false;
        }
        if (paper != null)
            for (int i = first; i < Added.Count; i++)
                paper.Add(Added[i].NetworkObjectId, Added[i]);
        return true;
    }

    // 用与原版 RespawnIfBelowMap 相同的界线。地板下鼠道里的纸仍留在原地。
    internal static void ReturnLost(PickUpInteractable item)
    {
        if (!item || !(item.transform.position.y < -1f) || !Budget.Started || !Host || !item.IsSpawned ||
            !item.IsOwner || item.HeldBy || item.ItemId != "paper" || !item.isActiveAndEnabled ||
            !item.TryGetComponent<NetworkTransform>(out var sync) || !sync.CanCommitToTransform ||
            !item.TryGetComponent<Rigidbody>(out var body) || !FindSpace(1, Free))
            return;
        if (!body.isKinematic)
            body.linearVelocity = body.angularVelocity = Vector3.zero;
        Reserved.Add(Free[0]);
        body.position = Free[0];
        sync.Teleport(Free[0], body.rotation, item.transform.localScale);
    }

    private static void Rollback(int first)
    {
        for (int i = Added.Count - 1; i >= first; i--)
        {
            var item = Added[i];
            Added.RemoveAt(i);
            if (!item)
                continue;
            if (!item.IsSpawned)
                Object.Destroy(item.gameObject);
            else if (item.IsOwner && !item.HeldBy)
                item.NetworkObject.Despawn();
        }
    }

    internal static void Reset()
    {
        // 离开场景交由原版清理。原场景重开只收回自己补出的自由纸团。
        if (Host && NetworkManager.Singleton && !NetworkManager.Singleton.ShutdownInProgress)
            Rollback(0);
        Added.Clear();
        Reserved.Clear();
        _spawnFailed = false;
        Budget.Reset();
        _prefab = null;
    }
}
