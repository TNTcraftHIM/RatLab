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
        "飞鼠爬墙与滑翔", "通灵与借尸", "萨满呼雷", "随机餐厅", "魔术师", "魔术师救援",
        "双炉齐鸣", "摆柜绕路实验", "百变鼠", "傀儡师·活鼠", "傀儡师·尸体", "隐身鬼观摩"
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
        "T 到墙脚，按 W 爬墙，爬升时按跳跃蹬开",
        "F 离体最多 16 秒，飞近奶酪按 E 拿放",
        "F 全图落雷，震落厨师手里的鼠或物品",
        "任务和法阵每局换位",
        "按 F 和随机队友换位，被抱着也能用",
        "F 换位，回头对准笼门长按 E 救他",
        "瞄准下旋钮按 E，让两台微波炉同时运转",
        "横摆或竖摆备餐柜，比较两侧绕路距离",
        "每 30 秒随机轮换一次",
        "空手靠近队友，按 F 套上最近的鼠",
        "空手靠近尸体，按 F 套上最近的鼠",
        "鼠视角    G 让厨师隐身或显形    6 接手厨师"
    };

    private static RectTransform _root, _menu, _banner;
    private static TextMeshProUGUI _title, _instruction, _hint, _buttons;
    private static readonly TextMeshProUGUI[] Items = new TextMeshProUGUI[Names.Length];
    private const string Keys = TrainingRules.Shortcuts;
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
            Course.Listening when LocalView.Cloaked(Exercises.Chef) =>
                "完全隐身后按 Shift 或交互键显形    显形后另按交互键抓鼠",
            Course.Listening when CageMove.Remaining(Exercises.Chef.OwnerClientId) > 0 =>
                "T 跟到新笼位    G 切换陪练跑动",
            Course.Listening when CageMove.Distance(Exercises.Chef) <= Balance.CageMoveReach =>
                "空手对准笼门，按住交互键 0.8 秒    转头或松手取消",
            Course.Listening when Session.Style == ChefStyle.Cloak =>
                "空手按 Shift 隐身，无冷却    G 切换陪练跑动    N 观摩",
            Course.Cloak => CloakHint(),
            Course.Listening when Session.Style == ChefStyle.Scarecrow =>
                "假人保留 6 秒    再按 Shift 读条 0.8 秒折返",
            Course.Listening when Session.Style == ChefStyle.Dash =>
                "空手蓄力 0.4 秒，向前飞扑    停下后按 E 抓鼠",
            Course.Listening when Session.Style == ChefStyle.Ticket =>
                "在平地铺小票    G 切换陪练跑动，观察封条是否被踩破",
            Course.Listening => Exercises.Moving ? "G 让陪练停下    预警 1.8 秒，标记 1.5 秒" :
                "G 让陪练跑动    预警 1.8 秒，标记 1.5 秒",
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
            Course.Flight when Movement.Climbing => "松开方向停爬    按跳跃蹬开，离墙后按住跳跃滑翔",
            Course.Flight => "G 到空中    下落时按住跳跃和方向，按住 Shift 冲刺",
            Course.Spirit => SpiritHint(),
            Course.PuppetAlly or Course.PuppetCorpse => PuppetHint(course),
            Course.Wildcard => WildcardHint(),
            Course.Thunder => "G 切换抱鼠或奶酪    R 重练",
            Course.Dodge => "1.8 秒内停步或躲进容器    开侦察也会被听见",
            _ => ""
        };
        HudArt.Set(_hint, hint);
        const string controls = "H  练习菜单      R  重练";
        HudArt.Set(_buttons, course == Course.Listening ? controls + "      T  到笼门前" :
            TrainingRules.PuppetCourse(course) ? controls + (PuppetPracticeView.ThirdPerson ? "      T  第一人称" : "      T  第三人称") :
            !TrainingRules.KitchenCourse(course) ? controls : Exercises.AlternateCounter
            ? controls + "      G  换横柜重练" : controls + "      G  换纵柜重练");
    }

    private static string PuppetHint(Course course)
    {
        var held = Exercises.Chef.HeldRat;
        if (held)
        {
            string result = held == Exercises.Mice[0] ? "你被抓住了" :
                course == Course.PuppetCorpse ? "厨师抓到尸体，你仍能跑" : "厨师抓到队友，你仍能跑";
            HudArt.Set(_instruction, result);
            return "G 让厨师放手    R 从头再练";
        }
        if (Puppet.Active)
        {
            HudArt.Set(_instruction, PuppetPracticeView.ThirdPerson ? "转动镜头看外观    G 让厨师来抓" : "T 切到第三人称看外观    G 让厨师来抓");
            return "冷却中也能按 F 脱下    每秒多耗 1% 饱食度";
        }
        if (LocalView.TryGetState(Exercises.Mice[0], out var frame) && frame.Wait > 0)
        {
            HudArt.Set(_instruction, "冷却结束后可再次套上");
            return "冷却从套上时开始    R 立即重练";
        }
        HudArt.Set(_instruction, Hints[(int)course - 1]);
        return "套上消耗 5% 饱食度，冷却 20 秒    G 试试直接被抓";
    }

    private static string CloakHint()
    {
        return Jobs.State(Exercises.Chef).Cloak switch
        {
            CloakPhase.Entering => "两声钟    厨师逐渐隐身",
            CloakPhase.Hidden => "隐身中    F 试侦察    G 让厨师显形",
            CloakPhase.Leaving => "三声钟    完全显形后才能抓鼠",
            _ => "G 让厨师隐身    显形后可立即再隐身"
        };
    }

    private static string SpiritHint() => Projection.Active
        ? Projection.VesselFor(Projection.Spirit) ? "F 永久借尸，原身体死亡，保留自己的冷却" :
            "F 回本体    Y 准备借尸    T 移走本体    G 抱起或放下"
        : Exercises.Mice[0].IsInCage() ? "F 可在笼内离体    回本体仍在笼内" :
            "离体后按 Y 到队友遗体旁，再按 F 永久借尸";

    private static string WildcardHint()
    {
        var state = Jobs.State(Exercises.Mice[0]);
        int left = Mathf.Max(0, Mathf.CeilToInt((float)(state.RotationAt - GameManager.instance.NetworkManager.ServerTime.Time)));
        string role = state.Job switch
        {
            Job.Trickster => "诈骗师",
            Job.Fighter => "格斗者",
            Job.Glider => "飞鼠",
            Job.Scout => "侦察员",
            Job.Shaman => "萨满",
            Job.Magician => "魔术师",
            Job.Medium => "通灵师",
            Job.Puppeteer => "傀儡师",
            _ => "空档"
        };
        HudArt.Set(_instruction, left == 0 && Projection.Active ? "通灵师    离体结束后轮换" : $"{role}    {left} 秒后轮换");
        if (state.Job == Job.None)
            return Exercises.Chef.HeldRat ? "本轮没有技能    G 让厨师放手" : "本轮没有技能，倒计时结束自动再抽";
        if (Projection.Active)
            return SpiritHint();
        if (RatStatus.CageBlocks(Exercises.Mice[0], state.Job))
            return "笼内只能用通灵师或魔术师的技能    T 到笼外";
        if (Exercises.Chef.HeldRat)
            return "G 让厨师放手    F 使用当前能力";
        return state.Job switch
        {
            Job.Glider => "T 到墙脚    G 到空中，按住跳跃滑翔，Shift 冲刺",
            Job.Scout => "G 到书柜前    F 侦察或收回",
            Job.Fighter => "G 模拟被抓    F 爆发或连按挣脱",
            Job.Shaman => "G 让厨师抱住陪练    F 落雷",
            Job.Magician => "G 让厨师抱住陪练    F 随机换位",
            Job.Medium => "F 离体    Y 准备借尸    G 回起点",
            Job.Puppeteer when !Puppet.Active && state.Wait > 0 => "冷却结束后可再次套上    G 安排队友",
            Job.Puppeteer => Puppet.Active ? "F 脱下    G 让厨师来抓    换招自动脱下" : "G 安排队友    空手靠近按 F 套上",
            Job.Trickster => "G 回起点    F 放出镜像",
            _ => "等待下一次轮换"
        };
    }
}
