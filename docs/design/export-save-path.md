# 导出位置选择 — 交互视觉稿

> 状态：**已实现**（`ExportPathPlan` + `EditExportDialog` 的「保存到」行）
> 原型：[export-save-path.html](export-save-path.html)（可切浅色/深色、中/英、四种状态）
> 静态稿：[默认状态](export-save-path-default.png) · [已选其他文件夹（深色，中文）](export-save-path-states.png) · [**实际截图**](export-save-path-implemented.png)（headless 渲染的真实对话框）

## 目标

旋转、翻转或裁剪之后导出时，保存位置现在固定是原图所在文件夹，用户无法改。目标是：

- **默认不改变现有行为**：打开对话框时保存位置仍是原图文件夹；
- **可以选择其他文件夹**，一次点击即可，不用手打路径；
- 导出前就能看到**最终会写到哪个文件**，包括重名时的自动后缀；
- 不可写的目标要**在导出前说清楚**，而不是导出失败后才报错。

非目标：目录树、最近目录列表、批量导出、导出后自动打开文件夹。见文末「不在本次范围」。

## 现状与问题（代码证据）

| 位置 | 现状 |
| --- | --- |
| `EditExportDialog.cs:55` | `_folder = Path.GetDirectoryName(Path.GetFullPath(sourcePath))` —— 目录只在构造时算一次，界面里没有任何可编辑入口 |
| `EditExportDialog.cs:242` | 文件名默认 `<原名>-edited.jpg`，这是对话框里唯一与"写到哪里"有关的输入 |
| `EditExportDialog.cs:300-320` | 底部只有 `取消` / `导出副本`，没有位置控件 |
| `MainWindowViewModel.cs:793-807` | `ExportEditedAsync(destinationPath, …)` 直接拼 `Path.Combine(_folder, fileName)`，然后 `ImageExporter.NextAvailablePath` 自动避开重名 |
| `SaveCopyDialog.axaml:41-53` | 「保存副本」这条路径**已经有** `路径` 输入框 + `浏览…` 按钮 |

也就是说：导出对话框与保存副本对话框的能力不一致。另外 v1 设计稿
（`edit-export-v1.md` 的「文件名和路径」一节）本来就写了"默认保存位置：原图所在文件夹"和重名提示，
实现只落地了文件名部分。

## 设计决策

1. **加一行「保存到」，默认原图文件夹。** 位置是一个只读路径框 + `更改…` 按钮；点击路径框整行等同于
   点击按钮。只读是为了避免手打路径出错，也让"当前目标"始终是系统认可的真实目录。
2. **使用系统文件夹选择器**（Avalonia `StorageProvider.OpenFolderPickerAsync`），不自绘目录树。
   代价是 macOS/Linux 上是原生面板，视觉与对话框不同，但行为一致、且自动获得系统侧边栏与网络位置。
3. **不弹"文件已存在"确认框。** 保留现有"永不覆盖"的行为（`NextAvailablePath` 自动加 `-2`），
   但把**结果**提前显示在路径下方：`将保存为 DSCF0001-edited-2.jpg`。静默改名变成可见改名。
4. **不持久化上次目录。** 每次打开对话框都回到原图文件夹，符合"本地、可预测"的定位；但在同一次会话内
   记住用户刚选的目录（取消后再次打开仍停在那个目录）。如果以后要持久化，加一个默认关闭的设置项，
   而不是直接写 `settings.json`。
5. **不可写就禁用导出，不静默回退。** 目标目录只读、不存在、被占用（U 盘拔出）时，路径框描红、
   给出下一步文案、`导出副本` 按钮禁用；绝不悄悄写回原图文件夹。

## 布局

在现有对话框右侧设置列里，"文件名"与"保留元数据"之间插入一行；对话框高度 500 → **596 px**，
其余尺寸不变（790 px 宽、24 px 内边距、右侧列 336 px）。

```text
┌─ EDIT / EXPORT ───────────────────────────────────── [×] ┐
│ 导出副本                                                  │
│ JPEG · 4000 × 3000 · 已裁剪                               │
├───────────────────────────────────────────────────────────┤
│ ┌──────────────┐  格式  [ JPEG ][ PNG ][ WebP ]           │
│ │              │  质量  ─────────────────────●────  90    │
│ │   裁剪预览    │  尺寸  [ 原始像素      ▾ ] [ 4000 ]     │
│ │              │  文件名 [ DSCF0001-edited.jpg         ]  │
│ └──────────────┘  保存到 [ 📁 图片\2010\2010-04-29 ] [更改…]│
│   4000×3000       将保存为 DSCF0001-edited.jpg            │
│                   ☑ 在支持时保留 EXIF 与 ICC 元数据        │
├───────────────────────────────────────────────────────────┤
│                                    [ 取消 ] [ 导出副本 ]  │
└───────────────────────────────────────────────────────────┘
```

| 元素 | 尺寸 / 样式 |
| --- | --- |
| 行标签 | 10 px、SemiBold、`InkTertiary`、字距 +0.1em（与「格式」「质量」一致） |
| 路径框 | 高 32 px、圆角 8、`SurfaceRaised` 底、`Border` 描边、左侧 13 px 文件夹图标 |
| `更改…` 按钮 | 高 32 px、宽 72 px、圆角 8、`SurfaceRaised` 底、`BorderStrong` 描边 |
| 提示行 | 11 px、`InkTertiary`；错误态用 `Danger` |
| 路径框与提示行间距 | 8 px |
| 行与上一行（文件名）间距 | 14 px |

## 状态

| 状态 | 触发 | 路径框 | 提示行 | 导出按钮 |
| --- | --- | --- | --- | --- |
| 默认 | 打开对话框 | 原图文件夹，末两级可见 | `将保存为 <名>（与原图相同文件夹）` | 可用 |
| 已选其他目录 | 选择器返回目录 | 新目录，末两级可见 | `将保存为 <名>` | 可用 |
| 重名 | 目标已存在同名文件 | 不变 | `同名文件已存在，将自动保存为 <名>-2.jpg` | 可用 |
| 目录只读 | 选择器返回只读目录，或导出前探测失败 | 描红 | `该文件夹是只读的，请换一个文件夹。` | 禁用 |
| 目录不存在 | 选择后被删除 / 网络盘断开 | 描红 | `找不到该文件夹，它可能已被移动或断开。` | 禁用 |
| 取消选择 | 选择器被取消 | 保持原值 | 不变 | 不变 |

重名后缀本身沿用 `ImageExporter.NextAvailablePath` 的规则（`-2`、`-3`…），不新增算法。

## 交互细节

- **点击范围**：整行路径框可点；`更改…` 是独立的可聚焦按钮。拖放一个文件夹到路径框上也接受
  （桌面端便利项，优先级 P2，可先不做）。
- **键盘**：`Tab` 顺序为 格式 → 质量 → 尺寸 → 文件名 → 保存到 → 更改 → 元数据 → 取消 → 导出；
  `Enter` 触发导出（按钮 `IsDefault`），`Esc` 取消；选择器关闭后焦点回到 `更改…`。
- **焦点与朗读**：路径框 `AutomationProperties.Name` = `保存到`，值朗读完整路径；`更改…` 的
  Automation 名称为 `更改保存位置`；提示行 `AutomationProperties.LiveSetting=Polite`，
  错误出现时会被读屏软件读出。
- **路径显示**：中间省略，保留根（`C:\` / `\\server\share`）与最后两级；`ToolTip` 显示完整路径。
  路径框只读，因此不提供文本选择以外的编辑能力。
- **长路径**：超过 260 字符时按 Windows 长路径规则处理（应用已声明 `longPathAware`，
  与现有导出行为一致）；提示行只显示文件名，不显示完整路径，避免撑破布局。

## 文案

| Key | English | 简体中文 |
| --- | --- | --- |
| `L.EditExportFolder` | `Save to` | `保存到` |
| `L.EditExportChangeFolder` | `Change…` | `更改…` |
| `L.EditExportWillSaveAs` | `Will save as {0}` | `将保存为 {0}` |
| `L.EditExportSameFolder` | `same folder as the original` | `与原图相同文件夹` |
| `L.EditExportNameTaken` | `A file with this name exists; it will be saved as {0}` | `同名文件已存在，将自动保存为 {0}` |
| `L.EditExportFolderReadOnly` | `This folder is read-only. Choose another folder.` | `该文件夹是只读的，请换一个文件夹。` |
| `L.EditExportFolderMissing` | `That folder no longer exists. Choose another folder.` | `找不到该文件夹，请重新选择。` |

英文最长的一条（`A file with this name exists; it will be saved as DSCF0001-edited-2.jpg`）
在 336 px 列宽下为两行，允许换行；中文同条为一行。

## 错误与边界

| 情况 | 处理 |
| --- | --- |
| 选择器本身不可用（平台无 StorageProvider） | `更改…` 隐藏，路径框显示原图目录并保留提示行；不阻断导出 |
| 目标是原图所在目录且原图在只读介质（光盘、只读挂载） | 打开对话框时就判定为只读，直接进入错误态 |
| 文件名含非法字符或为空 | 沿用现有校验（导出按钮禁用 + 现有错误文案），与位置无关 |
| 同名文件在选择目录里已存在 | 显示自动后缀，不覆盖、不弹窗 |
| 选择后目录被删除（竞态） | 导出时 `IOException` 捕获，转成 `找不到该文件夹，请重新选择。` 并把焦点移回 `更改…` |
| 网络盘/可移动盘断开 | 同"目录不存在"；`IOException`/`UnauthorizedAccessException` 都映射到可执行文案 |
| Store（MSIX）版本 | 应用是 full-trust 桌面桥，文件夹选择器可用；已选目录在包外，写入不受包沙盒限制 |
| 双画布 | v1 编辑只在单画布启用，因此本改动只影响单画布导出 |

## 兼容性

- 不修改 `settings.json` 结构（不持久化目录）。
- 不改变导出产物：格式、质量、尺寸、元数据、重名后缀规则都不变，只是目标目录可变。
- 不改变默认行为：不碰 `更改…` 时，导出结果与现在逐字节一致（同一目录、同一文件名规则）。

## 测试计划

- **单元**：`EditExportDialog` 的目标路径解析（目录 + 文件名 + 后缀），包括空文件名、非法字符、
  目录不存在；
- **UI（headless）**：用 `IFolderPicker` 抽象注入假实现，断言
  - 默认状态显示原图目录且提示行为"与原图相同文件夹"；
  - 选择新目录后提示行更新、`导出副本` 仍可用；
  - 只读目录进入错误态、按钮禁用；
  - `Esc` 取消不写文件，`Enter` 写入所选目录；
- **集成**：在临时目录导出，断言文件出现在所选目录而不是原图目录；原图目录**不产生任何新文件**；
- **手工矩阵**：Windows 10/11、macOS（原生面板）、Linux（GTK 面板）、Store 包、原图只读介质、
  UNC 路径、路径长度 > 260。

## 实施结果

| 项 | 落地位置 |
| --- | --- |
| 目标解析与探测 | `src/AirGlance.Core/Imaging/ExportPathPlan.cs`：`Resolve` 决定文件名与 `-2` 后缀，`Probe` 用零字节临时文件判断可写 |
| 选择器接口 | `src/AirGlance.App/Views/FolderPicker.cs`：`IFolderPicker` 与 `StorageFolderPicker`（`StorageProvider.OpenFolderPickerAsync`） |
| 对话框 | `EditExportDialog`：新行、`SyncTarget`、`ChangeFolderAsync`、`Compact`，高度 500 → 596 |
| 文案 | `LocalizationService`：8 条（比设计多一条 `L.EditExportWillSaveAsSame`，因为中英文的括号写法不同，拼字符串会出错） |
| 测试 | `ExportPathPlanTests`（8 条，命名规则与探测）+ `EditExportDialogTests`（7 条，假选择器驱动对话状态）+ `EditExportWriteTests`（3 条，旋转后写到指定目录、原目录不新增文件、第二次导出拿到 `-2`） |

与设计稿的差异：

- 路径框用 `C:\…\<最后一段>` 的**字符预算**压缩（42 字符），而不是固定保留两级，因为固定两级在 `%TEMP%\<guid>\photos` 这类路径上会把真正关心的目录挤掉；完整路径在 tooltip 里。
- 错误态下 `导出副本` 按钮禁用，且点击路径框不再弹选择器（`_busy` 与错误态都短路）。
- 选择器抛 `InvalidOperationException`/`NotSupportedException`（无 StorageProvider 的平台）时静默保留当前目录，不阻断导出。
- 对话框标题仍是现有的 "Ready to save"，没有改成原型里的 "Export copy"。

## 不在本次范围

- 最近使用的导出目录列表（可后续加，默认关闭的持久化设置）；
- 目录树 / 收藏夹；
- 导出到多个位置、导出后打开目录；
- 「保存副本」对话框与本对话框的合并（两者定位不同：前者是原图字节，后者是编辑结果）。
