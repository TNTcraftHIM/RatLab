using System;
using RatLab.Advanced;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

internal static class ExileLab
{
    private static string _result;
    private static float _landed;
#if !RATLAB_TEST_ROOM
    private static bool _gap;
#endif

    internal static RopeRound Game { get; private set; }
    internal static RopePace Pace { get; private set; } = RopePace.Fast;
    internal static Vector3 Origin => ExileRound.Origin;
    internal static float Remaining => ExileRound.Remaining;
    internal static RatController Rat => ExileRound.Rat;
    internal static bool Running => Game != null && Room.Trial == ChefTrial.Exile && ExileRound.Running;
#if RATLAB_TEST_ROOM
    internal static bool CanSwitch => false;
#else
    internal static bool CanSwitch => Game != null && !Room.RandomExile;
#endif
    private static bool WaitingForRope => Running && !Game.Fell && Game.Resolved < RopeRound.Count;
    private static string Difficulty => Room.Lessons[Pace switch
    {
        RopePace.Normal => "exile.normal",
        RopePace.Fast => "exile.fast",
        _ => "exile.extreme"
    }];

    internal static string Goal => _result switch
    {
        null when Game.Fell && _landed > 0f => Room.Lessons["exile.falling"],
        null => Room.Lessons.Format(Game.Gap ? "exile.gap.run" : "exile.run", Game.Resolved + (WaitingForRope ? 1 : 0),
            RopeRound.Count, Game.Misses, RopeRound.Limit, Difficulty),
        _ => Room.Lessons.Format(_result, Mathf.RoundToInt(Rat.HungerAmountVar.Value * 100f))
    };

    internal static string Hint => WaitingForRope && Game.Resolved == 0
        ? Room.Lessons.Prompt(Game.Gap ? "exile.gap.move" : "exile.move", PracticeHud.JumpKey)
        : "";
#if RATLAB_TEST_ROOM
    internal static string Controls => WaitingForRope ? "G " + PracticeTools.Copy["forfeit"] : "R " + PracticeTools.Copy["retry"];
#else
    internal static string Controls => Room.Lessons[(Room.RandomExile, Game.Gap) switch
    {
        (true, _) => WaitingForRope ? "exile.mix.controls" : "exile.difficulty",
        (_, true) => WaitingForRope ? "exile.gap.controls" : "exile.gap.retry",
        _ => WaitingForRope ? "exile.controls" : "exile.retry"
    }];
#endif

    internal static void Start()
    {
        _result = null;
        _landed = 0f;
        int seed = Environment.TickCount;
#if RATLAB_TEST_ROOM
        // 鼠侧单练与正式 ExileCourse 同速、同样跳过两根绳之间的空隙。
        Game = new RopeRound(seed, gap: true);
#else
        // 随机放逐只抽原版跳绳，保留单独选课时的模式。
        Game = new RopeRound(seed, Pace, !Room.RandomExile && _gap);
#endif
        Room.Trace($"Rope seed={seed} pace={Pace} gap={Game.Gap}");
        // 让厨师练习的随机出生点不影响影子和回场站位。
        Exercises.Mice[0].TeleportTo(new Vector3(-3f, .125f, -8.5f), Quaternion.identity);
        Physics.SyncTransforms();
        ExileRound.Start(ChefTrial.Exile);
        ExileStage.Build(Rat, Game);
    }

    internal static void Assist(Key key)
    {
        if (key == Key.G)
            Leave();
#if !RATLAB_TEST_ROOM
        else if (key == Key.T)
        {
            Pace = Pace switch
            {
                RopePace.Normal => RopePace.Fast,
                RopePace.Fast => RopePace.Extreme,
                _ => RopePace.Normal
            };
            Room.StartTrial(ChefTrial.Exile);
        }
        else if (key == Key.Y && CanSwitch)
        {
            _gap = !Game.Gap;
            Room.StartTrial(ChefTrial.Exile);
        }
#endif
    }

    internal static void Tick()
    {
        if (!Running)
            return;

        bool expired = ExileRound.Tick();
        int before = Game.Misses;
        bool done = ExileCourse.TickRope(Game, Rat, Time.deltaTime, ref _landed);
        if (Game.Misses > before)
            ExileRound.Spend(Game.Misses - before);
        BanishCourse.Draw(Game);

        if (done || expired && (Game.Fell || Game.Won))
            Return(!Game.Won ? "exile.lava" : Game.Gap ? "exile.gap.home" : "exile.home");
        else if (expired)
            Leave();
    }

    internal static void Leave()
    {
        if (!WaitingForRope)
            return;
        ExileRound.Spend(RopeRound.Limit - Game.Misses);
        Return("exile.leave");
    }

    private static void Return(string result)
    {
        _result = result;
        ExileStage.Clear();
        ExileRound.Return(Game.Won);
    }

    internal static void End()
    {
        Game = null;
        ExileStage.Clear();
        ExileRound.End();
        _result = null;
    }
}
