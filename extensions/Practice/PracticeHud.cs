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
        "飞鼠", "通灵与借尸", "萨满", "随机餐厅", "魔术师", "魔术师救援",
        "同时开两台微波炉", "摆柜绕路实验", "百变鼠", "傀儡师·队友", "傀儡师·鼠尸", "隐行者观摩",
        "大力士", "布夹与处理夹伤", "电脑运算", "往两厕丢纸团", "自制拼房", "鼠道换位", "餐厅扩建", "厨房门留缝", "押送大力士", "原房重组"
    };
    private static string _taunt, _sprint, _jump, _use, _eat, _map;
    internal static string UseKey => _use;
    internal static string PlaceKey => _eat;
    private static bool _pad;
    private static float _nextBindings;
    private static string[] _hints;

    // 设备切换立即刷新，原设备改键时重新读取生效绑定。练习专用键仍由键盘直接读取。
    private static bool RefreshBindings()
    {
        bool pad = InputController.instance.CurrentSchemeIsController;
        if (_hints != null && pad == _pad && Time.unscaledTime < _nextBindings)
            return false;
        _pad = pad;
        _nextBindings = Time.unscaledTime + .2f;
        var keys = (HudArt.Binding("Taunt"), HudArt.Binding("Sprint"), HudArt.Binding("Jump"),
            HudArt.Binding("Interact_Use"), HudArt.Binding("Interact_RMB"), HudArt.Binding("ShowToDo"));
        if (_hints != null && keys == (_taunt, _sprint, _jump, _use, _eat, _map))
            return false;
        (_taunt, _sprint, _jump, _use, _eat, _map) = keys;
        _hints = Hints();
        return true;
    }

    private static string[] Hints() => new[]
    {
        $"按 {_taunt} 放出假鼠，左右变向试试",
        $"被抓后按 {_taunt} 挣脱",
        $"按 {_taunt} 看厨师和最近的任务",
        $"瞄准老鼠，按 {_use} 抓住它",
        $"对准中间空格，按 {_use} 填 1",
        $"按 {_sprint} 发动主技能    V 换流派",
        "时间到之前，把老鼠送进笼子",
        "听见敲锅，马上停步",
        $"T 到墙脚，朝墙走，按 {_jump} 蹬开",
        $"按 {_taunt} 离体，飞近奶酪按 {_use} 拿放",
        $"按 {_taunt} 落雷，让厨师松手",
        "找出换了位置的任务和法阵",
        $"按 {_taunt} 和随机队友换位",
        $"按 {_taunt} 换位，再回头救队友",
        $"瞄准下旋钮，按 {_use} 开机",
        "绕过备餐柜，比较两侧路线",
        "试试本轮抽到的技能",
        "靠近队友",
        "靠近鼠尸",
        "观察厨师的身体和手电",
        "吃完食物再冲锋",
        "对准地面布夹",
        "唤醒办公室电脑",
        "往男厕和女厕的马桶各投 4 团纸",
        "按响服务铃，放满一池水",
        "走进鼠道，看看通向哪里",
        "穿过新开的门",
        $"任选两扇厨房门，连续留缝 {TaskProgress.DoorSeconds} 秒",
        "抱稳大力士，送进笼子",
        "探索重新组合的后厨"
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

        // 顶排数字、减号和等号在左列，其余快捷键在右列。保留下方体力条和技能提示的空间。
        int rows = (Items.Length + 1) / 2;
        const int pitch = 34;
        _menu = HudArt.Rect(_root, "Courses", HudArt.Left, 0, -204, 566, 30 + pitch * rows);
        _menu.localRotation = Quaternion.Euler(0, 0, 1f);
        HudArt.Ribbon(screen, _menu, HudArt.Milk);
        for (int i = 0; i < Items.Length; i++)
        {
            var label = HudArt.Rect(_menu, "Course " + (i + 1), HudArt.Left,
                26 + i / rows * 270, -14 - i % rows * pitch, 252, pitch);
            Items[i] = HudArt.Label(label, 26, HudArt.Ink);
        }
        _previous = 0;
    }

    public static void Hide() => HudArt.Visible(_root, false);

    private static string KeyName(int index) => Keys[index] switch
    {
        ';' => "分号",
        '\'' => "引号",
        ',' => "逗号",
        '.' => "句号",
        var key => key.ToString()
    };

    public static void Draw(Course course, bool menu)
    {
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        if (!_root)
            Build(screen);
        // Replace only the hint in the solo room. Holding Tab still opens the game's task sheet.
        HudArt.Visible(screen.TodoText, false);
        if (InputController.instance.GetShowTodo() || PuppetView.Watching(Puppet.Shell))
        {
            Hide();
            return;
        }
        HudArt.Visible(_root, true);
        HudArt.Visible(_menu, menu || Preview);
        int number = (int)course;
        bool rebound = RefreshBindings();
        if (rebound || _previous != number)
            _instruction.text = _hints[number - 1];
        if (_previous != number)
        {
            _previous = number;
            _changed = Time.unscaledTime;
            _title.text = $"[ {KeyName(number - 1)} ]     {Names[number - 1]}";
            for (int i = 0; i < Items.Length; i++)
            {
                Items[i].text = $"{KeyName(i)}     {Names[i]}";
                Items[i].color = i + 1 == number ? new Color32(180, 54, 22, 255) : HudArt.Ink;
            }
        }
        _banner.localScale = Vector3.one * (1f + .08f * Mathf.Sin(Mathf.Clamp01((Time.unscaledTime - _changed) * 4f) * Mathf.PI));
        bool hunters = TrainingRules.HunterCourse(course, Session.Style);
        if (course == Course.Remix)
            HudArt.Set(_title, RemixLab.Title);
        if (course == Course.Annex)
            HudArt.Set(_title, AnnexLab.Title);
        if (course == Course.Branch)
            HudArt.Set(_title, BranchLab.Plan.LayoutName.Length > 0 ? "手绘餐厅" : $"自制拼房  #{BranchLab.Plan.Seed}");
        if (course == Course.Listening)
        {
            HudArt.Set(_title, !hunters ? "[ 6 ]     " + NativeHud.StyleName(Session.Style) : Session.Style == ChefStyle.Bowler ? "[ 6 ]     投掷手" :
                Session.Style == ChefStyle.Hunter ? (Exercises.Chef.IsControlled ? "[ 6 ]     追猎者" : "[ 6 ]     追猎·鼠视角") :
                Exercises.Mole && Exercises.Mole.IsControlled ? "[ 6 ]     内鬼鼠" : "[ 6 ]     牧羊人");
            if (!hunters)
                HudArt.Set(_instruction, _hints[number - 1]);
        }
        string hint = course switch
        {
            Course.Sprint => $"按住 {_sprint} 加速    假鼠碰墙会消失",
            Course.Escape => $"G 让厨师放手    自由时按 {_taunt} 爆发",
            Course.Rescue => $"G 回书柜    T 到笼前，长按 {_use} 救人",
            Course.Capture => CaptureHint(),
            Course.Sudoku => "G 自动补上最后一格",
            Course.Listening when hunters => HunterHint(),
            Course.Listening when LocalView.Cloaked(Exercises.Chef) =>
                $"完全隐身后按 {_use} 显形，再按一次抓鼠",
            Course.Listening when CageMove.Remaining(Exercises.Chef.OwnerClientId) > 0 =>
                "T 跟到新笼位    G 切换陪练跑动",
            Course.Listening when CageMove.Distance(Exercises.Chef) <= Balance.CageMoveReach =>
                $"空手对准空笼，按住 {_use} 搬笼",
            Course.Listening when Session.Style == ChefStyle.Cloak =>
                "空手隐身    G 切换陪练跑动    N 观摩",
            Course.Cloak => CloakHint(),
            Course.Listening when Session.Style == ChefStyle.Scarecrow && !Exercises.Chef.IsControlled =>
                Lesson(("跑出稻草人的视野，躲开警报", "Y 切回守望者")),
            Course.Listening when Session.Style == ChefStyle.Scarecrow =>
                $"再按 {_sprint} 折返    Y 试被盯住",
            Course.Listening => Exercises.Moving ? "敲锅找跑动的鼠    G 让陪练停下" : "G 让陪练跑动，再敲锅找它",
            Course.Swap => (Exercises.SwapScene switch
            {
                1 => "从笼里换到厨师手里",
                2 => "从手里换进笼子",
                _ => "随机换位"
            }) + "    G 换场景    J 练救援",
            Course.RescueRelay => RelayHint(),
            Course.TwinOvens => TwinOvens.Text,
            Course.PrepCounter => !PrepCounter.Root ? "备餐柜未载入    R 重试" :
                Exercises.CounterMouse ? "鼠视角    T 切到厨师视角" : "厨师视角    T 切到鼠视角",
            Course.Layout => Exercises.Station,
            Course.Strongman => StrengthHint(),
            Course.Escort => Lesson(Exercises.EscortLesson),
            Course.Traps => Lesson(Exercises.TrapLesson),
            Course.Computer => ComputerHint(),
            Course.Toilets => Lesson(Exercises.ToiletLesson),
            Course.Branch => Lesson(BranchLab.Lesson) + "    \\ 读图",
            Course.Tubes => Lesson(TubeLab.Lesson),
            Course.Doors => Lesson(DoorLesson.Lesson),
            Course.Annex => Lesson(AnnexLab.Lesson),
            Course.Remix => Lesson(RemixLab.Lesson),
            Course.ClosingTime => Exercises.ChallengeText,
            Course.Flight when Movement.Climbing => $"松开方向停爬，离墙后按住 {_jump} 滑翔",
            Course.Flight => $"G 到空中    下落时按住 {_jump} 滑翔",
            Course.Spirit => SpiritLesson(),
            Course.PuppetAlly or Course.PuppetCorpse => PuppetHint(course),
            Course.Wildcard => WildcardHint(),
            Course.Thunder => "G 切换抱鼠或拿奶酪",
            Course.Dodge => "第一声被听到，厨师就会再敲一次定住你",
            _ => ""
        };
        HudArt.Set(_hint, hint);
        const string controls = "H  练习菜单      R  重练";
        HudArt.Set(_buttons, hunters ? controls + "      V  下一流派" :
            course == Course.Listening ? controls + "      T  到笼门前" :
            course == Course.Branch ? controls + (BranchLab.ShowMap ? "      Y  收起地图" : "      Y  打开地图") + $"      {_map}  大地图" :
            course == Course.Strongman ? controls + "      V  试厨师视角" :
            course == Course.Escort ? controls + "      V  试老鼠视角" :
            course == Course.Traps ? controls + "      T  切换角色" :
            course == Course.Toilets && BonusOvens.CanDrop
                ? controls + "      T  去另一厕" :
            course == Course.Computer ? controls + "      T  回键盘" :
            TrainingRules.PuppetCourse(course) ? controls + (PuppetPracticeView.ThirdPerson ? "      T  第一人称" : "      T  第三人称") :
            !TrainingRules.KitchenCourse(course) ? controls : Exercises.AlternateCounter
            ? controls + "      G  换横柜重练" : controls + "      G  换纵柜重练");
    }

    private static string Lesson((string Goal, string Hint) lesson)
    {
        HudArt.Set(_instruction, lesson.Goal);
        return lesson.Hint;
    }

    private static string ComputerHint()
    {
        var pc = Exercises.PracticeComputer;
        if (!pc)
            return Lesson(("未找到办公室电脑", "按 R 重试"));
        if (pc.IsCompleted)
            return Lesson(("全部答对！", "按 R 换一组题"));
        if (!pc.IsBeingHackedVar.Value)
            return Lesson(($"瞄准数字键，按 {_use} 唤醒电脑", "第一下只开机，第二下才输入数字"));
        // 鼠眼看向数字键时显示器上半截会出画，直接复用原生屏幕的题面与输入。
        string entry = pc.InputText.text;
        if (string.IsNullOrEmpty(entry))
            entry = "_";
        else if (entry.Length > 7)
            entry = "…" + entry.Substring(entry.Length - 6);
        return Lesson(($"{pc.PuzzleText.text}    已输入  {entry}", $"瞄准按键按 {_use}    回车提交    退格删一位"));
    }

    private static string EatAction(RatController rat)
    {
        var food = rat.HeldObject.GetComponent<RatEatable>();
        return food ? $"{(food.InstantlyEat ? "按" : "按住")} {_eat} 吃完食物积力" : $"按 {_use} 放下物品，腾出双手";
    }

    private static string StrengthHint()
    {
        var rat = Exercises.Mice[0];
        bool ally = Exercises.LaunchAlly;
        var frame = Jobs.State(rat);
        if (rat.IsHeldByChef)
            return Lesson((frame.Energy < Tuning.Current.PullCost ? "力量不足，放下后吃点东西" :
                $"连按 {_taunt}，拉偏厨师的准星", "Y 让厨师放手"));
        string swap = ally ? "T 换厨师" : "T 换队友";
        if (rat.HeldObject)
            return Lesson((EatAction(rat), swap));
        if (frame.Energy < Tuning.Current.StrongCost)
            return Lesson(("按 G 拿奶酪块，吃完恢复力量", swap));
        string action = frame.Wait > 0 ? $"再等 {Mathf.CeilToInt(frame.Wait)} 秒就能冲锋" :
            ally ? $"对准队友按 {_taunt}，把它弹上台阶" : $"对准厨师按 {_taunt}，把他撞开";
        return Lesson((action, "G 拿奶酪块    " + swap + "    Y 试被抓"));
    }

    private static string CaptureHint()
    {
        bool held = Exercises.Chef.HeldRat;
        HudArt.Set(_instruction, held ? $"T 到笼边，按 {_use} 送进去" : _hints[(int)Course.Capture - 1]);
        return held ? "G 辅助送笼" : "G 辅助抓鼠";
    }

    private static string RelayHint()
    {
        if (Exercises.Relay.Traded && !Exercises.Relay.Finished)
            HudArt.Set(_instruction, Exercises.Door.IsOpenVar.Value ? "让出笼门" : $"对准笼门，长按 {_use} 救队友");
        else
            HudArt.Set(_instruction, _hints[(int)Course.RescueRelay - 1]);
        return Exercises.RelayText;
    }

    private static string BowlerAction(ChefController chef, RatController target)
    {
        if (Bowling.Aiming)
            return $"松开 {_sprint} 投出";
        if (chef.HeldRat || chef.HeldObject)
            return Bowling.Ready(chef) ? $"按住 {_sprint} 瞄准，松开投出" : "换成鼠、枪、食物或有药的瓶子";
        if (target.IsPoisoned)
            return "命中，陪练已中毒";
        if (Exercises.Ball is PracticeBall.Gun or PracticeBall.Cheese)
            return target.IsStunnedOrDead() ? "命中，捡回原物就能再投" : "去落点捡回原物，再投一次";
        return target.IsStunnedOrDead() ? "命中，陪练已眩晕" : "看看落点，调整准星再试";
    }

    private static string HunterHint()
    {
        if (Session.Style == ChefStyle.Hunter)
        {
            var chef = Exercises.Chef;
            var frame = Jobs.State(chef);
            bool hunting = frame.HuntUntil > chef.NetworkManager.ServerTime.Time;
            if (!chef.IsControlled)
                return Lesson((hunting ? "你在被追踪，试着转弯甩开厨师" : "追猎已结束",
                    $"笼内 {Exercises.CageCount} 只    G 改数量    R 切回厨师重练"));
            string goal = chef.IsHoldingItem ? $"按 {_use} 放手，腾出双手" :
                hunting ? "看向地面，顺着脚印跑就能加速" :
                frame.Wait > 0 ? $"再等 {Mathf.CeilToInt(frame.Wait)} 秒就能追踪" : $"空手按 {_sprint} 查看脚印";
            return Lesson((goal, $"笼内 {Exercises.CageCount} 只    G 改数量    T 重新瞄准"));
        }
        if (Session.Style == ChefStyle.Bowler)
        {
            HudArt.Set(_instruction, BowlerAction(Exercises.Chef, Exercises.Mice[1]));
            return Exercises.Ball switch
            {
                PracticeBall.Live => "G 换鼠尸    T 重摆并瞄准",
                PracticeBall.Corpse => "G 换药瓶    T 重摆并瞄准",
                PracticeBall.Poison => "G 换枪    T 重摆并瞄准",
                PracticeBall.Gun => "G 换奶酪    T 重摆并瞄准",
                _ => "G 换活鼠    T 重摆并瞄准"
            };
        }
        if (!Exercises.Mole)
        {
            bool ready = Exercises.Chef.HeldRat && !Exercises.Chef.HeldRat.IsStunnedOrDead();
            HudArt.Set(_instruction, ready ? $"按 {_sprint} 策反手里的鼠" : "G 抱起活鼠");
            return ready ? "策反后，你将扮演内鬼" : "需要一只清醒的活鼠";
        }
        if (Exercises.MoleDown)
        {
            var held = Exercises.Chef.HeldRat;
            bool ready = held && !held.IsStunnedOrDead() && held != Exercises.Mole && Shepherd.CanRecruit;
            HudArt.Set(_instruction, ready ? $"按 {_sprint} 策反手里的鼠" : "内鬼已死，空手按 Y 抱起活鼠");
            return "新内鬼沿用报点冷却    R 重练";
        }
        bool mole = Exercises.Mole.IsControlled;
        bool cooling = mole && LocalView.TryGetState(Exercises.Mole, out var state) && state.Wait > 0;
        HudArt.Set(_instruction, !mole ? "跟着标记找鼠" :
            cooling ? "报点冷却中" : $"看着其他鼠，按 {_taunt} 向厨师报点");
        return mole ? (Exercises.Mole.HeldObject ? $"按住 {_eat} 吃完，每 {Shepherd.MealReduction}% 食量减 1 秒报点冷却" : "Y 拿奶酪    G 切回厨师    T 重摆目标") : "G 切回内鬼    Y 模拟内鬼死亡    T 重摆目标";
    }

    private static string PuppetHint(Course course)
    {
        var held = Exercises.Chef.HeldRat;
        string target = course == Course.PuppetCorpse ? "鼠尸" : "队友";
        if (held)
        {
            string result = held == Exercises.Mice[0] ? "你被抓了" : $"厨师抓走了{target}，快跑！";
            HudArt.Set(_instruction, result);
            return "G  让厨师放手";
        }
        if (Puppet.Active)
        {
            HudArt.Set(_instruction, "按 G 让厨师来抓");
            return $"按 {_taunt} 解除伪装";
        }
        if (LocalView.TryGetState(Exercises.Mice[0], out var frame) && frame.Wait > 0)
        {
            HudArt.Set(_instruction, "伪装已解除");
            return "按 G 让厨师再抓一次";
        }
        HudArt.Set(_instruction, $"靠近{target}，按 {_taunt} 伪装");
        return course == Course.PuppetCorpse ? "厨师会抓到鼠尸" : "厨师会抓走队友";
    }

    private static string CloakHint()
    {
        return Jobs.State(Exercises.Chef).Cloak switch
        {
            CloakPhase.Entering => "厨师正在隐身",
            CloakPhase.Hidden => $"按 {_taunt} 试侦察    G 让厨师显形",
            CloakPhase.Leaving => "完全显形后才能抓鼠",
            _ => "G 让厨师隐身    6 接手厨师"
        };
    }

    private static string SpiritLesson()
    {
        HudArt.Set(_instruction, Projection.Active ? $"飞近物品，按 {_use} 拿放" : _hints[(int)Course.Spirit - 1]);
        return SpiritHint();
    }

    private static string SpiritHint() => Projection.Active
        ? Projection.VesselFor(Projection.Spirit) ? $"按 {_taunt} 永久借尸，原身体会死亡" :
            $"按 {_taunt} 归位    Y 借尸    T 移走本体    G 抱放"
        : Exercises.Mice[0].IsInCage() ? "笼内也能离体，归位仍在笼内" : "离体后按 Y 靠近队友遗体";

    private static string WildcardHint()
    {
        var state = Jobs.State(Exercises.Mice[0]);
        string role = state.Job switch
        {
            Job.Trickster => "欺诈师",
            Job.Fighter => "格斗家",
            Job.Glider => "飞鼠",
            Job.Scout => "侦察员",
            Job.Shaman => "萨满",
            Job.Magician => "魔术师",
            Job.Medium => "通灵师",
            Job.Puppeteer => "傀儡师",
            Job.Strongman => "大力士",
            _ => "空档"
        };
        HudArt.Set(_instruction, Projection.Active ? "通灵师    离体结束后轮换" : $"本轮能力    {role}");
        if (state.Job == Job.None)
            return Exercises.Chef.HeldRat ? "G 让厨师放手" : "等下一轮自动抽取";
        if (Projection.Active)
            return SpiritHint();
        if (RatStatus.CageBlocks(Exercises.Mice[0], state.Job))
            return "笼内只能用通灵师或魔术师的技能    T 到笼外";
        if (Exercises.Chef.HeldRat)
            return $"按 {_taunt} 使用当前能力    G 让厨师放手";
        return state.Job switch
        {
            Job.Glider => $"T 到墙脚    G 到空中，按住 {_jump} 滑翔",
            Job.Scout => $"G 到书柜前    按 {_taunt} 侦察或收回",
            Job.Fighter => $"G 模拟被抓    按 {_taunt} 爆发或挣脱",
            Job.Shaman => $"G 让厨师抱住陪练    按 {_taunt} 落雷",
            Job.Magician => $"G 让厨师抱住陪练    按 {_taunt} 换位",
            Job.Medium => $"按 {_taunt} 离体    Y 准备借尸    G 回起点",
            Job.Puppeteer when !Puppet.Active && state.Wait > 0 => "G 叫来队友",
            Job.Puppeteer => Puppet.Active ? "G 让厨师来抓，换招时解除伪装" : "G 叫来队友，靠近后伪装",
            Job.Strongman when Exercises.Mice[0].HeldObject => EatAction(Exercises.Mice[0]),
            Job.Strongman => state.Energy < Tuning.Current.StrongCost ? "G 拿奶酪块，吃完积力" : $"G 叫来厨师    按 {_taunt} 冲锋",
            Job.Trickster => $"G 回起点    按 {_taunt} 放出镜像",
            _ => "等待下一次轮换"
        };
    }
}
