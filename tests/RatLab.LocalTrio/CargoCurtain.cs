using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.LocalTrio;

// Only observes the controlled character's native collision callback. It never pushes either body.
internal sealed class CargoContact : MonoBehaviour
{
    internal BoxCollider Barrier;
    internal bool Touched;
    private void OnControllerColliderHit(ControllerColliderHit hit)
    {
        if (Barrier && hit.collider == Barrier)
            Touched = true;
    }
}

public sealed partial class TrioProbe
{
    private static IEnumerable<Func<bool>> CheckCurtain()
    {
        bool east = _cargoRound == 1;
        var center = east ? new Vector3(2, 0, -4) : new Vector3(-3, 0, 3);
        var hinge = east ? new Vector3(2, 1.45f, -4.6f) : new Vector3(-2.4f, 1.45f, 3);
        var leaf = Object.FindObjectsByType<BigRotatingDoorInteractable>(FindObjectsSortMode.None)
            .Single(d => d.IsSpawned && Vector3.Distance(d.transform.position, hinge) < .12f);
        var forward = east ? Vector3.right : Vector3.forward;
        var heading = Quaternion.LookRotation(forward);
        var lane = center - Vector3.Cross(Vector3.up, forward) * .12f;
        var runner = east ? _actor : _actor.OwnerClientId == 0 ? _actor : _shell;
        bool running = runner.IsOwner;
        string side = Cook ? "chef" : running ? "mouse" : "observer";
        var me = Game.GetControlledPlayerController();
        var cc = me.CharacterController;
        float Depth(PlayerController actor) => Vector3.Dot(actor.CharacterController.bounds.center - center, forward);
        static BoxCollider GateBox() => GameObject.Find("RatLab · Door curtain")?.GetComponent<BoxCollider>();
        static string Stamp(double time) => time.ToString("R", CultureInfo.InvariantCulture);

        // Only stage the start. Every subsequent crossing attempt uses the real local controller.
        if (Cook)
        {
            _chef.TeleportTo(ChefFloor(lane - forward * 1.35f), heading);
            _chef.CameraPositionTransform.localEulerAngles = Vector3.zero;
            if (!leaf.IsFullyOpen)
                leaf.ToggleDoorServerRpc(forward, false);
        }
        else if (running)
            runner.TeleportTo(lane - forward * .55f + Vector3.up * .13f, heading);
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
        yield return CargoGate("door-setup");
        yield return Until("open stock kitchen door", () => leaf.IsFullyOpen && leaf.CanBeInteractedBy(_chef) &&
            Depth(_chef) is < -1 and > -1.6f && Depth(runner) is < -.4f and > -.75f);
        yield return Delay(.65f);
        Require("empty hands at the original open kitchen door", me.IsOwner && me.CanControlCharacter() &&
            !runner.HeldObject && !_chef.IsHoldingItem && NoPackOrCurtain && !GateBox() &&
            (!Cook || (float)Read(State, "Wait") == 0));
        var eye = _chef.CameraPositionTransform;
        Log($"cargoAim r={_cargoRound} eye={eye.position:F3} forward={eye.forward:F3} leaf={leaf.transform.position:F3} " +
            $"chef={Depth(_chef):F3} mouse={Depth(runner):F3} owner={runner.OwnerClientId}");
        yield return CargoGate("door-ready");
        double before = ServerNow;
        if (Cook)
            _shift = Time.frameCount + 1;
        yield return Until("sprint arms the door on every peer", () => Fresh && CurtainDoor == _cargoRound &&
            CurtainUntil > ServerNow && GateBox() && !GateBox().enabled, 5);
        var gate = GateBox();
        var raised = CurtainUntil;
        float angle = leaf.OpenAmountVar.Value;
        Require("short cloth starts open for eight seconds", leaf.IsFullyOpen && !gate.enabled && !gate.isTrigger &&
            Vector3.Distance(gate.transform.position, center + Vector3.up * 1.45f) < .01f &&
            Vector3.Distance(gate.size, new Vector3(1.2f, 2.9f, .06f)) < .001f &&
            Vector3.Dot(gate.transform.forward, forward) > .99f && gate.transform.Find("Drape").localScale.y < .3f &&
            (!Host || raised >= before + 7.95 && raised <= ServerNow + 8.05) &&
            (!Cook || (float)Read(State, "Cooldown") == 30 && (float)Read(State, "Wait") > 25));
        Log($"curtain r={_cargoRound} phase=armed door={CurtainDoor} leaf={leaf.NetworkObjectId} runner={runner.NetworkObjectId} raised={Stamp(raised)} gate=False");
        yield return CargoGate("door-armed", Stamp(raised));
        Require("same armed curtain deadline", Roles.All(r => CargoData(r, "door-armed") == Stamp(raised)));

        bool MoveTo(float depth, out int steps)
        {
            steps = 0;
            for (; steps < 65;)
            {
                float start = Depth(me), difference = depth - start;
                if (Mathf.Abs(difference) < .01f)
                    return true;
                cc.Move(forward * Mathf.Clamp(difference, -.05f, .05f));
                steps++;
                if (Mathf.Abs(Depth(me) - start) < .001f)
                    return false;
            }
            return false;
        }

        // Holding the threshold long enough to observe replication distinguishes a crossing from a teleport.
        foreach (var (key, at) in new[] { ("middle", 0f), ("back", -.55f), ("middle-again", 0f) })
        {
            if (running)
                Require("mouse reaches " + key, MoveTo(at, out _));
            yield return Until("replicated " + key, () => Mathf.Abs(Depth(runner) - at) < .045f, 3);
            yield return Delay(.1f);
            Require("turning back leaves the curtain raised", Fresh && CurtainDoor == _cargoRound &&
                CurtainUntil == raised && !gate.enabled && leaf.IsFullyOpen);
            yield return CargoGate("door-" + key);
        }
        before = ServerNow;
        if (running)
            Require("first actual mouse crossing", MoveTo(.62f, out _));
        yield return Until("two-sided cloth and real barrier", () => Fresh && CurtainDoor == _cargoRound + 2 &&
            CurtainUntil > ServerNow && gate && gate.enabled && Depth(runner) > .35f, 4);
        double closed = CurtainUntil;
        Require("solid curtain does not close the original door", closed < raised && leaf.IsFullyOpen &&
            leaf.OpenAmountVar.Value == angle && !gate.isTrigger && gate.transform.Find("Drape").localScale == Vector3.one &&
            gate.GetComponentsInChildren<MeshRenderer>().Count(m => m.name == "Cloth" && m.enabled && !m.forceRenderingOff) == 2 &&
            (!Host || closed >= before + 1.95 && closed <= ServerNow + 2.05));
        Log($"curtain r={_cargoRound} phase=down door={CurtainDoor} leaf={leaf.NetworkObjectId} runner={runner.NetworkObjectId} until={Stamp(closed)} gate=True");
        yield return CargoGate("door-down", Stamp(closed));
        Require("same lowered deadline", Roles.All(r => CargoData(r, "door-down") == Stamp(closed)));

        bool hit = Physics.RaycastAll(lane + Vector3.up - forward * .5f, forward, 1f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore).Any(h => h.collider == gate);
        int steps = 0;
        float measured = 0;
        if (Cook || running)
        {
            var contact = cc.gameObject.AddComponent<CargoContact>();
            contact.Barrier = gate;
            try
            {
                bool crossed = MoveTo(Cook ? .58f : -.51f, out steps);
                measured = Depth(me);
                hit &= !crossed && contact.Touched && (Cook ? measured is < -.20f and > -.62f : measured is > .035f and < .30f);
            }
            finally { Object.Destroy(contact); }
        }
        Log(FormattableString.Invariant($"curtain r={_cargoRound} phase=contact actor={side} depth={measured:F3} steps={steps} hit={hit}"));
        Require("door curtain is the actual obstruction before expiry", hit && gate && gate.enabled &&
            leaf.IsFullyOpen && CurtainUntil == closed && ServerNow < closed);
        if (running)
            Require("mouse clears the other landing", MoveTo(1.32f, out _));
        yield return CargoGate("contact");
        yield return Until("natural curtain expiry", () => Fresh && ServerNow >= closed && CurtainDoor == 0 &&
            CurtainUntil == 0 && !GateBox(), 6);
        Require("native leaf unchanged and cooldown still running", leaf.IsFullyOpen && leaf.OpenAmountVar.Value == angle &&
            (!Cook || (float)Read(State, "Wait") > 0));
        yield return Until("mouse landing replicated", () => Depth(runner) > 1.14f, 3);
        yield return CargoGate("door-expired");
        if (Cook)
        {
            Require("chef crosses after expiry", MoveTo(.58f, out steps));
            measured = Depth(me);
            Require("chef clears the mouse return", MoveTo(-1.25f, out _));
        }
        yield return CargoGate("chef-passed");
        yield return Until("chef landing replicated", () => Depth(_chef) < -1.04f, 3);
        if (running)
        {
            Require("mouse crosses after expiry", MoveTo(-.51f, out steps));
            measured = Depth(me);
        }
        Log(FormattableString.Invariant($"curtain r={_cargoRound} phase=open door={CurtainDoor} leaf={leaf.NetworkObjectId} actor={side} depth={measured:F3} steps={steps} gate=False"));
        yield return Until("mouse across on every peer", () => Depth(runner) < -.35f && !GateBox() && leaf.IsFullyOpen, 3);
        yield return CargoGate("door-open");
    }
}
