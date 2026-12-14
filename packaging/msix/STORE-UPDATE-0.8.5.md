# AirGlance Microsoft Store 更新包说明：0.8.5

## 包信息

| 项目 | 值 |
| --- | --- |
| 应用版本 | `0.8.5`（`ProductVersion 0.8.5+924e8ba3a9802283bf439196d4ebe44193ea2943`） |
| Store 包版本 | `1.0.10.0`（上次 Store 包为 `1.0.9.0`，对应应用 `0.8.4`） |
| 架构 | `x64` |
| 文件 | `artifacts/msix-0.8.5/AirGlance_1.0.10.0_x64.msix` |
| 大小 | 21.86 MiB（22,918,558 字节） |
| SHA-256 | `9F6D442F0E6B24ECE4F48760D2C32D0C3DA24049DA33C86BE2DD075F31CF8A32` |
| 签名 | **未签名**；Microsoft Store 认证通过后由 Store 重新签名 |

包内确认包含（11 个 payload 文件；解包后另有清单/block map/内容类型）：

- `AirGlance.exe` — 0.8.5 NativeAOT（34,313,216 字节，`FileVersion 0.8.5.0`，
  `ProductVersion 0.8.5+924e8ba3a9802283bf439196d4ebe44193ea2943`，与 `v0.8.5` 指向的提交一致）
- `airglance_avif.dll` — libavif 1.4.2 + dav1d 1.5.5 的 Windows x64 解码器
- `libSkiaSharp.dll`、`libHarfBuzzSharp.dll`、`av_libglesv2.dll`
- `Assets/` 下的四个 logo、`LICENSE`、`THIRD-PARTY-NOTICES.md`
- `AppxManifest.xml`：版本 `1.0.10.0`、架构 `x64`、标识 `RyzenWang.AirGlance`、
  publisher identity 未变（`CN=D87D6846-5A2B-4D82-BDB7-8E739EB3F35B`），
  14 个图像扩展名关联保留
  （jpg/jpeg/jfif/png/webp/bmp/gif/ico/tif/tiff/avif/psd/psb/svg），`runFullTrust`
  能力保留；除 `Identity/@Version` 外与 0.8.4 的清单逐行相同

构建命令：

```powershell
./packaging/scripts/pack.ps1 `
  -Runtime win-x64 `
  -Aot `
  -Msix `
  -MsixVersion 1.0.10.0 `
  -OutputDir artifacts/msix-0.8.5
```

应用版本从 `Directory.Build.props` 读取为 `0.8.5`。tag `v0.8.5` 指向 `924e8ba`，
本包就在 `924e8ba` 上构建（`ProductVersion` 的哈希即该提交）；产品代码与 tag 发布的
内容完全一致，之后的提交只改清单版本与 Store 说明文档。同一次构建还会产出
`artifacts/msix-0.8.5/AirGlance-0.8.5-win-x64.zip`（22,307,386 字节，SHA-256
`83528999ec2525994571a29e2cb561bb08733f879d41b1bfa559293503c90ad3`），它只是
pack.ps1 的附带产物，Store 上传只用 `.msix`。

## Store 列表用的「此版本新增功能」

Partner Center 的「此版本的新增功能」每个语言上限 1500 字符。下面两段可直接复制，纯文本、无 Markdown。

### English（English (United States) listing）

```text
AirGlance 0.8.5 makes CMYK PSD files match Photoshop, explains a PSD that only has spot inks, and lets files without a profile follow your own press space.

Accurate CMYK PSDs: a CMYK PSD used to be converted with a simple ink formula or a fixed press table, so colours looked far too vivid, and a document tagged Japan Color came out like SWOP — visibly lighter. Each PSD is now converted through the profile it names; files with no profile fall back to the built-in CGATS001 space. Against Photoshop's own export the average difference is under 1 ΔE00.

Spot channels: a PSD whose artwork lives only in spot inks now says so — the information panel lists its extra channels, and a message explains the white canvas.

Assumed CMYK space: Settings → Color lets you choose the press profile used for CMYK images that carry no profile, such as the working space your Photoshop uses. Untagged files then match Photoshop; files with their own profile are unchanged.
```

### 中文（Chinese (Simplified) listing）

```text
AirGlance 0.8.5 让 CMYK PSD 的颜色与 Photoshop 一致，对只含专色的 PSD 给出说明，并允许没有配置文件的图片按你指定的印刷空间显示。

CMYK PSD 颜色更准：过去 CMYK PSD 按简单的油墨换算或固定的印刷查找表转换，颜色偏艳，标为 Japan Color 的文档还会被当成 SWOP，整体偏亮。现在每个 PSD 都按它声明的配置文件转换；没有配置文件的用内置的 CGATS001。与 Photoshop 自己的导出相比，平均色差不到 1 ΔE00。

专色通道：画面只存在于专色里的 PSD 不再只显示一张没有解释的白图——信息面板会列出额外通道，并用一句提示说明原因。

未嵌配置的 CMYK 文件假定空间：在「设置 → 色彩」里可以为没有配置文件的 CMYK 图片选择假定的印刷配置，例如 Photoshop 所用的工作空间。未嵌配置的文件会随之与 Photoshop 对齐；自带配置的文件不受影响。
```

## 距离上次 Store 版本更新了什么

上次 `1.0.9.0` = 应用 `0.8.4`；本次 `1.0.10.0` = 应用 `0.8.5`。

### 0.8.5：CMYK PSD 的颜色与 Photoshop 对齐、专色提示、假定 CMYK 空间

前三项是这次 0.8.5 的全部改动，都围绕 CMYK：

1. **CMYK PSD 改为印刷空间转换。** 之前 PSD 的四个版直接用油墨补色换算，每种油墨
   都成了饱和原色，颜色比 Photoshop 艳得多（印刷照片与 LittleCMS 平均差 38 个码值）。
   现在默认按内置 CC0 印刷配置（CGATS001，按 SWOP v2 建模）采样出的 11⁴ 查找表做四维
   插值；与 LittleCMS 相比平均差 0.2、最大 2 个码值。
2. **CMYK PSD 按文件自带的配置文件转换。** 固定查找表会把标为 Japan Color 2001 Coated
   的文档当成 SWOP，整体偏亮（平均 9.5 个码值、最大 26）。现在直接求值文件内嵌配置
   的 A2B0（lut16Type）表，把 PCS Lab(D50) 转成 sRGB。与 Photoshop 26.6.1 的导出对比：
   内嵌 SWOP v2、CGATS001、Japan Color 2001 Coated 的样本 ΔE00 平均 0.66–0.88、
   最大 2.21，全部像素小于 3；带不支持的配置形式或没有配置的仍回退到内置表，信息面板
   会标明用的是哪一张。
3. **专色通道提示。** 有的 PSD 彩色版是空的、画面只在专色通道里（Photoshop 屏幕上会把
   专色当作额外油墨画出来）。信息面板新增「额外通道 · N（未合成）」，彩色版为空白时
   加载后会提示原因。专色仍不参与合成，这只解释白图。
4. **设置 → 色彩 →「未嵌配置的 CMYK 文件假定空间」。** 没有配置文件的 CMYK 图像按假定
   的印刷空间显示，内置仍为 CGATS001。现在可以选一张本机 ICC 配置文件（例如便携版
   Photoshop 自带的 `JapanColor2001Coated.icc`），选择立即生效、写入设置并在下次启动
   沿用；选完后当前打开的图像即时重绘。未嵌配置的印刷照片与 Photoshop 的差距从
   ΔE00 平均 6.17 / 最大 10.72 降到 0.77 / 2.20；自带配置的文件不变。不接受非 ICC、
   非 CMYK 或非 lut16Type 形式的配置，并保持原选择。

### 已知限制（提交时可在“给认证团队的说明”中保留）

- PSD/PSB 仍只是合并图预览，不提供图层、智能对象、文字或效果编辑；专色通道不合成（已提示）。
- 假定空间只接受 lut16Type（mft2）、Lab PCS 的 CMYK 配置；其它形式会被拒绝，未嵌配置的文件仍用内置 CGATS001。
- AVIF 只显示第一帧，不能导出 AVIF；HEIC/HEIF 和相机 RAW 显影仍不支持。
- Windows arm64 归档不含 AVIF 解码器（P0-7）；本次 Store 提交只提供 x64。
- 主题只有浅色 / 暖色 / 深色三选一，不跟随系统。
- 包未签名；本地安装需要自签测试证书，正式分发由 Store 签名。

## 上传前检查

- 在 Partner Center 确认包标识和 Publisher 与清单一致。
- 每个提交必须使用新的四段包版本；本次为 `1.0.10.0`（上次 `1.0.9.0`）。
- 上传未签名 `.msix`，由 Store 认证后重新签名。
- 本地 WACK 对未签名包只能做有限检查；正式提交前按
  [README.md](README.md#wack-self-test) 在干净 VM 上完成安装和 WACK。
- 本次 Store 提交为 x64；ARM64 便携包仍走 GitHub Release。
