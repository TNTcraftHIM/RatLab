using UnityEngine;

namespace RatLab.Advanced;

internal static class OvenPair
{
    internal static MicrowaveTimerInteractable[] Find()
    {
        if (GameManager.instance.CurrentLevel.Id != LevelId.Restaurant)
            return System.Array.Empty<MicrowaveTimerInteractable>();

        var ovens = Object.FindObjectsByType<MicrowaveTimerInteractable>(FindObjectsSortMode.None);
        // 只认两台原件。后场对调或移到扩建后，世界坐标顺序不再表示厨房和库房。
        // 客机进场时若尚未找齐，返回 null 让侦察下一次继续扫描。
        if (ovens.Length != 2)
            return null;
        return (RootName(ovens[0]), RootName(ovens[1])) switch
        {
            ("Microwave", "Microwave (1)") => ovens,
            ("Microwave (1)", "Microwave") => new[] { ovens[1], ovens[0] },
            _ => null
        };
    }

    private static string RootName(MicrowaveTimerInteractable oven)
    {
        var root = oven.transform;
        while (root.parent)
            root = root.parent;
        return root.name;
    }

    internal static bool Ready(MicrowaveTimerInteractable[] ovens) =>
        ovens is { Length: 2 } && Available(ovens[0]) && Available(ovens[1]);

    private static bool Available(MicrowaveTimerInteractable oven) =>
        oven && oven.IsSpawned && oven.MicrowaveDoor && oven.MicrowaveDoor.IsSpawned;

    internal static bool Running(MicrowaveTimerInteractable oven) =>
        OvenGoal.Running(oven.IsOnVar.Value, oven.MicrowaveDoor.IsOpenVar.Value);
}
