using RatLab.API;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace RatLab.Advanced;

// 只读上一帧已经亮出的键帽，不占用原版焦点、光标或交互行。
internal static class ChefChoiceHud
{
    private static readonly TextTable Copy = new(typeof(ChefChoiceHud), "choice");
    private static readonly Key[] Digits =
        { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9 };
    private static readonly GamepadButton[] Buttons =
        { GamepadButton.LeftShoulder, GamepadButton.LeftTrigger, GamepadButton.RightShoulder };
    private static readonly Option[] Options = new Option[3];
    private static RectTransform _root;
    private static TextMeshProUGUI _title, _hint;
    private static InputDevice _device;
    private static string _language;
    private static int _seconds, _count;

    private sealed class Option
    {
        internal readonly RectTransform Root;
        internal readonly RawImage Icon;
        internal readonly TextMeshProUGUI Keycap, Name, Detail;
        internal int Button;
        internal ChefStyle Style;

        internal Option(GameScreen screen, bool first)
        {
            Root = HudArt.Rect(_root, "Style", HudArt.Top, 0, -48, 306, 54);
            HudArt.Ribbon(screen, Root, first ? HudArt.Gold : HudArt.Milk);
            var cap = HudArt.Rect(Root, "Keycap", HudArt.Mid, -105, 0, 68, 36);
            HudArt.Paint(cap, screen.SprintBar.sprite, HudArt.Ink);
            Keycap = Label(cap, 0, 0, 62, 36, 23, Color.white);
            Icon = RoleIcons.Create(HudArt.Rect(Root, "Icon", HudArt.Mid, -49, 0, 34, 34));
            Name = Label(Root, 54, 0, 164, 44, 30, HudArt.Ink);
            Detail = Label(Root, 0, -58, 292, 54, 23, Color.white, outlined: true, wrap: true);
        }
    }

    private static TextMeshProUGUI Label(RectTransform parent, float x, float y, float width, float height,
        int size, Color color, bool outlined = false, bool wrap = false)
    {
        var rect = HudArt.Rect(parent, "Text", HudArt.Mid, x, y, width, height);
        var align = wrap ? TextAlignmentOptions.Top : TextAlignmentOptions.Center;
        var label = HudArt.SingleLine(rect, size, wrap ? 15 : 16, color, align, outlined);
        if (wrap)
            label.textWrappingMode = TextWrappingModes.Normal;
        return label;
    }

    private static void Build(GameScreen screen)
    {
        HudArt.DestroyOwned(_root);
        _root = HudArt.Rect(screen.transform, "RatLab Chef Choice", HudArt.Top, 0, -18, 960, 200);
        _title = Label(_root, 0, 77, 930, 46, 33, HudArt.Gold, true);
        _hint = Label(_root, 0, -81, 930, 38, 24, HudArt.Milk, true);
        for (int i = 0; i < Options.Length; i++)
            Options[i] = new Option(screen, i == 0);
        _language = TextTable.Language;
        Hide();
    }

    private static InputDevice Device(InputController input) =>
        input.CurrentSchemeIsController ? Gamepad.current : Keyboard.current;

    // 看解析后的实际控件，覆盖改绑、组合键和设备别名。原生动作始终优先。
    private static bool Bound(InputController input, InputControl control)
    {
        foreach (var map in input.PlayerInput.actions.actionMaps)
            foreach (var action in map.actions)
                foreach (var used in action.controls)
                    if (used == control)
                        return true;
        return false;
    }

    private static InputControl Control(int button) => _device is Gamepad pad
        ? pad[Buttons[button]] : ((Keyboard)_device)[Digits[button]];

    private static void Bind(InputController input)
    {
        int limit = _device is Gamepad ? Buttons.Length : Digits.Length;
        int free = 0;
        for (int button = 0; button < limit && free < _count; button++)
            if (!Bound(input, Control(button)))
                Options[free++].Button = button;

        // 肩键被改绑时，先让两个备选都能按到。默认项仍可用技能键或等到超时。
        if (free < _count)
            for (int i = _count - 1; i >= 0; i--)
                Options[i].Button = i == 0 || i > free ? -1 : Options[i - 1].Button;
        for (int i = 0; i < _count; i++)
        {
            var option = Options[i];
            var key = option.Button < 0 ? null : Control(option.Button);
            HudArt.Set(option.Keycap, key?.shortDisplayName ?? key?.displayName ?? (i == 0 ? Copy["auto"] : NativeHud.Unbound));
        }
    }

    internal static byte Pressed(int count)
    {
        var input = InputController.instance;
        if (!_root || !_root.gameObject.activeInHierarchy || count != _count || !input ||
            _device == null || Device(input) != _device || input.GetPauseTriggered())
            return 0;
        for (int i = 0; i < count; i++)
        {
            int button = Options[i].Button;
            if (button < 0)
                continue;
            bool down = _device is Gamepad ? input.GetButtonDown(Buttons[button]) : input.GetKeyDown(Digits[button]);
            if (down && !Bound(input, Control(button)))
                return (byte)(i + 1);
        }
        return 0;
    }

    internal static void Draw(GameScreen screen, ChefOffer offer, int seconds)
    {
        var input = InputController.instance;
        if (!screen || !input || offer.Count is < 2 or > 3 || seconds <= 0 || Device(input) == null)
        {
            Hide();
            return;
        }
        if (!_root || _root.parent != screen.transform || _language != TextTable.Language)
            Build(screen);
        HudArt.PlaceOpening(screen, _root, 320f * offer.Count, 18, 40);
        HudArt.Visible(_root, true);
        bool update = _count != offer.Count || _device != Device(input);
        if (update)
        {
            _count = offer.Count;
            _device = Device(input);
            Bind(input);
        }
        for (int i = 0; i < Options.Length; i++)
        {
            var option = Options[i];
            HudArt.Visible(option.Root, i < _count);
            if (i >= _count)
                continue;
            var style = offer.At((byte)(i + 1));
            if (!update && option.Style == style)
                continue;
            option.Style = style;
            option.Root.anchoredPosition = new Vector2((2 * i - _count + 1) * 160, -48);
            string key = Words.StyleKey(style);
            RoleIcons.Set(option.Icon, key);
            HudArt.Set(option.Name, Words.StyleName(style));
            HudArt.Set(option.Detail, RoleRuntime.Of(style) is { } role ? Card(role) : Copy[key]);
            if (i == 0)
            {
                string skill = HudArt.Binding("Sprint");
                string name = Words.StyleName(style);
                // 开局可能还没有枪、目标或能策反的鼠，冲刺键不能直接确认这些流派。
                HudArt.Set(_hint, skill == NativeHud.Unbound || ChefSkills.RequiresAim(style) || style is ChefStyle.Shepherd or ChefStyle.Gambler
                    ? Copy.Format("timeout", name) : Copy.Format("keep", skill, name));
            }
        }
        if (_seconds != seconds)
        {
            _seconds = seconds;
            HudArt.Set(_title, Copy.Format("choose", seconds));
        }
    }

    // 卡片很窄，词表里可以另写一句短的，没写就用动作说明。
    private static string Card(Role role) => RoleRuntime.SheetFor(role).Fill(
        role.Words[role.Name + (role.Words.Contains(role.Name + ".card") ? ".card" : ".use")], input => HudArt.Binding(input));

    internal static void Hide()
    {
        HudArt.Visible(_root, false);
        _device = null;
        _seconds = _count = 0;
    }

    internal static void Reset()
    {
        Hide();
        HudArt.DestroyOwned(_root);
        _root = null;
        _title = _hint = null;
        _language = null;
        System.Array.Clear(Options, 0, Options.Length);
    }
}
