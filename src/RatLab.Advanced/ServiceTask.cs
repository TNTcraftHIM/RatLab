using System.Collections.Generic;
using HarmonyLib;
using RatLab.API;
using UnityEngine;
using RelightTask = RatLab.Advanced.Relight;

namespace RatLab.Advanced;

// 只用于开局抽签。各端继续读取原版已抽出的任务编号。
[System.Flags]
internal enum GoalPool
{
    None = 0, Ovens = 1, Toilets = 2,
#if RATLAB_TRIALS
    Doors = 4, Candles = 8, Pour = 16, Sinks = 32,
#endif
    Heist = 64, Relight = 128, Paper = 256, Flour = 512, Napkins = 1024,
    All = Ovens | Toilets | Heist | Relight | Paper | Flour | Napkins,
}

// InitGoals 会缓存一次，扣星后原版又按编号查询一次。两次都要拿到同一个完成者。
[HarmonyPatch]
internal sealed partial class ServiceTask : IGameGoalObject
{
    // 1003～1006 已退役，不挪用旧编号。
    public const GameGoal Ovens = (GameGoal)1001, Toilets = (GameGoal)1002,
        Heist = (GameGoal)1007, Relight = (GameGoal)1008, Paper = (GameGoal)1009,
        Flour = (GameGoal)1010, Napkins = (GameGoal)1011;
    private static readonly ServiceTask[] Cards =
    {
        new(Ovens), new(Toilets),
#if RATLAB_TRIALS
        new(Doors), new(Candles), new(Pour), new(Sinks),
#endif
        new(Heist), new(Relight), new(Paper), new(Flour), new(Napkins)
    };
    private static ServiceGoals _goals;
    private Interactable[] _targets;
    private float _nextScan;
    private PlayerController _actor;
    private bool _finished;

    private ServiceTask(GameGoal goal) => GameGoal = goal;

    public GameGoal GameGoal { get; }
    public PlayerController CompletedBy
    {
        get => ServiceGoals.Current(_actor);
        set => _actor = value;
    }

    // CheckWinConditions 正在遍历共享列表。第三方即便查询原版机关也可能重填它，只读 Tick 的结果。
    public bool IsCompleted => _goals != null && Round.Active && GoalLock.Until == 0 &&
        Revealed(GameGoal) && (_entry == null ? Observe() : _finished);

    private bool Observe()
    {
        if (_finished)
            return true;
        PlayerController actor;
        if (_entry == null ? !_goals.Tick(GameGoal, out actor) : !TryExternal(out actor))
            return false;
        CompletedBy = actor;
        _finished = true;
        return true;
    }

    public static bool IsCustom(GameGoal goal) =>
        goal is Ovens or Toilets or Heist or Relight or Paper || _external.ContainsKey(goal) ||
#if RATLAB_TRIALS
        (Experimental ? TrialGoal(goal) : goal is Flour or Napkins);
#else
        goal is Flour or Napkins;
#endif

    private static bool Unavailable(GameGoal goal) =>
        (int)goal >= (int)Ovens && (int)goal <= (int)Napkins && !IsCustom(goal);

    // 编号不连续，不能再把编号减去起点当成下标。
    private static ServiceTask Card(GameGoal goal)
    {
        foreach (var card in Cards)
            if (card.GameGoal == goal)
                return card;
        if (_external.TryGetValue(goal, out var external))
            return external;
        throw new System.ArgumentOutOfRangeException(nameof(goal));
    }

    // 旧清单可能带有试验编号。没有登记的任务不能接管同名原版机关。
    internal static bool Selected(GameGoal goal, GameGoal stock, GameGoal? other = null)
    {
        var game = GameManager.instance;
        return IsCustom(goal) && game && !game.InTestModeVar.Value && game.ChosenGoals != null &&
            game.ChosenGoalsContains(goal) && !game.ChosenGoalsContains(stock) &&
            (!other.HasValue || !game.ChosenGoalsContains(other.Value));
    }

    // 原版只揭晓头两项未完成任务。直接读清单和完成集合，不改动遍历中的 currentGoals。
    internal static bool Revealed(GameGoal goal)
    {
        var game = GameManager.instance;
        if (!game || game.ChosenGoals == null || Unavailable(goal))
            return false;
        int visible = 0;
        for (int i = 0; i < game.ChosenGoals.Count && visible < 2; i++)
        {
            var candidate = (GameGoal)game.ChosenGoals[i];
            if (game.GoalCompleted(candidate))
                continue;
            if (candidate == goal)
                return true;
            visible++;
        }
        return false;
    }

    // 客机的任务清单可能晚于 InitGoals 到达。这里只登记可查的编号，不改原版候选池。
    [HarmonyPostfix, HarmonyPatch(typeof(GameManager), "GetAllGoals")]
    private static void GetAllGoals(List<GameGoal> __result)
    {
        ServiceAlerts.Reset();
        if (!Round.Active)
        {
            ResetStations();
            if (GameManager.instance && !GameManager.instance.IsHost)
                SnapshotExternal();
        }
        PaperTask.Attach();
        foreach (var card in Cards)
        {
            card.ClearTargets();
            if (IsCustom(card.GameGoal))
                __result.Add(card.GameGoal);
        }
        __result.AddRange(_external.Keys);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), "GetObjectForGoal")]
    private static bool GetObjectForGoal(GameGoal goal, ref IGameGoalObject __result)
    {
        if (TarotGoal.For(goal) is IGameGoalObject credit && GameManager.instance.GoalCompleted(goal))
        {
            FinishTrial(goal);
            __result = credit;
            return false;
        }
        if (!IsCustom(goal))
            return true;
        var card = Card(goal);
        __result = card;
        // CheckWinConditions 在扣星、登记完成后再次查人。只在这一次补原版缺少的机关位置。
        if (card._finished && Round.Active && GameManager.instance.GoalCompleted(goal))
            ServiceAlerts.Settled(goal);
        return false;
    }

    // 原版已按笼位和互斥规则抽完，并激活录像带或安眠药、生成保险柜便签。
    // 固定这些槽，给剩余原版样本依次加入可玩的新候选。只替换，不增加星数或备用位。
    public static void Draw(GameManager game, GoalPool pool = GoalPool.All)
    {
        int round = Round.Id;
        Reset();
        if (!Round.Active || Round.Id != round || game != GameManager.instance)
            return;
        SnapshotExternal();
        DrawCore(game, pool & GoalPool.All);
    }

#if RATLAB_PRACTICE
    // 单人练习只指定一个候选。沿用正式入池、受保护任务和补纸检查。
    internal static void DrawPractice(GameManager game, GoalPool goal)
    {
        int flag = (int)goal;
        if ((goal & GoalPool.All) != goal || flag == 0 || (flag & (flag - 1)) != 0)
            throw new System.ArgumentOutOfRangeException(nameof(goal));
        Reset();
        DrawCore(game, goal, practice: true);
    }
#endif

    private static void DrawCore(GameManager game, GoalPool pool, bool practice = false)
    {
        if ((pool == GoalPool.None && _external.Count == 0) || !Round.Active || game != GameManager.instance ||
            game.ChosenGoals == null || game.ChosenGoals.Count == 0)
            return;
        int round = Round.Id;
        var chosen = game.ChosenGoals;
        var slots = new List<int>(chosen.Count);
        for (int i = 0; i < chosen.Count; i++)
        {
            var goal = (GameGoal)chosen[i];
            if (Unavailable(goal))
                return;
            if (IsCustom(goal))
            {
                if (game.ChosenGoalsContains(Relight))
                    RelightTask.TryPrepare(game);
                if (game.ChosenGoalsContains(Toilets))
                    ToiletPair.Prepare();
                if (!Round.Active || Round.Id != round)
                    return;
                if (game.ChosenGoalsContains(Heist))
                    ServiceHeist.TryPrepare(game);
                if (IsCustom(Flour) && game.ChosenGoalsContains(Flour))
                    FlourTask.TryPrepare(game);
                if (IsCustom(Napkins) && game.ChosenGoalsContains(Napkins) && !game.ChosenGoalsContains(Relight))
                    NapkinTask.TryPrepare(game);
                PrepareTrials(game);
                _goals = new ServiceGoals();
                return;
            }
            if (goal is not (GameGoal.PlayTape or GameGoal.SleepingPill or GameGoal.OpenSafe))
                slots.Add(i);
        }
        if (slots.Count == 0 || practice && (slots[0] >= 2 || slots[0] >= game.GoalCountVar.Value))
            return;

        int seen = System.Math.Max(slots.Count, game.GetPickableGoals().Count - (chosen.Count - slots.Count));
        var hand = new GameGoal[slots.Count];
        for (int i = 0; i < slots.Count; i++)
            hand[i] = (GameGoal)chosen[slots[i]];

        void Offer(GameGoal goal, bool available, bool mainOnly = false)
        {
            if (!available)
                return;
            int index = practice ? 0 : Random.Range(0, ++seen);
            // 原版多抽一项作备用。要求主线的任务不能替换这个位置。
            if (index < hand.Length && (!mainOnly || slots[index] < game.GoalCountVar.Value))
                hand[index] = goal;
        }

        Offer(Ovens, (pool & GoalPool.Ovens) != 0 && ServiceGoals.CanCook());
        Offer(Toilets, (pool & GoalPool.Toilets) != 0 && ServiceGoals.CanClog());
        Offer(Heist, (pool & GoalPool.Heist) != 0 && ServiceHeist.TryPrepare(game));
        Offer(Paper, (pool & GoalPool.Paper) != 0 && PaperTask.CanOffer());
        Offer(Relight, (pool & GoalPool.Relight) != 0 &&
            slots[0] < game.GoalCountVar.Value && RelightTask.TryPrepare(game), mainOnly: true);
        Offer(Flour, (pool & GoalPool.Flour) != 0 && FlourTask.TryPrepare(game));
        // 点灯和烧餐巾不能同局，备用位也算在内。
        Offer(Napkins, (pool & GoalPool.Napkins) != 0 && System.Array.IndexOf(hand, Relight) < 0 &&
            NapkinTask.TryPrepare(game));
        OfferTrials(game, pool, hand, slots[0], Offer);
        if (_external.Count != 0 && !OfferExternal(game, hand, slots, Offer))
            return;

        // 入池时只查供给能力。最终入选才补纸，失败则恢复这个位置的原版任务。
        int toilets = System.Array.IndexOf(hand, Toilets);
        if (toilets >= 0)
        {
            bool ready = ToiletPair.Prepare();
            if (!Round.Active || Round.Id != round)
                return;
            if (!ready)
                hand[toilets] = (GameGoal)chosen[slots[toilets]];
        }
        for (int i = 0; i < hand.Length; i++)
        {
            if (!IsCustom(hand[i]))
                continue;
            _goals ??= new ServiceGoals();
            chosen[slots[i]] = (int)hand[i];
            if (!Round.Active || Round.Id != round)
                return;
        }
        ClearTrials(game);
        if (!game.ChosenGoalsContains(Heist))
            ServiceHeist.Reset();
        if (!game.ChosenGoalsContains(Relight))
            RelightTask.Reset();
        if (!game.ChosenGoalsContains(Paper))
            PaperTask.Reset();
        if (!game.ChosenGoalsContains(Flour))
            FlourTask.Reset();
        if (!game.ChosenGoalsContains(Napkins))
            NapkinTask.Reset();
    }

    public static int Progress { get; private set; }

    public static int Status(GameGoal goal) => goal switch
    {
        Ovens => TaskProgress.Ovens(Progress),
        Relight => TaskProgress.Relight(Progress),
        Toilets => TaskProgress.Toilets(Progress),
        Heist => ServiceHeist.Status,
        Paper => TaskProgress.Paper(Progress),
#if RATLAB_TRIALS
        _ when Experimental => TrialStatus(goal),
#endif
        Flour => TaskProgress.Flour(Progress),
        Napkins => TaskProgress.Napkins(Progress),
        _ => 0
    };

    public static void Receive(int packed)
    {
        if (Round.Active)
            return;
#if RATLAB_TRIALS
        if (Experimental)
        {
            ReceiveTrial(packed);
            return;
        }
#endif
        if (!TaskProgress.ValidMatch(packed))
            return;
        int pulls = Status(Paper);
        Progress = packed;
        if (Session.Epoch == 0)
        {
            ResetStations();
            ServiceAlerts.Reset();
            ResetExternal();
            return;
        }
        if (Status(Paper) > pulls)
            PaperTask.PullEffect();
        if (Status(Flour) != 0)
            FlourDust.Receive(Status(Flour));
        ServiceAlerts.Notify();
    }

    private void ClearTargets()
    {
        _targets = null;
        _nextScan = 0;
    }

    // 描边收齐当前可去的地方，侦察仍按距离只选一处。工具和材料由描边一并收集。
    internal static void CollectTargets(GameGoal goal, RatController rat, List<Component> output)
    {
        switch (goal)
        {
            case Ovens or Toilets when Revealed(goal):
                if (PairTargets(goal) is not { Length: 2 } pair)
                    return;
                int status = Status(goal);
                for (int i = 0; i < pair.Length; i++)
                    if (Pending(pair[i], i, status))
                        output.Add(pair[i]);
                break;
            case Flour:
                FlourTask.CollectTargets(output);
                break;
            case Paper when PaperTask.CanPull && PaperTask.Nearest() is { } rack:
                output.Add(rack);
                break;
            case Heist when !ServiceHeist.Owns(rat.HeldObject):
                ServiceHeist.CollectTargets(output);
                break;
        }
    }

    // 侦察在各端按本人位置选点。找到后复用场景对象，进度只读房主同步的状态。
    internal static Component FindNearest(GameGoal goal, Vector3 origin)
    {
        if (!IsCustom(goal) || !Revealed(goal))
            return null;
        if (goal == Relight)
            return RelightTask.Nearest(origin);
        if (goal == Paper)
            return PaperTask.Nearest();
        if (goal == Flour)
            return FlourTask.Nearest(origin);
        if (goal == Napkins)
            return NapkinTask.Nearest(origin);
        if (goal == Heist)
            return ServiceHeist.Nearest(origin);
        if (_external.TryGetValue(goal, out var external))
            return external.NearestExternal(origin);
#if RATLAB_TRIALS
        if (goal is not (Ovens or Toilets))
            return TrialNearest(goal, origin);
#endif
        return NearestTarget(goal, PairTargets(goal), origin, 2);
    }

    private static Interactable[] PairTargets(GameGoal goal)
    {
        var card = Card(goal);
        if (card._targets == null && ServiceGoals.ScanDue(ref card._nextScan))
            card._targets = goal == Ovens ? OvenPair.Find() : Object.FindObjectsByType<ClogToiletInteractable>(FindObjectsSortMode.None);
        return card._targets;
    }

    private static Component NearestTarget(GameGoal goal, Interactable[] targets, Vector3 origin, int required)
    {
        if (targets == null || targets.Length != required)
            return null;
        int status = Status(goal);
        float shortest = float.PositiveInfinity;
        Component nearest = null;
        for (int i = 0; i < targets.Length; i++)
        {
            var target = targets[i];
            if (!Pending(target, i, status))
                continue;
            float distance = (target.transform.position - origin).sqrMagnitude;
            if (distance >= shortest)
                continue;
            shortest = distance;
            nearest = target;
        }
        return nearest;
    }

    private static bool Pending(Interactable target, int index, int status) =>
        target && target.IsSpawned && target.isActiveAndEnabled && target switch
        {
            MicrowaveTimerInteractable oven => oven.MicrowaveDoor && oven.MicrowaveDoor.IsSpawned &&
                oven.MicrowaveDoor.isActiveAndEnabled && status != (int)OvenProgress.Done &&
                status != (int)(index == 0 ? OvenProgress.Kitchen : OvenProgress.Storage),
            ClogToiletInteractable bowl => bowl.ClogCheckCollider && bowl.ClogCheckCollider.enabled &&
                bowl.ClogCheckCollider.gameObject.activeInHierarchy &&
                (bowl.IsMaleToilet ? TaskProgress.Male(status) : TaskProgress.Female(status)) < TaskProgress.PerToilet,
#if RATLAB_TRIALS
        BigRotatingDoorInteractable door => PendingDoor(door, status),
#endif
            _ => false
        };

    internal static void Pause() => _goals?.Pause();

    public static bool Tick()
    {
        if (_goals == null || !Round.Active)
            return false;
        if (GoalLock.Until > 0)
            Pause();
        else
        {
            foreach (var card in Cards)
            {
                if (!Revealed(card.GameGoal))
                    continue;
                // 物件可移出鼠窝。只允许原版扣星时的实时检查锁定完成和归属。
                if (card.GameGoal == Heist)
                    ServiceHeist.Tick(out _);
                else
                    card.Observe();
            }
        }
        // 扣星后可能已经进入下一段任务锁。仍要释放已结算的规则，不能等到解锁。
        if (_external.Count != 0 && !GoalLock.Checking && !TickExternal())
            return false;
        int ovens = _goals.OvenRearm ? 9 : (int)_goals.OvenState;
        int next =
#if RATLAB_TRIALS
            Experimental ? ExperimentalProgress(ovens) :
#endif
            TaskProgress.PackMatch(ovens, _goals.ToiletState, FlourTask.Status, NapkinTask.Status,
                PaperTask.Status, RelightTask.Status);
        bool changed = Progress != next;
        Progress = next;
        ServiceAlerts.Notify();
        return changed;
    }

    // 这些入口只在旧练习和离线回归中有实现。正式编译会连同实参一起移除。
    static partial void PrepareTrials(GameManager game);
    static partial void OfferTrials(GameManager game, GoalPool pool, GameGoal[] hand, int first, System.Action<GameGoal, bool, bool> offer);
    static partial void FinishTrial(GameGoal goal);
    static partial void ClearTrials(GameManager game);

    private static void ResetStations()
    {
        ClearTrials(null);
        ServiceHeist.Reset();
        RelightTask.Reset();
        PaperTask.Reset();
        FlourTask.Reset();
        NapkinTask.Reset();
        KitchenInteract.Reset();
    }

    public static void Reset()
    {
#if RATLAB_TRIALS
        Experimental = false;
#endif
        _goals?.Dispose();
        _goals = null;
        Progress = 0;
        ServiceAlerts.Reset();
        foreach (var card in Cards)
        {
            card.ClearTargets();
            card._finished = false;
            card.CompletedBy = null;
        }
        // 作者清理和纸团 Despawn 都可能同步开新局，旧调用不能再清理新局的机关。
        int round = Round.Id;
        ResetExternal();
        if (Round.Id != round)
            return;
        ToiletSupply.Reset();
        if (Round.Id == round)
            ResetStations();
    }
}
