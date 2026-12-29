using System;
using UnityEngine;

namespace RatLab.Advanced;

// 只在被放逐的鼠本人端运行。房主负责截止时间、扣饱食度和通知回场。
internal static class ExileCourse
{
    internal static RopeRound Rope { get; private set; }
    internal static OrdersRound Orders { get; private set; }
    internal static string[] Labels => OrdersInput.Labels;
    internal static float Now { get; private set; }
    internal static float Remaining => ExileState.Seconds - Now;
    private static RatController _rat;
    private static double _until;
    private static float _landed;

    internal static bool Begin(RatController rat, ExileState state)
    {
        if (!rat || !rat.IsOwner || rat.NetworkObjectId != state.Rat || !InputController.instance ||
            state.Kind is not (ExileKind.Rope or ExileKind.Order))
            return false;

        try
        {
            _rat = rat;
            _until = state.Until;
            int seed = unchecked((int)state.Seed);
            if (state.Kind == ExileKind.Rope)
                Rope = new RopeRound(seed, gap: true);
            else
                OrdersInput.Bind(InputController.instance);

            ExileStage.Build(rat, Rope);
            // 首帧迟到只缩短总时限，保留完整的第一张题面和第一根绳的准备时间。
            Now = Elapsed();
            if (Rope == null)
                Orders = new OrdersRound(state.Memory, seed, Now);
            return true;
        }
        catch (Exception error)
        {
            Clear();
            Debug.LogException(error);
            return false;
        }
    }

    private static float Elapsed() =>
        Mathf.Clamp(ExileState.Seconds - (float)(_until - _rat.NetworkManager.ServerTime.Time), Now, ExileState.Seconds);

    internal static (int Misses, bool Won, bool Fell) Tick()
    {
        float previous = Now;
        Now = Elapsed();
        if (Rope != null)
        {
            bool done = TickRope(Rope, _rat, Now - previous, ref _landed);
            ExileStage.Draw();
            return (Rope.Misses, done && Rope.Won, done && Rope.Fell);
        }

        var canvas = GameCanvas.instance;
        var (pressed, held) = canvas && !canvas.ShowLoadingScreen && canvas.CurrentScreen is GameScreen
            ? OrdersInput.ReadMove(InputController.instance) : (-1, true);
        // 总时限由房主结算一次。最后一帧不再把按错或漏拍另算一次。
        if (Remaining > 0f)
            Orders.Tick(Now, pressed, held);
        ExileStage.Draw();
        return (Orders.Errors, Orders.Won, Orders.Failed);
    }

    internal static bool TickRope(RopeRound game, RatController rat, float delta, ref float landed)
    {
        var body = rat.CharacterController;
        var bounds = body.bounds;
        float deck = ExileStage.Spawn.y;
        game.Tick(delta, bounds.min.y - deck, bounds.max.y - deck);
        if (!game.Fell && !game.Won)
            return false;

        // 第三次被绊后先滑下木台，等脚底真正落到熔岩再回场。
        if (body.isGrounded && (!game.Fell || bounds.min.y <= ExileStage.LavaY + .04f))
            landed += delta;
        return landed >= (game.Fell ? .55f : .4f);
    }

    internal static void Clear()
    {
        if (_rat is null)
            return;
        _rat = null;
        Rope = null;
        Orders = null;
        _until = Now = _landed = 0f;
        ExileStage.Clear();
    }
}
