using RatLab.Advanced;
using Unity.Netcode.Components;
using UnityEngine;

internal static partial class Scenarios
{
    private static void CheckPuppetView()
    {
        SeatPlayers(4, 4);
        EnterLobby(926);
        var actor = Runner;
        var shell = Fighter;
        actor.NetworkObjectId = 0;
        actor.InFirstPersonVar.Value = true;
        shell.CharacterController.transform.position = new Vector3(.2f);
        Scout.CharacterController.transform.position = Other.CharacterController.transform.position = new Vector3(8);
        StartRound(926.25f, new[] { Job.Puppeteer, Job.Scout, Job.None, Job.None }, ChefStyle.Listen);
        Physics.Path = new[] { new Collider { Parent = actor }, new Collider() };
        actor.TauntServerRpc();
        Require(Last(shell).PuppetShell == 0 && actor.HungerAmountVar.Value == 1,
            "ignoring a player hit does not hide the wall behind it or cost hunger");
        Tick(926.375f);
        Physics.Path = new[] { new Collider { Parent = actor }, new Collider { Parent = shell } };
        actor.TauntServerRpc();
        Physics.Path = System.Array.Empty<Collider>();
        var paired = Snapshot(shell);
        var frame = Decode<Frame>(paired);
        Require(frame.PuppetActor == 0 && frame.PuppetShell == shell.NetworkObjectId,
            "a zero network ID still identifies a puppeteer when the outer body has a different ID");

        var camera = GameCamera.instance;
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var angles = new NetworkTransform { Target = new Vector3(30, 90, 90) };
        actor.FirstPersonCameraPosition.Sync = angles;
        actor.FirstPersonCameraPosition.rotation = Quaternion.Euler(0, 45, 0);
        camera.OrbitRotation = Quaternion.Euler(10, 210, 0);
        void CheckOriginalView(RatController owner)
        {
            camera.LateUpdate();
            screen.UpdateEmoteMenu(owner);
            Require(owner.CanControlCharacter() && owner.InFirstPerson() == owner.InFirstPersonVar.Value &&
                camera.Target == owner && camera.Look.x == 2 && camera.Look.y == -3 && screen.EmoteTarget == owner,
                "the owner has normal controls, view input, camera target and emote menu");
            Require(SameAim(camera.Cam.transform.rotation, owner.InFirstPersonVar.Value
                ? owner.FirstPersonCameraPosition.rotation : camera.OrbitRotation),
                "local play and returning control both retain the native view rotation");
        }

        CheckOriginalView(actor);
        // 本人切第三人称时仍使用原版环绕输入和方向。墙只缩短镜距，不能改写角色或队友的视角。
        var pilotAim = actor.FirstPersonCameraPosition.rotation;
        var savedShellAim = shell.FirstPersonCameraPosition.rotation;
        actor.InFirstPersonVar.Value = false;
        Physics.CameraWallX = .4f;
        camera.Cam.transform.position = new Vector3(1);
        camera.Smoothing = new Vector3(2);
        CheckOriginalView(actor);
        Require(camera.Cam.transform.position.x is > .3f and < .4f && camera.Smoothing.sqrMagnitude == 0 &&
            !actor.InFirstPersonVar.Value && SameAim(actor.FirstPersonCameraPosition.rotation, pilotAim) &&
            SameAim(shell.FirstPersonCameraPosition.rotation, savedShellAim),
            "the puppeteer's own orbit stops at a wall without rotating either rat");
        actor.EnteredObject = new RatEnterable();
        camera.Cam.transform.position = new Vector3(1);
        CheckOriginalView(actor);
        Require(camera.Cam.transform.position.x == 1, "entering a real bowl leaves its native camera alone");
        actor.EnteredObject = null;
        actor.InFirstPersonVar.Value = true;
        CheckOriginalView(actor);
        Require(camera.Cam.transform.position.x == 1, "the pilot's own first-person camera remains native");
        Physics.CameraWallX = float.PositiveInfinity;
        Tick(926.625f);
        actor.TauntServerRpc();
        var released = Snapshot(shell);
        Require(Decode<Frame>(released).PuppetActor == 0 && Decode<Frame>(released).PuppetShell == 0,
            "a release clears the two body IDs together");
        actor.InFirstPersonVar.Value = false;
        Physics.CameraWallX = .4f;
        CheckOriginalView(actor);
        Require(camera.Cam.transform.position.x == 1, "the pilot's orbit is no longer guarded after release");
        Physics.CameraWallX = float.PositiveInfinity;
        actor.InFirstPersonVar.Value = true;
        AsGuest(shell, messages =>
        {
            actor.FirstPersonCameraPosition.position = new Vector3(.08f);
            camera.Cam.transform.position = new Vector3(1);
            camera.Smoothing = new Vector3(1);
            camera.LateUpdate();
            screen.UpdateEmoteMenu(shell);
            Require(!shell.CanControlCharacter() && !screen.EmoteTarget && shell.InFirstPerson() && actor.InFirstPerson() &&
                camera.Target == actor && camera.Look.x == 0 && camera.Look.y == 0,
                "the passenger follows the actor without steering, acting or opening the emote wheel");
            Require(Almost(camera.Cam.transform.position.x, .08f) && camera.Smoothing.sqrMagnitude == 0,
                "the camera enters the actor's eyes without interpolating from the passenger");
            CheckReplicatedAim(camera, actor, angles);
            CheckPuppetCamera(camera, actor);
            Require(Game.GetControlledPlayerController() == shell && shell.IsOwner && shell.IsControlled &&
                shell.RatStateVar.Value == RatController.RatState.Normal &&
                shell.ControllingClientIdVar.Value == shell.OwnerClientId && !shell.InFirstPersonVar.Value,
                "camera redirection preserves the original player, ownership and saved camera mode");
            shell.PossibleInteractables.Add(Game.RatCage.CageDoorInteractable);
            shell.Interact();
            shell.TapJump();
            shell.ReleaseJump();
            shell.PhysicsTick();
            Require(shell.NativeJumps == 0 && shell.ProcessedTargets == 0 && !shell.IsSprinting,
                "the passenger cannot interact, sprint or replay queued jump input");
            camera.InFreeModeOrEndOfGame = true;
            camera.Cam.transform.rotation = camera.OrbitRotation;
            camera.LateUpdate();
            Require(!shell.InFirstPerson() && SameAim(camera.Cam.transform.rotation, camera.OrbitRotation),
                "free camera keeps its native first-person decision and orientation");
            camera.InFreeModeOrEndOfGame = false;
            GameCanvas.instance.SetScreen<CustomizationScreen>();
            camera.LateUpdate();
            Require(!shell.InFirstPerson() && SameAim(camera.Cam.transform.rotation, camera.OrbitRotation),
                "customization ignores the borrowed camera mode and aim");
            GameCanvas.instance.CurrentScreen = screen;
            messages.Inject(0, released);
            Draw();
            Physics.CameraWallX = .4f;
            camera.Cam.transform.position = new Vector3(1);
            CheckOriginalView(shell);
            Require(camera.Cam.transform.position.x < .4f, "the first frame back on the passenger still checks the wall");
            camera.Cam.transform.position = new Vector3(1);
            camera.LateUpdate();
            Require(camera.Cam.transform.position.x == 1, "subsequent native camera frames are left alone");
            Physics.CameraWallX = float.PositiveInfinity;
            shell.Interact();
            shell.TapJump();
            shell.PhysicsTick();
            Require(shell.ProcessedTargets == 1 && shell.NativeJumps == 1 &&
                Almost(shell.CharacterController.AppliedStep.y, shell.Movement.JumpStrength),
                "release restores interactions and a full native jump without replaying queued input");
            shell.InFirstPersonVar.Value = true;
            shell.FirstPersonCameraPosition.rotation = Quaternion.Euler(0, 200, 0);
            shell.FirstPersonCameraPosition.Sync = angles;
            messages.Inject(0, paired);
            Draw();
            camera.LateUpdate();
            Require(!shell.CanControlCharacter() && SameAim(camera.Cam.transform.rotation, Quaternion.Euler(0, 120, 0)),
                "a new pair borrows the current target again before expiry returns the native view");
            Tick(928.375f);
            Draw();
            CheckOriginalView(shell);
        }, paired);
    }

    private static bool SameAim(Quaternion left, Quaternion right)
    {
        var forward = new Vector3(0, 0, 1);
        var side = new Vector3(1);
        return (left * forward - right * forward).sqrMagnitude < .000001f &&
            (left * side - right * side).sqrMagnitude < .000001f;
    }

    private static void CheckReplicatedAim(GameCamera camera, RatController actor, NetworkTransform sync)
    {
        var eyes = actor.FirstPersonCameraPosition;
        var original = Quaternion.Euler(0, 45, 0);
        var view = camera.Cam.transform;
        var forward = view.rotation * new Vector3(0, 0, 1);
        var right = view.rotation * new Vector3(1);
        Require(Almost(forward.x, .8660254f) && Almost(forward.y, -.5f) && Almost(forward.z, 0) &&
            Almost(right.x, .5f) && Almost(right.y, .8660254f) && Almost(right.z, 0),
            "the remote first-person view uses all three received axes instead of the lagged eye pose");
        Require(SameAim(eyes.rotation, original) && sync.Target.x == 30 && sync.Target.y == 90 && sync.Target.z == 90,
            "following the replicated target does not change the actor's native transform or network state");
        void Native(string reason)
        {
            camera.LateUpdate();
            Require(SameAim(view.rotation, original), $"the native eye pose remains in use for {reason}");
        }
        eyes.Sync = null;
        Native("an absent transform");
        eyes.Sync = sync;
        sync.IsSpawned = false;
        Native("a despawned transform");
        sync.IsSpawned = true;
        sync.CanCommitToTransform = true;
        Native("local write authority");
        sync.CanCommitToTransform = false;
        sync.Interpolate = false;
        Native("disabled interpolation");
        sync.Interpolate = true;
        sync.InLocalSpace = true;
        Native("local-space rotation");
        sync.InLocalSpace = false;
        sync.UseQuaternionSynchronization = true;
        Native("quaternion synchronization");
        sync.UseQuaternionSynchronization = false;
        sync.SyncRotAngleX = false;
        Native("unsynchronized pitch");
        sync.SyncRotAngleX = true;
        sync.SyncRotAngleY = false;
        Native("unsynchronized yaw");
        sync.SyncRotAngleY = true;
        sync.SyncRotAngleZ = false;
        Native("unsynchronized roll");
        sync.SyncRotAngleZ = true;
        sync.Target = new Vector3(float.NaN, 90);
        Native("a nonnumeric target");
        sync.Target = new Vector3(0, float.PositiveInfinity);
        Native("an infinite target");
        sync.Target = new Vector3(0, 120);
        actor.IsOwner = true;
        Native("a locally owned actor");
        actor.IsOwner = false;
        camera.LateUpdate();
        Require(SameAim(view.rotation, Quaternion.Euler(0, 120, 0)) && SameAim(eyes.rotation, original),
            "the first valid remote sample is visible immediately without replacing the actor's pose");
    }

    private static void CheckPuppetCamera(GameCamera camera, RatController actor)
    {
        var lens = camera.Cam;
        actor.FirstPersonCameraPosition.position = new Vector3(.3f);
        lens.transform.position = new Vector3(.8f);
        camera.LateUpdate();
        Require(Almost(lens.transform.position.x, actor.CharacterController.bounds.extents.x),
            "a delayed first-person eye cannot pull the camera beyond the actor's reach");
        actor.InFirstPersonVar.Value = false;
        Physics.CameraWallX = .4f;
        lens.fieldOfView = 50;
        lens.transform.position = new Vector3(1);
        camera.Smoothing = new Vector3(2);
        camera.LateUpdate();
        float normal = lens.transform.position.x;
        Require(normal > .36f && normal < .386f && camera.Smoothing.sqrMagnitude == 0 &&
            SameAim(lens.transform.rotation, camera.OrbitRotation),
            "third-person keeps native orbit rotation while clearing the wall and cancelling smoothing");
        lens.fieldOfView = 85;
        lens.aspect = 2.4f;
        lens.transform.position = new Vector3(1);
        camera.LateUpdate();
        Require(lens.transform.position.x > .3f && lens.transform.position.x < normal - .005f,
            "a wider view reserves more clearance for the near-plane corners");
        Physics.CameraWallX = .001f;
        camera.LateUpdate();
        Require(lens.cullingMask == 0 && (lens.transform.position - actor.CharacterController.transform.position).sqrMagnitude == 0,
            "an overlapping wall suppresses scene rendering and brings the camera back to the actor");
        Physics.CameraWallX = float.PositiveInfinity;
        lens.fieldOfView = 75;
        lens.aspect = 16f / 9;
        actor.FirstPersonCameraPosition.position = new Vector3(.08f);
        actor.InFirstPersonVar.Value = true;
        camera.LateUpdate();
        Require(lens.cullingMask != 0, "the native camera restores rendering on the first clear frame");
    }
}
