# AirGlance Microsoft Store 更新包说明：0.8.4

## 包信息

| 项目 | 值 |
| --- | --- |
| 应用版本 | `0.8.4`（`ProductVersion 0.8.4+21fdb394e348d69f25393eee8911ddaf7a513fdf`） |
| Store 包版本 | `1.0.9.0`（上次 Store 包为 `1.0.8.0`，对应应用 `0.8.3`） |
| 架构 | `x64` |
| 文件 | `artifacts/msix-0.8.4/AirGlance_1.0.9.0_x64.msix` |
| 大小 | 21.79 MiB（22,851,663 字节） |
| SHA-256 | `B645F311CCF9E67939DB0D25EB3468825D78183D2B5BB90CCB47DBFCB2230487` |
| 签名 | **未签名**；Microsoft Store 认证通过后由 Store 重新签名 |

包内确认包含（11 个 payload 文件；解包后另有清单/block map/内容类型）：

- `AirGlance.exe` — 0.8.4 NativeAOT（34,232,320 字节，ProductVersion
  `0.8.4+21fdb394e348d69f25393eee8911ddaf7a513fdf`）
- `airglance_avif.dll` — libavif 1.4.2 + dav1d 1.5.5 的 Windows x64 解码器
- `libSkiaSharp.dll`、`libHarfBuzzSharp.dll`、`av_libglesv2.dll`
- `Assets/` 下的四个 logo、`LICENSE`、`THIRD-PARTY-NOTICES.md`
- `AppxManifest.xml`：版本 `1.0.9.0`、架构 `x64`、标识 `RyzenWang.AirGlance`、
  publisher identity 未变（`CN=D87D6846-5A2B-4D82-BDB7-8E739EB3F35B`），
  14 个图像扩展名关联保留
  （jpg/jpeg/jfif/png/webp/bmp/gif/ico/tif/tiff/avif/psd/psb/svg），`runFullTrust`
  能力保留

构建命令：

```powershell
./packaging/scripts/pack.ps1 `
  -Runtime win-x64 `
  -Aot `
  -Msix `
  -MsixVersion 1.0.9.0 `
  -OutputDir artifacts/msix-0.8.4
```

应用版本从 `Directory.Build.props` 读取为 `0.8.4`。tag `v0.8.4` 指向 `022fd84`；
本包在 `21fdb39` 上构建，两者之间只有一处测试代码改动
（`MainWindowTests.cs` 中双屏标题栏断言的等待逻辑），产品代码完全相同，因此
这个包与 tag 发布的内容一致。同一次构建还会产出
`artifacts/msix-0.8.4/AirGlance-0.8.4-win-x64.zip`（21.22 MiB，SHA-256
`EC03C9DC0DAB7D53F768988C31CF906E147FD80CB486E31DE1C99528888C6B00`），它只是
pack.ps1 的附带产物，Store 上传只用 `.msix`。

## Store 列表用的「此版本新增功能」

Partner Center 的「此版本的新增功能」每个语言上限 1500 字符。下面两段可直接复制，纯文本、无 Markdown。

### English（English (United States) listing）

```text
AirGlance 0.8.4 fixes how two kinds of images look and adds one piece of information to the file bar.

Colour mode: the file chip now shows whether an image is RGB, CMYK, Grayscale or Indexed, next to the pixel size. The information panel lists the mode for every format, and each pane in the split view shows it too.

Accurate CMYK: a CMYK JPEG that carries no colour profile used to be converted with a simple ink formula, which made every colour far more vivid than it looks in Photoshop. These files are now converted through a standard press profile, so a print-oriented image looks the way it should. Files that state their own profile are decoded exactly as before.

Faster animations: a long animated GIF opens immediately and plays at full resolution. Previously every frame was decoded before the first one appeared, so a 354-frame GIF took about 20 seconds to open and then played at a reduced size. Frames are now decoded as they are shown.
```

### 中文（Chinese (Simplified) listing）

```text
AirGlance 0.8.4 改进了两类图片的显示效果，并在文件栏上多显示一项信息。

色彩模式：文件栏现在在像素尺寸旁显示图片是 RGB、CMYK、灰度还是索引色。信息面板对所有格式都会列出色彩模式，分屏浏览时左右两侧的标题栏也会显示。

CMYK 颜色更准：没有内嵌色彩配置文件的 CMYK JPEG 过去按简单的油墨换算，颜色比 Photoshop 里艳得多。现在这类文件按标准印刷配置文件转换，印刷取向的图片观感恢复正常。自带配置文件的文件，解码方式与之前完全一致。

动画打开更快：长动画 GIF 现在立即打开，并以原始分辨率播放。过去要先解码全部帧才显示第一帧，一个 354 帧的 GIF 需要约 20 秒才能打开，之后还以降低后的分辨率播放。现在按需逐帧解码。
```

## 距离上次 Store 版本更新了什么

上次 `1.0.8.0` = 应用 `0.8.3`；本次 `1.0.9.0` = 应用 `0.8.4`。

### 0.8.4：动画流式解码、无配置文件 CMYK 的颜色、色彩模式显示

1. **动画 GIF 改为流式解码**：过去每一帧都以独立的解码请求读取，每次请求都要
   重放它之前的全部帧，帧数越多越慢，一个 354 帧的 1120×760 GIF 打开需要
   21.9 秒；解完之后还会被压进 24 MP 的总预算，每帧从 1120×760 缩到 316×214
   再放大显示。现在交给 Skia「上一帧已经在缓冲区里」的信息，逐帧增量解码，
   打开只读 codec 头（32 ms）、首帧 4 ms、整段 354 帧 195 ms，并且保持原始分辨率。
   实测最后一帧与 Pillow 逐像素一致。
2. **没有色彩配置文件的 CMYK JPEG 按印刷空间转换**：libjpeg 在缺配置文件时会退回
   油墨补色换算，把每种油墨都渲染成饱和原色（纯青得到 `(0, 255, 255)`，而印刷
   空间是 `(0, 174, 239)`）。现在这类文件会以内置的 CC0 印刷配置文件
   （CGATS001Compat-v2，按 Adobe SWOP v2 建模）作为 APP2 分段注入内存副本后交给
   Skia 转换，四个油墨色块与 LittleCMS 的差距在 2 个码值以内。自带配置文件的
   文件不受影响，信息面板会把替代的空间标注为「推定」。
3. **文件栏显示色彩模式**：单屏顶部文件条在像素尺寸和缩放之间显示
   RGB / CMYK / 灰度 / 索引色；信息面板对所有格式列出色彩模式；分屏模式下每侧
   标题栏也会显示——空间不够时先丢像素尺寸、保留色彩模式，两者都放得下时同时显示。

### 已知限制（提交时可在“给认证团队的说明”中保留）

- PSD/PSB 仍只是合并图预览，不提供图层、智能对象、文字或效果编辑。
- AVIF 只显示第一帧，不能导出 AVIF；HEIC/HEIF 和相机 RAW 显影仍不支持。
- Windows arm64 归档不含 AVIF 解码器（P0-7）；本次 Store 提交只提供 x64。
- 主题只有浅色 / 暖色 / 深色三选一，不跟随系统。
- 包未签名；本地安装需要自签测试证书，正式分发由 Store 签名。

## 上传前检查

- 在 Partner Center 确认包标识和 Publisher 与清单一致。
- 每个提交必须使用新的四段包版本；本次为 `1.0.9.0`（上次 `1.0.8.0`）。
- 上传未签名 `.msix`，由 Store 认证后重新签名。
- 本地 WACK 对未签名包只能做有限检查；正式提交前按
  [README.md](README.md#wack-self-test) 在干净 VM 上完成安装和 WACK。
- 本次 Store 提交为 x64；ARM64 便携包仍走 GitHub Release。
