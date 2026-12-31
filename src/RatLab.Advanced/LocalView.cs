using HarmonyLib;
using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>本地输入和 HUD 只使用本轮发给当前角色的状态。</summary>
[HarmonyPatch]
internal static class LocalView
{
    private static Frame _state;
    private static uint _epoch;
    private static float _receivedAt;
    private static (bool Notified, Vector3? MapPosition) _cage;
    internal static bool OrdinaryHalf { get; private set; }
    private static bool Playing => GameManager.instance &&
        GameManager.instance.CurrentGameState?.Value == GameState.InGame &&
        GameManager.instance.GameModeVar.Value == GameMode.Versus &&
        GameManager.instance.CurrentGameResult.Value == GameResult.None;
    internal static bool CurrentRound => _epoch != 0 && _epoch == Session.Epoch && _state.Phase != Phase.Off && Playing;
    private static float FrameAge => Time.unscaledTime - _receivedAt;
    internal static bool InMatch => CurrentRound && FrameAge < 1.6f;
    internal static bool Afterlife => HasRoles && _state.Job is Job.Medium or Job.Tarot && _state.BoostUntil == 0 &&
        GameManager.instance.GetControlledPlayerController() is GhostController ghost && Matches(ghost);
    internal static bool PuppetReady => HasRoles && _state.Job == Job.Puppeteer && _state.Wait <= FrameAge;
    internal static bool HasRoles => InMatch && _state.Phase == Phase.Match;
    internal static double GoalLockUntil => CurrentRound ? _state.GoalLockUntil : 0;
    private static bool AcceptInput => HasRoles && !Duel.Contains(_state.Actor) && !Gamble.Contains(_state.Actor) &&
        GameCanvas.instance && !GameCanvas.instance.ShowLoadingScreen &&
        GameCanvas.instance.CurrentScreen is GameScreen && InputController.instance;

    private static void ResetCloak()
    {
        CloakVisual.Reset();
        CloakSound.Reset();
    }

    private static void ResetCards()
    {
        GambleView.Clear();
        TarotHud.Reset();
    }

    internal static bool ApplyWires() => Plugin.TaskEnabled(TaskFeatures.Cables) &&
        WireShuffle.Apply((byte)(1 + Session.Epoch % 23));

    internal static bool ApplyPhone() => Plugin.TaskEnabled(TaskFeatures.Phone) && PhoneDial.Apply(Session.Epoch);

    private static void ResetInteractions()
    {
#if !RATLAB_PRACTICE
        SelfCare.Reset();
        CaughtTrap.Clear();
        CageCheck.Reset();
        TimingCheckHud.Hide();
#endif
    }

    public static void Receive(Frame frame)
    {
        if (frame.Phase == Phase.Off)
        {
            // 先撤销本轮标量状态，再按独立子系统释放场景对象、材质和输入订阅。
            _state = default;
            OrdinaryHalf = false;
            _cage = default;
            _epoch = 0;
            _receivedAt = 0;
            Tuning.Current = Tuning.Defaults;
            InteractionTimer.Reset();
            ChefChoice.Dismiss();

            var cleanup = new Cleanup(() => _epoch == 0);
            cleanup.Run(() => RoleRuntime.Observe(default));
            cleanup.Run(() => Shepherd.Receive(default));
            cleanup.Run(() => ServiceTask.Receive(0));
            cleanup.Run(() => HuntSound.Reset(default));
            cleanup.Run(ResetInteractions);
            cleanup.Run(ResetCards);
            cleanup.Run(AwaySign.Reset);
            cleanup.Run(DuelView.Clear);
            cleanup.Run(Exile.Clear);
            cleanup.Run(ResetCloak);
            cleanup.Run(WispVisual.Reset);
            cleanup.Run(() => Puppet.Release());
            cleanup.Run(PuppetLook.Reset);
            cleanup.Run(PropLook.Reset);
            cleanup.Run(NativeHud.Reset);
            cleanup.Run(FieldEffects.Clear);
            cleanup.Run(WireShuffle.Reset);
            cleanup.Run(SafeSum.Reset);
            cleanup.Run(PhoneDial.Reset);
            cleanup.Run(() => Restaurant.Apply(0));
            cleanup.Finish();
            return;
        }
        if (frame.Phase == Phase.Match)
            Shepherd.Receive(frame);
        ServiceTask.Receive(frame.TaskProgress);
        // 房主按开局抽签摆位。施工期间广播的是已摆好的部分，不能用回显撤掉待搬炉位。
        // 客机首帧可能早于场景机关。后续帧仍按房主锁定的局号补齐。
        if (!GameManager.instance.IsHost)
        {
            Restaurant.Apply(frame.Layout);
            ApplyPhone();
            ApplyWires();
        }
        if (Plugin.TaskEnabled(TaskFeatures.Notes))
            SafeSum.Apply();
        uint epoch = Session.Epoch;
        bool newRound = _epoch != epoch;
        if (newRound)
        {
            HuntSound.Reset(frame);
            ResetInteractions();
            // 本机房主的私信可能先于首份个人帧。只在仍有上一局状态时清理。
            if (_epoch != 0)
                ResetCards();
            InteractionTimer.Reset();
            AwaySign.Reset();
            DuelView.Clear();
            Exile.Clear();
        }
        if (frame.Phase == Phase.Match)
            ChefChoice.Observe(frame, newRound);
        bool newActor = _state.Actor != frame.Actor;
        if (_state.Style == ChefStyle.Shepherd && _state.MoleOwnerPlusOne != 0 &&
            (_state.MoleOwnerPlusOne != frame.MoleOwnerPlusOne ||
             (frame.Cue == Cue.MoleDown && _state.Cue != Cue.MoleDown)))
            ChefMovement.ClearReports();
        // 一次绘制前可能收到多份个人帧。冷却或免疫时按下的第一键只计入普通拉扯。
        OrdinaryHalf = frame.Job == Job.Fighter && frame.Struggle == 1 &&
            (frame.Wait > 0 || frame.EscapeLock > 0 || (!newRound && !newActor && OrdinaryHalf));
        if (newRound || newActor)
            NativeHud.Reset();
        // 百变鼠换成欺诈师后，同帧的分身可能在 Draw 前复制鼠身材质。
        if (newRound || newActor || _state.WispActorPlusOne != frame.WispActorPlusOne)
            WispVisual.Reset();
        if (newRound || _state.CloakActor != frame.CloakActor ||
            (_state.Cloak != CloakPhase.None && frame.Cloak == CloakPhase.None))
            ResetCloak();
        // 笼体坐标可能迟于地点通知。后续状态按实物位置补刷地图，不重发提示。
        if (newRound || _state.CageSite != frame.CageSite)
            _cage = default;
        if (frame.CageSite != 0 && GameManager.instance.RatCage)
        {
            var position = GameManager.instance.RatCage.transform.position;
            if (_cage.MapPosition != position && MinimapCamera.instance)
            {
                MinimapCamera.instance.ScheduleMinimapUpdate();
                _cage.MapPosition = position;
            }
            if (!_cage.Notified && GameCanvas.instance && GameCanvas.instance.GetScreen<GameScreen>())
            {
                NativeHud.CageMoved(frame.CageSite);
                _cage.Notified = true;
            }
        }
        _epoch = epoch;
        _state = frame;
        _receivedAt = Time.unscaledTime;
        if (frame.Phase == Phase.Match)
        {
            RoleRuntime.Observe(frame);
            Puppet.Receive(frame);
        }
        DuelView.Receive(frame.Duel, frame.Actor);
        Exile.Receive(frame.Exile, frame.Actor);
    }

    // 等待新帧时，活鼠的上一招已经到期。离体的幽灵仍按原来的归位流程结算。
    private static bool SkillExpired(RatController rat) =>
        _state.RotationAt > 0 && rat.NetworkManager.ServerTime.Time >= _state.RotationAt;

    private static bool Matches(PlayerController actor) =>
        actor && actor.IsSpawned && actor.IsControlled && _state.Actor == actor.NetworkObjectId;

    // 同帧放下再抓时，持有关系可能合并同步。用原版抓取通知清掉上次抱持的进度。
    [HarmonyPostfix, HarmonyPatch(typeof(RatPickupInteractable), nameof(RatPickupInteractable.PickupClientRpc))]
    private static void NewGrip(RatPickupInteractable __instance)
    {
        if (!HasRoles || !__instance.IsSpawned)
            return;
        var rat = __instance.Rat;
        if (!Matches(rat) || !rat.IsOwner || GameManager.instance.GetControlledPlayerController() != rat)
            return;
        _state.Struggle = 0;
        OrdinaryHalf = false;
        // 普通鼠刚拉完一组时计数已经归零，满条仍可能亮着。
        NativeHud.HideStruggleBar();
    }

    // 百变鼠换招只影响自己的技能，厨师的隐身效果仍跟随本局状态。
    internal static bool TryGetActorFrame(PlayerController actor, out Frame state)
    {
        state = _state;
        return HasRoles && Matches(actor);
    }

    public static bool TryGetState(RatController rat, out Frame state) =>
        TryGetActorFrame(rat, out state) && !Duel.Contains(rat) && !Gamble.Contains(rat) && !SkillExpired(rat);

    public static bool TryGetState(ChefController chef, out Frame state) =>
        TryGetActorFrame(chef, out state) && state.Job == Job.Chef && !Gamble.Contains(chef);

    // 全员的个人帧都带着幽影的身体编号，厨师和队友也能用。
    internal static bool IsWisp(RatController rat) => HasRoles && _state.WispActorPlusOne == rat.NetworkObjectId + 1;

    // 侦察只向正在使用这项技能的本人开放。百变鼠轮换到期时即使旧帧尚未更新也要撤掉。
    internal static bool Scouting(RatController rat, bool? inCage = null) =>
        TryGetState(rat, out var state) && state.Job == Job.Scout &&
        state.BoostUntil > rat.NetworkManager.ServerTime.Time &&
        !rat.IsStunnedOrDead() && !rat.IsHeldByChef && !(inCage ?? rat.IsInCage());

    // 每个人收到的是自己的个人帧，隐身的厨师由另一个对象编号指定。
    public static bool Cloaked(ChefController chef)
    {
        if (_state.Cloak == CloakPhase.None || !chef || !chef.IsSpawned || _state.CloakActor != chef.NetworkObjectId || !InMatch)
            return false;
        var net = chef.NetworkManager;
        return net && net == GameManager.instance.NetworkManager &&
            CloakRules.Active(_state.Cloak, net.ServerTime.Time - _state.CloakAt);
    }

    internal static bool HunterSilenced(ChefController chef)
    {
        if (!HuntRules.Silent(_state.HuntTier) || _state.HuntUntil <= 0 || !HasRoles || !chef || !chef.IsSpawned)
            return false;
        var game = GameManager.instance;
        var net = chef.NetworkManager;
        return net && net == game.NetworkManager && _state.HuntUntil > net.ServerTime.Time &&
            (_state.Job != Job.Chef || (_state.Style == ChefStyle.Hunter && _state.Actor == chef.NetworkObjectId)) &&
            ReferenceEquals(chef, Stealth.CurrentChef(game));
    }

    // 渐隐和渐显仍保留脚步、震动及近身音乐。音效只在完全隐身期间静默。
    internal static bool FullyHidden(ChefController chef) => Cloaked(chef) &&
        CloakRules.AtTime(_state.Cloak, chef.NetworkManager.ServerTime.Time - _state.CloakAt) == CloakPhase.Hidden;

    public static int CarryBoost(ChefController chef) =>
        TryGetState(chef, out var state) && chef.HeldRat ? state.CarryBoost : 0;

    public static bool CanMoveCage(ChefController chef) => AcceptInput && _state.Job == Job.Chef &&
        _state.MoveWait == 0 && Matches(chef) && !Duel.Stunned(chef) && !Cloaked(chef) &&
        GameManager.instance.GetControlledPlayerController() == chef && chef.CanControlCharacter();

    internal static bool CanInspectTrail(ChefController chef)
    {
        if (!AcceptInput || !Matches(chef) || chef.IsHoldingItem || !chef.CanControlCharacter() ||
            Duel.Stunned(chef) || chef.GetCurrentInteractable())
            return false;
        foreach (var action in chef.PossibleInteractables)
            if (action && action.InteractionKey == InteractionKey.Use)
                return false;
        return true;
    }

    // 原版在 RatController.Update 里先转镜头再读嘲讽。等本帧 Update 完成再读取朝向或目标。
    public static void SendAimed()
    {
        // 准星下是谁要在按键之前问好，按下那一刻发给房主。
        RoleRuntime.TickView();
        if (RoleRuntime.Of(_state) is { } role)
        {
            PressRole(role);
            return;
        }
        if (_state.Job == Job.Mole && AcceptInput)
        {
            Shepherd.SendReport();
            return;
        }
        if (_state.Job is not (Job.Trickster or Job.Tarot) || !AcceptInput ||
            (_state.Job == Job.Trickster && GameManager.instance.IsHost) ||
            !InputController.instance.GetTauntTriggered())
            return;
        // 被抱时只走原版嘲讽。塔罗师本人也用同一条目标请求，避免转身时改抽到旁边的鼠。
        if (GameManager.instance.GetControlledPlayerController() is not RatController rat || !rat || !rat.IsOwner ||
            rat.IsHeldByChef || RatStatus.Restrained(rat) || !TryGetState(rat, out var state) || RatStatus.CageBlocks(rat, state.Job) ||
            !rat.CanControlCharacter())
            return;
        if (state.Job == Job.Tarot)
        {
            if (!rat.HeldObject && !rat.IsStunnedOrDead() && !Puppet.IsShell(rat) && state.Wait <= FrameAge)
                Tarot.Request(rat);
        }
        else if (rat.FirstPersonCameraPosition)
            Session.RequestAimed(rat.FirstPersonCameraPosition.eulerAngles.y);
    }

    // 登记过的职业不分鼠和厨师，都从这里按。能不能放和技能条问的是同一处。
    private static void PressRole(Role role)
    {
        if (role.Passive || !AcceptInput)
            return;
        var input = InputController.instance;
        if (!(role.Side == RoleSide.Chef ? input.GetSprintStarted() : input.GetTauntTriggered()))
            return;
        var me = GameManager.instance.GetControlledPlayerController();
        if (!Matches(me) || !me.CanControlCharacter() || RatStatus.Stunned(me) || (me is RatController rat && SkillExpired(rat)))
            return;
        bool held = me is RatController { IsHeldByChef: true } && RoleGate.TakesTug(role);
        bool active = _state.BoostUntil > me.NetworkManager.ServerTime.Time;
        if (held || active || (RoleRuntime.Blocked(role, me) == Situation.None && (role.OwnCooldown || _state.Wait <= FrameAge)))
            RoleRuntime.Press(role);
        else if (role.Side == RoleSide.Chef)
            NativeHud.Denied();
    }

    internal static bool CanRecallGun(ChefController chef) =>
        !ChefChoice.Pending && Duel.CanRecall(chef) && !chef.GetCurrentInteractable();

    public static bool ActionPressed()
    {
        if (!AcceptInput)
            return false;

        if (_state.Job is Job.Medium or Job.Tarot && InputController.instance.GetTauntTriggered())
        {
            var ghost = GameManager.instance.GetControlledPlayerController() as GhostController;
            if (!Matches(ghost) || !ghost.CanControlCharacter())
                return false;
            if (!Afterlife)
                return _state.Job == Job.Medium; // 只有主动离体的通灵师能发普通归位请求。
            // 法阵是即时交互，GetCurrentInteractable 只返回读条中的对象。
            if (InputController.instance.GetInteractionStartTriggered(InteractionKey.Use))
                foreach (var action in ghost.PossibleInteractables)
                    if (action is Pentagram altar && altar && altar.CanBeInteractedBy(ghost))
                        return false;
            return _state.Job == Job.Tarot || Projection.VesselFor(ghost);
        }

        if (_state.Job != Job.Chef || _state.Style == ChefStyle.None || RoleRuntime.Of(_state.Style) != null)
            return false;

        if (GameManager.instance.GetControlledPlayerController() is not ChefController chef ||
            !Matches(chef) || Duel.Stunned(chef) || !chef.CanControlCharacter())
            return false;

        bool pressed = InputController.instance.GetSprintStarted();
        // 激光还亮着就等于这一发没打完，再按不算。
        if (_state.Style == ChefStyle.Gunslinger && DuelBeam.Lit)
            return false;
        if (_state.Style == ChefStyle.Cloak && _state.CloakActor == chef.NetworkObjectId)
        {
            var phase = CloakRules.AtTime(_state.Cloak, chef.NetworkManager.ServerTime.Time - _state.CloakAt);
            if (phase != CloakPhase.None)
                return phase == CloakPhase.Hidden &&
                    (pressed || InputController.instance.GetInteractionStartTriggered(InteractionKey.Use));
        }
        if (!pressed || (_state.Style == ChefStyle.Hunter && _state.HuntUntil > chef.NetworkManager.ServerTime.Time))
            return false;
        bool recall = _state.Style == ChefStyle.Scarecrow && FieldEffects.DecoyFor(_state.Actor) &&
            !Recall.Pending(_state.Actor);
        bool gunRecall = _state.Style == ChefStyle.Gunslinger && CanRecallGun(chef);
        bool ready = _state.Style switch
        {
            ChefStyle.Gambler => Gamble.CanUse(chef),
            ChefStyle.Gunslinger => gunRecall || (Duel.State.Phase == DuelPhase.None && Duel.CanChallenge(chef)),
            ChefStyle.Exile => Exile.Ready(chef),
            ChefStyle.Shepherd => Shepherd.CanRecruitHeld(chef) || Shepherd.CanJump(chef),
            _ => !chef.IsHoldingItem
        };
        bool follow = _state.Style == ChefStyle.Listen && _state.Cue == Cue.Heard &&
            _state.CueUntil > chef.NetworkManager.ServerTime.Time;
        // 主冷却可能在两次同步之间结束。按技能栏的帧龄放行请求，房主仍按服务器时间裁决。
        bool cooling = gunRecall ? _state.GunRecallUntil > chef.NetworkManager.ServerTime.Time :
            _state.Wait > FrameAge && !recall && !follow;
        if (!ready || cooling)
        {
            NativeHud.Denied();
            return false;
        }
        return true;
    }

    public static void Draw()
    {
        if (DuelView.State.Phase != DuelPhase.None)
            DuelView.Tick(CurrentRound);
        Exile.Draw(CurrentRound);
        GambleView.Tick();
        AwaySign.Tick();
#if !RATLAB_PRACTICE
        TimingCheckHud.Tick();
        CageCheck.Tick();
#endif
        if (!InMatch)
        {
            if (_epoch != 0)
            {
                ResetCards();
                HuntSound.Reset();
#if !RATLAB_PRACTICE
                SelfCare.Draw(false);
#endif
            }
            ResetCloak();
            WispVisual.Reset();
            if (!Plugin.Active)
                Puppet.Release();
            PuppetLook.Reset();
            PropLook.Reset();
            Hunt.ClearView();
            if (CurrentRound)
            {
                TrapPreview.Clear();
                TrapView.Tick();
            }
            else
                TrapView.Clear();
            NativeHud.Hide();
            return;
        }

        var game = GameManager.instance;
        if (_state.Phase == Phase.Match)
        {
            Puppet.Follow();
            if ((_state.HuntUntil > 0 && HuntRules.Silent(_state.HuntTier)) || HuntSound.Playing)
                HuntSound.Tick(game);
            // 离体和复活时，控制权与个人帧可能先后抵达。隐身和提示铃只随厨师变化。
            if (_state.Cloak != CloakPhase.None && Cloaked(Stealth.CurrentChef(game)))
            {
                CloakVisual.Apply(_state);
                CloakSound.Apply(_state);
            }
            else
                ResetCloak();
        }

        var actor = game.GetControlledPlayerController();
        if (Duel.Contains(actor) || Gamble.Contains(actor))
            WispVisual.Reset();
        else
            WispVisual.Apply(_state);
        if (_state.Phase == Phase.Match)
        {
            // 套住完全隐身的幽影时，先让幽影交回网格，再由傀儡师接管。
            PuppetLook.Tick();
            PropLook.Tick();
            Hunt.Draw(actor as ChefController, _state);
            TrapView.Draw(_state);
        }
        var canvas = GameCanvas.instance;
        bool playing = Matches(actor) && canvas && !canvas.ShowLoadingScreen && canvas.CurrentScreen is GameScreen;
#if !RATLAB_PRACTICE
        SelfCare.Draw(playing && _state.Phase == Phase.Match);
#endif
        if (!playing)
        {
            NativeHud.Hide();
            return;
        }
        var state = _state;
        state.Duel = DuelView.State;
        state.Exile = Exile.State;
        bool? inCage = null;
        if (actor is RatController rat)
        {
            if (SkillExpired(rat))
                state.Job = Job.None;
            // 入笼时先收起增益。同一次绘制共用这次碰撞查询，不跨帧保存。
            if (state.BoostUntil > 0 && RoleRuntime.Of(state.Job) == null && !SkillRules.CanUseInCage(state.Job))
            {
                inCage = rat.IsInCage();
                if (inCage.Value)
                    state.BoostUntil = 0;
            }
        }
        NativeHud.Draw(actor, state, FrameAge, inCage);
        // 先排好本帧的任务、职业提示与通知，再给翻牌留位。
        if (state.Phase == Phase.Match)
            TarotHud.Tick();
    }
}
