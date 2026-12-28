using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Advanced;

internal static partial class NativeHud
{
    private static readonly List<(ulong Actor, AlertMessageElement Pin, TextMeshProUGUI Label)> MoleMarks = new();
    private static readonly List<Vector2> MolePositions = new();
    private static TextMeshProUGUI _moleMiss;
    private static double _moleDeadline;
    private const float MoleLabelWidth = 280;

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
            !(cast.Start > now && cast.Start < double.PositiveInfinity) || cast.Start < _moleDeadline)
            return;
        if (cast.Start > _moleDeadline)
        {
            ClearMoleMarks();
            _moleDeadline = cast.Start;
        }
        if (_moleMiss || (miss && MoleMarks.Count != 0))
            return;
        if (miss)
        {
            _moleMiss = HudArt.Label(HudArt.Rect(screen.transform, "Mole miss", HudArt.Mid, 0, 84, 520, 36),
                24, HudArt.Gold, TextAlignmentOptions.Center, true);
            HudArt.Set(_moleMiss, Text["mole.empty"]);
            return;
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
        name ??= Text.Format("mole.unknown", MoleMarks.Count + 1);
        var pin = Pin("ratlab-mole-" + cast.Actor, Text.Format("mole.mark", name), out var label, MoleLabelWidth);
        pin.WorldPos = new Vector3(cast.X, cast.Y, cast.Z);
        pin.MaxTime = Mathf.Min((float)(cast.Start - now), Listen.MarkerSeconds);
        label.parseCtrlCharacters = false;
        label.overflowMode = TextOverflowModes.Ellipsis;
        label.rectTransform.SetParent(screen.transform, false);
        MoleMarks.Add((cast.Actor, pin, label));
    }

    private static void TickMoleMarks(bool mole, double server)
    {
        if (_moleDeadline == 0)
            return;
        if (!mole || server >= _moleDeadline)
        {
            ClearMoleMarks();
            return;
        }
        // 只读固定标记的屏幕位置。同处或贴边的昵称分行，不随目标移动，也不继承标记的弹跳缩放。
        if (MoleMarks.Count == 0)
            return;
        var panel = (RectTransform)_screen.transform;
        var area = panel.rect;
        MolePositions.Clear();
        foreach (var (_, pin, label) in MoleMarks)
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
            var position = MoleCaption(origin, area);
            label.rectTransform.anchoredPosition = position;
            MolePositions.Add(position);
        }
    }

    private static Vector2 MoleCaption(Vector2 origin, Rect area)
    {
        float edge = Mathf.Max(0, (area.width - MoleLabelWidth) * .5f - 5);
        float center = Mathf.Clamp(origin.x, -edge, edge);
        float opposite = center > 0 ? -edge : edge;
        // 先在图标上下找空行。多人集中在同一点时，向画面内侧另起一列。
        for (int column = 0; column < 3; column++)
        {
            float x = column switch { 0 => center, 1 => opposite, _ => -opposite };
            for (int n = 0; n < 2 * (MolePositions.Count + 1); n++)
            {
                float y = origin.y + (n % 2 == 0 ? -1 : 1) * (42 + n / 2 * 35);
                if (Mathf.Abs(y) > area.height * .5f - 18)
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
                    return new Vector2(x, y);
            }
        }
        return new Vector2(center, 0);
    }

    private static void ClearMoleMarks()
    {
        static void Remove(Component item)
        {
            if (!item)
                return;
            item.gameObject.SetActive(false);
            Object.Destroy(item.gameObject);
        }

        foreach (var mark in MoleMarks)
        {
            Remove(mark.Pin);
            Remove(mark.Label);
        }
        MoleMarks.Clear();
        MolePositions.Clear();
        Remove(_moleMiss);
        _moleMiss = null;
        _moleDeadline = 0;
    }
}
