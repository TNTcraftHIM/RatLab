# Rat Lab · 单人练习房

[English quick start](#english-quick-start) · [语言和按键](#语言和按键) · [本机重建](#本机重建) · [练习自检](#练习自检)

双击独立副本里的 **进入练习房**。首页「新玩法」有八个直达入口。前五张是[整厅异象](#整厅异象)里的血月烛海、盗梦镜厅、沉船餐厅、打烊搬家和没画完的餐厅。接下来是[醉鼠归巢](#醉鼠归巢)、[密室偷吃](#密室偷吃)和[枪手 · 单人试射](#厨师技能)。点击即可开练，按 **H** 会定位到原分类中的同一课。

想找其他练习，左边选分类，右边点项目。标有「2 项练习」等字样的行会展开，再点一个选项就开始。首次点 **继续练习** 会进入「厨师技能 → 枪手 · 单人试射」。

**H** 随时打开或收起菜单。打开时会定位到正在玩的项目，有子菜单就直接展开。在子菜单按 **Esc** 回到原来那一行，再按一次回到游戏。**R** 总是重练当前项目，浏览别的分类时，底部「当前练习」的按钮也只对正在玩的项目生效。

本页记录独立练习房。标有 v57 的段落仅作旧版对照。练习房默认在副屏静音运行。按 **Alt + F4** 退出，不保存进度和设置。联机包不含练习房。

**改玩联机时**，新配置默认开启「职业对抗」和「任务异化」，升级保留原预设。只要启用其中一项，开局就会自动核对全员的 API 和 Advanced。未通过时，本局沿用原版角色和任务，只有房主会看到原因。职业、任务异化或地图玩法生效后，想加入须等房主[回到大厅](../../docs/first-night.md#从安装到开局)。

## 开发版试练

下列入口仅供独立练习副本使用，不进入常规课程列表或联机抽签。按 **R** 重试，按 **H** 可以换回普通课程。换课后要再试新职业，请从对应入口重新进入。

| 练习 | 怎么玩 | 留意什么 |
| --- | --- | --- |
| 守夜人 | 厨师按 **Shift** 断电，按 **F** 开关手电，按 **G** 切换厨鼠。鼠对准墙脚开关按 **E** | 隔壁开灯只照亮隔壁。等厨师进房间再按，会晃晕他并恢复供电。手电只照亮鼠，不定身。 |
| 铁头鼠 | 按住 **E** 开锁，到四成后可以按 **F** 撞门，也可以继续开锁。按 **T** 换到获救的队友 | 撞开后你会晕倒、受伤，厨师会收到警报。队友可以跑，也可以对准你按住 **E** 叫醒你。醒了还有伤，松开再按住 **E** 治伤。 |

**全黑餐厅**　灯全灭了，只看得见自己扫出来的光点。空手按住**左键**细扫，点**右键**整屏扫一遍，**滚轮**调粗细。走路时，身前一米半内的墙和桌腿会自己显出来，那是老鼠的胡须。扫过的墙和家具一直留着，金色的能用，红色的是厨师，几秒后淡掉。队友扫到的你也看得见，远处亮起的金箱子就是笼子。厨师换成原版单人合作里的机器厨师，会自己找你，那排红光是他的视线。去厨房按住 **E** 打开笼子就算赢。按 **K** 换成一二三木头人：黑 3 秒，亮 2 秒，亮着的时候厨师动不了。按 **L** 开灯对照，按 **G** 换成厨师，按 **R** 重来。只有这个入口会出声，光点只在本机画，联机还没做。

**跃层餐厅**　按 **V** 换厨鼠。厨师走中空西侧或东南窗边的楼梯。老鼠可以爬东北角花架，从吧台上方的鼠道走房梁，或从北侧栏杆跳上吊灯，再落到桌上。直接跳到地面会摔晕。本轮只试路线，楼上任务和两层 Tab 图未接入。

[本机重建](#本机重建)时任选一项。已有练习副本可以只替换快捷方式中的 `-ratlab-hub`，保留 `-ratlab-practice`。手柄和改键以画面提示为准。

| 试练 | 重建选项 | 直接启动 | 自动核对 |
| --- | --- | --- | --- |
| 守夜人 | `-NightShift` | `-ratlab-night-shift` | `-ratlab-verify -ratlab-night-shift-check` |
| 铁头鼠 | `-Ram` | `-ratlab-ram` | `-ratlab-verify -ratlab-ram-check` |
| 全黑餐厅 | `-Lidar` | `-ratlab-lidar` | 还没有 |
| 跃层餐厅 | `-Reorder 24` | `-ratlab-reorder 24` | `-ratlab-verify -ratlab-reorder 24` |

## 选课

菜单有 **8 类、54 行，共 85 项练习**。分类旁的数字是行数。40 行点一下就能开始，14 行展开后再选。例如，想练魔术师换位就去「老鼠职业」，想用换位在十秒内救出队友就去「抓捕与救援」。

| 分类 | 行数 | 练习数 | 从哪里开始 |
| --- | ---: | ---: | --- |
| [厨师技能](#厨师技能) | 7 | 7 | 第一页有枪手单人试射、循声者、守望者、隐行者、牧羊人和追猎者。第二页选[赌徒](#赌徒)练揭碗抓鼠 |
| [老鼠职业](#老鼠职业) | 11 | 16 | 每种职业一行。第二页第五行是[塔罗师](#塔罗师)。欺诈师选分身玩法，傀儡师选队友、鼠尸或[物品伪装](#物品伪装)，飞鼠选爬墙或[俯冲拉升](#俯冲拉升) |
| [抓捕与救援](#抓捕与救援) | 6 | 8 | 抓鼠送笼、押送与挣扎、地面布夹和[笼门装夹](#笼门装夹)、数独越狱、限时救援或关鼠 |
| [躲避与放逐](#躲避与放逐) | 3 | 5 | 站稳躲监听、看隐行者显形，或在放逐挑战里选随机、跳绳、记单与跟按 |
| [餐厅任务](#餐厅任务) | 8 | 8 | 第一页有[醉鼠归巢](#醉鼠归巢)、[密室偷吃](#密室偷吃)、任务点巡览、电脑加法、两台微波炉、两间厕所。第二页有[报尾号](#报尾号)和[叼戒指回窝](#叼戒指回窝) |
| [整张餐厅](#整张餐厅) | 10 | 17 | [双廊餐厅](#双廊餐厅)、[三门配货间](#三门配货间)、办公室与储藏室对调、前厅摆位、前后组合、[两间房，四张桌](#两间房四张桌)，第二页有[环廊餐厅](#环廊餐厅)、[开放厨房](#开放厨房)、[失重厅](#失重厅)和[整厅异象](#整厅异象) |
| [房间改造](#房间改造) | 6 | 17 | 五种扩建、六种原房重组、南北双厨、[餐厅通道](#餐厅通道)、摆柜绕路、管道换位 |
| [拼房与自制](#拼房与自制) | 3 | 7 | 随机拼房、五张样例图，或读入自己的地图 |

## 语言和按键

**在原版游戏设置里选语言。** 练习菜单、目标和课内提示随游戏切换简体中文或英文。选繁体中文时，练习文字使用简体中文。其他未覆盖语言和语言尚未初始化时，练习文字回退到英文。原版地点名等仍由游戏翻译，已经出现的短通知可能保留原语言到结束。练习副本不保存设置，快捷方式名称始终为中文。

- **键盘**　左右键换分类，上下键选行，回车展开或开始。「厨师技能」「老鼠职业」「餐厅任务」「整张餐厅」各有两页，用 **PgUp / PgDn** 或菜单上方的箭头翻页。在子菜单点「返回」或按 **Esc** 退一层，按 **H** 直接继续练习。
- **手柄**　先按键盘 **H** 打开菜单。方向键或左摇杆移动，LB / RB 翻页，面键下方确认，面键右侧或 Start 退一层。
- **游戏中**　默认 **F** 嘲讽、发动鼠职技能或挣扎，**E** 交互，**左 Shift** 冲刺或发动厨师技能。老鼠和幽灵按住 **Tab** 看任务书。手柄的按键不一样，以屏幕上的提示为准。**G、T、Y、V** 的作用随练习变化。

菜单打开时会暂停场地动作和练习计时。部分技能按实时时间冷却，打开菜单时仍可能恢复。

## 厨师技能

**枪手 · 单人试射**　进场自动拿枪。用鼠标左键射击，10 秒内最多开 4 枪。陪练鼠可能从中央备餐长桌下钻过、从桌前横穿，或在同侧折返。留意两侧的木桶和叠箱。

**试射回场**　命中后双方各自回到餐厅原位，原枪补入 **2 发实弹**。回场后先消耗奖励弹。只开一枪再重练，就只收回剩下的一发。离开练习时也只收回未用的奖励弹。打空或超时会掉枪并眩晕 **1.5 秒**，试射弹清掉，原枪保留进场前的实弹。眩晕结束后可以直接捡枪，也能空手按冲刺键（默认 **左 Shift** 或手柄 **RT**）召回原枪。成功召回后冷却 90 秒。按 **R** 重练会重置冷却。单人召回只在试射失败回场后开放。[联机时](../../docs/design.md#枪手)，主动召回能拿回幽灵手里的枪，活鼠叼着的枪召不回。

除枪手试射外，按 **V** 可按下表顺序轮换六种流派。换流派会重置练习。

| 流派 | 试一次 |
| --- | --- |
| 循声者 | 空手按左 Shift 敲锅。预警 0.5 秒后监听 2.5 秒。听见陪练就能空手再敲，提前敲会停止监听。也可按 G 让陪练停步，等监听结束后再敲，限时 6 秒。第二声预警 0.4 秒后定身 1.2 秒 |
| 守望者 | 空手按左 Shift 派机器厨师，每次最多扣住一只鼠。空手再按左 Shift 折返，落地时它仍扣着鼠就自动接手。也可直接走近，对准鼠按 E 接手。按 Y 切到鼠视角练躲避 |
| 隐行者 | 空手按左 Shift 隐身，再按一次或用 E 显形。隐身和显形各用 1.5 秒。完全显形后有 1 秒短冲，再按 E 抓鼠 |
| 牧羊人 | 按左 Shift 策反，按 E 松手后切到内鬼。面向陪练按 F 报点，自动切回厨师，3 秒内按左 Shift 传送。按 R 重练一次，朝没鼠的地方报点。G 切换视角，T 重摆目标 |
| 追猎者 | 空手按左 Shift 追猎 20 秒。靠近脚印，看到提示按 E 分析，看即时标记及第 3、6 秒的新位置。按 G 改笼内鼠数，T 重摆陪练 |
| [赌徒](#赌徒) | 空手按住左 Shift 看圈、松开放圈，圈灭时抽中陪练再进小厨房。按 T 换边，厨师先按 E 揭碗，再对准鼠按 E 抓住它 |

**报点后传送**　看不到自由鼠时，报出内鬼当时的位置。两次练习中，内鬼的眼睛都会变红，厨师看到的提示相同。报点时扣内鬼 50 点饱食度，传送不再扣。按 **G** 切回内鬼，空手按 **Y** 拿奶酪，按住右键吃完。观察饱食度回升，报点仍按原来的倒计时恢复。

**带着东西传送**　厨师可以空手、持枪或拿普通物品传送，抱鼠或读条时不能传送。只有空手朝有效标记前进才有追赶加速。完整规则见[牧羊人和内鬼](../../docs/design.md#牧羊人和内鬼)。

**换内鬼**　厨师空手按 **Y** 可抱起另一只陪练。现任内鬼还在时，按 **左 Shift** 不能换人。只有内鬼死亡或联机时掉线才能再策反，新内鬼继承剩余报点冷却。练习房的[自动检查](HunterChecks.cs)会模拟内鬼死亡，再核对换人前后的倒计时。

**对比追猎效果**　空手按 **G** 在笼内放 1 只鼠，观察脚印保留时间从 4 秒变为 7 秒，循迹加速从 25% 升到 40%。下次发动前放到 2 只，比较冷却。追猎时放到 3 只，看静音提示。练习副本默认静音，需在有声对局里另听脚步和心跳。

**搬空笼**　用循声者、守望者或隐行者练习。空手按 **T** 到关好的空笼前，对准笼门或笼身。看右下角的「搬空笼」，按住提示的使用键 0.8 秒，默认 **E**。准星移开会中断，重新瞄准后要松开再按。左下角「搬笼」状态条直接显示就绪、需要空手或剩余冷却（默认 60 秒）；瞄准笼子时仅在笼内有鼠、门未关好、有人正在开笼或距离过远时补充提示。按 **T** 跟到新位置，在左下角「搬笼」条看剩余冷却。**G** 只切换陪练跑动。

### 赌徒

按 **H → 厨师技能 → PgDn → 赌徒**。也可以在追猎者练习里按 **V** 切到赌徒。**单人练习和联机都用三只实物碗。**

1. **放圈进厨房。** 厨师空手按住 **左 Shift** 预览，预览不扣冷却。松开把圈留在原地，**0.5 秒**后随机抽一只仍在圈内的合格鼠。进入准备阶段就计完整冷却，默认 **30 秒**。放空或落圈后被打断，从收圈起[默认等 5 秒](../../docs/design.md#赌徒)。进厨房后，鼠随机藏在三只倒扣的碗里。准备最多等 **5 秒**，双方就绪后默认有 **6 秒**揭碗。
2. **换边看碗。** 按 **T** 换成鼠。碗下保留第三人称环绕，视野和原版静止鼠的第一人称一样宽。只有鼠能看到藏身提示，按厨师起始方向依次为左侧 1 号、正中 2 号、右侧 3 号。切换时若还按着方向键或推着摇杆，碗会保持不动。先松开，再用 **WASD** 或摇杆推碗。转动视角不会推碗。按 **T** 切回厨师，碗留在挪过的位置，倒计时照走。
3. **先揭碗，再抓鼠。** 走近一只碗，对准它按 **E**。揭对后厨师会自动放下碗。松开 **E**，对准露出来的鼠，在 **2 秒**内再按一次 **E**。按住不放不会自动抓鼠。
4. 揭空、来不及揭碗，或揭对却没抓住，鼠都能逃走。抓到就抱着原鼠回场。按 **R** 立即重练，**G** 重摆陪练并保留冷却，手里有东西时先按一次 **G** 放手。**V** 切到循声者。

[联机时](../../docs/first-night.md#两个人试塔罗师和赌徒)，只有圈内能被抽中的鼠会看到感叹号、听到提示音。厨师和其他鼠仍能看见地圈。两人各自操作，按 **T** 换边只在单人练习生效。房主可把猜碗时限调到 **2～10 秒**。原版语音设置不变。

## 老鼠职业

第一页有欺诈师、格斗家、傀儡师、通灵师、萨满和魔术师。按 **PgDn** 翻到侦察员、飞鼠、百变鼠、幽影和塔罗师。

| 职业 | 怎么练 |
| --- | --- |
| 欺诈师 | 选[六鼠分身、镜像换身或镜像围圈](#比较三种分身)。空手站稳后按 F，G 换玩法。六鼠分身里按 Y 躲碗，再按 F 放假碗 |
| 格斗家 | 被抱时连按 F。技能就绪且厨师不免疫时，同一次被抱累计 8 次有效按键，拉扯 4 次后挣脱，厨师眩晕 1 秒。按 G 让厨师放手，自由时按 F 主动爆发 |
| [傀儡师](#傀儡师) | 选队友、鼠尸或物品伪装。空手对准物品，或贴近并对准鼠身，按 F 伪装，按 G 让厨师来抓。想练揭碗脱身，在物品伪装里按两次 Y 换到碗 |
| [通灵师](#死后借尸) | 空手按 F 离体，回到紫色原身旁按 F 归位。离体后按 Y 准备鼠尸。想练死后借尸，活着时先按 G |
| 萨满 | 按 F 落雷让厨师松手并眩晕 1 秒。按 G 换成拿奶酪，再试一次 |
| 魔术师 | 按 F 和队友换位。G 轮换笼里与手中、手中与笼里、普通换位。双方的物品留在各自原地，笼门仍要手动打开 |
| 侦察员 | 厨师看见你时屏幕边缘会亮。按 G 躲到书柜后，观察亮边熄灭。按 F 隔墙找厨师和最近的任务，再按一次收回 |
| 飞鼠 | 选「爬墙与滑翔」到墙边练蹬墙，选「俯冲拉升」到[试飞场](#俯冲拉升)穿门 |
| 百变鼠 | 每 30 秒换一次能力。按 F 或跳跃试用，按提示用 G 布置陪练。抽到空档时没有技能 |
| 幽影 | 走几步看可见度变化，按 **C** 静步再走一次。对准笼门按住交互键，读条越久越显眼 |
| [塔罗师](#塔罗师) | 按 T 选牌，G 移远或叫回陪练。空手贴近并对准队友，按 F 替它抽牌。移开准星给自己抽 |

笼内能用通灵师离体、魔术师换位和塔罗师抽牌，百变鼠看当前抽到的能力。入笼会停止侦察和滑翔。原有冷却和储备会保留。被厨师抱住时连按两次 F 挣扎。魔术师换位可用时，按 F 优先换位。

### 死后借尸

按 **H → 老鼠职业 → 通灵师 · 离体与借尸**，分两次试。

1. **先练死亡。** 鼠清醒、空手、没有读条时按 **G**。等死亡动画结束，能控制幽灵后按 **Y** 飞到另一只鼠的遗体旁。找青绿色轮廓，距离不超过 **0.75 米**且无遮挡时按 **F** 还魂。自己的尸体不能借。再按 **G** 死一次，这次不能再借尸还魂。
2. **按 R 重练，改为生前离体。** 空手按 **F**，飞回紫色原身旁按 **F** 归位。也可以在离体期间按 **Y** 准备鼠尸，靠近后按 **F** 换身。两者都够近时优先归位。离体中的 **G** 控制抱起或放下原身。

本局首次死亡后只有一次还魂机会。先用法阵复活或在联机时被天使复活也会用掉它。生前离体、归位或主动借尸都保留这次机会。联机时，法阵复活、天使复活或借尸还魂都会清掉本人的送笼次数。普通练习课不启用笼内饥饿加速。送笼倍率的对照见[还魂专项](AfterlifeChecks.cs)。联机[法阵次数](../../docs/design.md#法阵次数)沿用原版，全队共用 **3 次**。天使复活和通灵师还魂不消耗法阵次数。

### 塔罗师

按 **H → 老鼠职业 → PgDn → 塔罗师**，选第二页第五行。默认随机。

1. **按 T 选牌。** 也可以按 **H** 点「选牌」。同一页有 15 张牌和随机选项，共 4 行，每行 4 项。点击一项，或用方向键选中再按回车，立即重开这堂课。只想看看，按 **Esc** 返回。
2. **按 F 抽牌。** 先选「太阳」，贴近陪练并对准鼠身。默认体型下，两只鼠的中心距离不能超过 **0.25 米**。看到「替队友抽牌」再按 **F**，确认队友的饱食度回满。按 **R** 重练同一张，移开准星给自己抽。
3. **试试代抽距离。** 等冷却结束，或在 **H** 菜单选「结束冷却」。对准陪练，慢慢后退，直到「替队友抽牌」变成「为自己抽牌」。在笼外也可以按 **G** 移远或叫回陪练。按 **T** 可以改选另一张。离开这堂课再回来，恢复随机。

| 想试的牌 | 怎么布置场景 |
| --- | --- |
| 倒吊人 | 初始在笼外，抽牌后受牌鼠进笼。按 **R** 重练，再按 **Y** 把自己和陪练放进笼，试试让受牌鼠出来 |
| 教皇 | 开局你和面前的陪练都在笼内，按 **F** 开门后自己跑出去。重练后按 **Y**，你和陪练移到笼外，另一只陪练留在里面。按 **F** 也能从外面开门。笼门已开或笼内没有活鼠时，指定的教皇无法使用 |
| 死神 | 移开准星，按 **F** 给自己抽。首次死亡后，看到「翻牌自救」就按 **F**。翻出愚者，等抽牌冷却结束再按 **F**，也可以去法阵复活 |
| 世界 | 先按 **Tab** 看已揭晓的任务，再按 **F**。按 **R** 重练或换课后，检查任务、星数和计分复原 |
| 天使 | 单人练习没有队友的死亡幽灵，按 **T** 换牌。联机时随机复活一名已死亡、仍在线控制幽灵的队友，无需点亮法阵 |

**指定牌无法生效时，保留选择，不进入冷却。** 随机抽到无法生效的牌时，会从能生效的非愚者牌中重抽，只显示最终结果。只有愚者会先从另外 14 张牌中等概率亮一张假牌，再翻回愚者。假牌的效果不会生效。

**第一次死亡后，能控制幽灵就能按 F 翻牌自救。** 即使生前的抽牌还在冷却，也能马上翻。先亮天使，抽中就原地复活。翻成愚者，等正常抽牌冷却结束就能再试。单人练习每次抽中天使的概率都是 **2%**，不受选牌影响。联机按房主开局设定的[天使概率](../../docs/design.md#抽牌概率)。一旦复活就不能再翻牌自救，第二次死亡也不例外。百变鼠按首次死亡时的能力判断，塔罗师能抽牌，通灵师能借尸。

单人练习按默认概率初抽，不读取联机房主的[抽牌概率](../../docs/design.md#抽牌概率)。世界、教皇、死神、天使各 2%，高塔、恶魔各 3%，愚者 4%，太阳、月亮各 6%，倒吊人 8%，命运之轮逆位 10%，正位、恋人、星星各 12%，魔术师 16%。完整效果见[15 张牌表](../../docs/design.md#塔罗师)。

**关进笼后也能抽牌。** 清醒、空手且没在读条时才能抽。被抱时按 **F** 仍是挣扎。联机时鼠队、内鬼和普通幽灵都能看到翻牌。活着的内鬼也能受牌。厨师收不到牌面。若抽到「高塔」，厨师仍会收到地点警报。所有看牌者都能看到抽牌者和受牌者的名字，效果说明还会写出换位双方、传送对象或实际复活者。「恋人 · 平分饱食度」让两只鼠看到自己分出或收到的点数，例如「你分给小米 10 点」或「小米分给你 10 点」。点数取整为 0 时显示「你和小米现在一样饱」。其他人能看见哪两只鼠现在一样饱。单人练习只显示当前视角，联机分工需由不同玩家另验。

### 比较三种分身

| 玩法 | 观察什么 |
| --- | --- |
| 六鼠分身 | 保持第一人称，最多放出 5 只假鼠。在空地上，算上你共 6 只，均匀围成一圈。相邻两只转向相反。你往左转，挨着你的两只都往右转，算上你正好 3 只向左、3 只向右。跑跳时都保持头朝上、脚朝下。哪只撞墙或没路，哪只就消失。默认持续 3 秒。空手冲刺时加速度提高 35%，默认也持续 3 秒，体力照常消耗。耗尽后松开冲刺键，等体力恢复再按 |
| 镜像换身 | 放出假鼠后进入第三人称。左右移动拉开距离，在 4 秒内再按一次 **F** 互换位置。只能成功一次，两边要能站稳，中间不能有墙或缺口。交换后沿用原倒计时 |
| 镜像围圈 | 你和最多六只假鼠围成一圈。向左或向右挪一小步，就能穿过身旁的假鼠。它们像镜中的你，一起走、停、冲刺和跳跃，转身方向相反。哪只碰墙或遇到断面，哪只就消失。最长持续 4 秒 |

**碗下放分身。** 选「六鼠分身」，空手按 **Y** 躲进碗。等「放出假碗」出现后按 **F**，左右变向。罩着你的是真碗，旁边最多有 5 只同款假碗，转向跟假鼠一样，默认持续 3 秒。假碗不能拿起、钻入或挡路。按 **E** 离开真碗，剩下的假碗一起消失。联机用 **E** 进空碗，**Y** 是练习快捷键。

「六鼠分身」练的是[开发版（未发布）的联机技能](../../docs/design.md#欺诈师)。镜像换身和镜像围圈仅限单人练习，使用第三人称，没有正式技能的冲刺加速和冷却。假鼠消失后恢复第一人称，可以马上再试。暂停或换课会收回练习分身。

### 傀儡师

按 **H → 老鼠职业 → 傀儡师**，选「傀儡师 · 队友」「傀儡师 · 鼠尸」或「[傀儡师 · 物品伪装](#物品伪装)」。空手、没有读条且饱食度高于 5% 时，按 **F** 伪装。成功扣 5 个百分点，立即开始 **20 秒冷却**。伪装期间每秒再扣 1 个百分点。再按 **F** 可主动解除。按 **R** 重练当前项目并重置冷却。

**队友和鼠尸**　贴近陪练或鼠尸，对准鼠身。移开准星或退远，确认「伪装」提示消失。再贴近瞄准，看到「伪装」后按 **F**。队友叼着的东西留在原地。按 **T** 切换第一和第三人称，披物或藏碗时不能切。按 **G** 让厨师抓走替身，再按 **G** 让他放手。想练搬运，在队友练习里按 **R** 重开，先按 **Y** 让队友昏迷 8 秒，再按 **F** 带走或放下。原有倒计时继续，带走不会治伤。

**披着鼠替身仍可互动。** 按 **E** 叼起奶酪，按住右键吃一口，再按 **E** 放下，替身还在。也能带它钻管，或空手对准空碗按 **E** 躲进去。

**带着鼠替身躲碗。** 在碗下按 **F** 会脱下替身、退出碗，没有加速。想让厨师来抓，分三次按 **G**。第一次揭碗，加速 2 秒，替身还在。第二次放下碗。第三次抓走替身，加速重新计 2 秒。若在揭碗后按 **F** 脱下替身，已获得的加速会持续到原定时间。

### 物品伪装

选 **傀儡师 · 物品伪装**，从食物开始。按 **Y** 换物重练，依次是道具、碗，再回到食物。按 **R** 保留当前一类重练。**G** 让厨师来抓，厨师手里已有东西或鼠时，按 **G** 让他放下。

| 练什么 | 怎么试 |
| --- | --- |
| 食物或道具 | 空手对准眼前的物品，看到「披上物品」再按 **F**。镜头转到第三人称，原物跟着你移动。按 **G** 让厨师拿走这件原物。自己按 **F** 脱下则把它放在脚边 |
| 碗 | 空手对准空碗按 **E** 躲进去，不扣伪装费用，也不开始冷却。按 **G** 让厨师揭碗，或按 **E** 自己出来 |

**披着物品可以移动，不能互动。** 按 **E** 不能放下它，右键不能吃，也不能投掷、开锁或钻碗。先按 **F** 解除，再按 **E** 就能照常拾取。

准星下的合格物品优先于附近的鼠。刚转开视线时若原目标失效，这次按键不扣费，也不会误带走队友。[可披的物品](../../src/RatLab.Advanced/PropPickup.cs)须无人持有，鼠能叼、厨师能拿，并在原版拾取范围内。戒指、预订牌和厕纸团不能披。想躲碗，空手按 **E**。[练习选物](PropDrill.cs)时，食物选能分口吃的，道具选鼠药瓶或子弹。

**看到「成功脱身，快跑！」就起跑。** 厨师抓走鼠替身、拿走你披的物品，或揭开你藏身的碗时，水平推力提高 **35%**，持续 **2 秒**。主动解除、饱食耗尽、自己被抓、自己出碗、幽灵拿碗或厨师拿空碗都不会触发。

**v57 联机也能披物和揭碗加速。** 披物时，厨师按拾取提示拿走这件原物。用[队友或鼠尸伪装](../../docs/design.md#傀儡师的伪装)时，厨师揭碗后仍要放下碗才能抓替身。跨机交接与实际追逃仍待试玩。

<details>
<summary>技能储备和普通滑翔</summary>

侦察员有 **4 秒**储备，每次至少消耗 **1.5 秒**。收回后等 **6 秒**开始回充，此后每 6 秒补回 1 秒。试着快速开关两次。第一次剩 2.5 秒，可以立刻再开。第二次剩 1 秒，等 6 秒开始补充，再过 3 秒就攒够了 1.5 秒。被关进笼子时侦察会中断，即使储备够也要出笼后才能再用。

空手朝竖直墙面走，飞鼠每秒爬升 1.2 个游戏单位。松开方向停爬，按跳跃蹬开，消耗 25% 体力。滑翔中松开跳跃收翼，体力耗尽后要等落地才能再次展翼。落差大时仍可能摔晕。

通灵师有 **16 秒**储备，每次离体至少消耗 **3 秒**。归位或生前借尸后**立即开始回充**，每 3 秒补回 1 秒。储备够 4 秒，松开再按 **F** 就能再次离体。比如还剩 3 秒时，只要再等 3 秒就能用。身体装死时仍会被抓。距身体不超过 0.75 米、身体未被抱且无墙阻隔才能归位，手里物品会放下。储备耗尽时还没回来，身体会死亡，你会留在当前幽灵里。

被关进笼子后也能按 F 离体。留在笼里的身体仍计入被关人数，回到本体时仍在笼内，也可以在外面借尸。正式对局中，全员被抓时会照常结算。

</details>

### 俯冲拉升

按 **H → 老鼠职业 → 飞鼠**。飞鼠在第二页。两项练习和联机用同一套[滑翔公式](../../src/RatLab.Advanced/Rules/GliderAero.cs)。空手起跳，下落时按住跳跃展翼。按住 **W** 跟着视线飞，**A / D** 向镜头左侧或右侧转，松开方向键沿惯性滑行。松开跳跃收翼。

| 选哪项 | G | T |
| --- | --- | --- |
| 飞鼠 · 爬墙与滑翔 | 空中起步 | 到墙脚，按住 W 爬墙，按跳跃蹬开 |
| 飞鼠 · 俯冲拉升（试验） | 从试飞场空中起步 | 到厨房高柜，朝水槽起跳 |

**用速度换高度。** 两项练习按 **G** 都能恢复体力、从空中起步。到试飞场试两次，落地后比较「最大拉升」。

1. 第一次展翼就抬头。水平速度还低，飞鼠升不了多高，就会慢慢往下飘。
2. 再按 **G**，这次先低头俯冲，钻过黄线。水平速度起来后，抬头或松开 **W** 再按 **S** 后拉，试着越过青线。同时按 **W** 和 **S** 会抵消。拉升时速度会下降，趁还在上升时看平，能多留一点速度。

在试飞场看水平速度、升降和穿门数，到了厨房则看拉升高度。按 **R** 回试飞场高台。

## 抓捕与救援

- **抓鼠送笼**　瞄准鼠按 **E**，按 **T** 到笼前，再瞄准笼子按 **E**。
- **押送与挣扎**　选「厨师押送」练修正方向，或选「被抱挣扎」练拉扯。按 **V** 换边。
- **鼠夹与救援**　选「布夹与治伤」练地面布夹和复位，或选[笼门装夹](#笼门装夹)练救援顺序。
- **数独越狱**　对准中央空格按 **E** 填 1，或按 **G** 补齐。按 **R** 换一盘。
- **魔术师救援**　等陪练跑到门口，按 **F** 换位出笼，回头按住 **E** 开门。10 秒内两只鼠都要在笼外。**G** 换另一侧重开。
- **打烊前 60 秒**　把三只鼠关进笼子。这里不能用 **T** 或 **G**。

**快速下药练习**　隔离副本用 `-ratlab-practice -ratlab-poison` 直达。要从菜单进，可再加 `-ratlab-hub`，从「抓捕与救援」选「抓鼠送笼」。瞄准左侧药瓶按 **E**，对准右侧三角奶酪按住**鼠标左键 0.8 秒**。提前松开或移开准星会取消，读满才扣药。同一块奶酪不能重复投药。空瓶不再提示下药，按 **E** 放下空瓶再抓鼠。**R** 换一对新物件。练习瓶只给这块奶酪用，切课会收走这对物件和它们留下的药迹。

联机时「快速下药」默认开启。开局通过 API 和 Advanced 的同版检查，就用本课的 0.8 秒和空瓶、重复投药保护。房主在 **F8 → 本局 → 受伤和下药** 关掉，才是原版的 **3 秒**。「毒饵警报」是另一个开关，两项默认都开。

### 开笼判定

按 **H → 老鼠职业 → PgDn → 侦察员 · 警觉**。按 **T** 到笼前，空手对准笼门按住 **E**。开锁进度到 **40%** 时出题。出题前最多 **350 毫秒**，只有开锁者本机会播放原版感叹号音，厨师听不到这声预告。保持长按，指针进入绿区时点一下 **C**，继续按住 **E** 到开门。绿区持续 **0.3 秒**，手柄的按键不一样，以屏幕上的提示为准。失手不打断开锁。按 **R** 重练。

### 笼门装夹

按 **H → 抓捕与救援 → 鼠夹与救援 → 笼门装夹**。厨师开局手持鼠夹，笼里关着三只鼠。瞄准笼门，等门锁上方出现半透明鼠夹和「在锁上装夹」，按放置键（默认**鼠标右键**）。按 **T** 换成笼外的救援鼠。

- **先拆夹。** 按右键解除鼠夹。门还关着，接着按住使用键（默认 **E**）直到开门，放出三只鼠。
- **直接开锁。** 按 **R** 重练，重新装夹，按 **T** 换成鼠。这次直接按住 **E**。进度未到 **25%** 就松手，夹子仍能触发。读到 **25%** 时你会被夹晕，进度归零。醒来后重新按住 **E**，同一只夹子不会再次触发。

开锁途中想拆夹，先松开开锁键。读条时按 **T** 也会中断开锁，切回厨师。手柄的按键不一样，以屏幕上的提示为准。笼门装夹只在这堂单人课开放，地面放夹和复位见「布夹与治伤」。

<details>
<summary>被抱挣扎、地面布夹与治伤</summary>

### 被抱挣扎

- 被抱后看屏幕上的「连按两次 F 挣扎」。手柄的按键不一样，以屏幕上的提示为准。按第一下时下方进度条亮一半，第二下填满，随机把厨师往一侧拉。两次拉扯至少间隔 0.2 秒。第二下太早就不计这一下，半条保留，稍后再按一次。
- **G** 在普通鼠和格斗家之间切换。普通鼠可以持续拉扯。格斗家技能就绪、厨师不免疫时，左下角显示本次被抱的有效按键。默认 **8 次按键、4 次拉扯**后挣脱，厨师眩晕 1 秒。中途被放下或重新被抓，会从头计数。
- 按 **Y** 让厨师放手或重新抱起。按 **V** 接手厨师，**G** 模拟一次拉扯，**T** 开关连续拉扯。对准笼门按 **E** 送鼠入笼。再按 **V** 切回鼠方。

### 布夹与治伤

1. 厨师对准地面，看原版鼠夹的半透明预览，确认夹口和朝向后按右键放下。能补饱食的食物不会触发强化鼠夹，也不挡复位。厕纸团等杂物仍可压响。按 **G** 让陪练踩上去。鼠夹留在触发处，厨师能看见地上的橙圈。叹号下写「鼠夹响了」，老鼠和杂物触发时一样。
2. 按 **T** 接手中夹鼠。先晕 **10 秒**，醒来后脚仍被夹住。按屏幕提示依次输入四个方向，每次抬手或让摇杆回中。输对就能脱夹，不操作也会在醒来 **30 秒**后松开。
3. **脱夹后仍有伤，走路不会恢复。** 清醒后空手站稳，右下角看包扎按键，左下角看进度。按住副交互键 **Q**（手柄 **Y / △**），从头包扎需 8 秒。松开或走动会暂停，站稳再按可继续。刚投出物品时要松开再按。
4. **试队友救援。** 重练放夹，按 **G** 触发，按两次 **T** 切到队友。空手对准伤鼠，按住 **E** 4 秒拆夹，途中自然醒也不用松手。普通眩晕按住 **E** 1 秒叫醒。两种救援都不会治伤，松开再按住 **E** 才开始治疗，全程 4 秒。
5. **接着包扎。** 进度跟着伤鼠走。自己按 **Q** 到一半，松开后换队友按 **E**，还需约 2 秒。队友先治一半，换伤鼠自己包扎，还需约 4 秒。
6. **拆地夹和治疗各判定一次。** 拆地夹、给自己包扎或治疗队友时，出题前最多 **350 毫秒**只有操作者会听到原版感叹号提示音。听到后先别点按，进度到 40% 时继续按住 **E** 或 **Q**，指针进绿区时点按提示键（默认 **C**）。失手让伤鼠痛叫，进度保留。成功不加速。同一处伤的包扎和队友治疗共用一次判定，中断或交接不重抽。叫醒队友和吃东西不用判定。
7. 再按 **T** 切回厨师。夹口清空后，空手或抱鼠时都能对准原夹按右键复位。抱着鼠试一次，确认鼠还在手上，按 **E** 仍能放下。复位只影响地上的鼠夹。
8. **药夹。** 按 **R** 重练，厨师先右键布夹。对准旁边的药瓶按 **E** 捡起，再对准鼠夹按住**鼠标左键 3 秒**，夹子变成粉色。按 **G** 让陪练踩夹。按 **T** 接手中毒的鼠，左下角有倒计时，这时不能自己包扎。再按 **T** 切到队友，先拆夹，再按住 **E** 解毒并治伤。放着不治，45 秒后这只鼠死亡。规则见[药夹](../../docs/design.md#药夹)。

**v57 联机也能挣脱地面鼠夹和接力包扎。** 带伤在笼外走动会痛叫，冲刺多耗 15% 体力，与追猎加耗相加。笼门装夹另有单人专课。

</details>

## 躲避与放逐

从鼠的视角选「静步躲开循声者」，在敲锅预警的 0.5 秒内停稳，接下来 2.5 秒别动。按 **R** 再试，这次一直跑，看到「被听见了！快躲进容器或管道」后再停步。循声者已经能再敲，单靠停步躲不开第二声。选「隐行者观摩」时，按 **G** 让厨师隐身或显形，按 **F** 试侦察。

打开 **放逐挑战**，可以直接指定练习，也可以随机抽取。

| 选项 | 怎么练 |
| --- | --- |
| 随机放逐 | 「熔岩跳绳」和「记单与跟按」各有一半机会。看当前练习的标题确认抽中了哪项。按 R 或点「重新抽取」再抽一次，可能连续抽到同一项 |
| 放逐 · 熔岩跳绳 | 看准来绳，自己判断要不要跳。按 **Y** 或在 **H** 菜单点「改练跳缝」，从两根同色绳之间穿过。再按 **Y** 切回跳绳 |
| 放逐 · 记单与跟按 | 先记住 3 个方向，等箭头消失再按移动键（默认 WASD）。第二组 5 个，第三组 7 个。点「改练跟按」，跟着亮键按。重练保留当前模式 |

随机放逐抽到跳绳时只练单绳。换跳绳难度或切换记单模式会保留抽中的项目。想反复练同一项，按 **H** 选「放逐 · 熔岩跳绳」或「放逐 · 记单与跟按」，这时 **R** 只重练这一项。

<details>
<summary>跳绳难度、跟按节奏和回场规则</summary>

**跳绳和跳缝**都要撑过 15 轮。跳缝时，跳得太高或太低都会碰绳。每碰一次退一步，第三次掉进熔岩。第一轮过后，操作提示消失。

默认加速，按 **T** 依次切到极限、普通、加速。**T** 和 **R** 都保留跳绳或跳缝模式。

**记单和跟按**都要松开全部移动键或让摇杆回中，随后就能立即输入下一个方向。记单按错就重看本组。按 **G** 切到跟按，依次跟上 4、6、8 拍。第一组每拍有 1.25 秒，下一组缩到 0.9 秒，最后只有 0.65 秒。漏拍重试当前方向，按错退一拍，剩下的方向重新出题。第一拍按错就从第一拍换题。

**练习中的扣费时机与联机不同。** v57 联机回场才扣饱食度。通关时放逐者收到回场文字，失败或超时才会标回场点并把本次剩余冷却减半。单人课只练鼠的闯关。

两种放逐最多 30 秒。餐厅原地立着一块黄色暂离牌，其他玩家能穿过。**每次失误立即扣 20 个百分点饱食度，累计三次回场。** 练习从 65% 起步，依次降到 45%、25%、5%。过关保留剩余饱食度。饱食度可以降到 0%，归零后沿用原版 30 秒饥饿计时。

- **记单与跟按**　按错或漏拍各算一次，换组后继续累计。时间到只再算一次失误，立即回场。例如，之前按错一次，超时后共计两次，剩 25% 饱食度。最后一拍和总倒计时同时到期也只扣一次。
- **跳绳与跳缝**　碰绳算一次失误。按 **G** 放弃补扣到三次，按 **R**、**T** 或 **Y** 重新开始不罚。

</details>

## 餐厅任务

按 **H → 餐厅任务**，前两行直接进入「醉鼠归巢」和「密室偷吃」。两项只在单人练习生效，联机任务池不变。按 **PgDn** 可到第二页练报尾号或叼戒指。

| 练习 | 怎么试 |
| --- | --- |
| [醉鼠归巢](#醉鼠归巢) | 开酒龙头，喝到醉意满格，再找管口回窝 |
| [密室偷吃](#密室偷吃) | 拉书开暗门，叼一块密室里的三角奶酪，回窝吃完 |
| 任务点巡览 | T 看下一站，G 重抽位置，Y 直接到酒瓶旁。按住 Tab 看任务 |
| 原版电脑加法 | 对准数字按 E 唤醒电脑，再输入答案，点回车键提交。退格键可以删一位。T 回键盘，R 换题 |
| 同时开两台微波炉 | 关好厨房炉门，瞄准下旋钮按 E 开机。T 到储藏室，趁第一台还在转时启动第二台 |
| 同时堵住男女厕所 | G 取纸到马桶边，再按 G 松手。T 换边，各投 4 团 |
| [报尾号](#报尾号) | 在办公室记住两位或四位尾号，到吧台看任务书拨号 |
| [叼戒指回窝](#叼戒指回窝) | 从吧台或厨房跳上柜子拿戒指，叼着穿管进窝 |

### 醉鼠归巢

开局站在吧台中间的接酒盘上。对准酒龙头按 **E** 开阀，再低头对准酒流连按 **E** 喝 5 口。看到「方向全反了！趁没醒酒钻回鼠窝」再出发。最后一口过后约 30 秒，醉意开始下降。醒酒后可直接重喝。脱困或掉出地图会让这趟作废，即使醉意仍是 **100%** 也不算。按 **R** 重练，或先吃东西醒酒再回吧台喝满。

### 密室偷吃

1. 从办公室书柜前开始。找中层凸出的书，跳到近处，瞄准后按 **E** 拉书。
2. 到前厅西北角，穿过打开的暗门。对准北墙架上的三角奶酪按 **E** 叼起。方块奶酪和其他房间的奶酪都不算。
3. 找管口回鼠窝。出管后按住鼠标右键吃完。判定看吃完那一刻是否在窝里，路上吃完要再拿一块。

进出这节课或按 **R** 重练时会重新加载餐厅，暗门和货架上的奶酪一并复原。

### 推酒瓶时稳住瓶身

从「餐厅任务 → 任务点巡览」按 **Y** 去酒瓶旁。瞄准酒瓶按住 **E** 推。推瓶没有提前提示音。巡览练习会在进度 **40%** 时出一次判定。别松手，指针进绿区时点按提示键（默认 **C**）。失手保留推瓶进度，松开再推不会重抽。这里没有真人厨师，失手时看画面提示。

**联机推酒瓶照常按住 E**，没有时机判定。职业局可单独设置[开笼时机判定](../../docs/first-night.md#开笼时机判定)。开笼时按住 **E**，进绿区点按 **C**。失手会向厨师报出笼位，开锁进度保留。

### 报尾号

按 **H → 餐厅任务 → 报尾号**，从办公室台灯旁的便签前开始。在便签旁按 **G** 切换记两位或四位，默认四位。记住便签上的尾号，从矮柜跳下，穿过厨房的两扇门。门只开了一条缝时，等门停稳，从把手侧斜着钻过去。出厨房右转，跳上吧台尽头的啤酒箱，冲刺跳到靠墙背柜，沿柜边绕过砧板找电话。

按住 **Tab** 查号码开头。记两位时看前八位，记四位时看前六位。瞄准电话上的数字键，逐个按使用键（默认 **E**）拨满十位，开头的零也要拨。够不到远排按键就轻跳到键盘近沿。

拨到一半停顿 4 秒会清空输入。拨满十位但号码有误会触发原版电话警报。拨通即完成，练习不计星。按 **R** 保持难度、重抽号码并回到便签前。按 **H** 换课，再进入时恢复四位。换难度不会清空输入或刷新号码。「报尾号」只供单人练习，联机照常拨号。

### 叼戒指回窝

按 **H → 餐厅任务 → 叼戒指回窝**，等餐厅重新加载。你是一只没有职业技能的普通鼠。按住 **Tab** 看唯一的任务卡。

| 起点 | 怎么跳上柜 |
| --- | --- |
| 吧台（首次进入） | 跳上啤酒箱，朝靠墙的背柜冲刺起跳 |
| 厨房（按 G 换点） | 跳上垃圾袋，踩到垃圾桶边沿，再跳上南柜 |

靠近盒子，瞄准戒指按使用键（默认 **E**）叼起。找这局通往鼠窝的管口，对准后往里走。管道由原版每局生成，重开后可能要换条路。出管后继续往窝里走，**戒指进窝就算送到，无需松口**。

拿起戒指或在窝外放下都不计分。**在窝外松口后**，画面会提示你找回戒指，任务卡仍标着起点。送到后任务卡划掉，餐厅扣一颗星，个人完成数加一。每局只算一次，剩下的星不用管。按 **R** 从同一起点重练，按 **G** 在吧台和厨房之间切换起点重开。两种操作都会重新加载餐厅。

吧台和厨房的盒位、松口后的拾回提示只用于这项练习。想去办公室偷戒指，选「整张餐厅 → 两间房，四张桌 → [整局 · 先偷戒指或咬线](#叼戒指还是咬电线)」。

## 整张餐厅

按 **H → 整张餐厅**，两页共 17 项练习、16 种布局。第一页前三行点一下就进，后三行展开后再选。按 **PgDn** 到第二页，依次为 **环廊餐厅**、**开放厨房**、**失重厅**和**[整厅异象](#整厅异象)**。传菜回环、书柜北廊和厨房南门在「房间改造 → [餐厅通道](#餐厅通道)」。

进入、换图或离开时等餐厅重新加载。按 **V** 切换厨鼠，按 **R** 重开。在老鼠视角按住 **Tab** 看任务书和地图。厨师想看图时，先按 **V** 换回老鼠。「双廊餐厅」和「两间房，四张桌」有固定任务，其他布局照常抽任务。笼位、管口和预订牌位置每局都可能变化。

| 选哪张 | 进场后试一试 |
| --- | --- |
| [双廊餐厅](#双廊餐厅) | 北廊和传菜间同时开放。三项都要完成，戒指和预订牌必须同时在窝里 |
| [三门配货间](#三门配货间) | 从办公室穿过配货间去厨房或储藏室。鼠钻架底，厨师绕行 |
| 办公室与储藏室对调 | 办公室和储藏室互换位置。去找电脑，再从新办公室走回厨房 |
| 前厅摆位 | 「前厅长桌横摆」可对比桌间和靠墙两条路线。「四桌换位」只挪四组桌椅，试着从厨房北门和东门去北窗圆桌，踩椅子跳上桌。见[四桌路线图](../../docs/research/four-tables.html) |
| 前后组合 | 办公室和储藏室对调。选「长桌横摆与后场对调」或「长桌居中」，分别从长桌两端绕去找电脑 |
| [两间房，四张桌](#两间房四张桌) | 办公室和储藏室对调，前厅沿用「四桌换位」的摆法。选电脑或戒指开局，比较两条三星路线 |
| [环廊餐厅](#环廊餐厅) | 第二页第一行。鼠从卫生间钻过货架去储藏室，厨师从另一头绕进来拦截 |
| [开放厨房](#开放厨房) | 鼠钻备餐岛，厨师走北门或东门包抄 |
| [失重厅](#失重厅) | 鼠跳浮桌，厨师绕翻桌截击 |
| [整厅异象](#整厅异象) | 第二页第四行。展开后在五张地图中选一张，按 **V** 换边试走同一条路 |

**联机选图**　房主在 **F8 → 地图** 将「地图来源」设为「餐厅」。「餐厅布局 → 手选地图」可选[六张餐厅重排图](../RatLab.Rooms/README.md#六张餐厅重排图)。「随机大改」（11）从中抽一张，不会连着两局一样。「每晚都不一样」（7）每局从十种摆法中抽一种，包括开放厨房和打烊搬家。想固定练这两种，在单人练习房按原名选。联机照常抽任务，星数和「任务异化」由房主设置。

### 整厅异象

按 **H → 整张餐厅 → PgDn → 整厅异象**，从下表选一张。按 **H** 可回到当前图，按 **Esc** 退到第二页。下表是[练习编号](#本机重建)。打烊搬家仍用 22，联机已并入 7。想练限时抓鼠，选「抓捕与救援 → 打烊前 60 秒」。

| 编号 | 地图 | 试一试 |
| --- | --- | --- |
| 18 | 血月烛海 | 灯闪两下就要打雷。灯灭后找红月照进来的窗户，趁暗换个位置。练习副本默认静音 |
| 20 | 盗梦镜厅 | 抬头看倒悬的餐厅，找到自己和吧台后面的人。换厨师守住地面的十字路口 |
| 21 | 沉船餐厅 | 往北走到水边。波浪没过镜头时，画面渐渐泛青、轻晃，露出水面后渐渐恢复。钻进西廊的地下鼠道，沿水线来回走。换厨师蹚水去抓，看看脚下的水花 |
| 22 | 打烊搬家 | 穿过厨房双拱门，沿装卸坡跑上长桌 |
| 23 | 没画完的餐厅 | 等裂缝那边变白，直穿吧台和桌子，换厨师伸手去抓 |

单人练习房里，普通和节日两种主题都做了自检。[沉船餐厅的旧版自检](../../docs/verification.md#沉船餐厅)没查地下鼠道进水。[没画完的餐厅](../../docs/design.md#没画完的餐厅)每种主题通过 72 项。这五张图也都试过[同机双端换图](../../docs/first-night.md#五张整厅图)，还没测过跨电脑 Steam 联机。

### 开放厨房

按 **H → 整张餐厅 → PgDn → 开放厨房**。鼠从厨房北侧拱门钻进备餐岛下方，绕到西侧屏风后找铃铛。按 **V** 换厨师，试从东侧拱门包抄。也可以从储藏室经南巷走到卫生间。

### 失重厅

按 **H → 整张餐厅 → PgDn → 失重厅**。鼠从前厅东侧的木斜坡跳上浮桌和倒扣的木箱，再沿北窗连跳木箱、圆凳和木箱，向南落回过道。按 **V** 换厨师，留在地面绕过翻倒的桌子，试着截住落点。按 **R** 重练。

### 双廊餐厅

按 **H → 整张餐厅 → 双廊餐厅**。这里同时开放书柜北廊和传菜间。开局三颗星，**三项都要做完**。先做双炉或双厕，完成任一项才揭晓「偷走戒指和预订牌」，这时才能拿起这两件物品。途中记得找吃的补饱食。

1. **两台微波炉同时开。** 先认清厨房和储藏室两台炉的下旋钮，推开沿途的门。试试先关好储藏室的炉门并启动，趁它还在转，赶去开厨房那台。第一台运转 20 秒。
2. **堵住男女厕马桶。** 两边各投 4 个厕纸团，进度分别累计。可以先堵好一边，再去另一边。在老鼠视角按住 **Tab** 看两边的进度。
3. **戒指和预订牌同窝。** 可以分两趟，先把一件放进窝里，再叼另一件回来。两件同时在窝里才扣一颗星。

### 三门配货间

按 **H → 整张餐厅**，点第二行 **三门配货间** 直接进图。办公室和储藏室之间的西侧通风管换成了配货间，厨房也有门直通这里。原来的厨房西门和南门仍能走。任务照常抽取。

1. **老鼠**　先按住 **Tab** 对照三处门口。从办公室南门进配货间，沿中央货架西侧走，横穿架底，从东侧靠北的门进厨房。回到配货间，沿货架东侧往南走，进储藏室。
2. **厨师**　按 **V** 换边。从办公室绕过货架西侧，走东侧靠南的门去储藏室。回程沿货架东侧去厨房。按 **R** 重开。

**找铃铛**　先看任务书。若地点写着「配货间」，从北侧货架西沿跳上低层，瞄准铃头按交互键。响过后等半秒再试。选图本身不会把铃固定在货架上。

### 环廊餐厅

按 **H → 整张餐厅 → PgDn → 环廊餐厅**。这条后廊取代东侧通风管，连通卫生间和储藏室东门。西侧通风管保留，从办公室北门还可以走到前厅书柜。任务照常抽取。

1. **老鼠**　先按住 **Tab** 找卫生间和储藏室。从卫生间走进后廊，钻过货架底部去储藏室。回到卫生间，冲刺跳上圆凳，再跳到水槽边，对准水龙头按交互键开水。
2. **厨师**　按 **V** 换边。厨师从厨房东门内侧出发。试试从厨房南门去储藏室，绕过货架追到卫生间。按 **R** 重开后再走前厅，从卫生间那头拦截。

### 两间房，四张桌

按 **H → 整张餐厅 → 两间房，四张桌**，再选 **整局 · 先做电脑或咬线** 或 **[整局 · 先偷戒指或咬线](#叼戒指还是咬电线)**。两种开局共用一张图。**四项任务做完任意三项就赢。** 选戒指开局时，戒指和预订牌分别计分。想换另一种开局，按 **H** 就会回到这两个选项。按 **R** 会保留当前牌序。

1. 选「整局 · 先做电脑或咬线」后，按住 **Tab** 查看任务。从厨房南门去办公室**破解电脑**，或从西门去储藏室，照便签的颜色顺序**咬断电线**。
2. 完成任一项，揭晓**熄灭餐桌蜡烛**。可以接着做另一项后场任务，也可以走厨房北门或东门，踩椅子跳上北窗前靠过道的圆桌。简单难度熄灭三支普通桌烛就够。
3. 完成第二项，揭晓**偷走预订牌**。可选它或另一项已揭晓的任务收尾。拿起牌、在窝外放下都不扣星，叼进鼠窝才算送到。

提前熄灭的桌烛也计数。若提前熄够或已把牌送进窝，揭晓时条件仍满足就会扣星。

### 叼戒指还是咬电线？

1. 按住 **Tab**，开局只揭晓**偷走戒指**和**咬断电线**。走厨房南门去办公室，在矮柜上按 **E** 叼起戒指，穿管回窝。也可以先走西门去储藏室，按便签上的颜色顺序咬线。
2. 完成一项后揭晓**熄灭餐桌蜡烛**，完成两项后揭晓**偷走预订牌**。戒指和预订牌是两项原版任务，送进窝各扣一颗星，无需同时在窝里。

**够不到戒指时**，从柜子靠门的一端绕到纸箱旁，沿矮柜和纸箱之间的窄缝走到戒指盒前。面向柜子，原地按住跳跃，脚高过柜沿再往前推。站稳后向左看，出现拾取提示再按交互键。回窝时平视管道，正对管口一直向前走。

**想跳过戒指**，先咬线，再从东门去吹桌烛。从北窗前靠过道的圆桌能跳到旁边那桌，再落地踩椅子上入口桌。熄灭三支后找本局的预订牌，叼进窝就能赢。

联机抽到「偷走戒指和预订牌」时，仍要两件同时在窝里，合计一颗星。

## 房间改造

**扩建房间**　在办公室和储藏室之间加一条捷径。**G** 按下表顺序换房间，第五间之后回到第一间。**T** 在办公室和储藏室的两个入口之间切换，**V** 换老鼠或厨师，**R** 从办公室侧重练同一房间。

| 房型 | 练习路线 |
| --- | --- |
| 1 备货间 | 轻跳上货架底层按铃。老鼠按 **Y** 可以到铃旁 |
| 2 值班室 | 看提示找茶几、矮柜或书桌上的铃。老鼠按 **Y** 可以到铃旁 |
| 3 分拣间 | 老鼠从两排货架下穿过。厨师绕两侧，试试在两排架子中间换道 |
| 4 转向备货间 | 沿货架绕到另一扇门，再从储藏室走回办公室 |
| 5 转向值班室 | 绕过书桌找出口，换厨师再走一遍 |

前两间在练习中临时借用原生铃铛，后三间保留原来的铃位，**Y** 不传送。联机选择这五种单间扩建只改通路，按铃练习和传送只在单人副本里提供。

**原房重组**　按 **T** 去下一扇门，**V** 换角色，鼠视角按 **Y** 到铃旁。按 **G** 轮换 A 交错厨房、B 并排厨房、C 双厨换向、D 交错库房、E 双环厨房和 F 鼠道厨房。回到 A 时更换铃位。E 的中门允许双方穿过，F 把同一开口换成低矮鼠洞。用鼠从中间穿过去，再切到厨师，试着从北侧备货间或南侧办公室截住回程。

**环线 · 南北双厨**　直接在「房间改造」选。跳上办公室茶几按铃，走另一扇门撤回厨房。按 **G** 在两间办公室之间换铃位，**T** 去下一扇门，**V** 切到厨师试着拦截。

### 餐厅通道

从 **H → 房间改造 → 餐厅通道** 选路线。和「整张餐厅」一样，等餐厅重新加载后，按 **V** 换角色，按 **R** 重开。

| 通道与路线图 | 试走路线 |
| --- | --- |
| [传菜回环](../../docs/research/pantry-paths.html) | 从厨房货架下的鼠洞钻到传菜间，再换厨师从办公室或原储藏室绕到对面 |
| [书柜北廊](../../docs/research/north-passage.html) | 从办公室电脑桌旁的北门出发，右拐到前厅书柜旁。对比先走厨房门绕路和拉书后过门 |
| [厨房南门](../../docs/research/kitchen-south.html) | 门洞西移 2 米。从储藏室的微波炉前走到厨房水槽旁。原来的藏身箱挪到了出餐窗边 |

### 备餐柜练习

选 **摆柜绕路实验**，按 **G** 横摆或竖摆备餐柜，按 **R** 保留摆法重练。按 **T** 在厨师和老鼠之间切换，看看从哪边绕出时最晚被发现。联机的[桌间隔断](../RatLab.Rooms/README.md#桌间隔断)由房主另选。

### 管道换位

从鼠窝的管道出发，按 **G** 对调两个出口，按 **T** 对准另一条管道，**R** 恢复开局的连接。

## 拼房与自制

- **随机拼房**　按 **G** 换图，**R** 重练，**T** 到铃旁或水槽，**V** 换角色，**Y** 收起小地图，按住 **Tab** 临时放大。
- **拼房样例**　选码头、双闸回廊、折返廊、传菜窗或分席厅。按 **R** 重练当前布局，按 **G** 改用随机图。
- **自制地图**　先备份练习副本的 `Layouts/Practice.room`。初始文件是码头的副本。用[离线编辑器](../RatLab.Rooms/Editor/room-editor.html)导出图纸（在 GitHub 打开它的页面，点右上角的 Download raw file 下载，再用浏览器打开），或从[双折](../../examples/TwinTurns/README.md)和[笼边岔路](../../examples/CageFork/README.md)中选一份 `Practice.room` 替换它。

改图后按 **H → 拼房与自制 → 自制地图** 重读文件。**R** 只重练已载入的布局。载入失败时检查菜单顶部提示。用快捷方式直达的图纸若不可用，练习房会先开一张随机图。

## English quick start

Practice runs in a separate copy. References to v57 describe that earlier version. Double-click **进入练习房** in the separate practice copy. The first menu opens on **New drills** with eight shortcuts. The first five open [Blood Moon, Mirror Hall, Sinking Bistro, Closing Time and Unfinished Diner](#restaurant-variants). The last three open [Tipsy trip home and Vault snack](#rescue-tasks-and-custom-maps), then Gunslinger · Solo range. Press **H** to find the same drill in its original category.

In multiplayer, new settings enable **Versus roles** and **Task variants** by default. Upgrades keep saved choices. With either option on, the game checks everyone’s API and Advanced versions at the start. If the check fails, the round uses the original roles and tasks. Only the host sees the reason. When roles, task variants or a modified map are active, new players must wait for the lobby.

To find another drill, click a category on the left and a row on the right. A row marked “2 lessons” or more opens a list of options. Other rows start immediately. **Resume** starts you at **Chef skills → Gunslinger · Solo range** on your first visit.

- **H** opens the menu at the current drill, including its selected option. Press **H** again to resume from any menu. **R** retries the drill you were playing, even while you browse other categories.
- Use **Left / Right** to switch categories, **Up / Down** to select a row and **Enter** to open it. **Back** or **Esc** takes you up one level. At the top level **Esc** resumes play.
- Press **H** on the keyboard first to use a controller in the menu. Use the D-pad or left stick to move, the bottom face button to confirm and the right face button or Start to go back. Use **LB / RB** or **Page Up / Page Down** to turn pages in **Chef skills**, **Rat roles**, **Tasks** and **Full restaurant**.
- The practice copy runs muted on display 2. Press **Alt + F4** to exit. Progress and settings are discarded on exit.

The menu has **8 categories, 54 rows and 85 drills**. The number beside a category counts rows. Of the 54 rows, 40 start immediately and 14 open a list of options.

| Category | What to choose |
| --- | --- |
| Chef skills | Solo range, Echo, Warden, Phantom, Shepherd and Hunter are on page one. [Gambler](#gambler) is the only entry on page two |
| Rat roles | One row per role. Trickster, [Puppeteer](#puppeteer) and Glider offer several options. Scout, Glider, Wildcard, Wisp and [Tarot Reader](#tarot-reader) are on page two |
| Catch & rescue | Catch & cage, Carry or struggle, Traps & rescue, Sudoku escape, Magician rescue or Closing in 60s |
| Dodge & exile | Dodge Echo, Watch Phantom or Exile challenges |
| Tasks | Page one has Tipsy trip home, Vault snack, Task locations, PC addition, Two microwaves and Clog both toilets. Page two has Phone relay and Bring the ring home |
| Full restaurant | Twin Passages, Three-Door Packing Room, Office and Storage Swap, Dining layouts, Combined layouts or Two Rooms, Four Tables. Page two has [Ring Corridor](#ring-corridor), [Open Kitchen](#open-kitchen), [Gravity Hall](#gravity-hall) and [Restaurant variants](#restaurant-variants) |
| Room layouts | Extra rooms, Room remix, North and South Kitchens, Restaurant passages, Counter detours or Shuffle tubes |
| Custom maps | Random map, Sample maps or Your map |

**Language.** Choose English or Simplified Chinese in the game's settings. Practice prompts use Simplified Chinese for Traditional Chinese and fall back to English for other unsupported languages or before the game sets a language. The game translates its own location names. A message already on screen may stay in its original language until it disappears. The practice copy does not save settings.

**Controls.** The examples use keyboard defaults. **F** is Taunt, **E** is Use and **Left Shift** is Sprint. Rats and ghosts can hold **Tab** to open the task book. A controller uses other buttons, so follow the prompts on your screen.

### Gambler

Open **Chef skills** and press **Page Down**. Choose **Gambler**, the only entry on page two. You can also press **V** during Hunter practice to switch to Gambler, then press it again to switch to Echo.

1. With empty hands, hold **Left Shift** to preview the ring without starting a cooldown. Release to place it. After **0.5 seconds**, the ring picks a random eligible rat still inside. The full cooldown starts when setup begins (**30 seconds** by default). If no rat is picked or the cast is interrupted after placement, the shorter cooldown starts when the ring closes (**5 seconds** by default). In the small kitchen, the rat hides under one of three upside-down bowls. Setup takes up to **5 seconds**. Once both sides are ready, the chef has **6 seconds** by default to lift a bowl.
2. Press **T** to control the rat. The camera still orbits the rat under the bowl. Its field of view matches the normal first-person view when the rat is standing still. Only the rat sees the hiding spot, labeled from the chef’s starting position as **left (1), center (2) or right (3)**. If you were moving when you switched, the bowl stays still until you release the keys or center the stick. Use **WASD** or the stick again to move the bowl. Looking around keeps it still. Press **T** to switch back to the chef. The bowl stays where you moved it. The clock keeps running.
3. Walk up to a bowl, aim and tap **E** to lift it. If you find the rat, the chef automatically puts the bowl down. Release **E**, aim at the rat and press **E** again within **2 seconds** to catch it.
4. Pick an empty bowl, run out of time or miss the catch and the rat escapes. Catch the rat and you return carrying it. Press **R** to retry immediately. **G** resets the positions without clearing the cooldown. If you're holding a rat or an item, the first **G** lets go. **V** switches to Echo.

**Multiplayer uses the same three physical bowls.** Everyone can see the ring on the floor. Only eligible rats inside see the exclamation mark and hear the warning. Each player controls their own character. Only solo practice lets you switch sides with **T**. The host can set the guessing time to **2–10 seconds**. Voice settings are unchanged.

### Tarot Reader

Open **Rat roles**, press **Page Down** and choose **Tarot Reader** in the fifth row. The drill starts in random mode.

1. Press **T**, or open **H** and select **Choose card**. Choose from 15 cards and a random option in a 4 × 4 grid. Click it or use the arrow keys and **Enter** to restart the drill. Press **Esc** to go back without changing your choice.
2. Choose **The Sun**. For two standard-sized rats, move within **0.25 m** of your ally, measured from center to center. Aim at their body and press **F** when you see **Draw for ally**. Their Fullness bar should fill up. Press **R** to retry the same card and look away to draw for yourself.
3. Wait for the cooldown or open **H** and choose **End cooldown**. Aim at your ally and back away until **Draw for ally** changes to **Draw for self**. Outside the cage, press **G** to move your ally away or bring them back. Switching to another drill resets card selection to random.

| Card | What to try |
| --- | --- |
| The Hanged Man | Draw outside the cage to move the recipient inside. Retry and press **Y** to put yourself and the ally inside. Draw again to move the recipient out |
| The Hierophant | You and your ally start inside the cage. Press **F** to open the door, then run out. Retry and press **Y** to move outside with your ally. Another rat stays inside. Press **F** to open the door from outside. You need a closed door and at least one live rat inside |
| Death | Look away from your ally and press **F** to draw for yourself. After your first death, press **F** as soon as you see **Draw to revive**. If you get The Fool, wait for the draw cooldown and press **F** again, or use the revival circle |
| The World | Check revealed tasks with **Tab**, then draw. Retry or switch drills to restore the tasks, stars and score |
| The Angel | Solo practice has no ally ghosts. Press **T** to choose another card. In multiplayer, The Angel revives one randomly chosen dead teammate who is still online and controlling their ghost. The revival circle can stay unlit |

If your chosen card cannot take effect, it stays selected and no cooldown starts. In random mode, an unavailable card is redrawn from the eligible cards excluding The Fool. Only the final result appears. **The Fool** alone shows one of the other 14 faces with equal probability before revealing itself. The false face has no effect.

Solo practice uses the default opening odds even if the multiplayer host changed **Draw chances**. The Hierophant, Death, The Angel and The World each have 2%, The Tower and The Devil 3% each, The Fool 4%, The Sun and The Moon 6% each, The Hanged Man 8%, Wheel reversed 10%, Wheel upright, The Lovers and The Star 12% each, and The Magician 16%.

**After your first death as a Tarot Reader, press F as soon as you control your ghost.** You can draw even if your last draw in life is still on cooldown. The Angel appears first. If it stays, you revive on the spot. If it flips to The Fool, you can try again after the normal draw cooldown. Each attempt has a **2%** chance of success in solo practice, regardless of your card selection. Multiplayer uses the host’s Angel chance. Once you revive by any means, you cannot draw as a ghost again that round. A Wildcard uses the skill they had when they first died. A Tarot Reader can draw a card and a Medium can claim a body.

You can also draw in the cage when awake, empty-handed and between timed actions. Pressing **F** while held still counts toward a struggle. In multiplayer, the rat team, the Mole and ordinary ghosts see the card. A living Mole can receive a card. The chef receives no card. **The Tower** still alerts the chef to the rat’s location. Everyone who sees the card can read who drew it and for whom. The effect names the rats who swapped places, the teammate you teleported to or the player who came back to life. **The Lovers · Split Fullness** tells each partner how much they gave or received. If the amount rounds to zero, it says you and your partner are equally full. Other viewers see both names without the amount.

### Full restaurant

Two pages offer 17 drills across 16 layouts. On page one, the first three rows start immediately and the last three offer two options each. Press **Page Down** for **Ring Corridor**, **Open Kitchen**, **Gravity Hall** or **Restaurant variants**. Wait for the restaurant to reload when entering, switching or leaving a layout. Press **V** to switch sides and **R** to restart. As a rat, hold **Tab** to see the task book and map. If you're playing as chef, press **V** to switch back to a rat first. The cage, tubes and reserved sign can change each round.

**Multiplayer maps.** In **F8 → Maps**, set **Map source** to **Restaurant**. Under **Restaurant layout**, use **Pick a map** to choose one of [six maps](../RatLab.Rooms/README.md#六张餐厅重排图). **Random overhaul** (11) draws from the same six without repeating the last map. **Different Every Night** (7) draws one of ten layouts, including **Open Kitchen** and **Closing Time**. To practice either one directly, select it by name in solo practice.

#### Restaurant variants

Press **H → Full restaurant → Page Down → Restaurant variants**. Choose a map, then press **V** to switch sides or **R** to restart. The numbers below are for solo practice. **Closing Time** keeps number 22 here and belongs to **Different Every Night** (7) in multiplayer. The timed capture drill remains under **Catch & rescue**.

| Number | Map | What to try |
| --- | --- | --- |
| 18 | Blood Moon | The lights pulse just before the thunder. Once they go out, find the windows with red moonlight and move while it is dark. Practice is muted by default. |
| 20 | Mirror Hall | Look up at the upside-down room, find yourself and anyone behind the bar, then guard the crossing below. |
| 21 | Sinking Bistro | Walk north to the water. As waves cover the camera, a teal tint and gentle sway fade in. They fade out as the camera surfaces. Try crossing the waterline in the tunnel under the west hall. Switch to the chef and watch the splashes as you wade in. |
| 22 | Closing Time | Go through either kitchen arch and up the loading ramp onto the long table. |
| 23 | Unfinished Diner | Wait for a half to turn white, run straight through the bar and tables, then reach in as chef. |

In solo practice, we ran checks under both the regular and holiday themes. The [earlier Sinking Bistro checks](../../docs/verification.md#沉船餐厅) predate the flooded tunnels. Unfinished Diner passed 72 checks per theme. We also tested all five layouts with [two copies of the game on one PC](../../docs/first-night.md#五张整厅图). None has been tested over Steam on separate PCs.

#### Twin Passages

**Twin Passages** opens both the north passage and the pantry. **Complete all three tasks to win.** Start with the microwaves or toilets. Finishing either one reveals the delivery task and lets you pick up the ring and reserved sign. Eat along the way to keep up your Fullness.

1. Get both microwaves running at once. Open the doors along the route first. Try starting the storage microwave, then reach the kitchen microwave before the first one stops after 20 seconds.
2. Clog both toilets with four paper balls each. Progress is tracked separately, so you can finish one side before starting the other. As a rat, hold **Tab** to check both counts.
3. Bring the ring and reserved sign to the nest. Take two trips and leave the first item inside. Both items must be in the nest at the same time for one star.

**Three-Door Packing Room** is the second row. The packing room replaces the west vent between the office and storage and opens into the kitchen. Tasks are drawn as usual. As a rat, hold **Tab** to locate all three doors. Leave the office through the south door. Follow the west side of the shelves, slip underneath and take the nearer door into the kitchen. Return through that door and follow the east side south to storage. Press **V** to try it as chef. Go around the west side to the storage door in the southeast corner. Return along the east side to the kitchen. Press **R** to restart.

**Looking for the service bell?** If the task book says **Packing room**, jump onto the west end of the lower shelf on the north rack. Aim at the bell and press Use. Wait half a second between rings. Choosing the layout alone does not move the bell.

#### Ring Corridor

Press **H → Full restaurant → Page Down** and select **Ring Corridor**. The passage replaces the east vent and connects the restroom to the east door of storage. The west vent remains. The north passage still leads from the office to the dining room bookcase. Tasks are drawn as usual.

1. **Rat.** Hold **Tab** to find the restroom and storage. Enter the passage from the restroom and slip under the shelf. On the way back, sprint-jump onto the round stool, jump onto the sink rim and press Use to turn on the tap.
2. **Chef.** Press **V** to switch sides. The chef starts just inside the east kitchen door. Go south to storage and around the shelf toward the restroom. Press **R** to restart and try the other end via the dining room.

#### Open Kitchen

Start on page two of **Full restaurant**. Take the north arch into the kitchen and slip under the prep island. Go around the screen on the west side to look for the service bell. Press **V** to try intercepting the rat at the east arch. Follow the south alley from storage to the restroom.

#### Gravity Hall

On page two, choose **Gravity Hall**. Climb the east ramp and jump onto the table and the upside-down crate. Follow the crate, stool and crate along the north windows, then drop south into the aisle. Press **V** to play as chef. Go around the overturned tables to intercept the rat as it lands. Press **R** to restart.

#### Dining layouts and combinations

**Dining layouts** offers **Sideways Long Table** and **Four-Table Shuffle**. In Four-Table Shuffle, take the north kitchen door and turn right. Find the round table by the north windows. Jump onto a chair, then onto the table. Compare both routes on the [map](../../docs/research/four-tables.html).

In **Combined layouts**, the office and storage swap places. Try **Sideways Table, Swapped Rooms** and **Central Long Table**. Walk around either end of the table to find the computer.

**Two Rooms, Four Tables** swaps the office and storage and moves the same four tables. Keep this layout and choose one of two opening task lists. **Finish any three of four tasks to win.** Press **H** to pick the other list or **R** to replay the current one.

- **Full run · PC or wires first?** Take the south kitchen door to hack the office computer or go west to chew the wires in storage. Follow the colors on the note.
- **Full run · Ring or wires first?** The ring replaces the computer. Take the south door to the office, pick up the ring on the low cabinet with **E** and carry it through a tube to the nest. You can still start with the wires instead.

Finishing one task reveals the candles. On Easy, blow out three ordinary table candles. Finishing two tasks reveals the reserved sign. The ring and sign each score one star on entering the nest. In multiplayer, the combined delivery task requires both items in the nest at once for a single star.

**Can't reach the ring?** Approach from the end of the cabinet near the door. Follow the gap between the boxes and the cabinet to the ring case. Face the cabinet, hold jump in place, then move forward as your feet clear the edge. Land, look left and use the pickup prompt. To get home, look straight down the tube at eye level and walk forward.

**Room layouts → Restaurant passages** has three separate routes. **Pantry loop (test)** gives the rat a shortcut beneath the kitchen shelf. The chef has to go around through the office or storage room. In **North passage (test)**, both sides can use the north office door to reach the dining room bookcase. **Kitchen south door (test)** moves the doorway between storage and the kitchen 2 m west. Walk from the storage microwave to the kitchen sink, then press **V** to try the route as chef.

### Rescue, tasks and custom maps

**Tasks → Tipsy trip home.** You start on the drip tray under the middle beer tap. Press **E** on the tap, aim down at the stream and tap **E** five times. When the goal says to head home, take a tube back before you sober up. The meter starts dropping about 30 seconds after your last sip. Using Unstuck or falling out of the map cancels the trip even if the meter still reads **100%**. Press **R** to retry, or eat to sober up before drinking again.

**Tasks → Vault snack.** Jump up to the book sticking out of the office bookcase and press **E** to pull it. Go to the northwest corner of the dining room and enter the hidden room. Take a cheese wedge from the north wall shelf. Carry it home through a tube and hold the right mouse button to finish eating inside the nest. Only a wedge from that room counts. Entering, leaving or restarting this drill reloads the restaurant to reset the door and cheese.

Both drills are exclusive to solo practice. Press **R** to retry. **Phone relay** and **Bring the ring home** are now on page two of **Tasks**.

**Rat roles → Page Down → Scout · Vigilance.** Press **T** to face the cage. With empty hands, aim at the door and hold **E**. Only the player opening the cage hears the game’s exclamation-mark sound up to 350 ms before the prompt at 40% progress. The chef does not hear that cue. Tap **C** in the 0.3-second green zone and keep holding **E** until the door opens. A controller uses other buttons, so follow the prompts on your screen. Missing the cue keeps the lock progress intact. Press **R** to retry.

**Tasks → Task locations.** Press **Y** to go to the wine bottle. Hold **Use** to push. At **40% progress**, keep holding and tap the displayed key (default **C**) when the marker enters the green zone. You get one check in this drill, without an advance sound cue. Watch the prompt for feedback. Letting go and resuming won’t reroll the check.

In multiplayer, hold **E** to push the bottle. There’s no timing check for this task. In role rounds, **Cage timing check** applies to opening the cage. Keep holding **E** and tap **C** in the green zone. A miss alerts the chef to the cage’s location without resetting progress.

**Poison practice.** Launch a separate copy with `-ratlab-practice -ratlab-poison`. Pick up the bottle on the left with **E**. Aim at the cheese on the right and hold the left mouse button for **0.8 seconds**. Releasing early cancels the action. An empty bottle shows no prompt. You cannot poison the same cheese twice. Press **R** for a fresh pair.

In multiplayer, **Match → Injuries & poison → Quick poisoning** starts on. Once everyone passes the API and Advanced version check, this drill’s 0.8-second hold and empty-bottle and repeat-poisoning safeguards apply. Turning **Quick poisoning** off restores the original **3-second hold**. **Poisoned bait alert** is a separate switch, and both start on.

**Catch & rescue → Traps & rescue → Traps & first aid.** Place a trap. Press **G** to spring it, then **T** to play as the trapped rat. The chef sees the same **Trap sprung** text under the alert whether a rat or a loose object triggered the trap. After the 10-second stun, follow four direction prompts. Release the key or center the stick between prompts. The rat gets free after 30 seconds awake even without input.

Walking won’t heal you. An empty-handed teammate holds **E** for 4 seconds to release the trap or 1 second to wake a rat from an ordinary stun. Release the key before starting treatment.

Check the lower right for the bandage key and the lower left for saved progress. Stand still with empty hands and hold **Q** (**Y / △**) for 8 seconds to treat yourself. A teammate can hold **E** to treat you in 4 seconds. Both use the same progress. If you stop halfway, your teammate needs about 2 seconds to finish. In the other direction, you need about 4 seconds.

Releasing a ground trap and treating an injury each get one timing check at 40% progress. Only the player disarming the trap, bandaging themselves or treating a teammate hears the game’s exclamation-mark sound up to 350 ms before the prompt. Keep holding **E** or **Q** and tap the indicated button (default **C**) in the green zone. A miss makes the injured rat squeak without losing progress. A hit gives no speed boost. Self-care and teammate treatment share one check. Eating and waking a teammate require no timing input. Ground traps and treatment work the same way in v57 multiplayer. Sprinting while injured costs an extra 15% on top of Hunt penalties.

**Catch & rescue → Traps & rescue → Trap the cage lock** starts you as the chef. Aim at the closed cage door. When the trap preview appears above the lock, right-click to mount the trap. Press **T** to switch to the rescuer and aim at the door.

- **Disarm first.** Right-click to disarm the trap. The door stays shut. Hold **Use** (**E** by default) to let all three rats out.
- **Try the lock first.** Press **R** to restart, mount the trap again and press **T**. Hold **E** without disarming. Letting go before **25%** leaves the trap armed. At **25%** it stuns you and resets the bar. When you wake up, hold **E** again. The trap only fires once.

Press **T** again to switch back to the chef. A controller uses other buttons, so follow the prompts on your screen. Trapping the cage lock is exclusive to this solo drill.

**Tasks → Phone relay.** Remember the last four digits on the note by the office lamp. Press **G** near the note to switch between two and four digits before dialing. Hop down and cross the kitchen. If a door opens only partway, wait for it to stop and slip through at an angle on the handle side. Turn right after the second door. Jump onto the beer crate, sprint-jump to the back cabinet and go around the cutting board.

Hold **Tab** for the first six or eight digits. Aim at each phone button and press Use (**E** by default) to dial all ten digits, including leading zeroes. Hop onto the near edge of the keypad to reach the far keys. A four-second pause clears your input. A wrong ten-digit number triggers the usual alarm. A connected call completes this solo lesson without changing the score. Press **R** for a new number at the same difficulty or **H** to switch lessons. Multiplayer calls are unchanged.

**Tasks → Bring the ring home** starts you as a rat with no role skills. Hold **Tab** to check your one task.

- **Start at the bar.** Jump onto the beer crate, then sprint-jump to the back counter.
- **Press G to try the kitchen.** Jump onto the trash bag, hop onto the bin rim and jump up to the south counter.

Get close to the box, aim at the ring and press **Use** (**E** by default). Find an open tube back to the nest. The game chooses the connections each round. Walk straight into the tube and keep moving into the nest. **You can keep holding the ring.** Picking it up or dropping it outside the nest earns no credit.

If you drop the ring outside the nest, the prompt reminds you to pick it up where you dropped it. The task card still shows the starting room. Only this lesson uses the two box locations and the pickup reminder.

When the ring enters the nest, the game crosses off the task. The restaurant loses one star and you get credit for one completed task. Only one delivery counts. Ignore the remaining stars. Press **R** to retry at the same spot or **G** to switch between the bar and kitchen. Both reload the restaurant.

**Custom maps → Your map** reads `Layouts/Practice.room` in your practice copy. Back up the file, replace it with your own drawing or the [Cage Fork layout](../../examples/CageFork/Practice.room), then select **Your map** again to reload it. **R** replays the loaded layout. **G** switches to a random map.

### Puppeteer

Press **H → Rat roles → Puppeteer**. Choose **Puppeteer · Teammate**, **Puppeteer · Corpse** or **Puppeteer · Item disguise**. Start empty-handed with more than 5% Fullness and no interaction in progress. A successful **F** disguise costs 5 Fullness points, starts a 20-second cooldown and drains another point each second. Press **F** again to remove it. **R** restarts the current drill and resets the cooldown.

- **Teammate or Corpse.** Move up to the helper or corpse and aim at its body. Look away or back up to check that **Disguise** disappears. Move close, aim again and press **F** when the prompt returns. **T** switches views unless you are wearing an item or under a bowl. In Teammate, **Y** stuns the helper for 8 seconds. Use **F** to carry or release them without healing or restarting the stun. While wearing a rat you can still pick up cheese with **E**, hold right-click to eat, drop it with **E**, use tubes or hide under an empty bowl.
- **Under a bowl with a stand-in.** Press **G** to have the chef lift the bowl. You get a 2-second boost and keep the stand-in. Press **G** to put the bowl down, then **G** again to have the chef catch the stand-in and restart the boost. Pressing **F** under the bowl removes the disguise and takes you out without a boost. Pressing **F** after the chef lifts it preserves the time left on the boost.
- **Item disguise.** Start with food. **Y** cycles to an item, then a bowl, then back to food. **R** repeats the same type. The drill uses food you can eat in bites and an available poison bottle or bullet. Aim at a free pickup within reach that both rats and chefs can hold. The ring, reserved sign and paper balls cannot be worn. Use **E** to hide under an empty bowl. An eligible item under the crosshair takes priority over a nearby rat. If you turn away as you press **F**, losing the target costs nothing and leaves nearby allies alone.
- **Food or item.** Press **F** at the **Wear item** prompt. The camera switches to third person. You can move but cannot interact, eat, throw, open the cage or hide under a bowl. Press **F** to put the original item at your feet. You can then pick it up normally with **E**.
- **Bowl.** Use **E** to hide under an empty bowl without spending the skill or starting its cooldown. Press **E** again to leave.

Press **G** to have the chef catch your stand-in, take the item you are wearing or lift your bowl. Press **G** again to have the chef let go. When you see **“You're free. Run!”**, your horizontal thrust increases by **35% for 2 seconds**. Removing a disguise or leaving a bowl yourself gives no boost. A ghost lifting your bowl or a chef picking up an empty bowl gives none either.

In v57 multiplayer, the chef can also take the actual item you are wearing or lift your bowl to trigger the boost. With a rat stand-in, the chef has to put the bowl down before trying to grab the stand-in. Item handoffs and chases across PCs still need testing.

For [solo checks](#傀儡师自检), keep `-ratlab-practice -ratlab-verify` and run one check at a time. Add `-ratlab-prop-check` for items, bowls and eating in rat disguise, or `-ratlab-puppet-check` for the full set including both rat stand-ins. The item tests send **F**, **E** and right-click through the game input system and call the **G**, **Y** and **R** actions directly.

### Roles and exile

**Medium · Second life.** After your first death, move within **0.75 m** of another rat’s unoccupied teal corpse. Press **F** with a clear path to return to life once. You cannot use your own corpse. Reviving through the circle or The Angel also uses up that chance. Returning to your living body or changing bodies while alive keeps the chance. In multiplayer, a revival after death resets your cage count. Ordinary solo lessons leave the cage multiplier off. In multiplayer the team shares three uses of the revive circle, regardless of team size. The Angel and the Medium’s return through a corpse do not spend a use.

**Teleporting to a ping.** When no free rat is in sight, the Mole pings their own position. Either way, the Mole's eyes turn red and the chef sees the same prompt. Each ping costs the Mole 50% Fullness. Teleporting costs nothing extra. Press **G** to switch back to the Mole. With an empty mouth, press **Y** for cheese and hold the right mouse button to eat. Watch Fullness rise while the ping cooldown keeps counting down at the same rate.

**Carrying items.** The Shepherd can bring a gun or another item. Release any rat and finish any timed interaction first. Only empty-handed movement toward a ping gets the chase bonus.

**Replacing the Mole.** As chef, press **Y** with empty hands to grab another rat. **Sprint** only recruits a replacement if your Mole died or left a multiplayer game. The new Mole inherits the remaining ping cooldown. The [practice checks](HunterChecks.cs) simulate the Mole's death and compare the cooldown before and after recruitment.

Solo drills charge Fullness as mistakes happen. In v57 multiplayer the cost applies on return. Clearing a trial gives the Exiler a return notice. Failure or timeout also marks the return point and halves the remaining cooldown for that banishment.

**Dodge & exile → Exile challenges → Random exile.** Single-rope jumps and Memory & Tempo each have a 50% chance. The lesson title shows your draw. Press **R** or click **Draw again** for another draw, which can repeat the same drill. Changing rope speed or order mode keeps your draw. Choose a specific drill directly to retry it every time.

**Rat roles → Glider** is on page two. Both drills start with the new handling. In either drill, **G** restores stamina and starts you in midair. Jump with empty hands and hold Jump as you fall to glide. Hold **W** to follow your view, use **A / D** to turn left or right and release the direction keys to coast. Release Jump to fold your wings.

- **Glider · Climb and glide** takes you to a wall with **T**. Hold **W** to climb, then jump to kick off.
- **Glider · Dive and climb (test)** lets you compare flights. Press **G** and pull up immediately. Land, check your best climb and press **G** again. Dive under gold to build horizontal speed, then look up or release **W** and hold **S** to clear teal. Climbing costs speed. Level out before reaching the top to keep some speed.

In **Dive and climb**, press **T** to try jumping from the kitchen shelf toward the sink. **Y** switches between new and prior handling and restores stamina and heading at the last starting point. **R** returns to the launch platform. **G**, **T** and **R** keep the selected handling. Reentering this drill restores the new handling. Multiplayer and Wildcard keep their existing flight rules. The prior handling option applies pitch from the first step, so a level launch can feel different from multiplayer.

<details>
<summary>Tips for individual drills</summary>

| Drill | What to try |
| --- | --- |
| Gunslinger · Solo range | Left-click to shoot. You have 10 seconds and four shots. A hit grants two regular bullets. Unused bonus bullets are removed on retry or exit. If you lose, wait out the 1.5-second stun and pick up your gun or recall it empty-handed with Left Shift or RT. A successful recall starts a 90-second cooldown. In multiplayer, you can recall the gun from a ghost. A living rat holding it blocks recall |
| Exile · Lava Jump Rope | Survive 15 sweeps. Press Y for Gap Jump and jump between the ropes. T changes speed. Press G to give up |
| Exile · Memory & Tempo | Repeat sets of 3, 5 and 7 directions after they disappear. Press G for Tempo to match 4, 6 and 8 cues. Release all movement keys or center the stick between inputs |
| Carry or struggle → Struggle | Tap F twice while held to pull the chef off course. With Burst ready and no chef immunity, a Brawler escapes after 8 valid presses (4 tugs). An early second tap leaves the bar half full. A new grab resets the count. V switches sides |
| Rat roles → Magician | Press F to swap places with an ally. G changes the starting positions. Choose Catch & rescue → Magician rescue to swap out of the cage and free your ally in 10 seconds |
| Rat roles → Trickster | Press F on the ground with empty hands. In Five Decoys, you and up to five copies form a ring. Neighbors turn in opposite directions. With all six rats present, three turn each way. Press Y to hide under a bowl, then F to create up to five matching decoy bowls for 3 seconds. Only the real bowl can be picked up. Use E to leave. In multiplayer, use E to enter the bowl as well. Press G to switch modes. In Mirror Swap, press F again within 4 seconds to swap once. In Mirror Ring, all six decoys turn the opposite way from you |
| Rat roles → Scout · Vigilance | The screen edge toward the chef glows. Press G to hide behind the shelf, F to scan through walls or R to return to the open floor |
| Rat roles → Medium · Possession | Press G while alive and empty-handed to practice dying. Once you control the ghost, press Y to reach another rat’s corpse and F to come back. Press R to retry. For ordinary projection, start with F and return to your purple body or possess a teal corpse within 0.75 m |
| Rat roles → Puppeteer | Compare [rat and item disguises](#puppeteer). Try eating while wearing each one, then use G to have the chef take it |
| Chef skills → Echo | Press Left Shift to listen for 2.5 seconds after a 0.5-second warning. Strike again as soon as you hear a rat to stop listening, or wait up to 6 seconds past the scheduled end. Only rats heard before the second strike can be rooted. Try Dodge & exile → Dodge Echo as a rat |
| Chef skills → Warden | Press Left Shift to deploy a robot chef. It can hold one rat. With empty hands, press Left Shift again to return. If the robot is still holding the rat when you land, you take it automatically. You can also walk up, aim at the rat and press E. Press Y to try escaping as a rat |
| Chef skills → Phantom | Press Left Shift to disappear and E to reappear. Press E again to grab a rat |
| Chef skills → Shepherd | Press Left Shift to recruit the rat you hold. Press E to release it and switch to the Mole. Face the other rats and press F to ping. Back as chef, press Left Shift within 3 seconds to teleport. Press R to retry and ping with no rats in sight. Press G to switch sides and T to reset targets |
| Chef skills → Hunter | Press Left Shift to hunt. Follow tracks and press E to analyze one. Look for markers immediately and after 3 and 6 seconds. Press G to change the cage count. Press T to reset targets |
| Room layouts → North and South Kitchens | Ring the office bell and escape through the other door. G moves the bell, T visits the next door, Y takes the rat to the bell and V switches sides |

Both Exile challenges last up to 30 seconds. Each mistake costs 20 Fullness points. You start at 65%. The third mistake sends you back. In Memory & Tempo, a timeout adds one mistake and ends the challenge.

**Hunt bonuses.** With one rat in the cage, tracks last 7 seconds and trail acceleration rises from 25% to 40%. Start the next Hunt with two caged rats to compare cooldowns. With three caged, look for the silent Hunt message. Practice is muted by default. Check footsteps and heartbeat in a game with sound.

As Echo, Warden or Phantom you can also practice moving an empty cage. Free your hands, press **T** to face it, then hold **E** for 0.8 seconds when prompted. Press **T** again to follow the cage.

</details>

Use the [Windows build steps](#本机重建) to create a fresh practice copy. Add `-Reorder 11` for **Twin Passages** or `-Reorder 12` for **Three-Door Packing Room**. For **Two Rooms, Four Tables**, use `-Reorder 9` for the computer or `-Reorder 10` for the ring. In an existing copy, keep `-ratlab-practice` and replace `-ratlab-hub` with the corresponding flag in the [launch table](#本机重建).

### Experimental drills

In a dedicated practice copy, keep `-ratlab-practice` and replace `-ratlab-hub` with either flag. These drills do not add multiplayer roles or maps.

- **Night Watchman** (`-ratlab-night-shift`). Press **Shift** to cut power and **F** to toggle your flashlight. Press **G** to switch sides. As a rat, hit the low switch with **E** while the chef is in the room to stun him and restore power.
- **Ram** (`-ratlab-ram`). Hold **E** to pick the lock. At 40%, **F** opens the cage at the cost of a stun, an injury and an alert. Press **T** to play as the rescued rat. Hold **E** to wake Ram, then release and hold again to treat the injury.
- **Pitch Black** (`-ratlab-lidar`). The lights are out and you only see the dots you scan. With empty hands, hold **left mouse** to scan, click **right mouse** for a full sweep and use the **wheel** to change the width. Your whiskers reveal walls and table legs about a metre and a half ahead as you walk. Gold dots are usable, red dots are the chef. Scans by other rats show up for you too, and the glowing gold box far away is the cage. The game's own robot chef hunts you, and the red beams are his eyes. Reach the kitchen and hold **E** to open the cage. Press **K** for red light, green light: 3 seconds dark, 2 seconds lit, and the chef freezes while it is lit. Press **L** for lights, **G** to play as the chef and **R** to restart.
- **Loft Restaurant** (`-ratlab-reorder 24`). Press **V** to switch sides. Try the two staircases as the chef. As a rat, climb the plant stand or break your fall on the chandelier and then the table. The upstairs tasks and two-floor map are not available in this preview.

## 本机重建

需要 Windows x64、PowerShell 7、.NET 10 SDK 与本机 Rat Game。目标为游戏目录以外的新目录，约需 1.1 GB。

~~~powershell
$env:RATLAB_GAME_DIR = 'D:\SteamLibrary\steamapps\common\rat game'
./eng/prepare.ps1
./extensions/Practice/New-PracticeRoom.ps1 -Destination 'D:\RatLab-Solo'
~~~

双击新目录下的 **进入练习房.lnk**。快捷方式以 1600 × 900 窗口启动，传入 `-ratlab-practice -ratlab-hub`，在副屏静音运行。练习插件只用于带 `.ratlab-solo` 标记的副本，阻止保存设置、解锁帽子和成就。请勿把它放进 Steam 安装目录，也不要再给练习副本加装联机插件。

[课程目录](Text/catalog.tsv)、[菜单](Text/menu.tsv)、[课内操作](Text/tools.tsv)、[练习提示](Text/practice.tsv)、[飞行提示](Text/glider-lesson.tsv)、[反馈与地图](Text/lessons.tsv)和[幽影提示](Text/wisp-lesson.tsv)随 `RatLab.Practice.dll` 一起构建。改词后需重新构建。职业和救援提示也会使用[联机词表](../../docs/localization.md)。

<details>
<summary>指定起始课程的可选参数</summary>

重建时可指定下表中带有重建选项的一项。已有副本请保留 `-ratlab-practice`，把 `-ratlab-hub` 换成第三列的参数。进入后仍可按 **H** 选其他练习。`-Exile` 和 `-Orders` 会固定重练对应项目。想每次重抽，选「躲避与放逐 → 放逐挑战 → 随机放逐」。

| 起始练习 | 重建选项 | 已有副本启动参数 |
| --- | --- | --- |
| 放逐 · 熔岩跳绳 | `-Exile` | `-ratlab-exile` |
| 枪手 · 单人试射 | `-Duel` | `-ratlab-duel` |
| 放逐 · 记单与跟按 | `-Orders` | `-ratlab-orders` |
| 环线 · 南北双厨 | `-NorthSouth` | `-ratlab-northsouth` |
| 飞鼠 · 俯冲拉升（试验） | `-Dive` | `-ratlab-dive` |
| 欺诈师 · 镜像换身 | `-MirrorSwap` | `-ratlab-mirror-swap` |
| 欺诈师 · 镜像围圈 | `-DecoyBurst` | `-ratlab-decoy-burst` |
| 守望者 | `-Warden` | `-ratlab-warden` |
| [通灵师 · 死后借尸](#死后借尸) | 从菜单选课 | `-ratlab-spirit` |
| [开笼判定](#开笼判定) | 从菜单选课 | `-ratlab-rescue` |
| 牧羊人和内鬼 | `-Shepherd` | `-ratlab-shepherd` |
| 厨师押送 | `-Escort` | `-ratlab-escort` |
| [醉鼠归巢](#醉鼠归巢) | `-DrunkRun` | `-ratlab-drunk-run` |
| [密室偷吃](#密室偷吃) | `-VaultSnack` | `-ratlab-vault-snack` |
| 任务点巡览 | `-Layout` | `-ratlab-layout` |
| 报尾号 | `-PhoneRelay` | `-ratlab-phone-relay` |
| 被抱挣扎 | `-Struggle` | `-ratlab-struggle` |
| 追猎者 | `-Hunter` | `-ratlab-hunter` |
| 赌徒 · 实物三碗 | 从菜单选课 | `-ratlab-gambler` |
| 塔罗师 | 从菜单选课 | `-ratlab-tarot` |
| 布夹与治伤 | `-Traps` | `-ratlab-traps` |
| 原版电脑加法 | `-Computer` | `-ratlab-computer` |
| 同时堵住男女厕所 | `-Toilets` | `-ratlab-toilets` |
| 管道换位 | `-Tubes` | `-ratlab-tubes` |
| 扩建餐厅，从备货间开始 | `-Annex` | `-ratlab-annex` |
| 扩建房间 → 分拣间 | `-Sorting` | `-ratlab-sorting` |
| 扩建房间 → 转向备货间 | `-StorageTurn` | `-ratlab-storage-turn` |
| 扩建房间 → 转向值班室 | `-OfficeTurn` | `-ratlab-office-turn` |
| 随机拼房 | `-Branch` | `-ratlab-branch` |
| 傀儡师 · 队友 | `-Puppet` | `-ratlab-puppet` |
| 隐行者观摩 | `-Cloak` | `-ratlab-cloak` |
| 同时开两台微波炉 | `-Kitchen` | `-ratlab-kitchen` |
| 原房重组 | `-Remix` | `-ratlab-remix` |
| 原房重组 → 双环厨房 | `-DoubleLoop` | `-ratlab-doubleloop` |
| 原房重组 → 鼠道厨房 | `-MousePassage` | `-ratlab-mousepassage` |
| 办公室与储藏室对调 | `-Reorder 1` | `-ratlab-reorder 1` |
| 前厅摆位 → 前厅长桌横摆 | `-Reorder 2` | `-ratlab-reorder 2` |
| 前后组合 → 长桌横摆与后场对调 | `-Reorder 3` | `-ratlab-reorder 3` |
| 前后组合 → 长桌居中 | `-Reorder 4` | `-ratlab-reorder 4` |
| 传菜回环（试验） | `-Reorder 5` | `-ratlab-reorder 5` |
| 书柜北廊（试验） | `-Reorder 6` | `-ratlab-reorder 6` |
| 厨房南门（试验） | `-Reorder 7` | `-ratlab-reorder 7` |
| 前厅摆位 → 四桌换位 | `-Reorder 8` | `-ratlab-reorder 8` |
| 整局 · 先做电脑或咬线 | `-Reorder 9` | `-ratlab-reorder 9` |
| 整局 · 先偷戒指或咬线 | `-Reorder 10` | `-ratlab-reorder 10` |
| 双廊餐厅 | `-Reorder 11` | `-ratlab-reorder 11` |
| 三门配货间 | `-Reorder 12` | `-ratlab-reorder 12` |
| 环廊餐厅 | `-Reorder 13` | `-ratlab-reorder 13` |
| 开放厨房 | `-Reorder 16` | `-ratlab-reorder 16` |
| 失重厅 | `-Reorder 17` | `-ratlab-reorder 17` |
| 整厅异象 → 血月烛海 | `-Reorder 18` | `-ratlab-reorder 18` |
| 整厅异象 → 盗梦镜厅 | `-Reorder 20` | `-ratlab-reorder 20` |
| 整厅异象 → 沉船餐厅 | `-Reorder 21` | `-ratlab-reorder 21` |
| 整厅异象 → 打烊搬家 | `-Reorder 22` | `-ratlab-reorder 22` |
| 整厅异象 → 没画完的餐厅 | `-Reorder 23` | `-ratlab-reorder 23` |
| 指定拼房布局 | `-Template TwinLocks` | `-ratlab-template TwinLocks` |

</details>

## 练习自检

在独立测试副本中保留副屏和静音选项，传入 `-ratlab-practice -ratlab-verify -ratlab-hub-check`。下列专项分进程运行，分别检查日志里是否有异常或 `CHECK FAIL`，再确认各自出现 `HUB CHECKS COMPLETE failures=0`。普通快捷方式不会执行自检。

**指定餐厅主题**　普通主题加 `-ratlab-regular`，节日主题加 `-ratlab-holidays`，每次只选一个。不传参数时沿用游戏按日期选择的主题。两项新任务分别用两种主题各跑一次。菜单自检在首次进场和每次餐厅重载后核对实际主题及节日装饰的显示状态。醉鼠归巢按 **R** 原地重练，密室偷吃按 **R** 会重载餐厅。

85 项中，63 项按常规练习巡检，20 项按餐厅布局和开局任务巡检。「叼戒指回窝」和「密室偷吃」另验重载。「笼门装夹」已计入常规练习，另有专项核对两种救援顺序。

常规菜单自检使用虚拟键盘时，会在暂停后把记单和跟按首题对应的移动键临时改为 I。逐项核对提示、旧键无效、新键推进一题和恢复原键。日志出现 `Orders rebind skipped on a native keyboard` 表示本次没有覆盖改键。

- 加 `-ratlab-hub-featured`，从「新玩法」逐项进入八个原有练习，核对按 **R** 重练、按 **H** 定位原分类。
- 加 `-ratlab-hub-tour`，用简中和英文各查 8 类、54 行、85 项。核对 40 行直达、14 行展开，以及返回、翻页和当前项定位。逐一检查 [63 项常规练习](PracticeTourChecks.cs)的点击进入、鼠标重练和按 R 重练。[菜单检查](PracticeMenuChecks.cs)核对赌徒重摆陪练和换流派、塔罗师移远与叫回队友，以及随机放逐的重抽、切换难度和退出随机模式。[职业检查](PracticeV28Checks.cs)另查六鼠分身、警觉、幽影开笼、回声追加和交互键分析脚印。
- 加 `-ratlab-hub-lock-trap`，检查[笼门装夹](PracticeLockTrapChecks.cs)的预览与实物位置、按 T 换人、提前松手、拆夹后开锁和中夹后重试。核对两次都放出三只鼠，换课后鼠夹数量和门锁恢复。改键与中途切回厨师按[手动步骤](../../docs/playtest.md#笼门装夹)另验。
- 加 `-ratlab-hub-maps`，核对[整张餐厅 17 项和餐厅通道 3 项](PracticeMapChecks.cs)，合计 19 种布局。检查三门配货间第二行直达、环廊餐厅、开放厨房和失重厅第二页直达、整厅异象展开选图、前后组合的两种长桌摆法、换边和重开。电脑开局查扣星、得分和揭晓桌烛。换戒指开局查首卡。从戒指开局和双廊餐厅切回「四桌换位」查任务书与短清单。从四桌、配货间和环廊餐厅分别返回常规练习，查桌位、门洞、货架与通风管复原。[从出生点跑完全局](../../docs/playtest.md#两间房四张桌)另验。
- 加 `-ratlab-hub-ring`，单独检查[叼戒指回窝](PracticeRingChecks.cs)的起点与盒位、重练与换点、入窝扣星和松口后不重复计分。把厨房的戒指带到吧台松口，核对拾回提示和任务卡保留的厨房起点。另查切回报尾号与 13 站巡览。上柜跳跃与找管路线按[手动步骤](../../docs/playtest.md#叼戒指回窝)另验。
- 加 `-ratlab-hub-drunk-run`，从菜单进入[醉鼠归巢](#醉鼠归巢)，核对满醉、回窝和重练。
- 加 `-ratlab-hub-vault-snack`，从菜单进入[密室偷吃](#密室偷吃)，核对拉书、奶酪来源、吃完的位置和场景复原。

**餐厅专项**　去掉 `-ratlab-hub-check`，保留 `-ratlab-practice -ratlab-verify`，每次运行下表中的一项。普通和节日主题分别加 `-ratlab-regular`、`-ratlab-holidays`。完成标记均为 `REORDER CHECKS COMPLETE failures=0`。分段放置角色的检查不能证明玩家能从出生点连续跑完。

| 检查 | 追加参数 | 观察结果 |
| --- | --- | --- |
| [三门配货间的通路](DispatchChecks.cs) | `-ratlab-reorder 12` | 启动参数 12 对应布局 11。查三扇门的双面门牌与 Tab 地图。从办公室出发，鼠钻架底、厨师绕架，各走完三扇门再折返。另用[原版铃铛](DispatchBellChecks.cs)查货架上的按铃、半秒冷却和摆位复原。换图后核对货架与刷物点复原 |
| [环廊餐厅的通路](EastLoopChecks.cs) | `-ratlab-reorder 13` | 启动参数 13 对应布局 12。查厨师出生点、北廊与 Tab 地图。从储藏室起步，厨师绕架往返、抱鼠过两扇门，鼠钻架底、踩圆凳跳上水槽开关龙头。换图后核对通风管和水槽复原 |
| 开放厨房 | `-ratlab-reorder 16` | 启动参数 16 对应布局 13。查北门、东门、备餐岛下通路、屏风、铃铛和南巷 |
| 失重厅 | `-ratlab-reorder 17` | 启动参数 17 对应布局 15。查倒悬桌椅、翻桌掩体、木斜坡和浮空跳板 |
| [整厅异象](#整厅异象) | `-ratlab-reorder` 加 18、20、21、22 或 23，每次指定一个编号 | 依次对应场景布局 17、22、23、16、24。逐图核对标题、地图与换场清理。另见[打烊搬家](ClosingChecks.cs)的开放厨房、桌椅和斜坡检查 |
| [拆墙后有没有漏画](CullChecks.cs) | 上面任一张图的参数，再加 `-ratlab-cull-check` | 原版按旧墙决定隔壁的东西画不画。在厨师和鼠每个站得下的位置环视一圈，找出没有东西挡住却没画的原件，再换回原图对照。加 `-ratlab-preview` 存下最明显三处的对比图。去掉 `-ratlab-reorder` 只量原图，完成标记是 `CULL CHECKS COMPLETE failures=0` |
| [双廊餐厅的通路](CircuitMapChecks.cs) | `-ratlab-reorder 11` | 厨鼠往返北廊、拉书过门、走传菜间两扇门，鼠另钻厨房货架下的鼠洞。核对 Tab 地图、房名、换图和复原 |
| [双廊餐厅的结算](CircuitGoalChecks.cs) | `-ratlab-reorder 11 -ratlab-circuit-goals` | 第一台停下再开第二台不计分，两台同时运转才揭卡。戒指带出窝后单送预订牌不计分。两件同窝后再向两厕各投 4 团，查计分板个人完成 3 项、餐厅零星 |
| [办公室送戒指](DeliveryChecks.cs) | `-ratlab-reorder 10` | 叼起仍有三星，穿管进窝后剩两星，个人完成数加一。戒指划掉，电线和桌烛可见，预订牌仍隐藏。松口不重复计分 |

### 赌徒和塔罗师自检

在隔离副本保留 `-ratlab-practice -ratlab-verify`，去掉 `-ratlab-hub-check`，每次只加一项。检查日志中的异常和 `CHECK FAIL`，再核对完成标记。另加 `-ratlab-preview` 可保存画面。

| 追加参数 | 检查范围 | 完成标记 |
| --- | --- | --- |
| `-ratlab-bowls-check` | [单人实物三碗](BowlRoundChecks.cs)核对落圈后捡起奶酪会收圈并按[放空规则](../../docs/design.md#赌徒)计时，进入准备阶段才计完整冷却。按住 **D** 换边时碗保持不动，松开再按才能推碗。分别试揭碗超时、揭空、揭对后鼠逃走、实际抓住，查回场与清理 | `BOWLS CHECKS COMPLETE failures=0` |
| `-ratlab-tarot-check` | [塔罗师](TarotChecks.cs)检查笼内外自抽与代抽、被抱挣扎、持物与超距拒绝、牌面可见范围、恋人分摊、4 秒牌面、30 秒冷却和换课清理。[牌组检查](TarotDeckChecks.cs)另核对 100 个抽取值、愚者的 14 种假面和八种特殊牌。练习选牌按[练习计划](../../docs/playtest.md#开发版单人练习)逐项核对 | `TAROT CHECKS COMPLETE failures=0` |

要单查[首次死亡后的翻牌](TarotLastChecks.cs)，在 `-ratlab-tarot-check` 后加 `-ratlab-tarot-last-only`。先看法阵复活，再看持物幽灵按 **F** 直接抽到天使，或先抽到愚者、等冷却结束再按 **F** 抽到天使。确认冷却中重发无效，复活后沿用生前剩余的冷却时间。另查手中物品、新鼠位置、第二次死亡和换课清理。

要看「恋人」翻牌前后的本机开销，可在塔罗师检查上加 `-ratlab-tarot-perf`。对照 [TarotPerf](TarotPerf.cs) 的各阶段采样，`LateUpdate` 计时不含后续画布渲染。

`-ratlab-gambler` 直达单人练习，`-ratlab-bowls-check` 运行实物三碗专项。练习副本静音，推碗只核对画面和位置。语音、实际听感与跨机时序仍待联机核对。

### 傀儡师自检

在静音隔离副本保留 `-ratlab-practice -ratlab-verify`，去掉 `-ratlab-hub-check`。每次只加下表一项。加 `-ratlab-preview` 可另存画面并检查原物和替身的可见性。

| 追加参数 | 检查范围 | 完成标记 |
| --- | --- | --- |
| `-ratlab-prop-check` | [物品与碗](PropChecks.cs)。核对物品优先、转身时不会误选队友、读条时不能披物。再查穿脱、互动限制、厨师拿走原物、主动出碗与厨师或幽灵揭碗的区别。另查披着队友和鼠尸时仍能拿、吃和放下奶酪 | `PROP CHECKS COMPLETE failures=0` |
| `-ratlab-puppet-check` | 先查[队友与鼠尸](PuppetChecks.cs)的选取、持物拒绝、耗费、冷却、昏迷搬运、视角、挡抓和恢复。带替身躲碗时分别查主动退出和「揭碗 → 放碗 → 抓替身」加速刷新。最后跑上面的物品与碗检查 | `PUPPET CHECKS COMPLETE failures=0` |

隔离实测用过三角奶酪、鼠药瓶和碗，核对了脱身提示、2 秒时长和起步水平推力增加 35%。物品专项通过游戏输入系统送入 **F、E** 和右键，**G、Y、R** 直接调用对应练习动作。两项检查均在本机进行，未覆盖实体按键、所有可披物件或真人联机。

<details>
<summary>其他专项和完成标记</summary>

给练习副本添加 `-ratlab-verify` 可执行场景自检后退出。查看 `practice.log` 里的 `CHECK FAIL` 与 `CHECKS FINISHED`。附加 `-ratlab-preview` 可输出游戏自己的离屏截图。自检覆盖范围见[综合检查](RoomChecks.cs)和[厨房检查](Kitchen/KitchenChecks.cs)。只验厨房与摆位时，在 `-ratlab-verify` 后加 `-ratlab-kitchen-check`。

在隔离副本的原有启动参数后加 `-ratlab-verify -ratlab-v17-check`，联测被抱挣扎、拉扯与押送、追猎者、鼠夹、电脑、两厕和代表性摆位。正常结束时日志包含 `V17 CHECKS COMPLETE failures=0`。加 `-ratlab-preview` 可另存画面。要只验一项，保留 `-ratlab-verify`，把 `-ratlab-v17-check` 换成下表的参数。

书柜北廊专项加 `-ratlab-preview` 可在厨师和鼠实际走到办公室门外、进门右转和前厅门附近时各拍一张，并在鼠从前厅回望的同一位置另拍任务书。

| 专项 | 参数 | 正常结束标记 |
| --- | --- | --- |
| [沉船餐厅水下对照](FloodPorcelainChecks.cs)。检查实物数独的格线与字、同机位白瓷和玻璃的入水及离水效果，换图后核对原材质。画面取样用原版网格与材质，不操作联网碎片 | `-ratlab-reorder 21 -ratlab-holidays -ratlab-flood-porcelain-check -ratlab-preview` | `REORDER CHECKS COMPLETE failures=0` |
| [碗下分身](BowlDecoyChecks.cs)的 1 只真碗和 5 只假碗、相邻间距、共用冷却与加速，碰墙、到期、出碗和揭碗清理 | `-ratlab-bowl-decoy-check` | `BOWL DECOY CHECKS COMPLETE failures=0` |
| 正式分身的头脚朝向、5 只假鼠与真鼠交替转向、跳跃、独立碰撞与 3 秒时长 | `-ratlab-mirror-check` | `MIRROR CHECKS COMPLETE failures=0` |
| 三档难度的同色跳绳、连续变化的绳高、退步和回场 | `-ratlab-exile-check` | `EXILE CHECKS COMPLETE failures=0` |
| 放逐记单与跟按 | `-ratlab-orders-check` | `ORDERS CHECKS COMPLETE failures=0` |
| 单人试射的桌底通行、桌边枪线、命中补两发、奖励弹回收、掉枪与召回 | `-ratlab-duel-check` | `DUEL CHECKS COMPLETE failures=0` |
| [枪手的瞄准器圈着谁](DuelMarkChecks.cs)：圈和按下的结果一致，细柱和真实桌腿、整只被挡、两只鼠取近、笼里的鼠、落空不扣冷却，再逐格摆鼠核对 | `-ratlab-mark-check` | `MARK CHECKS COMPLETE failures=0` |
| 拍[暂离牌](AwaySignShots.cs)的截图和连续帧，并核对牌子不比本人大，存到副本目录的 `away`。连拍带声音，由 [SoundTap](SoundTap.cs) 直接录下游戏混好的声音，要配合 `-noaudio`，不经过扬声器。身体消失和回来是摆拍，不代表联机时序。加 `-ratlab-away-shots size,stills,clips` 选大小对照、截图或连拍，`-ratlab-away-spot x,z,方位角` 换地点 | `-ratlab-away-check` | `AWAY CHECKS COMPLETE failures=0` |
| 南北双厨、两处铃位和切换视角 | `-ratlab-remix-check -ratlab-remix-northsouth-only` | `REMIX CHECKS COMPLETE failures=0` |
| [长桌居中](ReorderChecks.cs)的桌位、通路、任务和复原 | `-ratlab-reorder 4` | `REORDER CHECKS COMPLETE failures=0` |
| [传菜回环](ReorderChecks.cs)的通道、任务、真炉和复原 | `-ratlab-reorder 5 -ratlab-regular` | `REORDER CHECKS COMPLETE failures=0` |
| [书柜北廊](NorthChecks.cs)的双向走路、书柜开闭、地图和复原 | `-ratlab-reorder 6 -ratlab-regular`，再换 `-ratlab-holidays` | `REORDER CHECKS COMPLETE failures=0` |
| [厨房南门](SouthChecks.cs)的通路、藏身箱、冰箱门、地图和复原 | `-ratlab-reorder 7 -ratlab-regular`，再换 `-ratlab-holidays` | `REORDER CHECKS COMPLETE failures=0` |
| [四桌换位](ReorderChecks.cs)的桌位、生成点、通路、地图和复原 | `-ratlab-reorder 8 -ratlab-regular`，再换 `-ratlab-holidays` | `REORDER CHECKS COMPLETE failures=0` |
| [整局 · 先做电脑或咬线](ReorderChecks.cs)的后场、四桌、地图和复原，专项不扣星 | `-ratlab-reorder 9 -ratlab-regular`，再换 `-ratlab-holidays` | `REORDER CHECKS COMPLETE failures=0` |
| [飞鼠](FlightPitchChecks.cs)俯冲、拉升和回场 | `-ratlab-dive-check` | `DIVE CHECKS COMPLETE failures=0` |
| [报尾号](PhoneRelayChecks.cs) | `-ratlab-phone-relay-check` | `PHONE RELAY CHECKS COMPLETE failures=0` |
| 镜像换身与镜头还原 | `-ratlab-mirror-swap-check` | `MIRROR-SWAP CHECKS COMPLETE failures=0` |
| 镜像围圈与碰撞 | `-ratlab-decoy-burst-check` | `DECOY-BURST CHECKS COMPLETE failures=0` |
| 三种分身切换、暂停清理 | `-ratlab-tricks-check` | `TRICKS CHECKS COMPLETE failures=0` |
| 被抱挣扎 | `-ratlab-struggle-check` | `STRUGGLE CHECKS COMPLETE failures=0` |
| 追猎者循迹、交互键分析、隔墙拒绝和关押加耗 | `-ratlab-hunter-check` | `HUNTER CHECKS COMPLETE failures=0` |
| [通灵师死后借尸](AfterlifeChecks.cs)与法阵复活。分别先送笼两次，复活后再送笼核对倍率从 2 倍重计，再查第二次死亡拒绝借尸 | `-ratlab-afterlife-check` | `AFTERLIFE CHECKS COMPLETE failures=0` |
| 拆夹、方向自救、Q 包扎、队友救醒和[治疗接力](CareChecks.cs)。核对两种接手顺序、进度保留与同一次伤势只判一次 | `-ratlab-traps-check` | `TRAPS CHECKS COMPLETE failures=0` |
| 推瓶提示、提前按、绿区命中、超时和松手续推 | `-ratlab-hub-check -ratlab-bottle-check` | `HUB CHECKS COMPLETE failures=0` |
| 电脑 | `-ratlab-computer-check` | `COMPUTER CHECKS COMPLETE failures=0` |
| 两厕与原版计分 | `-ratlab-toilets-check` | `TOILETS CHECKS COMPLETE failures=0` |
| 厨师押送 | `-ratlab-escort-check` | `ESCORT CHECKS COMPLETE failures=0` |
| 拉扯和押送 | `-ratlab-tug-check` | `TUG CHECKS COMPLETE failures=0` |
| 机器厨师巡逻、追鼠、报警、折返与鼠视角 | `-ratlab-sentry-check` | `SENTRY CHECKS COMPLETE failures=0` |
| 原房重组 | `-ratlab-remix-check` | `REMIX CHECKS COMPLETE failures=0` |
| 逐一摆放 384 套任务组合，巡览按物件与点位去重 | `-ratlab-layout-check` | `LAYOUT CHECKS COMPLETE failures=0` |
| 鼠道与出口复原 | `-ratlab-tubes-check` | `TUBES CHECKS COMPLETE failures=0` |
| 前两间的门缝与书柜鼠洞、五间轮换及铃位还原 | `-ratlab-annex-check` | `ANNEX CHECKS COMPLETE failures=0` |
| 捷径六处实跳按铃 | `-ratlab-sites-check` | `SITES CHECKS COMPLETE failures=0` |
| 分拣间两排货架与两侧路线 | `-ratlab-sorting-check` | `SORTING CHECKS COMPLETE failures=0` |
| 转向备货间往返 | `-ratlab-storage-turn-check` | `STORAGE-TURN CHECKS COMPLETE failures=0` |
| 转向值班室往返 | `-ratlab-office-turn-check` | `OFFICE-TURN CHECKS COMPLETE failures=0` |
| 读取原样的 Quayside 样例 | `-ratlab-drawing-check` | `DRAWING CHECKS COMPLETE failures=0` |
| 敲锅预警、监听与追加、机器厨师、隐身、搬笼 | `-ratlab-chase-check` | `CHASE CHECKS COMPLETE failures=0` |
| 拼房、走跳与交互 | `-ratlab-branch-check` | `BRANCH CHECKS COMPLETE failures=0` |
| 六种流派切换、牧羊人策反、报点与空报、红眼材质和复原、传送、死后换人和冷却交接 | `-ratlab-hunters-check` | `HUNTERS CHECKS COMPLETE failures=0` |
| [抓鼠课下药](PoisonChecks.cs)，核对拾取、取消、实际读满 0.8 秒、重复投药、重练与切课。综合验收另加 `-ratlab-poison` 可一起运行 | `-ratlab-poison-check` | `POISON CHECKS COMPLETE failures=0` |
| 任务锁与最后一星结算，核对左上角倒计时随课程说明或短清单下移 | `-ratlab-goal-lock-check` | `GOAL LOCK CHECKS COMPLETE failures=0` |
| 隐行者、飞鼠普通与冲刺滑翔、平飞下沉和四种落地、笼内百变鼠与通灵师 | `-ratlab-v13-check` | `V13 CHECKS COMPLETE failures=0` |
| 抱鼠移动与放手后恢复 | `-ratlab-skills-check` | `KITCHEN SKILLS COMPLETE failures=0` |

用 `-ratlab-struggle-check -ratlab-preview` 时，副本目录的 `hud-struggle-first.png` 和 `hud-struggle-second.png` 分别记录第一下、第二下按键后的状态。核对两次按键的挣扎提示和右下角的实际绑定、下方的半条与满条，以及格斗家左下角的累计次数。再看 `-ratlab-tug-check` 中的 `Tug side` 和 `Chef view tug`，核对侧移、偏转和放手后是否停止。

没有副屏时可用 `-batchmode --no-intro -noaudio -ratlab-silent` 运行**无窗口自检**。保留 `-ratlab-practice -ratlab-verify -ratlab-v13-check`，等待日志中的完成行。它不能用来判断鼠标操作手感或实际显示器上的画面。

</details>
