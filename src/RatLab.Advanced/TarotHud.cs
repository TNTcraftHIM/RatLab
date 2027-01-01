using System.Globalization;
using RatLab.API;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RatLab.Advanced;

// 鼠队看到同一张牌。效果在房主抽牌时结算，翻面、打开任务书或切语言都不会再抽一次。
internal static class TarotHud
{
    internal const float Width = 700;
    // 尺寸和颜色照房主看过的效果图。画布高 1296，小字用 22，在 1080p 里正好是 docs/standards.md 要求的 18 像素。
    private const float CardX = -297, LineWidth = 534, Gap = 8, NameRow = 46, PlayerRow = 33, EffectRow = 40, CasterRow = 30, Border = 33;
    // 中文字库的行高约是字号的一倍半，比行距大。框比行距高出这么多，字才不会被自动缩小。
    private const float Loose = 8;
    // 配对牌又是别人代抽时行数最多。
    internal const float Tallest = NameRow + 2 * PlayerRow + EffectRow + CasterRow + Border;
    private static readonly TextTable Copy = Words.Cards;
    private static TarotResult _result;
    private static ulong _viewer;
    private static double _nextNames;
    private static string _caster, _target, _partner, _language;
    private static RectTransform _root, _card;
    private static CanvasGroup _group;
    private static TextMeshProUGUI _name, _receiver, _other, _effect, _by, _link, _tail;
    private static Face _face;
    private static bool _selfRevived;

    private static bool Involved => _viewer == _result.Target || _viewer == _result.Partner;
    private static bool HasPartner => _result.Card is TarotCard.Lovers or TarotCard.Magician or TarotCard.Star or TarotCard.Angel;
    // 命运之轮管全队，愚者没有效果，都不写是谁。
    private static bool Shared => _result.Card is TarotCard.WheelUp or TarotCard.WheelDown or TarotCard.Fool;
    private static bool Paired => HasPartner && _result.Card != TarotCard.Angel && _result.Partner != _result.Target;
    // 牌面写的是谁受影响。那个人自己抽的就不用再说是谁抽的。
    private static bool ByOther => Shared || (_result.Card == TarotCard.Angel ? !_selfRevived : _result.Caster != _result.Target);
    private static float Height => Mathf.Max(152, Border + NameRow + EffectRow +
        (Shared ? 0 : PlayerRow) + (Paired ? PlayerRow : 0) + (ByOther ? CasterRow : 0));

    private static readonly Color Plum = new Color32(68, 41, 94, 255), Red = new Color32(172, 49, 49, 255);

    internal static string Name(PlayerController player) => PlayerName(player) ?? Words.Events["swap.name"];

    private static string PlayerName(PlayerController rat)
    {
        string name = rat ? SwapRules.DisplayName(rat.UserNameVar.Value.ToString()) : null;
        if (name != null)
        {
            foreach (char ch in name)
                if (char.IsControl(ch) || ch is '\\' or '\u2028' or '\u2029' or
                    (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069'))
                    return null;
        }
        return name;
    }

    internal static void Show(TarotResult result)
    {
        var game = GameManager.instance;
        if (!result.Valid || !game || result.Until <= _result.Until)
            return;
        var viewer = Viewer(Tarot.Viewer(game, result));
        if (!viewer || !viewer.IsSpawned || result.Until <= viewer.NetworkManager.ServerTime.Time)
            return;
        Reset();
        _result = result;
        _viewer = viewer.NetworkObjectId;
        // 首死翻到天使时，抽牌的是幽灵，复活的就是它自己。活鼠抽的天使救的是别人。
        _selfRevived = result.Card == TarotCard.Angel && !game.RatControllers.Exists(r => r && r.NetworkObjectId == result.Caster);
        ReadNames(game, viewer.NetworkManager.ServerTime.Time);
        // 翻出一张牌，用原版弹窗冒出来的那一声。
        if (AudioManager.instance)
            AudioManager.instance.Popup_Appear.Play();
    }

    // 复活的新身体和玩家名可能晚于牌面。只补缺少的名字，已经读到的名字保留到这张牌收起。
    private static bool ReadNames(GameManager game, double now)
    {
        var before = (_caster, _target, _partner);
        foreach (var other in game.AllPlayerControllers)
        {
            if (!other || !other.IsSpawned || other.UserNameVar.Value.Length == 0)
                continue;
            ulong id = other.NetworkObjectId;
            if (_caster == null && id == _result.Caster)
                _caster = PlayerName(other);
            if (_target == null && id == _result.Target)
                _target = id == _result.Caster ? _caster : PlayerName(other);
            if (HasPartner && _partner == null && id == _result.Partner)
                _partner = id == _result.Caster ? _caster : id == _result.Target ? _target : PlayerName(other);
        }
        _nextNames = _caster == null || _target == null || (HasPartner && _partner == null)
            ? now + .2d : double.PositiveInfinity;
        return before != (_caster, _target, _partner);
    }

    // 通灵师按原身识别配对。普通幽灵按当前身体看队友翻牌。
    private static PlayerController Viewer(PlayerController actor) =>
        actor is GhostController ghost && ghost && Projection.BodyOf(ghost) is RatController body && body ? body : actor;

    private static string Readable(TextMeshProUGUI line, string name)
    {
        var font = line.font;
        if (!font || font.HasCharacters(name, out uint[] _, true, true))
            return name;
        // 尝试原字体和后备字库后，按完整文字元素略过缺字，避免拆开代理对。
        var text = new System.Text.StringBuilder(name.Length);
        var parts = StringInfo.GetTextElementEnumerator(name);
        while (parts.MoveNext())
        {
            string part = parts.GetTextElement();
            if (font.HasCharacters(part, out uint[] _, true, true))
                text.Append(part);
        }
        string visible = text.ToString().Trim();
        return visible.Length == 0 ? Copy["target.rat"] : visible;
    }

    private static string Player(ulong id, string name, string you) => id == _viewer ? Copy[you] : Readable(_receiver, name);

    private static string Lovers()
    {
        if (_result.Partner == _result.Target)
            return Copy["lovers.none"];
        if (!Involved)
            return Copy["lovers.effect"];
        // 只显示这次平分对本人造成的变化。舍入为零时不声称没有发生平分。
        int delta = _result.ShareDelta;
        if (_viewer != _result.Target)
            delta = -delta;
        return delta == 0 ? Copy["lovers.effect"] :
            Copy.Format(delta > 0 ? "lovers.gain" : "lovers.give", System.Math.Abs(delta));
    }

    // 从上往下连起来是一句话：谁、和谁或到谁身旁、怎么了，最后才是谁抽的。翻开以前和愚者的假面只写牌名。
    private static void Write(TarotCard face)
    {
        string key = face.ToString().ToLowerInvariant();
        bool final = face == _result.Card;
        HudArt.Set(_name, Copy[face == TarotCard.None ? "turning" :
            final && face == TarotCard.Lovers && Paired ? "lovers.split" : key + ".name"]);
        HudArt.Set(_receiver, !final || Shared ? "" : _result.Card == TarotCard.Angel ?
            Player(_result.Partner, _partner ?? Words.Events["swap.name"], "target.you") :
            Player(_result.Target, _target ?? Copy["target.rat"], "target.you"));
        HudArt.Set(_other, final && Paired ? Player(_result.Partner, _partner ?? Copy["lovers.other"], "partner.you") : "");
        string[] words = Copy[_result.Card == TarotCard.Star ? "partner.beside" : "partner.and"].Split("{0}");
        HudArt.Set(_link, final && Paired ? words[0].Trim() : "");
        HudArt.Set(_tail, final && Paired ? words[1].Trim() : "");
        HudArt.Set(_effect, !final ? "" : face == TarotCard.Lovers ? Lovers() : Copy[key + ".effect"]);
        HudArt.Set(_by, !final || !ByOther ? "" : _result.Caster == _viewer ? Copy["caster.you"] :
            Copy.Format("caster.by", Readable(_by, _caster ?? Words.JobName(Job.Tarot))));
        Stack();
    }

    // 空行不占位置，剩下的行整叠在面板里居中。
    private static void Stack()
    {
        var lines = new[] { _name, _receiver, _other, _effect, _by };
        float y = 0;
        foreach (var line in lines)
        {
            HudArt.Visible(line, line.text.Length > 0);
            if (line.text.Length > 0)
                y += (line.rectTransform.sizeDelta.y - Loose) * .5f;
        }
        foreach (var line in lines)
        {
            if (line.text.Length == 0)
                continue;
            float half = (line.rectTransform.sizeDelta.y - Loose) * .5f;
            line.rectTransform.anchoredPosition = new Vector2(0, y - half);
            y -= 2 * half;
        }
        HudArt.Visible(_link, _link.text.Length > 0);
        HudArt.Visible(_tail, _tail.text.Length > 0);
        if (_other.text.Length == 0)
            return;
        // 连接的字比名字小，三段各画各的，再按实际宽度并成一行。
        float front = Wide(_link), back = Wide(_tail);
        float name = Mathf.Min(_other.GetPreferredValues(_other.text).x + 2, LineWidth - front - back);
        float left = -(front + name + back) * .5f, row = _other.rectTransform.anchoredPosition.y;
        _other.rectTransform.sizeDelta = new Vector2(name, PlayerRow + Loose);
        _link.rectTransform.anchoredPosition = new Vector2(left + (front - Gap) * .5f, row);
        _other.rectTransform.anchoredPosition = new Vector2(left + front + name * .5f, row);
        _tail.rectTransform.anchoredPosition = new Vector2(left + front + name + (back + Gap) * .5f, row);
    }

    private static float Wide(TextMeshProUGUI word) =>
        word.text.Length == 0 ? 0 : word.GetPreferredValues(word.text).x + Gap;

    private static void Build(GameScreen screen)
    {
        HudArt.DestroyOwned(_root);
        _language = TextTable.Language;
        _root = HudArt.Rect(screen.transform, "RatLab Tarot", HudArt.Top, 0, 0, Width, Height);
        _group = _root.gameObject.AddComponent<CanvasGroup>();
        _group.blocksRaycasts = _group.interactable = false;
        var reading = HudArt.Rect(_root, "Reading", HudArt.Mid, 56, 0, 588, Height - 4);
        HudArt.Ribbon(screen, reading, HudArt.Milk);
        TextMeshProUGUI Line(string name, float height, int size, int minimum, Color color) => HudArt.SingleLine(
            HudArt.Rect(reading, name, HudArt.Mid, 0, 0, LineWidth, height + Loose), size, minimum, color, TextAlignmentOptions.Center);
        Color brown = new Color32(91, 60, 48, 255);
        _name = Line("Name", NameRow, 36, 26, Plum);
        // 名字不能截断。常见的长名缩到 20 上下，13 留给 32 个字母全是 W 的名字。
        _receiver = Line("Target", PlayerRow, 25, 13, Red);
        _other = Line("Partner", PlayerRow, 25, 13, Red);
        _effect = Line("Effect", EffectRow, 30, 24, HudArt.Ink);
        _by = Line("Caster", CasterRow, 22, 13, brown);
        _link = Line("Link", PlayerRow, 22, 22, brown);
        _tail = Line("Tail", PlayerRow, 22, 22, brown);
        _card = HudArt.Rect(_root, "Card", HudArt.Mid, CardX, 0, 84, 116);
        _card.localScale = Vector3.one * 1.12f;
        HudArt.Ribbon(screen, _card, HudArt.Milk);
        var art = HudArt.Rect(_card, "Seal", HudArt.Mid, 0, 0, 64, 98);
        _face = art.gameObject.AddComponent<Face>();
        _face.raycastTarget = false;
    }

    internal static void Tick()
    {
        if (_result.Card == TarotCard.None)
            return;
        var actor = GameManager.instance ? Tarot.Viewer(GameManager.instance, _result) : null;
        var viewer = Viewer(actor);
        if (!viewer || !viewer.IsSpawned || !actor.IsOwner || !actor.IsControlled ||
            viewer.OwnerClientId != actor.OwnerClientId || !Tarot.TryViewer(actor, _result, out var frame))
        {
            Reset();
            return;
        }
        double now = viewer.NetworkManager.ServerTime.Time;
        float left = (float)(_result.Until - now);
        if (left <= 0)
        {
            Reset();
            return;
        }
        bool warning = frame.CueUntil > now &&
            frame.Cue is Cue.Watched or Cue.Windup or Cue.FollowWindup or Cue.Listening or Cue.Rooted;
        if ((actor is RatController rat && AimFx.GambleThreatens(rat)) || GambleView.State.Turn != 0 || Duel.Contains(actor) || Exile.Contains(viewer.NetworkObjectId) || warning ||
            TimingCheckHud.Visible || BreakFree.Visible ||
            !GameCanvas.instance || GameCanvas.instance.CurrentScreen is not GameScreen screen ||
            (InputController.instance && InputController.instance.GetShowTodo()))
        {
            Hide();
            return;
        }
        var area = ((RectTransform)screen.transform).rect;
        float scale = Mathf.Clamp01((area.width - 24) / Width);
        float top = HudArt.TransientTop(screen, Width * scale);
        // 临时通知占满上半屏时让位，不挤过准星，也不暂停本次揭晓。
        float room = (area.height * .5f - top - 24) / Height;
        if (scale <= 0 || room < Mathf.Min(.75f, scale))
        {
            Hide();
            return;
        }
        bool changed = _viewer != viewer.NetworkObjectId;
        _viewer = viewer.NetworkObjectId;
        if (now >= _nextNames)
            changed |= ReadNames(GameManager.instance, now);
        if (!_root || _root.parent != screen.transform || _language != TextTable.Language)
        {
            Build(screen);
            changed = true;
        }
        _root.anchoredPosition = new Vector2(0, -top);
        _root.localScale = Vector3.one * Mathf.Min(scale, room);
        HudArt.Visible(_root, true);

        // 愚者的第一面只显示借来的图案和牌名，不提前显示结果。
        float elapsed = Mathf.Max(0, Tarot.RevealSeconds - left);
        bool second = _result.Card == TarotCard.Fool && elapsed >= .76f;
        float turn = Mathf.SmoothStep(0, 1, (elapsed - (second ? .76f : .12f)) / .44f);
        TarotCard face = second ? turn < .5f ? _result.Reveal : _result.Card :
            turn < .5f ? TarotCard.None : _result.Reveal;
        if (face != _face.Card || changed)
        {
            if (face != _face.Card)
            {
                _face.Card = face;
                _face.SetVerticesDirty();
            }
            Write(face);
        }
        float angle = turn < .5f ? turn * 180f : (turn - 1) * 180f;
        _card.localRotation = Quaternion.Euler(0, angle, Mathf.SmoothStep(10, 4, elapsed / .55f));
        _card.anchoredPosition = new Vector2(CardX, 3 * Mathf.Sin(Mathf.PI * turn));
        _group.alpha = Mathf.SmoothStep(0, 1, Mathf.Min(elapsed / .12f, left / .28f));
    }

    internal static void Hide() => HudArt.Visible(_root, false);

    internal static void Reset()
    {
        HudArt.DestroyOwned(_root);
        _root = _card = null;
        _name = _receiver = _other = _effect = _by = _link = _tail = null;
        _face = null;
        _group = null;
        _caster = _target = _partner = null;
        _result = default;
    }

    // 牌背和牌面共用一张小网格，旋转时只动原生 RectTransform。
    private sealed class Face : Graphic
    {
        internal TarotCard Card;

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            void Triangle(Vector2 a, Vector2 b, Vector2 c, Color ink)
            {
                // 镜像两侧仍与牌框的三角形保持同向。
                var ab = b - a;
                var ac = c - a;
                if (ab.x * ac.y > ab.y * ac.x)
                    (b, c) = (c, b);
                int start = mesh.currentVertCount;
                mesh.AddVert(a, ink, Vector2.zero);
                mesh.AddVert(b, ink, Vector2.zero);
                mesh.AddVert(c, ink, Vector2.zero);
                mesh.AddTriangle(start, start + 1, start + 2);
            }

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
                int count = radius < 5 ? 12 : 32;
                mesh.AddVert(at, ink, Vector2.zero);
                for (int i = 0; i <= count; i++)
                {
                    mesh.AddVert(at + Ray(i, count) * radius, ink, Vector2.zero);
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
                case TarotCard.HangedMan:
                    Stroke(new(-14, 24), new(14, 24), 4, Plum);
                    Stroke(new(4, 24), new(4, 7), 4, Red);
                    Stroke(new(4, 15), new(-10, 12), 4, Plum);
                    Stroke(new(-10, 13), new(-3, 4), 4, Plum);
                    Quad(new(-8, -6), new(-5, 7), new(6, 7), new(8, -6), Red);
                    Disc(new(0, -10), 6, Plum);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Stroke(new(5 * side, -2), new(16 * side, 6), 4, Red);
                        Disc(new(8 * side, -9), 6, Plum);
                        Disc(new(8 * side, -9), 3, gold);
                    }
                    Triangle(new(-9, -11), new(9, -11), new(0, -26), Plum);
                    Disc(new(-3, -15), 1.7f, paper);
                    Disc(new(3, -15), 1.7f, paper);
                    Disc(new(0, -25), 2.3f, Red);
                    break;
                case TarotCard.Fool:
                    break;
                case TarotCard.Lovers:
                    Disc(new(-8, 4), 13, Plum);
                    Disc(new(-8, 4), 9, paper);
                    Disc(new(8, -4), 13, Red);
                    Disc(new(8, -4), 9, paper);
                    Diamond(0, 0, 4, gold);
                    break;
                case TarotCard.Death:
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Stroke(new(-16, 13 * side), new(16, -13 * side), 4, Red);
                        Disc(new(17 * side, 14), 3, Red);
                        Disc(new(17 * side, -14), 3, Red);
                    }
                    Disc(new(0, 4), 15, Plum);
                    Quad(new(-9, -16), new(-9, -5), new(9, -5), new(9, -16), Plum);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Disc(new(6 * side, 5), 4, paper);
                        Stroke(new(3 * side, -12), new(3 * side, -16), 2, paper);
                    }
                    Triangle(new(-3, -7), new(0, -1), new(3, -7), paper);
                    break;
                case TarotCard.Devil:
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Triangle(new(7 * side, 9), new(20 * side, 24), new(17 * side, 2), Plum);
                        Triangle(new(12 * side, 2), new(23 * side, 6), new(13 * side, -8), Red);
                    }
                    Disc(Vector2.zero, 15, Red);
                    Triangle(new(-11, -9), new(11, -9), new(0, -22), Red);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Triangle(new(2 * side, 0), new(12 * side, 6), new(9 * side, -2), gold);
                        Triangle(new(3 * side, -8), new(8 * side, -7), new(5 * side, -14), paper);
                    }
                    break;
                case TarotCard.World:
                    Disc(Vector2.zero, 20, Plum);
                    Disc(Vector2.zero, 17, paper);
                    for (int i = 0; i < 24; i++)
                    {
                        var a = Ray(i, 24);
                        var b = Ray(i + 1, 24);
                        Stroke(new(a.x * 9, a.y * 18), new(b.x * 9, b.y * 18), 2, Plum);
                    }
                    for (int y = -8; y <= 8; y += 8)
                        Stroke(new(-17, y), new(17, y), 2, Plum);
                    Disc(new(10, -11), 12, paper);
                    Disc(new(10, -11), 10, Red);
                    Stroke(new(4, -10), new(9, -15), 3, paper);
                    Stroke(new(7, -15), new(16, -6), 3, paper);
                    break;
                case TarotCard.Magician:
                    for (int side = -1; side <= 1; side += 2)
                    {
                        int y = 10 * side;
                        Stroke(new(-19 * side, y), new(12 * side, y), 5, side > 0 ? Red : Plum);
                        Triangle(new(10 * side, y + 8), new(21 * side, y), new(10 * side, y - 8),
                            side > 0 ? Red : Plum);
                    }
                    Stroke(new(-11, -22), new(8, 15), 8, paper);
                    Stroke(new(-11, -22), new(8, 15), 4, Plum);
                    Diamond(8, 16, 5, gold);
                    break;
                case TarotCard.Star:
                    for (int i = 0; i < 8; i++)
                    {
                        var axis = Ray(i, 8);
                        var wing = new Vector2(-axis.y, axis.x);
                        Triangle(wing * 6, axis * (i % 2 == 0 ? 22 : 18), wing * -6, Plum);
                    }
                    Diamond(0, 0, 8, gold);
                    Disc(Vector2.zero, 3, Red);
                    Diamond(17, 19, 3, Red);
                    Diamond(-17, -19, 3, Red);
                    break;
                case TarotCard.Hierophant:
                    Disc(new(-9, 15), 8, Plum);
                    Disc(new(-9, 15), 5, gold);
                    Disc(new(-9, 15), 2, Plum);
                    Stroke(new(-2, 15), new(18, 15), 4, Plum);
                    Stroke(new(8, 15), new(8, 9), 4, Plum);
                    Stroke(new(16, 15), new(16, 9), 4, Plum);
                    Stroke(new(-19, 1), new(19, 1), 4, Plum);
                    Stroke(new(-19, -19), new(19, -19), 4, Plum);
                    for (int x = -17; x <= -5; x += 6)
                        Stroke(new(x, 1), new(x, -19), 3, Plum);
                    Quad(new(10, -23), new(10, 6), new(19, 2), new(19, -20), Red);
                    Disc(new(13, -8), 1.5f, gold);
                    break;
                case TarotCard.Angel:
                    for (int i = 0; i < 20; i++)
                    {
                        var a = Ray(i, 20);
                        var b = Ray(i + 1, 20);
                        Quad(new(a.x * 8, 19 + a.y * 2.5f), new(b.x * 8, 19 + b.y * 2.5f),
                            new(b.x * 12, 19 + b.y * 5.5f), new(a.x * 12, 19 + a.y * 5.5f), gold);
                    }
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Triangle(new(7 * side, 4), new(23 * side, 14), new(10 * side, -9), Plum);
                        Triangle(new(8 * side, -3), new(21 * side, 2), new(9 * side, -14), Plum);
                        Triangle(new(6 * side, -9), new(17 * side, -7), new(5 * side, -18), Plum);
                        Disc(new(3 * side, 3), 4, Red);
                    }
                    Triangle(new(-7, 3), new(7, 3), new(0, -8), Red);
                    Diamond(0, -18, 2, gold);
                    break;
            }
        }
    }
}
