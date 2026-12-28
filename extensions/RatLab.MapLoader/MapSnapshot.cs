using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RatLab.MapLoader;

/// <summary>一次采样的只读值。组件 ID 只供本机当局比较，坐标为采样时的世界坐标。</summary>
public sealed class MapSnapshot
{
    public int RoundId { get; }
    public LevelId Level { get; }
    public string SceneName { get; }
    public Location CageLocation { get; }
    public IReadOnlyList<(GameGoal Goal, Location Location)> Goals { get; }
    public IReadOnlyList<(int Id, string Type, Location Location, Vector3 Position)> Landmarks { get; }
    public IReadOnlyList<(int Id, string Type, Vector3 Position)> Interactables { get; }

    internal MapSnapshot(GameManager game, Scene scene, int roundId)
    {
        RoundId = roundId;
        Level = game.CurrentLevel.Id;
        SceneName = scene.name;
        CageLocation = game.RatCage ? game.RatCage.LocationVar.Value : Location.None;

        // GetCurrentGoals 会清空原版共享列表。只复制已揭晓的两项，并沿用游戏当前的地点提示。
        var goals = new List<(GameGoal, Location)>(2);
        var chosen = game.ChosenGoals;
        for (int i = 0; i < chosen.Count && goals.Count < 2; i++)
        {
            var goal = (GameGoal)chosen[i];
            if (!game.GoalCompleted(goal))
                goals.Add((goal, goal.GetGoalLocation()));
        }
        Goals = goals.AsReadOnly();

        var places = new List<(int Id, string, Location, Vector3)>();
        var items = new List<(int Id, string, Vector3)>();
        var components = new List<MonoBehaviour>();
        foreach (var root in scene.GetRootGameObjects())
        {
            root.GetComponentsInChildren(false, components);
            foreach (var component in components)
            {
                if (!component || !component.isActiveAndEnabled)
                    continue;
                if (component is Interactable item && item.IsSpawned)
                    items.Add((item.GetInstanceID(), item.GetType().Name, item.transform.position));

                var location = component switch
                {
                    CageSpawn spawn => spawn.Location,
                    TeleportTube tube when tube.IsSpawned && !tube.IsNestTeleporter => tube.MyLocation,
                    SinkOverflow sink => sink.Location,
                    EmergencyInteractable alarm => alarm.Location,
                    _ => Location.None
                };
                if (location is not (Location.None or Location.Multiple))
                    places.Add((component.GetInstanceID(), component.GetType().Name, location, component.transform.position));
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
