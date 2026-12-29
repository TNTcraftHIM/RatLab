using System;
using RatLab.Advanced;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

internal static class ExileLab
{
    private static string _result;
    private static float _landed;

    internal static RopeRound Game { get; private set; }
    internal static RopePace Pace { get; private set; } = RopePace.Fast;
    internal static Vector3 Origin => ExileRound.Origin;
    internal static float Remaining => ExileRound.Remaining;
    internal static RatController Rat => ExileRound.Rat;
    internal static bool Running => Game != null && Room.Trial == ChefTrial.Exile && ExileRound.Running;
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
        null => Room.Lessons.Format("exile.run", Game.Resolved + (WaitingForRope ? 1 : 0),
            RopeRound.Count, Game.Misses, RopeRound.Limit, Difficulty),
        _ => Room.Lessons.Format(_result, Mathf.RoundToInt(Rat.HungerAmountVar.Value * 100f))
    };

    internal static string Hint => WaitingForRope && Game.Resolved == 0
        ? Room.Lessons.Prompt("exile.move", PracticeHud.JumpKey)
        : "";
    internal static string Controls => Room.Lessons[WaitingForRope ? "exile.controls" : "exile.difficulty"];

    internal static void Start()
    {
        _result = null;
        _landed = 0f;
        int seed = Environment.TickCount;
        Game = new RopeRound(seed, Pace);
        Room.Trace($"Rope seed={seed} pace={Pace}");
        // 让厨师练习的随机出生点不影响影子和回场站位。
        Exercises.Mice[0].TeleportTo(new Vector3(-3f, .125f, -8.5f), Quaternion.identity);
        Physics.SyncTransforms();
        ExileRound.Start(ChefTrial.Exile);
        ExileStage.Build(Rat, Game);
    }

    internal static void Assist(Key key)
    {
        if (key == Key.T)
        {
            Pace = Pace switch
            {
                RopePace.Normal => RopePace.Fast,
                RopePace.Fast => RopePace.Extreme,
                _ => RopePace.Normal
            };
            Room.StartTrial(ChefTrial.Exile);
        }
        else if (key == Key.G)
            Leave();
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
            Return(Game.Won ? "exile.home" : "exile.lava");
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
