using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>给已揭晓的目标和当前需要的实物加粗边。普通拾取物、鼠身和帽子仍用原版细边。</summary>
[HarmonyPatch]
internal static partial class TaskOutline
{
    private static readonly TaskStep Steps = new();
    private static readonly List<GameGoal> Active = new();
    private static readonly List<Renderer> Parts = new(), Lines = new(), Next = new(), Added = new();
    private static readonly List<PickUpInteractable> LooseItems = new();
    private static SmellovisionUpdater _updater;
    private static RatController _rat;
    private static PickUpInteractable _held;
    private static PickUpInteractable[] _pickups;
    private static int _progress, _heistCarried;
    private static float _next;

    // 两个任务可以用同一种材料。每次刷新最多为它们取一份拾取物列表。
    private static PickUpInteractable[] Pickups => _pickups ??= TaskStep.FindPickups();

#if RATLAB_PRACTICE
    internal static bool Emphasized(Renderer part) => Lines.Contains(part);
#endif

    private static bool CanSee(RatController rat) => rat && rat.IsSpawned && !RatStatus.Dead(rat) &&
        !GameCamera.instance.InFreeModeOrEndOfGame && !LocalView.IsMole && !PuppetView.Watching(rat) &&
        !Duel.Contains(rat) && !Gamble.Contains(rat);

    [HarmonyPostfix, HarmonyPatch(typeof(SmellovisionUpdater), "Update")]
    private static void Add(SmellovisionUpdater __instance)
    {
        // 原版 Update 刚刚清空并重建了名单，只登记本帧由我们追加的部分。
        Added.Clear();
        if (!(Plugin.Active || LocalView.InMatch) ||
            GameManager.instance.GetControlledPlayerController() is not RatController rat || !CanSee(rat))
        {
            Reset();
            return;
        }

        var goals = Steps.CurrentGoals();
        int heistCarried = ServiceHeist.CarriedMask;
        if (_rat != rat || _held != rat.HeldObject || _progress != ServiceTask.Progress ||
            _heistCarried != heistCarried || !SameGoals(goals) || LooseItems.Exists(static p => !p || p.HeldBy))
            _next = 0;
        _updater = __instance;
        if (ServiceGoals.ScanDue(ref _next))
        {
            (_rat, _held, _progress, _heistCarried) = (rat, rat.HeldObject, ServiceTask.Progress, heistCarried);
            Collect(goals, rat);
        }
        var shown = __instance.CustomPass.HighlightRenderers;
        foreach (var line in Next)
            if (line && !shown.Contains(line))
            {
                shown.Add(line);
                Added.Add(line);
            }
    }

    private static bool SameGoals(List<GameGoal> goals)
    {
        if (goals.Count != Active.Count)
            return false;
        for (int i = 0; i < goals.Count; i++)
            if (goals[i] != Active[i])
                return false;
        return true;
    }

    private static void Collect(List<GameGoal> goals, RatController rat)
    {
        Active.Clear();
        Active.AddRange(goals);
        Lines.Clear();
        Next.Clear();
        LooseItems.Clear();
        foreach (var goal in goals)
        {
            if (ServiceTask.IsCustom(goal))
            {
                var step = TaskStep.Find(goal, rat, out var place, static () => Pickups);
                Include(step, Next);
                if (place && place != step)
                    Include(place, Lines);
                continue;
            }

            // 原版偷戒指标记挂在盒子上，真正要捡的戒指可能已被移走。
            if (goal != GameGoal.StealRing)
                foreach (var target in HighlightIfActive.All)
                    if (target && target.Goal == goal && target.gameObject.activeInHierarchy)
                        foreach (var part in target.MyRenderers)
                            Include(part, Lines);
            AddMaterials(goal, rat);
        }
        foreach (var part in Next)
            if (!Lines.Contains(part))
                Lines.Add(part);
        _pickups = null;
    }

    private static void Include(Component target, List<Renderer> lines)
    {
        if (!target)
            return;
        if (target is Renderer part)
        {
            IncludePart(part, lines);
            return;
        }
        target.GetComponentsInChildren(false, Parts);
        foreach (var child in Parts)
        {
            if (target is ClogToiletInteractable bowl && bowl.Propjes.Contains(child.gameObject))
                continue;
            IncludePart(child, lines);
        }
        Parts.Clear();
    }

    private static void IncludePart(Renderer part, List<Renderer> lines)
    {
        // 线索只描纸，不描密码和号码。粒子、文字和屏幕控件不属于实物的外轮廓。
        if (part is not (MeshRenderer or SkinnedMeshRenderer) || !part ||
            part.TryGetComponent<TMP_Text>(out _) || part.TryGetComponent<TMP_SubMesh>(out _) || lines.Contains(part))
            return;
        var item = part.GetComponentInParent<PickUpInteractable>();
        if (item)
        {
            if (item.HeldBy)
                return;
            if (!LooseItems.Contains(item))
                LooseItems.Add(item);
        }
        lines.Add(part);
    }

    // 镜头可能在 Update 之后切换。按最终视角限距，避免幽灵或观战者沿用上一帧。
    [HarmonyPostfix, HarmonyPatch(typeof(GameCamera), "LateUpdate")]
    private static void Draw()
    {
        if (!_updater)
            return;
        if (!_updater.isActiveAndEnabled ||
            GameManager.instance.GetControlledPlayerController() != _rat || !CanSee(_rat))
        {
            Reset();
            return;
        }
        TaskOutlinePass.Show(_updater, Lines);
    }

    internal static void Reset()
    {
        if (ReferenceEquals(_updater, null))
            return;
        if (_updater)
            foreach (var part in Added)
                _updater.CustomPass.HighlightRenderers.Remove(part);
        Added.Clear();
        Active.Clear();
        Lines.Clear();
        Next.Clear();
        LooseItems.Clear();
        _pickups = null;
        _updater = null;
        _held = null;
        _rat = null;
        _next = 0;
        TaskOutlinePass.Clear();
    }
}
