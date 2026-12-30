# 游戏内中文写作指南

**谁在看，下一秒要做什么？** 对照[当前玩法](design.md)和[技能时序](ability-timing.md)，从这个人的视角写一句。追逐时先说能做的动作或刚发生的结果，只留影响这一步的数值。

## 把说明遮住再读

参考 [better-microcopy](https://github.com/rileycx/better-microcopy/blob/main/skills/better-microcopy/SKILL.md)，先沿实际处理代码核对谁能按、按完改了什么、没成功时还能做什么。再只看标题、当前值和能用的按钮。控件已说清的内容可以删掉，影响决定的范围、代价和时机留在操作旁。

用同一个画面只换一个条件。若正确操作随之改变，提示也该变。若两次的动作和后果都一样，可以共用一句。别为了短把“何时开始回充”写成“何时能用”，也别把收到对方的版本报告写成已验证对方安装完整。

再试一次松手、换页或换角色。上一条提示是否已经退场？没有对应动作时，删掉虚构的重试或撤销。已经清楚的句子保留。

## 角色、物件和动作怎样取名

开局报身份，场上指物件，按键旁写动作。把候选名放进队友喊话里念一遍，再和[同组角色](roles.md)并排读，检查近音、撞名和容易误会的能力，不必凑字数。

| 要区分什么 | 中文用例 | English |
| --- | --- | --- |
| 流派和放置物 | 守望者派出机器厨师 | The Warden sends out a robot chef. |
| 被动效果和显示值 | 幽影鼠 · 可见度 10% | Wisp · Visibility 10% |
| 被抱时的动作和累计进度 | 挣扎 · 挣脱 3/10 | Struggle · Escape 3/10 |
| 动作和进度 | 搬空笼 → 正在搬笼 | Move empty cage → Moving cage |

改名先查[身份词表](../src/RatLab.Advanced/Text/roles.tsv)。`style.scarecrow` 指守望者，[房规](../src/RatLab.Advanced/Text/settings.tsv)里的 `skill.scarecrow` 调「机器厨师时长（秒）」（Robot chef duration (s)）。两者不能互换。保留配置键和动作 ID。

## 先写玩家要做的决定

借用[《英雄联盟》技能说明的分层思路](https://www.leagueoflegends.com/en-us/news/dev/quick-lol-thoughts-july-17/)，把细节留给房规和手册。同一信息只在影响另一个决定时重复。

| 写在哪里 | 示例 | 取舍 |
| --- | --- | --- |
| 原生按键 | 侦察 → 结束侦察 | 按法随当前动作变。键帽已有绑定时省掉键名 |
| 技能条和小字 | 挣脱 3/10 | 格斗家技能就绪时显示同次被抱中的有效按键。下方进度条另表示双按中的第几下 |
| 紧急预警 | 快躲！机器厨师 0.5 秒后报警 | 只给被看见的鼠，显示实际剩余时间。移出视野就撤下，普通反馈让位 |
| 事件结果 | 机器厨师报警了！ | 只通知厨师，标出机器厨师所在处。别误报“已标记老鼠” |
| [任务进度](../src/RatLab.Advanced/Text/tasks.tsv) | 去女厕丢纸团 · 男 4/4 女 1/4 | 两边各需 4 团。男厕已满，提示下一趟去哪 |
| [现场警报](../src/RatLab.Advanced/Text/service-alerts.tsv) | 男厕收到纸团 · 男 4/4 女 1/4 | 同一刻，警报只说刚把纸投到了哪边 |
| [救助读条](../src/RatLab.Advanced/Text/traps.tsv) | 正在叫醒并治疗 → 正在治疗队友 | 目标在治疗中醒来，读条继续，只更新正在做的事 |
| 房规和手册 | 挣脱所需按键（次） | 格斗家默认累计 10 次有效按键才挣脱。按两次拉扯一次，不能混写成 10 次拉扯。对局提示读取本局数值 |
| [开局教学](../src/RatLab.Advanced/Text/intro.tsv) | 空手靠近队友或鼠尸，按 {0} 伪装，再按解除 | 说明谁要空手、怎么解除。按键取当前绑定，模拟键留在练习房 |

### 选项名与任务提示

“原版任务增强”和“原版地图增强”只差两个字。发开房说明时写上一级菜单，给哪一项配什么值也要说清楚。

- 想选双炉，进“职业与任务”，打开“原版任务增强”，点它的名称，再选“扩展任务池”。英文路径是 *Roles & Tasks → Vanilla Task Enhancements → More tasks*。
- 想走近路，进“地图与房间”，把“对局类型”选为“原版餐厅”，再把“原版地图增强”选为“分拣间”等房间。英文界面在 *Maps & Rooms* 里把 *Match type* 改为 *Original restaurant*，再选 *Restaurant expansion*。加房间本身不会移动服务铃。
- 想让鼠钻洞，调同页的“桌间隔断”（*Dining divider*）。英文的 *Kitchen side* 和 *Window side* 指洞口靠哪边。房主选“随机”时，大厅仍写“随机”，进场后按本局实际洞口提示。要去掉隔断，选“保留原布局”。
- 想打短局，在“地图与房间”直接选挑战。大厅提示交代这局固定两项任务、不分职业、切回餐厅沿用原设置。地图未确认时说明本局回到餐厅，不要把保留的职业预设写成开局冲突。
- 同版玩家可以各看自己的语言。预设名、选中值和提示尽量用[带键的词条](api.md#可翻译的界面)。例如任务池的“已选 2/3 项”由房主给出选择数量，英文客机就能看到 *Selected 2/3*。这两项仍须抽中才会出现在任务书里。

任务说明写成功条件，短清单写下一步。厨房微波炉已转起来时，提示“去储藏室开微波炉 1/2”（*Start the storage microwave 1/2*）。双厕投纸时两边分别计数，先满一边就提示另一边。摆位可能变化的目标从当局取地点，搬走的安眠药、录像带和密码纸只写“起点”。

[任务书](../src/RatLab.Advanced/Text/tasks.tsv)要把数量写清楚。“往男女厕马桶各丢 4 团纸”让新玩家知道一共要找 8 团。短清单可以省掉总目标，但要保留两边进度，例如“去女厕丢纸团 · 男 4/4 女 2/4”。

## 用伪装做一次对照

“被抓时交出队友”容易让人以为还要按键。给傀儡师写“厨师会抓走队友，你能脱身”，借用鼠尸时改成“厨师只会抓到鼠尸”。给队友写“你被傀儡师带走了，仍能说话”。厨师和其他鼠靠观察判断，提示不揭穿伪装。

**没能发动、主动解除和被迫结束要分开。** 确认手里有东西才说“先放下手里的东西”，原因不明就别猜距离。伪装时按键写“解除伪装”，条上显示维持成本。饱食耗尽时说明解除原因。解除后再显示剩余冷却，免得被当成伪装时长。

## 翻译和实机复核

告诉译者谁在何时读这句、参数各指什么。按[模块词表](localization.md#添加或修正翻译)整句翻译，允许调序。分别看简中和英文能否独立说明同一个动作、前提与结果。[任务提示](../src/RatLab.Advanced/Text/tasks.tsv)中的 *Blow out a candle on the long table 1/2* 指向还差的一桌。换成地点警报时要写明刚吹灭的是哪一桌。自然表达参考微软[本地化指南中的 Chinese (Simplified)](https://learn.microsoft.com/en-us/globalization/reference/microsoft-style-guides)。[同义同语境才共用词条](https://learn.microsoft.com/zh-cn/windows/apps/design/globalizing/prepare-your-app-for-localization)，游戏术语沿用本项目译名。

练习菜单和通用按键写入 [practice.tsv](../extensions/Practice/Text/practice.tsv)，各课的动作与状态写入 [lessons.tsv](../extensions/Practice/Text/lessons.tsv)。简中、英文各写完整提示。例句 `struggle.escape` 中的 `{0}` 是当前嘲讽键，`{1}` 是挣脱需要的有效按键次数。H 打开菜单、R 重练等练习专用键固定用键盘。

对照[原生 HUD](../src/RatLab.Advanced/NativeHud.cs)与[练习提示](../extensions/Practice/PracticeHud.cs)，改绑、切手柄和语言，试最长键名、最大值和缩放。看按下、取消、开门和回大厅的第一帧有无残留或截断。静音或分不清颜色时，仍应懂得何时躲、何时停。

参考 Xbox 的[文字显示](https://docs.xbox.com/build/game-principles/accessibility/xag-deep-dives/xag-101-text-display)、[多感官提示](https://docs.xbox.com/build/game-principles/accessibility/xag-deep-dives/xag-103-additional-cues)和[任务进度](https://docs.xbox.com/build/game-principles/accessibility/xag-deep-dives/xag-109-objective-clarity)建议。以上检查不能证明完整达标，也推不出统一的提示字数上限。

## 怎样判断改得更好

[Riot 的命名实践](https://2xko.riotgames.com/en-us/news/announcements/naming-is-hard/)展示了怎样在不同场景比较候选名。[Furnas 等](https://zhang.ist.psu.edu/teaching/504/readings/Furnas.pdf)发现用户自发选词差异很大。团队经验和人机交互实验都无法替本作玩家选名。

让新手只看自己的画面，先记第一次操作和队内喊话，再问“谁会被抓？”“警报标在哪里？”没注意到先看位置，读不清查字形，理解错查措辞和反馈，知道却不愿做再看玩法。按[伪装试读方案](research/game-copy.md)一次比较一处变化。没有真人对照时，只报告已核实的显示和状态。
