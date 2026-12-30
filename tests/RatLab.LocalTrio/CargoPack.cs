using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    // Select two existing, unclaimed objects. A hidden theft goal does not authorize a pickup.
    private static string PackSources()
    {
        var stock = Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None)
            .Where(item => item.IsSpawned && item.isActiveAndEnabled && !item.HeldBy && item.IsOwner &&
                item.HoldableByRat && item.GetComponentsInChildren<MeshRenderer>().Any(m => m.enabled))
            .OrderBy(item => item.NetworkObjectId).ToArray();
        bool Cheese(PickUpInteractable item, bool instant) =>
            item.ItemId == "cheese" && item.TryGetComponent<RatEatable>(out var food) && food.IsSpawned &&
            food.FoodAmount > 0 && food.InstantlyEat == instant && !food.IsTimingVar.Value;
        var first = stock.FirstOrDefault(item => Cheese(item, false) && item.CanBeInteractedBy(_actor));
        var second = stock.OfType<StealInteractable>()
            .Where(item => item.GameGoal is GameGoal.StealRing or GameGoal.StealReservedSign &&
                Game.GoalIsActive(item.GameGoal) && !item.IsInNest() && item.CanBeInteractedBy(_shell))
            .OrderByDescending(item => item.GameGoal == GameGoal.StealRing).FirstOrDefault();
        PickUpInteractable other = second ? second :
            stock.FirstOrDefault(item => Cheese(item, true) && item.CanBeInteractedBy(_shell));
        Require("two real eligible cargo items", first && other && first != other);
        return $"{first.NetworkObjectId}|{other.NetworkObjectId}";
    }

    private static bool PackHeld(PickUpInteractable item, RatController holder) =>
        item && item.IsSpawned && item.HeldBy == holder &&
        (holder ? holder.HeldObject == item && item.OwnerClientId == holder.OwnerClientId :
            item.OwnerClientId == NetworkManager.ServerClientId);

    // Only the owner positions its rat and initiates a native interaction. The game changes both
    // links and ownership on the server, including on the second pickup after the handoff.
    private static void TakePackItem(RatController rat, PickUpInteractable item)
    {
        var point = item.transform.position;
        rat.TeleportTo(point + Vector3.left * .16f + Vector3.up * .02f, Quaternion.LookRotation(Vector3.right));
        Physics.SyncTransforms();
        Require("native pack pickup " + item.ItemId, rat.IsOwner && rat.CanControlCharacter() &&
            !rat.HeldObject && PackHeld(item, null) && item.CanBeInteractedBy(rat) &&
            Vector3.Distance(rat.CharacterController.transform.position, point) <= rat.MaxInteractDistance);
        item.StartInteract(rat);
    }

    private static void PlacePackCarrier()
    {
        // Same open kitchen floor as the four-rat practice check. Keep the two mouths apart.
        var middle = new Vector3(-10.887f, 0f, -3.924f);
        if (Cook)
        {
            _chef.TeleportTo(ChefFloor(middle + Vector3.right * 1.65f), Quaternion.LookRotation(Vector3.left));
            _chef.CameraPositionTransform.localEulerAngles = new Vector3(40f, 0, 0);
        }
        else
        {
            var rat = Pilot ? _actor : _shell;
            rat.TeleportTo(Floor(middle + Vector3.forward * (Pilot ? -.24f : .24f)), Quaternion.LookRotation(Vector3.right));
        }
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
    }

    private static IEnumerable<Func<bool>> CheckPacking()
    {
        yield return CargoGate("pack-source", Host ? PackSources() : "ok");
        var ids = CargoData("host", "pack-source").Split('|').Select(s => ulong.Parse(s, CultureInfo.InvariantCulture)).ToArray();
        var spawned = Net.SpawnManager.SpawnedObjects;
        yield return Until("replicated original cargo", () => ids.All(spawned.ContainsKey));
        var food = spawned[ids[0]].GetComponent<PickUpInteractable>();
        var other = spawned[ids[1]].GetComponent<PickUpInteractable>();
        string kind = other switch
        {
            StealInteractable { GameGoal: GameGoal.StealRing } => "ring",
            StealInteractable { GameGoal: GameGoal.StealReservedSign } => "sign",
            _ => "cheese"
        };
        Require("matching unmodified scene cargo", food && other && food != other && food.ItemId == "cheese" &&
            food.GetComponent<RatEatable>() is { InstantlyEat: false, FoodAmount: > 0 } &&
            (kind == "cheese" ? other.ItemId == "cheese" &&
                other.GetComponent<RatEatable>() is { InstantlyEat: true, FoodAmount: > 0 } :
                Game.GoalIsActive(((StealInteractable)other).GameGoal)) && _taunts == 0);
        var source = GameObject.Find("rice") ?? GameObject.Find("rice (1)");
        Require("native rice bag mesh and material", source && source.GetComponent<MeshFilter>().sharedMesh &&
            source.GetComponent<MeshRenderer>().sharedMaterial);
        var cargo = new[] { food, other };
        var shapes = cargo.SelectMany(item => item.GetComponentsInChildren<Collider>(true))
            .Select(c => (Part: c, Enabled: c.enabled)).ToArray();
        double deadline = 0;

        bool Hands(RatController a, RatController b) => Fresh && Epoch == _epoch &&
            PackHeld(food, a) && PackHeld(other, b) && !_chef.IsHoldingItem &&
            _actor.HeldObject == (a == _actor ? food : b == _actor ? other : null) &&
            _shell.HeldObject == (a == _shell ? food : b == _shell ? other : null);

        Func<bool> Observe(string stage, RatController a, RatController b)
        {
            bool active = stage is "active" or "drop" or "transfer";
            bool cast = stage is not ("empty" or "ready");
            double until = PackUntil;
            float wait = (float)Read(State, "Wait");
            var bags = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
                .Where(m => m.name == "RatLab · Parcel").ToArray();
            bool Covered(PickUpInteractable item) => Cook && active && item.HeldBy;
            bool Visible(PickUpInteractable item) => item.GetComponentsInChildren<MeshRenderer>()
                .Any(m => m.enabled && !m.forceRenderingOff);
            int visible = cargo.Count(Visible);
            string Holder(PickUpInteractable item) => item.HeldBy ? item.HeldBy.NetworkObjectId.ToString() : "-";
            Log($"cargo-pack stage={stage} r={_cargoRound} epoch={Epoch} food={food.NetworkObjectId} " +
                $"other={other.NetworkObjectId} kind={kind} foodBy={Holder(food)} foodOwner={food.OwnerClientId} " +
                $"otherBy={Holder(other)} otherOwner={other.OwnerClientId} bags={bags.Length} visible={visible} " +
                $"until={until.ToString("F6", CultureInfo.InvariantCulture)} wait={wait.ToString("F3", CultureInfo.InvariantCulture)} taunts={_taunts}");
            Require("pack holders and controls " + stage, Hands(a, b) &&
                _actor.CanControlCharacter() == Pilot && _shell.CanControlCharacter() == Partner &&
                _chef.CanControlCharacter() == Cook && _taunts == (Pilot ? cast ? 2 : 1 : 0) &&
                shapes.Length >= 2 && shapes.All(s => s.Part && s.Part.enabled == s.Enabled));
            Require("pack deadline and cooldown " + stage, (active ? until == deadline && until > ServerNow : until == 0) &&
                (!cast || active || ServerNow >= deadline) && (Pilot && cast ?
                    wait is > 0 and <= 30 && (float)Read(State, "Cooldown") == 30 &&
                    Math.Abs(ServerNow + wait - deadline - 24) < 1.6 : wait == 0));
            Require("pack local models and original cargo " + stage, bags.Length == cargo.Count(Covered) &&
                visible == 2 - bags.Length && cargo.All(item => Covered(item) ?
                    item.GetComponentsInChildren<MeshRenderer>(true).All(m => m.forceRenderingOff) &&
                    bags.Count(m => Vector3.Distance(m.bounds.center, item.transform.position) < .12f) == 1 : Visible(item)) &&
                bags.All(m => m.enabled && !m.forceRenderingOff && m.sharedMaterial == source.GetComponent<MeshRenderer>().sharedMaterial &&
                    m.GetComponent<MeshFilter>().sharedMesh == source.GetComponent<MeshFilter>().sharedMesh &&
                    m.transform.localScale == bags[0].transform.localScale &&
                    m.GetComponents<Component>().All(c => c is Transform or MeshFilter or MeshRenderer)));
            return CargoGate("pack-" + stage, until.ToString("R", CultureInfo.InvariantCulture));
        }

        yield return Until("empty pack hands", () => Hands(null, null) && Game.GetControlledPlayerController().CanControlCharacter());
        yield return CargoGate("pack-begin");
        if (Pilot)
            Taunt();
        yield return Until("empty native F", () => !Pilot || _taunts == 1);
        yield return CargoGate("pack-empty-input");
        yield return Delay(.5f);
        yield return Observe("empty", null, null);
        if (Pilot)
            TakePackItem(_actor, food);
        if (Partner)
            TakePackItem(_shell, other);
        yield return Until("both native pickups", () => Hands(_actor, _shell));
        PlacePackCarrier();
        yield return CargoGate("pack-placed");
        yield return Delay(.9f);
        Hud("pack-ready");
        yield return Observe("ready", _actor, _shell);
        if (Pilot)
            Taunt();
        yield return Until("pack confirmed", () => Hands(_actor, _shell) && PackUntil > ServerNow && (!Pilot || _taunts == 2));
        deadline = PackUntil;
        yield return Delay(.2f);
        Hud("pack-active");
        yield return Observe("active", _actor, _shell);
        Require("same pack deadline on all peers", Roles.All(role => CargoData(role, "pack-active") ==
            deadline.ToString("R", CultureInfo.InvariantCulture)));
        if (Partner)
            other.Drop(_shell);
        yield return Until("other returned to server", () => Hands(_actor, null));
        yield return Delay(.14f);
        yield return Observe("drop", _actor, null);
        if (Pilot)
            food.Drop(_actor);
        yield return Until("two native drops", () => Hands(null, null));
        yield return CargoGate("pack-loose");
        if (Pilot)
            TakePackItem(_actor, other);
        if (Partner)
            TakePackItem(_shell, food);
        yield return Until("both native handoffs", () => Hands(_shell, _actor));
        PlacePackCarrier();
        yield return CargoGate("pack-handoff");
        yield return Delay(.45f);
        yield return Observe("transfer", _shell, _actor);
        yield return Until("pack natural expiry", () => ServerNow >= deadline && PackUntil == 0 && Hands(_shell, _actor));
        yield return Delay(.2f);
        yield return Observe("expired", _shell, _actor);
        if (Pilot)
            other.Drop(_actor);
        if (Partner)
            food.Drop(_shell);
        yield return Until("cargo released", () => Hands(null, null));
        yield return Observe("clear", null, null);
    }
}
