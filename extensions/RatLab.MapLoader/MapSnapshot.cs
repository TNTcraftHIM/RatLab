using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RatLab.MapLoader;

/// <summary>已揭晓且未完成的单项目标快照。支持元组解构以保持源码兼容。</summary>
public readonly struct GoalSnapshot : IEquatable<GoalSnapshot>
{
    public GameGoal Goal { get; }
    public Location Location { get; }

    public GoalSnapshot(GameGoal goal, Location location) => (Goal, Location) = (goal, location);

    public void Deconstruct(out GameGoal goal, out Location location) => (goal, location) = (Goal, Location);

    public bool Equals(GoalSnapshot other) => Goal == other.Goal && Location == other.Location;

    public override bool Equals(object obj) => obj is GoalSnapshot other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Goal, Location);

    public static bool operator ==(GoalSnapshot left, GoalSnapshot right) => left.Equals(right);

    public static bool operator !=(GoalSnapshot left, GoalSnapshot right) => !left.Equals(right);
}

/// <summary>场景中带有地点标注的对象快照。支持元组解构以保持源码兼容。</summary>
public readonly struct LandmarkSnapshot : IEquatable<LandmarkSnapshot>
{
    private readonly string _type;

    public int Id { get; }
    public string Type => _type ?? string.Empty;
    public Location Location { get; }
    public Vector3 Position { get; }

    public LandmarkSnapshot(int id, string type, Location location, Vector3 position) =>
        (Id, _type, Location, Position) = (id, type ?? string.Empty, location, position);

    public void Deconstruct(out int id, out string type, out Location location, out Vector3 position) =>
        (id, type, location, position) = (Id, Type, Location, Position);

    public bool Equals(LandmarkSnapshot other) => Id == other.Id &&
        string.Equals(Type, other.Type, StringComparison.Ordinal) &&
        Location == other.Location && Position.Equals(other.Position);

    public override bool Equals(object obj) => obj is LandmarkSnapshot other && Equals(other);

    public override int GetHashCode() =>
        HashCode.Combine(Id, StringComparer.Ordinal.GetHashCode(Type), Location, Position);

    public static bool operator ==(LandmarkSnapshot left, LandmarkSnapshot right) => left.Equals(right);

    public static bool operator !=(LandmarkSnapshot left, LandmarkSnapshot right) => !left.Equals(right);
}

/// <summary>场景中启用且已生成的交互组件快照。支持元组解构以保持源码兼容。</summary>
public readonly struct InteractableSnapshot : IEquatable<InteractableSnapshot>
{
    private readonly string _type;

    public int Id { get; }
    public string Type => _type ?? string.Empty;
    public Vector3 Position { get; }

    public InteractableSnapshot(int id, string type, Vector3 position) =>
        (Id, _type, Position) = (id, type ?? string.Empty, position);

    public void Deconstruct(out int id, out string type, out Vector3 position) =>
        (id, type, position) = (Id, Type, Position);

    public bool Equals(InteractableSnapshot other) => Id == other.Id &&
        string.Equals(Type, other.Type, StringComparison.Ordinal) && Position.Equals(other.Position);

    public override bool Equals(object obj) => obj is InteractableSnapshot other && Equals(other);

    public override int GetHashCode() =>
        HashCode.Combine(Id, StringComparer.Ordinal.GetHashCode(Type), Position);

    public static bool operator ==(InteractableSnapshot left, InteractableSnapshot right) => left.Equals(right);

    public static bool operator !=(InteractableSnapshot left, InteractableSnapshot right) => !left.Equals(right);
}

/// <summary>一次采样的只读值。组件 ID 只供本机当局比较，坐标为采样时的世界坐标。</summary>
public sealed class MapSnapshot
{
    public int RoundId { get; }
    public LevelId Level { get; }
    public string SceneName { get; }
    public Location CageLocation { get; }
    public IReadOnlyList<GoalSnapshot> Goals { get; }
    public IReadOnlyList<LandmarkSnapshot> Landmarks { get; }
    public IReadOnlyList<InteractableSnapshot> Interactables { get; }

    internal MapSnapshot(GameManager game, Scene scene, int roundId)
    {
        RoundId = roundId;
        Level = game.CurrentLevel.Id;
        SceneName = scene.name;
        CageLocation = game.RatCage ? game.RatCage.LocationVar.Value : Location.None;

        // GetCurrentGoals 会清空原版共享列表。只复制已揭晓的两项，并沿用游戏当前的地点提示。
        var goals = new List<GoalSnapshot>(2);
        var chosen = game.ChosenGoals;
        for (int i = 0; i < chosen.Count && goals.Count < 2; i++)
        {
            var goal = (GameGoal)chosen[i];
            if (!game.GoalCompleted(goal))
                goals.Add(new GoalSnapshot(goal, goal.GetGoalLocation()));
        }
        Goals = goals.AsReadOnly();

        var places = new List<LandmarkSnapshot>();
        var items = new List<InteractableSnapshot>();
        var components = new List<MonoBehaviour>();
        foreach (var root in scene.GetRootGameObjects())
        {
            root.GetComponentsInChildren(false, components);
            foreach (var component in components)
            {
                if (!component || !component.isActiveAndEnabled)
                    continue;
                if (component is Interactable item && item.IsSpawned)
                    items.Add(new InteractableSnapshot(item.GetInstanceID(), item.GetType().Name, item.transform.position));

                var location = component switch
                {
                    CageSpawn spawn => spawn.Location,
                    TeleportTube tube when tube.IsSpawned && !tube.IsNestTeleporter => tube.MyLocation,
                    SinkOverflow sink => sink.Location,
                    EmergencyInteractable alarm => alarm.Location,
                    _ => Location.None
                };
                if (location is not (Location.None or Location.Multiple))
                    places.Add(new LandmarkSnapshot(component.GetInstanceID(), component.GetType().Name, location, component.transform.position));
            }
        }
        places.Sort((a, b) => a.Id.CompareTo(b.Id));
        items.Sort((a, b) => a.Id.CompareTo(b.Id));
        Landmarks = places.AsReadOnly();
        Interactables = items.AsReadOnly();
    }

    internal bool SameAs(MapSnapshot other) => other != null && RoundId == other.RoundId &&
        Level == other.Level && SceneName == other.SceneName && CageLocation == other.CageLocation &&
        Goals.SequenceEqual(other.Goals) && Landmarks.SequenceEqual(other.Landmarks) &&
        Interactables.SequenceEqual(other.Interactables);
}
