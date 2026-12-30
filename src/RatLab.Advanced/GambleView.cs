using RatLab.API;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RatLab.Advanced;

// 桌面只读本人的私有通知。即使厨师是房主，画面和输入也不读取裁判手里的答案。
internal static class GambleView
{
    private static readonly TextTable Copy = new(typeof(GambleView), "gamble");
    private static readonly Key[] Digits = { Key.Digit1, Key.Digit2, Key.Digit3 };
    private static readonly Key[] Letters = { Key.A, Key.S, Key.D };
    private static readonly Color Chestnut = new Color32(37, 22, 17, 255);
    private static readonly Color Toast = new Color32(121, 73, 40, 255);
    private static readonly Color Coral = new Color32(255, 142, 96, 255);
    private static readonly Color Mint = new Color32(158, 232, 179, 255);
    private static PlayerController _body;
    private static uint _epoch, _turn;
    private static bool _settled;
    private static byte _sent;
    private static int _firstFrame, _second;
    private static string _language;
    private static RectTransform _root, _panel, _result;
    private static RawImage _table;
    private static Image _fill;
    private static TextMeshProUGUI _time, _title, _hint;
    private static readonly RectTransform[] Options = new RectTransform[3];

    internal static GambleNotice State { get; private set; }
    internal static bool Visible => _root && _root.gameObject.activeInHierarchy;
    internal static bool Active => State.Turn != 0 && State.Result == GambleResult.Pending &&
        _epoch == Session.Epoch && Matches(_body, State) && _body.NetworkManager.ServerTime.Time < State.Until;

    private static bool Matches(PlayerController player, GambleNotice notice)
    {
        if (!player || !player.IsSpawned || !player.IsOwner || player.NetworkObjectId != notice.Actor ||
            !LocalView.TryGetActorFrame(player, out var frame))
            return false;
        return notice.Side == GambleSide.Chef
            ? player is ChefController && frame.Job == Job.Chef && frame.Style == ChefStyle.Gambler
            : player is RatController && frame.Job is not (Job.Chef or Job.Ghost or Job.Mole);
    }

    internal static void Receive(GambleNotice notice)
    {
        uint epoch = Session.Epoch;
        if (!notice.Valid || epoch == 0 || !GameManager.instance)
            return;
        var actor = GameManager.instance.GetControlledPlayerController();
        if (!Matches(actor, notice))
            return;
        if (_epoch != epoch)
            Clear();
        bool pending = notice.Result == GambleResult.Pending;
        double left = notice.Until - actor.NetworkManager.ServerTime.Time;
        if (!(left > 0 && left <= (pending ? Tuning.Current.GambleSeconds : DuelState.ResultSeconds) + 1))
            return;
        // 超时后仍认同一局稍晚到达的结果。重复的开场和早一局的揭晓都不再接管输入。
        if (pending ? notice.Turn <= _turn : notice.Turn != _turn || _settled || _body != actor)
            return;
        Close();
        _epoch = epoch;
        _turn = notice.Turn;
        _settled = !pending;
        _body = actor;
        State = notice;
        _sent = 0;
    }

    internal static void Tick()
    {
        if (State.Turn == 0)
            return;
        if (_epoch != Session.Epoch || !Matches(_body, State))
        {
            Clear();
            return;
        }
        double left = State.Until - _body.NetworkManager.ServerTime.Time;
        if (left <= 0)
        {
            Close();
            State = default;
            return;
        }
        var canvas = GameCanvas.instance;
        if (!canvas || canvas.ShowLoadingScreen || canvas.CurrentScreen is not GameScreen screen ||
            !GameCamera.instance || GameCamera.instance.InFreeModeOrEndOfGame ||
            (canvas.ModalScreen && canvas.ModalScreen.gameObject.activeInHierarchy))
        {
            HudArt.Visible(_root, false);
            HudArt.Visible(_result, false);
            return;
        }

        var shown = _settled ? _result : _root;
        if (!shown || shown.parent != screen.transform || _language != TextTable.Language)
        {
            Close();
            _language = TextTable.Language;
            if (_settled)
                Result(screen);
            else
                Build(screen);
            shown = _settled ? _result : _root;
        }
        if (!shown.gameObject.activeSelf)
        {
            _firstFrame = Time.frameCount;
            HudArt.Visible(shown, true);
        }
        if (shown.GetSiblingIndex() != screen.transform.childCount - 1)
            shown.SetAsLastSibling();
        var area = ((RectTransform)screen.transform).rect;
        if (_settled)
        {
            _result.localScale = Vector3.one * Mathf.Clamp01((area.width - 32) / _result.sizeDelta.x);
            return;
        }
        float scale = Mathf.Min((area.width - 36) / 1080f, (area.height - 24) / 766f);
        _panel.localScale = Vector3.one * Mathf.Clamp(scale, .1f, 1.35f);
        int seconds = Mathf.Min(Tuning.Current.GambleSeconds, Mathf.CeilToInt((float)left));
        if (_second != seconds)
        {
            _second = seconds;
            HudArt.Set(_time, Copy.Format("clock", seconds));
            _time.color = _fill.color = seconds <= 2 ? Coral : HudArt.Gold;
        }
        _fill.rectTransform.localScale = new Vector3(Mathf.Clamp01((float)left / Tuning.Current.GambleSeconds), 1f, 1f);
        if (!_table.texture || _table.texture is RenderTexture texture && !texture.IsCreated())
        {
            _table.texture = GambleTable.Show();
            _table.enabled = _table.texture;
            HudArt.Visible(_panel.Find("Felt"), !_table.enabled);
        }
        if (State.Side == GambleSide.Chef && _sent == 0 && Time.frameCount != _firstFrame &&
            !ChefChoice.Pending && InputController.instance && !InputController.instance.GetPauseTriggered())
            Choose(InputController.instance);
    }

    // 不把入场前正按住的移动键、开场选流派的数字键或同时按下的两只碗算成选择。
    private static void Choose(InputController input)
    {
        byte choice = 0;
        for (int i = 0; i < Options.Length; i++)
        {
            if (!input.GetKeyDown(Digits[i]) && !input.GetKeyDown(Letters[i]))
                continue;
            if (choice != 0)
                return;
            choice = (byte)(i + 1);
        }
        if (choice == 0)
            return;
        _sent = choice;
        ShowChoice();
        // 房主的请求可在调用内直接返回结果，届时选碗画面已销毁。
        Session.RequestGamble(State.Turn, choice);
    }

    private static void ShowChoice()
    {
        HudArt.Set(_title, Copy.Format("sent", _sent));
        HudArt.Set(_hint, Copy["wait"]);
        for (int i = 0; i < Options.Length; i++)
            HudArt.Visible(Options[i], _sent == i + 1);
    }

    private static TextMeshProUGUI Label(Transform parent, string name, float x, float y, float w, float h,
        int size, string text, Color color)
    {
        var rect = HudArt.Rect(parent, name, HudArt.Mid, x, y, w, h);
        var label = HudArt.SingleLine(rect, size, 16, color, TextAlignmentOptions.Center);
        HudArt.Set(label, text);
        return label;
    }

    private static void Cap(GameScreen screen, RectTransform parent, float x, string text, Color color)
    {
        var cap = HudArt.Rect(parent, "Keycap", HudArt.Mid, x, 0, 78, 66);
        HudArt.Ribbon(screen, cap, color);
        Label(cap, "Key", 0, 0, 66, 56, 39, text, HudArt.Ink);
    }

    private static void Build(GameScreen screen)
    {
        bool chef = State.Side == GambleSide.Chef;
        _root = HudArt.Rect(screen.transform, "RatLab Gamble", HudArt.Mid, 0, 0, 0, 0);
        _root.anchorMin = Vector2.zero;
        _root.anchorMax = Vector2.one;
        HudArt.Paint(_root, null, Chestnut);
        _panel = HudArt.Rect(_root, "Panel", HudArt.Mid, 0, 0, 1080, 766);
        var badge = HudArt.Rect(_panel, "Game", HudArt.Mid, -425, 302, 206, 65);
        badge.localRotation = Quaternion.Euler(0, 0, 3);
        HudArt.Ribbon(screen, badge, HudArt.Gold);
        Label(badge, "Name", 0, 0, 184, 48, 32, Copy["game"], HudArt.Ink);
        _title = Label(_panel, "Title", 23, 304, 648, 76, 48,
            chef ? Copy["chef"] : Copy.Format("rat", State.Bowl), HudArt.Milk);
        _time = Label(_panel, "Clock", 451, 304, 150, 76, 50, "", HudArt.Gold);
        var track = HudArt.Rect(_panel, "Countdown", HudArt.Mid, 0, 243, 1050, 9);
        HudArt.Paint(track, null, Toast);
        _fill = HudArt.Paint(HudArt.Rect(track, "Remaining", new Vector2(0, .5f), 0, 0, 1050, 9), null, HudArt.Gold);
        _second = 0;
        _firstFrame = Time.frameCount;

        var border = HudArt.Rect(_panel, "Rim", HudArt.Mid, 0, 6, 1064, 434);
        HudArt.Paint(border, HudArt.Edge(screen), HudArt.Ink);
        var back = HudArt.Rect(_panel, "Felt", HudArt.Mid, 0, 6, 1050, 420);
        HudArt.Paint(back, null, Toast);
        // 低配或无图形设备时，仍能按三列编号作答。桌面纹理从不包含答案。
        for (int i = 0; i < 3; i++)
            Label(back, "Slot", (i - 1) * 350, 0, 210, 128, 84, "?", HudArt.Milk);
        _table = HudArt.Rect(_panel, "Table", HudArt.Mid, 0, 6, 1050, 420).gameObject.AddComponent<RawImage>();
        _table.raycastTarget = false;
        for (int i = 0; i < Options.Length; i++)
        {
            int id = i + 1;
            float x = (i - 1) * 350;
            bool mine = !chef && id == State.Bowl;
            var row = Options[i] = HudArt.Rect(_panel, "Bowl " + id, HudArt.Mid, x, -266, 240, 72);
            Cap(screen, row, chef ? -66 : 0, id.ToString(), mine ? HudArt.Gold : HudArt.Milk);
            if (chef)
            {
                Label(row, "Or", 0, 0, 46, 44, 24, Copy["or"], HudArt.Milk);
                Cap(screen, row, 66, Letters[i].ToString(), HudArt.Milk);
            }
            else if (mine)
            {
                var mark = HudArt.Rect(_panel, "Secret", HudArt.Mid, x, 176, 184, 52);
                HudArt.Ribbon(screen, mark, HudArt.Gold);
                Label(mark, "You", 0, 0, 165, 42, 26, Copy["here"], HudArt.Ink);
                var arrow = OrdersView.MakeArrow(mark, 0, -41);
                OrdersView.PointArrow(arrow, 1);
            }
        }
        string hint = chef ? Copy["pick"] : Copy[GameSettings.Current.VoiceActivationMode == VoiceActivationMode.Disabled ?
            "quiet" : "bluff"];
#if RATLAB_PRACTICE
        if (RatLab.Practice.Room.GamblerLesson && RatLab.Practice.Exercises.CanSwitchGambleView)
            hint += "    ·    " + RatLab.Practice.PracticeHud.Copy[chef ? "gambler.rat" : "gambler.chef"];
#endif
        _hint = Label(_panel, "Hint", 0, -343, 1040, 52, 29, hint, HudArt.Milk);
        if (_sent != 0)
            ShowChoice();
    }

    // 出结果即恢复普通操作，短纸条给追逃留出中央视野。
    private static void Result(GameScreen screen)
    {
        bool chef = State.Side == GambleSide.Chef;
        string text = State.Result switch
        {
            GambleResult.Hit => Copy.Format(chef ? "chef.hit" : "rat.hit", State.Bowl),
            GambleResult.Miss => Copy.Format(chef ? "chef.miss" : "rat.miss", State.Choice, State.Bowl),
            GambleResult.Timeout => Copy.Format(chef ? "chef.timeout" : "rat.timeout", State.Bowl),
            _ => Copy["cancel"]
        };
        var tint = State.Result == GambleResult.Cancelled ? HudArt.Milk : (State.Result == GambleResult.Hit) == chef ? Mint : Coral;
        _result = HudArt.Rect(screen.transform, "RatLab Gamble Result", HudArt.Top, 0, -144, 812, 70);
        HudArt.Ribbon(screen, _result, tint);
        Label(_result, "Message", 0, 0, 778, 54, 31, text, HudArt.Ink);
    }

    private static void Close()
    {
        if (_root is not null)
        {
            if (_table)
                _table.texture = null;
            HudArt.DestroyOwned(_root);
            GambleTable.Clear();
            System.Array.Clear(Options, 0, Options.Length);
            _root = _panel = null;
            _table = null;
            _fill = null;
            _title = _time = _hint = null;
        }
        HudArt.DestroyOwned(_result);
        _result = null;
    }

    internal static void Clear()
    {
        Close();
        State = default;
        _body = null;
        _epoch = _turn = 0;
        _settled = false;
        _sent = 0;
    }
}
