using RatLab.Practice;
using UnityEngine;

namespace RatLab.Advanced;

// 练习可以切换两人的视角。只在当前控制鼠时取底牌，换回厨师不再保留编号。
internal static partial class BowlHud
{
    internal static void Draw()
    {
        var game = GameManager.instance;
        if (!BowlRound.Enabled || !Room.Ready || !game || PracticeHub.Open || PracticeFocus.Blocked)
        {
            Hide();
            return;
        }
        var chef = BowlRound.Chef;
        var viewer = game.GetControlledPlayerController();
        bool rat = viewer && viewer == BowlRound.Rat && viewer.IsControlled;
        if (!chef || !chef.IsSpawned || !viewer || !viewer.IsSpawned ||
            (rat ? chef.IsControlled : viewer != chef || !chef.IsControlled))
        {
            Hide();
            return;
        }
        double now = game.NetworkManager.ServerTime.Time;
        var retry = Room.Lessons["retry"];
        if (BowlRound.Step is { } step && (BowlRound.Active || now < BowlRound.ResultUntil))
        {
            double until = BowlRound.Active ? BowlRound.Until : BowlRound.ResultUntil;
            string note = !BowlRound.Active ? retry : rat && step is GambleResult.Pending or GambleResult.Chasing
                ? PracticeHud.Copy["gambler.chef"] : "";
            Present(step, rat ? BowlRound.Rat : null, rat && step == GambleResult.Pending ? BowlRound.Answer : 0,
                until - now, note: note);
            return;
        }

        string action, hint = retry;
        if (chef.IsHoldingItem)
            action = PracticeHud.Copy.Prompt("chef.drop", HudArt.Binding("Interact_Use"));
        else if (LocalView.TryGetState(chef, out var state) && state.Wait > 0)
            action = NativeHud.Text.Format("meter.cooldown", Mathf.CeilToInt(state.Wait));
        else
        {
            action = Room.Lessons.Prompt("bowl.start", HudArt.Binding("Sprint"));
            hint = Room.Lessons["bowl.peek"];
        }
        Present(null, null, 0, double.PositiveInfinity, action, hint);
    }
}
