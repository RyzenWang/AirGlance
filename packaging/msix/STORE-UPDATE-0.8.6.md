# AirGlance Microsoft Store 更新包说明：0.8.6

## 包信息

| 项目 | 值 |
| --- | --- |
| 应用版本 | `0.8.6`（`ProductVersion 0.8.6+ec35110f2862d34f89379d61a58abadac0e340fd`） |
| Store 包版本 | `1.0.11.0`（上次 Store 包为 `1.0.10.0`，对应应用 `0.8.5`） |
| 架构 | `x64` |
| 文件 | `artifacts/msix-0.8.6/AirGlance_1.0.11.0_x64.msix` |
| 大小 | 22.31 MiB（23,395,523 字节） |
| SHA-256 | `b1e8d821ae40513b5c788ece46e2a46ffafc748af16d07b38a9bb1c65f4e085a` |
| 签名 | **未签名**；Microsoft Store 认证通过后由 Store 重新签名 |

包内确认包含（11 个 payload 文件；解包后另有清单、block map 和内容类型）：

- `AirGlance.exe` — 0.8.6 NativeAOT（34,441,728 字节、`FileVersion 0.8.6.0`、
  `ProductVersion 0.8.6+ec35110f2862d34f89379d61a58abadac0e340fd`，与 `v0.8.6` 指向的发布提交一致）
- `airglance_avif.dll` — libavif 1.4.2 + dav1d 1.5.5 的 Windows x64 解码器
- `libSkiaSharp.dll`、`libHarfBuzzSharp.dll`、`av_libglesv2.dll`
- `Assets/` 下的四个 logo、`LICENSE`、`THIRD-PARTY-NOTICES.md`
- `AppxManifest.xml`：版本 `1.0.11.0`、架构 `x64`、标识 `RyzenWang.AirGlance`、
  publisher identity 未变（`CN=D87D6846-5A2B-4D82-BDB7-8E739EB3F35B`），
  14 个图像扩展名关联保留
  （avif/bmp/gif/ico/jfif/jpeg/jpg/png/psb/psd/svg/tif/tiff/webp），`runFullTrust`
  能力保留；除 `Identity/@Version` 外与 0.8.5 的清单逐行相同

构建命令：

```powershell
./packaging/scripts/pack.ps1 `
  -Runtime win-x64 `
  -Aot `
  -Msix `
  -MsixVersion 1.0.11.0 `
  -OutputDir artifacts/msix-0.8.6
```

应用版本从 `Directory.Build.props` 读取为 `0.8.6`。tag `v0.8.6` 指向 `ec35110`，
本包就在 `ec35110` 上构建（`ProductVersion` 的哈希即该提交）；产品代码与 tag 发布的
内容完全一致，之后的提交只改清单版本与 Store 说明文档。同一次构建还会产出
`artifacts/msix-0.8.6/AirGlance-0.8.6-win-x64.zip`（23,628,176 字节，SHA-256
`b15ea049da0357e2bc385230748ea4322294cf7095e648384ef37cc26ca1108b`），它只是
pack.ps1 的附带产物，Store 上传只用 `.msix`。

## Store 列表用的「此版本新增功能」

Partner Center 的「此版本的新增功能」每个语言上限 1500 字符。下面两段可直接复制，纯文本、无 Markdown。

### English（English (United States) listing）

```text
AirGlance 0.8.6 adds Minimal mode, Move to Trash, and a set of window and menu refinements.

Minimal mode: hide the window frame, top info chips, window buttons, bottom dock, arrows and side panels, leaving only the image on the canvas. Turn it on from the new dock button, the context menu, M, or Settings → Viewing; press M or Esc to exit. The choice is remembered, window size and zoom stay put, and a short hint shows the exit keys.

Move to Trash: right-click the image or press Delete (Cmd+Backspace on macOS), confirm, and the file goes to the system Recycle Bin or Trash. Failures leave the file untouched; in Dual View only the active pane's image is removed.

Also: the blank strip above the Windows title area now moves the window, context menus have rounded hover styling across all themes, dialog focus rings are polished, and the black focus rectangle that could appear after switching images with the keyboard in Minimal mode is fixed.
```

### 中文（Chinese (Simplified) listing）

```text
AirGlance 0.8.6 新增极简模式、图片移到回收站，并改进了窗口和菜单细节。

极简模式：隐藏窗口边框、顶部信息条、窗口按钮、底部 dock、翻页箭头和侧边面板，只留下图像与画布。可从新的 dock 按钮、右键菜单、M 或“设置 → 查看”开启，按 M 或 Esc 退出。该状态会记住，窗口尺寸与缩放不变，进入时会短暂提示退出按键。

移到回收站：右键图片或按 Delete（macOS 为 ⌘⌫），确认后文件会进入系统回收站 / 废纸篓；失败时不会改动文件，双画布中只处理当前画布的图片。

其他更新：现在可以拖动 Windows 顶部空白带移动窗口；右键菜单在浅色、暖色、深色主题下都有圆角悬停样式；弹窗焦点环更精致；极简模式下用键盘切换图片后可能出现的黑色焦点框也已修复。
```

## 距离上次 Store 版本更新了什么

上次 `1.0.10.0` = 应用 `0.8.5`；本次 `1.0.11.0` = 应用 `0.8.6`。

### 0.8.6：极简模式、图片移到回收站与交互细节

1. **极简模式。** dock 新增极简模式按钮；右键菜单、`M` 快捷键和“设置 → 查看”中的开关
   也能进入同一状态。开启后隐藏窗口边框、顶部信息条、窗口按钮、底部 dock、左右翻页箭头、
   全屏提示和已打开的信息/胶片条/分析面板，只留下图像与画布；`M` / `Esc` 退出，进入时
   底部显示 2.4 秒提示。状态会记住到下次启动，窗口大小、位置、图像尺寸与缩放保持不变。
   顶部留白可拖动/双击最大化，四边与四角有可调整大小的命中区；触发编辑、裁剪、双画布、
   幻灯片或全屏时先退出极简。
2. **移到回收站。** 右键当前图片或按 `Delete`（macOS 为 `⌘⌫`），确认后把当前图片移到
   系统回收站 / 废纸篓；返回失败不会改动文件，也不会回退为永久删除。双画布只删除当前
   激活画布对应的图片，共享文件夹的另一侧同步移除。
3. **窗口与菜单细节。** Windows 顶部空白带和左右留边现在可以拖动窗口，双击可最大化/还原；
   图片右键菜单改为圆角浮层与圆角悬停胶囊，浅色、暖色、深色主题同步更新；删除确认框改为
   半透明 FocusRing，移除了默认黑色焦点框；修复极简模式下用键盘切图后偶发的黑色焦点框，
   并在极简中隐藏照片的细描边。
4. **Windows 便携包**同时发布于 GitHub Releases；本 Store 包为 x64、未签名，由 Store
   认证后重新签名。不包含 MSIX 签名证书，也不改变 Microsoft Store 的包标识与 Publisher。

### 已知限制（提交时可在“给认证团队的说明”中保留）

- PSD/PSB 仍只是合并图预览，不提供图层、智能对象、文字或效果编辑；专色通道不合成（已提示）。
- AVIF 只显示第一帧，不能导出 AVIF；HEIC/HEIF 和相机 RAW 显影仍不支持。
- Windows arm64 归档不含 AVIF 解码器（P0-7）；本次 Store 提交只提供 x64。
- 主题只有浅色 / 暖色 / 深色三选一，不跟随系统。
- 极简模式只作用于单图窗口态；编辑、裁剪、双画布、幻灯片或全屏会先退出极简。
- 包未签名；本地安装需要自签测试证书，正式分发由 Store 签名。

## 上传前检查

- 在 Partner Center 确认包标识和 Publisher 与清单一致。
- 每个提交必须使用新的四段包版本；本次为 `1.0.11.0`（上次 `1.0.10.0`）。
- 上传未签名 `.msix`，由 Store 认证后重新签名。
- 本地 WACK 对未签名包只能做有限检查；正式提交前按
  [README.md](README.md#wack-self-test) 在干净 VM 上完成安装和 WACK。
- 本次 Store 提交为 x64；ARM64 便携包仍走 GitHub Release。
