# 极简模式（Minimal Mode）— 实现评估与交互视觉稿 v1

> 状态：**已按 v1 实现（2026-12-25）**。原型与静态稿保留作为验收基线；实现记录见 §10。
> 原型：[minimal-mode-v1.html](minimal-mode-v1.html)（可切换浅色 / 暖色 / 暗色、中英文和 6 个状态，可点击并配合键盘操作）
> 静态稿：[入口](minimal-mode-v1-entry.webp) · [极简开启（暖色）](minimal-mode-v1-on.webp) · [首次退出提示](minimal-mode-v1-hint.webp) · [极简中的右键菜单](minimal-mode-v1-menu.webp) · [设置里的开关](minimal-mode-v1-settings.webp) · [浅色入口](minimal-mode-v1-light.webp) · [暗色提示](minimal-mode-v1-dark.webp) · [英文右键](minimal-mode-v1-menu-en.webp)
> 基线：设计基于 `main`（`7480626`）。用户确认“按这版实现”后已落代码；实现范围与验证记录见 §10。

## 1. 结论

**极简模式可以做，而且不需要改图像管线或重构主窗口。** 现有主窗口已经把文件夹/文件 chip、窗口按钮、底部 dock、翻页箭头和面板做成独立浮层，`ShowChrome` / `RefreshChromeVisibility` / `_chromeTimer` 已经有一套显示与自动隐藏机制；全屏也已经通过 `IsFullscreen` 隐藏顶部 chip 和窗口按钮。

真正新增的只有三件事：

1. 一个独立的“极简”状态（不能直接复用 `_chromeVisible`，因为鼠标每动一次 `OnWindowPointerMoved` 都会调用 `ShowChrome()`，而且 `WindowChip` 目前不跟随 `_chromeVisible` 隐藏）。
2. 与现有模式、快捷键和设置页的边界规则。
3. **隐藏系统级窗口边框**的窗口处理；这是唯一可能明显增加工期和平台差异的部分（见 §7）。

本稿推荐把它定义为：

> **极简模式 = 单图窗口态下，把常驻界面 chrome 全部收起，只留下图像与画布；不改变窗口位置、大小、图像尺寸或缩放。**

它不是全屏：不切 `WindowState.FullScreen`，不改变显示器，窗口仍可移动、调整大小和最大化。

## 2. 从截图拆解“隐藏什么”

用户截图里的四个红框，正好对应单图窗口的全部常驻 chrome：

| 截图红框 | 实际元素 | 极简开启后 |
| --- | --- | --- |
| 左上 | 文件夹 chip / 无文件夹时的品牌 chip | 隐藏 |
| 顶部居中 | 文件 chip（文件名、元数据、页码） | 隐藏 |
| 右上 | 窗口按钮胶囊（主题、最小化、最大化、关闭） | 隐藏 |
| 底部居中 | 底部 dock（缩放、适应、旋转、信息、胶片条、双画布、幻灯片、编辑、全屏、设置） | 隐藏 |
| 文字里的“窗口边框” | Windows 原生细边框 / macOS Linux 原生标题栏与外框 | 隐藏，改成无边框窗口 |
| 不在红框里但同属常驻 chrome | 左右上一张/下一张箭头、全屏提示 `Esc` hint | 一并隐藏 |

仍然保留（都是“按需出现或表达当前内容”的东西，不是常驻 chrome）：

- 图像、画布背景、EXIF 方向、缩放与平移。
- 空文件夹卡片、损坏/格式不支持的错误卡、加载指示、拖放提示、保存/复制/删除成功的临时 toast。
- 右键菜单；设置、快捷键、删除确认、导出等对话窗口。
- 进入极简时如果信息面板 / 胶片条 / 分析抽屉是打开的，会先收起；退出时不自动恢复。
- 退出提示只显示一次、2.4 秒后消失；之后鼠标移动、鼠标停在边缘都不再唤出任何 chrome。

## 3. 本稿默认决策

| 决策 | 本稿默认 | 理由 |
| --- | --- | --- |
| 作用范围 | 单图窗口态；不适用于全屏、幻灯片、双画布、编辑 / 裁剪 | 这些模式有各自的界面和快捷键，先互斥可以避免两套 chrome 叠加 |
| 开关入口 | ① 底部 dock 新增 `IconMinimal` 按钮；② 右键菜单“极简模式 / 退出极简模式”（快捷键 `M`）；③ `M`；④ 设置 → 查看里的 `极简模式` ToggleSwitch | 同时照顾鼠标发现、键盘快速切换和设置页里的明确开关 |
| 快捷键 | `M` 切换；`Esc` 退出 | `M` 目前没有被占用；`Esc` 沿用现有退出栈，但只在普通单图状态下退出极简 |
| 默认值 | 关闭 | 不改变已有用户的第一印象 |
| 记忆 | `AppSettings.MinimalMode`，默认 `false`，开启后写入并在下次启动恢复 | 让设置页的开关和 dock / 右键 / `M` 始终是同一个状态；启动恢复时显示一次退出提示，不会“找不到出口” |
| 隐藏范围 | 顶部信息条、窗口按钮、底部 dock、左右箭头、全屏提示、信息 / 胶片条 / 分析面板、原生窗口边框和阴影 | 对应用户红框与“极简”的语义 |
| 原生窗口边框 | 隐藏：Windows 切无边框，保留 8 px 边缘 resize 热区与顶部 42 px 透明拖动带；macOS / Linux 做同等验证 | 这是文字里明确要求的；但也是主要风险，见 §7 |
| 画布尺寸 / 缩放 | 进入 / 退出都不改变：`CanvasBorder.Padding` 仍是 56 / 42 / 56 / 58，图片不会跳大或跳小 | 避免切换时画面跳动，适合来回比较；如果希望更大画面可改，见 §8 |
| 退出入口 | `M`、`Esc`、右键菜单“退出极简模式”、设置里关掉开关；首次进入显示 2.4 秒提示 | 关闭窗口按钮后仍必须有清楚、可发现的出口 |
| 模式互斥 | 极简中按 `I` `C` `E` `D` `S` `F` `F11` 或点“分析”，会**先退出极简**，再执行原动作 | 不会在极简里叠出面板、编辑抽屉、双画布或全屏；所有现有模式的行为保持不变 |
| 仍可在极简中出现的操作 | 打开图片 / 文件夹、设置、快捷键 `F1`、文件名跳转、复制、删除（确认框）、导出、旋转、翻转、缩放、翻页、拖放 | 它们是对话框或直接操作，不会把常驻 chrome 带回来 |
| 退出后 | 恢复原窗口大小 / 位置 / 最大化状态、原生边框、各 chrome；图像缩放和当前图片保持；焦点回查看器 | 切换前后状态稳定 |

## 4. 交互视觉稿

### 4.1 入口：dock 新按钮

![入口：底部 dock 新增极简模式按钮，悬停显示“极简模式 (M)”](minimal-mode-v1-entry.webp)

- 底部 dock 在 `编辑` 和 `全屏` 之间新增一个 38 × 40 的图标按钮（沿用 dock 的 `.tool` 尺寸、圆角 10、hover `ChromeHover`）。
- 新图标暂名 `IconMinimal`：24 网格、1.7 线宽、四个向内收的圆角括号 + 中央小圆点。与右侧 `IconFullscreen` 的向外展开四角区分开。
- hover 显示 tooltip `极简模式 (M)`；英文 `Minimal mode (M)`。指针离开后不驻留。
- 这枚按钮就是最快的“打开开关”。点击后立刻进入极简；dock 随极简一起消失，所以不需要在 dock 内显示“已开启”（要退出用 `M` / `Esc` / 右键 / 设置）。
- 颜色完全沿用现有 `Chrome*` token：暖色和暗色下 dock 是深色玻璃，浅色下是白色浮层。

### 4.2 极简开启：只剩图像与画布

![极简开启：顶部信息条、窗口按钮、底部 dock、箭头和外框全部隐藏](minimal-mode-v1-on.webp)

- 顶部三组 chip、底部 dock、左右翻页箭头全部隐藏，不保留占位或半透明残影。
- 窗口边框与阴影去掉；图像留在原来的画布位置，**不改变缩放**。顶部 42 px 仍是画布的留白（也是透明的窗口拖动带）。
- 鼠标移动、移入顶部或底部、滚轮、拖动图片、翻页，都不会唤出 chrome。`ShowChrome()` 在极简下为空操作，定时器也不再恢复任何东西。
- 暖色与暗色下画布分别使用现有 `CanvasBackdrop` 渐变；明亮/暗色环境都不会出现一条突兀的深色标题栏。

### 4.3 进入后的退出提示

![进入极简后底部中央显示 2.4 秒的退出提示：极简模式 · 按 M 或 Esc 退出](minimal-mode-v1-hint.webp)

- 每次从普通状态进入极简（包括首次启动就恢复极简时）在底部中央显示 34 px 高的提示胶囊：圆点 + `极简模式 · 按 M 或 Esc 退出`。
- 位置 `bottom: 22px; left: 50%`；`ChromeSurfaceStrong` + 1 px `ChromeBorder` + `ChromeShadow`，圆角 10，文字 12 px `ChromeInk`，`M` / `Esc` 用 10.5 px 等宽键帽。
- 2.4 秒后消失（150–180 ms 淡出；尊重“减少动态效果”就直接消失）。鼠标移动不会重新显示它。
- 再次通过右键菜单或设置进入时也会显示，所以即使忘掉快捷键也有出口。
- 没有退出提示时不占位、不拦截点击。它不是 toast，不进入 `TransientMessage` 的队列，不会和保存/删除成功的 toast 抢位置。

### 4.4 极简中的右键菜单

![极简中右键：菜单仍可打开，“退出极简模式 M”位于“分析”下方分隔线之后、设置之前](minimal-mode-v1-menu.webp)

- 右键菜单是临时浮层，仍然可用，不改用极简外观。
- 普通状态的菜单项是“极简模式  M”；极简状态自动改字为“退出极简模式  M”。不新增勾选列，**不会把整列菜单文字往右推**。
- 位置放在“分析”下方的分隔线之后、“设置”之前；与现有菜单的 292 px 宽、6 px 内边距、30 px 行高、6 px 圆角 hover 胶囊完全一致。
- 其他菜单项保持原行为：打开图片/文件夹、设置、快捷键等留在极简；选择“分析”会先退出极简再打开对应抽屉。
- 左键单击空白处、`Esc`、再右键都会关闭菜单。

### 4.5 设置里的明确开关

![设置 → 查看：极简模式 ToggleSwitch，打开时显示说明文字](minimal-mode-v1-settings.webp)

- 在现有 580 × 680 设置窗口的“查看”组中，`锁定缩放` 之后、`排序方式` 之前新增一行 `极简模式` + ToggleSwitch（`开 / 关`，沿用已有开关样式）。
- 行下方增加 12 px 的说明：`隐藏窗口边框、顶部信息条、窗口按钮和底部工具栏。按 M 或 Esc 退出。`
- 这个开关与 dock 按钮、右键菜单和 `M` 是**同一个状态**；打开后主窗立即切换，下次启动保持（`AppSettings.MinimalMode`）。
- 从设置窗口打开极简时，设置对话框仍在最上层；关闭设置窗口后显示退出提示。关掉开关则主窗立即恢复 chrome，不显示提示。
- 设置写入走现有的 `SaveSettings()` → `SettingsChanged` 路径，与 `RememberZoom` / `LockZoom` 的做法一致。

### 4.6 主题与语言

- 已检查浅色、暖色、暗色三套 token：提示胶囊、右键菜单、设置窗口和入口 tooltip 都使用现有语义色，不写死浅色值。
- 暖色：深色玻璃 chrome + 暖纸画布；浅色：白色浮层 + 中性白画布；暗色：深色画布 + 深色菜单/提示。
- 中文和英文的入口 tooltip、提示胶囊、菜单项、设置说明都已包含；英文菜单里的“Exit minimal mode / Minimal mode”在原型可切。
- 详见 [浅色入口](minimal-mode-v1-light.webp)、[暗色提示](minimal-mode-v1-dark.webp)、[英文右键菜单](minimal-mode-v1-menu-en.webp)。

## 5. 交互流程

```text
普通单图窗口
  ├─ dock [极简模式] / M / 右键“极简模式” / 设置开关打开
  │     ├─ 收起已打开的 info / 胶片条 / 分析
  │     ├─ 隐藏顶部信息条、窗口按钮、dock、箭头与外框，切入无边框
  │     ├─ 显示 2.4 秒退出提示
  │     └─ 等待输入
  │            ├─ M / Esc / 右键“退出极简模式” / 设置关闭 → 恢复 chrome 与边框
  │            ├─ I / C / E / D / S / F / F11 / 分析 → 先退出极简，再执行原动作
  │            ├─ 打开图片、设置、F1、复制、删除、导出、旋转/翻转/缩放/翻页 → 保持极简
  │            └─ 鼠标移动 / 移入边缘 → 不唤出任何 chrome
  └─ 从设置打开：关闭设置后进入极简并提示；从启动恢复：首帧后提示一次
```

### 5.1 快捷键与优先级

| 输入 | 普通单图 | 极简模式 |
| --- | --- | --- |
| `M` | 进入极简 | 退出极简 |
| `Esc` | 原行为：先退出裁剪/编辑/全屏/分析/信息/胶片条，否则无动作 | 无弹窗时退出极简；极简中不叠全屏/编辑等，所以没有更深的 Esc 栈 |
| `I` / `C` | 切换信息 / 胶片条 | 先退出极简，再切换（chrome 一起回来） |
| `Ctrl+E` / 裁剪 | 进入编辑 / 裁剪 | 先退出极简，再进入 |
| `D` | 进入双画布 | 先退出极简，再进入双画布 |
| `S` | 进入 / 停止幻灯片 | 先退出极简，再切换；若幻灯片正在播放，任何键仍先停播（沿用现状） |
| `F` / `F11` | 全屏 | 先退出极简，再进入全屏（不叠加） |
| 方向键 / `PageUp` `PageDown` / `Space` / `Backspace` / 滚轮 / 拖动 | 翻页、缩放、平移 | 与普通单图相同，保持极简 |
| `R` / `Shift+R` / `H` / `V` / 数字缩放 | 旋转、翻转、缩放 | 直接操作，保持极简 |
| `Delete` / 右键“移到回收站…” | 确认后删除 | 确认框显示在极简之上；删除结果按原规则；结束后仍极简（若变空态，空态卡仍显示） |
| `Ctrl+C` / `Ctrl+Shift+C` / `Ctrl+Shift+S` / 导出 | 复制、另存、导出 | 可用；成功 toast 仍显示，但贴左下 22 px（不留 dock 的 88 px 空位） |
| `F1` / 设置 / 文件名跳转 `Ctrl+F` | 打开浮层或对话框 | 可用并显示在最上层；关闭后仍极简 |
| `Ctrl+O` / 打开菜单项 / 拖放文件 | 打开图片或文件夹 | 可用；保持极简，新图仍以无 chrome 状态显示 |
| 关闭窗口 | 窗口按钮 / `Alt+F4` 等 | 窗口按钮隐藏；`Alt+F4` 和系统任务栏菜单仍可关闭；正常出口是先 `M` / `Esc` |

> `M`、`Esc` 和普通单图的其它快捷键只在焦点不在文本框时生效，沿用 `OnKeyDown` 开头的 `TextBox` 判断。

### 5.2 模式与状态细节

- **双击最大化 / 边缘调整**：极简下仍可双击顶部留白最大化/还原；四边和四角 8 px 内是可调整大小的透明热区，鼠标指针按 Windows 习惯变为对角/水平/垂直 resize 指针。拖动顶部 42 px 透明留白移动窗口。窗口位置、大小、最大化状态在进入/退出前后不变。
- **模态优先**：删除确认、导出、设置、快捷键窗口、打开文件对话框出现时，`M` 被对话框拥有，不会在后台切换；关闭对话框后继续极简。
- **错误 / 空状态**：损坏图错误卡和空文件夹卡片保留，按钮仍可点；它们不是常驻 chrome。加载 spinner 和拖放覆盖层也保留。右侧/底部不再出现导航箭头或 dock。
- **启动恢复**：设置里开着极简时，窗口以极简外观出现，不闪一下完整 chrome；首帧后显示 2.4 秒退出提示。启动时若同时在另一模式中（例如上次停在双画布，这个状态本来就不持久），仍按普通单图启动。
- **焦点与屏幕阅读器**：进入后焦点回 `ImageViewer`，方向键立即可用；退出后也回查看器。退出提示是 `role=status`，不抢焦点、不拦截鼠标；实际按钮的 `AutomationProperties.Name` 仍有“极简模式”和快捷键，Toggled 状态由开关提供。
- **动效**：进入/退出的 chrome 淡出约 150 ms；提示胶囊淡入后停留 2.4 秒再淡出约 150 ms。`prefers-reduced-motion` / 系统“减少动态效果”下直接切换。无弹跳、无位移。

## 6. 视觉规格

| 元素 | 规格 |
| --- | --- |
| `IconMinimal` | 24 网格，线宽 1.7，圆头圆接；四个向内收的角 +  Ø6.4 中心圆。路径见原型 SVG `#i-minimal` 与下方代码块 |
| dock 新按钮 | 38 × 40，圆角 10，图标 18；位置在 `编辑` 后、`全屏` 前；hover `ChromeHover` + `ChromeInk`，tooltip 用既有 `ToolTip` |
| tooltip | `极简模式 (M)` / `Minimal mode (M)`；字体 11.5 px，沿用设置浮层的 1 px `Border` + `SurfaceRaised` + 阴影；只 hover 时出现 |
| 顶部 chip | 不改尺寸；极简下整个 `TopBar`（含文件夹 / 品牌 chip、文件 chip）隐藏；`WindowChip` 单独隐藏 |
| dock | 整块 `Dock` `IsVisible=false`，不是只把 `Opacity=0`；这样不会拦截点击或残留空间 |
| 左右箭头 | `PrevHost` / `NextHost` 不可见、不可命中；不占位 |
| 退出提示胶囊 | 高 34，圆角 10，左右内边距 12；`ChromeSurfaceStrong` / `ChromeBorder` / `ChromeShadow`；文字 12 px；键帽 10.5 px 等宽、1 px `ChromeBorder`、圆角 5；圆点 5 px `ChromeActiveInk`；居中 `bottom:22` |
| 右键菜单项 | 沿用现有 292 px 菜单、30 px 行高；文案 `极简模式` ↔ `退出极简模式`；右侧 `M` 为 10.5 px 等宽；不得因新增项把其他菜单标签整体缩进 |
| 设置开关行 | 位于“查看”组，`锁定缩放` 之后、`排序方式` 之前；标签 13 px `Ink`；helper 12 px `InkSecondary`，行距 1.5；ToggleSwitch 沿用 Fluent 样式和 `On/Off` 本地化文案 |
| 设置窗口 | 现有 580 × 680、24 px 边距；只多一行 + 两行 helper，其余布局不变，内容仍可滚动 |
| 颜色 | 不新增永久 token；复用 `ChromeSurfaceStrong`、`ChromeBorder`、`ChromeShadow`、`ChromeInk`、`ChromeInkSecondary`、`ChromeActiveInk`、`ChromeHover`、`SurfaceRaised`、`Ink`、`InkSecondary`、`Coral`、`OnCoral`；三主题已有值一致 |
| 字号 | 图标按钮 18；提示 12；键帽 10.5 Mono；设置行 13；菜单 12.5；说明 12 |

`IconMinimal` 路径（24 × 24 网格，描边 1.7）：

```text
M 9 4.5 H 6.5 A 2 2 0 0 0 4.5 6.5 V 9
M 15 4.5 H 17.5 A 2 2 0 0 1 19.5 6.5 V 9
M 4.5 15 V 17.5 A 2 2 0 0 0 6.5 19.5 H 9
M 19.5 15 V 17.5 A 2 2 0 0 1 17.5 19.5 H 15
M 15.2 12 A 3.2 3.2 0 1 1 8.8 12 A 3.2 3.2 0 1 1 15.2 12 Z
```

## 7. 实现评估

### 7.1 已经具备的基础（可复用）

| 位置 | 现状 | 对极简的意义 |
| --- | --- | --- |
| `MainWindow.axaml.Chrome.cs:985-1049` | `ShowChrome` / `HideChrome` / `RefreshChromeVisibility` / `OnChromeTimerTick` 已集中控制 `_chromeVisible`、`TopBar`、`Dock`、`PrevHost` / `NextHost`、全屏提示 | 可见性只需在现有汇合点加状态判断，不必重写控件逻辑 |
| `MainWindow.axaml.Chrome.cs:913-973` | `TopBar` / `WindowChip` / `Dock` 的可见性由 `ApplyViewModelState` 统一设置 | 极简的进入/退出会触发同一条路径，回归面可控 |
| `MainWindow.axaml.Chrome.cs:407-429` | dock 是普通 `StackPanel` + `CreateToolButton`，图标按钮统一 38 × 40 | 新按钮只需增加图标和事件，不动 dock 布局系统 |
| `MainWindow.axaml.Chrome.cs:1051-1067` | Windows 已使用自定义标题栏 `SystemDecorations.BorderOnly`；无拖动标题栏可沿用现有 `TitleDragRegion` + `OnTitleBarPointerPressed`（拖动 / 双击最大化） | 需要改的窗口部分集中在一个方法，不用换窗口库 |
| `MainWindow.axaml.Input.cs:330-368` | `Esc` 已按 裁剪 → 编辑 → 全屏 → 分析 → 信息 → 胶片条 优先级消费 | 极简放在普通单图最低层即可，不改变已有退出顺序 |
| `MainWindow.axaml.Input.cs:431-489` | 全屏切换、鼠标移动显示 chrome、全屏光标自动隐藏都已有 | 极简只要在“鼠标移动显示 chrome”处短路，并保持光标显示即可 |
| `MainWindowViewModel.cs:376-392, 2618-2625` | `InfoShown` / `FilmstripShown` / `AnalysisShown` 已由全屏状态门控，属性通知齐全 | 若要让面板在极简下收起，可用同模式；本稿选择进入时直接收起现状态，更简单 |
| `MainWindow.axaml.Actions.cs:356-360` + `AppServices.SettingsChanged` | 设置对话框是 `ShowDialog`；保存设置会触发事件，ViewModel 立即应用 | 持久开关可沿用既有 `SaveSettings` / `SettingsChanged` 路径 |
| `SettingsWindow.axaml` / `SettingsViewModel.cs` | “查看”组已有 ToggleSwitch 行和即时保存模式 | 新增一行极简模式开关没有新控件类型 |

### 7.2 不能只调用 `HideChrome()` 的原因

审阅实现后，有三个现实约束需要在实现时处理：

1. **鼠标移动会立刻把 chrome 叫回来。** `OnWindowPointerMoved` 在普通窗口里无条件调用 `ShowChrome()`，`ShowChrome` 会把 `_chromeVisible=true`、重启动画计时器。极简模式下必须在 `OnWindowPointerMoved` / `ShowChrome` / `OnChromeTimerTick` 短路，不能只调用一次 `HideChrome()`。
2. **窗口按钮与自动隐藏是分开的。** `TopBar` 和 `Dock` 用 `_chromeVisible` 做 `Opacity` + `IsHitTestVisible`；`WindowChip` 只在 `IsFullscreen` / `_cropMode` 时隐藏，从不跟随 `_chromeVisible`。极简必须显式把它一起隐藏，并像 `IsVisible=false` 那样彻底关掉命中。
3. **全屏不是极简的等价实现。** 全屏改 `WindowState.FullScreen`、改 `CanvasBorder.Padding` 为 0，并保留“移动鼠标显示 dock/箭头”的旧行为；极简要保留窗口尺寸和图像位置，并且**鼠标移动后始终没有任何 chrome**。所以不适合把极简实现成“窗口态全屏”，需要独立状态。

### 7.3 建议的改动拆分

| 模块 | 负责什么 | 预估 |
| --- | --- | --- |
| `MainWindow` 极简状态 | `_minimalMode`（或等价）、`EnterMinimalMode` / `ExitMinimalMode`、`RefreshChromeVisibility` / `ApplyViewModelState` 的显隐合并、鼠标移动短路、定时器处理、焦点回收、退出提示控件与 2.4 s 计时 | 0.5 天，含单测 |
| 入口与输入 | dock 新按钮、右键菜单动态文案与 `M`、`Esc` 路由、与 I / C / E / D / S / F / F11 的“先退出再执行”守卫；快捷键窗口新增一行 | 0.25–0.5 天，含单测 |
| 设置与持久化 | `AppSettings.MinimalMode`（默认 false），`SettingsViewModel` 属性 + `SettingsWindow.axaml` 开关 + helper 文案，`SettingsChanged` 应用，启动恢复，设置关闭后的提示 | 0.25 天，含设置测试 |
| 原生无边框窗口 | Windows 上 `SystemDecorations` 进入无边框；恢复 `BorderOnly`；8 px 四边/四角 resize 热区 + 光标 + `BeginResizeDrag`，顶部透明拖动带；macOS / Linux 同等验证；检查 Snap、最大化、多显示器与 DWM 阴影 | **0.5–1 天 Windows + 每平台验证**，是主要风险 |
| 测试与文案 | 新增 `L.MinimalMode*` 中英文、Icon 几何测试、App 交互测试、手动三平台窗口测试 | 0.5 天 |
| **合计** | 若保留现有原生边框（仅隐藏应用 chrome）：约 **1 天**；按本稿要求真正隐藏窗口边框并跨平台验证：约 **2–3 个专注工作日** | 估算不含本轮设计时间 |

### 7.4 风险与应对

| 风险 | 级别 | 说明与建议 |
| --- | --- | --- |
| 无边框后不能拖拽 / 调整大小 | 中高 | Avalonia 的 `SystemDecorations.None` 会去掉原生 resize border。需要用透明 8 px 边框热区调用 `BeginResizeDrag`；顶部 42 px 留白继续用 `BeginMoveDrag` / 双击最大化。Windows 是首要验证平台；macOS / Linux 的窗口管理器行为需要分别验证。若不能稳定，可降级为“保留 1 px 原生 resize border，只隐藏应用 chrome”，视觉差异很小。 |
| 失去系统阴影/圆角，边缘像“贴纸” | 中 | 极简本来要求无边框，这是可接受的视觉取舍；如果需要保留系统阴影，可只隐藏 caption 而保留 `BorderOnly`，但与本稿“边框隐藏”的字面要求不符。 |
| Windows Snap / 最大化字号、位置跳动 | 中 | 验证 `BorderOnly ↔ None` 切换时的窗口矩形与最大化状态；必要时在切换前后保存并恢复 `WindowState` / 位置，或者只做“从启动起”无边框（运行中切换可能需重设样式）。 |
| 鼠标一动 chrome 又出现 | 中 | 需在 `OnWindowPointerMoved` 短路，不能仅依赖 `HideChrome`；补充“指针移动后 `TopBar`/`Dock`/`WindowChip` 仍不可见”的无头测试。 |
| 快捷键与模式叠加 | 中 | 采用“先退出极简再执行”的统一规则；在 `OnKeyDown` 开始处或分支内集中守卫，避免在 I / C / E / D / S / F 各自路径散落条件。 |
| 设置关闭后的提示 / 焦点 | 低中 | 设置窗口是模态对话框；开启后等 `ShowDialog` 返回再显示提示；内部状态要防止 `SettingsChanged` 重入后重复切换。 |
| 持久化导致启动无 chrome，用户不会退出 | 中 | 首帧后显示 2.4 秒退出提示；右键菜单始终可打开；退出用 `M` / `Esc` 或设置；默认关闭。若要更保守可改为不持久化，见 §8。 |
| 主题 / 语言 token 回归 | 低 | 全部复用 `Chrome*`、`SurfaceOverlay`、`Ink` 等现有 token，不写死主题颜色；新增文案都进双语目录，占位符保持一致。 |
| 性能 | 低 | 仅可见性切换和窗口样式切换，不触及解码、缓存、图像管线。 |

### 7.5 验收与测试清单

以下保留为发布前清单；本次自动化验证与未能自动覆盖的手工项见 §10。

- [ ] 点击 dock 新按钮、右键“极简模式”、按 `M`、打开设置开关，四种入口都进入同一极简状态。
- [ ] 极简开启后，`TopBar`（含文件夹/品牌、文件 chip）、`WindowChip`、`Dock`、`PrevHost` / `NextHost`、全屏提示都不可见、不可命中。
- [ ] 鼠标在窗口内移动、移到顶部/底部边缘、停留 3 秒，chrome 不会出现；2.4 秒后退出提示消失。
- [ ] `M` / `Esc` / 右键“退出极简模式” / 设置关掉开关，四条退出路径都恢复原 chrome、原生边框和焦点。
- [ ] 极简中按 `I` / `C` / `Ctrl+E` / `D` / `S` / `F` / `F11` 会先退出极简，再执行原动作；原模式本身行为不变。
- [ ] `Delete` 确认框、设置、快捷键、打开文件对话框显示在极简上层；关闭后仍是极简（删除最后一张后错误/空态卡仍可见）。
- [ ] 进入/退出不改窗口位置、大小、最大化状态、图片尺寸、缩放和当前图片；三主题、中英文无溢出。
- [ ] 无边框下顶部拖动带、双击最大化、8 px 四边 / 四角 resize 可用；Windows 10/11、macOS、Linux 按 §7.3 手动验证。
- [ ] 设置开启极简后重启，窗口以极简状态出现并显示一次提示；设置关掉再重启保持普通窗口。
- [ ] 新增本地化键无缺漏、占位符集合一致；无头测试覆盖状态、快捷键、菜单与设置同步；全量测试通过，NativeAOT 发布通过。

## 8. 已确认的默认项

用户已确认按本稿默认项实现（2026-12-25）。以下保留原决策记录与备选影响：

| # | 决策 | 本稿默认 | 备选 / 影响 |
| --- | --- | --- | --- |
| 1 | “窗口边框”是否包含 OS 原生边框 | **包含：极简下改成无边框窗口** | 只隐藏应用 chrome、保留 1 px 原生边框：约省一半工作量，视觉差异只有边缘细线与阴影 |
| 2 | 是否记住极简模式 | **记住**：`AppSettings.MinimalMode`，启动恢复并显示提示 | 仅本次会话生效（更像全屏 / 胶片条）；可避免启动时无 chrome 的陌生感 |
| 3 | 极简中图像是否变大 | **不变**：保留 56 / 42 / 56 / 58 padding 与现有缩放方式 | 隐藏所有 chrome 后同步收紧画布 padding 或把 fit 模式放大；会带来开关时的画面跳动，需要另外处理动画与手动缩放 |
| 4 | 其他 chrome 的范围 | **一律隐藏**：左右箭头、全屏提示、信息 / 胶片条 / 分析抽屉；进入时收起已开面板 | 只隐藏顶部、窗口按钮、dock 与外框；允许侧边面板留在画面上（更“轻”，但不够极简） |
| 5 | 与其他模式的关系 | **互斥**：极简中触发面板、编辑、裁剪、双画布、幻灯片或全屏会先退出极简；设置 / 快捷键 / 打开等对话框保持极简 | 让极简与双画布、编辑等叠加（需要各自定义一套隐藏规则，v1 不建议） |
| 6 | 入口数量 | dock 按钮 + 右键菜单 + `M` + 设置 ToggleSwitch | 可只保留其中两种；本稿希望鼠标、键盘和设置页都能发现 |

## 9. 原型验证

- 原型：[minimal-mode-v1.html](minimal-mode-v1.html)。直接打开；点击底部 dock 的新 `极简模式` 按钮、按 `M`、按 `Esc`、在画面上右键、打开设置开关都可以走通。
- 查询参数：`?state=normal|entry|minimal|hint|menu|settings|settings-off`、`?theme=light|warm|dark`、`?lang=zh|en`、`?capture=1`（隐藏原型外框、截取 1240 × 860 的窗口）。
- 已用 Edge headless 渲染并检查入口、极简、提示、右键菜单、设置及浅色 / 暗色 / 英文等 8 张 1240 × 860 截图；交互自测覆盖：dock 按钮进入、`M` 进入、`Esc` 退出、右键菜单退出、设置开关开/关、关闭设置后的提示、提示 2.4 秒自动消失、主题按钮循环，共 17 项检查通过。
- 静态稿：[入口](minimal-mode-v1-entry.webp)（暖色）、[极简开启](minimal-mode-v1-on.webp)、[首次退出提示](minimal-mode-v1-hint.webp)、[极简中的右键菜单](minimal-mode-v1-menu.webp)、[设置里的开关](minimal-mode-v1-settings.webp)、[浅色入口](minimal-mode-v1-light.webp)、[暗色提示](minimal-mode-v1-dark.webp)、[英文右键](minimal-mode-v1-menu-en.webp)。

## 10. 实施记录（2026-12-25）

- **主窗口**：新增 `MainWindow.axaml.Minimal.cs`，管理独立的极简状态、无边框切换、8 个位于窗口根层的 resize 透明命中区（四边 8 px、四角 10 px）、顶部 42 px 拖动带、2.4 秒退出提示，以及设置和启动状态的同步。把 dock / M / 右键 / 设置四条入口接到同一个状态。
- **隐藏与快捷键**：`MainWindow.axaml.Chrome.cs`、`Input.cs`、`Panels.cs`、`Actions.cs`、`Edit.cs`、`Dual.cs` 在 `ShowChrome`、定时器和鼠标移动路径上短路；隐藏 TopBar、WindowChip、Dock、箭头、全屏提示和已开面板；`M` 切换、`Esc` 退出，`I` / `C` / `Ctrl+E` / `D` / `S` / `F` / `F11` / 分析先在触发路径退出极简。toast 在极简下移到底部 22 px。`WindowChip` 的既有逻辑没有改普通模式行为。
- **设置与持久化**：`AppSettings.MinimalMode` 默认 `false`；`SettingsWindow.axaml` 的“查看”组新增开关和说明、按当前是否单图可用禁用；`SettingsViewModel` 即时保存；`SettingsChanged` 驱动主窗口进入/退出，`SettingsWindow` 关闭后补显示退出提示。下次启动以极简外观打开并提示一次。
- **资源与文案**：新增 `IconMinimal`、`L.MinimalMode*`、`L.ShortcutMinimal` 中英文；快捷键窗口、两个 README 和 CHANGELOG 已同步。
- **自动化测试**：新增 5 个主窗口集成测试和 1 个设置默认值测试；覆盖 dock / `M` / `Esc` / 右键 / 设置开关、边框样式、chrome 隐藏、鼠标移动不唤回、提示 2.4 秒自动消失、设置持久化、启动恢复、`I` 键先退出、8 个 resize 命中区、顶部拖动带、图像 padding 不变，以及切图后的焦点框回归。最终 `dotnet test`：Core 392 passed，App 151 passed（共 543），0 failed。
- **Windows 实窗探测**（隔离设置目录、`MinimalMode=true` 启动）：最小化样式 `0x16030000`，无 caption / thickframe / border；窗口矩形与客户区均为 1240 × 860；按 `M` 后样式恢复为 `0x16870000`，并写入 `minimalMode:false`。真实启动截图保存在本地 `artifacts/minimal-mode-real/minimal-startup.png`（验证产物未入库）。
- **未完成的手工验证**：本次运行环境没有可交互前台桌面（`GetForegroundWindow=0`，`SetCursorPos` 失败），因此未能用真实指针执行拖动和四边缩放，也没有 macOS / Linux 实窗验证。无头测试已验证 8 个命中区的几何和顶部拖动带，但平台窗口管理器对 `BeginResizeDrag` / `BeginMoveDrag` 的真实响应仍应在可交互桌面上按 §7.3 复核；本轮未声称已覆盖这些平台。
- **切换黑框回归修复**：极简中按方向键切换图片后，键盘导航会把焦点移到覆盖整块画布的 `CropOverlay`，其 Fluent 默认 `FocusAdorner` 曾画出一个 2 px 纯黑矩形（贴合 Viewer 边界，不是窗口边框）。已在 `CropOverlay` 构造时禁用 `FocusAdorner`，并在极简下令 `Viewer.ShowPhotoFrame=false`（Light 主题的照片细描边也一并隐藏）。修复后用真实窗口连续按右键切换并逐帧检查 37 帧：0 帧出现黑框（修复前 49 帧中 47 帧出现）；全量测试 App 151 / Core 392 通过。
