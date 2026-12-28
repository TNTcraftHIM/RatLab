using System.Linq;
using RatLab.Rooms;
using UnityEngine;

namespace RatLab.Practice;

/// <summary>单人课程只管布置陪练与镜头。场景、原生任务和网络道具与联机分店共用。</summary>
internal static class BranchLab
{
    private static int _seed = 130;
    private static bool _valve;
    private static RoomPlan _custom;
    public static RoomPlan Plan { get; private set; }
    public static bool ShowMap = true;
    public static (string Goal, string Hint) Lesson
    {
        get
        {
            var chef = Exercises.Chef.IsControlled;
            var bell = RoomStations.Bell.IsCompleted;
            var basin = RoomStations.Sink.IsCompleted;
            string goal = chef ? "抓住陪练鼠，送到笼子里" :
                bell && basin ? "两项完成！按 G 换一家分店" :
                bell ? "打开水龙头，等水漫出来" : basin ? "跳上小桌，按响服务铃" : "按响服务铃，让水槽漫出来";
            return (goal, $"G 换图    T 到{(_valve ? "水槽" : "铃旁")}    V 切到{(chef ? "老鼠" : "厨师")}");
        }
    }

    public static void Start()
    {
        Plan = _custom ?? RoomPlan.Generate(_seed);
        _seed = Plan.Seed;
        _valve = false;
        RoomsGeometry.Build(Plan);
        RoomStations.Place(Plan);
        ResetStations();
        RoomProps.Place();

        var mouse = RoomProps.RatSpawn;
        var edge = Plan.Edges.First(e => e.Kind == RoomKind.Open && (e.A == RoomPlan.Nest || e.B == RoomPlan.Nest));
        var face = RoomProps.Cell(edge.A == RoomPlan.Nest ? edge.B : edge.A) - mouse;
        var rats = Exercises.Mice;
        rats[0].TeleportTo(mouse + Vector3.up * .125f, Quaternion.LookRotation(face));
        for (int i = 1; i < rats.Length; i++)
        {
            var spot = RoomProps.Cell(RoomPlan.Food[i - 1]) + new Vector3(-.76f, .125f, -.73f);
            rats[i].TeleportTo(spot, Quaternion.LookRotation(Vector3.right));
        }
        var chef = Exercises.Chef;
        float feet = chef.CharacterController.height * .5f - chef.CharacterController.center.y;
        chef.TeleportTo(RoomProps.ChefSpawn + Vector3.up * (feet + .04f), Quaternion.LookRotation(Vector3.left));
        chef.CameraPositionTransform.localRotation = Quaternion.identity;
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
        Room.Trace($"分店 #{Plan.Seed} {Plan.LayoutName} · 铃 {Plan.Bell} 水槽 {Plan.Valve}");
    }

    public static bool LoadDrawing()
    {
        var args = System.Environment.GetCommandLineArgs();
        int index = System.Array.IndexOf(args, "-ratlab-library");
        string root = index >= 0 && index + 1 < args.Length ? args[index + 1] : BepInEx.Paths.GameRootPath;
        if (!RoomTemplates.TryLoad(_seed, "Practice", out var plan, out var error, root))
        {
            Room.Trace("未载入手绘地图 · " + error);
            Room.Toast("请检查 Layouts/Practice.room，原地图已保留");
            return false;
        }
        _custom = plan;
        Room.Select(Course.Branch);
        return Plan == plan;
    }

    public static void ForgetDrawing() => _custom = null;

    public static void Next()
    {
        ForgetDrawing();
        var next = RoomPlan.Generate(Room.HasArg("-ratlab-verify") ? _seed + 1 : Random.Range(1, 9999));
        _seed = next.Seed == _seed ? (_seed == 130 ? 12 : 130) : next.Seed;
        Room.Select(Course.Branch);
    }

    public static void Focus()
    {
        var rat = Exercises.Mice[0];
        var chef = Exercises.Chef;
        var cell = RoomProps.Cell(_valve ? Plan.Valve : Plan.Bell);
        if (chef.IsControlled)
        {
            var cc = chef.CharacterController;
            chef.TeleportTo(cell + Vector3.up * (cc.height * .5f - cc.center.y + .04f),
                Quaternion.LookRotation(_valve ? Vector3.back : Vector3.forward));
            chef.CameraPositionTransform.localEulerAngles = Vector3.right * (_valve ? 12 : 42);
        }
        else if (!rat.IsHeldByChef && !rat.IsInCage())
        {
            var feet = cell + (_valve ? new Vector3(.04f, 1.3994f, -1.45f) : new Vector3(0, .5102f, .78f));
            var target = cell + (_valve ? new Vector3(.30f, 1.49f, -1.44f) : new Vector3(0, .58f, 1.025f));
            rat.TeleportTo(feet + Vector3.up * .125f, Quaternion.LookRotation(target - feet - Vector3.up * .2f));
        }
        else
            return;
        _valve = !_valve;
        GameCamera.instance.HardsetPosition();
    }

    public static void SwitchSide() => Exercises.SwitchSide();

    private static void ResetStations()
    {
        var bell = RoomStations.Bell;
        if (bell && bell.IsSpawned && bell.IsServer)
        {
            bell.RingTimesVar.Value = 0;
            bell.LastRingTimeVar.Value = 0f;
            bell.CompletedBy = null;
        }
        var sink = RoomStations.Sink;
        if (sink && sink.IsSpawned && sink.IsServer)
        {
            sink.IsOpenVar.Value = sink.IsOverflownVar.Value = false;
            sink.FillAmountVar.Value = 0f;
            sink.CompletedBy = null;
        }
    }

    public static void End()
    {
        Plan = null;
        BranchMap.Clear();
        ResetStations();
        RoomProps.Restore();
        RoomStations.Restore();
        RoomsGeometry.Clear();
    }
}
