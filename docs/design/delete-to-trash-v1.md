# 删除图片（移到系统回收站）— v1 交互视觉稿

> 状态：**已在当前工作区实现，尚未发布**（按本稿默认项实施，并包含 `Delete` 快捷键）
> 原型：[delete-to-trash-v1.html](delete-to-trash-v1.html)（可切浅色/暗色、中文/English、六种状态，可点击主按钮走完整流程）
> 静态稿：[右键入口](delete-to-trash-v1-menu.webp) · [确认对话框](delete-to-trash-v1-confirm.webp) · [处理中](delete-to-trash-v1-busy.webp) · [删除成功](delete-to-trash-v1-success.webp) · [失败（暗色）](delete-to-trash-v1-error-dark.webp) · [双画布 A 画布](delete-to-trash-v1-dual.webp) · [暗色确认框](delete-to-trash-v1-confirm-dark.webp)

原 [feature-backlog.md](../feature-backlog.md) 的 **F-9**（已实现并移出该列表），以及 issue #27 的删除诉求。

## 1. 目标

- 浏览时顺手把不要的图片移到系统回收站，不进入文件管理器。
- **可恢复优先**：v1 只有「移到回收站 / 废纸篓」这一种删除，不提供永久删除，也不用 `File.Delete` 作为失败回退。
- 操作要快，但必须先确认、必须说清楚删的是哪一张、失败时文件保持原样。
- 单图与双画布都能用；不影响现有编辑、导出、胶片条多选和键盘浏览。

不在 v1：批量删除、永久删除、应用内撤销、拖到回收站图标、跳过确认的持久设置。

## 2. 本稿采用的决策

| 决策 | 本稿做法 | 理由 |
| --- | --- | --- |
| 删除语义 | 只进系统回收站（macOS 为废纸篓） | F-9 的硬约束；用户可恢复 |
| 作用范围 | 当前这一张；双画布为激活画布 | 与「顺带删掉」对应，避免批量误删 |
| 胶片条多选 | **不参与删除**，仍只服务导出 | 多选可能正在为导出做准备；扩大到批量删除需要单独的文案和确认 |
| 入口 | 右键菜单 + `Delete`；macOS `⌘⌫`；不放 dock | 不放常驻按钮，避免浏览时误点，也不让 dock 更挤 |
| 确认 | 每次都确认，没有「不再询问」 | 明确目标文件，并留出取消机会；v1 不增加设置项 |
| 初始焦点 | **危险主按钮**「移到回收站」 | `Delete` → `Enter` 两步完成；`Esc`、关闭、取消都安全退出 |
| 成功后 | 原位置的下一张接上；删末张时回上一张；空文件夹用现有空态 | 视线只移动最小距离 |
| 失败后 | 原图、列表、选中项都不变；在同一个对话框里显示错误和重试 | 用户不用重新找文件再走一遍 |
| 应用内撤销 | v1 不做；系统回收站就是恢复路径 | 各平台恢复接口不一致；不在成功 toast 里放一个做不到的「撤销」 |
| 快捷键范围 | `Shift+Delete` 与 `Delete` 相同，也进回收站 | 不提供任何永久删除后门 |

## 3. 视觉稿

### 3.1 右键入口

![右键菜单：移到回收站…，Delete](delete-to-trash-v1-menu.webp)

在单图主窗口的右键菜单中，把新项放在**文件操作组末尾、导出所选之后**，上下各有一条分隔线：

```text
复制图片 / 复制路径 / 在文件夹中显示 / 打开方式… / 导出所选…
──────────────────────────────────────────────
移到回收站…                              Delete
──────────────────────────────────────────────
分析 ›
```

- 文案用「移到回收站…」，不写「删除」；带省略号表示还会打开确认框。
- 行高、左右内边距、字号与现有菜单项一致（30 px / 10 px / 12.5 px）。
- 该行文字始终用 `Danger`；悬停或键盘聚焦时背景为 `AccentSoft`（截图为悬停态）。右侧 `Delete` 是键位提示，11 px 等宽。
- 主窗口的系统 `ContextMenu` 本来就没有逐行图标，因此这条入口也不加垃圾桶图标，保持对齐；双画布的自绘菜单另说（见 3.6）。
- 没有图片、正在编辑/裁剪、已有删除正在处理时，菜单项禁用；`Delete` 无动作。

双画布的自绘菜单把这一项加在 `复制路径` 之后，用 `IconTrash`（15 px），继续沿用「每项都有图标」的样式：

```text
在文件夹中显示 / 复制图片 / 复制路径
移到回收站…                              Delete
──────────────────────────────────────────────
交换 A/B / 退出对比
```

### 3.2 确认对话框

![移到回收站？确认对话框](delete-to-trash-v1-confirm.webp)

- 沿用现有 `EditExportDialog` 的 20 px 圆角模态窗语言：宽 **480 px**，`SurfaceRaised` 底、1 px `BorderEmphasis`、70 px 阴影，四周 26 px 内边距。
- 窗口外的主窗压暗 38%（`Scrim` 浅色 `#610D1117`，暗色 60% 黑）；这是确认态，不显示右键菜单。
- 左上依次是 10 px 全大写 `MOVE TO TRASH`、23 px `移到回收站？`，右上 30 × 30 关闭按钮。
- 文件卡：96 × 64 px 圆角缩略图 + 文件名（15 px Semibold，超长省略并 hover 显示全名）+ `JPEG · 1600 × 1067 · RGB`（10.5 px 等宽）+ 所在文件夹 `images`。用户能在按下确认前确认是哪张图。
- 正文 13 px `InkSecondary`：`文件会被移到回收站，之后可以还原。`
- 底部用一条 1 px `Border` 分隔，右对齐两枚 42 px 高按钮：
  - `取消`：96 px 宽、圆角 10、1 px `Border`；
  - `移到回收站`：148 px 宽、圆角 10、`Danger` 填充 + 15 px 垃圾桶图标，**默认焦点**带 2 px `FocusRing`、offset 2 px。
- 危险主按钮用独立的 `Danger` 填充，而不是常规的 coral 主按钮；不要把「删除」画成普通确认。
- 不可以通过点遮罩关闭；`Esc`、右上 `×`、`取消` 等价，取消后回到原图且列表不变。

### 3.3 处理中

![正在移到回收站…](delete-to-trash-v1-busy.webp)

- 点击主按钮后，文案变为 `正在移到回收站…`，垃圾桶图标换成 14 px 环形进度，两个按钮和关闭按钮禁用（opacity 约 0.42），鼠标不再显示可点击态。
- 此时不接受第二次确认或 `Esc`；操作完成后对话框自动关闭。系统回收站操作通常很快，这个状态主要覆盖慢盘、网络卷或大文件。
- 屏幕阅读器以 `aria-busy` / live region 读出状态，不重复播报文件名。

### 3.4 删除成功

![删除成功：b.jpg 接上，toast 在左下](delete-to-trash-v1-success.webp)

1. 对话框关闭，当前项从文件夹列表里移除。
2. 原索引位置由下一张接上；删的是最后一张时选上一张。
3. 顶部文件夹计数、文件位置、胶片条/选中状态同步更新；若是唯一一张，显示现有「这个文件夹里没有可显示的图片」空态。
4. 左下出现 4 秒的 toast：左侧 19 px 圆形 `Teal` 对勾，文字 `已移到回收站 · a.jpg`。位置复用现有 transient toast（左 22 / 底 88 px），不抢画布中心。
5. 没有「撤销」按钮、没有额外弹窗。焦点回到查看器，方向键可以继续翻图。

### 3.5 失败

![暗色失败态：文件正在被其他程序使用](delete-to-trash-v1-error-dark.webp)

- 对话框**保持打开**，正文下方插入一块错误卡：`AccentSoft` 底、1 px 危险描边、18 px `IconWarning`、12.5 px 粗体错误标题 + 11.5 px 说明。
- 文件卡、列表、当前图片、胶片条、两者画布都不变；不显示成功 toast。
- 可重试错误（占用、权限、通用 I/O）把主按钮文案改为 `重试`，图标隐藏，焦点回到主按钮；`取消` 仍可用。
- 终态错误（文件已经不存在、当前文件夹不支持回收站）：不提供假的重试，主按钮变为 `关闭`，只保留关闭动作。
- 失败永远不调用 `File.Delete` 兜底；错误卡说的是「文件没有变化」。

| 情况 | 中文文案 | English |
| --- | --- | --- |
| 标题 | 无法移到回收站 | Couldn't Move to Trash |
| 文件被占用 | 文件正在被其他程序使用。关闭占用它的程序后重试。 | The file is in use by another program. Close that program and try again. |
| 无权限 | 没有权限移动这个文件。请检查文件夹权限后重试。 | You don't have permission to move this file. Check the folder permissions and try again. |
| 文件不存在 | 文件已经不存在，可能已被移走。 | The file no longer exists. It may have already been moved. |
| 回收站不可用 | 当前文件夹不支持回收站，文件没有被删除。 | This folder doesn't support the system Trash. The file was not deleted. |
| 其他错误 | 文件没有变化。请稍后重试。 | The file was not changed. Try again. |

### 3.6 双画布

![双画布 A 画布上的确认框](delete-to-trash-v1-dual.webp)

- 双画布中 `Delete` 作用于当前激活画布；右键哪个画布，那个画布先被激活，菜单也只作用于它。
- 确认框的文件名前加 **24 × 24 px A/B 徽标**：A 用 `Coral`，B 用 `Teal`，文字 `OnIdentity`。正文变成 `A 画布中的 a.jpg 会移到回收站，之后可以还原。` 单图不显示徽标。
- 成功后，该画布的列表按 3.4 的规则更新；如果另一块画布也开着同一文件夹并且列表里有同一路径，要一起移除；另一画布没有剩余图片时显示它自己的空态。
- 另一画布在别的文件夹、或没有同一路径时完全不动。
- 失败时两块画布都不动。

### 3.7 暗色与暖色

- 新组件全部使用语义 token，不写死浅色值。暗色确认框见 [delete-to-trash-v1-confirm-dark.webp](delete-to-trash-v1-confirm-dark.webp)。
- 主要差异只有危险按钮：浅色为 `Danger #B23A2B` 底 + 白字；暗色为 `Danger #FF8E79` 底 + `#13171C` 字。不要继续使用常规 coral 主按钮。
- 暖色沿用对应语义 token：`Danger #B23A2B`、`AccentSoft #FFF3EF`、`Border #E0D9CD`、`SurfaceRaised #FFFFFF`。
- 确认框不随主题改变 20 px 圆角和阴影；暗色阴影更重一些。

## 4. 交互流程

```text
单图 / 双画布
   ├─ 右键 → 移到回收站… ─┐
   └─ Delete / ⌘⌫ ────────┤
                           ▼
                    确认框（焦点：主按钮）
                   ├─ Esc / × / 取消 → 关闭，无变化
                   └─ Enter / Space / 点击 → 处理中
                                                     ├─ 成功 → 移除列表项 → 选下一张 → toast
                                                     └─ 失败 → 行内错误 → 重试 / 关闭
```

- 默认焦点在危险主按钮；`Enter`/`Space` 激活当前焦点按钮。Tab 只在「关闭、取消、主按钮」之间循环，不跑出对话框。
- `Esc` 只在确认框或错误态可取消；处理中忽略。
- 双击或连按不会删两张：第一次确认后立即进入处理中，后续确认/快捷键全部被忽略。
- 幻灯片运行中先沿用现有行为——任意键停止播放。这一下不删除；再按 `Delete` 才进入确认。
- 取消后焦点回到查看器；成功并选好下一张后焦点回到查看器，方向键可以继续翻。
- 键盘入口不放进 dock，也不改变现有的 `←` `→` `Space` `Backspace` 语义。

| 平台 | 删除键 | 文案里的目标 |
| --- | --- | --- |
| Windows | `Delete` | 回收站 |
| macOS | `⌘⌫`（`Command + Backspace`） | 废纸篓 |
| Linux | `Delete` | 回收站 / Trash |

`Backspace` 在单图里仍是上一张；macOS 只有加上 `Command` 后才是删除。`Shift+Delete` 不绕过确认，也不永久删除。

## 5. 删除后的列表规则

设删除前有 `n` 张、当前索引 `k`（从 0 开始）：

```text
删除成功
  n - 1 == 0                  → 显示现有空文件夹状态
  k < n - 1                   → 新的当前索引仍是 k（原下一张接上）
  k == n - 1（删末张）         → 新的当前索引是 k - 1（上一张）
```

同时需要更新：

- 文件夹 chip 的数量、文件 chip 的位置 `01 / 02`、顶部标题和 `StatusPosition`；
- 胶片条列表、当前项/选中项数量和 `SelectedPaths`；被删的项从选择里消失；
- `ImageNavigator` 的文件列表与索引；
- 取消正在进行的预览/全分辨率解码和预取；释放当前动画占用的文件句柄；
- 从 `ImageLoadService` 和元数据内存缓存按路径移除；缩略图磁盘缓存由现有 30 天清理兜底，不能为了删除触发整文件夹的重新扫描；
- 双画布时，若另一侧列表也含同一路径，按同一规则一起移除；并清理 `PaneSlot` 的位图/加载版本。

原文件夹本身不删除，最近文件夹不清理；回收站之外的任何系统状态不动。

## 6. 视觉规格

| 元素 | 规格 |
| --- | --- |
| 对话框 | 480 px 宽，内容自适应高；内边距 24 / 26 / 20；圆角 20；1 px `BorderEmphasis`；与 `EditExportDialog` 同量级阴影 |
| 标题区 | eyebrow 10 px Bold、字距 1.4、`Coral`；H1 23 px SemiBold、字距 −0.4、`Ink`，与 eyebrow 间距 6 px |
| 关闭按钮 | 30 × 30、圆角 8、透明底、`InkSecondary` 图标 15 px；悬停 `SurfaceHover` |
| 文件卡 | 顶距 18；圆角 12；`SurfaceAlt` + 1 px `Border`；内边距 10；缩略图 96 × 64（圆角 8、`object-fit: cover`）；图文间距 14 |
| 文件文字 | 文件名 15 px SemiBold（可截断）；元数据 10.5 px 等宽 `InkSecondary`；文件夹 11.5 px `InkTertiary` |
| 正文 | 13 px / 19 px，`InkSecondary`；与文件卡间距 16；左右 2 px 微调对齐 |
| 错误卡 | 顶距 14；圆角 12；`AccentSoft`；1 px `Danger` 的 24% 描边；内边距 10 / 12；图标 18；标题 12.5 SemiBold，说明 11.5 / 17 |
| 底栏 | 顶距 20、分隔线 1 px `Border`、线上间距 16；按钮右对齐，间距 10 |
| 次级按钮 | 高 42、最小宽 96、圆角 10、`Surface`、1 px `Border`、`Ink` |
| 危险主按钮 | 高 42、最小宽 148、内边距 18、圆角 10、`Danger` 底 + `OnDanger` 14 px SemiBold、图标 15；focus ring 2 px `FocusRing`、offset 2 |
| toast | 左 22 / 底 88；最大宽 520；高约 38；内边距 8 / 13 / 8 / 10；圆角 10；`ChromeSurfaceStrong` + `ChromeBorder` + `ChromeShadow`；文字 12 px；对勾圆 19 px、`TealTint` 底、`Teal` 图标 |
| toast 时间 | 4 秒（比默认 transient 长 1 秒，给文件名留出阅读时间） |
| 菜单行（单图） | 30 px 高、10 px 内边距、12.5 px 正文；危险行文字/快捷键 `Danger`；悬停 `AccentSoft` |
| 菜单行（双画布） | 复用现有 `dual-menu-item` 34 px 行；新增 `IconTrash` 15 px + 快捷键 `Delete` |
| 徽标（双画布） | 24 × 24、圆角 8；A = `Coral`，B = `Teal`，字色 `OnIdentity`，11 px 等宽粗体 |

### 6.1 颜色与对比

沿用 `Colors.axaml` 的语义 token；新增 `Button.destructive`（不要复用 `Button.primary`）：

| Token | Light | Warm | Dark |
| --- | --- | --- | --- |
| `Danger` 填充 | `#B23A2B` | `#B23A2B` | `#FF8E79` |
| `OnDanger` 文字 | `#FFFFFF` | `#FFFFFF` | `#13171C` |
| `Danger` 悬停 | `#9D3124` | `#9D3124` | `#FFA694` |
| `AccentSoft`（错误/危险悬停底） | `#FFF1ED` | `#FFF3EF` | `#3A2620` |
| `FocusRing` | `#99D1442C` | `#99E3563B` | `#B3FF6B4E` |

对比度：Light 危险按钮 5.94:1；Light `AccentSoft` 上的 Danger 5.39:1；Dark 危险按钮 8.05:1；Dark 错误说明文字 8.33:1。都达到普通正文 AA，危险按钮文字 14 px SemiBold。

错误卡描边可以用 `Danger` 直接加 24% alpha，也可以新增 `DangerBorder` token；不要写死成只在浅色可读的颜色。

## 7. 文案

已使用本地化键 `L.MoveToTrash`、`L.TrashConfirmTitle`、`L.TrashConfirm`、`L.TrashMoving`、`L.TrashMoved`、`L.TrashFailed` 等；平台名词由 `LocalizationService.TrashName` 按 OS 决定（Windows 回收站 / macOS 废纸篓 / Linux 回收站；English: Recycle Bin / Trash / Trash）。

| 用途 | 简体中文 | English |
| --- | --- | --- |
| 右键 / 双画布菜单 | 移到回收站… | Move to Trash… |
| eyebrow | MOVE TO TRASH | MOVE TO TRASH |
| 标题 | 移到回收站？ | Move to Trash? |
| 正文 | 文件会被移到回收站，之后可以还原。 | The file will be moved to the Trash. You can restore it from there. |
| 双画布正文 | `{A/B}` 画布中的 `{文件名}` 会移到回收站，之后可以还原。 | `{文件名}` in pane `{A/B}` will be moved to the Trash. You can restore it from there. |
| 取消 | 取消 | Cancel |
| 主按钮 | 移到回收站 | Move to Trash |
| 处理中 | 正在移到回收站… | Moving to Trash… |
| 成功 toast | 已移到回收站 · `{文件名}` | Moved to Trash · `{文件名}` |
| 错误标题 | 无法移到回收站 | Couldn't Move to Trash |
| 重试 | 重试 | Try Again |
| 终态关闭 | 关闭 | Close |

错误说明见 3.5 表。macOS 将「回收站」换成「废纸篓」；英文 Windows 用 `Recycle Bin`，其余用 `Trash`。不要在正式文案里写「删除至」或「永久删除」。

## 8. 可访问性与键盘

- 对话框 `AutomationProperties.Name` 为标题；`AutomationProperties.HelpText` 或 description 指向正文；错误卡为 live region（Polite；错误出现时读屏会读出）。toast 用状态文案，不抢焦点。
- 初始焦点在主按钮；Tab 只在「关闭、取消、主按钮」之间循环；`Esc` 取消；`Enter`/`Space` 激活当前焦点按钮；处理中不能用键盘关闭。
- 取消后焦点回原查看器；成功选好下一张后焦点回查看器。若从双画布右键菜单进入，返回后焦点回该画布。
- 颜色不是唯一信号：破坏性有文字 `移到回收站` + 垃圾桶图标；错误有警告图标 + 明确说明；toast 有对勾 + 文字。
- focus ring 2 px；hover/pressed 只做颜色变化，不做位移；动效只需 120–160 ms 淡入，尊重系统减少动态效果（可以直接无动画）。
- `F1` 快捷键页面在「打开」组加一行：`Delete`（macOS `⌘⌫`）→「移到回收站」。

## 9. 错误与边界

| 情况 | 行为 |
| --- | --- |
| 没有当前图片、正在编辑/裁剪、删除处理中 | 菜单项禁用；`Delete` 无动作；不打开确认框 |
| 图片加载失败但还在列表 | 仍可删除，确认框显示文件名和缩略图占位（不阻断） |
| 图片被其他程序占用 | 错误卡「文件正在被其他程序使用…」；可重试；文件不动 |
| 目录无写权限 | 错误卡无权限；可重试；文件不动 |
| 文件已被外部移走 | 终态错误「文件已经不存在…」，只显示关闭；随后可重新打开文件夹刷新 |
| 网络盘/卷不支持回收站 | 终态错误「当前文件夹不支持回收站，文件没有被删除。」；**不降级为永久删除** |
| 只读文件但目录可写 | 由系统回收站决定；不预先禁用，失败走对应错误 |
| 最后一个文件被删 | 显示现有 `EmptyFolderTitle`/`EmptyFolderHint`，同时显示成功 toast |
| 双画布两侧同一路径 | 两侧都移除；另一侧空时显示自己的空态 |
| 幻灯片正在播放 | 第一次按键先沿用现有行为停止播放，不删除；再按才进确认 |
| 快速连按确认 / 重复点击 | 第一次点击即进入处理中，后续一律忽略 |
| 胶片条多选 | 忽略选择，只删当前项；不得静默扩大到所有选中项 |

## 10. 实现记录

1. **回收站服务**：`App/Services/TrashService.cs` 定义 `ITrashService`、`TrashResult` / `TrashFailure` 和 `SystemTrashService`；平台实现分别在 `TrashService.Windows.cs`、`TrashService.Mac.cs`、`TrashService.Linux.cs`。Windows 在 STA 工作线程上通过 `IFileOperation` 的 `FOF_ALLOWUNDO | FOFX_RECYCLEONDELETE` 移动（不能进入回收站时 shell 拒绝，不调用 `File.Delete` 回退；网络共享、根目录、回收站自身预先拒绝）；macOS 经 Objective-C runtime 调用 `-[NSFileManager trashItemAtURL:resultingItemURL:error:]`；Linux 按 FreeDesktop Trash 写入 home/topdir Trash 的 `files/` 与 `info/*.trashinfo`。结果按 InUse / AccessDenied / NotFound / Unsupported / Unknown 分类，不把平台异常直接抛给 UI。
2. **对话框**：`App/Views/TrashConfirmDialog.cs` 实现 520 px 透明宿主 + 480 px 圆角面板，含缩略图/文件名/格式尺寸色彩/文件夹、480 px 模态、默认焦点、确认/处理中/内联错误/重试，处理中禁止关闭；`MainWindow` 另有根层 `TrashScrim` 压暗主窗。危险主按钮关闭 Fluent 默认的黑色 `FocusAdorner`，改为外扩 2 px 的 `FocusRing` 环（处理中及焦点移走时隐藏）。
3. **图标与颜色**：`Icons.axaml` 新增 `IconTrash`；`Controls.axaml` 新增 `Button.destructive`（`Danger` 底 + `OnCoral` 字）；`LocalizationService` 新增中英文回收站文案和 `TrashName`。
4. **单图状态与列表**：`ImageNavigator.RemoveAt`、`MainWindowViewModel.RemoveCurrentAfterTrashAsync` / `ForgetFile`、`ImageLoadService.Remove`；`MainWindowViewModel` 增加 4 秒成功 toast 与对勾状态；新增路径的元数据/预览缓存清理；`ThumbnailService` 不再把结果赋给已移除的条目。
5. **双画布**：`DualCanvasView` 的右键菜单与 `HandleKeyDown` 处理 `Delete` / `⌘⌫`；新增 A/B 徽标确认框；`RemoveAfterTrashAsync` 同步含有同一路径的另一画布并重建胶片条。
6. **入口与文案**：单图 `BuildContextMenu`、`OnKeyDown` 与 macOS `Command+Backspace`；双画布菜单与快捷键；`ShortcutsWindow` 的 Delete 行；`Shift+Delete` 走同一确认流程。
7. **验证**：新增服务单测、对话框测试、ViewModel 索引/空态/选择状态测试，以及真实窗口键盘、右键菜单、取消与双画布测试；Windows 上用临时文件实际验证了进入资源管理器回收站。macOS/Linux 平台后端在本机仅做编译检查，仍需各自系统的运行验证。
8. **右键菜单样式**：`Styles/Menus.axaml` 为单图 `ContextMenu` / `MenuItem` 提供项目内 ControlTheme：圆角浮层（12 px 外圆角、6 px 内边距、292 px 最小宽度）、30 px 行高、6 px 圆角胶囊悬停；普通项悬停用 `SurfaceHover`，危险项常态为 `Danger` 文字，悬停/键盘选中时为 `AccentSoft` 背景加 `Danger` 快捷键。子菜单、radio/toggle 标记、禁用态和三主题复用同一套语义 token。双画布菜单的危险项悬停改用 `ChromeActiveBg`（暗色/暖色 chrome 下保持对比度）。

## 11. 验收清单

- [ ] 右键菜单有「移到回收站…」且 `Delete` 与菜单触发同一个确认框；没有图片或编辑/裁剪中禁用。
- [ ] `Enter`/主按钮确认，`Esc`/取消/右上关闭都无变化；默认焦点在主按钮并有可见焦点环。
- [ ] 确认后文件确实在系统回收站/废纸篓中，可还原；程序内没有写入永久删除路径。
- [ ] 删除中间张选下一张，删末张选上一张，删唯一张显示空文件夹状态。
- [ ] 顶部数量、文件位置、胶片条和选中项同步；被删路径不再从缓存里复活。
- [ ] 成功后左下 toast 出现 4 秒，不挡 dock，没有假「撤销」。
- [ ] 文件占用/无权限/不存在/回收站不可用时错误卡准确，文件与列表均不变，没有 toast。
- [ ] 处理中按钮禁用，连按不会删两张；错误可按 `重试`。
- [ ] 双画布只影响激活画布；另一画布同路径会同步移除；徽标 A/B 与正文一致。
- [ ] 胶片条多选不会扩展删除范围；幻灯片播放中的 `Delete` 不直接删除。
- [ ] 浅色、暖色、暗色以及中英文下文字不溢出、对比度达标。

## 12. 评审结论（已确认）

用户已确认按以下默认项实现，并明确要求 `Delete` 快捷键支持：

| # | 决策 | 已确认 | 备选 |
| --- | --- | --- | --- |
| 1 | 是否每次都确认 | 每次都确认，没有「不再询问」 | 加可选跳过确认设置 |
| 2 | 默认焦点 | 危险主按钮（`Delete` → `Enter` 最快） | 默认焦点放「取消」更保守 |
| 3 | v1 范围 | 单图 + 双画布，当前图片 | 只做单图；或加入胶片条批量删除（需单独稿） |
| 4 | 应用内撤销 | 不做，依赖系统回收站 | 仅做 toast 撤销；但需要各平台可恢复对象的实现，成本高 |
| 5 | 删除在菜单中的位置 | 文件操作组末尾、分析之前 | 放到菜单最底部分隔线以下 |
