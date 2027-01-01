using System.Collections.Generic;
using RatLab.Rooms;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

internal static partial class TestRoomChecks
{
    private static IEnumerable<object> CheckMap(string id, bool retry)
    {
        var game = GameManager.instance;
        bool placed = id switch
        {
            "tour-original" => MapTour.Original && !NativeReorder.Active,
            "rooms.random-reorder" => NativeOpenKitchen.Active || NativeGravityAnomaly.Active,
            "reorder-openkitchen" => NativeOpenKitchen.Active && !NativeClosingTime.Active,
            "reorder-anomaly" => NativeGravityAnomaly.Active,
            "reorder-mirror" => NativeMirrorHall.Active && NativeMirrorHall.MirroredPropCount > 0,
            "reorder-flooded" => NativeFloodedBistro.Active && NativeFloodedBistro.Sunk == 0f,
            "reorder-unfinished" => NativeUnfinishedDiner.Active && NativeUnfinishedDiner.Half == 0,
            "reorder-storm" => NativeStormCycle.Active && !GameObject.Find(NativeStormCycle.DarkGroupName),
            "reorder-closing" => NativeClosingTime.Active && NativeOpenKitchen.Active,
            _ => false
        };
        Require(placed && MapTour.Active && NativeReorder.Layout == ReorderLab.ActiveLayout &&
            !ReorderLab.Scoring && game.InTestModeVar.Value, $"free restaurant {id} retry={retry}");
        var keys = GameCanvas.instance.GetScreen<GameScreen>().transform.Find("Restaurant keys")
            ?.GetComponent<TextMeshProUGUI>();
        Require(keys && keys.isActiveAndEnabled && !keys.isTextTruncated && !keys.isTextOverflowing &&
            keys.text == MapTour.Controls(TestCatalog.CurrentTitle), $"visible tour keys {id}");

        if (MapTour.Original || NativeFloodedBistro.Active)
        {
            var first = game.GetControlledPlayerController();
            Room.Assist(Key.V);
            yield return null;
            var other = game.GetControlledPlayerController();
            Require(other && other.IsControlled && (first is ChefController) != (other is ChefController),
                $"V switches sides on {id}");
            Room.Assist(Key.T);
            yield return null;
            var at = other.CharacterController.bounds.center;
            Require(at.x > 2f && at.x < 13f && at.z > 2f && at.z < 6f, $"T reaches the dining hall on {id}");
            Room.Assist(Key.V);
            yield return null;
            Require(first.IsControlled && !other.IsControlled, $"V returns to the first player on {id}");
        }

        int stars = game.RestaurantRatingVar.Value;
        if (NativeFloodedBistro.Active)
        {
            float low = NativeFloodedBistro.Surface(NativeFloodedBistro.Bow);
            Room.Assist(Key.G);
            yield return null;
            Require(NativeFloodedBistro.Sunk == 1f && NativeFloodedBistro.Surface(NativeFloodedBistro.Bow) > low,
                "G raises the water");
            // 第一次在高水位直接重开，第二次试退水。
            if (retry)
            {
                Room.Assist(Key.G);
                yield return null;
                Require(NativeFloodedBistro.Sunk == 0f, "G lowers the water");
            }
        }
        else if (NativeStormCycle.Active)
        {
            Room.Assist(Key.G);
            yield return null;
            var dark = GameObject.Find(NativeStormCycle.DarkGroupName);
            Require(dark && dark.activeInHierarchy, "G starts the blood moon");
            Room.Assist(Key.G);
            yield return null;
            Require(dark && !dark.activeSelf, "G restores the restaurant lights");
        }
        else if (NativeUnfinishedDiner.Active)
        {
            bool east = NativeUnfinishedDiner.EastWhite;
            Room.Assist(Key.G);
            yield return null;
            Require(NativeUnfinishedDiner.EastWhite != east, "G swaps the clay furniture");
        }
        Require(game.RestaurantRatingVar.Value == stars, $"{id} previews preserve the score");
    }
}
