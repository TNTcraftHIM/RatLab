using System.Linq;
using RatLab.Advanced;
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
#if RATLAB_TEST_ROOM
            return ChallengeTour.BranchLesson();
#else
            var chef = Exercises.Chef.IsControlled;
            var bell = RoomStations.Bell.IsCompleted;
            var basin = RoomStations.Sink.IsCompleted;
            string goal = chef ? Room.Lessons["branch.catch"] :
                bell && basin ? Room.Lessons["branch.done"] :
                bell ? Room.Lessons["branch.fill"] : basin ? Room.Lessons["branch.ring"] : Room.Lessons["branch.both"];
            return (goal, Room.Lessons.Format("branch.controls", Room.Lessons[_valve ? "map.sink" : "branch.bell"],
                Room.Lessons[chef ? "map.rat" : "map.chef"]));
#endif
        }
    }

    public static void Start()
    {
        Plan = _custom ?? RoomPlan.Generate(_seed);
        _seed = Plan.Seed;
        _valve = false;
        RoomsGeometry.Build(Plan);
        RoomStations.Place(Plan);
#if RATLAB_TEST_ROOM
        ChallengeTour.BeginBranch();
#endif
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
        Exercises.PlaceChef(RoomProps.ChefSpawn + Vector3.up * (feet + .04f), Vector3.left, 0);
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
        Room.Trace($"分店 #{Plan.Seed} {Plan.LayoutName} · 铃 {Plan.Bell} 水槽 {Plan.Valve}");
    }

    public static bool LoadDrawing(string name = "Practice", bool fallback = false)
    {
        var args = System.Environment.GetCommandLineArgs();
        int index = System.Array.IndexOf(args, "-ratlab-library");
        string root = index >= 0 && index + 1 < args.Length ? args[index + 1] : BepInEx.Paths.GameRootPath;
        if (!RoomTemplates.TryLoad(_seed, name, out var plan, out var error, root))
        {
            Room.Trace("未载入手绘地图 · " + error);
            // 直达入口没有旧课。先完成回退，防止课程初始化清掉新消息。
            if (fallback)
            {
                ForgetDrawing();
                Room.Select(Course.Branch);
            }
            var screen = GameCanvas.instance ? GameCanvas.instance.GetScreen<GameScreen>() : null;
            if (screen)
                HudArt.Notice(screen, Room.Lessons[fallback ? "branch.fallback" : "branch.missing"], 4f);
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
            Exercises.PlaceChef(cell + Vector3.up * (cc.height * .5f - cc.center.y + .04f),
                _valve ? Vector3.back : Vector3.forward, _valve ? 12 : 42);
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
#if RATLAB_TEST_ROOM
        ChallengeTour.End();
#else
        ResetStations();
#endif
        RoomProps.Restore();
        RoomStations.Restore();
        RoomsGeometry.Clear();
    }
}
