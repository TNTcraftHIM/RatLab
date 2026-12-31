using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Advanced;

internal static partial class NativeHud
{
    // 使用原版当前任务列表和目标引用，只显示已揭晓的任务，不泄露后续抽签。
    private static readonly AccessTools.FieldRef<GameManager, Dictionary<GameGoal, IGameGoalObject>> Targets =
        AccessTools.FieldRefAccess<GameManager, Dictionary<GameGoal, IGameGoalObject>>("goalToObject");
    private static AlertMessageElement _objective;
    private static GameGoal _markedGoal;
    private static int _markedStatus;
    private static TextMeshProUGUI _objectiveLabel;
    private static TextMeshProUGUI _cageLabel;
    private static int _cageSite;
    private static readonly Dictionary<ulong, (AlertMessageElement Pin, TextMeshProUGUI Label, int Seconds, int Frame)> Poisoned = new();
    private static readonly List<ulong> Cured = new();

    // 队友被药夹夹中后，其他老鼠看到它身上的路标和剩余秒数，知道该去救谁。厨师和中毒的鼠自己不显示。
    private static void DrawPoisoned(RatController viewer)
    {
        if (!viewer && Poisoned.Count == 0)
            return;
        if (viewer)
            foreach (var rat in GameManager.instance.RatControllers)
            {
                if (!rat || rat == viewer || !rat.CharacterController || !TrapView.Poisoned(rat) ||
                    rat.RatStateVar.Value == RatController.RatState.Dead)
                    continue;
                ulong id = rat.NetworkObjectId;
                int seconds = Mathf.CeilToInt(TrapView.PoisonLeft(rat));
                Poisoned.TryGetValue(id, out var mark);
                if (!mark.Pin)
                {
                    mark.Pin = Pin("ratlab-poison-" + id, Text.Format("poison.mark", seconds), out mark.Label);
                    Signpost(mark.Pin, mark.Label);
                }
                else if (mark.Seconds != seconds)
                    HudArt.Set(mark.Label, Text.Format("poison.mark", seconds));
                mark.Pin.WorldPos = rat.CharacterController.bounds.center;
                mark.Pin.ResetTime();
                Poisoned[id] = (mark.Pin, mark.Label, seconds, Time.frameCount);
            }
        Cured.Clear();
        foreach (var pair in Poisoned)
            if (!viewer || pair.Value.Frame != Time.frameCount)
                Cured.Add(pair.Key);
        foreach (ulong id in Cured)
        {
            HudArt.DestroyOwned(Poisoned[id].Pin);
            Poisoned.Remove(id);
        }
    }

    private static string ObjectiveName(GameGoal goal) =>
        PlanElement.GetGoalText(goal, preferShort: true).TrimStart('•', '·', ' ');

    private static void DrawObjectives(RatController rat)
    {
        if (!rat && !_objective)
            return;
        Component nearest = null;
        GameGoal selected = default;
        if (rat)
        {
            var game = GameManager.instance;
            Vector3 origin = rat.CharacterController.transform.position;
            float shortest = float.PositiveInfinity;
            var items = Targets(game);
            foreach (var goal in game.GetCurrentGoals())
            {
                var target = ServiceTask.IsCustom(goal) ? ServiceTask.FindNearest(goal, origin) :
                    items.TryGetValue(goal, out var item) ? item as Component : null;
                if (!target)
                    continue;
                float distance = (target.transform.position - origin).sqrMagnitude;
                if (distance >= shortest)
                    continue;
                shortest = distance;
                selected = goal;
                nearest = target;
            }
        }

        if (_objective && (!nearest || _markedGoal != selected))
        {
            HudArt.DestroyOwned(_objective);
            _objective = null;
            _objectiveLabel = null;
        }
        if (!nearest)
            return;
        // 沿用标记。进度或客机收到的布局改变时，才刷新短标题。
        int status = ServiceTask.IsCustom(selected) ? TaskBook.DisplayRevision(selected) : Restaurant.Layout;
        if (!_objective)
        {
            _markedGoal = selected;
            _objective = Pin("ratlab-goal-" + selected, ObjectiveName(selected),
                out _objectiveLabel, ServiceTask.IsCustom(selected) ? 380 : 290);
            Signpost(_objective, _objectiveLabel);
        }
        else if (_markedStatus != status)
            HudArt.Set(_objectiveLabel, ObjectiveName(selected));
        _markedStatus = status;
        _objective.WorldPos = nearest.transform.position;
        _objective.ResetTime();
    }

    private static AlertMessageElement Pin(string id, string caption, out TextMeshProUGUI label, float width = 290)
    {
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var marker = NewPoint(screen, id);
        label = HudArt.SingleLine(HudArt.Rect(marker.transform, "Goal", HudArt.Mid, 0, -42, width, 34),
            22, 16, HudArt.Gold, TextAlignmentOptions.Center, true);
        HudArt.Set(label, caption);
        return marker;
    }

    private static void DrawCageMoved(int site)
    {
        string place = CageMove.Name(site);
        RatLab.API.Panel.Notify(Text.Format("cage.moved", place));
        _cageSite = site;
        var marker = Pin("ratlab-cage", Text.Format("cage.marker", place), out _cageLabel);
        Signpost(marker, _cageLabel);
        marker.WorldPos = GameManager.instance.RatCage.transform.position;
        // 网络物体的位置可能迟于房主的状态消息。先按原版笼位定位。
        foreach (var spot in Object.FindObjectsByType<CageSpawn>(FindObjectsSortMode.None))
            if ((int)spot.Location == site)
            {
                marker.WorldPos = spot.transform.position;
                break;
            }
        marker.MaxTime = 5f;
    }

    private static void DrawEcho(Cast cast) => PointMarker(cast, false);

    internal static AlertMessageElement HuntMarker(Cast cast) => PointMarker(cast, true);

    private static AlertMessageElement PointMarker(Cast cast, bool hunt)
    {
        var game = GameManager.instance;
        if (!game || game.GetControlledPlayerController() is not ChefController chef || !GameCanvas.instance)
            return null;
        float left = Left(cast.Start, game.NetworkManager.ServerTime.Time);
        if (left <= 0f)
            return null;
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        if (!screen)
            return null;
        var point = new Vector3(cast.X, cast.Y, cast.Z);
        if (hunt)
            return ReportPoint(screen, point, $"ratlab-hunt-{cast.Actor}-{Time.frameCount}", left, sound: HuntSound);

        // 监听首个命中可能先于本帧的监听状态到达。一次敲锅只响一次，后续位置与内鬼报点静默。
        bool current = LocalView.TryGetState(chef, out var state);
        left = Mathf.Min(left, current && state.Style == ChefStyle.Shepherd ? ShepherdJump.MarkerSeconds : EchoChef.MarkerSeconds);
        if (current && state.Style == ChefStyle.Listen &&
            state.Cue is Cue.Windup or Cue.Listening or Cue.Heard && _heardSequence != state.Sequence)
        {
            _heardSequence = state.Sequence;
            return ReportPoint(screen, point, $"ratlab-echo-{cast.Actor}-{state.Sequence}", left, sound: true);
        }
        var marker = ReportPoint(screen, point, $"ratlab-echo-{cast.Actor}", left, sound: false);
        ChefMovement.Report(marker, cast);
        return marker;
    }

#if RATLAB_PRACTICE
    private const bool HuntSound = false;
#else
    private const bool HuntSound = true;
#endif

    private static AlertMessageElement ReportPoint(GameScreen screen, Vector3 point, string id, float seconds, bool sound)
    {
        var marker = sound ? Alert(screen, point, id, seconds) : NewPoint(screen, id);
        if (!sound)
        {
            marker.WorldPos = point;
            marker.MaxTime = seconds;
        }
        LastPosition(marker);
        return marker;
    }

    // 放逐者的圈亮着时，所有人看到原版感叹号，并在圈的位置听到原版提示音。感叹号怎么立在地上见 AimFx.Stand。
    internal static AlertMessageElement RingAlert(Vector3 point, string id, float seconds) =>
        GameCanvas.instance && !GameCanvas.instance.ShowLoadingScreen && GameCanvas.instance.CurrentScreen is GameScreen screen ?
            Alert(screen, point, id, seconds) : null;

    private static AlertMessageElement NewPoint(GameScreen screen, string id)
    {
        var marker = Object.Instantiate(screen.AlertMessageElementPrefab);
        marker.Id = id;
        marker.transform.SetParentClean(screen.AlertMessageParent);
        return marker;
    }

    // 原版在显示方向标记时一并播放警报。只在接收端调用，不广播给其他人。
    private static AlertMessageElement Alert(GameScreen screen, Vector3 point, string id, float seconds)
    {
        screen.ShowAlertMessage(point, id);
        var group = screen.AlertMessageParent;
        if (group.childCount == 0)
            return null;
        var marker = group.GetChild(group.childCount - 1).GetComponent<AlertMessageElement>();
        if (!marker || marker.Id != id)
            return null;
        marker.MaxTime = seconds;
        return marker;
    }

    private static void DrawSentry(Vector3 point)
    {
        var game = GameManager.instance;
        if (!game || game.GetControlledPlayerController() is not ChefController ||
            !GameCanvas.instance || GameCanvas.instance.CurrentScreen is not GameScreen screen)
            return;
        HudAlertSource.Attach(Alert(screen, point, null, 1.5f), HudAlertSource.Sentry);
        Notify(Text["sentry.alert"]);
    }

    private static void MarkSound(in Frame state, float signal)
    {
        // 第二声首个位置随命中帧到达。原版碰到同名标记只重置计时。
        string id = $"ratlab-{_screen.GetInstanceID()}-{state.Sequence}-{(int)state.Cue}";
        ReportPoint(_screen, new Vector3(state.X, state.Y, state.Z), id, Mathf.Min(signal, EchoChef.MarkerSeconds), sound: true);
    }
}
