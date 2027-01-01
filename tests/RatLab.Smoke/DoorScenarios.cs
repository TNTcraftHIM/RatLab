using UnityEngine;

internal static partial class Scenarios
{
    private static BigRotatingDoorInteractable RoomDoor(Vector3 center, float yaw)
    {
        // Restaurant frames stand on the floor. Local Y runs across the opening, local Z points up.
        var frame = new Transform();
        frame.SetPositionAndRotation(center, Quaternion.Euler(-90, yaw, 0));
        frame.right = frame.rotation * new Vector3(1);
        var hinge = center - frame.up * .6f;
        var door = new BigRotatingDoorInteractable(hinge.x, hinge.z);
        door.transform.parent = frame;
        return door;
    }

    private static void CheckDoorApproach(BigRotatingDoorInteractable door, ulong ghost)
    {
        var frame = door.transform.parent;
        float angle = 0;
        void Close(Vector3 offset, Vector3 step, bool protectedPassage, string scenario)
        {
            Chef.CharacterController.transform.position = frame.position + offset;
            Chef.SyncedVelocity.Value = step;
            door.Push(angle, Chef.OwnerClientId);
            door.Push(0, ghost);
            Require(door.IsOpenVar.Value == protectedPassage &&
                door.OpenAmountVar.Value == (protectedPassage ? angle : 0), scenario);
        }

        // Open away from the approaching chef so these checks only measure the approach.
        foreach (float side in new[] { -1f, 1f })
        {
            angle = door.NormalOpenAmount * side;
            door.transform.localRotation = Quaternion.Euler(0, 0, angle);
            var normal = frame.right * side;
            var start = normal * 1.2f;
            var inward = normal * -.06f;
            var across = frame.up * .06f;
            Close(start, inward, true, "an approaching chef can reach the threshold after the swing");
            Close(start, Vector3.zero, false, "stopping short of the door leaves it available");
            Close(start, normal * (-Chef.CharacterController.minMoveDistance * .5f), false, "residual motion cannot hold a door");
            Close(start, normal * .06f, false, "backing away leaves the door available");
            Close(start, across, false, "walking parallel to the wall does not occupy the opening");
            Close(start, inward + across * .25f, true, "a diagonal path through the doorway keeps it open");
            Close(start, inward + across, false, "an oblique path past the jamb misses the opening");
            var beside = start + frame.up * 1.2f;
            Close(beside, inward - across, true, "a chef approaching the center diagonally from beside the jamb keeps the door open");
            Close(beside, inward, false, "walking at the wall beside the frame leaves the door available");
            Close(normal * .2f + frame.up * 1.2f, Vector3.zero, false, "standing against the wall beside the jamb leaves the door available");
            Close(start + frame.up * 1.8f, inward - across * 1.5f, false, "a diagonal crossing beyond the chef's reach cannot reserve the door");
            Close(start + Vector3.up * 4, inward, false, "a chef above the doorway cannot reserve it");
            Close(normal * (Chef.MaxGrabDistance + .5f), inward, false, "a distant chef cannot reserve the door");
        }
        Chef.SyncedVelocity.Value = Vector3.zero;
    }

    private static void CheckDoorSwing(ulong ghost)
    {
        // Stock west door, T62 three-client trace. A ghost closing it pushed the chef 475 mm in one step.
        var center = new Vector3(-5.983f, 0, -4);
        var door = RoomDoor(center, 180);
        door.NormalOpenAmount = 90;
        var body = Chef.CharacterController;
        var extents = body.WorldExtents;
        body.WorldExtents = new Vector3(.4f, 1, .4f);
        void Close(float angle, Vector3 offset, Vector3 step, bool protectedPassage, string scenario)
        {
            body.transform.position = center + offset;
            Chef.SyncedVelocity.Value = step;
            door.transform.localRotation = Quaternion.Euler(0, 0, angle);
            door.transform.rotation = door.transform.parent.rotation * door.transform.localRotation;
            door.transform.right = door.transform.rotation * new Vector3(1);
            door.Push(angle, Chef.OwnerClientId);
            door.Push(0, ghost);
            Require(door.IsFullyOpen == protectedPassage, scenario);
        }

        var west = new Vector3(-.053f, 0, 0);
        Close(-90, new Vector3(-.67f, 0, .05f), west, true, "the west door cannot sweep a departing chef back after crossing");
        Close(-90, new Vector3(-1.2f, 0, .05f), Vector3.zero, true, "the chef's radius still touches the outer arc when stopped");
        Close(-90, new Vector3(-1.653f, 0, .05f), west, false, "the ghost can close as soon as the chef clears the arc");
        Close(90, new Vector3(-.67f, 0, .05f), west, false, "the same position is clear when the leaf opens east");
        Close(90, new Vector3(.67f, 0, .05f), Vector3.zero, true, "the east swing protects a stationary chef inside the arc");
        Close(-90, new Vector3(-1.2f, 0, .55f), Vector3.zero, false, "the far corner beside the latch is outside the arc");

        // T62, west door. The stock controller stopped 528 mm from the sill before the leaf opened.
        float skin = body.skinWidth;
        body.skinWidth = .08f;
        var hinge = door.transform.position;
        var panel = new Collider { bounds = new Bounds(hinge + new Vector3(-.6f), new Vector3(1.2f, 2.9f, .095826f)) };
        door.Parts = new[] { panel };
        Close(-90, new Vector3(.528f, 0, -.036f), Vector3.zero, true, "a chef stopped against the closed panel can start walking");
        Close(-90, new Vector3(.54f, 0, -.036f), Vector3.zero, false, "a gap beyond the closed panel allows the ghost to close");
        Close(-90, new Vector3(.8f, 0, -.036f), Vector3.zero, false, "stepping away frees the door immediately");

        // A projecting handle should count only where its solid collider actually reaches the capsule.
        var handle = new Collider { bounds = new Bounds(hinge + new Vector3(-.9f, 0, .08f), new Vector3(.12f, .1f, .08f)) };
        door.Parts = new[] { panel, handle };
        Close(-90, new Vector3(.59f, 0, .3f), Vector3.zero, true, "a solid handle can stop the chef before reaching the panel");
        Close(-90, new Vector3(.59f, 0, -.2f), Vector3.zero, false, "a handle off to one side cannot hold the whole door");
        handle.isTrigger = true;
        Close(-90, new Vector3(.59f, 0, .3f), Vector3.zero, false, "a trigger cannot stop the chef");
        body.skinWidth = skin;
        body.WorldExtents = extents;
        Chef.SyncedVelocity.Value = Vector3.zero;
    }

    private static void CheckDoorPassage()
    {
        SeatPlayers(4, 4);
        Game.StartRound();
        // Two dead players and one Shaman away from a living body all control ghosts.
        Runner.RatStateVar.Value = Fighter.RatStateVar.Value = RatController.RatState.Dead;
        foreach (var rat in new[] { Runner, Fighter, Other })
        {
            rat.ControllingClientIdVar.Value = 999;
            var ghost = new GhostController { ControllingClientIdVar = new(rat.OwnerClientId) };
            ghost.NetworkObject.SpawnWithOwnership(rat.OwnerClientId, true);
        }

        var door = RoomDoor(new Vector3(2, 0, -4), 90);
        var next = RoomDoor(new Vector3(4, 0, -4), 0);
        door.NormalOpenAmount = 90;
        door.SmallOpenAmount = 35;
        var frame = door.transform.parent;
        var body = Chef.CharacterController;
        body.WorldExtents = new Vector3(.25f, 1, .25f);
        body.transform.position = frame.position + frame.right * .8f;

        // The host receives the target angle before the local hinge animation catches up.
        door.Push(-door.NormalOpenAmount, Chef.OwnerClientId);
        door.Push(0, Fighter.OwnerClientId);
        if (_qol == null)
        {
            Require(!door.IsOpenVar.Value, "without QoL a ghost can still reverse the opening in the same frame");
            return;
        }
        Require(door.IsFullyOpen, "a guest ghost cannot immediately reverse a chef's opening before the hinge moves");
        CheckDoorSwing(Fighter.OwnerClientId);
        door.transform.localRotation = Quaternion.Euler(0, 0, -45);
        door.Push(0, Runner.OwnerClientId);
        Require(door.IsFullyOpen, "switching to the host ghost during the swing cannot close the room door");

        door.transform.localRotation = Quaternion.Euler(0, 0, -90);
        body.transform.position = frame.position + frame.right * .2f + frame.up * .3f;
        door.Push(0, Fighter.OwnerClientId);
        Require(door.IsFullyOpen, "an empty-handed guest chef entering a rotated doorway keeps the passage open");
        Scout.Grab(Chef);
        body.transform.position = frame.position - frame.right * .2f;
        door.Push(0, Runner.OwnerClientId);
        door.Push(0, Fighter.OwnerClientId);
        Require(door.IsFullyOpen && Chef.HeldRat == Scout && Scout.IsHeldByChef,
            "alternating ghost requests cannot shut the door on a chef carrying a rat");

        next.Push(next.NormalOpenAmount, Chef.OwnerClientId);
        next.transform.localRotation = Quaternion.Euler(0, 0, next.NormalOpenAmount);
        next.Push(0, Fighter.OwnerClientId);
        Require(!next.IsOpenVar.Value && door.IsFullyOpen, "ghosts can still close another open room door");
        body.transform.position = frame.position - frame.right * .5f;
        door.Push(0, Fighter.OwnerClientId);
        Require(!door.IsOpenVar.Value, "the same ghost can close the door as soon as the chef clears the threshold");
        Scout.pickup.DropRatServerRpc(new(Scout), new(Chef));

        body.transform.position = frame.position;
        door.Push(door.SmallOpenAmount, Fighter.OwnerClientId);
        Require(door.OpenAmountVar.Value == door.SmallOpenAmount, "a ghost can still open a gap");
        door.Push(0, Runner.OwnerClientId);
        Require(!door.IsOpenVar.Value, "closing a small gap stays available even at the threshold");
        foreach (var player in new PlayerController[] { Chef, Scout, Other })
        {
            door.Push(door.NormalOpenAmount, Chef.OwnerClientId);
            door.Push(0, player.OwnerClientId);
            Require(!door.IsOpenVar.Value, "the chef, a live rat and a projected Shaman retain native door actions");
        }

        door.Push(door.NormalOpenAmount, Chef.OwnerClientId);
        door.transform.localRotation = Quaternion.Euler(0, 0, door.NormalOpenAmount);
        CheckDoorApproach(next, Fighter.OwnerClientId);
        body.transform.position = frame.position + frame.up * 1.2f;
        door.Push(0, Runner.OwnerClientId);
        Require(!door.IsOpenVar.Value, "a chef beside the jamb does not block a ghost's close");
        body.transform.position = frame.position;
        door.Push(door.NormalOpenAmount, Chef.OwnerClientId);
        Net.IsHost = false;
        Require(door.CanBeInteractedBy(Game.Ghosts[0]), "guest-side native door interactions remain available");
        Net.IsHost = true;
        Game.GameModeVar.Value = GameMode.Coop;
        door.Push(0, Runner.OwnerClientId);
        Require(!door.IsOpenVar.Value, "the host leaves co-op room doors alone");
        Game.GameModeVar.Value = GameMode.Versus;
    }
}
