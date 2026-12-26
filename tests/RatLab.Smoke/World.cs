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
public enum GameGoal { HackComputer }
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
public class InputController : Component
{
    public static InputController instance = new();
    public bool f6;
    public bool GetKeyDown(UnityEngine.InputSystem.Key k) { bool x = f6; f6 = false; return x; }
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
    public TrapRatInteractable RatCage = new();
    public List<float> alerts = new();
    public void ShowAlertClientRpc(Vector3 where) => alerts.Add(where.x);
    public PlayerController GetControlledPlayerControllerForClient(ulong id) => RatControllers.Cast<PlayerController>().Concat(ChefControllers).FirstOrDefault(p => p.OwnerClientId == id);
    public PlayerController GetControlledPlayerController() => GetControlledPlayerControllerForClient(NetworkManager.LocalClientId);
    public bool GoalIsActive(GameGoal goal) => true;
    public List<ulong> chefs = new() { 4 };
    [MethodImpl(MethodImplOptions.NoInlining)] private List<ulong> GetChefStartClientIds() => new(chefs);
    public List<ulong> SelectChefs() => GetChefStartClientIds();
    [MethodImpl(MethodImplOptions.NoInlining)] private void InitializeWorld() { CurrentGameState.Value = GameState.InGame; }
    public void StartRound() => InitializeWorld();
}
public class PlayerController : Behaviour
{
    public CharacterController CharacterController = new();
    public V<ulong> ControllingClientIdVar = new();
}
public class ChefController : PlayerController
{
    public RatController HeldRat;
    public bool IsHoldingItem => HeldRat != null;
    public V<ChefMovementState> MovementStateVar = new();
    public V<bool> FlashlightOnVar = new();
}
public class RatController : PlayerController
{
    public enum RatState { Normal, Stunned, Dead }
    public V<RatState> RatStateVar = new();
    public V<NetworkBehaviourReference> HeldByVar = new();
    public V<float> SprintAmountVar = new(1f);
    public Vector3 Velocity;
    public bool IsHeldByChef => HeldByVar.Value.TryGet(out ChefController cook);
    public bool caged, IsSprinting = true;
    public Component HeldObject, EnteredObject;
    public bool IsInCage() => caged;
    public Component GetCurrentTeleport() => null;
    public bool IsStunnedOrDead() => RatStateVar.Value != RatState.Normal;
    public bool CanControlCharacter() => true;
    public float TimeSinceTaunt;
    public RatPickupInteractable pickup;
    public class Speed { public float SprintAcceleration = .42f; }
    public Speed Movement = new();
    public RatController(ulong id) { OwnerClientId = id; NetworkObjectId = id + 100; ControllingClientIdVar.Value = id; IsOwner = id == 0; pickup = new RatPickupInteractable { Rat = this }; }
    public T GetComponentInChildren<T>() where T : class => pickup as T;
    [MethodImpl(MethodImplOptions.NoInlining)] public void TauntServerRpc() { TimeSinceTaunt = 0f; }
    [MethodImpl(MethodImplOptions.NoInlining)] private void FixedUpdate() { }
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
public class CageSpawn : Component { public CageSpawn(float x) { transform.position = new Vector3(x); } }
public class Computer : Behaviour
{
    public List<int> Puzzles = new() { 1, 2, 3, 4 };
    public V<int> CurrentPuzzleIndexVar = new(2);
    public V<string> CurrentInputVar = new("");
    public V<bool> IsBeingHackedVar = new(true), IsCompletedVar = new();
    public int errors;
    public void WrongAnswerClientRpc() { errors++; }
    [MethodImpl(MethodImplOptions.NoInlining)] public void InputTextServerRpc(string s) { CurrentInputVar.Value += s; }
    [MethodImpl(MethodImplOptions.NoInlining)] public void Update() { }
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
