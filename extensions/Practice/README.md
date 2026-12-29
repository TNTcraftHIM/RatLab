# Rat Lab · 单人练习房

[English quick start and shortcut list](#english-quick-start)

双击独立副本根目录的 `RatLab-Practice.lnk` 启动。还没有副本时，按[本机重建](#本机重建)创建。练习房独立于联机包。联机[扩展任务池](../../docs/design.md#扩展任务池)只含双炉与双厕。厨房门留缝、两桌吹烛和电脑、保险箱、咬线、酒瓶的变体都只供单人练习。

启动后直接进入餐厅，默认 **X 魔术师**。你在笼里，队友在厨师手里。按 **F** 交换处境，按 **G** 换一个情境练。按 **J** 练换位后的救援，按 **减号** 练萨满落雷，按 **3** 试隔墙侦察。练习房用独立副本和脚本陪练，只有一个真实玩家，不创建 Steam 大厅。

## 语言和按键

**在原版游戏设置里选语言。** 练习菜单、目标和课内提示随游戏切换简体中文或英文。选繁体中文时，练习文字使用简体中文。其他未覆盖语言和语言尚未初始化时，练习文字回退到英文。原版地点名等仍由游戏翻译，已经出现的短通知可能保留原语言到结束。练习副本不保存设置，切换语言也不会重命名“课程”文件夹或快捷方式。

- **原版动作看屏幕提示。** 下文用默认键鼠举例，嘲讽键 **F** 可发动鼠职技能或挣扎，**E** 交互，**左 Shift** 冲刺或发动厨师技能，按住 **Tab** 看任务书。改键或换手柄后，提示读取当前设备实际绑定的按键。若提示该动作未绑定，换用已绑定它的设备。
- **练习专用键固定用键盘。** 普通练习按 **H** 开关含 30 项课程的菜单，按 **R** 重练。按下表中的主键盘数字、字母或标点键可直接换课。**G、T、V、Y** 的作用随课程变化。重置和传送只在练习中生效。**Alt + F4** 退出。
- **12 两桌吹烛、13 鼠药咖啡、26 吧台尾酒**要从各自的快捷方式或[启动参数](#本机重建)进入。三项都用原版任务书和交互提示，不打开 **H** 菜单。练完后退出，再开其他入口。

练习专用的中英文写在两张词表里。[practice.tsv](Text/practice.tsv) 管课程名、目标和按键提示，[lessons.tsv](Text/lessons.tsv) 管各课的进度、失败提示、陪练名字和地图标记。两表随 `RatLab.Practice.dll` 一起构建，改译文后需要重新构建。职业和救援提示还会复用[联机词表](../../docs/localization.md)。

## 选课

**想试三项单人变体，按 = 再按 Y。** 从保险箱的第一张纸开始，再按 **Y** 换到接线盒、酒瓶。按 **T** 看下一条线索或回到机关旁，按 **R** 重练，按 **=** 回到普通巡览。也可以直接双击“课程”里的 **28～30** 号快捷方式。

**想跑新路线，按 ] 再按 G。** 五种扩建房间依次轮换，按 **V** 可以换角色。按 **=** 试原餐厅摆位，**[** 试鼠道换位，**/** 进入拼房。按 **反斜杠** 读入自己画的 `Layouts/Practice.room`。操作与选点见[地图说明](../RatLab.Rooms/README.md)。

**想练欺诈师，按 1 进入正式分身。** 按 **G** 依次切到 A 镜像换身、B 六鼠分身，再回到正式分身。也可以双击“课程”里的 **34** 或 **35** 号快捷方式直达 A 或 B。

**想练被抱挣扎，按字母 O。** 看右下角的“挣扎”，按两次 **F**，观察下方进度条和厨师的侧移。**G** 切换格斗家和普通鼠，**Y** 让厨师抱起或放下。按 **V** 换到厨师视角，试着边走边修正方向。

**想追脚印，按 6，再按 V 切到追猎者。** 空手按 **左 Shift** 开始追猎。对准一枚可见脚印再按一次，看看留印的陪练现在跑到了哪里。

**想试新厨师，按 6 再按 V 切换流派。** 切到牧羊人，按 **左 Shift** 策反手里的活鼠，接手内鬼后按 **F** 报点，镜头会切回厨师看标记。命中后 3 秒内，空手按 **左 Shift** 可与内鬼换位一次。按 **G** 切回内鬼，空手按 **Y** 拿三角奶酪，再按住右键吃完，观察报点冷却缩短。再按 **V** 切到追猎者，试着沿脚印追赶。

**想试傀儡师，先按 U，再按 F。** 按 **T** 切到原版第三人称，走几步看自己的新外观，按 **G** 让厨师来抓。再按 **I** 换成尸体试一次。两课都从第一人称开始。

**想看隐行者，按 N。** 你会以侦察员的视角正对厨师。按 **G** 让他隐身，等他完全消失再按 **G** 让他显形。完全显形后须等 8 秒才能再次隐身。按 **6** 接手厨师，空手按左 Shift 隐身，完全隐身后按左 Shift 或交互键（默认 E）显形。找一段直路，在站立行走和蹲走时各试一遍，比较进出隐身与完全隐身时的起步。按 **N** 回到鼠视角。切换视角会重开练习。

| 键 | 练习 | 怎么试 |
| --- | --- | --- |
| 1 | 欺诈师 · 分身 | 空手落地按 F。G 在正式分身、A 镜像换身、B 六鼠分身之间轮换，R 重练，1 回正式分身 |
| 2 | 爆发与挣脱 | 被抱时连按 F，格斗家在同一次被抱中累计 10 次有效输入就能挣脱。R 重练，G 让厨师放手，自由时按 F 主动爆发 |
| 3 | 隔墙侦察 | 按 F 看书柜后的厨师和最近一项已揭晓的未完成任务，再按 F 收回。冲刺照常耗体。G 回书柜，T 去笼边。V 对比逆风开笼的 3 秒和原设置 4 秒 |
| 4 | 抓鼠送笼 | 瞄准鼠按 E，按 T 到笼前，再瞄准笼子按 E。G 可辅助练习 |
| 5 | 数独越狱 | 对准中央空格按 E 填 1，或按 G 补齐。重解请按 R 换一盘 |
| 6 | 厨师流派 | V 换流派，左 Shift 发动。牧羊人策反后按 G 换视角，内鬼按 Y 拿奶酪，厨师按 Y 模拟内鬼死亡并抱起另一只鼠。追猎者按 G 改笼内鼠数。这两课都能按 T 重摆目标。其他流派按 G 切换陪练跑动，T 到笼边。守望者按 Y 进入或退出诱饵演示 |
| 7 | 打烊前 60 秒 | 一分钟内关进 3 只鼠。禁用 T、G。最快成绩只保留到退出 |
| 8 | 静步躲避 | 3 秒后厨师自动敲锅。预警时可以走，随后 1.5 秒监听期间站稳。按 R 重练，持续跑动让首声命中，再试第二声定身 |
| 9 | 飞鼠爬墙与滑翔 | 空手按 T 到墙脚，按住 W 爬墙。松开方向停爬，按跳跃蹬开。按 G 到空中，下落时按住跳跃和方向滑翔，再按住 Shift 冲刺 |
| 0 | 通灵与借尸 | 空手按 F 离体。E 拿放，G 模拟抱起或放下，T 移走本体。飞回紫色轮廓旁按 F 归位，或按 Y 到队友遗体旁，再按 F 永久借尸 |
| - | 萨满 | 厨师默认抱着鼠。按 F 落雷，按 G 切换拿奶酪或抱鼠并重练 |
| = | 随机餐厅 | T 看下一处，共 13 站。G 从 384 个方案中重抽，电脑保持原位。按住 Tab 核对任务，Y 进入三项变体练习 |
| X | 魔术师 | 按 F 换位。G 轮换“笼里与手中”“手中与笼里”“普通换位”，R 重置当前情境 |
| J | 魔术师救援 | 等陪练跑到门口，按 F 换位，再回头对准笼门长按 E。10 秒内两只鼠都要在笼外 |
| K | 让两台微波炉同时运转 | 关好炉门，瞄准下旋钮按 E 开机。按 T 换炉，趁第一台还在运转时启动第二台 |
| P | 摆柜绕路实验 | 按 G 横摆或竖摆备餐柜，比较从两端绕路的距离。按 T 在厨师和老鼠视角之间切换 |
| B | 百变鼠 | 看当前能力和轮换倒计时，按 F 或跳跃试用。每 30 秒自动换一次，空档时没有技能。按提示用 G 布置陪练，R 重练 |
| U | 傀儡师·活鼠 | 旁边有一只不同毛色的队友。空手按 F 套上，走几步，再按 F 脱下。套着时按 G，让厨师抓走队友 |
| I | 傀儡师·尸体 | 旁边是一只已死亡的陪练。空手按 F 套上，按 G 让厨师抓走尸体。再按 G 放下，R 重练 |
| N | 隐行者观摩 | 按 G 让厨师隐身，按 F 试侦察，再按 G 让他显形。完全显形 8 秒后可再按 G，按 6 接手厨师 |
| O | 被抱挣扎 | 连按 F，G 切换格斗家和普通鼠，Y 让厨师抱起或放下，V 练厨师押送 |
| M | 布夹与治伤 | 厨师对准地面按右键放夹，G 让陪练踩夹。T 依次切到受伤鼠、救援队友和厨师。队友空手按住 E 一秒治伤，还能叫醒晕鼠 |
| 逗号 | 电脑运算 | 瞄准电脑上的数字键，按 E 唤醒，再逐个输入答案，瞄准回车键按 E 提交。T 回键盘，R 换一组题 |
| 句号 | 两厕投纸 | 按 G 取纸到马桶边，再按 G 松手。T 换另一边，各投 4 团 |
| 分号 | 厨房门留缝 | 对准厨房门按 E 推开小缝，按 T 换门。东、北、西门中任选两扇同时留缝 8 秒 |
| 单引号 | 厨师押送 | 从厨师视角按 G 试单次拉扯，按 T 切换连续拉扯，试着反向修正并送笼 |
| 反引号 | 原房重组 | G 换布局，T 到下一扇门，V 切换角色。鼠视角按 Y 到铃旁。另有同版联机地图可选 |
| [ | 鼠道换位 | 从鼠窝真管道出发。G 两个出口一起换，T 对准另一条管道，R 恢复开局的连接 |
| ] | 扩建餐厅 | 办公室和储藏室之间加一条捷径。G 换房间，R 重练本图，T 换门，V 换角色。前两间可用老鼠按 Y 到铃旁 |
| / | 拼房餐厅 | 按 G 换图，R 重置，T 到铃旁或水槽，V 切厨师或老鼠，Y 收起小地图，按住 Tab 临时放大 |

笼内只有通灵师和魔术师能用技能，百变鼠看当前抽到的能力。入笼会停止侦察和滑翔。原有冷却和储备会保留。被厨师抱住时可按 F 挣扎。魔术师换位可用时，按 F 优先换位。

### 1 · 比较三种分身

空手站稳后按 **F**。按 **G** 换玩法，按 **R** 在当前玩法的起点重新开始。按 **1** 随时回到正式分身。

| 玩法 | 观察什么 |
| --- | --- |
| 正式分身 | 保持第一人称，放出三对假鼠。每对一只跟你同向转，另一只反向转，一起跑跳。哪只撞墙或没路，哪只就消失。默认持续 3 秒。本人的冲刺加速度提高 35%，默认也持续 3 秒，体力照常消耗 |
| A 镜像换身 | 放出假鼠后进入第三人称。左右移动拉开距离，在 4 秒内再按一次 **F** 互换位置。只能成功一次，两边要能站稳，中间不能有墙或缺口。交换后沿用原倒计时 |
| B 六鼠分身 | 你和最多六只假鼠围成一圈。向左或向右挪一小步，就能穿过身旁的假鼠。它们像镜中的你，一起走、停、冲刺和跳跃，转身方向相反。哪只碰墙或遇到断面，哪只就消失。最长持续 4 秒 |

联机使用正式分身。A、B 仅限单人练习，使用第三人称，没有正式技能的冲刺加速和冷却。假鼠消失后恢复第一人称，可以马上再试。暂停或换课会收回练习分身。

### O · 被抱挣扎

- 右下角的挑衅键会显示“挣扎”。默认按 **F**，第一下点亮下方进度条的一半，第二下填满，随机把厨师往一侧拉。下次拉扯至少间隔 0.2 秒。
- **G** 在普通鼠和格斗家之间切换。普通鼠可以持续拉扯。格斗家技能就绪时，左下角还会累计本次被抱的有效按键，默认达到 **10 次**就能挣脱并爆发。中途被放下或重新被抓，会从头计数。
- 按 **Y** 让厨师放手或重新抱起。按 **V** 接手厨师，**G** 模拟一次拉扯，**T** 开关连续拉扯。对准笼门按 **E** 送鼠入笼。再按 **V** 切回鼠方。

### M · 布夹与治伤

1. 厨师对准地面，看原版鼠夹的半透明预览，确认夹口和朝向后按右键放下。能补饱食的食物不会触发强化鼠夹，也不挡复位。纸团等杂物仍可压响。按 **G** 让陪练踩上去。鼠夹留在触发处，厨师能看见地上的橙圈。
2. 按 **T** 接手受伤鼠。自然醒来后伤势还在。先走几步，再停下。连续走动 **0.4 秒**会发出一声原版短痛叫，两声至少间隔 **2 秒**。停步后不再叫。静音练习时看剩余距离，累计走够 **12 米**就能恢复。只有有效的水平移动计入路程。被电击或摔晕后也这样恢复。
3. 按 **R** 重练并再次布夹，按 **G** 触发。连续按两次 **T**，从厨师切到受伤鼠，再切到队友。空手对准受伤鼠，按住 **E** 一秒就能治伤。还晕着时，这一次也会叫醒队友。等队友自己醒来再治疗也可以。
4. 再按 **T** 切回厨师。夹口清空后，空手或抱鼠时都能对准原夹按右键复位。抱着鼠试一次，确认鼠还在手上，按 **E** 仍能放下。复位只影响地上的鼠夹。

### 逗号、句号 · 电脑和两厕

逗号键把你送到办公室电脑前。第一次点数字只唤醒电脑。左上角会同步显示题面和已输入的数字。找出问号代表的数，再点键盘输入。题目有加法、减法、乘法、整除和缺项加法。`x` 表示乘，`/` 表示除，除法题都能整除。输错可用退格键删一位，答错会清空输入，题目保留。

按句号键从男厕开始。按 **G** 取一团纸到马桶上沿，再按 **G** 松手，也可以自己捡纸投放。男厕和女厕各投 **4 团**，两边分别计数，随时可以按 **T** 换边。某一边达到 4/4 后再投不会消耗纸团，可以捡回来投到另一边。练习不扣星。正式对局中若抽到这项主线，两边都达到 4/4 后才扣星并计分。

### = 再按 Y · 保险箱、咬线和酒瓶

每次只练一项。**Y** 依次切换三项，**R** 重练这一项。按 **=** 返回巡览，或直接按其他课程键离开。换课时会还原原来的任务单、纸上数字、线位和推瓶时长。练习不扣星。

| 课程 | 第一次怎么试 | 再试一次 |
| --- | --- | --- |
| 28 保险箱缺位提示 | 记下厨房第一张纸上的数字和位置。按 **T** 看第二张，按住 **Tab** 看四位的总和。两张纸上相同位置只算一次。用总和减去已知三位，得到问号处的数 | 再按 **T** 到办公室保险箱，瞄准数字键按 **E** 输入四位密码。按键处也能看总和。按 **R** 换问号位置 |
| 29 咬线换位 | 从吧台接线盒门上的纸条读题。按 1 到 4 的顺序沿线找颜色，按 **T** 到电线前。逐根瞄准，核对交互提示中的线色，再按 **E** 咬断 | 再按 **T** 回看纸条。按 **R** 恢复四根线并重新分配颜色。整线和断线同色，碰撞、铜头和纸条上的顺序不变 |
| 30 酒瓶重量变化 | 在餐厅长桌边，对准瓶身按住 **E**。中途松手，再按住 **E** 接着推，看看进度有没有保留 | **T** 回到瓶旁，**R** 重新摆瓶并换一档。常速、稍慢、很慢分别需要原时长的 100%、125%、150% |

### ] · 五种扩建房间

**G** 按下表顺序换房间，第五间之后回到第一间。**T** 在办公室和储藏室的两个入口之间切换，**V** 换老鼠或厨师，**R** 从办公室侧重练同一房间。

| 房型 | 练习路线 |
| --- | --- |
| 1 备货间 | 轻跳上货架底层按铃。老鼠按 **Y** 可以到铃旁 |
| 2 值班室 | 看提示找茶几、矮柜或书桌上的铃。老鼠按 **Y** 可以到铃旁 |
| 3 分拣间 | 老鼠从两排货架下穿过。厨师绕两侧，试试在两排架子中间换道 |
| 4 转向备货间 | 沿货架绕到另一扇门，再从储藏室走回办公室 |
| 5 转向值班室 | 绕过书桌找出口，换厨师再走一遍 |

前两间在练习中临时借用原生服务铃，后三间保留原来的铃位，**Y** 不传送。联机选择“原版地图增强”只改通路，按铃练习和传送只在单人副本里提供。

**桌间隔断**由联机房主在 **F8 → 地图与房间 → 对局类型 → 原版餐厅** 下另选，默认“保留原布局”。单人按 **]** 轮换这五间房不会加隔断，**P** 练的是摆放备餐柜。隔断的洞口和路线见[地图说明](../RatLab.Rooms/README.md#桌间隔断)。

### U、I · 傀儡师

空手靠近队友或尸体，按 **F** 自动套上 0.75 米内最近的合格目标，之间不能隔墙。队友可以叼着东西。套上后，队友叼着的东西留在原地。没套上就不会掉。

练习房按默认数值结算，饱食度需高于 5%。套上扣 5 个百分点，立即开始 **20 秒冷却**。维持期间每秒额外消耗 1 个百分点，没有固定时限。随时可再按 **F** 脱下，饱食度耗尽或外层被抓也会脱下。冷却结束后才能再套，按 **R** 可以立即重练。主动脱下后退一步，就能看到两只鼠分开。活队友在被套期间跟随你的视角，仍可说话。尸体会保持死亡。

套上后，傀儡师换成目标的毛色和帽子，走路、奔跑、眨眼仍用自己的活鼠动作。即使套的是尸体，倒地姿势也要等脱下才会重新出现。按 **T** 可在第一和第三人称之间切换，第三人称下可以转动镜头。按 **R** 重练时恢复第一人称。先按 **G** 试试直接被抓，再按 **R** 重来，这次先套上再让厨师抓。再按 **G** 可让厨师放手。

### B · 百变鼠

每次只持有一种能力。首轮从可用能力中抽取，后续还可能抽到空档。使用技能、等待冷却或按 G 布置练习都不会重置轮换计时。再抽到同一能力时沿用它自己的冷却和储备。飞鼠可按 T 到墙边，通灵师离体后可用 Y 练借尸。轮换到点时如果还在离体，等离体结束再换。抽到傀儡师时，按 G 安排活队友，套上后再按 G 让厨师来抓，轮换时自动脱下。按 R 会重开整项练习。

### K、P · 备餐柜练习

按 **G** 换个方向摆放备餐柜并重练，按 **R** 保留当前摆法重练。两项练习中不能使用职业技能。正式联机中，[让两台微波炉同时运转](../../docs/design.md#让两台微波炉同时运转)由扩展任务池混入主线抽签，揭晓后显示在任务书和短清单。练习用传送、P 视角对照和备餐柜只在练习房提供。

- **K** 要让厨房和储藏室的微波炉同时关门运转。第一台已停机时，回去重新启动它。
- **P** 每次重练都从厨师视角开始。比较两种摆法，看看老鼠从哪边绕出时最晚被发现。

### X · 魔术师换位

按 **G** 轮换三个情境。每次按 **F** 前，先猜猜换完以后谁在笼里、谁被厨师抱着。

| 情境 | 你按 F 后会发生什么 |
| --- | --- |
| 笼里与手中（默认） | 你从笼里换到厨师手中，原先被抱的队友进笼 |
| 手中与笼里 | 你被抱着也能施法。你进笼，原先在笼里的队友换到厨师手中 |
| 普通换位 | 与随机合格队友互换位置。按 T 回笼边查看 |

叼着东西也能按 **F** 换位。换位成功后，双方叼着的东西留在各自原地。换位失败不掉东西。身份、技能和分数各自保留。按 **R** 重置当前情境。

### J · 魔术师救援

在 X 和 J 里，换位都不会打开笼门。成功时只扣发起者 15 个百分点饱食度，个人冷却 20 秒。要救回被你换进去的队友，得自己回头开门。

三只鼠在笼里，第四只鼠在门外来回跑。它本想来救你，按 F 后却被换进笼里。按得太早，你要多跑一段路。等得太久，厨师已经快到门边了。只有你和刚才那只陪练在时限内都出来才算成功。开门以后要留一点时间让它跑出来。

**R** 在同一路线再试，**G** 从另一侧重开。这里不能用 **T** 传送。厨师沿固定路线逼近，代表十秒时限，不会自动抓人。

### 减号 · 萨满落雷

按主键盘的 **减号**，厨师一开始抱着鼠。按 **F** 看他松手。按 **G** 改成拿奶酪并重练，再按 **F** 看奶酪掉落。再按 **G** 切回抱鼠。

全图落雷只在施法瞬间震落一次，厨师立刻就能重抓或重捡。任务声音和位置警报照常。即使厨师空手，萨满也会进入 90 秒个人冷却。

### 厨师的几个小实验

正式联机固定一名厨师。开局后从可用流派里抽至多三项，让厨师在 8 秒内选一项。练习时按 **6** 进入厨师课程，按 **V** 轮换五种流派，依次为回声者、守望者、隐行者、牧羊人和追猎者。每次切换都会重置本项。

- **回声者 · 敲锅听声**　陪练默认跑动。空手按 **左 Shift**，先预警 **1.8 秒**，再监听 **1.5 秒**。只要陪练在监听期间从地面走过，就会在第一次听见时标出位置。按 **G** 让它停下。监听结束后 **6 秒内**，空手再按 **左 Shift**。第二声预警 **0.4 秒**，停下的陪练也会被定住 **0.6 秒**。标记每次持续 **1.5 秒**。按出第二声会把原冷却延长 **5 秒**，敲空也算。按 **R** 重练，试着在预警期间按 **G** 让陪练停稳。监听期间没人走动就不能追加。
- **守望者 · 警戒**　空手按 **左 Shift** 放置机器厨师外观的稻草人。它在原地朝前观察 10 米，默认持续 10 秒。按 **G** 切换陪练跑动，按 **Y** 进入或退出诱饵演示。被看见的鼠会收到警告和倒计时，躲开视线就重置。只要同一只自由鼠连续被看见 0.6 秒，稻草人就变为红眼，保持到消失。每次放置只报警一次。厨师收到的警报指向稻草人，鼠的位置不会被标出。
- **守望者 · 折返**　走开几步，在稻草人消失前空手再按一次 **左 Shift**。读条 0.8 秒，稻草人晃动，没有额外声响。读条期间不能抓鼠，提前按下不算。落地后立即按 **E** 就能尝试抓鼠。落点被挡时折返取消。冷却从放置时开始，折返不重新计时。
- **隐行者**　空手按左 Shift 或手柄 RT，听见两声定位铃，1.2 秒后隐身。隐身不限时，能走动和观察。完全隐身后再按一次，或按原版交互键（默认 E），听见三声定位铃，1.8 秒后显形。过渡期间仍有正常脚步和心跳，完全隐身才静音。渐隐和渐显时，站立行走与蹲走的加速度降到各自原值的 **20%**。完全隐身时升到 **130%**，显形后恢复原值。趴下动作不变。过渡中不能连按。完全显形后固定冷却 **8 秒**。用交互键显形不会顺手抓鼠，等完全显形后再按一次才能抓鼠、拿物或操作机关。按 N 从鼠视角观察手电和身体，趁隐身时按 F 试侦察，确认仍能看见厨师轮廓。静音副本中看屏幕提示即可。
- **牧羊人**　开场已抱着活鼠，按 **左 Shift** 策反并放走它，练习房会自动接手这只内鬼鼠。面向目标按 **F**，镜头切回厨师，观察收到的短暂位置标记。只报告视野内无遮挡的自由鼠，没看到鼠也消耗冷却。平时能看见视野内的内鬼描边。报点命中后，厨师最多能隔墙看见内鬼 **3 秒**，这时空手按 **左 Shift** 就能与内鬼交换当前位置一次。换位成功后，内鬼叼着的东西留在原地。没换成就不会掉。也可以空手朝鼠的位置标记前进，体会加速度提高 25%。按 **G** 在厨师和内鬼之间切换，**T** 重摆目标，**R** 重练。正式联机中每人仍控制自己的角色。
- **换位后找奶酪**　接手内鬼后按 **Y** 拿三角奶酪，先别吃。面向陪练按 **F** 报点，命中后切回厨师，空手按 **左 Shift** 换位。低头看看内鬼刚才的位置，奶酪应该留在那里。
- **内鬼补位**　内鬼在笼外且双方空手时，切到厨师按 **Y**，模拟内鬼死亡并抱起另一只活鼠。此时 **G** 不会切回死鼠。笼外还须有另一只清醒的自由鼠，按 **左 Shift** 再次策反。新内鬼沿用上次报点剩余的冷却。陪练不足时按 **R** 重练。
- **内鬼偷吃**　先报一次点。按 **G** 切回内鬼，空手按 **Y** 拿三角奶酪，按住右键吃。先在读条中途松手，看看倒计时是否仍正常走。再按住右键吃完，每 10% 标称饱食度使当前报点提前 **1 秒**，这块奶酪可提前 **10 秒**。满饱食也能吃，每份只算一次，最低减到 0。报点就绪后不能预存。
- **追猎者**　等陪练在地面跑几步，再空手按 **左 Shift**。接下来 20 秒内能看到新鲜的脚印，顺着脚印的方向跑才会加速。空手对准一枚可见脚印再按 **左 Shift**，立即标出留印者此刻的位置。第 3、6 秒各再报一次，每个标记停在原地约 1.5 秒。每次追猎只能分析成功一次，没对准可以重试，隔墙不能选。追猎结束后停止报点。
  按 **G** 在笼中 0、1、2、3 只鼠之间循环，比较循迹加速和技能栏的消耗提示。普通练习中陪练不自然掉饱食。按 **T** 回起点重新瞄准跑动的陪练。两项操作都保留技能冷却。

- **笼边施法**　按 T 到笼旁，空手按 C 趴满 0.6 秒试屏息。再按左 Shift 试主技能。靠近笼子不会阻止或打断技能，主动施放主技能会结束屏息。
- **搬空笼**　用回声者、守望者或隐行者练习。空手按 **T** 到关好的空笼前，对准笼门或笼身。看到右下角“长按 E”和“搬空笼”，按住提示的交互键 0.8 秒。改键后跟随实际绑定。先试中途松手或转头，进度会取消。再次对准并按住，读条完成后按 **T** 跟到新位置，检查笼门和数独是否一起移动。搬笼冷却 60 秒。这三项按 **G** 可切换陪练跑动。

### 8 · 从鼠视角躲敲锅

1. 首声预警的 **1.8 秒**里可以移动，预警结束前停稳。等随后 **1.5 秒**的监听结束再走，厨师就无法对你追加。
2. 按 **R** 重练。这次持续跑动，等首声命中再停步。第二声只针对刚才被标记的鼠，光停步躲不开。预警 **0.4 秒**后，你会被定住 **0.6 秒**。
3. 定身期间试着转头、走路和跳跃。你能转头，不能自己走动或起跳。在空中仍会下落，身边可用的机关也能操作。正式对局里，可以抢在第二声判定前躲进容器。

### 复核鼠职效果

格斗家被抱时连按 F，默认累计 10 次有效输入挣脱。只拉扯不扣技能冷却。成功挣脱或自由时按 F 都会获得 4 秒无限体力，按住 Shift 冲刺。两招共用一次 45 秒个人冷却。

侦察员的「警觉」自动生效。厨师看见你时，屏幕靠近厨师来向的一边会微亮。绕过书柜再躲回去，观察亮边是否淡出。按 **N** 观察完全隐身的厨师，此时警觉不亮。

按 **F** 主动侦察，能隔墙看见厨师，也能看见完全隐身的厨师。已揭晓且未完成的任务中，只标出离自己最近的一项。距离按空间直线计算，包括高低差。再按 F 收回，轮廓和标记一起消失。侦察期间脚步声和语音照常播放，听到敲锅首声仍要及时停步。

试着快速开关两次。练习中有 **4 秒**储备，每次至少消耗 **1.5 秒**。第一次收回后还剩 2.5 秒，可以立刻再开。第二次收回后还剩 1 秒，要等回充到 1.5 秒才能再开。每次收回后先暂停回充 12 秒，再每 6 秒补回 1 秒。被关进笼子时侦察会中断，即使储备够也要出笼后才能再用。

飞鼠空手朝竖直墙面走就能爬升，每秒上升 1.2 个游戏单位。爬墙按原版冲刺速度消耗体力，同时冲刺也只扣一次。松开方向就停止爬升。爬墙时按跳跃蹬开，消耗 25% 体力。

按 **9** 再按 **G**，下落时按住跳跃和方向。滑翔每秒下降 0.6 个游戏单位，水平推力比普通空中移动高 25%，每秒消耗 18% 体力。再按住 **Shift**，水平推力比原版冲刺高 70%，每秒总共消耗 38% 体力。松开跳跃或耗尽体力后，剩余落差大仍会按原版规则摔晕。

通灵师有 16 秒储备，至少剩 4 秒才能离体，每次至少消耗 3 秒。身体装死时仍会被抓。距身体不超过 0.75、身体未被抱且无墙阻隔才能归位，手里物品会放下。归位后冷却 10 秒，再每 3 秒恢复 1 秒储备。耗尽倒计时还没回来，身体会死亡，你会留在当前幽灵里。

被关进笼子后也能按 F 离体。留在笼里的身体仍计入被关人数，回到本体时仍在笼内，也可以在外面借尸。正式对局中，全员被抓时会照常结算。

想试永久借尸，先按 **0**，空手按 **F** 离体，再按 **Y** 准备一具已死亡且无人控制的队友遗体。确认提示后按 **F**，原身体死亡，你在遗体处获得自己的新鼠，保留自己的技能冷却，不会夺走原主的控制权。如果活本体也在可归位范围内，会优先回本体。练习房用无人陪练模拟，无法验证另一名真人的视角和联机延迟。

## 厨房门留缝、押送与原房重组

- **英文分号**进入厨房门留缝。对准厨房门按 E 推开小缝，按 T 换门。同两扇门同时留缝满 8 秒才完成，换门重新计时，推到大开不算。按 R 重练时若已有两道缝，先关到只剩一条，再重新开另一扇。
- **英文单引号**进入厨师押送。按 G 试一次拉扯，按 T 开关连续拉扯，自己调整脚步和朝向。鼠方练习仍用 O。
- **反引号**进入原房重组。按 **T** 去下一扇门，**V** 切角色。鼠视角按 **Y** 到铃旁。联机时由房主在大厅 **F8 → 地图与房间 → 对局类型** 选择「原房重组挑战」，使用真实目标，不带练习传送。

按 **G** 轮换 A 交错厨房、B 并排厨房、C 双厨换向、D 交错库房、E 双环厨房和 F 鼠道厨房。回到 A 时更换铃位。E 的中门允许双方穿过，F 把同一开口换成低矮鼠洞。用鼠从中间穿过去，再切到厨师，试着从北侧备货间或南侧办公室截住回程。

## 桌烛与外部布局

- 用 `-CoffeeReturn` 练习咖啡机。先瞄准机器，用原版交互键倒入鼠药，留着空瓶。**G** 可试空瓶压夹，**T** 换成原版安眠药，**R** 重置。注意喝药与交付是两个动作。此变化只在这项单人练习生效。
- 用 `-Candles` 练习两桌吹烛。服务区的双人桌、长桌各吹灭一支，顺序不限。**T** 换桌型，**G** 找同类的另一支，照常用原版交互键吹灭。看任务书、短清单和剩余星数。两桌吹烛和定位按键仅供这堂练习使用。
- 用 `-LastCall` 练习吧台放酒。抬头对准酒头开阀，进度达到 80% 后，低头对准酒流喝一口就能加快进度。醉意满了再喝没有加成。只开阀不喝也能完成。**T** 回到中间酒头，**V** 切到厨师关阀或切回老鼠，**R** 重练。
- 用 `-Template TwinLocks` 或 `-Template Switchback` 从内置样例进入。也可以选 `Quayside`（码头）、`ScreenedHatch`（传菜窗）、`SplitDining`（分席厅）或 `Practice`（自制图）。要测试自制图，把[离线编辑器](../RatLab.Rooms/Editor/room-editor.html)的导出文件放到练习副本的 `Layouts/Practice.room`，按反斜杠读取。无效布局保留上一张图。**R** 重练当前地图，**G** 恢复随机生成。
- 单机练习只读本副本里的图。带朋友玩时，全员用同版六插件。房主将选好的那一份另存为联机目录下的 `BepInEx/config/RatLab/Layouts/Practice.room`，在 **F8 → 地图与房间 → 对局类型** 选「自定义地图挑战」，再将「拼房地图」设为「房主自带图」。挑战开始后，职业和任务增强会自动暂停。客机不用复制这张图。

## English quick start

Open `RatLab-Practice.lnk` in your separate solo copy. The default lesson is **X · Magician**. You start in the cage while the chef holds another rat. Press **F** to swap places. Press **G** to try another scenario or **J** to practice rescuing your teammate after the swap.

**Language.** Choose English or Simplified Chinese in the game's settings. Practice prompts use Simplified Chinese for Traditional Chinese and fall back to English for other unsupported languages or before the game sets a language. The game translates its own location names. A message already on screen may stay in its original language until it disappears. The practice copy does not save settings.

**Controls.** The examples use keyboard defaults. **F** is Taunt, **E** is Use, **Left Shift** is Sprint and **Tab** opens the task list while held. If you remap an action or switch to a controller, follow the prompt for the active device. If the action is unbound, switch to a device with a button assigned to it. Practice shortcuts still require a keyboard. In regular lessons, **H** toggles the 30-lesson menu and **R** retries the current lesson. Use **Alt + F4** to exit.

**Finding a shortcut.** To create a separate copy, use the [Windows build steps](#本机重建) with `-AllCourses`. Run the commands in PowerShell 7 from the repository root with the .NET 10 SDK installed. Set the game path to your Rat Game installation and choose a new destination outside it. The `课程` folder contains 37 shortcuts. Changing the game language leaves the folder and filenames in Chinese. Use the number at the start of a filename to find a lesson.

| File | Starts in | File | Starts in | File | Starts in |
| --- | --- | --- | --- | --- | --- |
| 00 | Free practice · Magician | 12 | Candles at two tables | 24 | Warden |
| 01 | Random restaurant | 13 | Rat poison coffee | 25 | Watch Phantom |
| 02 | Extra rooms | 14 | Two microwaves | 26 | Last call at the bar |
| 03 | Room remix | 15 | Both toilets | 27 | Shuffle tunnels |
| 04 | Double Loop | 16 | Doors ajar | 28 | Missing safe digit |
| 05 | Rat Passage | 17 | PC math | 29 | Shuffle cable positions |
| 06 | Random custom map | 18 | Struggle | 30 | Vary bottle weight |
| 07 | Quayside | 19 | Carry a rat | 31 | Sorting room |
| 08 | Twin Locks | 20 | Puppeteer · Ally | 32 | Rotated stockroom |
| 09 | Switchback | 21 | Traps & first aid | 33 | Rotated office |
| 10 | ScreenedHatch | 22 | Shepherd and Mole | 34 | A · Mirror Swap |
| 11 | SplitDining | 23 | Hunter | 35 | B · Six Decoys |

The unnumbered shortcut **自制地图** loads `Layouts/Practice.room` from your solo copy. The script starts it with a copy of Quayside. Replace that file with your own exported layout to try your map.

**1 · Live decoys** uses the multiplayer Trickster skill. Stand on the ground with empty hands and press **F**. You stay in first person. Three pairs run and jump with you. Each pair turns in opposite directions. Each decoy disappears if its path is blocked. The decoys and your 35% sprint acceleration boost both last 3 seconds by default.

**34 and 35** are solo drills in third person. Press **G** once from **1** for A or twice for B. Press **1** to return to the multiplayer skill.

- **34 · Mirror Swap** Press **F** again within 4 seconds to swap with the mirror once.
- **35 · Six Decoys** You and up to six decoys form a ring. Take a small step sideways to pass through a nearby decoy. They walk, stop, sprint and jump with you, turning the opposite way like mirror images. Each vanishes at a wall or ledge, or after 4 seconds.

**23 · Hunter** starts a Hunter lesson. Press **Left Shift** with empty hands to hunt for 20 seconds. Aim at a visible track and press again to mark the rat that left it. You can retry a miss. Each hunt allows one successful analysis. The chef sees a fixed point immediately and again after 3 and 6 seconds while hunting. Each point lasts about 1.5 seconds.

Press **8** to dodge the first pot strike. Move during the 1.8-second warning and stay still for the 1.5-second scan. If you move on the ground during the scan, the chef can strike again for 6 seconds after it ends. Press **3** to try the Scout. A screen edge glows when the chef sees you. A fully cloaked chef cannot trigger it. Press **F** to scout through walls and see a cloaked chef.

**12, 13 and 26** run separately with the game's task list and interaction prompts. Exit and open another shortcut to change lessons.

- **12** Use **T** to switch table types and **G** to try another candle. Blow out one candle on a table for two and one on the long table.
- **13** Aim at the coffee maker to pour the poison. Keep the empty bottle and press **G** to test a trap. Press **T** to switch items before serving, or **R** to retry.
- **26** Open the tap. At 80% drained, aim at the stream and drink to speed up the pour. **T** aims again, **V** switches sides and **R** retries.

**Dining divider** is a separate [multiplayer setting](../../docs/install.en.md#original-restaurant) under **F8 → Maps & Rooms** for the *Original restaurant*. It defaults to *Original layout*. Cycling through extra rooms with **]** in solo practice leaves the dining area unchanged.

The bilingual lesson menu, goals and controls come from [practice.tsv](Text/practice.tsv). [lessons.tsv](Text/lessons.tsv) supplies progress, feedback, practice names and map labels. Both are embedded in `RatLab.Practice.dll`.

## 练习自检

在隔离副本的原有启动参数后加 `-ratlab-verify -ratlab-v17-check`，联测被抱挣扎、拉扯与押送、追猎者、鼠夹、电脑、两厕和代表性摆位。正常结束时日志包含 `V17 CHECKS COMPLETE failures=0`。加 `-ratlab-preview` 可另存画面。要只验一项，保留 `-ratlab-verify`，把 `-ratlab-v17-check` 换成下表的参数。

| 专项 | 参数 | 正常结束标记 |
| --- | --- | --- |
| 正式分身的三对转向、跳跃、独立碰撞与 3 秒时长 | `-ratlab-mirror-check` | `MIRROR CHECKS COMPLETE failures=0` |
| A 镜像换身与镜头还原 | `-ratlab-mirror-swap-check` | `MIRROR-SWAP CHECKS COMPLETE failures=0` |
| B 六鼠分身与碰撞 | `-ratlab-decoy-burst-check` | `DECOY-BURST CHECKS COMPLETE failures=0` |
| A、B 与正式分身切换、暂停清理 | `-ratlab-tricks-check` | `TRICKS CHECKS COMPLETE failures=0` |
| 被抱挣扎 | `-ratlab-struggle-check` | `STRUGGLE CHECKS COMPLETE failures=0` |
| 追猎者循迹、隔墙拒绝分析和关押加耗 | `-ratlab-hunter-check` | `HUNTER CHECKS COMPLETE failures=0` |
| 鼠夹、插座电击、治伤与抱鼠复位 | `-ratlab-traps-check` | `TRAPS CHECKS COMPLETE failures=0` |
| 电脑 | `-ratlab-computer-check` | `COMPUTER CHECKS COMPLETE failures=0` |
| 三项手动入口、重练、换课和还原 | `-ratlab-variants-check` | `VARIANTS CHECKS COMPLETE failures=0` |
| 密码纸缺位、总和、九键与开箱 | `-ratlab-safe-check -ratlab-safe-sum` | `SAFE CHECKS COMPLETE failures=0` |
| 24 套线位与两条实咬路线 | `-ratlab-wiring-check -ratlab-wire-shuffle` | `WIRING CHECKS COMPLETE failures=0` |
| 酒瓶重量和长桌松手续推 | `-ratlab-wine-check -ratlab-bottle-weight -ratlab-wine-dining` | `WINE CHECKS COMPLETE failures=0` |
| 两厕与原版计分 | `-ratlab-toilets-check` | `TOILETS CHECKS COMPLETE failures=0` |
| 咖啡机与鼠药 | `-ratlab-coffee-return-check` | `COFFEE RETURN CHECKS COMPLETE failures=0` |
| 两桌吹烛 | `-ratlab-candles-check`，加 `-ratlab-long-first` 对照反向 | `CANDLES Small CHECKS COMPLETE failures=0` 或 `CANDLES Long CHECKS COMPLETE failures=0` |
| 吧台尾酒 | `-ratlab-last-call-check`，只开一个酒头，等原版放到 80% | `LAST CALL CHECKS COMPLETE failures=0` |
| 三项正式任务 | `-ratlab-service-check` | `SERVICE CHECKS COMPLETE failures=0` |
| 厨房门留缝 | `-ratlab-doors-check` | `DOORS CHECKS COMPLETE failures=0` |
| 厨师押送 | `-ratlab-escort-check` | `ESCORT CHECKS COMPLETE failures=0` |
| 拉扯和押送 | `-ratlab-tug-check` | `TUG CHECKS COMPLETE failures=0` |
| 稻草人警戒 | `-ratlab-sentry-check` | `SENTRY CHECKS COMPLETE failures=0` |
| 原房重组 | `-ratlab-remix-check` | `REMIX CHECKS COMPLETE failures=0` |
| 逐一摆放 384 套任务组合，巡览按物件与点位去重 | `-ratlab-layout-check` | `LAYOUT CHECKS COMPLETE failures=0` |
| 鼠道与出口复原 | `-ratlab-tubes-check` | `TUBES CHECKS COMPLETE failures=0` |
| 前两间的门缝与书柜鼠洞、五间轮换及铃位还原 | `-ratlab-annex-check` | `ANNEX CHECKS COMPLETE failures=0` |
| 捷径六处实跳按铃 | `-ratlab-sites-check` | `SITES CHECKS COMPLETE failures=0` |
| 分拣间两排货架与两侧路线 | `-ratlab-sorting-check` | `SORTING CHECKS COMPLETE failures=0` |
| 转向备货间往返 | `-ratlab-storage-turn-check` | `STORAGE-TURN CHECKS COMPLETE failures=0` |
| 转向值班室往返 | `-ratlab-office-turn-check` | `OFFICE-TURN CHECKS COMPLETE failures=0` |
| 读取原样的 Quayside 样例 | `-ratlab-drawing-check` | `DRAWING CHECKS COMPLETE failures=0` |
| 敲锅预警、监听与追加、稻草人、隐身、搬笼 | `-ratlab-chase-check` | `CHASE CHECKS COMPLETE failures=0` |
| 拼房、走跳与交互 | `-ratlab-branch-check` | `BRANCH CHECKS COMPLETE failures=0` |

用 `-ratlab-struggle-check -ratlab-preview` 时，副本目录的 `hud-struggle-first.png` 和 `hud-struggle-second.png` 分别记录第一下、第二下按键后的状态。核对右下角的挣扎键、下方的半条与满条，以及格斗家左下角的累计次数。再看 `-ratlab-tug-check` 中的 `Tug side` 和 `Chef view tug`，核对侧移、偏转和放手后是否停止。

## 检查五种流派切换、牧羊人和内鬼

在隔离副本原参数后加 `-ratlab-verify -ratlab-hunters-check -ratlab-preview`。先按 V 的顺序轮换五种厨师流派，核对每次切换后的角色和持物。再检查牧羊人策反、内鬼饱食、报点与两种视角，并对照中途停吃和吃完后的报点冷却。补位检查覆盖死亡后的策反资格、身份转移、报点冷却继承和重练。日志末尾应有 `HUNTERS CHECKS COMPLETE failures=0`。省略 `-ratlab-preview` 可只看日志。完整自检也包含这些检查。练习房使用一条本地连接为陪练分配不同席位，无法验证真实双端的消息延迟。

## 只检查傀儡师

在隔离副本原有启动参数后加 `-ratlab-verify -ratlab-puppet-check -ratlab-preview`。自检会核对副屏、静音、本地单人房和两种课程，再试最近目标、持物拒绝、饱食度消耗、主动脱下、厨师抓取与重练。日志末尾应有 `PUPPET CHECKS COMPLETE failures=0`，随后进程退出。完整自检也包含这些检查。

副本根目录里，`hud-puppet-live-*.png` 为活队友，`hud-puppet-corpse-*.png` 为尸体。`eyes` 和 `third` 分别是第一和第三人称实景。`before`、`wearing`、`released`、`caught` 是自检临时取景的套前、移动中、脱下和抓后画面。仅抓后诊断图临时补光，方便辨认厨师手中的鼠。活鼠另有一张 `hud-puppet-live-teammate.png`，由本机短暂接手陪练核对跟随视角。静音单机无法验证真实双端延迟和语音通话。只看日志可省略 `-ratlab-preview`。

## 只检查任务锁

在隔离副本原参数后加 `-ratlab-verify -ratlab-goal-lock-check`。本项会检查最后一星结算，单独运行并在完成后退出。检查日志中的 `GOAL LOCK CHECKS COMPLETE failures=0`。常规练习默认关闭任务锁。

## 只检查隐行者、飞鼠和笼内规则

在隔离副本的原有启动参数后加 `-ratlab-verify -ratlab-v13-check -ratlab-preview`。自检先确认副屏、静音和单人房，然后从鼠视角检查厨师隐身、侦察轮廓和手电。接手厨师后检查交互键显形不会误抓、显形后进入 8 秒冷却、切换课程恢复正常。最后比较飞鼠普通与冲刺滑翔，验证笼内百变鼠与通灵师。全程无需手动操作。日志末尾应有 `V13 CHECKS COMPLETE failures=0`，进程自动退出。

五张原始画面按顺序为 `hud-cloak-before.png`、`hud-cloak-entering.png`、`hud-cloak-hidden.png`、`hud-cloak-leaving.png`、`hud-cloak-after.png`，保存在练习副本根目录。省略 `-ratlab-preview` 则只检查行为。静音检查无法评价重脚步的实际听感和多人延迟。

## 只检查抱鼠移动

在已经隔离的练习房中，用快捷方式的原有参数加上 `-ratlab-verify -ratlab-skills-check`。副屏与静音检查通过后，脚本在同一地点对照开关加速后的抱鼠移动，检查放手后是否恢复。检查日志中应出现 `KITCHEN SKILLS COMPLETE failures=0`，随后进程自动退出。12 鼠档来自模拟名册，练习房始终只有一名本机玩家。

没有副屏时可用 `-batchmode --no-intro -noaudio -ratlab-silent` 运行**无窗口自检**。保留 `-ratlab-practice -ratlab-verify -ratlab-v13-check`，等待日志中的完成行。它不能用来判断鼠标操作手感或实际显示器上的画面。

## 本机重建

需要 Windows x64、PowerShell 7、.NET 10 SDK 与本机 Rat Game。目标为游戏目录以外的新目录，约需 1.1 GB。

~~~powershell
$env:RATLAB_GAME_DIR = 'D:\SteamLibrary\steamapps\common\rat game'
./eng/prepare.ps1
./extensions/Practice/New-PracticeRoom.ps1 -Destination 'D:\RatLab-Solo' -AllCourses
~~~

默认从 X 魔术师开始。加 `-AllCourses` 会在同一副本的“课程”文件夹生成 37 个入口，包括编号 00～35 和自制地图，共用游戏文件。只要一个入口时省略该参数。再用下表的一项指定主快捷方式的第一课。已有隔离副本也可以在快捷方式的原参数后加对应启动参数。

| 第一课 | 重建选项 | 已有副本启动参数 |
| --- | --- | --- |
| 欺诈师 A 镜像换身 | `-MirrorSwap` | `-ratlab-mirror-swap` |
| 欺诈师 B 六鼠分身 | `-DecoyBurst` | `-ratlab-decoy-burst` |
| 6 守望者 | `-Warden` | `-ratlab-warden` |
| 6 牧羊人和内鬼 | `-Shepherd` | `-ratlab-shepherd` |
| 分号 厨房门留缝 | `-Doors` | `-ratlab-doors` |
| 单引号 厨师押送 | `-Escort` | `-ratlab-escort` |
| = 随机餐厅 | `-Layout` | `-ratlab-layout` |
| O 被抱挣扎 | `-Struggle` | `-ratlab-struggle` |
| 6 追猎者 | `-Hunter` | `-ratlab-hunter` |
| M 布夹与治伤 | `-Traps` | `-ratlab-traps` |
| 逗号 电脑运算 | `-Computer` | `-ratlab-computer` |
| 句号 两厕投纸 | `-Toilets` | `-ratlab-toilets` |
| [ 鼠道换位 | `-Tubes` | `-ratlab-tubes` |
| ] 扩建餐厅，从备货间开始 | `-Annex` | `-ratlab-annex` |
| 扩建第三间 · 分拣间 | `-Sorting` | `-ratlab-sorting` |
| 扩建第四间 · 转向备货间 | `-StorageTurn` | `-ratlab-storage-turn` |
| 扩建第五间 · 转向值班室 | `-OfficeTurn` | `-ratlab-office-turn` |
| 保险箱缺位提示 | `-SafeSum` | `-ratlab-safe-sum` |
| 咬线换位 | `-WireShuffle` | `-ratlab-wire-shuffle` |
| 酒瓶重量变化 | `-BottleWeight` | `-ratlab-bottle-weight` |
| / 拼房餐厅 | `-Branch` | `-ratlab-branch` |
| U 傀儡师活鼠 | `-Puppet` | `-ratlab-puppet` |
| N 隐行者观摩 | `-Cloak` | `-ratlab-cloak` |
| K 让两台微波炉同时运转 | `-Kitchen` | `-ratlab-kitchen` |
| 反引号 原房重组 | `-Remix` | `-ratlab-remix` |
| 原房重组第五套 · 双环厨房 | `-DoubleLoop` | `-ratlab-doubleloop` |
| 原房重组第六套 · 鼠道厨房 | `-MousePassage` | `-ratlab-mousepassage` |
| 咖啡机与鼠药 | `-CoffeeReturn` | `-ratlab-coffee-return` |
| 双人桌和长桌吹烛 | `-Candles` | `-ratlab-candles` |
| 吧台尾酒 | `-LastCall` | `-ratlab-last-call` |
| 指定拼房布局 | `-Template TwinLocks` | `-ratlab-template TwinLocks` |

每次指定一个起始课程。双击副本中的 `RatLab-Practice.lnk`，默认在副屏以静音、1600 × 900 窗口运行。练习副本阻止保存设置、解锁帽子和成就，不修改 Windows 音量。请勿把练习 DLL 放进 Steam 游戏目录。

给练习副本添加 `-ratlab-verify` 可执行场景自检后退出。查看 `practice.log` 里的 `CHECK FAIL` 与 `CHECKS FINISHED`。附加 `-ratlab-preview` 可输出游戏自己的离屏截图。自检覆盖范围见[综合检查](RoomChecks.cs)和[厨房检查](Kitchen/KitchenChecks.cs)。只验厨房与摆位时，在 `-ratlab-verify` 后加 `-ratlab-kitchen-check`。
