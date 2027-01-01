using System.Collections.Generic;
using System.Linq;
using RatLab.API;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace RatLab.Advanced;

// 只由餐厅房主补原版纸团。占用的落点跳过，已被拿走的纸不追回、不另补。
internal static class ToiletSupply
{
    private static readonly PaperSupply Supply = new();
    private static readonly List<(PickUpInteractable Item, bool FromRack)> Added = new();
    private static readonly Vector3[] Free = new Vector3[PaperSupply.Target];
    private static readonly HashSet<Vector3> Reserved = new();
    private static int _frame = -1;
    private static GameObject _prefab;
    private static readonly (float X, float Z)[] Sites =
    {
        (7.60f, -13.57f), (8.66f, -13.64f), (9.47f, -13.65f), (7.20f, -13.18f), (8.32f, -13.21f),
        (7.00f, -12.54f), (7.54f, -12.54f), (8.08f, -12.54f), (8.62f, -12.54f), (9.16f, -12.54f),
        (9.70f, -12.54f), (7.47f, -14.04f), (8.90f, -14.04f), (9.88f, -13.17f), (8.02f, -13.67f)
    };

    private static bool Host => Round.Active && GameManager.instance.IsServer &&
        GameManager.instance.CurrentLevel.Id == LevelId.Restaurant && !GameManager.instance.InTestModeVar.Value;

    internal static bool CanSupply(int missing) => Host && (missing <= 0 || (Prefab() && FindSpace(missing, Free)));

    internal static bool Ensure(int needed) => Host && Supply.Begin(needed, n => Spawn(n, null));

    internal static bool Recover(int remaining, int live, Dictionary<ulong, PickUpInteractable> paper) =>
        Host && paper != null && Supply.Replace(remaining, live, n => Spawn(n, paper));

    // 抽纸架和任务补给用同一件原版预制体。主动抽纸不启动补给，也不占用开局补给次数。
    internal static bool Dispense(Vector3 point) => Host && Spawn(1, null, point);

    internal static bool IsDispensed(PickUpInteractable item) =>
        Added.Exists(entry => entry.FromRack && ReferenceEquals(entry.Item, item));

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

    internal static bool FindSpace(int count, Vector3[] free, Vector3? outlet = null)
    {
        if (count <= 0 || free == null || free.Length < count)
            return false;
        // 同帧内多个刚体归位或补给时，物理查询可能还看不到前一团纸。
        if (_frame != Time.frameCount)
        {
            Reserved.Clear();
            _frame = Time.frameCount;
        }
        // 纸架口被鼠或其他纸团占住时，用洗手间里已经查过的备选落点。
        if (count == 1 && outlet is Vector3 at && !Reserved.Contains(at) &&
            !Physics.CheckSphere(at, .11f, Physics.AllLayers, QueryTriggerInteraction.Ignore))
        {
            free[0] = at;
            return true;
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

    private static bool Spawn(int count, Dictionary<ulong, PickUpInteractable> paper, Vector3? outlet = null)
    {
        // 拿走、藏起来的纸仍在场。只有消耗或销毁才空出名额。
        Added.RemoveAll(entry => !entry.Item || !entry.Item.IsSpawned);
        if (outlet.HasValue && !PaperSupply.CanDispense(Added.Count(entry => entry.FromRack)))
            return false;
        if (!Prefab() || !FindSpace(count, Free, outlet))
            return false;
        // 补给失败整批回滚，下次限频检查重新清点。
        int round = Round.Id;
        int first = Added.Count;
        try
        {
            for (int i = 0; i < count; i++)
            {
                Reserved.Add(Free[i]);
                var item = Object.Instantiate(_prefab, Free[i], Quaternion.identity).GetComponent<PickUpInteractable>();
                Added.Add((item, outlet.HasValue));
                item.NetworkObject.Spawn(destroyWithScene: true);
                if (Round.Id != round)
                    return false;
                if (!item.IsSpawned || !item.isActiveAndEnabled || (paper != null && paper.ContainsKey(item.NetworkObjectId)))
                {
                    Rollback(first);
                    return false;
                }
            }
        }
        catch (System.Exception error)
        {
            Debug.LogException(error);
            if (Round.Id == round)
                Rollback(first);
            return false;
        }
        if (paper != null)
            for (int i = first; i < Added.Count; i++)
                paper.Add(Added[i].Item.NetworkObjectId, Added[i].Item);
        return true;
    }

    // 用与原版 RespawnIfBelowMap 相同的界线。地板下鼠道里的纸仍留在原地。
    internal static void ReturnLost(PickUpInteractable item)
    {
        if (!item || !(item.transform.position.y < -1f) || !Supply.Started || !Host || !item.IsSpawned ||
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
        // Despawn 会触发网络回调。先摘出这一批，避免重开后继续收走新局的纸团。
        if (first == Added.Count)
            return;
        var removed = Added.GetRange(first, Added.Count - first);
        Added.RemoveRange(first, removed.Count);
        foreach (var entry in removed)
        {
            var item = entry.Item;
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
        Reserved.Clear();
        Supply.Reset();
        _prefab = null;
        // 离开场景交由原版清理。原场景重开只收回自己补出的自由纸团。
        if (Host && NetworkManager.Singleton && !NetworkManager.Singleton.ShutdownInProgress)
            Rollback(0);
        else
            Added.Clear();
    }
}
