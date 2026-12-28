using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static ulong _mealId;
    private static int _foodCount;
    private static int MealsEaten()
    {
        for (int i = 0; i < Game.ScoreDatas.Count; i++)
        {
            var row = Game.ScoreDatas[i];
            if (!row.IsChefData && row.ClientId == Rat.OwnerClientId)
                return row.GetValue(ScoreDataField_Rat.FoodEaten);
        }
        return -1;
    }

    private static Vector3 FoodSite(int i)
    {
        var type = _rooms.GetType("RatLab.Rooms.NativeRemix", true);
        var door = (Vector3)AccessTools.Method(type, "Door").Invoke(null, new object[] { i });
        var face = (Vector3)AccessTools.Method(type, "Direction").Invoke(null, new object[] { i });
        float side = (i, Layout) switch { (3, 1) => -.75f, (3, 2) => .55f, _ => .75f };
        return door - face * 1.28f - Vector3.Cross(Vector3.up, face) * side;
    }

    private static bool InRemix(PickUpInteractable item)
    {
        if (!item || !item.IsSpawned || !item.GetComponent<RatEatable>())
            return false;
        var p = item.transform.position;
        return p.x is > 37 and < 57 && p.z is > 34 and < 62 && p.y is > .75f and < 3;
    }

    private static IEnumerable<Func<bool>> CheckMeals(bool eat)
    {
        if (!eat)
        {
            var foods = Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None).Where(InRemix)
                .OrderBy(i => i.NetworkObjectId).ToArray();
            _foodCount = foods.Length;
            Require(_foodCount is >= 1 and <= 4 && MealsEaten() == 0 && Points() == 0 &&
                foods.All(f => !f.HeldBy && f.IsOwner == Host && f.OwnerClientId == NetworkManager.ServerClientId &&
                f.GetComponent<RatEatable>().IsSpawned), "existing food starts unheld and belongs to the server");
            var ids = string.Join(",", foods.Select(f => f.NetworkObjectId));
            var sites = Enumerable.Range(0, 4).Select(FoodSite).ToArray();
            var layout = new List<string>();
            foreach (var item in foods)
            {
                var point = item.transform.position;
                int site = Enumerable.Range(0, 4).OrderBy(i => FlatDistance(point, sites[i])).First();
                var error = FlatDistance(point, sites[site]);
                Require(error < 1.2f && point.y is > .90f and < 1.85f, "network food within original doorway area");
                layout.Add($"{item.NetworkObjectId}:{site}");
                Log($"FOOD id={item.NetworkObjectId} owner={item.OwnerClientId} site={site} mm={Millimetres(point)} delta={Mathf.RoundToInt(error * 1000)}");
            }
            var chosen = foods.Where(f => f.HoldableByRat && f.GetComponent<RatEatable>().FoodAmount > 0 &&
                !f.GetComponent<RatEatable>().IsPoisonedVar.Value).OrderBy(f => f.GetComponent<RatEatable>().InstantlyEat)
                .ThenBy(f => f.NetworkObjectId).FirstOrDefault();
            Require(chosen, "existing safe food available for a mouse");
            _mealId = chosen.NetworkObjectId;
            string selection = string.Join(",", layout) + "/" + _mealId;
            Log($"PANTRY count={_foodCount} ids={ids} selected={_mealId}");
            yield return Gate("pantry", selection);
            Require(PeerData("pantry") == selection, "both peers agree on existing food and doorway sites");
            yield break;
        }

        var food = Net.SpawnManager.SpawnedObjects[_mealId].GetComponent<RatEatable>();
        var pickup = food.PickupInteractable;
        bool instant = food.InstantlyEat;
        Require(InRemix(pickup) && !pickup.HeldBy && !Rat.HeldObject && pickup.CanBeInteractedBy(Rat) &&
            pickup.OwnerClientId == NetworkManager.ServerClientId && !food.IsPoisonedVar.Value && food.FoodAmount > 0,
            "native meal available before pickup");
        if (!IsChef)
        {
            var start = pickup.transform.position;
            var direction = Flat(FoodSite(0) - start);
            if (direction.magnitude < 1)
                direction = Vector3.right;
            var stand = start + direction.normalized * .26f;
            stand.y = 1.125f;
            Rat.TeleportTo(stand, Quaternion.LookRotation(start - stand));
            GameCamera.instance.HardsetPosition();
            yield return Delay(.4f);
            Require(Rat.CharacterController.isGrounded && Vector3.Distance(Rat.CharacterController.transform.position,
                pickup.transform.position) < .55f && pickup.CanBeInteractedBy(Rat), "mouse is beside existing network food");
        }
        yield return Gate("meal-available");
        if (!IsChef)
            pickup.StartInteract(Rat);
        yield return Until("native meal pickup ownership", () => Rat.HeldObject == pickup && pickup.HeldBy == Rat &&
            pickup.OwnerClientId == Rat.OwnerClientId && food.CanBeInteractedBy(Rat), 12);
        Log($"HELD id={_mealId} owner={pickup.OwnerClientId} instant={instant}");
        yield return Gate("meal-owned");
        if (!IsChef)
            food.StartInteract(Rat);
        if (!instant)
        {
            yield return Until("original meal progress", () => food && food.IsTimingVar.Value && food.FillAmountVar.Value > 0, 8);
            Require(MealsEaten() == 0, "partial meal is not counted");
        }
        yield return Until("original meal removal and score", () => (!food || !food.IsSpawned) && !Rat.HeldObject &&
            !Net.SpawnManager.SpawnedObjects.ContainsKey(_mealId) && MealsEaten() == 1, 12);
        Require(Points() == 0 && Game.RestaurantRatingVar.Value == 2 && Game.CurrentGameState.Value == GameState.InGame,
            "food score leaves both goals intact");
        Log($"EAT id={_mealId} meals=1 goals=0 stars=2");
        yield return Gate("meal-eaten");
    }
}
