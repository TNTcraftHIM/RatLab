using System.Collections.Generic;
using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>房主决定追猎时段和实时关押数。脚印和循迹方向只在这位厨师的本机计算。</summary>
internal static class Hunt
{
    private static readonly List<RatController> Drain = new();
    private static ChefController _chef;
    public static double Until { get; private set; }
    public static byte Tier { get; private set; }
    public static bool OnTrail { get; private set; }
    internal static bool Analyzed { get; private set; }
    internal static bool CanAnalyze => _offer.Source.Body;
    private static ChefController _viewer;
    private static (HuntSource Source, double Until, int Since) _offer;
    private static int? _useFrame;
    private static (uint Epoch, double Until) _used;
    private static HuntSource _source;
    private static AlertMessageElement _marker;
    private static double _started, _expires;
    private static int _next;

    public static bool Begin(ChefController chef, float seconds)
    {
        if (!chef || chef.IsHoldingItem || !chef.IsServer || Until > 0)
            return false;
        _chef = chef;
        Until = chef.NetworkManager.ServerTime.Time + seconds;
        Tier = Count(GameManager.instance);
        return true;
    }

    private static byte Count(GameManager game, List<RatController> drain = null)
    {
        byte count = 0;
        if (game.RatCage)
            foreach (var rat in game.RatControllers)
            {
                if (!RatStatus.CurrentBody(rat, true) || rat.RatStateVar.Value == RatController.RatState.Dead ||
                    Shepherd.IsMole(Plugin.Seat(rat)))
                    continue;
                if (rat.IsInCage())
                {
                    if (count < HuntRules.MaxRats)
                        count++;
                    if (count == HuntRules.MaxRats && drain == null)
                        break;
                }
                else if (drain != null && rat.HungerAmountVar.Value > 0)
                    drain.Add(rat);
            }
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
        bool drain = game.RatCage && !game.InTestModeVar.Value && game.HungerTimeVar.Value > 0;
        Drain.Clear();
        Tier = Count(game, drain ? Drain : null);
        if (Tier > 0 && Drain.Count > 0)
        {
            float spent = Time.deltaTime / game.HungerTimeVar.Value;
            int pressure = Hunter.PressurePerRat;
            for (int i = 0; i < Drain.Count; i++)
            {
                var rat = Drain[i];
                rat.HungerAmountVar.Value = HuntRules.Spend(rat.HungerAmountVar.Value, spent, Tier, pressure);
            }
        }
        Drain.Clear();
        return last != Tier;
    }

    public static void Write(ref Frame frame)
    {
        frame.HuntUntil = Until;
        // 未发动时只给追猎者本人预览。用同一套关押判定，不写正在追猎的档位或消耗。
        frame.HuntTier = Until == 0 && frame.Job == Job.Chef && frame.Style == ChefStyle.Hunter
            ? Count(GameManager.instance) : Tier;
    }

    // 等原版选完交互目标才读使用键。只接受已显示过提示的印，绝不修改原版候选。
    internal static void Interact(ChefController chef)
    {
        if (_viewer != chef || !CanAnalyze)
            return;
        if (!LocalView.CanInspectTrail(chef))
        {
            _offer = default;
            return;
        }
        if (_offer.Since != Time.frameCount && InputController.instance.GetInteractionStartTriggered(InteractionKey.Use))
            _useFrame = Time.frameCount;
    }

    public static void Draw(ChefController chef, in Frame frame)
    {
        var previous = _offer;
        _offer = default;
        int? use = _useFrame;
        _useFrame = null;
        if (!chef || !chef.IsSpawned || !chef.IsOwner || !chef.IsControlled || chef.IsBotVar.Value ||
            frame.Style != ChefStyle.Hunter || frame.Job != Job.Chef || frame.Actor != chef.NetworkObjectId)
        {
            if (_viewer is not null)
                ClearView();
            return;
        }

        double now = chef.NetworkManager.ServerTime.Time;
        bool active = frame.HuntUntil > now;
        Analyzed = active && _used == (Session.Epoch, frame.HuntUntil);
        if (!Analyzed || _viewer != chef)
            StopReports();
        _viewer = chef;
        OnTrail = TrailView.Tick(chef, active, HuntRules.TrackSeconds(frame.HuntTier)) && !chef.IsHoldingItem;
        if (!active)
            return;

        var rat = TrailView.Aimed;
        if (!Analyzed && rat && LocalView.CanInspectTrail(chef) && HuntSource.Detectable(rat))
        {
            // 厨师和插件的 LateUpdate 谁先执行都可。只在下一次绘制复核原身体，不把按键转给别的鼠。
            if (previous.Until != frame.HuntUntil || previous.Source.Body != rat || !previous.Source.Current)
            {
                var source = new HuntSource(rat);
                if (source.Current)
                    _offer = (source, frame.HuntUntil, Time.frameCount);
            }
            else if (Time.frameCount - use is 0 or 1)
            {
                _source = previous.Source;
                _used = (Session.Epoch, frame.HuntUntil);
                Analyzed = true;
                _started = now;
                _next = 0;
                NativeHud.AnalysisStarted();
            }
            else
                _offer = previous;
        }
        if (_source.Body is not null)
            Report(now, frame.HuntUntil);
    }

    private static void Report(double now, double huntUntil)
    {
        if (!_source.Current || (_next == TrailRules.ReportCount && now >= _expires))
        {
            StopReports();
            return;
        }
        if (_marker && now >= _expires)
            ClearMarker();
        if (!TrailRules.TryReport(_started, now, huntUntil, Hunter.ReportInterval, Hunter.MarkerSeconds, ref _next, out double until))
            return;

        // 暂时躲藏或钻管道只跳过这一拍。每次只取一次物理身体的位置，之后不随鼠移动。
        var rat = _source.Body;
        if (!HuntSource.Detectable(rat))
            return;
        // 新报点替换仍在显示的旧点。漏报时旧点仍按原截止时间消失。
        if (_marker)
            ClearMarker();
        _expires = until;
        var point = rat.CharacterController.transform.position;
        _marker = NativeHud.HuntMarker(new Cast
        {
            Actor = _source.Actor,
            Start = until,
            X = point.x,
            Y = point.y,
            Z = point.z
        });
    }

    private static void ClearMarker()
    {
        HudArt.DestroyOwned(_marker);
        _marker = null;
    }

    private static void StopReports()
    {
        _source = default;
        ClearMarker();
    }

    public static int Boost(ChefController chef) =>
        OnTrail && LocalView.TryGetState(chef, out var frame) && frame.Style == ChefStyle.Hunter &&
        frame.HuntUntil > chef.NetworkManager.ServerTime.Time ? HuntRules.Speed(frame.HuntTier, Hunter.BaseSpeed) : 0;

    public static void SpendSprint(RatController rat, float before)
    {
        float left = rat.SprintAmountVar.Value;
        if (left >= before || !rat.IsOwner || !rat.IsControlled || !LocalView.TryGetState(rat, out var frame) ||
            rat.IsHeldByChef)
            return;
        // 追猎只加耗笼外目标，伤势跟随本人。两者共用原版这一步的实际支出。
        bool injured = frame.TrapMeters > 0;
        int tier = frame.HuntTier > 0 && frame.HuntUntil > rat.NetworkManager.ServerTime.Time &&
            frame.Job != Job.Mole && !rat.IsInCage() ? frame.HuntTier : 0;
        if (injured || tier > 0)
            rat.SprintAmountVar.Value = HuntRules.Spend(left, before - left, tier,
                tier > 0 ? Hunter.PressurePerRat : 0, injured);
    }

    public static void ClearView()
    {
        // 客机短暂丢失个人帧后可能又收到同一次追猎。撤掉画面和后续报点，保留已用记录。
        OnTrail = Analyzed = false;
        _viewer = null;
        _offer = default;
        _useFrame = null;
        StopReports();
        TrailView.Reset();
    }

    public static void Reset()
    {
        _chef = null;
        Tier = 0;
        Until = 0;
        _used = default;
        Drain.Clear();
        ClearView();
    }
}
