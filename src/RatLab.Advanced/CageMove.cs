using System.Linq;
using Unity.Netcode.Components;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>全体厨师共用的空笼搬迁。沿用原笼与原预置点，笼门和数独保留原状态。</summary>
internal static class CageMove
{
    private static float _readyAt;
    internal static int LastSite { get; private set; }
    public static float Remaining => Plugin.MovingCage ? Mathf.Max(0f, _readyAt - Time.time) : -1f;

    public static void Reset()
    {
        LastSite = 0;
        _readyAt = 0;
    }

    public static bool TryMove(ChefController chef)
    {
        var game = GameManager.instance;
        var cage = game.RatCage;
        if (!game.IsHost || !cage || Remaining != 0 || !chef || chef.IsHoldingItem ||
            Listening.CageDistance(chef) > Balance.CageMoveReach || cage.CageDoorInteractable.IsOpenVar.Value ||
            cage.CageDoorInteractable.IsTimingVar.Value || cage.GetRatReport().CaughtCount != 0 ||
            game.ChefControllers.Exists(c => c && c.HeldRat))
            return false;

        var spots = Object.FindObjectsByType<CageSpawn>(FindObjectsSortMode.None)
            .Where(s => !(s.Location == Location.StorageRoom && Seating.Uses(Restaurant.Layout, 3)) &&
                Vector3.Distance(s.transform.position, cage.transform.position) > 2f &&
                !game.AllPlayerControllers.Exists(p => p && p.IsSpawned && p is not GhostController &&
                    Vector3.Distance(p.CharacterController.transform.position, s.transform.position) < 1.8f)).ToArray();
        if (spots.Length == 0)
            return false;

        var spot = spots[Random.Range(0, spots.Length)];
        cage.GetComponent<NetworkTransform>().Teleport(spot.transform.position, cage.transform.rotation, cage.transform.localScale);
        cage.LocationVar.Value = spot.Location;
        LastSite = (int)spot.Location;
        _readyAt = Time.time + 60f;
        return true;
    }

    internal static string Name(int site) => (Location)site switch
    {
        Location.Kitchen => "厨房",
        Location.StorageRoom => "储藏室",
        Location.MainRestaurant => "餐厅",
        Location.Hearth => "壁炉旁",
        Location.Bar => "吧台",
        Location.BackOffice => "办公室",
        _ => "未知区域"
    };
}
