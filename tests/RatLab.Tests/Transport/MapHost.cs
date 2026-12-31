using System;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

// Exercise Round and Map together. Tests invoke their hooks directly, without a Unity player.
namespace BepInEx
{
    public partial class BaseUnityPlugin : TestObject { }
    public sealed class BepInDependency : Attribute { public BepInDependency(string id, string version) { } }
}

namespace HarmonyLib
{
    public sealed class HarmonyPatch : Attribute
    {
        public HarmonyPatch() { }
        public HarmonyPatch(Type type, string method) { }
    }
    public sealed class HarmonyPrefix : Attribute { }
    public sealed class HarmonyPostfix : Attribute { }
    public sealed class Harmony
    {
        private readonly string _id;
        internal static readonly System.Collections.Generic.HashSet<string> Installed = new();
        internal static Exception Failure;
        public Harmony(string id) => _id = id;
        public void PatchAll(System.Reflection.Assembly assembly)
        {
            Installed.Add(_id);
            if (Failure != null)
                throw Failure;
        }
        public void UnpatchSelf() => UnpatchID(_id);
        public static void UnpatchID(string id) => Installed.Remove(id);
    }
}

namespace RatLab.API
{
    internal static class Panel { public const string Id = "ratlab.api", Version = BuildInfo.Version; }
    internal static class Capture { public static void Reset() { } }
}

namespace Unity.Netcode
{
    public sealed class NetworkVariable<T> : TestVar<T> { }
    public struct NetworkListEvent<T> { }
    public sealed class NetworkList<T>
    {
        public event Action<NetworkListEvent<T>> OnListChanged;
        public int Subscribers => OnListChanged?.GetInvocationList().Length ?? 0;
    }
}

namespace UnityEngine.SceneManagement
{
    public readonly record struct Scene(int Id);
    public static class SceneManager { public static Scene GetActiveScene() => new(1); }
}

public enum Location { None, StorageRoom }
public sealed class Cage : TestObject { public NetworkVariable<Location> LocationVar { get; } = new(); }
public partial class PlayerController : TestObject
{
    public ulong OwnerClientId { get; set; }
    public NetworkManager NetworkManager => NetworkManager.Singleton;
    public bool IsSpawned { get; set; } = true;
}
public sealed partial class RatController : PlayerController
{
    public void TauntClientRpc() { }
    public bool IsStunnedOrDead() => false;
    public float TimeSinceTaunt => 0;
}

public sealed partial class GameManager
{
    public Cage RatCage { get; } = new();
    public NetworkList<int> ChosenGoals { get; } = new();
    public NetworkVariable<int> RestaurantRatingVar { get; } = new();
    public PlayerController ControlledPlayer { get; set; }
    public PlayerController GetControlledPlayerControllerForClient(ulong id) =>
        ControlledPlayer?.OwnerClientId == id ? ControlledPlayer : null;
}

namespace RatLab.MapLoader
{
    // Fixed scene with no landmarks or interactables. Only round ID and cage location vary.
    public sealed class MapSnapshot
    {
        public int RoundId { get; }
        public Location CageLocation { get; }
        internal MapSnapshot(GameManager game, Scene scene, int roundId) =>
            (RoundId, CageLocation) = (roundId, game.RatCage.LocationVar.Value);
        internal bool SameAs(MapSnapshot other) => other?.RoundId == RoundId && other.CageLocation == CageLocation;
    }
}
