using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static class PracticeHud
{
    private static GUIStyle _body, _strong, _title;
    private static readonly Color Deep = new(.045f, .15f, .13f, .96f);
    private static readonly Color Gold = new(1f, .83f, .42f);
    private static readonly Color Mint = new(.71f, .9f, .8f);
    private static readonly string[] Names = { "诈骗师 · 诱饵短冲", "格斗者 · 被抓挣脱", "侦察员 · 熄灯救援", "厨师 · 抓鼠送笼", "数独 · 最后一格", "厨师 · 电脑反制", "限时挑战 · 打烊前 60 秒" };
    private static readonly string[] Details =
    {
        "空手按住 W + Shift 再按 F。\n留意短冲、体力和冷却。",
        "被抱满半秒后按 F，马上逃跑。\n离笼太近时不能挣脱。",
        "按 F 侦察，瞄准笼门长按 E 救援。\nG 辅助开门，V 对比开锁时间。",
        "对准鼠按 E 抓起，T 到笼边按 E。\nG 可辅助抓鼠或送笼。",
        "在笼里对准中间空格按 E 补 1。\n也可按 G 补上最后一格。",
        "按 F 关手电，Ctrl 蹲下 2.5 秒。\n空手靠近电脑可回退一道题。",
        "60 秒内用 E 把 3 只鼠送进笼。\n不可传送或辅助，R 可重试。"
    };

    private static void Styles()
    {
        if (_body != null)
            return;
        var font = Font.CreateDynamicFontFromOSFont("Microsoft YaHei", 16);
        _body = new GUIStyle(GUI.skin.label) { font = font, fontSize = 15, richText = false, alignment = TextAnchor.MiddleLeft };
        _strong = new GUIStyle(_body) { fontStyle = FontStyle.Bold, fontSize = 16 };
        _title = new GUIStyle(_strong) { fontSize = 20 };
        _body.normal.textColor = _strong.normal.textColor = _title.normal.textColor = Color.white;
    }

    private static void Box(Rect rect, Color color)
    {
        var old = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = old;
    }

    private static void Text(float x, float y, string message, Color color, GUIStyle style, float height = 26)
    {
        var old = GUI.color;
        GUI.color = color;
        GUI.Label(new Rect(x, y, 304, height), message, style);
        GUI.color = old;
    }

    public static void Write(Rect rect, string message)
    {
        Styles();
        GUI.Label(rect, message, _body);
    }

    public static void Load(string phase)
    {
        Styles();
        Box(new Rect(16, 16, 324, 78), Deep);
        Text(32, 25, "RAT LAB   /   本地练习房", Gold, _title);
        Text(32, 56, phase ?? "启动中", Color.white, _body);
    }

    public static void Notice(string message)
    {
        Styles();
        var x = Screen.width / 2f - 210;
        Box(new Rect(x, 20, 420, 40), Deep);
        var before = GUI.color;
        GUI.color = Gold;
        GUI.Label(new Rect(x + 16, 23, 396, 34), message, _strong);
        GUI.color = before;
    }

    public static void Draw(Course course, bool checking)
    {
        Styles();
        int index = (int)course - 1;
        Box(new Rect(16, 16, 296, 398), Deep);
        Text(32, 26, "RAT LAB    /    单人练习", Gold, _title);
        Text(32, 55, checking ? "正在进行实机自检" : "数字键切换，随时重练", Mint, _body);
        for (int i = 0; i < Names.Length; i++)
        {
            int top = 88 + i * 28;
            if (i == index)
                Box(new Rect(27, top, 274, 27), new Color(.22f, .41f, .33f, 1f));
            Text(36, top, (i + 1) + "     " + Names[i], i == index ? Gold : Color.white, i == index ? _strong : _body);
        }
        Text(32, 287, Details[index], Color.white, _body, 48);
        Text(32, 339, course == Course.ClosingTime ? Exercises.ChallengeText : Exercises.LiveStatus, Mint, _body);
        Text(32, 372, "R 重练    B 熄灯联动    H 收起", Gold, _strong);
    }
}
