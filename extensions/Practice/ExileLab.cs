using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

internal static class ExileLab
{
    private const float MissCost = .20f;
    private static string _result;
    private static float _landed;
    private static bool _gap;

    internal static RopeRound Game { get; private set; }
    internal static RopePace Pace { get; private set; } = RopePace.Fast;
    internal static Vector3 Origin => ExileRound.Origin;
    internal static float Remaining => ExileRound.Remaining;
    internal static RatController Rat => ExileRound.Rat;
    internal static bool Running => Game != null && Room.Trial == ChefTrial.Exile && ExileRound.Running;
    internal static bool CanSwitch => Game != null && !Room.RandomExile;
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
    internal static string Controls => Room.Lessons[(Room.RandomExile, Game.Gap) switch
    {
        (true, _) => WaitingForRope ? "exile.mix.controls" : "exile.difficulty",
        (_, true) => WaitingForRope ? "exile.gap.controls" : "exile.gap.retry",
        _ => WaitingForRope ? "exile.controls" : "exile.retry"
    }];

    internal static void Start()
    {
        _result = null;
        _landed = 0f;
        int seed = Environment.TickCount;
        // 随机放逐只抽原版跳绳，保留单独选课时的模式。
        Game = new RopeRound(seed, Pace, !Room.RandomExile && _gap);
        Room.Trace($"Rope seed={seed} pace={Pace} gap={Game.Gap}");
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
        else if (key == Key.Y && CanSwitch)
        {
            _gap = !Game.Gap;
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
                Return(!Game.Won ? "exile.lava" : Game.Gap ? "exile.gap.home" : "exile.home");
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
