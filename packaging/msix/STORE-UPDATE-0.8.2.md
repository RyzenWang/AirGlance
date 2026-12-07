# AirGlance Microsoft Store 更新包说明：0.8.2

## 包信息

| 项目 | 值 |
| --- | --- |
| 应用版本 | `0.8.2`（`ProductVersion 0.8.2+0885380`，tag `v0.8.2`） |
| Store 包版本 | `1.0.7.0`（上次 Store 包为 `1.0.6.0`，对应应用 `0.8.1`） |
| 架构 | `x64` |
| 文件 | `artifacts/msix-0.8.2/AirGlance_1.0.7.0_x64.msix` |
| 大小 | 22.13 MiB（23,202,081 字节） |
| SHA-256 | `017493EA2AA4ED11228D043A159AAA0D08638868AA9296CC7FFC51805AF45BAD` |
| 签名 | **未签名**；Microsoft Store 认证通过后由 Store 重新签名 |

包内确认包含（11 个 payload 文件；解包后另有清单/block map/内容类型）：

- `AirGlance.exe` — 0.8.2 NativeAOT（34,114,560 字节，ProductVersion `0.8.2+08853801c6ea05da32994e5e536457646c360d6a`）
- `airglance_avif.dll` — libavif 1.4.2 + dav1d 1.5.5 的 Windows x64 解码器
- `libSkiaSharp.dll`、`libHarfBuzzSharp.dll`、`av_libglesv2.dll`
- `Assets/` 下的四个 logo、`LICENSE`、`THIRD-PARTY-NOTICES.md`
- `AppxManifest.xml`：版本 `1.0.7.0`、架构 `x64`、标识 `RyzenWang.AirGlance`、publisher identity 未变
  （`CN=D87D6846-5A2B-4D82-BDB7-8E739EB3F35B`），14 个图像扩展名关联保留
  （jpg/jpeg/jfif/png/webp/bmp/gif/ico/tif/tiff/avif/psd/psb/svg），`runFullTrust` 能力保留

构建命令（在 `v0.8.2` 工作树中执行；`-MsixVersion` 只控制 Store 包版本）：

```powershell
./packaging/scripts/pack.ps1 `
  -Runtime win-x64 `
  -Aot `
  -Msix `
  -MsixVersion 1.0.7.0 `
  -OutputDir artifacts/msix-0.8.2
```

应用版本从 `Directory.Build.props` 读取为 `0.8.2`；`ProductVersion` 为
`0.8.2+0885380`，与 tag `v0.8.2` 一致。同一次构建还会产出
`artifacts/msix-0.8.2/AirGlance-0.8.2-win-x64.zip`（SHA-256
`6D406CF4172B885CF24FDB9AB82D020F7AC7CC956048D5C38C122FC8252575B8`），它只是
pack.ps1 的附带产物，Store 上传只用 `.msix`。

## Store 列表用的「此版本新增功能」

Partner Center 的「此版本的新增功能」每个语言上限 1500 字符。下面两段可直接复制，纯文本、无 Markdown。

### English（English (United States) listing）

```text
AirGlance 0.8.2 focuses on getting a folder ready to share.

Batch export: select several images in the filmstrip with Ctrl-click or Shift-click and export them together from the right-click menu. Every copy uses the same format, quality, resize and metadata options and is saved as <name>-edited.<ext> without overwriting an existing file.

Capture-date sort: order a folder by the photo's EXIF capture date, ascending or descending. Files without a date fall back to their modified time.

Startup: opening AirGlance without a path now reopens the most recent folder that still exists.

Export: the save dialog remembers the last format, quality, resize and metadata choice. "Save a copy" now uses the same dialog and save-to row as the edited export, so both behave the same.

Also in this version: a crash log in the app cache for support reports, faster image analysis, and shared preview caching between the main canvas and dual view.
```

### 中文（Chinese (Simplified) listing）

```text
AirGlance 0.8.2 让整组照片的整理和导出更顺手。

批量导出：在胶片条中用 Ctrl+单击或 Shift+单击选择多张图片，右键菜单即可一次导出。每份副本沿用同一套格式、质量、缩放和元数据选项，命名为 <name>-edited.<ext>，不会覆盖已有文件。

拍摄日期排序：可按照片 EXIF 拍摄日期升序或降序排列文件夹；没有日期的文件回退到修改时间。

启动：不带路径打开 AirGlance 时，会自动重新打开最近仍存在的文件夹。

导出：保存对话框会记住上次的格式、质量、缩放和元数据选择；「另存副本」与编辑导出使用同一个对话框和“保存到”一行，行为一致。

本版还包括：应用缓存目录中的崩溃日志（便于反馈问题）、更快的图像分析，以及主画布与双画布共享预览缓存。
```

## 距离上次 Store 版本更新了什么

上次 `1.0.6.0` = 应用 `0.8.1`；本次 `1.0.7.0` = 应用 `0.8.2`。

### 0.8.2：批量导出、拍摄日期排序与导出设置记忆

1. **批量导出**：胶片条支持 Ctrl/Shift 多选，右键菜单「导出所选…」一次应用同一套选项；
   每张写为 `<name>-edited.<ext>`，用 `NextAvailablePath` 避免覆盖已有文件。
2. **拍摄日期排序**：排序菜单和设置窗口新增「拍摄日期 / 拍摄日期（最新在前）」；
   读取 EXIF 日期，无日期时回退文件修改时间；排序键每个文件只解析一次。
3. **启动恢复文件夹**：无路径启动时打开最近列表中第一个仍存在的文件夹。
4. **导出设置记忆与统一保存流程**：记住格式、质量、缩放模式/数值和元数据开关；
   「另存副本」改用与编辑导出相同的对话框与“保存到”一行，删除旧的单路径对话框。
5. **性能与诊断**：图像分析去掉第二次全图扫描、调色板采样降到 4,096；主窗口与双画布
   共享预览缓存和缩略图缓存；未处理异常写入缓存目录 `crash.log` 并在 UI 线程弹窗提示。

### 已知限制（提交时可在“给认证团队的说明”中保留）

- PSD/PSB 仍只是合并图预览，不提供图层、智能对象、文字或效果编辑。
- AVIF 只显示第一帧，不能导出 AVIF；HEIC/HEIF 和相机 RAW 显影仍不支持。
- Windows arm64 归档不含 AVIF 解码器（P0-7）；本次 Store 提交只提供 x64。
- 包未签名；本地安装需要自签测试证书，正式分发由 Store 签名。

## 上传前检查

- 在 Partner Center 确认包标识和 Publisher 与清单一致。
- 每个提交必须使用新的四段包版本；本次为 `1.0.7.0`。
- 上传未签名 `.msix`，由 Store 认证后重新签名。
- 本地 WACK 对未签名包只能做有限检查；正式提交前按
  [README.md](README.md#wack-self-test) 在干净 VM 上完成安装和 WACK。
- 本次 Store 提交为 x64；ARM64 便携包仍走 GitHub Release。
