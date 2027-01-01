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
    None = 0, Ovens = 1, Toilets = 2, Doors = 4, Candles = 8, Pour = 16, Sinks = 32,
    Heist = 64, Relight = 128, Paper = 256, Flour = 512, Napkins = 1024,
    All = Ovens | Toilets | Heist | Relight | Paper | Flour | Napkins,
    Priority = 1 << 30 // 抽法单独占高位，默认的 All 只含任务。
}

// InitGoals 会缓存一次，扣星后原版又按编号查询一次。两次都要拿到同一个完成者。
[HarmonyPatch]
internal sealed class ServiceTask : IGameGoalObject
{
    public const GameGoal Ovens = (GameGoal)1001, Toilets = (GameGoal)1002, Doors = (GameGoal)1003,
        Candles = (GameGoal)1004, Pour = (GameGoal)1005, Sinks = (GameGoal)1006,
        Heist = (GameGoal)1007, Relight = (GameGoal)1008, Paper = (GameGoal)1009,
        Flour = (GameGoal)1010, Napkins = (GameGoal)1011;
    private static readonly ServiceTask[] Cards =
    {
        new(Ovens), new(Toilets), new(Doors), new(Candles), new(Pour), new(Sinks), new(Heist), new(Relight),
        new(Paper), new(Flour), new(Napkins)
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

    // CheckWinConditions 正在遍历原版共享列表，这里不能重调 GetCurrentGoals 或 GoalIsActive。
    public bool IsCompleted => _goals != null && Round.Active && GoalLock.Until == 0 &&
        Revealed(GameGoal) && Observe();

    private bool Observe()
    {
        if (_finished)
            return true;
        if (!_goals.Tick(GameGoal, out var actor))
            return false;
        CompletedBy = actor;
        _finished = true;
        return true;
    }

    // 只有独立练习和隔离测试会启用旧试验。房规和网络消息都不能打开它。
    internal static bool Experimental { get; set; }
    private static bool Trial(GameGoal goal) => goal is Doors or Candles or Pour or Sinks;
    private static bool Unavailable(GameGoal goal) => Experimental ? goal is Flour or Napkins : Trial(goal);
    public static bool IsCustom(GameGoal goal) =>
        goal is Ovens or Toilets or Heist or Relight or Paper || (Experimental ? Trial(goal) : goal is Flour or Napkins);
    private static ServiceTask Card(GameGoal goal) => Cards[(int)goal - (int)Ovens];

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
            ResetStations();
        PaperTask.Attach();
        foreach (var card in Cards)
        {
            card.ClearTargets();
            if (IsCustom(card.GameGoal))
                __result.Add(card.GameGoal);
        }
    }

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), "GetObjectForGoal")]
    private static bool GetObjectForGoal(GameGoal goal, ref IGameGoalObject __result)
    {
        if (TarotGoal.For(goal) is IGameGoalObject credit && GameManager.instance.GoalCompleted(goal))
        {
            if (goal == Sinks)
                ServiceSinks.StopWater();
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
    public static void Draw(GameManager game, GoalPool pool = GoalPool.All) =>
        DrawCore(game, pool & (GoalPool.All | GoalPool.Priority), false);

    internal static void DrawExperimental(GameManager game, GoalPool pool) =>
        DrawCore(game, pool, true);

    private static void DrawCore(GameManager game, GoalPool pool, bool experimental)
    {
        Reset();
        const GoalPool known = GoalPool.All | GoalPool.Doors | GoalPool.Candles | GoalPool.Pour | GoalPool.Sinks;
        if ((pool & known) == GoalPool.None || !Round.Active || game != GameManager.instance ||
            game.ChosenGoals == null || game.ChosenGoals.Count == 0)
            return;
        Experimental = experimental;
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
                if (game.ChosenGoalsContains(Heist))
                    ServiceHeist.TryPrepare(game);
                if (!Experimental && game.ChosenGoalsContains(Flour))
                    FlourTask.TryPrepare(game);
                if (!Experimental && game.ChosenGoalsContains(Napkins) && !game.ChosenGoalsContains(Relight))
                    NapkinTask.TryPrepare(game);
                if (Experimental && game.ChosenGoalsContains(Candles))
                    TableCandles.TryPrepare(game);
                if (Experimental && game.ChosenGoalsContains(Pour))
                    ServicePour.TryPrepare(game);
                if (Experimental && game.ChosenGoalsContains(Sinks))
                    ServiceSinks.TryPrepare(game);
                _goals = new ServiceGoals();
                return;
            }
            if (goal is not (GameGoal.PlayTape or GameGoal.SleepingPill or GameGoal.OpenSafe))
                slots.Add(i);
        }
        if (slots.Count == 0)
            return;

        int seen = System.Math.Max(slots.Count, game.GetPickableGoals().Count - (chosen.Count - slots.Count));
        var hand = new GameGoal[slots.Count];
        for (int i = 0; i < slots.Count; i++)
            hand[i] = (GameGoal)chosen[slots[i]];

        // 只在开局已揭晓的可换主线中优先安排一项，不挪动受保护的原版任务。
        int openings = 0;
        if ((pool & GoalPool.Priority) != 0)
            while (openings < slots.Count && slots[openings] < 2 && slots[openings] < game.GoalCountVar.Value)
                openings++;
        var candidates = openings == 0 ? null : new List<GameGoal>(Cards.Length);

        void Offer(GameGoal goal, bool available)
        {
            if (!available)
                return;
            candidates?.Add(goal);
            int index = Random.Range(0, ++seen);
            // 原版多抽一项作为备用。回头点灯与旧吹烛、接酒、两边放水只替换主线。
            if (index < hand.Length &&
                (goal is not (Relight or Candles or Pour or Sinks) || slots[index] < game.GoalCountVar.Value))
                hand[index] = goal;
        }

        Offer(Ovens, (pool & GoalPool.Ovens) != 0 && ServiceGoals.CanCook());
        Offer(Toilets, (pool & GoalPool.Toilets) != 0 && ServiceGoals.CanClog());
        Offer(Heist, (pool & GoalPool.Heist) != 0 && ServiceHeist.TryPrepare(game));
        Offer(Paper, (pool & GoalPool.Paper) != 0 && PaperTask.CanOffer());
        // 旧吹烛专项独占桌烛，正式抽签入口会先滤掉它的开关。
        Offer(Relight, (pool & GoalPool.Relight) != 0 && (pool & GoalPool.Candles) == 0 &&
            slots[0] < game.GoalCountVar.Value && RelightTask.TryPrepare(game));
        if (!Experimental)
        {
            Offer(Flour, (pool & GoalPool.Flour) != 0 && FlourTask.TryPrepare(game));
            // 点灯和烧餐巾不能同局。备用位也算在内，优先补位不能再把另一项抽回来。
            Offer(Napkins, (pool & GoalPool.Napkins) != 0 && System.Array.IndexOf(hand, Relight) < 0 &&
                NapkinTask.TryPrepare(game));
            if (System.Array.IndexOf(hand, Napkins) >= 0)
                candidates?.Remove(Relight);
        }
        Offer(Doors, (pool & GoalPool.Doors) != 0 && ServiceGoals.CanUseDoors());
        Offer(Candles, (pool & GoalPool.Candles) != 0 && slots[0] < game.GoalCountVar.Value &&
            TableCandles.TryPrepare(game));
        Offer(Pour, (pool & GoalPool.Pour) != 0 && slots[0] < game.GoalCountVar.Value &&
            ServicePour.TryPrepare(game));
        // 两项都占洗手间，正常抽中的一方优先。双厕还要等最后一次补纸，失败才让放水递补。
        bool deferSinks = System.Array.IndexOf(hand, Toilets) >= 0;
        Offer(Sinks, (pool & GoalPool.Sinks) != 0 && !deferSinks && slots[0] < game.GoalCountVar.Value &&
            ServiceSinks.TryPrepare(game));
        if (System.Array.IndexOf(hand, Sinks) >= 0)
            candidates?.Remove(Toilets);

        // 先保留正常抽签的结果。提前后面的扩展时，原位置仍用原版任务。
        void Prioritize()
        {
            if (candidates == null || candidates.Count == 0 || System.Array.FindIndex(hand, 0, openings, IsCustom) >= 0)
                return;
            var goal = candidates[candidates.Count == 1 ? 0 : Random.Range(0, candidates.Count)];
            int previous = System.Array.IndexOf(hand, goal);
            if (previous >= 0)
                hand[previous] = (GameGoal)chosen[slots[previous]];
            hand[openings == 1 ? 0 : Random.Range(0, openings)] = goal;
        }

        Prioritize();
        // 入池时只查供给能力。最终入选才补纸，失败则撤回双厕，让其他合格项递补。
        int toilets = System.Array.IndexOf(hand, Toilets);
        if (toilets >= 0 && !ToiletPair.Prepare())
        {
            hand[toilets] = (GameGoal)chosen[slots[toilets]];
            candidates?.Remove(Toilets);
            if (deferSinks && candidates != null && (pool & GoalPool.Sinks) != 0 && ServiceSinks.TryPrepare(game))
                candidates.Add(Sinks);
            Prioritize();
        }
        for (int i = 0; i < hand.Length; i++)
        {
            if (!IsCustom(hand[i]))
                continue;
            _goals ??= new ServiceGoals();
            chosen[slots[i]] = (int)hand[i];
        }
        if (!game.ChosenGoalsContains(Candles))
            TableCandles.Reset();
        if (!game.ChosenGoalsContains(Pour))
            ServicePour.Reset();
        if (!game.ChosenGoalsContains(Sinks))
            ServiceSinks.Reset();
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
        Flour when !Experimental => TaskProgress.Flour(Progress),
        Napkins when !Experimental => TaskProgress.Napkins(Progress),
        Doors when Experimental => TaskProgress.Doors(Progress),
        Candles => TableCandles.Status,
        Pour => Round.Active ? ServicePour.Status : TaskProgress.Pour(Progress),
        Sinks => ServiceSinks.Status,
        _ => 0
    };

    public static void Receive(int packed)
    {
        if (!Round.Active && (Experimental ? TaskProgress.Valid(packed) : TaskProgress.ValidMatch(packed)))
        {
            int pulls = Status(Paper);
            Progress = packed;
            if (Session.Epoch == 0)
            {
                ResetStations();
                ServiceAlerts.Reset();
                return;
            }
            if (!Experimental && Status(Paper) > pulls)
                PaperTask.PullEffect();
            if (!Experimental && Status(Flour) != 0)
                FlourDust.Receive(Status(Flour));
            ServiceAlerts.Notify();
        }
    }

    private void ClearTargets()
    {
        _targets = null;
        _nextScan = 0;
    }

    // 侦察在各端按本人位置选点。找到后复用场景对象，进度只读房主同步的状态。
    internal static Component FindNearest(GameGoal goal, Vector3 origin)
    {
        if (!IsCustom(goal) || !Revealed(goal))
            return null;
        if (goal == Candles)
            return TableCandles.Nearest(origin);
        if (goal == Relight)
            return RelightTask.Nearest(origin);
        if (goal == Paper)
            return PaperTask.Nearest();
        if (goal == Flour)
            return FlourTask.Nearest(origin);
        if (goal == Napkins)
            return NapkinTask.Nearest(origin);
        if (goal == Pour)
            return ServicePour.Nearest(origin);
        if (goal == Sinks)
            return ServiceSinks.Nearest(origin);
        if (goal == Heist)
            return ServiceHeist.Nearest(origin);
        var card = Card(goal);
        if (card._targets == null && !ServiceGoals.ScanDue(ref card._nextScan))
            return null;
        var targets = card._targets ??= goal switch
        {
            Ovens => OvenPair.Find(),
            Toilets => Object.FindObjectsByType<ClogToiletInteractable>(FindObjectsSortMode.None),
            _ => ServiceGoals.FindDoors()
        };
        if (targets == null || targets.Length != (goal == Doors ? 3 : 2))
            return null;
        int status = Status(goal);
        float shortest = float.PositiveInfinity;
        Component nearest = null;
        for (int i = 0; i < targets.Length; i++)
        {
            var target = targets[i];
            if (!target || !target.IsSpawned || !target.isActiveAndEnabled || !Pending(target, i, status))
                continue;
            float distance = (target.transform.position - origin).sqrMagnitude;
            if (distance >= shortest)
                continue;
            shortest = distance;
            nearest = target;
        }
        return nearest;
    }

    private static bool Pending(Interactable target, int index, int status) => target switch
    {
        MicrowaveTimerInteractable oven => oven.MicrowaveDoor && oven.MicrowaveDoor.IsSpawned &&
            oven.MicrowaveDoor.isActiveAndEnabled && status != (int)OvenProgress.Done &&
            status != (int)(index == 0 ? OvenProgress.Kitchen : OvenProgress.Storage),
        ClogToiletInteractable bowl => bowl.ClogCheckCollider && bowl.ClogCheckCollider.enabled &&
            bowl.ClogCheckCollider.gameObject.activeInHierarchy &&
            (bowl.IsMaleToilet ? TaskProgress.Male(status) : TaskProgress.Female(status)) < TaskProgress.PerToilet,
        BigRotatingDoorInteractable door => door.CanBeInteractedBy(null) && status is not (2 or 3 or 9) &&
            ServiceGoals.Gap(door) == (status == 8 || status >= 10),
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
        int ovens = _goals.OvenRearm ? 9 : (int)_goals.OvenState;
        int next = Experimental ? ExperimentalProgress(ovens) :
            TaskProgress.PackMatch(ovens, _goals.ToiletState, FlourTask.Status, NapkinTask.Status,
                PaperTask.Status, RelightTask.Status);
        bool changed = Progress != next;
        Progress = next;
        ServiceAlerts.Notify();
        return changed;
    }

    private static int ExperimentalProgress(int ovens)
    {
        double remaining = System.Math.Min(TaskProgress.DoorSeconds, _goals.DoorRemaining);
        int doors = _goals.DoorRearm ? 8 : remaining > 0 ? 10 + (int)System.Math.Ceiling(remaining * 10) :
            _goals.DoorCount;
        return TaskProgress.Pack(ovens, _goals.ToiletState, doors, ServicePour.Status, RelightTask.Status);
    }

    private static void ResetStations()
    {
        TableCandles.Reset();
        ServicePour.Reset();
        ServiceSinks.Reset();
        ServiceHeist.Reset();
        RelightTask.Reset();
        PaperTask.Reset();
        FlourTask.Reset();
        NapkinTask.Reset();
        KitchenInteract.Reset();
    }

    public static void Reset()
    {
        Experimental = false;
        _goals?.Dispose();
        _goals = null;
        Progress = 0;
        ServiceAlerts.Reset();
        ToiletSupply.Reset();
        ResetStations();
        foreach (var card in Cards)
        {
            card.ClearTargets();
            card._finished = false;
            card.CompletedBy = null;
        }
    }
}
