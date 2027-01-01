using System.Linq;
using BepInEx;
using RatLab.MapLoader;
using UnityEngine;

namespace RatLab.MapNotes;

[BepInPlugin("ratlab.mapnotes", "Rat Lab Map Notes", Map.Version)]
[BepInDependency(Map.Id, Map.Version)]
public sealed class MapNotes : BaseUnityPlugin
{
    private int _round;

    private void Awake()
    {
        Debug.Log("[MapNotes] listening");
        Map.Changed += Observe;
        if (Map.Current != null)
            Observe(Map.Current);
    }

    private void OnDestroy() => Map.Changed -= Observe;

    private void Observe(MapSnapshot map)
    {
        if (map == null)
        {
            Debug.Log($"[MapNotes] cleared round={_round} empty={Map.Current == null}");
            return;
        }

        _round = map.RoundId;
        string goals = string.Join(",", map.Goals.Select(g => $"{g.Goal}@{g.Location}"));
        Debug.Log($"[MapNotes] snapshot round={_round} current={ReferenceEquals(map, Map.Current)} " +
            $"scene={map.SceneName} level={map.Level} cage={map.CageLocation} landmarks={map.Landmarks.Count} " +
            $"interactables={map.Interactables.Count} goals={map.Goals.Count} [{goals}]");
    }
}
