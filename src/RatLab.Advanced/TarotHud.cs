using RatLab.API;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RatLab.Advanced;

// 翻牌只读本次私信。效果在房主抽牌时结算，翻面、打开任务书或切语言都不会再抽一次。
internal static class TarotHud
{
    private static readonly TextTable Copy = new(typeof(TarotHud), "tarot");
    private static TarotResult _result;
    private static ulong _viewer;
    private static string _target, _language;
    private static RectTransform _root, _card;
    private static CanvasGroup _group;
    private static TextMeshProUGUI _name, _effect;
    private static Face _face;

    internal static string Name(RatController rat)
    {
        string name = rat ? SwapRules.DisplayName(rat.UserNameVar.Value.ToString()) : null;
        if (name != null)
        {
            foreach (char ch in name)
                if (char.IsControl(ch) || ch is '\\' or '\u2028' or '\u2029' or
                    (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069'))
                    return Words.Events["swap.name"];
        }
        return name ?? Words.Events["swap.name"];
    }

    internal static void Show(TarotResult result)
    {
        var game = GameManager.instance;
        if (!result.Valid || !game || result.Until <= _result.Until)
            return;
        var rat = Body(game.GetControlledPlayerController());
        if (!rat || !rat.IsSpawned || result.Until <= rat.NetworkManager.ServerTime.Time)
            return;
        Reset();
        _result = result;
        _viewer = rat.NetworkObjectId;
        if (_viewer != result.Caster || _viewer == result.Target)
            return;
        foreach (var other in game.RatControllers)
            if (other && other.IsSpawned && other.NetworkObjectId == result.Target)
            {
                _target = Name(other);
                break;
            }
    }

    // 全队牌还会作用于离体中的活鼠。只有通灵师自己的原身可以继续收看结果。
    private static RatController Body(PlayerController actor) =>
        actor is GhostController spirit && spirit ? Projection.BodyOf(spirit) : actor as RatController;

    private static string Target()
    {
        if (_viewer == _result.Target)
            return Copy[_viewer == _result.Caster ? "target.self" : "target.you"];
        if (_viewer == _result.Caster)
            return Copy.Format("target.ally", _target ?? Words.Events["swap.name"]);
        return Copy[_result.Card == TarotCard.Lovers ? "target.partner" : "target.team"];
    }

    private static void Build(GameScreen screen)
    {
        HudArt.DestroyOwned(_root);
        _language = TextTable.Language;
        _root = HudArt.Rect(screen.transform, "RatLab Tarot", HudArt.Left, 24, -194, 396, 116);
        _group = _root.gameObject.AddComponent<CanvasGroup>();
        _group.blocksRaycasts = _group.interactable = false;
        var reading = HudArt.Rect(_root, "Reading", HudArt.Mid, 36, 0, 320, 100);
        HudArt.Ribbon(screen, reading, HudArt.Milk);
        TextMeshProUGUI Line(string name, float y, int size) => HudArt.SingleLine(
            HudArt.Rect(reading, name, HudArt.Mid, 7, y, 282, 30), size, 15, HudArt.Ink);
        var target = Line("Target", 28, 17);
        target.parseCtrlCharacters = false;
        HudArt.Set(target, Target());
        _name = Line("Name", 1, 25);
        _effect = Line("Effect", -28, 19);
        _card = HudArt.Rect(_root, "Card", HudArt.Mid, -155, 0, 80, 114);
        HudArt.Ribbon(screen, _card, HudArt.Milk);
        var art = HudArt.Rect(_card, "Seal", HudArt.Mid, 0, 0, 64, 98);
        _face = art.gameObject.AddComponent<Face>();
        _face.raycastTarget = false;
        HudArt.Set(_name, Copy["turning"]);
        HudArt.Set(_effect, "");
    }

    internal static void Tick()
    {
        if (_result.Card == TarotCard.None)
            return;
        var actor = GameManager.instance ? GameManager.instance.GetControlledPlayerController() : null;
        var rat = Body(actor);
        if (!rat || !rat.IsSpawned ||
            rat.NetworkObjectId != _viewer || rat.RatStateVar.Value == RatController.RatState.Dead ||
            !LocalView.TryGetActorFrame(actor, out var frame) || frame.Job is Job.Mole or Job.Ghost)
        {
            Reset();
            return;
        }
        float left = (float)(_result.Until - rat.NetworkManager.ServerTime.Time);
        if (left <= 0)
        {
            Reset();
            return;
        }
        if (GambleView.Active || Duel.Contains(rat) || Exile.Contains(_viewer) ||
            !GameCanvas.instance || GameCanvas.instance.CurrentScreen is not GameScreen screen ||
            (InputController.instance && InputController.instance.GetShowTodo()))
        {
            Hide();
            return;
        }
        if (!_root || _root.parent != screen.transform || _language != TextTable.Language)
            Build(screen);
        HudArt.Visible(_root, true);
        if (screen.transform is RectTransform canvas)
            _root.localScale = Vector3.one * Mathf.Clamp01((canvas.rect.width * .46f - 24) / 396);

        // 一次翻面中途才换图案。愚者只闪过假牌名，第二次翻到空牌才显示真实结果。
        float elapsed = Mathf.Max(0, Tarot.RevealSeconds - left);
        bool second = _result.Card == TarotCard.Fool && elapsed >= .76f;
        float turn = Mathf.SmoothStep(0, 1, (elapsed - (second ? .76f : .12f)) / .44f);
        TarotCard face = second ? turn < .5f ? _result.Reveal : _result.Card :
            turn < .5f ? TarotCard.None : _result.Reveal;
        if (face != _face.Card)
        {
            _face.Card = face;
            _face.SetVerticesDirty();
            string key = face.ToString().ToLowerInvariant();
            HudArt.Set(_name, Copy[face == TarotCard.None ? "turning" : key + ".name"]);
            HudArt.Set(_effect, face == _result.Card ? Copy[key + ".effect"] : "");
        }
        float angle = turn < .5f ? turn * 180f : (turn - 1) * 180f;
        _card.localRotation = Quaternion.Euler(0, angle, Mathf.SmoothStep(14, 5, elapsed / .55f));
        _card.anchoredPosition = new Vector2(-155, 8 * Mathf.Sin(Mathf.PI * turn));
        _group.alpha = Mathf.SmoothStep(0, 1, Mathf.Min(elapsed / .12f, left / .28f));
    }

    internal static void Hide() => HudArt.Visible(_root, false);

    internal static void Reset()
    {
        HudArt.DestroyOwned(_root);
        _root = _card = null;
        _name = _effect = null;
        _face = null;
        _group = null;
        _target = null;
        _result = default;
    }

    // 牌背和八种牌面共用一张小网格，旋转时只动原生 RectTransform。
    private sealed class Face : Graphic
    {
        internal TarotCard Card;
        private static readonly Color Plum = new Color32(68, 41, 94, 255);
        private static readonly Color Red = new Color32(172, 49, 49, 255);

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color ink)
            {
                int start = mesh.currentVertCount;
                mesh.AddVert(a, ink, Vector2.zero);
                mesh.AddVert(b, ink, Vector2.zero);
                mesh.AddVert(c, ink, Vector2.zero);
                mesh.AddVert(d, ink, Vector2.zero);
                mesh.AddTriangle(start, start + 1, start + 2);
                mesh.AddTriangle(start, start + 2, start + 3);
            }
            void Stroke(Vector2 a, Vector2 b, float width, Color ink)
            {
                var edge = new Vector2(a.y - b.y, b.x - a.x).normalized * (width * .5f);
                Quad(a - edge, a + edge, b + edge, b - edge, ink);
            }
            static Vector2 Ray(int i, int count) =>
                new(Mathf.Cos(i * 2 * Mathf.PI / count), Mathf.Sin(i * 2 * Mathf.PI / count));
            void Disc(Vector2 at, float radius, Color ink)
            {
                int start = mesh.currentVertCount;
                mesh.AddVert(at, ink, Vector2.zero);
                for (int i = 0; i <= 32; i++)
                {
                    mesh.AddVert(at + Ray(i, 32) * radius, ink, Vector2.zero);
                    if (i > 0)
                        mesh.AddTriangle(start, start + i + 1, start + i);
                }
            }
            void Diamond(float x, float y, float r, Color ink) =>
                Quad(new(x - r, y), new(x, y + r * 1.6f), new(x + r, y), new(x, y - r * 1.6f), ink);

            Color paper = HudArt.Milk, gold = HudArt.Gold;
            bool back = Card == TarotCard.None;
            Color trim = back ? gold : Plum;
            if (back)
                Quad(new(-32, -49), new(-32, 49), new(32, 49), new(32, -49), Plum);
            for (int side = -1; side <= 1; side += 2)
            {
                int y = side * 42;
                Stroke(new(-26, y), new(26, y), 2, trim);
                Stroke(new(26 * side, -42), new(26 * side, 42), 2, trim);
                Diamond(-19 * side, side * 33, 3, trim);
            }
            switch (Card)
            {
                case TarotCard.None:
                    Diamond(0, 0, 19, gold);
                    Diamond(0, 0, 15, Plum);
                    Diamond(0, 0, 9, paper);
                    Disc(Vector2.zero, 4, Plum);
                    break;
                case TarotCard.Sun:
                    for (int i = 0; i < 12; i++)
                        Stroke(Ray(i, 12) * 14, Ray(i, 12) * 21, 3, Red);
                    Disc(Vector2.zero, 12, Red);
                    Disc(Vector2.zero, 9, gold);
                    break;
                case TarotCard.Moon:
                    Disc(new(-3, 0), 17, Plum);
                    Disc(new(5, 5), 15, paper);
                    Diamond(8, 7, 4, Red);
                    Diamond(16, -3, 2, Plum);
                    break;
                case TarotCard.WheelUp:
                case TarotCard.WheelDown:
                    int sign = Card == TarotCard.WheelUp ? 1 : -1;
                    Disc(Vector2.zero, 20, Plum);
                    Disc(Vector2.zero, 17, gold);
                    Disc(Vector2.zero, 14, paper);
                    Stroke(new(-9, -3 * sign), new(0, 7 * sign), 5, Red);
                    Stroke(new(0, 7 * sign), new(9, -3 * sign), 5, Red);
                    break;
                case TarotCard.Tower:
                    Quad(new(-14, -22), new(-9, 9), new(9, 9), new(14, -22), Plum);
                    for (int x = -8; x <= 8; x += 8)
                        Stroke(new(x, 8), new(x, 15), 6, Plum);
                    Stroke(new(11, 27), new(-6, 4), 5, gold);
                    Stroke(new(-7, 4), new(7, 4), 5, gold);
                    Stroke(new(6, 4), new(-7, -14), 5, gold);
                    break;
                case TarotCard.Judgement:
                    Quad(new(-17, -4), new(-17, 4), new(9, 15), new(9, -15), Plum);
                    Stroke(new(-12, -4), new(-9, -17), 6, Plum);
                    for (int y = -1; y <= 1; y++)
                        Stroke(new(13, y * 7), new(21, y * 11), 3, Red);
                    break;
                case TarotCard.Lovers:
                    Disc(new(-8, 4), 13, Plum);
                    Disc(new(-8, 4), 9, paper);
                    Disc(new(8, -4), 13, Red);
                    Disc(new(8, -4), 9, paper);
                    Diamond(0, 0, 4, gold);
                    break;
                case TarotCard.Fool:
                    break;
            }
        }
    }
}
