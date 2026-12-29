using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

internal static class ExileLab
{
    private const float MissCost = .20f;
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
    // 普通档在绳子越过脚下时预告下一根，和炉口的信号同步。
    internal static string Hint => Room.Lessons[Pace switch
    {
        _ when !WaitingForRope => "exile.again",
        RopePace.Normal when Game.Cue == RopeKind.Low => "exile.low",
        RopePace.Normal when Game.Cue == RopeKind.Medium => "exile.medium",
        RopePace.Normal => "exile.high",
        _ => "exile.judge"
    }];
    internal static string Controls => WaitingForRope
        ? Room.Lessons.Prompt("exile.move", PracticeHud.JumpKey)
        : Room.Lessons["exile.difficulty"];

    internal static void Start()
    {
        _result = null;
        _landed = 0f;
        int seed = Environment.TickCount;
        Game = new RopeRound(seed, Pace);
        Room.Trace($"Rope seed={seed} pace={Pace}");
        BanishCourse.Build(Game);
        // 让厨师练习的随机出生点不影响影子和回场站位。
        Exercises.Mice[0].TeleportTo(new Vector3(-3f, .125f, -8.5f), Quaternion.identity);
        Physics.SyncTransforms();
        ExileRound.Start(ChefTrial.Exile);
        var body = Rat.CharacterController;
        float height = body.transform.position.y - body.bounds.min.y + .02f;
        Rat.TeleportTo(BanishCourse.Spawn + Vector3.up * height, Quaternion.Euler(5f, 0f, 0f));
        Physics.SyncTransforms();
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
        var body = Rat.CharacterController;
        var bounds = body.bounds;
        float deck = BanishCourse.Spawn.y;
        int before = Game.Misses;
        Game.Tick(Time.deltaTime, bounds.min.y - deck, bounds.max.y - deck);
        if (Game.Misses > before)
            ExileRound.Spend((Game.Misses - before) * MissCost);
        BanishCourse.Draw(Game);

        // 最后一格先滑下木台。第三次被绊和实际落入熔岩相隔数个物理步。
        if (Game.Fell || Game.Won)
        {
            if (body.isGrounded && (!Game.Fell || bounds.min.y <= BanishCourse.LavaY + .04f))
                _landed += Time.deltaTime;
            if (_landed >= (Game.Fell ? .55f : .4f) || expired)
                Return(Game.Won ? "exile.home" : "exile.lava");
        }
        else if (expired)
            Leave();
    }

    internal static void Leave()
    {
        if (!WaitingForRope)
            return;
        ExileRound.Spend((RopeRound.Limit - Game.Misses) * MissCost);
        Return("exile.leave");
    }

    private static void Return(string result)
    {
        _result = result;
        ExileRound.Return(Game.Won);
        BanishCourse.Clear();
    }

    internal static void End()
    {
        Game = null;
        BanishCourse.Clear();
        ExileRound.End();
        _result = null;
    }
}
