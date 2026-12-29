using System;
using RatLab.Advanced;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

internal static class OrdersLab
{
    private static bool _memory = true;

    internal static OrdersRound Game { get; private set; }
    internal static bool Running => Game != null && ExileRound.Running;
    internal static bool Won => Game?.Won == true;
    internal static RatController Rat => ExileRound.Rat;
    internal static Vector3 Origin => ExileRound.Origin;
    internal static float Remaining => ExileRound.Remaining;
    internal static float Now => ExileRound.Seconds - Remaining;

    internal static string Goal => Game.Ended
        ? Room.Lessons.Format(Won ? "orders.win" : Game.TimedOut ? "orders.timeout" : "orders.fail",
            Mathf.RoundToInt(Rat.HungerAmountVar.Value * 100f))
        : Room.Lessons.Format(_memory ? "orders.memory" : "orders.tempo", Game.Errors, OrdersRound.Limit);
    internal static string Hint => Room.Lessons[!Running ? "orders.again" : _memory ? "orders.remember" : "orders.follow"];
    internal static string Controls => Running ? Room.Lessons["orders.keys"] : string.Empty;

    internal static void Start()
    {
        ExileRound.Start(ChefTrial.Orders);
        ExileStage.Build(Rat, null);
        OrdersInput.Bind(InputController.instance);
        int seed = Environment.TickCount;
        Game = new OrdersRound(_memory, seed, 0f);
        Room.Trace($"Orders memory={_memory} seed={seed} move={string.Join("/", OrdersInput.Labels)}");
    }

    internal static void Assist(Key key)
    {
        if (key != Key.G)
            return;
        _memory = !_memory;
        Room.StartTrial(ChefTrial.Orders);
    }

    internal static void Tick()
    {
        if (!Running)
            return;
        int before = Game.Errors;
        // 总时限优先，同一帧不再判漏拍或错键。
        if (ExileRound.Tick())
            Game.Timeout();
        else
        {
            var (pressed, held) = OrdersInput.ReadMove(InputController.instance);
            Game.Tick(Now, pressed, held);
        }
        if (Game.Errors > before)
            ExileRound.Spend(Game.Errors - before);
        if (!Game.Ended)
            return;
        ExileStage.Clear();
        ExileRound.Return(Won);
    }

    internal static void Draw()
    {
        if (Running)
            OrdersView.Draw(Game, Now, OrdersInput.Labels, Remaining, PracticeHud.MenuVisible ? 720f : 0f,
                showMistakes: PracticeHud.Hidden);
        else
            Hide();
    }

    internal static void Hide() => OrdersView.Hide();

    internal static void End()
    {
        Game = null;
        ExileStage.Clear();
        ExileRound.End();
    }
}
