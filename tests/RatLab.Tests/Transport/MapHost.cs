using System;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BepInEx
{
    public sealed class BepInDependency : Attribute { public BepInDependency(string id, string version) { } }
}

namespace Unity.Netcode
{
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

public sealed partial class GameManager
{
    public Cage RatCage { get; } = new();
    public NetworkList<int> ChosenGoals { get; } = new();
    public NetworkVariable<int> RestaurantRatingVar { get; } = new();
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
