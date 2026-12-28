using RatLab.API;

namespace RatLab.Advanced;

/// <summary>房主决定追猎时段和实时关押数。脚印和循迹方向只在这位厨师的本机计算。</summary>
internal static class Hunt
{
    private static ChefController _chef;
    public static double Until { get; private set; }
    public static byte Tier { get; private set; }
    public static bool OnTrail { get; private set; }

    public static bool Begin(ChefController chef)
    {
        if (!chef || chef.IsHoldingItem || !chef.IsServer || Until > 0)
            return false;
        _chef = chef;
        Until = chef.NetworkManager.ServerTime.Time + Tuning.Current.HuntSeconds;
        Tier = Count(GameManager.instance);
        return true;
    }

    private static byte Count(GameManager game)
    {
        byte count = 0;
        if (game.RatCage)
            foreach (var rat in game.RatControllers)
                if (RatStatus.CurrentBody(rat, true) && rat.RatStateVar.Value != RatController.RatState.Dead &&
                    !Shepherd.IsMole(Plugin.Seat(rat)) && rat.IsInCage() && ++count == HuntRules.MaxRats)
                    break;
        return count;
    }

    public static bool Tick()
    {
        if (Until <= 0)
            return false;
        if (!_chef || !_chef.IsSpawned || _chef.NetworkManager.ServerTime.Time >= Until ||
            Round.ControlledPlayer(Plugin.Seat(_chef)) != _chef)
        {
            Reset();
            return true;
        }
        var game = GameManager.instance;
        byte last = Tier;
        Tier = Count(game);
        if (Tier > 0 && !game.InTestModeVar.Value && game.HungerTimeVar.Value > 0)
        {
            float spent = UnityEngine.Time.deltaTime / game.HungerTimeVar.Value;
            foreach (var rat in game.RatControllers)
                if (RatStatus.CurrentBody(rat, true) && !rat.IsInCage() && !Shepherd.IsMole(Plugin.Seat(rat)) &&
                    rat.RatStateVar.Value != RatController.RatState.Dead && rat.HungerAmountVar.Value > 0)
                    rat.HungerAmountVar.Value = HuntRules.Spend(rat.HungerAmountVar.Value, spent, Tier);
        }
        return last != Tier;
    }

    public static void Write(ref Frame frame)
    {
        frame.HuntUntil = Until;
        frame.HuntTier = Tier;
    }

    public static void Draw(ChefController chef, in Frame frame)
    {
        if (!chef || frame.Style != ChefStyle.Hunter || frame.Job != Job.Chef ||
            frame.Actor != chef.NetworkObjectId)
        {
            if (OnTrail || _view)
                ClearView();
            return;
        }
        _view = true;
        bool active = frame.HuntUntil > chef.NetworkManager.ServerTime.Time;
        OnTrail = TrailView.Tick(chef, active, HuntRules.TrackSeconds(frame.HuntTier)) && !chef.IsHoldingItem;
    }

    private static bool _view;

    public static int Boost(ChefController chef) =>
        OnTrail && LocalView.TryGetState(chef, out var frame) && frame.Style == ChefStyle.Hunter &&
        frame.HuntUntil > chef.NetworkManager.ServerTime.Time ? HuntRules.Speed(frame.HuntTier) : 0;

    public static void SpendSprint(RatController rat, float before)
    {
        if (!rat.IsOwner || !rat.IsControlled || !LocalView.TryGetState(rat, out var frame) ||
            frame.HuntTier == 0 || frame.HuntUntil <= rat.NetworkManager.ServerTime.Time ||
            frame.Job == Job.Mole || rat.IsInCage() || rat.IsHeldByChef)
            return;
        float left = rat.SprintAmountVar.Value;
        if (left < before)
            rat.SprintAmountVar.Value = HuntRules.Spend(left, before - left, frame.HuntTier);
    }

    public static void ClearView()
    {
        OnTrail = _view = false;
        TrailView.Reset();
    }

    public static void Reset()
    {
        _chef = null;
        Tier = 0;
        Until = 0;
        ClearView();
    }
}
