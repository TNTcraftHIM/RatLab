using RatLab.Advanced;
using TMPro;
using UnityEngine;

namespace RatLab.Practice;

internal static class PracticeHud
{
    private static readonly string[] Names =
    {
        "假鼠分身", "爆发与挣脱", "隔墙侦察", "抓鼠送笼",
        "数独越狱", "厨师流派", "打烊前 60 秒", "静步躲避",
        "飞鼠滑翔", "灵魂出窍", "萨满呼雷", "随机餐厅", "魔术师", "魔术师救援",
        "双炉齐鸣", "摆柜绕路实验"
    };
    private static readonly string[] Hints =
    {
        "F 放出镜像假身，左右变向试试",
        $"被抓后连按 {Struggle.Required} 次 F 挣脱",
        "F 看厨师和最近的任务",
        "按 E 抓鼠，按 T 到笼边，再按 E",
        "对准中间空格按 E 填 1",
        "左 Shift 主技能    V 切换厨师流派",
        "60 秒内抓 3 只鼠，不可传送",
        "3 秒后厨师敲锅，听见后立即停步",
        "下落时按住空格，滑到接近地面再松手",
        "F 离体，飞近奶酪按 E 拿放",
        "F 全图落雷，震落厨师手里的鼠或物品",
        "任务和法阵每局换位",
        "按 F 和随机队友换位，被抱着也能用",
        "F 换位，回头对准笼门长按 E 救他",
        "瞄准下旋钮按 E，让两台微波炉同时运转",
        "横摆或竖摆备餐柜，比较两侧绕路距离"
    };

    private static RectTransform _root, _menu, _banner;
    private static TextMeshProUGUI _title, _instruction, _hint, _buttons;
    private static readonly TextMeshProUGUI[] Items = new TextMeshProUGUI[Names.Length];
    private const string Keys = "1234567890-=XJKP";
    private static int _previous;
    private static float _changed;
    internal static bool Preview;

    private static void Build(GameScreen screen)
    {
        _root = HudArt.Rect(screen.transform, "Room practice", HudArt.Left, 24, -24, 600, 180);
        _banner = HudArt.Rect(_root, "Course", HudArt.Left, 0, 0, 340, 60);
        _banner.localRotation = Quaternion.Euler(0, 0, 1.8f);
        HudArt.Ribbon(screen, _banner, HudArt.Gold);
        _title = HudArt.Label(HudArt.Rect(_banner, "Title", HudArt.Mid, 0, 0, 315, 56),
            30, HudArt.Ink, TextAlignmentOptions.Center);
        _instruction = HudArt.Label(HudArt.Rect(_root, "Goal", HudArt.Left, 6, -61, 684, 48), 30,
            Color.white, TextAlignmentOptions.Left, true);
        _hint = HudArt.Label(HudArt.Rect(_root, "Action", HudArt.Left, 6, -109, 668, 40), 24,
            HudArt.Gold, TextAlignmentOptions.Left, true);
        _buttons = HudArt.Label(HudArt.Rect(_root, "Controls", HudArt.Left, 6, -151, 668, 36),
            22, Color.white, TextAlignmentOptions.Left, true);

        // 数字键一列，其余快捷键一列，给下方原版体力条和技能提示留出空间。
        const int rows = 10;
        _menu = HudArt.Rect(_root, "Courses", HudArt.Left, 0, -204, 566, 30 + 42 * rows);
        _menu.localRotation = Quaternion.Euler(0, 0, 1f);
        HudArt.Ribbon(screen, _menu, HudArt.Milk);
        for (int i = 0; i < Items.Length; i++)
        {
            var label = HudArt.Rect(_menu, "Course " + (i + 1), HudArt.Left,
                26 + i / rows * 270, -14 - i % rows * 42, 252, 40);
            Items[i] = HudArt.Label(label, 26, HudArt.Ink);
        }
        _previous = 0;
    }

    public static void Hide() => HudArt.Visible(_root, false);

    public static void Draw(Course course, bool menu)
    {
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        if (!_root)
            Build(screen);
        // Replace only the hint in the solo room. Holding Tab still opens the game's task sheet.
        HudArt.Visible(screen.TodoText, false);
        if (InputController.instance.GetShowTodo())
        {
            Hide();
            return;
        }
        HudArt.Visible(_root, true);
        HudArt.Visible(_menu, menu || Preview);
        int number = (int)course;
        if (_previous != number)
        {
            _previous = number;
            _changed = Time.unscaledTime;
            _title.text = $"[ {Keys[number - 1]} ]     {Names[number - 1]}";
            _instruction.text = Hints[number - 1];
            for (int i = 0; i < Items.Length; i++)
            {
                Items[i].text = $"{Keys[i]}     {Names[i]}";
                Items[i].color = i + 1 == number ? new Color32(180, 54, 22, 255) : HudArt.Ink;
            }
        }
        _banner.localScale = Vector3.one * (1f + .08f * Mathf.Sin(Mathf.Clamp01((Time.unscaledTime - _changed) * 4f) * Mathf.PI));
        string hint = course switch
        {
            Course.Sprint => "按住 Shift 加速 2 秒    镜像碰墙消失",
            Course.Escape => "挣脱或按 G 放手再按 F    无限体力 4 秒，共用冷却 45 秒",
            Course.Rescue => "再按 F 收回    G 回书柜    T 到笼前长按 E 救援",
            Course.Capture => "G 辅助抓鼠或送笼",
            Course.Sudoku => "按 G 自动补上最后一格",
            Course.Listening when CageMove.Remaining(Exercises.Chef.OwnerClientId) > 0 =>
                "T 跟到新笼位    G 切换陪练跑动",
            Course.Listening when Listening.CageDistance(Exercises.Chef) <= Balance.CageMoveReach =>
                "空手对准笼门，按住交互键 0.8 秒    转头或松手取消",
            Course.Listening when Session.Style == ChefStyle.Hunt => "瞄准 0.5 秒，锁定后追踪 7 秒    T 到笼前",
            Course.Listening => Exercises.Moving ? "G 让陪练停下    T 到笼门前" : "G 让陪练跑动    T 到笼门前",
            Course.Swap => (Exercises.SwapScene switch
            {
                1 => "从笼里换到厨师手里",
                2 => "从手里换进笼子",
                _ => "随机换位"
            }) + "    G 换场景    J 练救援",
            Course.RescueRelay => Exercises.RelayText,
            Course.TwinOvens => TwinOvens.Text,
            Course.PrepCounter => !PrepCounter.Root ? "备餐柜未载入    R 重试" :
                Exercises.CounterMouse ? "鼠视角    T 切到厨师视角" : "厨师视角    T 切到鼠视角",
            Course.Layout => Exercises.Station,
            Course.ClosingTime => Exercises.ChallengeText,
            Course.Flight => "G 回到空中    松手或耗尽体力后，落差大仍会摔晕",
            Course.Spirit => "飞回紫色身体按 F    T 换走身体    G 模拟被抓",
            Course.Thunder => "G 切换抱鼠或奶酪    R 重练",
            Course.Dodge => "预警结束前停步或躲进容器    开侦察也会被听见",
            _ => ""
        };
        HudArt.Set(_hint, hint);
        const string controls = "H  练习菜单      R  重练";
        HudArt.Set(_buttons, !TrainingRules.KitchenCourse(course) ? controls : Exercises.AlternateCounter
            ? controls + "      G  换横柜重练" : controls + "      G  换纵柜重练");
    }
}
