using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace RatLab.Advanced;

// 场景里只有原版叹号，大的是警报，小的是鼠刚才在这儿。是什么、在哪用原版键帽那种黑牌写。
// 投影、贴边和退场都归原版的 AlertMessageElement 管。
internal static partial class NativeHud
{
    // 使用原版当前任务列表和目标引用，只显示已揭晓的任务，不泄露后续抽签。
    internal static readonly AccessTools.FieldRef<GameManager, Dictionary<GameGoal, IGameGoalObject>> Targets =
        AccessTools.FieldRefAccess<GameManager, Dictionary<GameGoal, IGameGoalObject>>("goalToObject");
    private static readonly TaskStep ScoutSteps = new();
    private static AlertMessageElement _objective;
    private static GameGoal _markedGoal;
    private static int _markedStatus;
    private static TextMeshProUGUI _objectiveLabel;
    private static TextMeshProUGUI _cageLabel;
    private static readonly Dictionary<ulong, (AlertMessageElement Pin, TextMeshProUGUI Label, int Seconds, int Frame)> Poisoned = new();
    private static readonly List<ulong> Cured = new();

    // 队友被药夹夹中后，其他老鼠看到它身上写着中毒和剩余秒数，知道该去救谁。厨师和中毒的鼠自己不显示。
    private static void DrawPoisoned(RatController viewer)
    {
        if (!viewer && Poisoned.Count == 0)
            return;
        if (viewer)
            foreach (var rat in GameManager.instance.RatControllers)
            {
                if (!rat || rat == viewer || !rat.CharacterController || !TrapView.ShowPoisonMarker(rat) ||
                    rat.RatStateVar.Value == RatController.RatState.Dead)
                    continue;
                ulong id = rat.NetworkObjectId;
                int seconds = Mathf.CeilToInt(TrapView.PoisonLeft(rat));
                Poisoned.TryGetValue(id, out var mark);
                if (!mark.Pin)
                    mark.Pin = Place("ratlab-poison-" + id, Text.Format("poison.mark", seconds), out mark.Label);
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
            foreach (var goal in ScoutSteps.CurrentGoals())
            {
                var target = ServiceTask.IsCustom(goal) ? TaskStep.Destination(goal, origin, rat.HeldObject) :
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
            _objective = Place("ratlab-goal-" + selected, ObjectiveName(selected), out _objectiveLabel);
        }
        else if (_markedStatus != status)
            HudArt.Set(_objectiveLabel, ObjectiveName(selected));
        _markedStatus = status;
        _objective.WorldPos = nearest.transform.position;
        _objective.ResetTime();
    }

    private static AlertMessageElement Place(string id, string caption, out TextMeshProUGUI label)
    {
        var marker = NewPoint(GameCanvas.instance.GetScreen<GameScreen>(), id);
        marker.SetAngle = false;
        marker.ShakeTime = float.MaxValue;
        foreach (var layer in marker.GetComponentsInChildren<Graphic>(true))
            layer.enabled = false;
        label = Word(marker, caption, 0);
        return marker;
    }

    // 牌子和字号都照右下角原版的键帽。叹号圆圈的半径是 35，牌子在它下面。
    private static TextMeshProUGUI Word(AlertMessageElement marker, string caption, float drop = 62)
    {
        var plate = HudArt.Rect(marker.transform, "Plate", HudArt.Mid, 0, 0, 0, KeyHeight);
        var cap = GameCanvas.instance.GetScreen<GameScreen>().InteractElements[0].ControlText.transform.parent.GetComponent<Image>();
        var paper = HudArt.Paint(plate, cap.sprite, cap.color);
        paper.type = cap.type;
        paper.pixelsPerUnitMultiplier = cap.pixelsPerUnitMultiplier;
        var label = HudArt.SingleLine(HudArt.Rect(plate, "Word", HudArt.Mid, 0, 0, 560, KeyHeight),
            HudArt.KeySize, HudArt.KeySize, Color.white, TextAlignmentOptions.Center);
        label.fontStyle = FontStyles.Normal;
        HudArt.Set(label, caption);
        Seat(marker);
        var seat = marker.GetComponent<MarkerSeat>();
        (seat.Plate, seat.Label, seat.Drop) = (plate, label, drop);
        return label;
    }

    private const float KeyHeight = 42, KeyPadding = 12;

    // 只有说清出了什么事会改变厨师怎么做时，叹号下才加两到四个字。
    internal static void Source(AlertMessageElement marker, string key) => Word(marker, Text[key]);

    // 放逐者圈上的叹号由 AimFx 立在地上，不挪。
    internal static void Seat(AlertMessageElement marker)
    {
        if (!marker.TryGetComponent<MarkerSeat>(out _) && marker.Id?.StartsWith(Ring, System.StringComparison.Ordinal) != true)
            marker.gameObject.AddComponent<MarkerSeat>();
    }

    internal const string Ring = "ratlab-ring-";

    // 原版把画面外的目标贴到离边 5% 的地方，正好压住评分框、技能条和按键行。原版在 LateUpdate 里投影，
    // 这里随后把标记挪到这些区域外面，再摆它的牌子。牌子不出画面，也不盖准星。
    [DefaultExecutionOrder(500)]
    private sealed class MarkerSeat : MonoBehaviour
    {
        private const float Radius = 35;
        private static readonly Vector3[] Corners = new Vector3[4];
        private static readonly Rect[] Taken = new Rect[2];
        private static int _frame;
        internal RectTransform Plate;
        internal TextMeshProUGUI Label;
        internal float Drop;

        private void LateUpdate()
        {
            if (!_screen || _screen.transform is not RectTransform view || transform.localScale.x < .01f)
                return;
            if (_frame != Time.frameCount)
            {
                _frame = Time.frameCount;
                Measure(view);
            }
            float scale = Mathf.Max(transform.parent.localScale.x, transform.lossyScale.x / view.lossyScale.x);
            Vector2 point = view.InverseTransformPoint(transform.position);
            if (Drop > 0 || !Plate)
            {
                point = Free(view.rect, point, Vector2.one * (Radius * scale));
                transform.position = view.TransformPoint(point);
            }
            if (!Plate)
                return;
            Plate.sizeDelta = new Vector2(Label.preferredWidth + KeyPadding * 2, KeyHeight);
            var half = Plate.sizeDelta * (.5f * scale);
            var area = view.rect;
            var below = Fit(area, point + Vector2.down * (Drop * scale), half);
            // 下面没地方就放到叹号上面。
            if (Drop > 0 && below.y > point.y - Radius * scale)
                below = Fit(area, point + Vector2.up * (Drop * scale), half);
            // 对准那个地方时准星正好压在字上，这时让到准星下面。
            var aim = area.center;
            if (Mathf.Abs(below.x - aim.x) < half.x + 8 && Mathf.Abs(below.y - aim.y) < half.y + 10)
                below.y = aim.y - half.y - 10;
            Plate.SetPositionAndRotation(view.TransformPoint(below), view.rotation);
        }

        private static Vector2 Fit(Rect area, Vector2 point, Vector2 half)
        {
            half += Vector2.one * 6;
            point.x = Mathf.Clamp(point.x, area.xMin + half.x, area.xMax - half.x);
            point.y = Mathf.Clamp(point.y, area.yMin + half.y, area.yMax - half.y);
            return Free(area, point, half);
        }

        // 往上和往画面中间，哪边近就挪到哪边。
        private static Vector2 Free(Rect area, Vector2 point, Vector2 half)
        {
            foreach (var taken in Taken)
            {
                if (point.x + half.x <= taken.xMin || point.x - half.x >= taken.xMax ||
                    point.y + half.y <= taken.yMin || point.y - half.y >= taken.yMax)
                    continue;
                float up = taken.yMax + half.y - point.y;
                float side = taken.center.x < area.center.x ? taken.xMax + half.x - point.x : taken.xMin - half.x - point.x;
                if (up <= Mathf.Abs(side))
                    point.y += up;
                else
                    point.x += side;
            }
            return point;
        }

        private static void Measure(RectTransform view)
        {
            Rect left = default, right = default;
            Cover(view, _screen.RatStatusPanel, ref left);
            Cover(view, _screen.HungerBar.transform.parent, ref left);
            Cover(view, _screen.SprintBar.transform.parent, ref left);
            if (_root && _root.gameObject.activeInHierarchy)
                foreach (RectTransform row in _root)
                {
                    Cover(view, row, ref left);
                    Cover(view, row.Find("Keycap"), ref left);
                }
            foreach (var row in _screen.InteractElements)
            {
                Cover(view, row.InteractText.transform, ref right);
                Cover(view, row.ControlText.transform.parent, ref right);
            }
            (Taken[0], Taken[1]) = (left, right);
        }

        private static void Cover(RectTransform view, Transform part, ref Rect area)
        {
            if (!part || !part.gameObject.activeInHierarchy)
                return;
            ((RectTransform)part).GetWorldCorners(Corners);
            Vector2 min = view.InverseTransformPoint(Corners[0]), max = view.InverseTransformPoint(Corners[2]);
            // 状态行的框比字宽得多，只算有字的那一段。
            if (part.TryGetComponent<TextMeshProUGUI>(out var text) && text.alignment == TextAlignmentOptions.Left)
                max.x = min.x + Mathf.Min(max.x - min.x, text.preferredWidth * part.lossyScale.x / view.lossyScale.x);
            area = area.size == Vector2.zero ? Rect.MinMaxRect(min.x, min.y, max.x, max.y) :
                Rect.MinMaxRect(Mathf.Min(area.xMin, min.x), Mathf.Min(area.yMin, min.y), Mathf.Max(area.xMax, max.x), Mathf.Max(area.yMax, max.y));
        }
    }

    private static void DrawCageMoved(int site)
    {
        string place = CageMove.Name(site);
        RatLab.API.Panel.Notify(Text.Format("cage.moved", place));
        // 搬到哪一间由右上的消息说，现场只写「鼠笼」。
        var marker = Place("ratlab-cage", Text["cage.marker"], out _cageLabel);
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
            return ReportPoint(screen, cast.Actor, point, $"ratlab-hunt-{cast.Actor}-{Time.frameCount}", left);

        // 监听首个命中可能先于本帧的监听状态到达。
        bool shepherd = LocalView.TryGetState(chef, out var state) && state.Style == ChefStyle.Shepherd;
        var marker = ReportPoint(screen, cast.Actor, point, $"ratlab-echo-{cast.Actor}",
            Mathf.Min(left, shepherd ? ShepherdJump.MarkerSeconds : EchoChef.MarkerSeconds));
        ChefMovement.Report(marker, cast);
        return marker;
    }

    // 鼠的位置用六成大小的叹号，不响也不跳，越旧越淡。同一只鼠只留一个，新的位置顶掉旧的。
    private const float SmallMark = .6f;
    private static readonly Dictionary<ulong, AlertMessageElement> Spotted = new();
    private static Transform _small;

    private static AlertMessageElement ReportPoint(GameScreen screen, ulong rat, Vector3 point, string id, float seconds)
    {
        if (Spotted.TryGetValue(rat, out var old))
            HudArt.DestroyOwned(old);
        // 原版每帧改写标记自己的缩放，所以缩小套在外面一层上。
        if (!_small)
        {
            _small = new GameObject("RatLab Small marks", typeof(RectTransform)).transform;
            _small.SetParent(screen.AlertMessageParent, false);
            _small.localScale = Vector3.one * SmallMark;
        }
        var marker = Spotted[rat] = NewPoint(screen, id);
        marker.transform.SetParent(_small, false);
        marker.WorldPos = point;
        marker.MaxTime = seconds;
        marker.SetAngle = false;
        marker.ShakeTime = float.MaxValue;
        foreach (var layer in marker.GetComponentsInChildren<Graphic>(true))
            layer.CrossFadeAlpha(.32f, seconds, false);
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
        Alert(screen, point, null, 1.5f);
        Notify(Text["sentry.alert"]);
    }

    private static void MarkSound(in Frame state, float signal)
    {
        // 第二声首个位置随命中帧到达，帧里没有编号，按最近的鼠认。
        var point = new Vector3(state.X, state.Y, state.Z);
        ulong nearest = 0;
        float shortest = float.PositiveInfinity;
        foreach (var rat in GameManager.instance.RatControllers)
        {
            if (!rat || !rat.CharacterController)
                continue;
            float distance = (rat.CharacterController.transform.position - point).sqrMagnitude;
            if (distance < shortest)
                (nearest, shortest) = (rat.NetworkObjectId, distance);
        }
        ReportPoint(_screen, nearest, point, $"ratlab-echo-{nearest}", Mathf.Min(signal, EchoChef.MarkerSeconds));
    }
}

internal static partial class PoisonAlarm
{
    // 原版空 ID 每次同步追加一个新锚点。只在毒饵私信调用返回时认领这一个。
    static partial void MarkSource(GameScreen screen, Vector3 point)
    {
        var parent = screen.AlertMessageParent;
        if (parent.GetChild(parent.childCount - 1).TryGetComponent<AlertMessageElement>(out var marker) && marker.WorldPos == point)
            NativeHud.Source(marker, "poison.source");
    }
}
