using UnityEngine;

namespace RatLab.Advanced;

/// <summary>本地输入和 HUD 只使用本轮发给当前角色的状态。</summary>
internal static class LocalView
{
    private static Frame _state;
    private static uint _epoch;
    private static float _receivedAt;
    private static bool Playing => GameManager.instance &&
        GameManager.instance.CurrentGameState?.Value == GameState.InGame &&
        GameManager.instance.GameModeVar.Value == GameMode.Versus &&
        GameManager.instance.CurrentGameResult.Value == GameResult.None;
    private static bool CurrentRound => _epoch != 0 && _epoch == Session.Epoch && _state.Phase == Phase.Match && Playing;
    internal static bool InMatch => CurrentRound && Time.unscaledTime - _receivedAt < 1.6f;
    internal static double GoalLockUntil => CurrentRound ? _state.GoalLockUntil : 0;
    private static bool AcceptInput => InMatch &&
        GameCanvas.instance && !GameCanvas.instance.ShowLoadingScreen &&
        GameCanvas.instance.CurrentScreen is GameScreen && InputController.instance;

    private static void ResetCloak()
    {
        CloakVisual.Reset();
        CloakSound.Reset();
    }

    public static void Receive(Frame frame)
    {
        Shepherd.Receive(frame);
        ServiceTask.Receive(frame.Phase == Phase.Match ? frame.TaskProgress : 0);
        if (frame.Phase != Phase.Match)
        {
            ChefChoice.Dismiss();
            _state = default;
            _epoch = 0;
            _receivedAt = 0;
            Tuning.Current = Tuning.Defaults;
            ResetCloak();
            Puppet.Release();
            NativeHud.Reset();
            FieldEffects.Clear();
            Restaurant.Apply(0);
            return;
        }
        Tuning.Current = frame.Tuning;
        Restaurant.Apply(frame.Layout);
        uint epoch = Session.Epoch;
        bool newRound = _epoch != epoch;
        ChefChoice.Observe(frame, newRound);
        bool newActor = _state.Actor != frame.Actor;
        if (newRound || newActor)
            NativeHud.Reset();
        if (newRound || _state.CloakActor != frame.CloakActor ||
            (_state.Cloak != CloakPhase.None && frame.Cloak == CloakPhase.None))
            ResetCloak();
        if (frame.CageSite != 0 && (_state.CageSite != frame.CageSite || newRound))
        {
            if (MinimapCamera.instance)
                MinimapCamera.instance.ScheduleMinimapUpdate();
            NativeHud.CageMoved(frame.CageSite);
        }
        _epoch = epoch;
        _state = frame;
        _receivedAt = Time.unscaledTime;
        Puppet.Receive(frame);
    }

    // 等待新帧时，活鼠的上一招已经到期。离体的幽灵仍按原来的归位流程结算。
    private static bool SkillExpired(RatController rat) =>
        _state.RotationAt > 0 && rat.NetworkManager.ServerTime.Time >= _state.RotationAt;

    private static bool Matches(PlayerController actor) =>
        actor && actor.IsSpawned && actor.IsControlled && _state.Actor == actor.NetworkObjectId;

    // 百变鼠换招只影响自己的技能，厨师的隐身效果仍跟随本局状态。
    internal static bool TryGetActorFrame(PlayerController actor, out Frame state)
    {
        state = _state;
        return InMatch && Matches(actor);
    }

    public static bool TryGetState(RatController rat, out Frame state) =>
        TryGetActorFrame(rat, out state) && !SkillExpired(rat);

    public static bool TryGetState(ChefController chef, out Frame state) =>
        TryGetActorFrame(chef, out state) && state.Job == Job.Chef;

    // 侦察只向正在使用这项技能的本人开放。百变鼠轮换到期时即使旧帧尚未更新也要撤掉。
    internal static bool Scouting(RatController rat) =>
        TryGetState(rat, out var state) && state.Job == Job.Scout &&
        state.BoostUntil > rat.NetworkManager.ServerTime.Time &&
        !rat.IsStunnedOrDead() && !rat.IsHeldByChef && !rat.IsInCage();

    // 每个人收到的是自己的个人帧，隐身的厨师由另一个对象编号指定。
    public static bool Cloaked(ChefController chef)
    {
        if (_state.Cloak == CloakPhase.None || !chef || !chef.IsSpawned || _state.CloakActor != chef.NetworkObjectId || !InMatch)
            return false;
        var net = chef.NetworkManager;
        return net && net == GameManager.instance.NetworkManager &&
            CloakRules.Active(_state.Cloak, net.ServerTime.Time - _state.CloakAt);
    }

    // 渐隐和渐显仍保留脚步、震动及近身音乐。音效只在完全隐身期间静默。
    internal static bool FullyHidden(ChefController chef) => Cloaked(chef) &&
        CloakRules.AtTime(_state.Cloak, chef.NetworkManager.ServerTime.Time - _state.CloakAt) == CloakPhase.Hidden;

    public static int CarryBoost(ChefController chef) =>
        TryGetState(chef, out var state) && chef.HeldRat ? state.CarryBoost : 0;

    public static bool CanMoveCage(ChefController chef) => AcceptInput && _state.Job == Job.Chef &&
        _state.MoveWait == 0 && Matches(chef) && !Cloaked(chef) &&
        GameManager.instance.GetControlledPlayerController() == chef && chef.CanControlCharacter();

    // 原版在 RatController.Update 里先转镜头再读嘲讽。等本帧 Update 完成再读取本人的水平角。
    public static void SendAimed()
    {
        if (_state.Job == Job.Mole && AcceptInput)
        {
            Shepherd.SendReport();
            return;
        }
        if (_state.Job is not (Job.Trickster or Job.Strongman) || !AcceptInput || GameManager.instance.IsHost ||
            !InputController.instance.GetTauntTriggered())
            return;
        if (GameManager.instance.GetControlledPlayerController() is RatController rat && rat.IsOwner &&
            TryGetState(rat, out var state) && !RatStatus.CageBlocks(rat, state.Job) &&
            rat.CanControlCharacter() && rat.FirstPersonCameraPosition)
            Session.RequestAimed(rat.FirstPersonCameraPosition.eulerAngles.y);
    }

    public static bool ActionPressed()
    {
        if (Bowling.Aiming && (!AcceptInput || _state.Style != ChefStyle.Bowler || _state.Job != Job.Chef))
            Bowling.CancelAim();
        if (!AcceptInput)
            return false;

        if (_state.Job == Job.Medium && InputController.instance.GetTauntTriggered())
        {
            var ghost = GameManager.instance.GetControlledPlayerController() as GhostController;
            return Matches(ghost) && ghost.CanControlCharacter();
        }

        if (_state.Job != Job.Chef || _state.Style == ChefStyle.None)
            return false;

        if (GameManager.instance.GetControlledPlayerController() is not ChefController chef ||
            !Matches(chef) || !chef.CanControlCharacter() || ChefStun.Active(chef))
        {
            Bowling.CancelAim();
            return false;
        }
        if (_state.Style == ChefStyle.Bowler)
            return Bowling.PollAim(chef, true);

        bool pressed = InputController.instance.GetSprintStarted();
        if (_state.Style == ChefStyle.Cloak && _state.CloakActor == chef.NetworkObjectId)
        {
            var phase = CloakRules.AtTime(_state.Cloak, chef.NetworkManager.ServerTime.Time - _state.CloakAt);
            if (phase != CloakPhase.None)
                return phase == CloakPhase.Hidden &&
                    (pressed || InputController.instance.GetInteractionStartTriggered(InteractionKey.Use));
        }
        if (!pressed)
            return false;
        bool recall = _state.Style == ChefStyle.Scarecrow && FieldEffects.DecoyFor(_state.Actor) &&
            !Recall.Pending(_state.Actor);
        bool ready = _state.Style switch
        {
            ChefStyle.Shepherd => Shepherd.CanSwap(chef) ||
                (Shepherd.CanRecruit && chef.HeldRat && !chef.HeldRat.IsStunnedOrDead()),
            _ => !chef.IsHoldingItem
        };
        bool follow = _state.Style == ChefStyle.Listen && _state.Cue == Cue.Heard &&
            _state.CueUntil > chef.NetworkManager.ServerTime.Time;
        if (!ready || (_state.Wait != 0 && !recall && !follow))
        {
            NativeHud.Denied();
            return false;
        }
        return true;
    }

    public static void Draw()
    {
        if (!InMatch)
        {
            ResetCloak();
            if (!Plugin.Active)
                Puppet.Release();
            PuppetLook.Reset();
            Hunt.ClearView();
            TrapView.Clear();
            NativeHud.Hide();
            return;
        }

        Puppet.Follow();
        PuppetLook.Tick();
        // 离体和复活时，控制权与个人帧可能先后抵达。隐身和提示铃只随厨师变化。
        var game = GameManager.instance;
        if (_state.Cloak != CloakPhase.None && Cloaked(Stealth.CurrentChef(game)))
        {
            CloakVisual.Apply(_state);
            CloakSound.Apply(_state);
        }
        else
            ResetCloak();

        var actor = game.GetControlledPlayerController();
        Hunt.Draw(actor as ChefController, _state);
        TrapView.Draw(_state);
        var canvas = GameCanvas.instance;
        if (!Matches(actor) || !canvas || canvas.ShowLoadingScreen || !(canvas.CurrentScreen is GameScreen))
        {
            NativeHud.Hide();
            return;
        }
        var state = _state;
        if (actor is RatController rat)
        {
            if (SkillExpired(rat))
                state.Job = Job.None;
            // 入笼到下一份房主状态之间也不能继续显示侦察轮廓和增益。
            if (state.BoostUntil > 0 && RatStatus.CageBlocks(rat, state.Job))
                state.BoostUntil = 0;
        }
        NativeHud.Draw(actor, state, Time.unscaledTime - _receivedAt);
    }
}
