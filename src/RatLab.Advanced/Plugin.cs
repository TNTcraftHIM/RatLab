using System.Collections.Generic;
using BepInEx;
using HarmonyLib;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

[BepInPlugin(Id, "Rat Lab Roles & Tasks", Panel.Version)]
[BepInDependency(Panel.Id, Panel.Version)]
internal sealed class Plugin : BaseUnityPlugin, IRestaurantRules, IOpeningRoster
{
    private const string Id = "ratlab.advanced";
    private HostOptions _settings;
    private System.IDisposable _options;
    private List<System.IDisposable> _roles;
    private static float _nextFrame;
    private static uint _opened;
    internal static TarotOdds CardOdds { get; private set; } = TarotOdds.Default;
    internal static bool MovingCage { get; private set; }
    internal static bool TrapsEnabled { get; private set; }
#if RATLAB_TRIALS
    internal static bool PuzzleVariants { get; private set; }
#endif
    internal static int GoalLockSeconds { get; private set; }
    internal static bool Active => Round.Active && Session.Epoch != 0;
    internal static bool TaskKickEnabled => (Session.Features & TaskFeatures.TaskKick) != 0;
    internal static bool FastPoison => Session.Roles && (Session.Features & TaskFeatures.FastPoison) != 0;
    // 客机靠这一位知道能不能给鼠夹抹药。毒发秒数只有房主用，剩余时间随受伤通知下发。
    internal static bool PoisonTraps => Session.Roles && (Session.Features & TaskFeatures.PoisonTraps) != 0;
    internal static int PoisonSeconds { get; private set; } = PoisonClock.DefaultSeconds;
    private static bool CanUseRoles => Round.Active && Session.Roles;

    bool IOpeningRoster.Locked => Session.Epoch != 0;

    bool IRestaurantRules.AllowsLayoutChanges => GameManager.instance && GameManager.instance.IsHost &&
        _settings != null && ((!_settings.Requested && !_settings.Tasks) || Panel.MatchVersionIssue(Id, Panel.Version) == null);

    // 旧试验占用的低三位在正式对局中保留，不启用对应玩法。
    internal static TaskFeatures Features =>
#if RATLAB_TRIALS
        ServiceTask.Experimental ? Session.Features :
#endif
        Session.Features & (TaskFeatures.Phone | TaskFeatures.CageCheck | TaskFeatures.Paper);
    internal static bool TaskEnabled(TaskFeatures feature) =>
        feature != TaskFeatures.None && (Features & feature) == feature;

    // 练习房的多只陪练共享本机所有权，使用独立席位。联机以原生所有者为准。
    internal static ulong Seat(PlayerController player) => player.OwnerClientId;
    internal static bool Online(ulong seat) => GameManager.instance.NetworkManager.ConnectedClients.ContainsKey(seat);

    // 职业的状态当场变了，不等下一次定时广播。
    internal static void Refresh() => RefreshState(null);

    internal static void RefreshAfterPress(Role role, RatController rat) =>
        RefreshState(role == RoleRuntime.Of(Job.Scout) ? rat : null);

    internal static void RefreshHeld(RatController rat, NetworkBehaviourReference holder) => RefreshState(rat, holder);

    // 侦察开关和同一次抱持的挣扎进度只更新本人。换人、挣脱或定时刷新到点时仍发给全员。
    private static void RefreshState(RatController recipient, NetworkBehaviourReference? holder = null)
    {
        if (!CanUseRoles)
            return;
        if (Time.unscaledTime < _nextFrame && RatStatus.CurrentBody(recipient) &&
            (holder is not { } grip || grip.Equals(recipient.HeldByVar.Value) && recipient.IsHeldByChef))
            Session.Send(recipient.OwnerClientId, Jobs.State(recipient));
        else
            Broadcast(GameManager.instance);
    }

    private void Awake() => PluginPatches.Install(this, Id, Register, Unregister);

    private void Register()
    {
        Config.BindOptions(config => _settings = new HostOptions(config));
        RoleRuntime.Open(this);
        _roles = BuiltInRoles.Register(this);
        _options = Panel.RegisterOptions(Id, HostOptions.Text, "page.advanced", _settings.Draw, new[] { Words.Names, Words.Cards });
        Panel.Icons = RoleIcons.Find;
        Round.Started += StartMatch;
        Round.Started += StartSummary;
        Round.Ended += Session.EndHostMatch;
        Round.Ended += RoundSummary.End;
        Round.Taunted += OnTaunt;
#if NETSTANDARD2_1
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-ratlab-perf") >= 0)
            StartCoroutine(PerfMeter.Watch(Logger));
#endif
    }

    private void Unregister()
    {
        Round.Taunted -= OnTaunt;
        Round.Ended -= RoundSummary.End;
        Round.Ended -= Session.EndHostMatch;
        Round.Started -= StartSummary;
        Round.Started -= StartMatch;
        RoundSummary.Clear();
        Panel.Icons = null;
        _options?.Dispose();
        _roles?.ForEach(role => role.Dispose());
        RoleRuntime.Close();
    }

    private void OnDestroy()
    {
        var cleanup = new Cleanup();
        cleanup.Run(Unregister);
        cleanup.Run(() => Harmony.UnpatchID(Id));
        cleanup.Run(Session.Close);
        cleanup.Run(MoleResult.Clear);
        cleanup.Run(HudArt.ClearOutlinedMaterials);
        cleanup.Run(RoleIcons.Clear);
        cleanup.Finish();
    }

    // 切出窗口时输入设备可能会释放按键。这次松开不应施放正在瞄准的技能。
    private void OnApplicationFocus(bool focused)
    {
        if (!focused)
        {
            RoleRuntime.View.StopAim();
            CageSlipView.Reset();
        }
    }

    private void Update()
    {
        Session.Poll();
        byte choice = ChefChoice.Poll();
        if (choice != 0)
            Session.RequestChoice(choice);

        if (!Active)
            return;
        if (Session.Roles)
            CageSlip.Tick();
        bool changed = Session.Roles ? Jobs.Tick() : GoalLock.Tick() | ServiceTask.Tick();
        if (changed || Time.unscaledTime >= _nextFrame)
            Broadcast(GameManager.instance);
    }

    // 放逐者的圈亮着时，房主每个物理帧判一次谁沾到了圈。
    private void FixedUpdate()
    {
        if (CanUseRoles && Session.Epoch != 0 && Exile.Watch())
            Broadcast(GameManager.instance);
    }

    private void StartSummary(GameManager game) => RoundSummary.Start(game, Logger);

    private void StartMatch(GameManager game)
    {
        // 地图在 InitializeWorld 前已决定。协商失败时仍使用餐厅预设。
        bool replaced = Round.GoalsReplaced(preview: false);
        bool roles = !replaced && _settings.Requested;
        bool tasks = !replaced && _settings.Tasks;
        bool wanted = tasks || roles;
        string issue = wanted ? Panel.MatchVersionIssue(Id, Panel.Version) : null;
        var features = tasks && _settings.RandomPhone ? TaskFeatures.Phone : TaskFeatures.None;
        if (tasks && (_settings.AllowedGoals & GoalPool.Paper) != 0)
            features |= TaskFeatures.Paper;
        if (wanted && _settings.TaskKick)
            features |= TaskFeatures.TaskKick;
        if (roles && _settings.CageCheck)
            features |= TaskFeatures.CageCheck;
        if (roles && _settings.FastPoison)
            features |= TaskFeatures.FastPoison;
        if (roles && _settings.PoisonTraps)
            features |= TaskFeatures.PoisonTraps;
        int round = Round.Id;
        uint epoch = 0;
        try
        {
            // 即使回退原版也要让会话收尾，不能沿用上一局的身份或任务。
            if (!Session.BeginMatch(wanted && issue == null, roles, features))
            {
                if (issue != null)
                    Panel.Notify(HostOptions.Text.Format("match.incompatible", issue));
                return;
            }

            epoch = Session.Epoch;
            if (round != Round.Id || epoch == 0)
                return;

            // 纯任务局同样按开局实际控制的鼠数计时，包含没有抽到职业的鼠。
            var rats = new List<ulong>();
            var chefs = new List<ulong>();
            foreach (ulong id in game.NetworkManager.ConnectedClientsIds)
            {
                var player = Round.ControlledPlayer(id);
                if (player is RatController)
                    rats.Add(id);
                else if (player is ChefController)
                    chefs.Add(id);
            }
#if RATLAB_TRIALS
            PuzzleVariants = false;
#endif
            GoalLockSeconds = GoalLockRules.ScaleSeconds(_settings.GoalLockSeconds, rats.Count);
            int Layout() => tasks ? Restaurant.Draw(_settings.Shuffle, _settings.Ritual, _settings.Keep) : 0;
            void PrepareTasks()
            {
                if (tasks && _settings.ExpandedGoals)
                    ServiceTask.Draw(game, _settings.AllowedGoals);
            }
            if (!roles)
            {
                Restaurant.Apply(Layout());
                PrepareTasks();
                return;
            }

            Tuning.Current = _settings.Skills;
            CardOdds = _settings.CardOdds;
            MovingCage = _settings.MovingCage;
            TrapsEnabled = _settings.TrapsEnabled;
            PoisonSeconds = _settings.PoisonSeconds;
            PoisonAlarm.Reset(_settings.PoisonAlarmEnabled);
            // 依赖双方演出或选择的技能只在真人单厨时入池。初抽、备选和轮换条件一致。
            var chef = chefs.Count == 1 ? Round.ControlledPlayer(chefs[0]) as ChefController : null;
            bool sharedScene = chef && !chef.IsBotVar.Value && rats.Count > 0;
            bool Allows(ChefStyle style) => (sharedScene || (!ChefSkills.RequiresAim(style) &&
                style is not (ChefStyle.Gambler or ChefStyle.Scarecrow))) && _settings.Allows(style);
            bool AllowsRat(Job job) => (sharedScene || job != Job.Tarot) && _settings.Allows(job);
            int Pick(int count) => Random.Range(0, count);
            Jobs.Start(JobDraw.Rats(rats, Pick, AllowsRat, fill: _settings.Fill),
                JobDraw.Chefs(chefs, rats.Count, Pick, Allows), Layout(), AllowsRat, _settings.QuickCarry,
                _settings.CageHungerEnabled);
            PrepareTasks();
            if (chef)
                ChefSkills.Offer(chef, rats.Count, Pick, Allows);
            if (Round.Id == round && Session.Epoch == epoch)
                Capture.GuardThisRound();
        }
        catch (System.Exception error) when (error is not System.OutOfMemoryException)
        {
            // BeginMatch 在返回前已可能开局。同步重开后，旧调用不能再清理新局。
            if (Round.Id == round && Session.Epoch != 0 && (epoch == 0 || Session.Epoch == epoch))
                AbortOpening(round, error);
            throw;
        }
    }

    private static void AbortOpening(int round, System.Exception cause)
    {
        try
        {
            Session.EndHostMatch();
            if (Round.Active && Round.Id == round && Session.Epoch == 0)
                Panel.Notify(HostOptions.Text["match.rules-failed"]);
        }
        catch (System.Exception cleanup) when (cleanup is not System.OutOfMemoryException)
        {
            // 清理会再次触碰场景，不能用第二个异常盖掉开局失败的原因。
            throw new System.AggregateException(cause, cleanup);
        }
    }

    internal static void Exit()
    {
        // 原生清理回调可能失败或重开，先撤掉上一局的设置。
        CardOdds = TarotOdds.Default;
        PoisonAlarm.Reset();
        MovingCage = TrapsEnabled = false;
#if RATLAB_TRIALS
        PuzzleVariants = false;
#endif
        GoalLockSeconds = 0;
        PoisonSeconds = PoisonClock.DefaultSeconds;
        _nextFrame = 0;
        RoundSummary.CaptureStyle();
        CageSlip.Reset();
        Jobs.End();
    }

    internal static void RequestChoice(ulong sender, byte action)
    {
        if (CanUseRoles && Round.ControlledPlayer(sender) is ChefController chef && ChefSkills.Choose(chef, action))
            Session.Send(sender, Jobs.State(chef));
    }

    internal static void RequestExile(ulong sender, ExileReport report)
    {
        if (!CanUseRoles || !report.Valid)
            return;
        if (Exile.Report(sender, report) && CanUseRoles)
            Broadcast(GameManager.instance);
    }

    internal static void ReadyGamble(ulong sender, uint turn, ulong actor)
    {
        // 本机收通知时可能同步回执。这里只登记，等房主下一次 Tick 核对入场和入碗。
        if (CanUseRoles)
            Gamble.Ready(sender, turn, actor);
    }

    internal static void RequestReport(ulong sender, MoleView view)
    {
        if (CanUseRoles && Round.ControlledPlayer(sender) is RatController rat && !Duel.Contains(rat) &&
            Shepherd.Report(rat, view))
            Broadcast(GameManager.instance);
    }

    private static void OnTaunt(RatController rat)
    {
        if (!CanUseRoles || !rat)
            return;
        var holder = rat.HeldByVar.Value;
        if (!Jobs.Use(rat))
            return;
        RefreshHeld(rat, holder);
    }

    private static void Broadcast(GameManager game)
    {
        _nextFrame = Time.unscaledTime + 0.4f;
        // 本次广播只查一次幽影。0 表示已查过、无人，重入广播另算。
        ulong? wispActor = null;
        foreach (ulong id in game.NetworkManager.ConnectedClientsIds)
        {
            var player = Round.ControlledPlayer(id);
            if (!player)
                continue;
            if (Session.Roles)
                Session.Send(id, Jobs.StateFor(player, ref wispActor));
            else
                Session.SendTasks(id, new TaskFrame
                {
                    Phase = Phase.Tasks,
                    Actor = player.NetworkObjectId,
                    Layout = Restaurant.Layout,
                    TaskProgress = ServiceTask.Progress,
                    GoalLockUntil = GoalLock.Until
                });
        }
        if (!Session.Roles)
            return;
        // 数值每局只发一次，排在全员的首份状态之后。客机两样都到了才进局。
        if (_opened != Session.Epoch)
        {
            _opened = Session.Epoch;
            RoleRuntime.Launch();
        }
    }

    private void LateUpdate()
    {
        LocalView.SendAimed();
        LocalView.Draw();
    }
}
