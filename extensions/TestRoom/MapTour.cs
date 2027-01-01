using RatLab.Advanced;
using RatLab.API;
using RatLab.Rooms;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

// 选图和抽签由 TestCatalog 负责。漫游、换边和重开都跟随实际载入的布局。
internal static class MapTour
{
    private static readonly TextTable Copy = new(typeof(MapTour), "MapTour");
    internal static readonly PracticeEntry OriginalEntry = new("tour-original", ReorderLab.Original);
    internal static bool Original => ReorderLab.Choice == ReorderLab.Original;
    internal static bool Active => Original || ReorderLab.Requested && NativeReorder.Active;

    internal static void Retry() => Room.ChangeMap(Original ? OriginalEntry : PracticeCatalog.Current);

    private static string Effect(int layout) => layout switch
    {
        NativeStormCycle.Layout => "tour.storm",
        NativeFloodedBistro.Layout => "tour.flood",
        NativeUnfinishedDiner.Layout => "tour.switch",
        _ => null
    };

    internal static string EffectKey => Effect(NativeReorder.Layout);
    internal static string Label(string key) => Copy[key];
    internal static string Action(int layout) => Effect(layout) is string key
        ? Copy.Format("tour.effects", Copy["tour.hall"], Copy[key])
        : Copy.Format("tour.move", Copy["tour.hall"]);
    internal static string Controls(string title) => Copy.Format("tour.controls", title, Action(NativeReorder.Layout));

    internal static void Tick()
    {
        var input = InputController.instance;
        if (!input)
            return;
        if (input.GetKeyDown(Key.V))
            Room.Assist(Key.V);
        else if (input.GetKeyDown(Key.T))
            Room.Assist(Key.T);
        else if (input.GetKeyDown(Key.G))
            Room.Assist(Key.G);
    }

    internal static void Assist(Key key)
    {
        if (!Active || !Room.Ready || PracticeHub.Open)
            return;
        if (key == Key.V)
            ReorderLab.SwitchSide();
        else if (key == Key.T)
        {
            if (!VisitHall() && GameCanvas.instance.GetScreen<GameScreen>() is GameScreen screen && screen)
                HudArt.Notice(screen, Copy["tour.blocked"], 3f);
        }
        else if (key == Key.G)
        {
            if (NativeStormCycle.Active)
                NativeStormCycle.ToggleStorm();
            else if (NativeFloodedBistro.Active)
                NativeFloodedBistro.ToggleDepth();
            else if (NativeUnfinishedDiner.Active)
                NativeUnfinishedDiner.Seek(NativeUnfinishedDiner.Swap(NativeUnfinishedDiner.Half), hold: false);
        }
    }

    // 沿用 FloodChecks 和 MirrorFigureChecks 的前厅落脚点。各图桌椅不同，先核对地面和本人的净空。
    private static readonly Vector3[] Views =
    {
        new(2.6f, 0f, 5.65f), new(12.3f, 0f, 3.2f), new(6.6f, 0f, 2.6f), new(8.03f, 0f, 2.4f)
    };

    private static bool VisitHall()
    {
        var player = GameManager.instance.GetControlledPlayerController();
        if (!player || !player.CanControlCharacter() || player.IsStuck || player.HeldObject ||
            player is not (RatController or ChefController) || player is ChefController chef && chef.HeldRat ||
            player is RatController mouse && (mouse.IsHeldByChef || mouse.IsInCage() || mouse.GetCurrentTeleport() ||
                mouse.IsStunnedOrDead() || mouse.EnteredObject))
            return false;

        var body = player.CharacterController;
        foreach (var spot in Views)
        {
            if (!Physics.Raycast(spot + Vector3.up * .4f, Vector3.down, out var floor, .5f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                Mathf.Abs(floor.point.y) > .05f || floor.normal.y < .8f)
                continue;
            var feet = floor.point;
            if (Physics.CheckCapsule(feet + Vector3.up * (body.radius + .04f),
                    feet + Vector3.up * (body.height - body.radius + .04f), body.radius,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                continue;

            // 与 ReorderChecks.ReorderPosition 的脚底偏移一致，换边时保留另一人的位置。
            var direction = new Vector3(8.03f, 0f, 4.75f) - spot;
            if (player is RatController rat)
                rat.TeleportTo(feet + Vector3.up * .125f, Quaternion.LookRotation(direction));
            else
                Exercises.PlaceChef(feet + Vector3.up * (body.height * .5f - body.center.y + .04f), direction, 8f);
            Physics.SyncTransforms();
            Exercises.SnapView();
            return true;
        }
        return false;
    }
}
