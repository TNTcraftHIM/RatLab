// Stand-ins for the narrow portion of Unity, BepInEx and Rat Game used by the hooks.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEngine;
using Unity.Netcode;

public sealed class V<T>
{
    public T Value;
    public V(T n = default) { Value = n; }
}
public class Behaviour : Component
{
    public bool IsSpawned = true, IsOwner = true;
    public NetworkManager NetworkManager => NetworkManager.Singleton;
    public ulong OwnerClientId, NetworkObjectId;
}
public enum GameState { MainMenu, InLobby, InitializingGame, InGame, GameEnd }
public enum GameMode { Versus, Coop, Party }
public enum GameResult { None, Over }
public enum Location { Kitchen, StorageRoom, MainRestaurant }
public enum ChefMovementState { Default, Crouching, Prone }
public class StartScreen { }
public class GameScreen { }
public class LobbySettingsScreen { }
public class CustomizationScreen { }
public class GameCanvas : Component
{
    public static GameCanvas instance = new();
    public bool ShowLoadingScreen;
    public object CurrentScreen = new StartScreen();
}
public class GameCamera : Component { public static GameCamera instance = new(); }
public class MinimapCamera : MonoBehaviour
{
    public static MinimapCamera instance = new();
    public int Updates;
    public void ScheduleMinimapUpdate() => Updates++;
}
public class InputController : Component
{
    public static InputController instance = new();
    public UnityEngine.InputSystem.PlayerInput PlayerInput = new();
    public bool f6, f7, g;
    public bool sprint, sprintHeld, taunt;
    public bool GetTauntTriggered() { bool pressed = taunt; taunt = false; return pressed; }
    public bool GetSprintStarted() { bool pressed = sprint; sprint = false; return pressed; }
    public bool GetSprint() => sprintHeld;
    public bool GetKeyDown(UnityEngine.InputSystem.Key k) => k switch
    {
        UnityEngine.InputSystem.Key.F6 => Take(ref f6),
        UnityEngine.InputSystem.Key.F7 => Take(ref f7),
        UnityEngine.InputSystem.Key.G => Take(ref g),
        _ => false
    };
    private static bool Take(ref bool key) { bool pressed = key; key = false; return pressed; }
    public Vector3 GetMove() => new(1);
}
public class SteamNetworkManager : Component
{
    public static SteamNetworkManager instance = new();
    public Steamworks.Data.Lobby? CurrentLobby = new Steamworks.Data.Lobby();
    public uint accepted;
    [MethodImpl(MethodImplOptions.NoInlining)] public void StartHost(uint maxMembers) => accepted = maxMembers;
}
public class GameManager : Behaviour
{
    public static GameManager instance = new();
    public V<GameState> CurrentGameState = new();
    public V<GameResult> CurrentGameResult = new();
    public V<GameMode> GameModeVar = new();
    public V<bool> InTestModeVar = new();
    public bool IsHost => NetworkManager.IsHost;
    public List<RatController> RatControllers = new();
    public List<ChefController> ChefControllers = new();
    public List<GhostController> Ghosts = new();
    public TrapRatInteractable RatCage = new();
    public List<float> alerts = new();
    public void ShowAlertClientRpc(Vector3 where) => alerts.Add(where.x);
    public PlayerController GetControlledPlayerControllerForClient(ulong id) =>
        RatControllers.Cast<PlayerController>().Concat(ChefControllers).Concat(Ghosts)
            .FirstOrDefault(p => p.ControllingClientIdVar.Value == id);
    public PlayerController GetControlledPlayerController() => GetControlledPlayerControllerForClient(NetworkManager.LocalClientId);
    public const ulong CHEF_RANDOM = 999;
    public V<ulong> ChefClientIdVar = new(CHEF_RANDOM);
    // Repeat the same random draw so a second round exposes missed rotation patches.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private List<ulong> GetChefStartClientIds() => new() { ChefClientIdVar.Value == CHEF_RANDOM ? 4UL : ChefClientIdVar.Value };
    public List<ulong> SelectChefs() => GetChefStartClientIds();
    [MethodImpl(MethodImplOptions.NoInlining)] private void InitializeWorld() { CurrentGameState.Value = GameState.InGame; }
    public void StartRound() => InitializeWorld();
}
public class PlayerController : Behaviour
{
    public CharacterController CharacterController = new();
    public V<ulong> ControllingClientIdVar = new();
    public bool IsControlled => NetworkManager.LocalClientId == ControllingClientIdVar.Value;
    public float TeleporterFadeProgress;
}
public class GhostController : PlayerController
{
    public bool CanControlCharacter() => IsOwner && IsSpawned && IsControlled;
}
public class ChefController : PlayerController
{
    public V<ChefMovementState> MovementStateVar = new();
    public RatController HeldRat;
    public bool Cheese;
    public bool IsHoldingItem => HeldRat != null || Cheese;
    public bool CanControlCharacter() => IsOwner && IsSpawned;
}
public class RatController : PlayerController
{
    public enum RatState { Normal, Stunned, Dead }
    public V<RatState> RatStateVar = new();
    public V<NetworkBehaviourReference> HeldByVar = new();
    public V<float> SprintAmountVar = new(1f);
    public V<Vector3> SyncedVelocity = new();
    public Vector3 Velocity;
    public bool IsHeldByChef => HeldByVar.Value.TryGet(out ChefController cook);
    public bool caged, IsSprinting = true, IsGroundedOrClimbing = true;
    private float timeSinceGrounded;
    public Component HeldObject, EnteredObject;
    public bool IsInCage() => caged;
    public Component GetCurrentTeleport() => null;
    public bool IsStunnedOrDead() => RatStateVar.Value != RatState.Normal;
    public bool CanControlCharacter() => true;
    public float TimeSinceTaunt;
    public RatPickupInteractable pickup;
    public class Speed
    {
        public float SprintAcceleration = .42f;
        public float Gravity = .25f;
        public float SprintDuration = 5f;
    }
    public Speed Movement = new();
    public RatController(ulong id) { OwnerClientId = id; NetworkObjectId = id + 100; ControllingClientIdVar.Value = id; IsOwner = id == 0; pickup = new RatPickupInteractable { Rat = this }; }
    public T GetComponentInChildren<T>() where T : class => pickup as T;
    [MethodImpl(MethodImplOptions.NoInlining)] public void TauntServerRpc() { TimeSinceTaunt = 0f; }
    public void Airborne(float seconds, float verticalSpeed)
    {
        timeSinceGrounded = seconds;
        IsGroundedOrClimbing = false;
        Velocity.y = verticalSpeed;
    }

    // A minimal unmodified sprint, regeneration and gravity step between the real Harmony patches.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void FixedUpdate()
    {
        if (!IsOwner || !IsControlled || IsHeldByChef)
            return;
        if (SprintAmountVar.Value <= 0)
            IsSprinting = false;
        float delta = Time.fixedDeltaTime / Movement.SprintDuration;
        SprintAmountVar.Value = IsSprinting ? Math.Max(0, SprintAmountVar.Value - delta)
            : Math.Min(1, SprintAmountVar.Value + delta);
        if (!IsGroundedOrClimbing)
            Velocity.y -= Movement.Gravity * Time.fixedDeltaTime;
    }
    public void PhysicsTick() => FixedUpdate();
    public void Grab(ChefController chef) => pickup.PickUpRatServerRpc(new(this), new(chef));
}
public class RatPickupInteractable : Behaviour
{
    public RatController Rat;
    public V<bool> CanDropVar = new(true);
    public int drops, boxes, grabs;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void PickUpRatServerRpc(NetworkBehaviourReference rat, NetworkBehaviourReference chef)
    {
        grabs++;
        if (rat.TryGet(out RatController r) && chef.TryGet(out ChefController c))
        { r.HeldByVar.Value = chef; c.HeldRat = r; }
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void DropRatServerRpc(NetworkBehaviourReference rat, NetworkBehaviourReference chef)
    {
        drops++;
        if (rat.TryGet(out RatController r) && chef.TryGet(out ChefController c))
        { r.HeldByVar.Value = default; c.HeldRat = null; }
    }
    [MethodImpl(MethodImplOptions.NoInlining)] public void DropRatAndTeleportServerRpc(NetworkBehaviourReference rat, NetworkBehaviourReference chef, Vector3 pos = default, Quaternion rot = default) { boxes++; }
}
public class TrapRatInteractable : Behaviour
{
    public CageDoorInteractable CageDoorInteractable = new();
    public V<Location> LocationVar = new();
    public TrapRatInteractable GetRatReport() => this;
    public int CaughtCount => GameManager.instance.RatControllers.Count(x => x.caged);
}
public class CageDoorInteractable : Behaviour
{
    public V<bool> IsTimingVar = new(true), IsOpenVar = new();
    public V<float> FillAmountVar = new(.3f);
    public float InteractionTime { [MethodImpl(MethodImplOptions.NoInlining)] get => IsOpenVar.Value ? .5f : 5f; }
    private float openTimer;
    public int opens;
    public void PlayCageOpenSoundClientRpc() { opens++; }
    [MethodImpl(MethodImplOptions.NoInlining)] public void Update() { if (IsOpenVar.Value && (openTimer -= Time.deltaTime) <= 0) IsOpenVar.Value = false; }
}
public class SudokuObject : Behaviour { public V<bool> IsCompletedVar = new(true); [MethodImpl(MethodImplOptions.NoInlining)] public void CompleteSudokuClientRpc() { } }
