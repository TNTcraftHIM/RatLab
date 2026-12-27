# 如何提交改动

## 按需读取图片

照常检查画面。把原图留给交付和精度测量，给模型看压缩预览。Windows 上用 PowerShell 7 运行以下命令即可取得预览文件路径。裁剪参数依次为原图上的左边距、上边距、宽和高，单位为像素。

~~~powershell
./eng/image-preview.ps1 -Path $image
./eng/image-preview.ps1 -Path $image -Crop 40,80,480,200
~~~

[项目钩子](.codex/hooks.json)按 [Codex Hooks](https://developers.openai.com/codex/hooks/) 的 `PreToolUse` 接口，为 `view_image` 替换输入路径。以仓库为工作区且审核信任钩子后生效，CLI 可用 `/hooks` 查看。当前会话未加载钩子时，直接把上面输出的路径交给看图工具。浏览器直接返回的截图和用户上传的附件不经过此路径。

预览按内容缓存到 `.artifacts/previews`，最长边 1024 像素，单张 JPEG 不超过 160 KiB。动画只取静帧，透明图用白底。需要核对透明度、颜色或逐像素差异时在原图上测量。

## 先决定改动属于哪里

先写一句玩家能观察到的变化和一句不该改变的行为。按 [架构边界](docs/architecture.md) 选择一个模块。房主能复用原版状态和提示，就优先留在房主侧。新增职业、输入、画面或自定义网络消息进入 Advanced。新增可独立开关的实验可先放在 `extensions/`。

## 先做最小改动

优先调用原版行为，模组只写玩法差异。能从现有对象读出的事实不重复存储。只为可复现的失败或明确的规则增加分支。开发时让意外错误在发生处暴露，保留日志与最短复现步骤。避免吞掉异常、自动重试和猜测性恢复。联机输入、角色归属和存档写入仍要在边界校验。

通灵师是一个例子。游戏负责幽灵的飞行、拿放与机关交互，模组只需记住原身体、结算时间并决定能否归位。

## C# 约定

1. 一个文件放一个主要类型。类型和公开成员用 PascalCase，参数与局部变量用 camelCase，私有状态用 `_camelCase`。保留 Harmony 需要的 `__instance`、`__result`、`___field` 和原方法参数名。
2. 纯决策与计时放在各模块 `Rules/`。传入时间和随机选择函数，避免在规则里读取单例、系统时间或 Unity 物理状态。核心算法的测试应能在没有游戏的电脑上运行。
3. 补丁保持短小。入口先判执行端和模式，然后读取状态、调用规则、执行一次效果。成功才进入冷却。原版有公开可用方法时优先复用，先核对计分与成就副作用。
4. 技能资源按玩家编号记录，临时效果绑定网络对象。大厅确认与对局状态分开。切局清空旧资源，掉线或网络管理器替换时退订上一实例。
5. `OnGUI` 可能每帧执行多次，只有明确的输入才写配置。减小 `Update` 和 `FixedUpdate` 的分配量，避免逐帧全场查找、日志或广播。用真实物理子对象计算距离。
6. 对外提示使用玩家术语，写清单位与失败条件。内部命名使用游戏已有概念。注释记录取舍和时序约束，不把代码翻译一遍。
7. 缩进、编码、换行由 [.editorconfig](.editorconfig) 管理。编译警告视为错误。CI 的格式检查覆盖空白，命名和职责由审查把关。

## 一次变更的完成条件

- 增加或修改一个能复现问题的测试，包含成功和拒绝路径。计时逻辑另测阈值、跨回合和复活。命名应读得出行为结果。
- 运行下列检查。接入变动再执行 [本机验证](docs/maintenance.md)。缺少实机环境时保留待测说明。
- 改参数时核对 `guide/card.html`、`guide/data/ideas.json`、[设计手册](docs/design.md) 及变更记录。改补丁时更新 [契约清单](docs/hooks.md) 与本机检查。改传输布局时更换频道代号，并测试旧消息失效。
- 提交按同一个行为目标组织，项目内推荐 `feat:`、`fix:`、`test:`、`docs:`、`build:`。PR 写明谁安装、怎么观察、怎么撤销。
- 本地路径、构建缓存、符号、日志、反编译代码和第三方游戏文件不得入库。复现信息仅保留必要且脱敏的片段。

~~~powershell
python eng/check.py
python guide/build.py
dotnet restore tests/RatLab.Tests --locked-mode
dotnet test tests/RatLab.Tests -c Release --no-restore
dotnet format whitespace src --folder --verify-no-changes
dotnet format whitespace tests --folder --verify-no-changes
~~~

只有更新测试依赖时才用 `dotnet restore tests/RatLab.Tests --force-evaluate` 重新生成锁文件，检查差异后连同项目文件提交。
