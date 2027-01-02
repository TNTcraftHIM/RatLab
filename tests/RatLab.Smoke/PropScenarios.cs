using System.Linq;
using System.Reflection;
using RatLab.Advanced;
using Unity.Netcode;
using UnityEngine;

internal static partial class Scenarios
{
    private static void CheckProps()
    {
        var saved = (GunRange.Objects, Physics.Wall, Physics.LandingZones, UiProbe.AllowSceneEffect, Time.deltaTime);
        try
        {
            UiProbe.AllowSceneEffect = true;
            Time.deltaTime = 0;
            CheckLocalProp();
            CheckRemoteProp();
            CheckForcedUncover();
            CheckBowlMirrors();
            CheckThirdPersonProp();
        }
        finally
        {
            (GunRange.Objects, Physics.Wall, Physics.LandingZones, UiProbe.AllowSceneEffect, Time.deltaTime) = saved;
        }
    }

    private static bool PropPrompt(RatController rat) =>
        (bool)_advanced.GetType().Assembly.GetType("RatLab.Advanced.Puppet", throwOnError: true)
            .GetMethod("HasPropTarget", BindingFlags.Static | BindingFlags.NonPublic)
            .Invoke(null, new object[] { rat });

    private static PickUpInteractable AimAtProp(RatController rat)
    {
        rat.InFirstPersonVar.Value = true;
        var eye = rat.FirstPersonCameraPosition;
        eye.position = rat.CharacterController.bounds.center;
        var point = eye.position + eye.forward * .45f;
        var item = new PickUpInteractable { NetworkObjectId = 4701, Body = new Rigidbody { position = point } };
        Net.SpawnManager.SpawnedObjects[item.NetworkObjectId] = item.NetworkObject;
        item.transform.position = point;
        item.Parts = new[] { new Collider { Parent = item, attachedRigidbody = item.Body, bounds = new Bounds(point, Vector3.one * .1f) } };
        GunRange.Objects = item.Parts;
        return item;
    }

    private static void CheckLocalProp()
    {
        SeatPlayers(4, 4);
        EnterLobby(Time.time + 1);
        StartRound(Time.time + 1, PuppetDrill, ChefStyle.Listen);
        var camera = GameCamera.instance;
        camera.LateUpdate();
        var item = AimAtProp(Runner);
        Runner.PossibleInteractables.Add(item);
        Fighter.CharacterController.transform.position = Vector3.forward * .2f;
        GunRange.Objects = item.Parts.Append(GunTarget(Fighter)).ToArray();
        Require(PropPrompt(Runner), "a visible pickup takes priority over a close rat on the same ray");
        Runner.FirstPersonCameraPosition.forward = new Vector3(1);
        Fighter.CharacterController.transform.position = new Vector3(.2f);
        GunRange.Objects = item.Parts.Append(GunTarget(Fighter)).ToArray();
        Require(!PropPrompt(Runner), "turning away clears a stale prop prompt before pressing F");
        Runner.PressTaunt();
        Require(!Runner.HeldObject && Last(Chef).PuppetShell == 0 && Last(Runner).Wait == 0 && Runner.HungerAmountVar.Value == 1,
            "turning away from a selected item cannot redirect F to the teammate now under the crosshair");
        Runner.FirstPersonCameraPosition.forward = Vector3.forward;
        Tick(Time.time + .125f);
        Runner.EmoteIndexVar.Value = 1;
        Runner.PressTaunt();
        Require(item.HeldBy == Runner && Runner.HeldObject == item && item.Pickups == 1 && item.NetworkObject.DontDestroyWithOwner &&
            Last(Chef).PuppetActor == Runner.NetworkObjectId && Last(Chef).PuppetShell == item.NetworkObjectId &&
            Last(Runner).Wait == 20 && Almost(Runner.HungerAmountVar.Value, .95f),
            "F pairs the real pickup with the puppeteer and charges once");
        Runner.Update();
        int hardsets = camera.Hardsets;
        camera.LateUpdate();
        Require(Runner.EmoteCamera && !Runner.IsEmoting && Runner.PossibleInteractables.Count == 0 && Runner.CanControlCharacter(),
            "the wearer keeps movement and gains an orbit camera without starting an emote");
        S.Terms["interact_pick_up"] = "Pick up";
        S.Terms["interact_pick_up_item"] = "Pick up [name]";
        S.Terms["item_bullet_name"] = "bullet";
        Require(Runner.pickup.GetText(Chef) == "Pick up", "an unnamed prop still offers pickup to the chef");
        item.ItemId = "bullet";
        Require(Runner.pickup.GetText(Chef) == "Pick up bullet" && Fighter.pickup.GetText(Chef) == "Grab rat",
            "the pickup prompt names the worn object and leaves a nearby rat's prompt alone");

        Tick(Time.time + 1);
        camera.LateUpdate();
        var door = new CageDoorInteractable();
        door.StartInteract(Runner);
        door.StartTimedInteractionServerRpc(new(Runner));
        door.PerformTapServerRpc(new(Runner));
        var screen = (GameScreen)GameCanvas.instance.CurrentScreen;
        screen.UpdateEmoteMenu(Runner);
        var throwable = new Throwable { gameObject = item.gameObject };
        throwable.ThrowObjectServerRpc();
        var gun = new GunInteractable(4702);
        gun.Reload.LoadGunServerRpc(new(item));
        item.Drop(Runner);
        item.PickupServerRpc(new(Fighter), Fighter.OwnerClientId);
        gun.Pickup.PickupServerRpc(new(Runner), Runner.OwnerClientId);
        Require(!screen.EmoteTarget && door.Starts == 0 && !door.IsTimingVar.Value && door.Taps == 0 &&
            throwable.Throws == 0 && gun.Reload.Loads == 0 && !gun.Pickup.HeldBy && item.IsSpawned &&
            item.Drops == 0 && item.Pickups == 1 && item.HeldBy == Runner && Runner.HeldObject == item,
            "interaction, throw, reload and late pickup or drop calls cannot consume or replace a worn object");
        item.Body.angularVelocity = item.Body.linearVelocity = Vector3.up;
        Runner.PressTaunt();
        item.StartInteract(Runner);
        Runner.Update();
        camera.LateUpdate();
        Require(!Runner.HeldObject && !item.HeldBy && !item.NetworkObject.DontDestroyWithOwner &&
            item.Drops == 1 && item.Starts == 0 && Last(Chef).PuppetShell == 0,
            "F releases once and suppresses same-frame pickup");
        Require(item.Body.angularVelocity == Vector3.zero && item.Body.linearVelocity == Vector3.zero &&
            item.Body.position == item.transform.position && item.Body.position.z > 0 && item.Body.position.z < .45f,
            "the prop comes to rest at the wearer's feet");
        Require(Last(Runner).Wait == 19 && Last(Runner).BoostUntil == 0 && !Runner.EmoteCamera && camera.Hardsets == hardsets + 1,
            "voluntary release keeps cooldown and restores the camera");
        Tick(Time.time + .125f);
        item.StartInteract(Runner);
        Require(item.HeldBy == Runner && item.Pickups == 2, "native pickup is available again on the next frame");
        item.Drop(Runner);
    }

    private static byte[] PropPacket(PickUpInteractable item, double? at = null, ulong? target = null, Vector3? aim = null) =>
        PressPacket(RoleKeys.Of(Job.Puppeteer), at ?? Net.ServerTime.Time,
            new Vector3(0, Fighter.FirstPersonCameraPosition.position.y, 0), aim ?? Vector3.forward,
            (target ?? item.NetworkObjectId) + 1);

    private static void CheckRemoteProp()
    {
        SeatPlayers(3, 3);
        EnterLobby(Time.time + 1);
        StartRound(Time.time + 1, new[] { Job.None, Job.Puppeteer, Job.Trickster }, ChefStyle.Listen);
        var item = AimAtProp(Fighter);
        var opening = Snapshot(Fighter);
        var packet = PropPacket(item);
        int sent = Bus.Sent.Count;
        ulong id = Fighter.OwnerClientId;
        Bus.Inject(Scout.OwnerClientId, packet);
        Bus.Inject(id, PropPacket(item, target: item.NetworkObjectId + 1));
        Bus.Inject(id, PropPacket(item, aim: new Vector3(0, 0, -1)));
        Physics.Wall = true;
        Bus.Inject(id, packet);
        Physics.Wall = false;
        item.OwnerClientId = Scout.OwnerClientId;
        Bus.Inject(id, packet);
        item.OwnerClientId = NetworkManager.ServerClientId;
        Require(Bus.Sent.Count == sent && !Fighter.HeldObject && Last(Fighter).Wait == 0 && Fighter.HungerAmountVar.Value == 1,
            "a wrong sender, stale target, reversed aim, wall or transferred object cannot start either disguise");
        Bus.Inject(id, packet);
        Bus.Inject(id, packet);
        var wearing = Snapshot(Fighter);
        Require(Last(Fighter).PuppetShell == item.NetworkObjectId && item.OwnerClientId == id && item.Pickups == 1 &&
            item.Drops == 0 && Almost(Fighter.HungerAmountVar.Value, .95f) && Last(Fighter).Wait == 20,
            "a replayed request neither uncovers the remote wearer nor charges twice");
        double until = Net.ServerTime.Time + 2;
        Fighter.Grab(Chef);
        Tick(Time.time + .125f);
        Require(!Chef.HeldRat && !Fighter.IsHeldByChef && !Fighter.HeldObject && item.HeldBy == Chef &&
            Chef.HeldObject == item && item.OwnerClientId == Chef.OwnerClientId && item.Pickups == 2 && item.Drops == 1 &&
            !item.NetworkObject.DontDestroyWithOwner && Last(Fighter).PuppetShell == 0 && Last(Fighter).BoostUntil == until,
            "a chef takes the original prop and grants two seconds of escape without taking the wearer");
        var released = Snapshot(Fighter);
        item.DropServerRpc(new(Fighter));
        item.PickupServerRpc(new(Fighter), id);
        Require(item.Drops == 1 && item.Pickups == 2 && item.HeldBy == Chef && Chef.HeldObject == item && !Fighter.HeldObject,
            "late pickup and drop calls from the previous wearer cannot steal the delivered prop");
        item.Drop(Chef);
        item.PickupServerRpc(new(Fighter), id);
        Require(item.Pickups == 3 && item.HeldBy == Fighter && !Chef.HeldObject,
            "a real chef drop makes the delivered prop available for native pickup again");
        item.Drop(Fighter);
        AsGuest(Fighter, messages =>
        {
#if !RATLAB_PRACTICE
            Fighter.PossibleInteractables.Add(item);
            Fighter.InFirstPersonVar.Value = false;
            Fighter.EmoteIndexVar.Value = 1;
            var original = item.Parts[0].bounds;
            item.Parts[0].bounds = new Bounds(Fighter.CharacterController.bounds.center + Vector3.forward * .15f, original.size);
            Physics.LandingZones = item.Parts;
            Fighter.FirstPersonCameraPosition.forward = new Vector3(1);
            Require(!PropPrompt(Fighter), "an item at the guest's feet outside the submitted eye ray is not offered");
            InputController.instance.taunt = true;
            Draw();
            Require(messages.Sent.Count == 0,
                "a stale guest item cannot send a pickup or redirect F to a teammate");
            item.Parts[0].bounds = original;
            Fighter.EmoteIndexVar.Value = -1;
            Fighter.InFirstPersonVar.Value = true;
            Fighter.FirstPersonCameraPosition.forward = Vector3.forward;
            var lens = GameCamera.instance.Cam.transform;
            var savedLens = (lens.position, lens.forward);
            lens.position = Fighter.FirstPersonCameraPosition.position;
            lens.forward = Fighter.FirstPersonCameraPosition.forward;
            Require(PropPrompt(Fighter), "the matching guest eye ray offers the selected item again");
            InputController.instance.taunt = true;
            Draw();
            var outbound = messages.Sent.Single();
            Require(outbound.Channel == TestProtocol.Channel && outbound.Id == NetworkManager.ServerClientId &&
                outbound.Bytes.SequenceEqual(PropPacket(item, at: Fighter.NetworkManager.ServerTime.Time)) && !Fighter.HeldObject,
                "guest F sends one RolePress with the selected object and current eye ray");
            (lens.position, lens.forward) = savedLens;
#endif
            Fighter.NetworkManager.SpawnManager.SpawnedObjects[item.NetworkObjectId] = item.NetworkObject;
            messages.Inject(0, wearing);
            Tick(Time.time + .125f);
            Fighter.Update();
            Require(!Fighter.HeldObject && Fighter.EmoteCamera, "the pairing frame can arrive before native possession");
            int count = messages.Sent.Count;
            InputController.instance.taunt = true;
            Draw();
            var uncover = messages.Sent.Skip(count).Single();
            var press = Decode<PressMessage>(uncover.Bytes).Read();
            Require(uncover.Channel == TestProtocol.Channel && uncover.Id == NetworkManager.ServerClientId &&
                press.Role == RoleKeys.Of(Job.Puppeteer) && press.TargetPlusOne == 0,
                "guest F releases via an untargeted RolePress even during cooldown");
            messages.Inject(0, released);
            Fighter.Update();
            Require(!Fighter.EmoteCamera, "the unpaired frame ends the guest's orbit camera");
            Fighter.PossibleInteractables.Add(item);
            count = messages.Sent.Count;
            InputController.instance.taunt = true;
            Draw();
            Require(messages.Sent.Count == count,
                "a selected prop during cooldown cannot send a new RolePress");
        }, opening);
    }

    private static void CheckThirdPersonProp()
    {
        SeatPlayers(4, 4);
        EnterLobby(Time.time + 1);
        StartRound(Time.time + 1, PuppetDrill, ChefStyle.Listen);
        var item = AimAtProp(Runner);
        Runner.PossibleInteractables.Add(item);
        Runner.InFirstPersonVar.Value = false;
        Runner.EmoteIndexVar.Value = 1;
        Physics.LandingZones = item.Parts;
        Require(!PropPrompt(Runner), "the host's third-person preview respects the native overlap range");
        var point = Runner.CharacterController.bounds.center + Vector3.forward * .15f;
        item.transform.position = item.Body.position = point;
        item.Parts[0].bounds = new Bounds(point, Vector3.one * .1f);
        var bowl = new RatEnterable();
        bowl.LetRatEnterServerRpc(new(Runner));
        Require(Runner.EnteredObject == bowl && !PropPrompt(Runner), "hiding in a bowl never offers a disguise");
        bowl.LetRatLeaveServerRpc();
        Runner.EmoteIndexVar.Value = 1;
        Require(PropPrompt(Runner), "the host may wear a nearby pickup while emoting");
        Runner.PressTaunt();
        Require(item.HeldBy == Runner && Runner.HeldObject == item && item.Pickups == 1,
            "the native overlap candidate shown in third person becomes the worn item");
    }

    private static void CheckForcedUncover()
    {
        PickUpInteractable Equip()
        {
            SeatPlayers(2, 2);
            EnterLobby(Time.time + 1);
            StartRound(Time.time + 1, new[] { Job.Magician, Job.Puppeteer }, ChefStyle.Listen);
            var prop = AimAtProp(Fighter);
            Bus.Inject(Fighter.OwnerClientId, PropPacket(prop));
            Require(prop.HeldBy == Fighter && prop.NetworkObject.DontDestroyWithOwner,
                "the server protects the remote wearer's original pickup");
            return prop;
        }

        var item = Equip();
        Runner.CharacterController.transform.position = new Vector3(3);
        Runner.PressTaunt();
        Require(Fighter.CharacterController.transform.position.x == 3 && item.Drops == 1 && item.DroppedFrom == Vector3.zero &&
            !item.HeldBy && !Fighter.HeldObject && !item.NetworkObject.DontDestroyWithOwner && Last(Chef).PuppetShell == 0,
            "a swap uncovers and releases the prop at departure before moving its wearer");

        item = Equip();
        Fighter.IsSpawned = false;
        Net.Disconnect(Fighter.OwnerClientId);
        Tick(Time.time + .25f);
        Require(item.IsSpawned && !item.NetworkObject.DontDestroyWithOwner && item.HeldByVar.Value.Equals(default) &&
            item.OwnerClientId == NetworkManager.ServerClientId && Last(Chef).PuppetShell == 0,
            "disconnect after body removal returns the original object to the host without a stale holder");
    }

    private static void CheckBowlMirrors()
    {
        SeatPlayers(3, 3);
        EnterLobby(Time.time + 1);
        StartRound(Time.time + 1, new[] { Job.None, Job.Trickster, Job.Fighter }, ChefStyle.Listen);
        var bowl = new RatEnterable { NetworkObjectId = 4710, HoldOffset = new Vector3(0, .04f) };
        bowl.LetRatEnterServerRpc(new(Fighter));
        Fighter.AllVisuals.position = new Vector3(1, .11f, 2);
        Fighter.AllVisuals.gameObject.SetActive(false);
        var opening = Snapshot(Fighter);
        int sent = Bus.Sent.Count, copies = UiProbe.Decoys, alerts = Game.alerts.Count;
        // A camera orbiting the bowl says nothing about the body, so the formation follows the body.
        Fighter.FirstPersonCameraPosition.eulerAngles = new Vector3(0, 90);
        var request = AimedRequest(215);
        bowl.OwnerClientId = Scout.OwnerClientId;
        Bus.Inject(Fighter.OwnerClientId, request);
        bowl.OwnerClientId = Fighter.OwnerClientId;
        bowl.EnteredBy = null;
        Bus.Inject(Fighter.OwnerClientId, request);
        bowl.EnteredBy = Fighter;
        Require(Bus.Sent.Count == sent && Last(Fighter).Wait == 0 && UiProbe.Decoys == copies,
            "a foreign or one-sided bowl link cannot create mirrors or spend cooldown");
        Bus.Inject(Fighter.OwnerClientId, request);
        Bus.Inject(Fighter.OwnerClientId, request);
        var casts = Effects(sent, EffectKind.Bowl);
        Require(casts.Select(c => c.Id).OrderBy(id => id).SequenceEqual(new ulong[] { 1, 2, 3 }) &&
            casts.All(c => c.Cast.Actor == bowl.NetworkObjectId && c.Cast.Yaw == 90 &&
                c.Cast.X == 1 && c.Cast.Y == 0 && c.Cast.Z == 2 && c.Cast.Start == Net.ServerTime.Time) &&
            Effects(sent, EffectKind.Rat).Length == 0 && Last(Fighter).Wait == 30 && Game.alerts.Count == alerts,
            "a hidden Trickster broadcasts one bowl cast per peer with the real bowl ID, floor and body heading");
        var anchors = UiProbe.DecoyAnchors;
        Require(UiProbe.Decoys == copies + 5 && anchors.Length == 5 && anchors.All(a => Almost(a.position.y, .15f)),
            "five replicas use the real bowl's height and offset");
        var real = Fighter.AllVisuals.position + bowl.HoldOffset;
        // On a regular hexagon the radius equals one side, twice the native bowl diameter.
        const float radius = 2 * .21511815f;
        Vector3 Forward(float yaw) => Quaternion.Euler(0, yaw, 0) * Vector3.forward;
        float yaw = casts[0].Cast.Yaw;
        var center = real - Forward(yaw) * radius;
        for (int i = 0; i < anchors.Length; i++)
            Require(anchors[i].position == center + Forward(yaw + 60f * (i + 1)) * radius &&
                anchors[i].localScale.x == (i % 2 == 0 ? -1 : 1),
                $"bowl {i} alternates with its neighbours around the real bowl");
        Require(anchors.All(a => Vector3.Distance(a.position, real) >= .43f &&
            anchors.All(b => a == b || Vector3.Distance(a.position, b.position) >= .43f)),
            "every pair of bowls starts at least two bowl diameters apart");
        Fighter.IsGroundedOrClimbing = false;
        Fighter.AllVisuals.position += Vector3.up * .3f;
        bowl.transform.forward = Forward(yaw + 35);
        Require(UiProbe.DecoyActive(Time.time + .25) && anchors.All(a => Almost(a.position.y, .45f)),
            "all five bowls rise with the hidden body");
        for (int i = 0; i < anchors.Length; i++)
            Require(anchors[i].forward == Forward(yaw + 60f * (i + 1) + (i % 2 == 0 ? -35 : 35)),
                $"bowl {i} follows the turn of the real bowl in the expected direction");
        AsGuest(Fighter, messages =>
        {
            InputController.instance.taunt = true;
            Draw();
            Require(messages.Sent.Count == 0, "the guest cannot open a formation while the bowl is in the air");
            Fighter.IsGroundedOrClimbing = true;
            InputController.instance.taunt = true;
            Draw();
            Require(Is<PressMessage>(messages.Sent.Single().Bytes), "the guest asks the host from inside a bowl on the floor");
            messages.Inject(0, casts[0].Bytes);
            Require(UiProbe.DecoyActive(Time.time + .25) && UiProbe.DecoyAnchors.Length == anchors.Length &&
                anchors.Select((a, i) => a.position == UiProbe.DecoyAnchors[i].position &&
                    a.forward == UiProbe.DecoyAnchors[i].forward).All(ok => ok),
                "the guest resolves the bowl by its current occupant and sees the same five routes");
            Fighter.EnteredObject = new RatEnterable { EnteredBy = Fighter, OwnerClientId = Fighter.OwnerClientId, NetworkObjectId = 4711 };
            Require(!UiProbe.DecoyActive(Time.time + .5), "changing bowls stops the previous formation");
            int count = UiProbe.Decoys;
            messages.Inject(0, casts[0].Bytes);
            Require(UiProbe.Decoys == count, "a delayed cast cannot attach to a replacement bowl");
        }, opening);
    }
}
