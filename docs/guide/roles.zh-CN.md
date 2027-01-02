# 职业手册

[English](roles.md) · [手册首页](README.zh-CN.md)

下面写的都是默认按键和数值。房主能改数值，手柄的按键也不一样，以屏幕上的提示为准。

<!-- jump:start 由 guide/handbook.py 生成，要改文字去词表 -->

**老鼠** [普通鼠](#none) · [欺诈师](#trickster) · [格斗家](#fighter) · [傀儡师](#puppeteer) · [侦察员](#scout) · [飞鼠](#glider) · [百变鼠](#wildcard) · [幽影](#wisp) · [通灵师](#medium) · [萨满](#shaman) · [魔术师](#magician) · [塔罗师](#tarot)

**厨师** [循声者](#listen) · [守望者](#scarecrow) · [隐行者](#cloak) · [牧羊人](#shepherd) · [内鬼](#mole) · [追猎者](#hunter) · [枪手](#gunslinger) · [放逐者](#exile) · [赌徒](#gambler)

<!-- jump:end -->

## 老鼠

<!-- rats:start 由 guide/handbook.py 生成，要改文字去词表 -->

默认每只老鼠都有职业，分为先锋、游侠、支援三组。房主关掉全员职业后，改按开局老鼠数的 40% 自动分配，至少一只。

### <a id="none" href="#none"><img src="../../guide/roles/job.none.svg" width="56" height="56" alt="普通鼠的图标" align="absmiddle"></a>&nbsp;普通鼠

<kbd>Tab</kbd>（手柄 <kbd>Select / View</kbd>） · <kbd>E</kbd>（手柄 <kbd>X / □</kbd>）

按住 <kbd>Tab</kbd> 查看任务，按 <kbd>E</kbd> 和物品互动。

- **被抓后** · 被抱时连按两次 <kbd>F</kbd>（手柄 <kbd>方向键右</kbd>）拉扯一次，能把厨师拽偏。进笼后多数技能停用，被厨师送进笼才会饿得更快。开发版联机启用「职业对抗」后，每次普通拉扯有 0.1% 的机会让厨师松手。只有你在屏幕正中看到「厨师手滑了，快跑！」，落地就能再被抓。笼门关好后，看到「碰运气钻缝」就按住 <kbd>E</kbd>（手柄 <kbd>X / □</kbd>）。中央读条从「正在钻缝……（第 1 次）」开始计次，每满 5 秒试一次，每次成功率 0.05%。成功时你在屏幕正中看到「钻出来了，快跑！」，其他鼠和幽灵在右上角看到谁钻出了笼子。
- **怎么对付** · 抱住就往笼子走。留意任务的响声，守住来救援的老鼠。

### <a id="trickster" href="#trickster"><img src="../../guide/roles/job.trickster.svg" width="56" height="56" alt="欺诈师的图标" align="absmiddle"></a>&nbsp;欺诈师

先锋 · <kbd>F</kbd>（手柄 <kbd>方向键右</kbd>） · 冷却 30 秒

空手按 <kbd>F</kbd> 放出最多 5 只假鼠，躲在碗下就放假碗。<br>放完冲刺更快，趁乱跑。你离开真碗，假碗就消失。

- **被抓后** · 被抱住时，假鼠马上全部消失。
- **怎么对付** · 听脚步认真身。撞墙或踩空的假鼠会先消失。

### <a id="fighter" href="#fighter"><img src="../../guide/roles/job.fighter.svg" width="56" height="56" alt="格斗家的图标" align="absmiddle"></a>&nbsp;格斗家

先锋 · <kbd>F</kbd>（手柄 <kbd>方向键右</kbd>） · 冷却 45 秒

按 <kbd>F</kbd> 爆发，4 秒内冲刺不费体力。<br>被抱住时连按 <kbd>F</kbd>，按满 8 下就挣脱，厨师会晕一下。

- **怎么对付** · 它用技能挣脱后，你有 1.25 秒不能抓鼠。挣脱技能冷却 45 秒，期间它仍能普通挣扎。

### <a id="puppeteer" href="#puppeteer"><img src="../../guide/roles/job.puppeteer.svg" width="56" height="56" alt="傀儡师的图标" align="absmiddle"></a>&nbsp;傀儡师

先锋 · <kbd>F</kbd>（手柄 <kbd>方向键右</kbd>） · 冷却 20 秒 · 发动扣 5% 饱食度，之后每秒 1%。开发版（未发布）中，贴近活队友或鼠尸，对准无遮挡的鼠身。两鼠中心相距不超过 0.25 米。目标失效就取消，不会改选别的鼠。

空手瞄准物品按 <kbd>F</kbd> 伪装。扮成队友或鼠尸要贴近瞄准。<br>厨师抓走替身、拿走你披的东西或掀开碗时，你会加速逃跑。

- **被抓后** · 伪装时厨师只抓走替身或原物，你趁机逃开；没伪装时和普通鼠一样。
- **怎么对付** · 看见会跑的东西就伸手拿。替身被抓走后它会加速，真身就在旁边，接着追。

### <a id="scout" href="#scout"><img src="../../guide/roles/job.scout.svg" width="56" height="56" alt="侦察员的图标" align="absmiddle"></a>&nbsp;侦察员

游侠 · <kbd>F</kbd>（手柄 <kbd>方向键右</kbd>） · 储备 4 秒

按 <kbd>F</kbd> 看穿墙壁，找到厨师和最近的任务。再按一次收起。<br>厨师看见你时，屏幕朝他的那一侧会亮。他完全隐身时不亮。

- **被抓后** · 被抱住或进笼，侦察立刻中断。
- **怎么对付** · 它每次只能看几秒，等它收起来再绕过去。机器厨师不会出现在侦察里。

### <a id="glider" href="#glider"><img src="../../guide/roles/job.glider.svg" width="56" height="56" alt="飞鼠的图标" align="absmiddle"></a>&nbsp;飞鼠

游侠 · <kbd>空格</kbd>（手柄 <kbd>A / ×</kbd>） · 滑翔每秒耗 18% 体力，蹬墙一次 25%

空手下落时按住 <kbd>空格</kbd> 滑翔，低头加速，抬头爬高。<br>朝墙走能爬墙，按 <kbd>空格</kbd> 蹬开接着飞。

- **怎么对付** · 体力用完它就得落地，去落点等。从高处掉下来还会摔晕。

### <a id="wildcard" href="#wildcard"><img src="../../guide/roles/job.wildcard.svg" width="56" height="56" alt="百变鼠的图标" align="absmiddle"></a>&nbsp;百变鼠

游侠 · 按键看当前技能

每 30 秒换一招，有时会轮空。

- **被抓后** · 只有正好抽到通灵师、魔术师或塔罗师时，进笼后还能用技能。
- **怎么对付** · 先认出它现在是哪种，再按那个职业对付。轮空的时候它就是普通鼠。

### <a id="wisp" href="#wisp"><img src="../../guide/roles/job.wisp.svg" width="56" height="56" alt="幽影的图标" align="absmiddle"></a>&nbsp;幽影

游侠 · <kbd>C</kbd>（手柄 <kbd>L3</kbd>） · 没有冷却，静步只有走路一半快。开发版（待发布）会在按键栏的空位提示「静步」或「退出静步」。

走得越慢身形越淡，站住不动最淡。按 <kbd>C</kbd> 静步，没有脚步声。<br>读条越久越显眼，叼着的东西藏不住。

- **被抓后** · 被抱住或进笼后不再变淡。
- **怎么对付** · 盯住飘动的物品和淡影，它一跑就会现形；守在笼子或伤鼠旁，读条时最容易看清。

### <a id="medium" href="#medium"><img src="../../guide/roles/job.medium.svg" width="56" height="56" alt="通灵师的图标" align="absmiddle"></a>&nbsp;通灵师

支援 · <kbd>F</kbd>（手柄 <kbd>方向键右</kbd>） · 储备 16 秒

空手按 <kbd>F</kbd> 灵魂离体，飞回紫色的原身再按一次归位。<br>靠近青绿色的鼠尸按 <kbd>F</kbd>，就换成那具身体，原来的会死。

- **被抓后** · 在笼里也能离体，归位后人还在笼里。被抱住时不能离体。
- **怎么对付** · 它离体时身体留在原地，直接抱走关进笼。

### <a id="shaman" href="#shaman"><img src="../../guide/roles/job.shaman.svg" width="56" height="56" alt="萨满的图标" align="absmiddle"></a>&nbsp;萨满

支援 · <kbd>F</kbd>（手柄 <kbd>方向键右</kbd>） · 冷却 90 秒

按 <kbd>F</kbd> 落雷，厨师当场松手，多远都行。<br>厨师松手后晕 1 秒，叫队友快跑。晕倒的鼠也会被叫醒。

- **被抓后** · 被抱住或进笼时都不能落雷。
- **怎么对付** · 等能动了马上再抓，下一道雷要等很久。先把它关进笼，队友就没了依靠。

### <a id="magician" href="#magician"><img src="../../guide/roles/job.magician.svg" width="56" height="56" alt="魔术师的图标" align="absmiddle"></a>&nbsp;魔术师

支援 · <kbd>F</kbd>（手柄 <kbd>方向键右</kbd>） · 冷却 20 秒

按 <kbd>F</kbd> 和随机一名队友换位，花 15% 饱食度。<br>被抱住或关在笼里也能换，队友会替你留在那儿。

- **怎么对付** · 它换走后，你手里是另一只老鼠，照样送笼。没有队友可换时，它只能挣扎。

### <a id="tarot" href="#tarot"><img src="../../guide/roles/job.tarot.svg" width="56" height="56" alt="塔罗师的图标" align="absmiddle"></a>&nbsp;塔罗师

支援 · <kbd>F</kbd>（手柄 <kbd>方向键右</kbd>） · 抽牌冷却默认 30 秒。开发版（未发布）中，两鼠中心相距不超过 0.25 米，准星对准无遮挡的队友鼠身才能代抽。离得更远就给自己抽。

空手按 <kbd>F</kbd> 给自己抽牌。贴近并对准队友，替它抽。笼里也能抽。<br>第一次死后还能抽牌自救。抽到天使就复活，没抽中等冷却后再试。

- **被抓后** · 首次死亡后，能控制幽灵就可立即按 <kbd>F</kbd>（手柄 <kbd>方向键右</kbd>）翻牌。每次沿用房主设的天使概率。抽到愚者，等抽牌冷却结束再试，直到复活或结算。第二次死亡后不能自救。
- **怎么对付** · 它也会抽到坏牌。高塔把一只老鼠的位置告诉你，恶魔把一只老鼠送到你身边。

<!-- rats:end -->

## 厨师

**[厨师可破坏进度](../install.md#破坏进度)** 默认开启。空手对准铃铛、抽纸架或电脑，看到「破坏进度」后按住 <kbd>E</kbd> 1 秒，破坏成功时机关会响一声。关水龙头或酒龙头时，任务进度会自动破坏掉一截。

<!-- chefs:start 由 guide/handbook.py 生成，要改文字去词表 -->

开局最多给 3 种流派选一种。未另标冷却的默认 30 秒，开局鼠数从 7 到 13 只时逐只缩短。

另外，每个厨师都能做这件事。

- **厨师可搬空笼** · 空手对准关好的空笼，按住 <kbd>E</kbd>（手柄 <kbd>X / □</kbd>），笼子会随机搬到另一处。冷却 60 秒。

### <a id="listen" href="#listen"><img src="../../guide/roles/style.listen.svg" width="56" height="56" alt="循声者的图标" align="absmiddle"></a>&nbsp;循声者

<kbd>左 Shift</kbd>（手柄 <kbd>RT / R2</kbd>） · 敲出第二声，冷却多 5 秒

空手按 <kbd>左 Shift</kbd> 敲锅。锅响过后，谁在地上走动就会暴露。<br>听见脚步后可以再敲一次，把听见的鼠定在原地。

- **怎么对付** · 听到锅声就停下，等监听结束再走。已经被听见的话，赶在第二声前躲进碗里或钻进管道。

### <a id="scarecrow" href="#scarecrow"><img src="../../guide/roles/style.scarecrow.svg" width="56" height="56" alt="守望者的图标" align="absmiddle"></a>&nbsp;守望者

<kbd>左 Shift</kbd>（手柄 <kbd>RT / R2</kbd>） · <kbd>E</kbd>（手柄 <kbd>X / □</kbd>）

空手按 <kbd>左 Shift</kbd> 派出机器厨师，它抓住鼠就报警。<br>走过去按 <kbd>E</kbd> 接手，或再按 <kbd>左 Shift</kbd> 直接传到它身边。

- **怎么对付** · 它看见鼠就追，追到伸手够得着才抓住。看到「快躲！机器厨师在追你」就躲到墙后。被抓后可以等它到时松手，或让萨满落雷救你。

### <a id="cloak" href="#cloak"><img src="../../guide/roles/style.cloak.svg" width="56" height="56" alt="隐行者的图标" align="absmiddle"></a>&nbsp;隐行者

<kbd>左 Shift</kbd>（手柄 <kbd>RT / R2</kbd>） · <kbd>E</kbd>（手柄 <kbd>X / □</kbd>） · 现身后冷却 8 秒

空手按 <kbd>左 Shift</kbd> 隐身。再按一次或按 <kbd>E</kbd> 现身。<br>完全隐身后，鼠听不见你的脚步和心跳。要现身才能抓鼠。

- **怎么对付** · 听到现身的铃声就换方向，厨师要完全现身才能抓。侦察员开着侦察能看见隐身的厨师。

### <a id="shepherd" href="#shepherd"><img src="../../guide/roles/style.shepherd.svg" width="56" height="56" alt="牧羊人的图标" align="absmiddle"></a>&nbsp;牧羊人

<kbd>左 Shift</kbd>（手柄 <kbd>RT / R2</kbd>） · 开局至少 3 只老鼠才会出现 · 策反没有冷却，但场上得有另一只能自由行动的鼠。开发版（未发布）中，内鬼死亡或掉线后才能换人。它没看到鼠时会报自己的位置，两种报点的提示相同。落地不再扣饱食度。

抱住醒着的鼠按 <kbd>左 Shift</kbd>，把它策反成内鬼。<br>内鬼报点后，马上按 <kbd>左 Shift</kbd> 传到最近的报点旁。不能带着鼠传。

- **怎么对付** · 内鬼报点后，厨师有 3 秒能传到标记附近。赶紧离开原位。换了新的内鬼，前一只就回到你们这边。

### <a id="mole" href="#mole"><img src="../../guide/roles/job.mole.svg" width="56" height="56" alt="内鬼的图标" align="absmiddle"></a>&nbsp;内鬼

<kbd>F</kbd>（手柄 <kbd>方向键右</kbd>） · 开发版（未发布）中，饱食度至少 50% 才能报点。按下就报，立即扣 50 个百分点，报空也一样。报点冷却默认 45 秒，按开局鼠数缩短。进食只恢复饱食度，不缩短报点冷却。你看不到任务清单、进度和任务高亮，仍能看到公共消息和地图。

你和厨师同队。按 <kbd>F</kbd> 报点花 50% 饱食度，报完眼睛发红。<br>报出眼前的鼠，没看到就报自己的位置。

- **被抓后** · 关在笼里不能报点。死亡和复活都不重置冷却。换人前复活，你仍是内鬼。牧羊人换人后，你恢复原职，接替你的鼠继承剩余冷却。
- **怎么对付** · 只有内鬼和牧羊人看得见标记。留意红眼，报点后会亮到传送时限结束，默认 3 秒。赶紧离开原位，也别挨着它。

### <a id="hunter" href="#hunter"><img src="../../guide/roles/style.hunter.svg" width="56" height="56" alt="追猎者的图标" align="absmiddle"></a>&nbsp;追猎者

<kbd>左 Shift</kbd>（手柄 <kbd>RT / R2</kbd>） · <kbd>E</kbd>（手柄 <kbd>X / □</kbd>）

空手按 <kbd>左 Shift</kbd> 追猎 20 秒，踩着脚印跑得更快。<br>靠近脚印按 <kbd>E</kbd>，那只鼠的位置会报三次。

- **怎么对付** · 跳起来或钻鼠洞，脚印就断了。先去开笼，笼里的老鼠越少，这个厨师越弱。

### <a id="gunslinger" href="#gunslinger"><img src="../../guide/roles/style.gunslinger.svg" width="56" height="56" alt="枪手的图标" align="absmiddle"></a>&nbsp;枪手

<kbd>左 Shift</kbd>（手柄 <kbd>RT / R2</kbd>） · <kbd>鼠标左键</kbd>（手柄 <kbd>Y / △</kbd>） · 召回枪另算，冷却 90 秒。开发版（未发布）中，可以主动召回幽灵手里的枪。活鼠叼着时不能召回。

空手按 <kbd>左 Shift</kbd> 召回枪。持枪按住 <kbd>左 Shift</kbd> 瞄准，套住鼠松开决斗。<br>决斗里按 <kbd>鼠标左键</kbd> 开枪。打中赢子弹，全打空或超时就掉枪、眩晕。

- **怎么对付** · 别停下，钻长桌底、绕木桶和箱子拖到厨师打空或超时。

### <a id="exile" href="#exile"><img src="../../guide/roles/style.exile.svg" width="56" height="56" alt="放逐者的图标" align="absmiddle"></a>&nbsp;放逐者

<kbd>左 Shift</kbd>（手柄 <kbd>RT / R2</kbd>）

空手按住 <kbd>左 Shift</kbd> 瞄准，松开放光圈，沾到的鼠去闯关。<br>圈里没踩到鼠，或者它没通关，你的冷却减半。

- **怎么对付** · 失误越少，回来时越不饿。通关就不会暴露回场的位置。

### <a id="gambler" href="#gambler"><img src="../../guide/roles/style.gambler.svg" width="56" height="56" alt="赌徒的图标" align="absmiddle"></a>&nbsp;赌徒

<kbd>左 Shift</kbd>（手柄 <kbd>RT / R2</kbd>） · <kbd>E</kbd>（手柄 <kbd>X / □</kbd>） · 只预览不进冷却。进厨房后按完整冷却计时，默认 30 秒。开发版（未发布）中，空圈或放圈后被打断，收圈后等本局猜碗冷却的 1/6，默认 5 秒。

空手按住 <kbd>左 Shift</kbd> 看范围，松开放圈。圈灭时抽 6 米内一只鼠。<br>6 秒内走近一只碗按 <kbd>E</kbd> 揭开，猜中后再按一次抓住它。

- **怎么对付** · 看到「快躲！」说明你可能被抽到。跑出圈或找掩护。被选中后，挪碗会暴露位置。可以开口骗厨师，碗一揭开就跑。

<!-- chefs:end -->

更细的规则和边界情况见[玩法与平衡手册](../design.md)。
