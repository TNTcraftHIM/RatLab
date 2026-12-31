using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace RatLab.Advanced;

internal static partial class NativeHud
{
    private static readonly List<(ulong Actor, AlertMessageElement Pin, TextMeshProUGUI Label, string Name)> MoleMarks = new();
    private static readonly List<Vector2> MolePositions = new();
    private static string _moleResult;
    private static double _moleDeadline, _moleMissDeadline;
    // 32 个字母或 20 个汉字的名字，缩到最小的 16 号正好写全。
    private const float MoleLabelWidth = 340;

    // 同一轮报点共用截止时间。只给报点的内鬼回显，不走厨师的警报声、标记加速或网络广播。
    public static void MoleMark(Cast cast)
    {
        var game = GameManager.instance;
        var canvas = GameCanvas.instance;
        if (cast.Kind != EffectKind.MoleMark || !game || !canvas || canvas.ShowLoadingScreen ||
            canvas.CurrentScreen is not GameScreen screen ||
            game.GetControlledPlayerController() is not RatController me || !me || !me.IsOwner ||
            !LocalView.TryGetState(me, out var state) || state.Job != Job.Mole ||
            !Shepherd.IsMole(Plugin.Seat(me)) || me.RatStateVar.Value == RatController.RatState.Dead)
            return;
        bool miss = cast.Yaw == 1;
        double now = me.NetworkManager.ServerTime.Time;
        if ((!miss && cast.Yaw != 0) || miss != (cast.Actor == me.NetworkObjectId) ||
            !(cast.Start > now && cast.Start < double.PositiveInfinity))
            return;
        if (miss)
        {
            if (cast.Start <= _moleMissDeadline)
                return;
            _moleMissDeadline = cast.Start;
            _moleResult = MoleRole.Text["mole.empty"];
            Say(_moleResult, Mathf.Min(Left(cast.Start, now), 1.4f));
            return;
        }
        if (cast.Start < _moleDeadline)
            return;
        if (cast.Start > _moleDeadline)
        {
            ClearMoleMarks();
            _moleDeadline = cast.Start;
        }
        foreach (var shown in MoleMarks)
            if (shown.Actor == cast.Actor)
                return;

        string name = null;
        foreach (var rat in game.RatControllers)
            if (rat && rat.IsSpawned && rat.NetworkObjectId == cast.Actor)
            {
                var chars = rat.UserNameVar.Value.ToString().ToCharArray();
                for (int i = 0; i < chars.Length; i++)
                    if (char.IsControl(chars[i]) || chars[i] is '\u2028' or '\u2029' or
                        (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069'))
                        chars[i] = ' ';
                name = SwapRules.DisplayName(new string(chars));
                break;
            }
        var pin = Pin("ratlab-mole-" + cast.Actor, MarkText(name, MoleMarks.Count), out var label, MoleLabelWidth);
        pin.WorldPos = new Vector3(cast.X, cast.Y, cast.Z);
        pin.MaxTime = Mathf.Min((float)(cast.Start - now), ShepherdJump.MarkerSeconds);
        label.parseCtrlCharacters = false;
        label.overflowMode = TextOverflowModes.Ellipsis;
        label.rectTransform.SetParent(screen.transform, false);
        LastPosition(pin);
        MoleMarks.Add((cast.Actor, pin, label, name));
        _moleResult = MoleRole.Text.Format("mole.reported", MoleMarks.Count);
        Say(_moleResult, Left(cast.Start, now));
    }

    private static string MarkText(string name, int index) =>
        name ?? MoleRole.Text.Format("mole.unknown", index + 1);

    // TMP 的描边材质实例可能仍引用上一种语言的字形图集。切语言后重建文字，沿用报点时的名字和位置。
    private static void RefreshMoleMarks()
    {
        if (!_screen)
            return;
        for (int i = 0; i < MoleMarks.Count; i++)
        {
            var mark = MoleMarks[i];
            if (!mark.Label)
                continue;
            bool visible = mark.Label.gameObject.activeSelf;
            var position = mark.Label.rectTransform.anchoredPosition;
            HudArt.DestroyOwned(mark.Label);
            var label = HudArt.SingleLine(
                HudArt.Rect(_screen.transform, "Goal", HudArt.Mid, position.x, position.y, MoleLabelWidth, 34),
                22, 16, HudArt.Gold, TextAlignmentOptions.Center, true);
            label.parseCtrlCharacters = false;
            label.overflowMode = TextOverflowModes.Ellipsis;
            HudArt.Set(label, MarkText(mark.Name, i));
            HudArt.Visible(label, visible);
            MoleMarks[i] = (mark.Actor, mark.Pin, label, mark.Name);
        }
        if (MoleMarks.Count > 0 && _moleDeadline > 0 && GameManager.instance && GameManager.instance.NetworkManager)
        {
            float left = Left(_moleDeadline, GameManager.instance.NetworkManager.ServerTime.Time);
            if (left > 0f)
            {
                _moleResult = MoleRole.Text.Format("mole.reported", MoleMarks.Count);
                _pending = _moleResult;
                _until = Time.unscaledTime + left;
            }
        }
    }

    private static void TickMoleMarks(bool mole, double server)
    {
        if (_moleDeadline == 0 && _moleMissDeadline == 0)
            return;
        if (!mole)
        {
            ClearMoleMarks();
            return;
        }
        if (_moleDeadline > 0 && server >= _moleDeadline)
            ClearMoleMarks();
        // 只读固定标记的屏幕位置。同处或贴边的昵称分行，不随目标移动，也不继承标记的弹跳缩放。
        if (MoleMarks.Count == 0)
            return;
        var panel = (RectTransform)_screen.transform;
        var area = panel.rect;
        var bar = _screen.StatusBar ? _screen.StatusBar.transform.parent as RectTransform : null;
        var reading = bar && bar.localScale.x > .01f;
        Vector2 barCenter = reading ? (Vector2)panel.InverseTransformPoint(bar.position) - area.center : default;
        Vector2 barSize = reading ? bar.sizeDelta : default;
        MolePositions.Clear();
        foreach (var (_, pin, label, _) in MoleMarks)
        {
            if (!label)
                continue;
            if (!pin)
            {
                label.gameObject.SetActive(false);
                continue;
            }
            pin.ResetTime();
            Vector2 origin = (Vector2)panel.InverseTransformPoint(pin.transform.position) - area.center;
            bool placed = TryMoleCaption(origin, area, barCenter, barSize, out var position);
            HudArt.Visible(label, placed);
            if (!placed)
                continue;
            label.rectTransform.anchoredPosition = position;
            MolePositions.Add(position);
        }
    }

    private static bool TryMoleCaption(Vector2 origin, Rect area, Vector2 barCenter, Vector2 barSize, out Vector2 position)
    {
        position = default;
        float edge = Mathf.Max(0, (area.width - MoleLabelWidth) * .5f - 5);
        float center = Mathf.Clamp(origin.x, -edge, edge);
        float opposite = center > 0 ? -edge : edge;
        float top = area.height * .5f - 18;
        // 预留准星和紧急横幅。报点比警告先更新，不能依赖上一帧的横幅可见性。
        var warning = _callout.anchoredPosition;
        var warningSize = _callout.sizeDelta * (1.07f * HudArt.FitWidthScale(area, _callout.sizeDelta.x));
        bool intro = RoleIntro.Showing;
        float introBottom = intro && RoleIntro.Panel ? RoleIntro.Panel.rect.height * RoleIntro.Panel.localScale.y + 16f : 176f;
        // 先在图标上下找空行。多人集中在同一点时，向画面内侧另起一列。
        for (int column = 0; column < 3; column++)
        {
            float x = column switch { 0 => center, 1 => opposite, _ => -opposite };
            for (int n = 0; 42 + n / 2 * 35 <= area.height; n++)
            {
                float y = origin.y + (n % 2 == 0 ? -1 : 1) * (42 + n / 2 * 35);
                if (Mathf.Abs(y) > top || (Mathf.Abs(x) < MoleLabelWidth / 2 + 12 && Mathf.Abs(y) < 30) ||
                    (Mathf.Abs(x - warning.x) < (MoleLabelWidth + warningSize.x) / 2 &&
                     Mathf.Abs(y - warning.y) < warningSize.y / 2 + 18) ||
                    (barSize.x > 0 && Mathf.Abs(x - barCenter.x) < (MoleLabelWidth + barSize.x) / 2 &&
                     Mathf.Abs(y - barCenter.y) < barSize.y / 2 + 18) ||
                    (intro && Mathf.Abs(x) < 432 + MoleLabelWidth / 2 && y > top - introBottom))
                    continue;
                bool free = true;
                foreach (var pos in MolePositions)
                {
                    if (Mathf.Abs(pos.x - x) < MoleLabelWidth && Mathf.Abs(pos.y - y) < 34)
                    {
                        free = false;
                        break;
                    }
                }
                if (free)
                {
                    position = new Vector2(x, y);
                    return true;
                }
            }
        }
        return false; // 极窄画面保留原生方向图标，不把名字叠到准星上。
    }

    private static void ClearMoleMarks()
    {
        foreach (var mark in MoleMarks)
        {
            HudArt.DestroyOwned(mark.Pin);
            HudArt.DestroyOwned(mark.Label);
        }
        MoleMarks.Clear();
        MolePositions.Clear();
        // 换身份、下一轮报点或房主时限到达时，只移除自己的回显，保留更新的技能结果。
        if (_moleResult != null && _pending == _moleResult)
        {
            _pending = null;
            _until = 0;
        }
        _moleResult = null;
        _moleDeadline = 0;
        _moleMissDeadline = 0;
    }
}
