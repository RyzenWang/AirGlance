# AirGlance Microsoft Store 更新包说明：0.8.1

## 包信息

| 项目 | 值 |
| --- | --- |
| 应用版本 | `0.8.1`（`ProductVersion 0.8.1+0f11ad2`，tag `v0.8.1`） |
| Store 包版本 | `1.0.6.0`（上次 Store 包为 `1.0.5.0`，对应应用 `0.8.0`） |
| 架构 | `x64` |
| 文件 | `artifacts/msix-0.8.1/AirGlance_1.0.6.0_x64.msix` |
| 大小 | 22.15 MiB（23,222,108 字节） |
| SHA-256 | `0AE80FCA29C6201AC5136F6F1EDABBA1B578E3F97C75ED8E45E50BE28046C789` |
| 签名 | **未签名**；Microsoft Store 认证通过后由 Store 重新签名 |

包内确认包含（12 个 payload 文件；解包后另有清单/block map）：

- `AirGlance.exe` — 0.8.1 NativeAOT（34,117,632 字节）
- `airglance_avif.dll` — libavif + dav1d 的 Windows x64 解码器
- `libSkiaSharp.dll`、`libHarfBuzzSharp.dll`、`av_libglesv2.dll`
- `Assets/` 下的四个 logo、`LICENSE`、`THIRD-PARTY-NOTICES.md`
- `AppxManifest.xml`：版本 `1.0.6.0`、架构 `x64`、标识 `RyzenWang.AirGlance`、publisher identity 未变
  （`CN=D87D6846-5A2B-4D82-BDB7-8E739EB3F35B`），PSD/PSB 及其余图像文件关联保留

构建命令（在 `v0.8.1` 工作树中执行；`-MsixVersion` 只控制 Store 包版本）：

```powershell
./packaging/scripts/pack.ps1 `
  -Runtime win-x64 `
  -Aot `
  -Msix `
  -MsixVersion 1.0.6.0 `
  -OutputDir artifacts/msix-0.8.1
```

应用版本从 `Directory.Build.props` 读取为 `0.8.1`；`ProductVersion` 为
`0.8.1+0f11ad2`，与 tag `v0.8.1` 一致。

## Store 列表用的「此版本新增功能」

Partner Center 的「此版本的新增功能」每个语言上限 1500 字符。下面两段可直接复制，纯文本、无 Markdown。

### English（English (United States) listing）

```text
AirGlance 0.8.1 adds previews for Photoshop PSD and PSB files, plus a save location picker for edited copies.

PSD/PSB: open the flattened composite Photoshop stores in the file. RGB, grayscale, CMYK, Lab, Duotone, Multichannel, Bitmap and Indexed images are supported, including 8/16/32-bit files, transparency, RGB ICC profiles and embedded thumbnails. The information panel now shows colour mode, layer count, DPI and alpha. PSD/PSB files are preview-only: layers are not rendered or edited.

Export: choose a different folder for an edited copy, see the exact file name before saving, and get a clear warning if the name already exists or the folder is read-only or disconnected.

PSB large-document files and PSD edge cases are included. A file without a merged image uses the embedded thumbnail when one is available.
```

### 中文（Chinese (Simplified) listing）

```text
AirGlance 0.8.1 新增 Photoshop PSD/PSB 预览，以及编辑副本的保存位置选择。

PSD/PSB：显示 Photoshop 存在文件末尾的合并图。支持 RGB、灰度、CMYK、Lab、Duotone、Multichannel、Bitmap 和 Indexed，包含 8/16/32 位、透明通道、RGB ICC 和嵌入缩略图。信息面板新增颜色模式、图层数、分辨率和 alpha。PSD/PSB 仅用于预览，不渲染或编辑图层。

导出：编辑副本可选择其他文件夹，保存前显示完整文件名；重名、只读或断开的文件夹会提前提示并禁用导出。

同时支持 PSB 大文档和 PSD 边界情况；没有合并图时会使用可用的嵌入缩略图。
```

## 距离上次 Store 版本更新了什么

上次 `1.0.5.0` = 应用 `0.8.0`；本次 `1.0.6.0` = 应用 `0.8.1`。

### 0.8.1：PSD/PSB 预览与导出位置

1. **PSD/PSB 只读预览**：显示文件末尾的合并图；图层/蒙版段按长度跳过，
   不解码图层像素，也不做图层合成。
2. **颜色模式与位深**：RGB、灰度、CMYK、Lab、Duotone、Multichannel、
   1 位 Bitmap、8 位 Indexed；8/16/32 位；raw/RLE/ZIP（含 8/16/32 位 prediction）。
3. **透明与颜色**：`Mtrn`/`Mt16`/`Mt32` 合并透明、RGB ICC 转 sRGB；
   CMYK/Lab 的 ICC 仍未应用，颜色为近似换算。
4. **缩略图与元数据**：无合并图或超大文件可使用 1036 缩略图；小尺寸胶片条
   使用 1036 快路径；信息面板显示颜色模式、图层数、DPI 和 alpha。
5. **PSB 大文档**：300,000 px 上限、8 字节图层段长度、4 字节 RLE 行计数。
6. **导出位置**：编辑副本可选择其他文件夹；保存前显示解析后的文件名；
   重名提前提示；只读/断开目录禁用 Export；默认位置不变。

### 已知限制（提交时可在“给认证团队的说明”中保留）

- PSD/PSB 只是合并图预览，不提供图层、智能对象、文字或效果编辑。
- 关闭 Maximize Compatibility 且没有 1036 缩略图的文件仍显示“没有合并图”。
- CMYK/Lab 的 ICC 未应用；16 位输出精度和 100% tile 流式未实现。
- 32 位 HDR 高光目前裁剪，没有 HDR toning 控制。

## 上传前检查

- 在 Partner Center 确认包标识和 Publisher 与清单一致。
- 每个提交必须使用新的四段包版本；本次为 `1.0.6.0`。
- 上传未签名 `.msix`，由 Store 认证后重新签名。
- 本地 WACK 对未签名包只能做有限检查；正式提交前按
  [README.md](README.md#wack-self-test) 在干净 VM 上完成安装和 WACK。
- 本次 Store 提交为 x64；ARM64 便携包仍走 GitHub Release。
