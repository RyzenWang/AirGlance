# AirGlance 浅色（中性白）主题 — 视觉交互稿

> 状态：**已实现（方案 B：保留暖纸，新增中性浅色）**（工作区，未发布）。设计稿保留作为参照；真实应用截图、实现偏差与验收结果见 [§10.1](#101-实现截图与差异)。
> 文案：界面里这套中性白主题显示为「浅色 / Light」；旧的暖纸主题显示为「暖色 / Warm」。持久化值分别是 `White`（浅色/中性白）和 `Warm`（暖色/暖纸）；旧设置里的 `Light` 会自动迁移为 `Warm`，所以已有安装会继续显示暖纸外观。
> 原型：[white-theme.html](white-theme.html) —— 可切换「白色 / 现状 Light / 深色」和 11 个界面状态；地址栏加 `?ui=0&theme=white&state=viewer` 可直接出图。
> 截图：见文末[截图索引](#10-截图索引)。所有截图由原型以 1240 × 860 headless 渲染，示例图片为 [`assets/sample-photo.jpg`](assets/sample-photo.jpg)。
> 结论先行：**评审后采用方案 B：保留原有的暖纸主题（界面文案「暖色」），把中性白作为第三个主题加入（界面文案「浅色」）**。主题选择变为 浅色 / 暖色 / 深色，不再提供「跟随系统」；深色、全屏、布局和快捷键都不变。

## 0. 先看三个决定

| # | 决策 | 推荐 | 备选 | 代价 |
| --- | --- | --- | --- | --- |
| 1 | 落地方式 | A. 把现有 Light 的调色板换成中性白，主题项仍是 3 个 | **B. 新增中性白主题（界面「浅色」），保留暖纸主题（界面「暖色」）（最终采用）** | A 基本只动 token 和硬编码浮层；B 还要自定义 `ThemeVariant`、设置项、切换按钮与测试 |
| 2 | 浮层控件（顶部 chip、dock、胶片条、箭头） | **白色浮层**：白底 + 1 px 描边 + 阴影 | 保留现在的深色玻璃浮层 | 保留深色浮层的话，整体仍是「暖色浅主题 + 深色 HUD」，与「白色主题」的诉求不符 |
| 3 | 强调色 | 白底上把 Coral 从 `#E3563B` 加深到 **`#D1442C`**，白色文字对比度 4.59:1（AA） | 保留 `#E3563B` | 保留原珊瑚色时，12 px 白字按钮只有 3.71:1，达不到 AA；深色主题仍用 `#FF6B4E` 不变 |

另外三处小取舍见 [§7](#7-已落地的交互取舍)；三项都按推荐值实现了。

---

## 1. 现状：已经有「浅色」，但它不是「白色」

![现状与提案对比](white-theme-compare.webp)

现有的 Light 是**暖纸色**主题：`Paper #F1EEE7`、`Canvas #EAE5DC`、`Surface #FBFAF7`，四周留出一圈米色画布（[`Colors.axaml:4-67`](../../src/AirGlance.App/Styles/Colors.axaml#L4-L67)）。同时，顶部 chip、底部 dock、胶片条和左右箭头**不跟随主题**，是写死的深色半透明玻璃：`#A80D1218`、`#E00A0E13`、`#24FFFFFF`（[`Controls.axaml:757-766`](../../src/AirGlance.App/Styles/Controls.axaml#L757-L766)、[`:828-837`](../../src/AirGlance.App/Styles/Controls.axaml#L828-L837)）。改版前的真实截图见 [`white-theme-before.webp`](white-theme-before.webp)。

由此有三个问题：

1. **「浅色」是暖色。** 照片放在米色画布上，画布颜色会参与白平衡/色偏的判断；白色主题用户期望的是中性白，而不是加了一层黄。
2. **浅色主题下仍然是深色 HUD。** 白天/高亮环境里最显眼的控件反而是深色块；和深色主题相比，浅色主题只换了画布和抽屉，浮层没有换。
3. **白色照片的边缘没法判断。** 暖纸色画布和白色照片之间没有描边或投影，照片会「化」在背景里。这一点在换成更亮的中性画布后会更明显，所以白主题必须给照片一圈 1 px 描边和一层柔和投影。

深色主题本身是中性暗色（`#13171C / #1C222A / #0F1318`），浅色却带暖黄；白色主题能让两套主题重新对称：**白 ⇄ 黑，Coral 是唯一的品牌色**。

## 2. 目标与非目标

**目标**

- 窗口表面改为中性白；照片仍是唯一主角，四周留白是一层很浅的灰，而不是米色。
- 任何照片（包括白色、高亮照片）上，浮层控件都清晰可读；不依赖图片内容。
- 与深色主题共用同一套语义 token 和交互，只换值；不改变布局、快捷键、功能。
- 实现上尽量只动颜色层：优先把现有的硬编码浮层值收进 `Chrome*` token，而不是重写控件。

**非目标**

- 不做高对比度主题（0.7.1 已移除，见 [optimization-backlog P0-4](../optimization-backlog.md)）。
- 不改变全屏底色：全屏仍是 `#0D1116`（照片优先，不跟随主题变白）。
- 不引入真实的毛玻璃 `backdrop-filter` / `BlurEffect` 作为常规浮层效果；沿用 [interaction-v2 §5.2](interaction-v2.md) 的结论，用高不透明度纯色 + 1 px 描边 + 阴影模拟，避免软件合成下的每帧开销。
- 不顺手重做信息架构、不改工具栏按钮顺序、不改主题切换入口的交互。

## 3. 视觉方向：三层结构

```text
┌──────────────────────────────────────────────┐
│  chrome  白色浮层（不透明度 92–96%）          │  ← 顶部 chip / dock / 抽屉
│  ┌────────────────────────────────────────┐  │
│  │  photo  照片 + 1 px 描边 + 柔和投影      │  │  ← 永远在最上面
│  └────────────────────────────────────────┘  │
│  canvas  中性浅灰径向渐变（#FAFBFC→#E6EAEF） │  ← 照片的留白
└──────────────────────────────────────────────┘
```

- **画布**：`radial-gradient`，中心 `#FAFBFC`，边缘 `#E6EAEF`；比纯白暗半档，照片才有「放在台面上」的层次。
- **照片**：1 px `rgba(15,23,42,.10)` 描边 + `0 22px 52px rgba(15,23,42,.20)` 投影。白色照片、纯色照片都能看到边界；在深色主题里不显示这层（现状就是无边）。
- **浮层**：白色 92–96% + `rgba(15,23,42,.12)` 1 px 描边 + `0 12px 32px rgba(15,23,42,.16)` 投影。在暗照片上是白片，在亮照片上靠描边和投影区分——不靠颜色差。
- **不透明度分层**：chips 92%、dock 与胶片条 96%、抽屉/对话框 100%。统一规则，避免有的粉有的实。
- **对比度优先于「轻盈」**：白色主题不是把一切调白，而是让白底上的字和控件达到可读对比度（见 [§4.3](#43-对比度实测)）。

### 3.1 看图默认态

![白色主题 · 看图默认态](white-theme-viewer.webp)

- 画布、照片、chips、dock、左右箭头都换成白色方案；文件 chip 的页码仍用珊瑚色（`#B23A2B`，白底 5.9:1）。
- 布局与现状完全一致：chip 38 px 高、dock 52 px 高 / bottom 22 px、左右箭头 46 px、画布内边距 56 / 42 / 56 / 58 px；浮层定位不动。

### 3.2 胶片条

![白色主题 · 胶片条](white-theme-filmstrip.webp)

- 抽屉从深色玻璃改为白色表面（96% + 上边框 + 向上投影），高度仍是 138 px，dock 自动上移到 `bottom: 150 px`。
- 缩略图 92 × 56、圆角 8；当前项 2 px 珊瑚描边；hover 从 64% 提到 96% 不透明度；多选用 16% 珊瑚薄雾 + 1.5 px 内描边。
- 文件名条改为白色半透明底、正文 `#4B5563`、当前项 `#B23A2B` 加粗；不再用深色条。

### 3.3 信息与分析抽屉

![白色主题 · 信息抽屉](white-theme-info.webp)

![白色主题 · 分析抽屉](white-theme-analysis.webp)

- 两个抽屉都是 334 px 宽、上 82 / 右 22 / 下 92，表面纯白，1 px `#E4E7EC` 描边，18 px 圆角，中性投影。
- 信息：三组 section label（10 px / 1.5 px 字距）+ 76 px 字段列；路径等值可用等宽字体；关键词用 `InkSecondary #59616D`，正文 `Ink #171B22`。
- 分析：tab 激活下划线仍是珊瑚色；直方图网格 `Border`、亮度曲线 `Ink`、统计数字等宽字体；RGB 通道使用**语义色**，不跟主题走（浅色值 `#C9402A / #2E6B4F / #3B63C4`，[`HistogramChart.cs:252-255`](../../src/AirGlance.App/Controls/HistogramChart.cs#L252-L255) 已有浅色分支，白主题直接复用）。悬浮 tooltip 从固定深色改为白底 + 描边 + `Ink` 文字。
- 分析抽屉只在白底上呈现，不做「深色图表卡片」的混搭。

### 3.4 双画布

![白色主题 · 双画布](white-theme-dual.webp)

- 两个 pane 共用新画布；激活 pane 的内框：A 珊瑚、B 青绿（2 px，inset 8，圆角 14）。
- A/B 圆形徽标保持珊瑚/青绿实色 + 白字（白字对比度分别为 4.6:1 / 5.9:1，均达 AA）。
- 顶部 A/B 文件夹 chip、文件 chip、每 pane 的上一张/下一张胶囊、中间分隔手柄、底部 dock 都改为白色浮层；B 的徽标文字、pane 位置文字改用 `Teal #2E6F63`。
- 双胶片条的两个半区改为白色表面；激活半区用极浅的同色底（A：`#FFF1ED`，B：`#EAF3F1`）+ 2 px 顶边，不再用深色 tint。

### 3.5 编辑与导出

![白色主题 · 编辑抽屉](white-theme-edit.webp)

![白色主题 · 导出副本](white-theme-export.webp)

- 编辑抽屉 350 px 宽、上 82 / 右 22 / 下 22，纯白、20 px 圆角；分组「变换 / 裁剪 / 导出」的层级用 `Ink` 和 `InkTertiary`，不再有深色块。
- 变换按钮 58 px 高，`SurfaceAlt` 底 + `BorderEmphasis` 描边；裁剪比例为圆角胶囊，激活是 `AccentSoft` 底 + 珊瑚描边 + `AccentSoftText` 文字。
- 导出模态保持 790 × 596、14 px 圆角、白表面；左侧预览底改为画布同色的浅灰井；右侧表单与分段控件沿用 token；主按钮 `Coral #D1442C` + 白字；遮罩从暖黑改为中性 `rgba(13,17,23,.38)` + 6 px 模糊（只在模态期间存在，可接受）。
- 编辑抽屉打开时**隐藏底部 dock**（见 [§7](#7-已落地的交互取舍) 第 3 条），抽屉底部的取消/导出按钮是唯一出口，避免 dock 和抽屉底边重叠。

### 3.6 空状态与设置

![白色主题 · 空状态](white-theme-empty.webp)

![白色主题 · 设置窗口](white-theme-settings.webp)

- 空状态卡片：纯白、24 px 圆角、570 px 宽；珊瑚浅底 + 珊瑚图标；主按钮珊瑚、次按钮白底描边；顶部保留品牌 chip 与窗口按钮。
- 设置（独立窗口，截图为主窗口上的示意）：白色表面、分组标签、下拉框使用 3:1 描边（`#8B95A1`）+ 3 px 珊瑚焦点光晕；主题下拉现在是 **浅色 / 暖色 / 深色**，没有「跟随系统」。旧设置值会自动迁移（见 [§8](#8-落地方式)）。
- 关于区的链接文字用 `AccentSoftText #B23A2B`（白底 5.9:1），不用亮 Coral 小字。

### 3.7 全屏不变

全屏是「看照片」模式，不参与白色主题：底色保持 `#0D1116`，只有右下角 Esc 提示。白色主题只在窗口态生效——这和系统看图应用的习惯一致，也避免白色边框在暗房里刺眼。设计稿截图：[white-theme-fullscreen.webp](white-theme-fullscreen.webp)。

## 4. 颜色与层级

### 4.1 内容 token（White / 现状 Light / Dark）

| token | White（提案） | 现状 Light（暖纸） | Dark（不变） |
| --- | --- | --- | --- |
| `Paper` | `#FFFFFF` | `#F1EEE7` | `#13171C` |
| `PaperDeep` | `#F7F8FA` | `#EAE5DC` | `#0F1318` |
| `Surface` | `#FFFFFF` | `#FBFAF7` | `#1C222A` |
| `SurfaceAlt` | `#F6F7F9` | `#F6F2EB` | `#202831` |
| `SurfaceHover` | `#EFF1F4` | `#F3EEE5` | `#26313C` |
| `SurfaceRaised` | `#FFFFFF` | `#FFFFFF` | `#222A33` |
| `SurfaceSunken` | `#EEF0F3` | `#F3EEE5` | `#151B22` |
| `SurfacePressed` | `#E7EAEE` | `#EDE7DC` | `#2F3B48` |
| `Border` | `#E4E7EC` | `#E0D9CD` | `#2C343E` |
| `BorderStrong` | `#C9CED6` | `#C7BEB0` | `#43505D` |
| `BorderEmphasis` | `#D6DAE1` | `#C7BEB0` | `#3A4552` |
| `BorderHover` | `#AAB2BD` | `#B8AD9D` | `#56657A` |
| `ControlBorder`（新增） | `#8B95A1` | 无（控件借用 `BorderStrong`） | `#43505D` |
| `Ink` | `#171B22` | `#1D232C` | `#F3EFE6` |
| `InkSecondary` | `#59616D` | `#69645C` | `#ABA49A` |
| `InkTertiary` | `#687080` | `#9A9286` | `#7B756D` |
| `InkMuted` | `#6E7681` | `#9A9286` | `#9A948B` |
| `Coral` | `#D1442C` | `#E3563B` | `#FF6B4E` |
| `OnCoral` | `#FFFFFF` | `#FFFFFF` | `#13171C` |
| `AccentSoft` | `#FFF1ED` | `#FFF3EF` | `#3A2620` |
| `AccentSoftText` | `#B23A2B` | `#B23A2B` | `#FFB4A4` |
| `Teal` | `#2E6F63` | `#2E6F63` | `#69B3A4` |
| `Caution` | `#A05A12` | `#B26B1F` | `#D9A35A` |
| `Danger` | `#B23A2B` | `#B23A2B` | `#FF8E79` |
| `Canvas` | `#EDF0F4` | `#EAE5DC` | `#171E27` |
| `CanvasBackdrop` | `#FAFBFC → #F1F3F6 → #E6EAEF` | `#F8F5EE → #EDE7DC → #E2DACE` | `#1B232C → #131A21 → #0D1116` |
| `CanvasFullscreen` | `#0D1116` | `#0D1116` | `#0D1116` |
| `CheckerLight` / `CheckerDark` | `#FFFFFF` / `#E6E9ED` | `#FFFFFF` / `#E0D9CD` | `#1C222A` / `#2C343E` |
| `Scrim`（模态） | `rgba(13,17,23,.38)` | `#660D1117` | `#99000000` |
| `PhotoFrame`（新增） | `rgba(15,23,42,.10)` | 无 | 无 |

> `ControlBorder`、`PhotoFrame` 是白主题新增的两个 token；深色主题取「不启用」值，避免深色下出现白边。照片投影不单独占 token：由 `PhotoFrame` 描边派生出两层低透明度外圈（见 §10.1）。

### 4.2 浮层 token（这次新增的核心）

目前 chip / dock / 胶片条 / 箭头 / 窗口按钮的颜色全部写死在 `Controls.axaml` 和 `MainWindow.axaml.Chrome.cs` 里。白主题要把它们收成 12 个语义 token，Light（白）与 Dark 各一份值：

| token | White | Dark（现状） | 用途 |
| --- | --- | --- | --- |
| `ChromeSurface` | `rgba(255,255,255,.92)` | `rgba(13,18,24,.66)` | 顶部 chips、左右箭头 |
| `ChromeSurfaceStrong` | `rgba(255,255,255,.96)` | `rgba(10,14,19,.88)` | dock、胶片条、分隔手柄 |
| `ChromeBorder` | `rgba(15,23,42,.12)` | `rgba(255,255,255,.14)` | 1 px 描边 |
| `ChromeDivider` | `rgba(15,23,42,.10)` | `rgba(255,255,255,.14)` | dock / 文件 chip 分隔线 |
| `ChromeInk` | `#1A1F26` | `#F7F3EA` | chip 主文字、图标 |
| `ChromeInkSecondary` | `#5F6874` | `#B9B1A5` | 窗口按钮、dock 图标 |
| `ChromeInkMuted` | `#6E7681` | `#91897C` | 计数、次要说明 |
| `ChromeHover` | `rgba(15,23,42,.06)` | `rgba(255,255,255,.09)` | hover 底 |
| `ChromePressed` | `rgba(15,23,42,.10)` | `rgba(255,255,255,.16)` | pressed 底 |
| `ChromeActiveBg` | `rgba(209,68,44,.12)` | `rgba(255,107,78,.13)` | 激活态底（胶片条 / 信息 / 双画布） |
| `ChromeActiveInk` | `#B23A2B` | `#FF9A82` | 激活态图标 / 页码 |
| `ChromeShadow` | `0 12px 32px rgba(15,23,42,.16)` | `0 12px 34px rgba(6,9,13,.25)` | chips / 箭头 |
| `ChromeShadowStrong` | `0 22px 52px rgba(13,17,23,.22)` | `0 18px 52px rgba(4,7,10,.38)` | dock / 胶片条 |
| `ChromeCloseHover` | `#C0392B` | `#C94A38` | 关闭按钮 hover |

- 浮层 token 的 Dark 值 = 现在写死的值，行为零变化；White 值才有视觉变化。这样切回深色主题时可以逐像素对照回归。
- 不需要真的用 `backdrop-filter`；原型里的 blur 只是示意。实现用 92–96% 不透明纯色 + 1 px 描边 + 投影即可。**如果未来确认 GPU 渲染路径，再把 `ChromeSurface` 换成带透明度的值并加 blur，改动只在一个 token。**

### 4.3 对比度实测

| 组合 | 对比度 | 结论 |
| --- | --- | --- |
| `Ink #171B22` on `#FFFFFF` | 17.3:1 | AA/AAA |
| `InkSecondary #59616D` on `#FFFFFF` | 6.0:1 | AA |
| `InkTertiary #687080` on `#FFFFFF` | 4.7:1 | AA（小字） |
| `InkMuted #6E7681` on `#FFFFFF` | 4.6:1 | AA（小字） |
| `AccentSoftText #B23A2B` on `#FFFFFF` | 5.9:1 | AA |
| 白色文字 on `Coral #D1442C` | 4.6:1 | AA（按钮/选中） |
| 白色文字 on `Coral #E3563B`（现状） | 3.7:1 | 小字不达 AA → 这就是加深 Coral 的原因 |
| `Coral #D1442C` 图标 on `#FFFFFF` | 4.6:1 | AA（图标 ≥3:1 也满足） |
| `ControlBorder #8B95A1` on `#FFFFFF` | 3.0:1 | 表单边界 ≥3:1（WCAG 1.4.11） |
| `Border #E4E7EC` on `#FFFFFF` | 1.25:1 | 仅作装饰发丝线，不用于可交互控件 |
| `Teal #2E6F63` / `Caution #A05A12` / `Danger #B23A2B` on `#FFFFFF` | 5.9 / 5.3 / 5.9 | AA |
| `ChromeInk #1A1F26` on 白色浮层 | 14.8:1 | AA/AAA |

- 白色主题的 Coral 只用于图标、选中、焦点环和按钮填充；小号珊瑚色文字一律走 `AccentSoftText`。
- 只在深色主题出现的亮 Coral `#FF6B4E` 与 `OnCoral #13171C` 保持不变。

## 5. 组件规格

### 5.1 窗口、画布、照片

| 元素 | 规格（白色主题） |
| --- | --- |
| 窗口底色 | `Paper #FFFFFF` |
| 画布 | 径向渐变 `#FAFBFC → #F1F3F6 → #E6EAEF`，中心 50% / 34%；与现状同位置 |
| 画布内边距 | 上 42 / 左右 56 / 下 58 px（不变） |
| 照片 | 1 px `PhotoFrame` 描边 + 由其派生的两层淡外圈（模拟投影）；仅在有图时绘制；全屏不绘制 |
| 透明图片 | 画布浅灰底（当前 checkerboard 开关未接线，见 §7） |
| 全屏 | `#0D1116`，无描边、无投影 |

### 5.2 顶部浮层

| 元素 | 规格 |
| --- | --- |
| chip 高度 / 圆角 / 内边距 | 38 px / 12 px / 0 12 px |
| chip 背景 / 描边 / 投影 | `ChromeSurface` / 1 px `ChromeBorder` / `ChromeShadow` |
| 文件夹名 / 计数 | 12 px SemiBold `ChromeInk` / 10.5 px Mono `ChromeInkMuted` |
| 文件 chip | 文件名 12.5 px SemiBold；分隔线 1 × 16 `ChromeDivider`；元数据 10.5 px Mono `ChromeInkSecondary`；页码 54 px 右对齐 `ChromeActiveInk` |
| 窗口按钮 | 30 × 30、圆角 8；默认 14 px 图标 `ChromeInkSecondary`；hover `ChromeHover` + `ChromeInk`；关闭 hover `ChromeCloseHover` + 白字 |
| 焦点环 | 2 px `Coral`，offset 2 px，仅键盘可见 |

### 5.3 底部 dock

| 元素 | 规格 |
| --- | --- |
| 容器 | 52 px 高、bottom 22、圆角 16、padding 6、`ChromeSurfaceStrong` + `ChromeBorder` + `ChromeShadowStrong` |
| 工具按钮 | 38 × 40、圆角 10、图标 18 px；`ChromeInkSecondary`；hover `ChromeHover` + `ChromeInk`；pressed `ChromePressed` |
| 激活 | `ChromeActiveBg` 底 + `ChromeActiveInk` |
| 1:1 / 宽按钮 | 44 px；内部 Mono 10 px |
| 缩放数字 | 48 px 宽、Mono 11.5 px、`ChromeInk` |
| 分隔线 | 1 × 22、`ChromeDivider`、左右 5 px |
| 禁用 | 38% 不透明度，不改变图案形状 |
| 胶片条打开 | dock 上移到 bottom 150 |

### 5.4 上一张 / 下一张

46 × 46 圆形，`ChromeSurface` + `ChromeBorder` + `ChromeShadow`，图标 19 px `ChromeInkSecondary`；hover 用 `ChromeSurfaceStrong` + `ChromeInk` + `ChromeShadowStrong`；没有上一张/下一张时隐藏（现状行为）。双画布中非活动 canvas 的上一张/下一张胶囊保持现状 60% 不透明度。

### 5.5 胶片条

| 元素 | 规格 |
| --- | --- |
| 抽屉 | 138 px 高、`ChromeSurfaceStrong`、上边框 1 px `ChromeBorder`、向上 `ChromeShadowStrong` |
| 标题 / 计数 / 收起 | 10 px 字距 1.4 px `ChromeInkSecondary`；10 px Mono `ChromeInkMuted`；收起按钮 28 × 26、hover `ChromeHover` |
| 缩略图 | 92 × 56、圆角 8、matte `SurfaceSunken`；默认 64% 不透明度，hover 96%，当前/选中 100% |
| 当前项 | 2 px `Coral` 描边 |
| 多选 | 16% `Coral` 薄雾 + 1.5 px 内描边（`rgba(209,68,44,.55)`） |
| 文件名条 | `rgba(255,255,255,.92)` 底、9 px Mono `#4B5563`；当前项 `#B23A2B` SemiBold |

### 5.6 抽屉（信息 / 分析 / 编辑）

| 元素 | 信息、分析 | 编辑 |
| --- | --- | --- |
| 宽 / 位置 | 334 px、右 22、上 82、下 92 | 350 px、右 22、上 82、下 22 |
| 圆角 / 表面 | 18 px / `Surface #FFFFFF` | 20 px / `Surface #FFFFFF` |
| 描边 / 投影 | 1 px `Border` + `0 24px 64px rgba(15,23,42,.16)` | 同上 |
| 标题 | 10 px 字距 .14 em `InkTertiary` | 9 px 字距 1.6 px `Coral` + 23 px `Ink` |
| 分隔 | `Border` 1 px | `Border` 1 px |
| 关闭 | 28 × 28、hover `SurfaceHover`，图标 `InkTertiary` | 同左 |

### 5.7 对话框与菜单

- **导出模态**：790 × 596、白表面、14 px 圆角、`rgba(13,17,23,.38)` + 6 px 模糊遮罩；分段控件轨道 `SurfaceSunken`、激活白底；主按钮 Coral + 白字。设置窗口 / 快捷键 / 消息窗：白表面、token 文字、`ControlBorder` 输入框。
- **右键菜单与 Fluent 控件**：不单独造型，沿用 Fluent 默认，只把 `Colors.axaml` 里那 16 个 Fluent 覆盖 brush 换成白主题值（`TextFillColorPrimaryBrush` 等）。
- **双画布菜单 / 面板**：全部跟着 `Chrome*` token 走；A/B 的珊瑚和青绿身份色不变。

### 5.8 空状态、提示与拖放

- 空状态：白色卡片、24 px 圆角、570 px 宽；图标 58 px 珊瑚浅底；主/次按钮同 §5.7。
- toast / loading chip：白表面 + `Border` + `ChromeShadow`，`Ink` / `InkSecondary` 文字；不再用深色 chip。
- 拖放：画布边缘 2 px `BorderStrong` 虚线框 + 白色提示面板（现状已接近，换成白 token 即可）。
- 颜色警告 / Teal 安全提示：用 `Caution #A05A12`、`Teal #2E6F63`，白底均 ≥5:1。

## 6. 交互

### 6.1 主题切换

- 设置 → 主题：**浅色 / 暖色 / 深色** 三项，不再提供「跟随系统」。持久化值 `White` / `Warm` / `Dark`：`White` 是中性白（界面「浅色」），`Warm` 是暖纸（界面「暖色」）；旧设置里的 `Light` 或 `System` 迁移为 `Warm`，已有安装保持暖纸外观，新安装默认 `White`（浅色）。
- 窗口右上角的主题按钮按 **浅色 → 深色 → 暖色 → 浅色** 循环；图标随当前主题变化（浅色太阳、深色月亮、暖色半日/地平线），tooltip 写明下一个目标（`ThemeService.NextMode`）。
- 切换**即时生效、不重启窗口**；保留缩放、平移、当前图片、打开的抽屉/胶片条/双画布状态；设置自动保存。
- **不做切换动画**（与现状一致）。主题切换本来就会触发整窗重绘，加 crossfade 只会把重绘时间拖长。

### 6.2 状态

| 状态 | 白色主题 | 深色主题 |
| --- | --- | --- |
| hover | `ChromeHover`（6% 墨色） | 白 9% |
| pressed | `ChromePressed`（10% 墨色） | 白 16% |
| active（开关类按钮） | `ChromeActiveBg` 珊瑚浅底 + `ChromeActiveInk` 图标 | 同结构的深色 tint |
| focus-visible | 2 px `Coral` outline，offset 2 px；不用 Fluent 默认虚线 | 同 |
| disabled | 38% 不透明度 | 同 |
| 选中（胶片条/列表） | 2 px `Coral` 描边；多选薄雾 + 内描边 | 同结构，值来自 token |
| 键盘导航 | 不改 Tab 顺序；抽屉关闭、dock 均可达 | 不变 |

### 6.3 主题切换时的重绘（实现注意）

现状只有 `MainWindow.OnThemeChanged` 调了 `CropControl.RefreshTheme()`（[`MainWindow.axaml.Chrome.cs:718-722`](../../src/AirGlance.App/Views/MainWindow.axaml.Chrome.cs#L718-L722)）。白主题改造要把「切换后需要重绘」的范围固定下来：

- `DualCanvasView` 是缓存实例，主题切换后必须重刷它的硬编码浮层（或把那些值全部换成 `DynamicResource`）。
- `HistogramChart` 在 `Render` 里按 `ActualThemeVariant` 选色（[`HistogramChart.cs:252-255`](../../src/AirGlance.App/Controls/HistogramChart.cs#L252-L255)），切换后需要 `InvalidateVisual()`。
- `ImageViewer` 新增照片描边，也要在主题变化时 `InvalidateVisual()`。
- 新增的 `Chrome*` token 全部通过 `DynamicResource` / `ThemeResources.SetDynamic` 使用，不要缓存 brush。

## 7. 已落地的交互取舍

以下三条不是白色主题的必需项，原型里已经这样做，实现时也按推荐值落地；如果需要回退，改动都很局部：

1. **Coral 加深**：白主题用 `#D1442C`；如果不想改品牌色，就接受按钮/小字对比度 3.7:1（不达 AA）。推荐加深。
2. **新增「浅色」主题项，旧主题改叫「暖色」**：最终采用方案 B，设置里是三项（浅色 / 暖色 / 深色）；中性白显示为「浅色」，原来的暖纸色显示为「暖色」，旧设置仍打开暖纸外观。
3. **编辑/裁剪时隐藏 dock**：现在编辑抽屉贴底（`bottom: 0`），和 dock 底部左侧有 18 px 重叠；原型里改为抽屉下边距 22 px + 隐藏 dock，编辑态只保留抽屉底部的取消/导出按钮。推荐这样做，但这是一处交互变化；如果不想动，可保留现状，只在白主题里把抽屉底边留 22 px。

另外两个既有问题，建议明确「本次做/不做」：

- **棋盘格开关未接线**：`CheckerboardEnabled` 在 VM 里存在、`ImageViewer` 有属性，但两者没有绑定，`CheckerLight/DarkBrush` 也从未赋值，所以透明图片现在没有棋盘格（[`ImageViewer.cs:76-80`](../../src/AirGlance.App/Controls/ImageViewer.cs#L76-L80)、[`MainWindowViewModel.cs:132`](../../src/AirGlance.App/ViewModels/MainWindowViewModel.cs#L132)）。白主题画布更亮，透明 PNG 会更像「浮在灰底上」。建议顺手接线（约 0.5 天），或明确本次不做。
- **上下文菜单仍是 Fluent 默认**：不单独做样式，只换 Fluent brush 覆盖；如果要求菜单也完全统一，需要额外设计（不在本稿范围）。

## 8. 落地方式（已采用方案 B）

### 8.1 主题模型

- `Colors.axaml` 的 `ThemeDictionaries` 现在有三套：
  - `Light` 原生 variant：**中性白主题**（Paper `#FFFFFF` / Canvas `#EDF0F4` / 白色浮层），供界面「浅色」使用；
  - `{x:Static services:ThemeService.WarmVariant}`：**暖纸主题**（Paper `#F1EEE7` / Canvas `#EAE5DC` / 深色玻璃浮层），`ThemeVariant` 为 `new("Warm", ThemeVariant.Light)`；
  - `Dark`：深色主题。
  三套字典的 key 集合完全一致，包括 12 个 `Chrome*` token 与 BoxShadows、胶片条/双画布身份 token、`ControlBorder`、`PhotoFrame`。
- `ThemeService`：持久化值 `White` / `Warm` / `Dark`；`LightMode = "White"`（中性白，界面「浅色」），`PaperMode = "Warm"`（暖纸，界面「暖色」）；旧设置里的 `Light` 或 `System` 迁移为 `Warm`；静态 `WarmVariant` 继承 Light；`NextMode` 提供浅色 → 深色 → 暖色 → 浅色的循环。
- `AppSettings.Normalize` 接受 `"White"` / `"Warm"` / `"Dark"`，把旧 `"Light"` 和 `"System"` 迁移为 `"Warm"`；`SettingsViewModel` 索引映射为 0 浅色(White) / 1 暖色(Warm) / 2 Dark；`SettingsWindow` 下拉三项；`L.ThemeLight` / `L.ThemeWarm` / `L.ThemeDark`、`L.SwitchToLight` / `L.SwitchToWarm` / `L.SwitchToDark` 为界面文案。
- 窗口主题按钮使用 `NextMode`：浅色 → 深色 → 暖色 → 浅色；图标和 tooltip 随当前主题/目标更新。

### 8.2 视觉层

- 把 `Controls.axaml`、`MainWindow.axaml.Chrome.cs`、`FilmstripView.axaml`、`DualCanvasView.*`、`EditExportDialog.cs`、`MainWindow.axaml.Edit.cs` 里的硬编码深色值替换成 `Chrome*` token：暖色主题取原来的深色玻璃值（观感不变），浅色主题取白色浮层值；`ImageViewer` 加照片描边；`HistogramChart` tooltip 跟随主题。
- `App.axaml` 的 `FluentTheme.Palettes` 为 Light / Dark 指定 Coral accent；白色自定义 variant 继承 Light，因此 Fluent 开关键/复选框也会跟随，accent 取 Light 的 `#E3563B`。
- 文档与截图：README / README.zh-CN、CHANGELOG、`docs/architecture*.md`、本稿；README 截图使用浅色（中性白）主题，并在截图区注明暖色主题保留原暖纸配色。

## 9. 实现影响与验收

### 9.1 改动面（方案 B）

| 区域 | 文件 | 改动 |
| --- | --- | --- |
| token | `Styles/Colors.axaml` | 恢复 Light 暖纸色并补 `Chrome*`（取原深色玻璃值）；新增 White 自定义 variant 字典（白色值）；Dark 补 `Chrome*`；Fluent 覆盖值同步 |
| 主题机制 | `Services/ThemeService.cs`、`Core/Storage/AppSettings.cs`、`ViewModels/SettingsViewModel.cs`、`Views/SettingsWindow.axaml`、`Services/LocalizationService.cs`、`Styles/Icons.axaml` | `LightMode`(White) / `PaperMode`(Warm) + 自定义 `WarmVariant`、`NextMode` 三态循环、`IconWarm`、三项索引映射、下拉三项、旧值迁移 |
| 浮层样式 | `Styles/Controls.axaml` | overlay-chip / dock / nav / window-tool / filmstrip / toast / fullscreen hint / dual-menu 等硬编码值 → token（约 30 处） |
| 代码构建浮层 | `Views/MainWindow.axaml.Chrome.cs` | 文件夹图标白描边、文件分隔线、页码色、loading chip、crop tags、toast 文字 |
| 胶片条 | `Views/FilmstripView.axaml` | 收起图标、缩略图 matte、文件名条、多选覆盖层 |
| 双画布 | `Views/DualCanvasView.Chrome.cs`、`.Menu.cs`、`.Filmstrip.cs`、`.Panes.cs`、`.Info.cs`、`Controls.axaml` 双画布段 | 全部 `Chrome*` 化；A/B 身份色保留 |
| 抽屉/对话框 | `Controls/EditPanelView.cs`（已走 token）、`CropToolbarView.cs`（已走 token）、`Views/EditExportDialog.cs`、`Views/MainWindow.axaml.Edit.cs` | 遮罩改中性；Fluent accent 覆盖取当前主题值；面板投影中性化 |
| 分析 | `Controls/HistogramChart.cs`、`Views/AnalysisPanelView.axaml` | tooltip 白底；R/G/B 通道色保留浅色分支；无新语义色 |
| 查看器 | `Controls/ImageViewer.cs` | 照片 1 px `PhotoFrame` 描边 + 两层低透明度外圈模拟柔和投影；全屏关闭；主题切换 `InvalidateVisual()`；棋盘格按 `Metadata.HasAlpha` 启用 |
| 文档/测试 | `README*`、`CHANGELOG.md`、`docs/architecture*`、`tests` 若干 | 见 9.2 |

估算（方案 B，熟悉代码的前提下）：token + 主题机制 1 天；浮层/双画布 token 化 1.5–2 天；抽屉/对话框/分析 1 天；照片描边 + 棋盘格 0.5 天；测试/文档/截图 0.5–1 天；Windows/macOS/Linux 视觉回归 1 天。合计约 **6–8 人日**。

### 9.2 测试与文档

- 需更新的测试：`SettingsServiceTests`（主题字符串断言）、`DialogTests.Settings_window_loads_and_applies_changes`（索引 → Dark 的假设）、`MainWindowTests.Theme_button_swaps_between_sun_and_moon`（若改文案/图标）、`MainWindowTests` 里断言字面色 `#332E6F63` 的用例（若该值被 token 化）、`IconGeometryTests`（若新增图标）、`LocalizationCatalogTests`（新增/改名文案）。
- 需更新文案：`README.md` / `README.zh-CN.md` 的主题说明与截图说明；`CHANGELOG.md`；`docs/architecture.md` / `docs/architecture.zh-CN.md` 的主题段。
- 本稿与 [dark-edit-export-crop.md](dark-edit-export-crop.md) 的 token 表需要互相引用，避免两套「深色 token」描述漂移。

### 9.3 验收清单

- [x] 设置里主题三项可用；切换即时生效；重启后保留；主题始终显式，不随 OS 变化。
- [x] 白色主题下，顶部 chip / dock / 胶片条 / 箭头 / 窗口按钮全部是白色浮层，且在纯白照片与高亮照片上仍清晰（用 §3.6 的浅色示例验证）。
- [x] 抽屉、编辑、导出、设置、快捷键、消息窗、双击画布菜单、分析抽屉都是白表面；不出现漏网的深色块。
- [x] 照片有 1 px 描边 + 投影；无图空状态、全屏没有描边。
- [x] Coral / OnCoral / accent hover / 选中态 / focus ring 在白底与暗色主题下都达到上表对比度。
- [x] 双画布 A/B 身份色、激活框、pane 导航、双胶片条、A/B 菜单在白色主题下可区分。
- [x] 深色主题逐像素对比改动前（除必要的 `Chrome*` 重构外不应有视觉差）；全屏仍为 `#0D1116`。
- [x] 主题切换不重置缩放/抽屉/双画布；无可见闪烁；无新增图片解码开销。
- [x] 测试通过；README / CHANGELOG / architecture 文档更新；旧截图不残留错误引用。

## 10. 截图索引

| 文件 | 状态 | 说明 |
| --- | --- | --- |
| [white-theme-compare.webp](white-theme-compare.webp) | 对比 | 现状 Light vs 提案 White，同一张图片 |
| [white-theme-viewer.webp](white-theme-viewer.webp) | 看图 | 默认/悬停控件 |
| [white-theme-filmstrip.webp](white-theme-filmstrip.webp) | 胶片条 | 抽屉 + 当前/多选样式 |
| [white-theme-info.webp](white-theme-info.webp) | 信息 | 三组字段 |
| [white-theme-analysis.webp](white-theme-analysis.webp) | 分析 | 直方图 / 统计 / 色调区域 |
| [white-theme-dual.webp](white-theme-dual.webp) | 双画布 | A 激活，B 未激活 |
| [white-theme-edit.webp](white-theme-edit.webp) | 编辑 | 变换 / 裁剪 / 导出入口 |
| [white-theme-export.webp](white-theme-export.webp) | 导出 | 790 × 596 模态 |
| [white-theme-empty.webp](white-theme-empty.webp) | 空状态 | 打开入口卡片 |
| [white-theme-fullscreen.webp](white-theme-fullscreen.webp) | 全屏 | 保持深色，仅 Esc 提示 |
| [white-theme-settings.webp](white-theme-settings.webp) | 设置 | 主题下拉显示「白色」（示意） |
| [white-theme-states.webp](white-theme-states.webp) | 组件板 | 浮层 / dock / 胶片条 / 控件 / 提示 / token |

原型：[white-theme.html](white-theme.html)。重新出图：

```bash
msedge --headless=new --disable-gpu --hide-scrollbars --window-size=1240,860 \
  --screenshot=white-theme-viewer.png \
  "file:///绝对路径/docs/design/white-theme.html?ui=0&theme=white&state=viewer"
```

`state` 可选：`viewer` / `filmstrip` / `info` / `analysis` / `dual` / `edit` / `export` / `empty` / `fullscreen` / `settings` / `states`；`theme` 可选 `white` / `paper` / `dark`（`paper` 仅用于对照现状）。

## 10.1 实现截图与差异

真实应用截图（`PrintWindow` 捕获，1240 × 860 窗口；全屏为 1920 × 1080）。示例图片在临时目录生成，不进入仓库。

| 场景 | 实现截图 |
| --- | --- |
| 看图 | [white-theme-implemented-viewer.webp](white-theme-implemented-viewer.webp) |
| 胶片条 | [white-theme-implemented-filmstrip.webp](white-theme-implemented-filmstrip.webp) |
| 信息抽屉 | [white-theme-implemented-info.webp](white-theme-implemented-info.webp) |
| 分析抽屉 | [implemented-analysis-histogram.webp](implemented-analysis-histogram.webp) |
| 双画布 | [white-theme-implemented-dual.webp](white-theme-implemented-dual.webp) |
| 编辑抽屉 | [white-theme-implemented-edit.webp](white-theme-implemented-edit.webp) |
| 导出副本 | [white-theme-implemented-export.webp](white-theme-implemented-export.webp) |
| 设置窗口 | [white-theme-implemented-settings.webp](white-theme-implemented-settings.webp) |
| 空状态 | [white-theme-implemented-empty.webp](white-theme-implemented-empty.webp) |
| 全屏 | [white-theme-implemented-fullscreen.webp](white-theme-implemented-fullscreen.webp) |
| 透明图片 + 棋盘格 | [white-theme-implemented-checkerboard.webp](white-theme-implemented-checkerboard.webp) |
| 深色回归 | [white-theme-implemented-dark.webp](white-theme-implemented-dark.webp) |
| 暖色（原浅色，保留） | [white-theme-implemented-light.webp](white-theme-implemented-light.webp) |
| 暖色 · 设置 | [white-theme-implemented-light-settings.webp](white-theme-implemented-light-settings.webp) |

实现与设计稿的差异（都是实现约束或顺手修正，不影响视觉方向）：

1. **照片投影**：`ImageViewer` 是自绘控件，没有 `BoxShadow` 的等价物；实现为 1 px `PhotoFrame` 描边 + 两层 18%/8% 透明度的外圈描边来模拟柔和投影。只在浅色（中性白）主题显示；暖色和深色主题下 `PhotoFrame` 为透明，全屏时关闭。
2. **编辑抽屉**：`MainWindow` 原本给 `EditPanel` 设了 `Margin(0,82,22,0)`，而 `EditPanelView` 内部的 Border 已经带 `top 82 / right 22` 的定位，两者叠加导致实际渲染在 top 164 / right 44。实现时删掉了外层重复 Margin，并在编辑态隐藏底部 dock，抽屉恢复为 top 82 / right 22 的浮层。
3. **Fluent 开关键**：设置里的 `ToggleSwitch` 是 Fluent 控件，原先取系统 accent（蓝色）。在 `App.axaml` 的 `FluentTheme.Palettes` 里为 Light/Dark 显式设置 `Accent`（`#D1442C` / `#FF6B4E`）后，开关键、复选框、滑块和焦点都使用珊瑚色。
4. **棋盘格**：主查看器只在 `Metadata.HasAlpha` 时启用棋盘格；双画布每个 pane 按各自的元数据判断。不透明 JPEG 不会多一次填充，避免既有性能回归。
5. **三主题与文案**：界面显示「浅色 / 暖色 / 深色」，没有「跟随系统」；浅色是中性白（持久化 `White`），暖色是原来的暖纸（持久化 `Warm`；旧设置里的 `Light` 和 `System` 自动迁移为 `Warm`，新安装默认浅色）。窗口主题按钮按 浅色 → 深色 → 暖色 → 浅色 循环，图标随当前主题变化；暖色图标选的是候选 B「低日 / 日落」（完整太阳压在地平线上，只有顶部光线），候选见 [theme-icon-options.webp](theme-icon-options.webp)。
6. **编辑抽屉内容**：实际控件只有「变换 / 裁剪 / 取消 / 导出」四块，没有原型里额外画的导出入口卡片；截图按实际控件，不为此新增功能。
7. **截图更新**：README 截图改为浅色（中性白）主题，并在截图区注明暖色保留原暖纸配色；`analysis-menu.md` 的分析截图也重拍为浅色。`implemented-dark.webp`、`implemented-fullscreen.webp` 及 `implemented-analysis-menu.webp` 保持原样，因为深色/全屏行为未变。
8. **原型与实现的尺寸差**：原型是 1240 × 860 的静态复刻；真实窗口在 100% DPI 下图片以 fit 71% 显示，原型为了和旧截图对齐使用 100% 构图，因此图片留白比例略有区别，布局规则一致。
9. **Fluent accent 统一取 Light 调色板的 `#D1442C`**：Avalonia 的 `FluentTheme.Palettes` 不支持为自定义 variant 单独定义调色板，暖色主题继承 Light palette，因此它的 Fluent 开关键/复选框/焦点也用 `#D1442C`；暖色主题自己的控件仍是 `#E3563B`。两者都是珊瑚色，视觉差异很小；如果需要完全一致，可在切换主题时动态改 Light palette 的 Accent。

## 11. 不在本稿范围

- 高对比度 / 系统强调色跟随（0.7.1 已明确移除高对比度）。
- 新图标、新快捷键、新设置项。
- 信息架构、工具栏顺序、窗口布局调整。
- macOS 原生标题栏/红绿灯的动态配色（系统负责）；Linux 窗口管理器边框（系统负责）。
