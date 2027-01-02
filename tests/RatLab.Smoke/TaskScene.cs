using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Unity.Netcode;
using UnityEngine;

// Return fresh arrays like the Unity scene scan. Deliver contacts explicitly for each bowl.
public static class TaskScene
{
    public static readonly MicrowaveTimerInteractable Kitchen = new("Microwave", 2), Storage = new("Microwave (1)", -2);
    public static ClogToiletInteractable[] Bowls = Array.Empty<ClogToiletInteractable>();
    public static Cloggable[] Paper = Array.Empty<Cloggable>();
    // Most scenarios have no spare prefab. Only the rack tests supply a native trash spawn area.
    public static TrashSpawnArea[] TrashAreas = Array.Empty<TrashSpawnArea>();
    public static GameObject PaperPrefab()
    {
        var tag = new Cloggable(0);
        var item = tag.Item;
        item.IsSpawned = false;
        item.Body = new Rigidbody();
        item.transform.Sync = new Unity.Netcode.Components.NetworkTransform { Owner = item.transform, CanCommitToTransform = true };
        var root = item.gameObject;
        root.transform = item.transform;
        root.transform.gameObject = root;
        root.layer = LayerMask.NameToLayer("Item");
        root.Parts.AddRange(new Component[] { item, tag, tag.Hit });
        return root;
    }
    public static SafeInteractable Safe;
    public static Pentagram Ritual;
    public static PhoneInteractable[] Phones = Array.Empty<PhoneInteractable>();
    public static bool PhonePaperReady = true;
    public static (PhoneInteractable Phone, string Number) PhoneLabel;
    public static int PhoneShows;
    public static CandleInteractable[] Candles = Array.Empty<CandleInteractable>();
    public static PickUpInteractable[] Pickups = Array.Empty<PickUpInteractable>();
    public static BeerTapGoal[] Bars = Array.Empty<BeerTapGoal>();
    public static SinkOverflow[] Sinks = Array.Empty<SinkOverflow>();
    public static StealInteractable[] StealItems = Array.Empty<StealInteractable>();
    public static RingInteractable[] Rings = Array.Empty<RingInteractable>();
    // Named scenery the game keeps without a component of its own.
    public static readonly Dictionary<string, GameObject> Props = new();
    public static void ClearProps()
    {
        foreach (var part in Props.Values.SelectMany(prop => prop.Parts))
            part.Unloaded = true;
        Props.Clear();
    }
    public static PostIt[] Notes = Array.Empty<PostIt>();
    public static BigRotatingDoorInteractable[] Doors = Array.Empty<BigRotatingDoorInteractable>();
    public static Func<(bool Ovens, bool Toilets, bool Doors)> Eligible;
    public static Func<int> PracticeToilets, ReceivedProgress;
    public static Action<int> DrawExperimental, DrawLive;
    public static Action<bool> Experimental;
    public static Func<bool, ushort, bool> BeginExperimental;
    public static Func<GameGoal, Vector3, Component> Nearest;
    public static Func<List<GameGoal>> CurrentGoals;
    public static Func<GameGoal, RatController, List<Component>> Targets;

    // Unity does not sort the scene scan. Check every object and fail on duplicate outlines.
    public static bool HasTargets(GameGoal goal, RatController rat, params Component[] expected)
    {
        var actual = Targets(goal, rat);
        return actual.Count == expected.Length && new HashSet<Component>(actual).SetEquals(expected);
    }

    public static Action<PlayerController> MoleHint;
    public static Func<Location, string> RoomName;
    public static Func<GameGoal, Location, string> Alternate;
    public static string AnnexOvenRoomName;

    public static int Searches;
    public static Action<Type> Scanning;
    public static T[] Find<T>()
    {
        Searches++;
        Scanning?.Invoke(typeof(T));
        return typeof(T) == typeof(MicrowaveTimerInteractable) ? new[] { Storage, Kitchen } as T[] :
            typeof(T) == typeof(PhoneInteractable) ? Phones as T[] :
            typeof(T) == typeof(ClogToiletInteractable) ? Bowls as T[] :
            typeof(T) == typeof(BigRotatingDoorInteractable) ? Doors as T[] :
            typeof(T) == typeof(CandleInteractable) ? Candles as T[] :
            typeof(T) == typeof(PickUpInteractable) ? Pickups as T[] :
            typeof(T) == typeof(BeerTapGoal) ? Bars as T[] :
            typeof(T) == typeof(SinkOverflow) ? Sinks as T[] :
            typeof(T) == typeof(StealInteractable) ? StealItems as T[] :
            typeof(T) == typeof(RingInteractable) ? Rings as T[] :
            typeof(T) == typeof(PostIt) ? Notes as T[] :
            typeof(T) == typeof(Cloggable) ? Paper as T[] : throw new NotSupportedException(typeof(T).Name);
    }

    // Dictionary.TryAdd is available in the game's runtime but absent from the CLR 4.8 reference assemblies.
    public static bool TryAdd<TKey, TValue>(this Dictionary<TKey, TValue> dictionary, TKey key, TValue value)
    {
        if (dictionary.ContainsKey(key))
            return false;
        dictionary.Add(key, value);
        return true;
    }
}

public enum LevelId { Restaurant }
public class Level { public LevelId Id; }
public sealed class TrashSpawnArea : Component
{
    public GameObject[] ObjectsToSpawn = Array.Empty<GameObject>();
}

public class MicrowaveTimerInteractable : Interactable
{
    public class Door : Behaviour { public V<bool> IsOpenVar = new(); }
    public Door MicrowaveDoor = new();
    public V<bool> IsOnVar = new();
    public MicrowaveTimerInteractable(string root, float z)
    {
        transform.parent = new Transform { name = root };
        transform.position.z = z;
    }

    // The native handler writes the timer first. The real postfix reads its NGO sender.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void __rpc_handler_2804497390(NetworkBehaviour target, FastBufferReader reader, __RpcParams rpcParams)
    {
        var oven = (MicrowaveTimerInteractable)target;
        oven.IsOnVar.Value = !oven.IsOnVar.Value;
    }
    public void Toggle(ulong sender) => __rpc_handler_2804497390(this, null, new __RpcParams(sender));
}

public class BigRotatingDoorInteractable : Interactable
{
    public V<bool> IsOpenVar = new();
    public V<float> OpenAmountVar = new();
    public float SmallOpenAmount = 10, NormalOpenAmount = 70;
    public bool Available = true;
    public bool IsFullyOpen => IsOpenVar.Value && Mathf.Abs(OpenAmountVar.Value) == NormalOpenAmount;
    public BigRotatingDoorInteractable(float x, float z) => transform.position = new Vector3(x, 1.45f, z);
    public override bool CanBeInteractedBy(PlayerController po) => Available;
    public Collider[] Parts = Array.Empty<Collider>();
    public void GetComponentsInChildren<T>(bool includeInactive, List<T> results) where T : class
    {
        results.Clear();
        foreach (var part in Parts)
            if (part is T hit && (includeInactive || part.gameObject.activeInHierarchy))
                results.Add(hit);
    }

    // The fixture supplies the settled native angle, including the side of the hinge.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void __rpc_handler_1837078540(NetworkBehaviour target, FastBufferReader reader, __RpcParams rpcParams)
    {
        var door = (BigRotatingDoorInteractable)target;
        reader.ReadValueSafe(out float angle);
        door.IsOpenVar.Value = angle != 0;
        door.OpenAmountVar.Value = angle;
    }
    public void Push(float angle, ulong sender) =>
        __rpc_handler_1837078540(this, new FastBufferReader(BitConverter.GetBytes(angle)), new __RpcParams(sender));
}

namespace Unity.Netcode
{
    // Replay a native reference by identity. The NGO fields are an eight-byte object ID and a two-byte behaviour ID.
    public sealed partial class FastBufferReader
    {
        private readonly NetworkBehaviourReference _body;
        public FastBufferReader(PlayerController actor, int length) : this(new byte[length]) => _body = new(actor);
        public void Seek(int position) => _reader.BaseStream.Position = position;
        public void ReadValueSafe(out NetworkBehaviourReference body)
        {
            if (Length - Position < 10)
                throw new OverflowException();
            _reader.ReadBytes(10);
            body = _body;
        }
    }

    public sealed partial class NetworkManager
    {
        public readonly NetworkSpawnManager SpawnManager = new();
    }
    public sealed class NetworkSpawnManager
    {
        public readonly Dictionary<ulong, NetworkObject> SpawnedObjects = new();
    }
    public sealed class NetworkObject : UnityEngine.Object
    {
        private static ulong _nextActor = 5000;
        public bool DontDestroyWithOwner;
        public NetworkBehaviour Child;
        public bool IsSpawned => Child.IsSpawned;
        public ulong NetworkObjectId => Child.NetworkObjectId;
        public Transform transform => Child.transform;
        public T GetComponent<T>() where T : class => Child as T;
        public void Spawn(bool destroyWithScene)
        {
            if (!destroyWithScene || !Child.IsServer || Child.IsSpawned || Child is not PickUpInteractable { Paper: { } tag })
                throw new InvalidOperationException("Expected a new server-spawned paper item.");
            var spawned = Child.NetworkManager.SpawnManager.SpawnedObjects;
            do
                Child.NetworkObjectId = ++_nextActor;
            while (spawned.ContainsKey(Child.NetworkObjectId));
            Child.IsSpawned = Child.IsOwner = true;
            spawned.Add(Child.NetworkObjectId, this);
            Array.Resize(ref TaskScene.Paper, TaskScene.Paper.Length + 1);
            TaskScene.Paper[TaskScene.Paper.Length - 1] = tag;
        }
        public void SpawnWithOwnership(ulong owner, bool destroyWithScene)
        {
            var actor = (PlayerController)Child;
            actor.NetworkObjectId = ++_nextActor;
            actor.OwnerClientId = owner;
            actor.IsOwner = owner == actor.NetworkManager.LocalClientId;
            actor.IsSpawned = true;
            actor.CharacterController.transform.position = transform.position;
            if (actor is RatController rat)
                GameManager.instance.RatControllers.Add(rat);
            else
                GameManager.instance.Ghosts.Add((GhostController)actor);
        }
        public void Despawn(bool destroy = true)
        {
            if (Child is PickUpInteractable item)
            {
                item.DespawnServerRpc(createSmoke: false);
                return;
            }
            Child.IsSpawned = false;
            if (Child is RatController rat)
                GameManager.instance.RatControllers.Remove(rat);
            else if (!GameManager.instance.DeferGhostDestroy)
                GameManager.instance.Ghosts.Remove((GhostController)Child);
        }
        public void RemoveOwnership()
        {
            Child.OwnerClientId = NetworkManager.ServerClientId;
            Child.IsOwner = Child.NetworkManager.IsHost;
        }
        public T GetComponentInChildren<T>() where T : class => Child as T;
    }
    public sealed class NetworkList<T> : List<T> { }
    public class NetworkBehaviour : Component
    {
        public bool IsSpawned = true;
        public bool IsOwner { get; set; } = true;
        public NetworkManager NetworkManager => NetworkManager.Singleton;
        public bool IsServer => NetworkManager.IsHost;
        public ulong OwnerClientId, NetworkObjectId;
    }
    public struct ServerRpcReceiveParams { public ulong SenderClientId; }
    public struct ServerRpcParams { public ServerRpcReceiveParams Receive; }
    public struct __RpcParams
    {
        public ServerRpcParams Server;
        public __RpcParams(ulong sender) => Server = new ServerRpcParams { Receive = new() { SenderClientId = sender } };
    }
}

public class Cloggable : Component
{
    public PickUpInteractable Item;
    public Collider Hit;
    public Cloggable(ulong id)
    {
        Item = new PickUpInteractable { ItemId = "paper", NetworkObjectId = id, Paper = this };
        transform = Item.transform;
        Hit = new Collider { Parent = Item, transform = transform, gameObject = Item.gameObject };
        Item.Parts = new[] { Hit };
    }
    public bool TryGetComponent<T>(out T value) where T : class => (value = Item as T ?? Hit as T) != null;
}

public static class PhysicsExtensions
{
    public static void ToWorldSpaceBox(this BoxCollider box, out Vector3 center, out Vector3 halfExtents, out Quaternion orientation)
    {
        var scale = box.transform.lossyScale;
        orientation = box.transform.rotation;
        center = box.transform.position + orientation * Vector3.Scale(box.center, scale);
        var lengths = new Vector3(Math.Abs(scale.x), Math.Abs(scale.y), Math.Abs(scale.z));
        halfExtents = Vector3.Scale(box.size, lengths) * .5f;
    }

    public static int OverlapBoxNonAlloc(BoxCollider box, Collider[] results, int mask)
    {
        int n = Math.Min(results.Length, box.Contacts.Length);
        Array.Copy(box.Contacts, results, n);
        return n;
    }
}
