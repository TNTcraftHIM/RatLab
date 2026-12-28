# 游戏内中文写作指南

**谁在看，下一秒要做什么？** 对照[当前玩法](design.md)和[技能时序](ability-timing.md)，从这个人的视角写一句。追逐时先说能做的动作或刚发生的结果，只留影响这一步的数值。

## 角色、物件和动作怎样取名

开局报身份，场上指物件，按键旁写动作。把候选名放进队友喊话里念一遍，再和[同组角色](roles.md)并排读，检查近音、撞名和容易误会的能力，不必凑字数。

| 要区分什么 | 中文用例 | English |
| --- | --- | --- |
| 流派和放置物 | 守望者放置稻草人 | The Warden places a scarecrow. |
| 被抱时的两种动作 | 大力士 · 拉扯 / 格斗家 · 挣脱 | Strongman · Tug / Brawler · Break free |
| 动作和进度 | 搬空笼 → 正在搬笼 | Move empty cage → Moving cage |

改名先查[身份词表](../src/RatLab.Advanced/Text/roles.tsv)。`style.scarecrow` 指人，[房规](../src/RatLab.Advanced/Text/settings.tsv)里的 `skill.scarecrow` 调“稻草人时长”（Scarecrow time）。用流派名拼接会误写成“守望者时长”。回声者的技能仍叫“敲锅听声”。保留配置键和动作 ID。

## 先写玩家要做的决定

借用[《英雄联盟》技能说明的分层思路](https://www.leagueoflegends.com/en-us/news/dev/quick-lol-thoughts-july-17/)，把细节留给房规和手册。同一信息只在影响另一个决定时重复。

| 写在哪里 | 示例 | 取舍 |
| --- | --- | --- |
| 原生按键 | 按住瞄准 → 松开投掷 | 按法随当前动作变。键帽已有绑定时省掉键名 |
| 技能条和小字 | 力量 30/100 · 连按拉扯厨师，每次消耗 5 点力量 | 写明单次代价。拉扯不受冲锋冷却限制，也不会让厨师松手 |
| 紧急预警 | 快躲开，稻草人要报警了！ | 只给被看见的鼠，配报警倒计时。移出视野就撤下，普通反馈让位 |
| 事件结果 | 稻草人报警了！ | 只通知厨师，标出稻草人所在处。别误报“已标记老鼠” |
| [任务进度](../src/RatLab.Advanced/Text/bonus.tsv) | 两厕都堵 1/2 · 还差女厕，往马桶里丢一团纸 | 数字说明进度，文字指出还缺哪一边 |
| 房规和手册 | 拉扯耗能 · 每次拉扯默认消耗 5 点力量 | 选项便于查找，说明写清对象、单位和条件。对局提示读本局数值 |
| 练习 | 靠近队友，按 {0} 伪装 | 按键取当前绑定。一步只教眼前的动作，模拟键留在练习房 |

## 用伪装做一次对照

“被抓时交出队友”容易让人以为还要按键。给傀儡师写“厨师会抓走队友，你能脱身”，借用鼠尸时改成“厨师只会抓到鼠尸”。给队友写“你被傀儡师带走了，仍能说话”。厨师和其他鼠靠观察判断，提示不揭穿伪装。

**没能发动、主动解除和被迫结束要分开。** 确认手里有东西才说“先放下手里的东西”，原因不明就别猜距离。伪装时按键写“解除伪装”，条上显示维持成本。饱食耗尽时说明解除原因。解除后再显示剩余冷却，免得被当成伪装时长。

## 翻译和实机复核

告诉译者谁在何时读这句、参数各指什么。按[模块词表](localization.md)整句翻译，允许调序。[投掷提示](../src/RatLab.Advanced/Text/hud.tsv)用 *Hold to aim* 和 *Release to throw*，省掉 *Release* 就丢了出手时机。自然表达参考微软[本地化指南中的 Chinese (Simplified)](https://learn.microsoft.com/en-us/globalization/reference/microsoft-style-guides)。[同义同语境才共用词条](https://learn.microsoft.com/zh-cn/windows/apps/design/globalizing/prepare-your-app-for-localization)，游戏术语沿用本项目译名。

对照[原生 HUD](../src/RatLab.Advanced/NativeHud.cs)与[练习提示](../extensions/Practice/PracticeHud.cs)，改绑、切手柄和语言，试最长键名、最大值和缩放。看按下、取消、开门和回大厅的第一帧有无残留或截断。静音或分不清颜色时，仍应懂得何时躲、何时停。

参考 Xbox 的[文字显示](https://docs.xbox.com/build/game-principles/accessibility/xag-deep-dives/xag-101-text-display)、[多感官提示](https://docs.xbox.com/build/game-principles/accessibility/xag-deep-dives/xag-103-additional-cues)和[任务进度](https://docs.xbox.com/build/game-principles/accessibility/xag-deep-dives/xag-109-objective-clarity)建议。以上检查不能证明完整达标，也推不出统一的提示字数上限。

## 怎样判断改得更好

[Riot 的命名实践](https://2xko.riotgames.com/en-us/news/announcements/naming-is-hard/)展示了怎样在不同场景比较候选名。[Furnas 等](https://zhang.ist.psu.edu/teaching/504/readings/Furnas.pdf)发现用户自发选词差异很大。团队经验和人机交互实验都无法替本作玩家选名。

让新手只看自己的画面，先记第一次操作和队内喊话，再问“谁会被抓？”“警报标在哪里？”没注意到先看位置，读不清查字形，理解错查措辞和反馈，知道却不愿做再看玩法。按[伪装试读方案](research/game-copy.md)一次比较一处变化。没有真人对照时，只报告已核实的显示和状态。
