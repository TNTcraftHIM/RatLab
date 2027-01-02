// Stand-ins for the narrow portion of Unity, BepInEx and Rat Game used by the hooks.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEngine;
using Unity.Netcode;

#if RATLAB_PRACTICE
namespace RatLab.Practice
{
    public static class PuppetPracticeView
    {
        public static bool Preview(RatController rat) => false;
    }
}
#endif

public sealed class V<T>
{
    public event Action<T, T> OnValueChanged;
    public int Subscribers => OnValueChanged?.GetInvocationList().Length ?? 0;
    private T _value;
    public T Value
    {
        get => _value;
        set
        {
            T previous = _value;
            _value = value;
            OnValueChanged?.Invoke(previous, value);
        }
    }
    public V(T n = default) { _value = n; }
}
public class Behaviour : NetworkBehaviour { }
public enum GameState { MainMenu, InLobby, InitializingGame, InGame, GameEnd, ScoreScreen }
public enum GameMode { Versus, Coop, Party }
public enum GameResult { None, Over, RatsDead, ChefsDead, RatsCaught, RatsCompletedGoals }
public enum Location { None, Kitchen, StorageRoom, MainRestaurant, Hearth, Bar, BackOffice, Multiple, RestRoom, Entrance }
public enum ChefMovementState { Default, Crouching, Prone }
public enum InteractionKey { Use, LeftMouseButton, RightMouseButton, Use2 }
public enum InteractionType { Instant, Status_Automatic, Status_RequireInteraction, Status_Tap }
public class StartScreen { }
public class GameMessageElement
{
    public class Label : UnityEngine.Object { public bool richText = true; public string text; }
    public Label MessageText = new();
    public float Timer;
    public bool PlaySoundOnDestroy = true;
}
public class InteractElement : Component
{
    public readonly GameObject gameObject = new();
    public bool Enable;
    public string ControlName, ControlDescriptionOverrideTerm;
    public GameMessageElement.Label ControlText = new(), InteractText = new();
}
public partial class GameScreen : Component
{
    public sealed class Bar : Component { public float fillAmount; }
    public readonly Bar StatusBar = new() { transform = { parent = new Transform { localScale = Vector3.zero } } };
    public readonly GameMessageElement.Label StatusBarText = new();
    public List<InteractElement> InteractElements = new();
    public readonly List<Vector3> PoisonAlerts = new();
    public void ShowAlertMessage(Vector3 worldPos) => PoisonAlerts.Add(worldPos);
    [MethodImpl(MethodImplOptions.NoInlining)]
    private string GetTextForInteractionKey(InteractionKey key, InteractionType interactionType) =>
        (interactionType == InteractionType.Status_RequireInteraction ? "Hold " : "") +
        InputController.instance.GetActionDisplayString(key);
    public string UseKey(InteractionType type) => GetTextForInteractionKey(InteractionKey.Use, type);
    public GameMessageElement GameMessageElementPrefab = new();
    public Transform GameMessageParent = new();
    public PlayerController EmoteTarget;
    public RatReport LatestRatReport;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void UpdateRatStats() => LatestRatReport = GameManager.instance.RatCage.GetRatReport();
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void UpdateEmoteMenu(PlayerController localPlayer) => EmoteTarget = localPlayer;
}
public class PauseScreen { }
public class LobbySettingsScreen { }
public class CustomizationScreen { }
public class TransitionScreen { public bool InTransition; }
public class ModalScreen
{
    public string Label { get; private set; }
    public void SetLabel(string text) => Label = text;
}
public class GameCanvas : Component
{
    public static GameCanvas instance = new();
    public bool ShowLoadingScreen;
    public object CurrentScreen = new StartScreen();
    public TransitionScreen TransitionScreen = new();
    public readonly ModalScreen ModalScreen = new();
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void ShowDisconnectedModal() => ModalScreen.SetLabel("label_client_disconnected");
    public void SetScreen<T>() where T : new() => CurrentScreen = new T();
    public T GetScreen<T>() where T : new() => CurrentScreen is T screen ? screen : new T();
}
public partial class GameCamera : Component
{
    public static GameCamera instance = new();
    public bool InFreeModeOrEndOfGame;
    public PlayerController Target;
    public Vector2 Look;
    public Camera Cam = new();
    public Quaternion OrbitRotation;
    public bool SimulateFov;
    public float FollowDistance = 10, FirstPersonRatFov = 75, FirstPersonSprintingRatFov = 85, RatFov = 50;
    private Vector3 camVelo;
    public Vector3 Smoothing { get => camVelo; set => camVelo = value; }
    private float camYaw;
    public float Yaw { get => camYaw; set => camYaw = value; }
    public int Thunders;
    public int Hardsets;
    public void HardsetPosition() => Hardsets++;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void DoThunder() => Thunders++;

    // Exercise both original call sites replaced by the camera transpiler.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void LateUpdate()
    {
        Target = GameManager.instance.GetControlledPlayerController();
        Look = InputController.instance.GetLook();
        if (Target is RatController rat && !InFreeModeOrEndOfGame && GameCanvas.instance.CurrentScreen is not CustomizationScreen)
        {
            bool first = rat.InFirstPersonVar.Value;
            Cam.transform.rotation = first ? rat.FirstPersonCameraPosition.rotation : OrbitRotation;
            // The stock first-person view eases from last frame's value. Third person assigns it outright.
            float eased = Cam.fieldOfView + ((rat.IsSprinting ? FirstPersonSprintingRatFov : FirstPersonRatFov) - Cam.fieldOfView) *
                System.Math.Min(1f, Time.deltaTime * 15f);
            if (SimulateFov)
                Cam.fieldOfView = first ? eased : RatFov;
        }
        Cam.cullingMask = -1;
    }
}
public class MinimapCamera : MonoBehaviour
{
    public static MinimapCamera instance = new();
    public int Updates;
    public void ScheduleMinimapUpdate() => Updates++;
}
public class InputController : Component
{
    public static InputController instance = new();
    public string Binding = "E";
    public string GetActionDisplayString(InteractionKey key) => Binding;
    public UnityEngine.InputSystem.PlayerInput PlayerInput = new();
    public bool g, f8;
    public bool sprint, sprintHeld, taunt, use, prone;
    public bool useEnd, use2Start, use2End, jumpStarted;
    public bool GetInteractionStartTriggered(InteractionKey key) => key == InteractionKey.Use2 ? use2Start : key == InteractionKey.Use && use;
    public bool GetInteractionEndTriggered(InteractionKey key) => key == InteractionKey.Use2 ? use2End : key == InteractionKey.Use && useEnd;
    public bool GetJumpStarted() => jumpStarted;
    public bool GetTauntTriggered() { bool pressed = taunt; taunt = false; return pressed; }
    public bool GetSprintStarted() { bool pressed = sprint; sprint = false; return pressed; }
    public bool GetSprint() => sprintHeld;
    public bool GetProneTriggered() { bool pressed = prone; prone = false; return pressed; }
    public bool GetKeyDown(UnityEngine.InputSystem.Key key)
    {
        if (key == UnityEngine.InputSystem.Key.F8)
        {
            bool pressed = f8;
            f8 = false;
            return pressed;
        }
        if (key != UnityEngine.InputSystem.Key.G || !g)
            return false;
        g = false;
        return true;
    }
    public Vector3 Move = new(1);
    public Vector3 GetMove() => Move;
    public Vector2 Look = new() { x = 2, y = -3 };
    public Vector2 GetLook() => Look;
}
public class SteamNetworkManager : Component
{
    public static SteamNetworkManager instance = new();
    public Steamworks.Data.Lobby? CurrentLobby = new Steamworks.Data.Lobby();
    public uint accepted;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void StartHost(uint maxMembers)
    {
        accepted = maxMembers;
        Steamworks.Data.Lobby.SeatLimit = (int)maxMembers;
    }
}
public partial class GameManager : Behaviour
{
    public static GameManager instance = new();
    public V<GameState> CurrentGameState = new();
    public V<GameResult> CurrentGameResult = new();
    public V<GameMode> GameModeVar = new();
    public V<float> HungerTimeVar = new(140);
    public V<bool> InTestModeVar = new();
    public bool IsHost => NetworkManager.IsHost;
    public List<RatController> RatControllers = new();
    public List<ChefController> ChefControllers = new();
    public List<GhostController> Ghosts = new();
    // PlayerController.Awake appends to the roster. Despawn precedes OnDestroy by up to a frame.
    // The fixture's monotonically assigned instance IDs preserve creation order during that overlap.
    public bool DeferGhostDestroy;
    private IEnumerable<PlayerController> Players
    {
        get
        {
            var players = RatControllers.Cast<PlayerController>().Concat(ChefControllers).Concat(Ghosts);
            return DeferGhostDestroy ? players.OrderBy(p => p.GetInstanceID()) : players;
        }
    }
    public List<PlayerController> AllPlayerControllers => Players.ToList();
    public void FinishGhostDestroy()
    {
        Ghosts.RemoveAll(g => !g.IsSpawned);
        DeferGhostDestroy = false;
    }
    public TrapRatInteractable RatCage = new();
    public List<float> alerts = new();
    public readonly List<(string Id, Vector3 Point)> NamedAlerts = new();
    public readonly List<string> VisibleAlerts = new();
    public void ThunderClientRpc() => UiProbe.Thunder++;
    [MethodImpl(MethodImplOptions.NoInlining)] public void ShowAlertClientRpc(Vector3 worldPos) => alerts.Add(worldPos.x);
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void ShowAlertWithIdClientRpc(Vector3 worldPos, Unity.Collections.FixedString64Bytes id)
    {
        alerts.Add(worldPos.x);
        NamedAlerts.Add((id.ToString(), worldPos));
        // ContractCheck checks this native branch against the installed game.
        if (GetControlledPlayerController() is not RatController)
            VisibleAlerts.Add(id.ToString());
    }
    public Action<ulong> BodyLookup;
    public PlayerController GetControlledPlayerControllerForClient(ulong id)
    {
        BodyLookup?.Invoke(id);
        return Players.FirstOrDefault(p => p.ControllingClientIdVar.Value == id);
    }
    public PlayerController GetControlledPlayerController() => NetworkManager && NetworkManager.IsConnectedClient
        ? Players.FirstOrDefault(p => p.IsControlled) : null;
    // Stock server order: release the old controller, spawn a ghost, or spawn a revived rat before retiring the ghost.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void CreateGhostRatServerRpc(ulong ownerClientId, ulong controllingClientId, Vector3 spawnPos)
    {
        UiProbe.Projections++;
        if (!IsServer || !UiProbe.AllowSceneEffect)
            return;
        if (GetControlledPlayerControllerForClient(controllingClientId) is RatController rat)
            rat.ControllingClientIdVar.Value = 999;
        var ghost = new GhostController { ControllingClientIdVar = new(controllingClientId) };
        ghost.transform.position = spawnPos;
        ghost.NetworkObject.SpawnWithOwnership(ownerClientId, true);
    }
    // A host's send can reenter the same patched RPC. A failed send can also leave the ghost intact.
    public Action<NetworkBehaviourReference> ReviveDelivery;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void ReviveGhostRatServerRpc(NetworkBehaviourReference reference)
    {
        if (!IsServer || !reference.TryGet(out GhostController ghost))
            return;
        if (ReviveDelivery is { } deliver)
        {
            ReviveDelivery = null;
            deliver(reference);
            return;
        }
        var next = UnityEngine.Object.Instantiate(PrefabManager.instance.RatObject);
        next.transform.position = ghost.CharacterController.transform.position;
        ulong owner = ghost.ControllingClientIdVar.Value;
        next.GetComponent<PlayerController>().ControllingClientIdVar.Value = owner;
        next.SpawnWithOwnership(owner, true);
        ghost.NetworkObject.Despawn();
    }
    public const ulong CHEF_RANDOM = 999;
    public V<ulong> ChefClientIdVar = new(CHEF_RANDOM);
    // A deterministic native draw lets tests distinguish a random pick from a manual one.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private List<ulong> GetChefStartClientIds() => new() { ChefClientIdVar.Value == CHEF_RANDOM ? 4UL : ChefClientIdVar.Value };
    public List<ulong> SelectChefs() => GetChefStartClientIds();
    [MethodImpl(MethodImplOptions.NoInlining)] public void StartLoadLevelClientRpc() { }
    [MethodImpl(MethodImplOptions.NoInlining)] private void InitializeWorld() { CurrentGameState.Value = GameState.InGame; }
    public void StartRound() => InitializeWorld();
}
public class PlayerController : Behaviour
{
    public readonly NetworkObject NetworkObject;
    public PlayerController() => NetworkObject = new() { Child = this };
    public V<Unity.Collections.FixedString64Bytes> UserNameVar = new(new("Player"));
    public V<float> DrunkAmountVar = new();
    public float TimeSinceLastDrink;
    public FakePlayer MyFakePlayer = new();
    public List<Interactable> PossibleInteractables = new();
    public List<Interactable> LastInteractedInteractables = new();
    public Interactable CurrentInteractable;
    public Interactable GetCurrentInteractable() => CurrentInteractable;
    [MethodImpl(MethodImplOptions.NoInlining)]
    protected bool InteractWithHoldingObject() => !PossibleInteractables.Any(item => item.UseableWhileHoldingItem);
    public bool UsesHeldObject() => InteractWithHoldingObject();
    public int ProcessedTargets;
    [MethodImpl(MethodImplOptions.NoInlining)]
    protected void PerformInteractions()
    {
        if (CanControlCharacter())
            ProcessedTargets += PossibleInteractables.Count;
    }
    public void Interact() => PerformInteractions();
    public V<NetworkBehaviourReference> HeldObjectVar = new();
    public PickUpInteractable HeldObject
    {
        get => HeldObjectVar.Value.TryGet(out PickUpInteractable item) ? item : null;
        set => HeldObjectVar.Value = value ? new(value) : default;
    }
    public bool ControllerEnabled => CharacterController.enabled;
    public void AlignDuringTeleport()
    {
        CharacterController.enabled = false;
        if (HeldObject)
            HeldObject.HardSetPosition();
        CharacterController.enabled = true;
    }
    public CharacterController CharacterController = new() { transform = { localScale = Vector3.one * 2 } };
    public V<ulong> ControllingClientIdVar = new();
    public bool IsControlled => NetworkManager.LocalClientId == ControllingClientIdVar.Value;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public virtual bool CanControlCharacter() => !GameCamera.instance.InFreeModeOrEndOfGame &&
        GameCanvas.instance.CurrentScreen is GameScreen && IsOwner && IsControlled;
    public float TeleporterFadeProgress;
}
public class GhostController : PlayerController { }
public sealed class WaxineInteractable : Interactable
{
    public readonly V<bool> IsOnVar = new(true);
}
public sealed class Pentagram : Interactable
{
    public readonly V<int> UsesLeftVar = new(3);
    public readonly WaxineInteractable[] Lights = Enumerable.Range(0, 5).Select(_ => new WaxineInteractable()).ToArray();
    private bool IsOn() => Lights.All(candle => candle.IsOnVar.Value);
    [MethodImpl(MethodImplOptions.NoInlining)]
    public override bool CanBeInteractedBy(PlayerController po) => IsOn() && UsesLeftVar.Value > 0 &&
        (po is GhostController || base.CanBeInteractedBy(po));
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void MarkAsUsedServerRpc()
    {
        if (IsServer)
            UsesLeftVar.Value--;
    }
    // The stock interaction sends these separately, with the anonymous decrement first.
    public override void CompleteInstantInteraction(PlayerController po)
    {
        MarkAsUsedServerRpc();
        GameManager.instance.ReviveGhostRatServerRpc(new(po));
        base.CompleteInstantInteraction(po);
    }
}
public sealed class RatAnimation
{
    public RatController Rat;
    public bool Prone;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void LateUpdate() => Prone = Rat.IsStunnedOrDead();
}
public class ChefBot : Behaviour
{
    // Constants from the game's ChefBot. ContractCheck verifies their values against the installed assembly.
    public const float BotFov = 75f, BotAspect = 1.7778f;
    public float InteractDistance = 1.9f;
    public LayerMask VisibilityMask = new() { value = 1 };
}
public partial class ChefController : PlayerController
{
    public ChefBot Bot = new();
    public V<bool> IsBotVar = new();
    public bool IsBotControlled() => IsOwner && IsBotVar.Value;
    public Transform HeadTransform = new(), DefaultBodyPosition = new(), BodyTargetTransform = new(), Visuals = new();
    public Transform LeftArmTransform = new(), RightArmTransform = new();
    public Rigidbody LeftArmRigidbody = new(), RightArmRigidbody = new();
    private Vector3 leftArmTarget = default, rightArmTarget = default;
    public (Vector3 Left, Vector3 Right) ArmTargets => (leftArmTarget, rightArmTarget);
    public V<Vector3> SyncedVelocity = new();
    public float MaxGrabDistance = 2f;
    public float Acceleration = 1, CrouchAcceleration = .5f, Drag = 1;
    public float WalkDuringStep, CrouchDuringStep;
    public Vector3 Velocity;
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void FixedUpdate()
    {
        if (!IsOwner)
            return;
        WalkDuringStep = Acceleration;
        CrouchDuringStep = CrouchAcceleration;
        Velocity.x *= Drag;
        Velocity.z *= Drag;
        CharacterController.Move(Velocity);
    }
    public void PhysicsTick() => FixedUpdate();
    public int Teleports;
    public void TeleportTo(Vector3 position, Quaternion rotation)
    {
        Velocity = Vector3.zero;
        CharacterController.transform.position = position;
        CharacterController.transform.rotation = rotation;
        AlignDuringTeleport();
        Teleports++;
    }
    public Transform CameraPositionTransform = new();
    public V<ChefMovementState> MovementStateVar = new();
    public V<NetworkBehaviourReference> HeldRatVar = new();
    public RatController HeldRat
    {
        get => HeldRatVar.Value.TryGet(out RatController rat) ? rat : null;
        set => HeldRatVar.Value = value ? new(value) : default;
    }
    public bool IsHoldingItem => HeldRat != null || HeldObject;
    public PickUpInteractable HoldCheese(ulong objectId)
    {
        HeldObject = new PickUpInteractable { NetworkObjectId = objectId, OwnerClientId = OwnerClientId };
        HeldObject.HeldByVar.Value = new(this);
        return HeldObject;
    }
}
public sealed class Throwable : Component
{
    public GameObject gameObject;
    public int Throws;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void ThrowObjectServerRpc() => Throws++;
}
public class PickUpInteractable : Interactable
{
    public readonly GameObject gameObject = new();
    public readonly NetworkObject NetworkObject;
    public PickUpInteractable() => NetworkObject = new() { Child = this };
    public Rigidbody Body;
    public RatEnterable Bowl;
    public Mousetrap Trap;
    public Collider[] Parts = Array.Empty<Collider>();
    public T[] GetComponentsInChildren<T>() where T : Component => Parts as T[];
    public RatEatable Food;
    public GunInteractable Gun;
    public Cloggable Paper;
    public override bool UseableWhileHoldingItem => false;
    public bool TryGetComponent<T>(out T value) where T : class =>
        (value = Food as T ?? Gun as T ?? Gun?.Reload as T ?? Gun?.Body as T ?? Gun?.Sync as T ??
            Bowl as T ?? Trap as T ?? Body as T ?? Paper as T ?? transform.Sync as T) != null;
    public bool HoldableByRat = true, HoldableByChef = true;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public override bool CanBeInteractedBy(PlayerController po) =>
        po && !po.HeldObject && (po is RatController ? HoldableByRat : po is ChefController && HoldableByChef);
    public string ItemId;
    public PlayerController LastHeldBy;
    // The stock despawn hides the pickup without dropping it or clearing its holder.
    public void DespawnServerRpc(bool createSmoke = true)
    {
        if (!IsServer || !NetworkManager.IsListening)
            return;
        IsSpawned = false;
        gameObject.SetActive(false);
        var spawned = NetworkManager.SpawnManager.SpawnedObjects;
        if (spawned.TryGetValue(NetworkObjectId, out var obj) && obj.Child == this)
            spawned.Remove(NetworkObjectId);
    }
    public Vector3 holdOffset;
    public Transform HoldPosition;
    public float HoldRadius = .05f;
    public V<NetworkBehaviourReference> HeldByVar = new();
    public PlayerController HeldBy => HeldByVar.Value.TryGet(out PlayerController actor) ? actor : null;
    public void Update()
    {
        if (HeldBy)
            LastHeldBy = HeldBy;
    }
    public int Pickups, Drops, Alignments, Sends, FollowSteps;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void FixedUpdate()
    {
        if (!HeldBy || !IsOwner)
            return;
        FollowSteps++;
        if (HeldBy is ChefController)
            HardSetPosition();
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public override void CompleteInstantInteraction(PlayerController po)
    {
        if (HeldBy)
            Drop(po);
        else
            PickupServerRpc(new(po), po.OwnerClientId);
    }
    public Vector3 DroppedFrom;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void PickupServerRpc(NetworkBehaviourReference player, ulong clientId)
    {
        if (!IsServer)
        {
            Sends++;
            return;
        }
        player.TryGet(out PlayerController actor);
        if (Bowl && Bowl.EnteredBy)
            Bowl.LetRatLeaveServerRpc();
        HeldByVar.Value = player;
        actor.HeldObject = this;
        OwnerClientId = clientId;
        IsOwner = OwnerClientId == NetworkManager.LocalClientId;
        if (Gun)
            Gun.SetOwner(clientId);
        Pickups++;
    }
    // Stock Drop sends the RPC. Only the host clears the links and returns network ownership.
    public void Drop(PlayerController actor) => DropServerRpc(new(actor));

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void DropServerRpc(NetworkBehaviourReference player)
    {
        if (!IsServer)
        {
            Sends++;
            return;
        }
        player.TryGet(out PlayerController actor);
        DroppedFrom = actor.CharacterController.transform.position;
        HeldByVar.Value = default;
        actor.HeldObject = null;
        OwnerClientId = NetworkManager.ServerClientId;
        IsOwner = OwnerClientId == NetworkManager.LocalClientId;
        if (Gun)
            Gun.SetOwner(OwnerClientId);
        Drops++;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void HardSetPosition()
    {
        transform.position = HeldBy.CharacterController.transform.position + holdOffset;
        Alignments++;
    }
}
public class StealInteractable : PickUpInteractable, IGameGoalObject
{
    public GameGoal GameGoal { get; set; }
    public bool InNest;
    public bool IsInNest() => InNest;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public override bool CanBeInteractedBy(PlayerController po) =>
        HeldBy || GameManager.instance.GoalIsActive(GameGoal) && po is not ChefController && po is not GhostController &&
        base.CanBeInteractedBy(po);
}
// The stock classes have separate goal checks. Keep both call sites for the real Harmony patches.
public class RingInteractable : PickUpInteractable, IGameGoalObject
{
    public GameGoal GameGoal => GameGoal.StealRing;
    public bool InNest;
    public bool IsInNest() => InNest;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public override bool CanBeInteractedBy(PlayerController po) =>
        HeldBy || GameManager.instance.GoalIsActive(GameGoal.StealRing) && po is not ChefController && po is not GhostController &&
        base.CanBeInteractedBy(po);
}
public sealed class DefaultInteractElement
{
    public string ControlName, ControlDescriptionOverrideTerm;
}

public class RatPoison : PickUpInteractable
{
    public readonly V<int> UsesLeftVar = new(1);
    // GameScreen adds the held item's default prompt only when the native getter returns an element.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public override DefaultInteractElement GetInteractElement() => new()
    {
        ControlName = "Interact_LMB",
        ControlDescriptionOverrideTerm = "interact_poison_food"
    };
}

// Stock 27255890. The host doses the food before the base completion clears the active timer.
public sealed class Poisonable : Interactable
{
    public RatEatable Food;
    public int Decals;
    public Vector3 LastDecal;
    public Action<NetworkBehaviourReference> Delivery;
    public bool TryGetComponent<T>(out T component) where T : class => (component = Food as T) != null;
    public override InteractionKey InteractionKey => InteractionKey.LeftMouseButton;
    public override InteractionType InteractionType => InteractionType.Status_RequireInteraction;
    public override float InteractionTime { [MethodImpl(MethodImplOptions.NoInlining)] get => 3f; }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public override bool CanBeInteractedBy(PlayerController po) =>
        po is ChefController && po.HeldObject is RatPoison bottle && bottle.UsesLeftVar.Value > 0;

    public override void CompleteStatusInteraction(PlayerController po)
    {
        if (po.HeldObject is not RatPoison bottle)
            return;
        PoisonFoodServerRpc(new(bottle));
        base.CompleteStatusInteraction(po);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public void PoisonFoodServerRpc(NetworkBehaviourReference poisonReference)
    {
        // The host send can synchronously enter the receive path on the same instance.
        if (Delivery is { } deliver)
        {
            Delivery = null;
            deliver(poisonReference);
            return;
        }
        if (!IsServer)
            return;
        poisonReference.TryGet(out RatPoison bottle);
        bottle.UsesLeftVar.Value--;
        LastDecal = transform.position;
        Decals++;
        Food.IsPoisonedVar.Value = true;
    }
}

// Both native completions increment the meal counter before restoring hunger and dropping the food.
public class RatEatable : Interactable
{
    public float FoodAmount;
    public V<bool> IsPoisonedVar = new();
    public PickUpInteractable PickupInteractable = new();
    public bool InstantlyEat;
    public int Meals;
    public override InteractionType InteractionType => InstantlyEat ? InteractionType.Instant : InteractionType.Status_RequireInteraction;
    public override float InteractionTime => 1.5f;
    public override void CompleteInstantInteraction(PlayerController po) => FinishEating((RatController)po);
    public override void CompleteStatusInteraction(PlayerController po)
    {
        FinishEating((RatController)po);
        base.CompleteStatusInteraction(po);
    }
    private void FinishEating(RatController rat)
    {
        IncrementFoodEatenServerRpc(rat.OwnerClientId);
        rat.HungerAmountVar.Value = Math.Min(1, rat.HungerAmountVar.Value + FoodAmount);
        PickupInteractable.DropServerRpc(new(rat));
        IsSpawned = PickupInteractable.IsSpawned = false;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void IncrementFoodEatenServerRpc(ulong clientId) => Meals++;
}

public sealed class HideInObjectHelper : Component
{
    public bool IsInObject;
    public bool VisibleToCamera(Vector3 eye) => !IsInObject;
}
public enum SurfaceType { Wood, Water }
public sealed class SurfaceDataStore
{
    public SurfaceType SurfaceType;
}
public class RatController : PlayerController
{
    public int Footsteps;
    // An animation event on every machine calls this for every rat.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void PlayFootstepSound(Vector3 pos, SurfaceDataStore surfaceData) => Footsteps++;
    public float MaxInteractDistance = .5f, InteractRadius = .2f;
    public readonly RatReviveInteractable Revive;
    public Transform AllVisuals = new GameObject().transform;
    public List<Transform> VisibilityCheckPoints = new();
    public Transform FirstPersonCameraPosition = new();
    public int VisibilityCheckMask = 1;
    public Transform BodyTransform = new() { localScale = new Vector3(1, 1, 1) };
    public enum RatMovementState { Normal }
    public V<RatMovementState> MovementStateVar = new();
    public V<bool> IsGroundedVar = new(true);
    public HideInObjectHelper HideInObjectHelper = new();
    public enum RatState { Normal, Stunned, Dead }
    public V<RatState> RatStateVar = new();
    // The native owner writes the death state. One scenario defers that replication to a later tick.
    public bool DeferDeath;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public float GetPoisonAmount() => 0f;

    public void KillMeServerRpc()
    {
        if (IsServer && !DeferDeath)
            RatStateVar.Value = RatState.Dead;
    }
    public int ReviveRequests;
    // The game relays this one straight into ReviveClientRpc, for any caller.
    public void ReviveServerRpc() => ReviveClientRpc();
    public void ReviveClientRpc()
    {
        ReviveRequests++;
        // A remote owner applies its own state change. No owner-to-host replication is simulated here.
        if (IsOwner && RatStateVar.Value == RatState.Stunned)
            RatStateVar.Value = RatState.Normal;
    }
    public V<NetworkBehaviourReference> HeldByVar = new();
    public V<float> SprintAmountVar = new(1f);
    public V<float> HungerAmountVar = new(1f);
    // Build 27255890, sharedassets1.assets #4407. The owning player runs the starvation clock.
    public float StarveTime = 30f;
    public float StarvedFor;
    public V<Vector3> SyncedVelocity = new();
    public readonly FMODUnity.EventReference FallDamageSound = new();
    public float moveTimer;
    public Vector3 Velocity;
    public bool IsHeldByChef => HeldByVar.Value.TryGet(out ChefController cook);
    public bool caged, IsSprinting = true, IsGroundedOrClimbing = true;
    private float timeSinceGrounded, startJumpY;
    private bool inputJumpStart, inputJumpEnd;
    public int NativeJumps;
    public void TapJump() => inputJumpStart = true;
    public void ReleaseJump() => inputJumpEnd = true;
    private bool wasGrounded = true;
    public int HardLandings;
    public RatEnterable EnteredObject;
    public DeathZone DeathZone;
    public DeathZone GetCurrentDeathZone() => DeathZone;
    public Transform TargetFirstPersonCameraPosition => FirstPersonCameraPosition;
    public Vector3 GetItemPosition() => FirstPersonCameraPosition.position;
    public int Teleports;
    public int BodyMoves;
    public Action AfterCageMove;
    private (Vector3 Point, Quaternion Rotation)? _delayedTeleport;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void MoveToCageClientRpc(Vector3 pos, Quaternion rot)
    {
        // Collapse owner delivery on the host. Replays on the local owner include SetPositionToChef's second move.
        if (IsOwner)
            _delayedTeleport = (pos, rot);
        TeleportTo(pos, rot);
        Teleports++;
        AfterCageMove?.Invoke();
    }
    public void UseTeleporter(TeleportTube tube)
    {
        var exit = tube.LinkedTeleporter.TargetTransform;
        TeleportTo(exit.position, exit.rotation);
    }
    public void TeleportTo(Vector3 position, Quaternion rotation)
    {
        BodyMoves++;
        Velocity = Vector3.zero;
        CharacterController.transform.position = position;
        FirstPersonCameraPosition.rotation = rotation;
        AlignDuringTeleport();
    }
    public bool IsInCage() => !IsHeldByChef && caged;
    public Component Teleport;
    public Component GetCurrentTeleport() => Teleport;
    public bool IsStunnedOrDead() => RatStateVar.Value != RatState.Normal;
    public V<bool> InFirstPersonVar = new();
    public V<int> EmoteIndexVar = new(-1);
    public bool IsEmoting => EmoteIndexVar.Value >= 0;
    public bool EmoteCamera;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public bool InFirstPerson() => GameManager.instance.GetControlledPlayerController() == this &&
        InFirstPersonVar.Value && GameCanvas.instance.CurrentScreen is not CustomizationScreen &&
        !GameCamera.instance.InFreeModeOrEndOfGame;
    public float TimeSinceTaunt;
    public int TauntCalls;
    public RatPickupInteractable pickup;
    public class Speed
    {
        public float Acceleration = .35f, Drag = .8f, AirDrag = .95f, WaterDrag = .7f;
        public float HoldingObjectAccelerationRatio = .5f;
        public float SprintAcceleration = .42f;
        public float AirAcceleration = .30f;
        public float Gravity = .25f;
        public float JumpStrength = .1f;
        public float SprintDuration = 5f;
    }
    public Speed Movement = new();
    public bool SimulateThrust;
    public RatController(ulong id)
    {
        OwnerClientId = id;
        NetworkObjectId = id + 100;
        ControllingClientIdVar.Value = id;
        IsOwner = id == 0;
        pickup = new RatPickupInteractable { Rat = this };
        Revive = new RatReviveInteractable { Target = this };
    }
    public T GetComponentInChildren<T>() where T : class => pickup as T ?? Revive as T;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void TauntServerRpc()
    {
        TimeSinceTaunt = 0;
        TauntClientRpc();
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void TauntClientRpc() => TauntCalls++;
    public void Airborne(float seconds, float verticalSpeed)
    {
        timeSinceGrounded = seconds;
        IsGroundedOrClimbing = false;
        Velocity.y = verticalSpeed;
    }

    // TapJump and ReleaseJump supply the two edges normally buffered by Update.
    public bool ControlDuringUpdate;
    public Vector3 MoveDuringStep;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Update()
    {
        if (IsOwner && !IsHeldByChef && _delayedTeleport is { } pending)
        {
            TeleportTo(pending.Point, pending.Rotation);
            _delayedTeleport = null;
        }
        // The stock server computes drain once in Update. Keep the separate owner timer outside that expression.
        if (IsServer && GameManager.instance.CurrentGameState.Value == GameState.InGame && RatStateVar.Value != RatState.Dead)
        {
            float rate = 1f / GameManager.instance.HungerTimeVar.Value;
            if (GameManager.instance.InTestModeVar.Value)
                rate = 0f;
            HungerAmountVar.Value -= rate * Time.deltaTime;
            HungerAmountVar.Value = Mathf.Max(0f, HungerAmountVar.Value);
        }
        if (IsOwner)
        {
            EmoteCamera = IsEmoting;
            if (HungerAmountVar.Value > 0f)
                StarvedFor = 0;
            else
            {
                StarvedFor += Time.deltaTime;
                if (StarvedFor >= StarveTime)
                    RatStateVar.Value = RatState.Dead;
            }
        }
        ControlDuringUpdate = CanControlCharacter();
    }

    // A minimal unmodified sprint, regeneration and gravity step between the real Harmony patches.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void FixedUpdate()
    {
        if (!IsOwner || !IsControlled || IsHeldByChef)
            return;
        var direction = InputController.instance.GetMove();
        MoveDuringStep = CanControlCharacter() ? direction : Vector3.zero;
        if (inputJumpStart)
        {
            inputJumpStart = false;
            if (IsGroundedOrClimbing || timeSinceGrounded <= .2f)
            {
                NativeJumps++;
                Velocity.y += Movement.JumpStrength;
            }
        }
        if (inputJumpEnd)
        {
            inputJumpEnd = false;
            if (Velocity.y > 0)
                Velocity.y *= .5f;
        }
        if (SprintAmountVar.Value <= 0)
            IsSprinting = false;
        float delta = Time.fixedDeltaTime / Movement.SprintDuration;
        SprintAmountVar.Value = IsSprinting ? Math.Max(0, SprintAmountVar.Value - delta)
            : Math.Min(1, SprintAmountVar.Value + delta);
        if (!IsGroundedOrClimbing || (CharacterController.SimulateMovement && Velocity.y > 0))
            Velocity.y -= Movement.Gravity * Time.fixedDeltaTime;
        if (SimulateThrust)
        {
            // RatController.FixedUpdate applies the carrying penalty to the selected thrust before drag.
            float thrust = IsSprinting ? Movement.SprintAcceleration :
                IsGroundedOrClimbing ? Movement.Acceleration : Movement.AirAcceleration;
            if (HeldObject)
                thrust *= Movement.HoldingObjectAccelerationRatio;
            float drag = IsGroundedOrClimbing ? Movement.Drag : Movement.AirDrag;
            Velocity += MoveDuringStep * (Time.fixedDeltaTime * thrust);
            Velocity.x *= drag;
            Velocity.z *= drag;
        }
        // CharacterController.Move receives a displacement, before the Harmony postfix runs.
        CharacterController.Move(Velocity);
        if (CharacterController.Ceiling && Velocity.y > 0)
            Velocity.y = 0;
        if (CharacterController.SimulateMovement && IsGroundedOrClimbing && Velocity.y > 0)
        {
            IsGroundedOrClimbing = false;
            timeSinceGrounded = Time.fixedDeltaTime;
        }
        float height = CharacterController.transform.position.y;
        if (wasGrounded && !IsGroundedOrClimbing)
            startJumpY = height;
        if (!wasGrounded && IsGroundedOrClimbing && startJumpY - height > 4f)
            HardLandings++;
        wasGrounded = IsGroundedOrClimbing;
    }
    public void PhysicsTick()
    {
        bool previous = Time.inFixedTimeStep;
        Time.inFixedTimeStep = true;
        try
        {
            FixedUpdate();
        }
        finally
        {
            Time.inFixedTimeStep = previous;
        }
    }
    public void Grab(ChefController chef) => pickup.PickUpRatServerRpc(new(this), new(chef));
}
public class RatPickupInteractable : Interactable
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public override string GetText(PlayerController po) => "Grab rat";
    [MethodImpl(MethodImplOptions.NoInlining)]
    public override bool CanBeInteractedBy(PlayerController po) => po is ChefController chef &&
        (chef.HeldRat == Rat ? CanDropVar.Value : !chef.IsHoldingItem && !Rat.IsHeldByChef);
    public float timer = .5f;
    public RatController Rat;
    public V<bool> CanDropVar = new(true);
    public int drops, boxes, grabs;
    // Replay the native pickup notification independently of replicated holder changes.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void PickupClientRpc() { }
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
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void DropRatAndTeleportServerRpc(NetworkBehaviourReference rat, NetworkBehaviourReference chef,
        Vector3 pos = default, Quaternion rot = default)
    {
        if (!IsServer || !rat.TryGet(out RatController mouse) || !chef.TryGet(out ChefController cook))
            return;
        // Match the native release and RPC order. Scene contacts (caged) arrive separately.
        mouse.HeldByVar.Value = default;
        cook.HeldRat = null;
        mouse.MoveToCageClientRpc(pos, rot);
        boxes++;
    }
}
public class CageSpawn : Component
{
    public static readonly CageSpawn[] Spots = { new(Location.Bar, 60f), new(Location.Kitchen, 80f) };
    public Location Location;
    private CageSpawn(Location location, float x)
    {
        Location = location;
        transform.position = new Vector3(x);
    }
}
public class TrapRatInteractable : Interactable
{
    public Transform RatTargetTransform = new();
    [MethodImpl(MethodImplOptions.NoInlining)]
    public override bool CanBeInteractedBy(PlayerController po) => po is ChefController chef && chef.HeldRat;
    public T GetComponent<T>() where T : new() => new T();
    public CageDoorInteractable CageDoorInteractable = new();
    public V<Location> LocationVar = new();
    public RatReport GetRatReport()
    {
        RatReport result = default;
        foreach (var rat in GameManager.instance.RatControllers)
        {
            if (rat.RatStateVar.Value == RatController.RatState.Dead)
                result.DeadCount++;
            else if (rat.IsInCage())
                result.CaughtCount++;
            else if (rat.RatStateVar.Value == RatController.RatState.Normal)
                result.FreeCount++;
        }
        return result;
    }
}
public abstract class Interactable : Behaviour
{
    public bool IsCompleted { get; set; }
    public PlayerController CompletedBy { get; set; }
    private float interactionTimer;
    public IGameGoalObject GoalParent;
    protected Collider[] allColliders => new[] { new Collider { bounds = new Bounds(transform.position, new Vector3(.2f, .7f, .6f)) } };
    public override T GetComponentInParent<T>() => this as T ?? GoalParent as T ?? (this as RatReviveInteractable)?.Target as T;
    public int Starts;
    public int Taps;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void StartTimedInteractionServerRpc(NetworkBehaviourReference playerReference)
    {
        if (IsServer && playerReference.TryGet(out PlayerController player))
            BeginTimer(player);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void PerformTapServerRpc(NetworkBehaviourReference playerReference)
    {
        if (IsServer && playerReference.TryGet(out PlayerController player))
            Taps++;
    }
    public V<bool> IsTimingVar = new();
    public V<float> FillAmountVar = new();
    public V<NetworkBehaviourReference> InteractingPlayerVar = new();
    public PlayerController InteractingPlayer => InteractingPlayerVar.Value.TryGet(out PlayerController actor) ? actor : null;
    public virtual InteractionKey InteractionKey => InteractionKey.Use;
    public virtual bool UseableWhileHoldingItem => true;
    public virtual InteractionType InteractionType => InteractionType.Instant;
    public virtual float InteractionTime => 5;
    public virtual bool ResetOnStart => true;
    public virtual DefaultInteractElement GetInteractElement() => null;
    public virtual bool CanBeInteractedBy(PlayerController po) => false;
    public virtual string GetText(PlayerController po) => "";
    public virtual string GetStatusBarText() => "";
    public virtual void CompleteInstantInteraction(PlayerController po) { }
    public virtual void CompleteStatusInteraction(PlayerController po) => StopInteract(po);
    [MethodImpl(MethodImplOptions.NoInlining)]
    public virtual void StartInteract(PlayerController po)
    {
        Starts++;
        if (this is PickUpInteractable item)
        {
            if (item.HeldBy)
                item.Drop(po);
            else
                item.PickupServerRpc(new(po), po.OwnerClientId);
            return;
        }
        if (InteractionType is InteractionType.Status_RequireInteraction or InteractionType.Status_Automatic)
        {
            StartTimedInteractionServerRpc(new(po));
            // 客机测试没有第二个进程，沿用原夹具对房主计时状态回传的模拟。
            if (!IsServer)
                BeginTimer(po);
        }
    }
    private void BeginTimer(PlayerController po)
    {
        if (IsTimingVar.Value)
            return;
        InteractingPlayerVar.Value = new(po);
        IsTimingVar.Value = true;
        if (ResetOnStart)
            interactionTimer = FillAmountVar.Value = 0;
    }
    public void StopInteract(PlayerController po) => IsTimingVar.Value = false;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public virtual void LateUpdate() => Advance(Time.deltaTime);
    public void Advance(float seconds)
    {
        if (!IsServer || !IsTimingVar.Value)
            return;
        interactionTimer += seconds;
        FillAmountVar.Value = interactionTimer / InteractionTime;
        if (interactionTimer >= InteractionTime)
            CompleteStatusInteraction(InteractingPlayer);
    }
}
public class EmergencyInteractable : Interactable
{
    public V<bool> IsActivatedVar = new();
    public override InteractionType InteractionType => InteractionType.Status_RequireInteraction;
    public override float InteractionTime => 10;
    public override bool CanBeInteractedBy(PlayerController po) =>
        IsActivatedVar.Value ? po is ChefController : po is RatController;
}
public class CageDoorInteractable : Interactable
{
    public override InteractionType InteractionType => InteractionType.Status_RequireInteraction;
    public V<bool> IsOpenVar = new();
    public override float InteractionTime { [MethodImpl(MethodImplOptions.NoInlining)] get => IsOpenVar.Value ? .5f : 5f; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public override bool CanBeInteractedBy(PlayerController po) =>
        !IsOpenVar.Value && po is RatController rat && !rat.IsInCage() && !rat.HeldObject;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public override string GetText(PlayerController po) => "Open cage";
    [MethodImpl(MethodImplOptions.NoInlining)]
    public override string GetStatusBarText() => "Opening cage";
    [MethodImpl(MethodImplOptions.NoInlining)]
    public override void CompleteStatusInteraction(PlayerController po)
    {
        IsOpenVar.Value = true;
        PlayCageOpenSoundClientRpc();
        base.CompleteStatusInteraction(po);
    }
    private float openTimer;
    public int opens;
    public void PlayCageOpenSoundClientRpc() { opens++; }
    [MethodImpl(MethodImplOptions.NoInlining)] public void Update() { if (IsOpenVar.Value && (openTimer -= Time.deltaTime) <= 0) IsOpenVar.Value = false; }
}
public class SudokuObject : Behaviour { public V<bool> IsCompletedVar = new(true); [MethodImpl(MethodImplOptions.NoInlining)] public void CompleteSudokuClientRpc() { } }
