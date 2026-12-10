# AirGlance Microsoft Store 更新包说明：0.8.3

## 包信息

| 项目 | 值 |
| --- | --- |
| 应用版本 | `0.8.3`（`ProductVersion 0.8.3+92d0d5e`，tag `v0.8.3`） |
| Store 包版本 | `1.0.8.0`（上次 Store 包为 `1.0.7.0`，对应应用 `0.8.2`） |
| 架构 | `x64` |
| 文件 | `artifacts/msix-0.8.3/AirGlance_1.0.8.0_x64.msix` |
| 大小 | 22.20 MiB（23,278,040 字节） |
| SHA-256 | `459E71B5BA48FA7532677209EB383850802E7C6EAFBB681C2634A6C03146E0C0` |
| 签名 | **未签名**；Microsoft Store 认证通过后由 Store 重新签名 |

包内确认包含（11 个 payload 文件；解包后另有清单/block map/内容类型）：

- `AirGlance.exe` — 0.8.3 NativeAOT（34,229,760 字节，ProductVersion `0.8.3+92d0d5e777110e2ee3fd7c8b687d5097a5757161`）
- `airglance_avif.dll` — libavif 1.4.2 + dav1d 1.5.5 的 Windows x64 解码器
- `libSkiaSharp.dll`、`libHarfBuzzSharp.dll`、`av_libglesv2.dll`
- `Assets/` 下的四个 logo、`LICENSE`、`THIRD-PARTY-NOTICES.md`
- `AppxManifest.xml`：版本 `1.0.8.0`、架构 `x64`、标识 `RyzenWang.AirGlance`、publisher identity 未变
  （`CN=D87D6846-5A2B-4D82-BDB7-8E739EB3F35B`），14 个图像扩展名关联保留
  （jpg/jpeg/jfif/png/webp/bmp/gif/ico/tif/tiff/avif/psd/psb/svg），`runFullTrust` 能力保留

构建命令（在 `v0.8.3` 工作树中执行；`-MsixVersion` 只控制 Store 包版本）：

```powershell
./packaging/scripts/pack.ps1 `
  -Runtime win-x64 `
  -Aot `
  -Msix `
  -MsixVersion 1.0.8.0 `
  -OutputDir artifacts/msix-0.8.3
```

应用版本从 `Directory.Build.props` 读取为 `0.8.3`；`ProductVersion` 为
`0.8.3+92d0d5e`，与 tag `v0.8.3` 一致。同一次构建还会产出
`artifacts/msix-0.8.3/AirGlance-0.8.3-win-x64.zip`（SHA-256
`81C892A1FADFCA7972E53FE2E27C2E3C858DBC1368EEA408B22666589B21461E`），它只是
pack.ps1 的附带产物，Store 上传只用 `.msix`。

## Store 列表用的「此版本新增功能」

Partner Center 的「此版本的新增功能」每个语言上限 1500 字符。下面两段可直接复制，纯文本、无 Markdown。

### English（English (United States) listing）

```text
AirGlance 0.8.3 adds a neutral light theme and simplifies how themes work.

Light and Warm: the light appearance now has two palettes. "Light / 浅色" is a neutral light theme with white surfaces and a quiet photo frame; "Warm / 暖色" keeps the original paper palette. Dark is unchanged.

Simpler theme picker: "Follow system" is gone. The Settings window lists Light, Warm and Dark, and the window button cycles Light -> Dark -> Warm while showing the current state.

Also in this version: floating controls (top chips, dock, filmstrip, arrows and dual view) use theme-aware colors, the transparency checkerboard setting now draws, and the edit drawer no longer overlaps the dock. Existing settings that used the old light or follow-system theme open in Warm, so the previous look is preserved.
```

### 中文（Chinese (Simplified) listing）

```text
AirGlance 0.8.3 新增中性浅色主题，并简化了主题选择。

浅色和暖色：浅色外观现在有两套配色。「浅色」是中性白主题，使用白色表面和轻微照片描边；「暖色」保留原来的暖纸配色。深色主题不变。

主题选择更直接：不再提供「跟随系统」。设置窗口列出浅色、暖色和深色，窗口右上角按钮按 浅色 → 深色 → 暖色 循环，并显示当前主题。

本版还包括：顶部浮动控件、底部工具栏、胶片条、左右箭头和双画布使用主题感知颜色；透明背景棋盘格设置现在真正生效；编辑抽屉不再与底部工具栏重叠。原来使用旧浅色或跟随系统的设置会以「暖色」打开，保持之前的外观。
```

## 距离上次 Store 版本更新了什么

上次 `1.0.7.0` = 应用 `0.8.2`；本次 `1.0.8.0` = 应用 `0.8.3`。

### 0.8.3：中性浅色主题、显式三主题与主题感知浮层

1. **新增「浅色」主题**：中性白表面、浅灰画布和白色浮动控件；照片在窗口态带 1 px
   描边和轻微光晕，全屏保持深色画布。原本的暖纸主题保留并改名为「暖色」。
2. **主题选择改为三项显式主题**：浅色 / 暖色 / 深色；移除「跟随系统」，不再读取
   OS 亮暗。旧设置里的 `Light` 或 `System` 会迁移为「暖色」，已有安装保持原来的暖纸外观；
   新安装默认「浅色」。
3. **窗口主题按钮改为三态循环**：浅色 → 深色 → 暖色 → 浅色，图标随当前主题变化
   （浅色太阳、深色月亮、暖色低日/日落），tooltip 指向下一个主题。
4. **浮层颜色 token 化**：顶部 chip、dock、胶片条、左右箭头、双画布、编辑抽屉、加载/提示
   等全部改走共享的 `Chrome*` token；暖色和深色主题保持原有观感，浅色主题使用白色浮层。
5. **其它修正**：透明背景棋盘格设置现在真正参与绘制（只在图片含 alpha 时显示）；
   Fluent 控件的强调色跟随主题；编辑抽屉的双重边距和与底部工具栏重叠的问题已修复。

### 已知限制（提交时可在“给认证团队的说明”中保留）

- PSD/PSB 仍只是合并图预览，不提供图层、智能对象、文字或效果编辑。
- AVIF 只显示第一帧，不能导出 AVIF；HEIC/HEIF 和相机 RAW 显影仍不支持。
- Windows arm64 归档不含 AVIF 解码器（P0-7）；本次 Store 提交只提供 x64。
- 主题不再跟随系统，只有浅色 / 暖色 / 深色三选一。
- 包未签名；本地安装需要自签测试证书，正式分发由 Store 签名。

## 上传前检查

- 在 Partner Center 确认包标识和 Publisher 与清单一致。
- 每个提交必须使用新的四段包版本；本次为 `1.0.8.0`。
- 上传未签名 `.msix`，由 Store 认证后重新签名。
- 本地 WACK 对未签名包只能做有限检查；正式提交前按
  [README.md](README.md#wack-self-test) 在干净 VM 上完成安装和 WACK。
- 本次 Store 提交为 x64；ARM64 便携包仍走 GitHub Release。
