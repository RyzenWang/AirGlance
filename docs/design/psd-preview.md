# PSD 预览可行性评估

> 状态：已实现（分支 `feature/psd-complete`，0.8.7 包）。只读合并图，纯托管实现；
> 支持 RGB/灰度/CMYK/Lab 8/16 位 raw/RLE/ZIP（8/16 位 prediction）、`Mtrn` alpha、
> RGB ICC 和 1036 缩略图回退，PSD/PSB 都已支持；Bitmap/Indexed/Duotone/Multichannel 和
> 32 位 CMYK/Lab 也已支持；CMYK/Lab ICC、16 位输出和 100% tile 仍在范围外。
> 评估对象是 AirGlance 0.8.0 的源码树。

| 问题 | 结论 |
| --- | --- |
| 可行性 | 可行；PSD 末尾的合并图就是 Photoshop 保存时的最终画面 |
| 范围 | 只读合并图；不做图层合成、图层面板、PSD 写入 |
| 新依赖 | 无；纯托管，AOT/三平台/30 MB 包预算不受影响 |
| 工作量 | MVP 4–6 人日；完整版 15–22 人日 |
| 最大风险 | 关闭 Maximize Compatibility 的 PSD 没有合并图；CMYK/Lab 颜色只能近似 |
| 建议 | 保留 spike 范围，按第 11 节继续补 CMYK/Lab ICC、16 位输出和 100% tile，或用真实文件验收后决定 |

## 结论

1. **技术上没有硬阻塞。** PSD 文件末尾保存了一张 Photoshop 在保存时写入的合并图
   （composite），它就是用户在 Photoshop 里看到的最终画面，包含图层效果、调整图层、
   蒙版和文字栅格化的结果。预览只需要读这张合并图。
2. **关键性能点是跳过图层段。** 一个 10.6 MB、185 层的真实 PSD 里，图层和蒙版段占
   10,274,732 字节（**96.9%**）；合并图在文件末尾。按长度 seek 过去，打开这个文件
   只需要读末尾的一小段。AOT 下这个文件的预览解码是 **10.8 ms**。
3. **不需要新的原生库。** 合并图是“平面通道 + RLE/ZIP”，纯托管就能解；AOT、三平台和
   30 MB 的 zip 预算都不受影响。spike 只增加了约 0.1 MB 的托管代码。
4. **最大的产品限制：关闭 “Maximize Compatibility” 的 PSD 没有合并图。** Adobe 规范
   明确写了这一点（见第 2 节）。这类文件只有图层数据，要预览就必须实现图层合成——
   那是另一个产品。spike 用 `NoComposite` 报明确错误，并提示重新保存。
5. **颜色仍是最大的技术限制。** RGB 的 ICC 可以用 Skia 转到 sRGB；CMYK 已实现倒置 +
   朴素换算，Lab 已实现 D50 近似转换，两者都会与 Photoshop 有偏差。
6. **不建议引入现成解析库。** PsdSharp 默认会缓存所有图层的像素，且用了
   `Activator.CreateInstance`，和 NativeAOT 规则冲突；psd_sdk 只支持 RGB/灰度，且要
   维护六个 RID 的原生构建；Magick.NET 的 Q8 包是 97.19 MB（AnyCPU）或 41.71 MB
   （x64），会撞破 30 MB 的 zip 预算。
7. **Spike 已按该范围执行。** 真实样本验证了合并图存在性、画面和耗时；RGB/灰度/CMYK/Lab
   8/16 位 raw、RLE 与 ZIP、`Mtrn` alpha、RGB ICC 和 1036 回退已能工作，PSD/PSB 都能打开；
   Indexed/Bitmap/Duotone/Multichannel、32 位 CMYK/Lab 和缩略图快路径均已能工作；
   CMYK/Lab ICC、16 位输出和 100% tile 按第 11 节处理。

## 1. 需求边界

“支持 PSD 预览”可以指三件完全不同的事。本评估只推荐第一件：

| 层级 | 内容 | 建议 |
| --- | --- | --- |
| A. 合成图预览 | 显示保存时写入的合并图 | **做**。成本可控，画面与 Photoshop 保存结果一致 |
| B. 图层合成 | 按图层、混合模式、蒙版、效果实时合成 | **不做**。等于实现一个 Photoshop 合成引擎 |
| C. 图层面板 | 列出、显示/隐藏、切换图层 | **不做**。没有 B 的引擎，单独列图层没有意义 |

用户可见行为按 A 定义：

| 场景 | 行为 |
| --- | --- |
| 文件夹列表 / 胶片条 | `.psd` 出现在支持列表；160 px 缩略图从合并图采样 |
| 打开 / fit 预览 | 解码合并图并按窗口缩放；不读图层像素 |
| 100% | ≤40 MP 直接解全图；更大的文件保持预览（P2 再做 tile 流式） |
| 信息面板 | 尺寸、PSD、位深、ICC 描述；没有 EXIF 相机字段 |
| 编辑 / 另存 | 旋转、翻转、裁剪、导出 JPEG/PNG/WebP；**不写 PSD** |
| 双视图 / 幻灯片 / 分析 | 复用同一份预览，不需要格式特判 |
| 关闭兼容性的 PSD | 报“没有合并图”，不是“格式不支持” |

明确不承诺：图层、混合模式、调整图层、图层效果、智能对象编辑、文字编辑、PSD 写入、
多画板（artboard）导航。PSB（`.psb`）已支持；artboard/layer comp 导航不做。

## 2. PSD 里真正要读的部分

### 2.1 文件结构

```text
Header (26 B)
Color mode data   (4 B 长度 + 数据；Indexed 的 768 B 调色板在这里)
Image resources   (4 B 长度 + 8BIM 块；ICC、缩略图、hasRealMergedData 在这里)
Layer and mask    (4 B 长度 + 数据；PSB 是 8 B)  ← 按长度跳过，不解析
Image data        (2 B 压缩方式 + 合并图数据)      ← 只读这一段
```

规范原文把合并图的位置写得很清楚：

> “The complete merged/composite image resides in the last section of the file. …
> If maximize compatibility is unchecked then the merged/composite is not created and
> the layer data must be read to reproduce the final image.”
> — [Adobe Photoshop File Formats Specification](https://www.adobe.com/devnet-apps/photoshop/fileformatashtml/)

### 2.2 头字段

| 字段 | 长度 | 取值 / 说明 |
| --- | --- | --- |
| Signature | 4 | `8BPS` |
| Version | 2 | 1 = PSD，2 = PSB |
| Reserved | 6 | 必须为 0 |
| Channels | 2 | 1–56，包含 alpha |
| Height / Width | 4 + 4 | PSD 最大 30,000，PSB 最大 300,000 |
| Depth | 2 | 1、8、16、32 |
| Color mode | 2 | 0 Bitmap、1 Grayscale、2 Indexed、3 RGB、4 CMYK、7 Multichannel、8 Duotone、9 Lab |

所有整数都是大端；用 `BinaryPrimitives.ReadUInt16BigEndian` / `ReadUInt32BigEndian`
读取。

### 2.3 合并图的编码

- 数据按**通道平面**存储：先是整个 R 平面，再是 G、B、[A]；每行按扫描线顺序。
- **Raw（0）**：没有行表，直接 seek 到通道平面。
- **RLE（1）**：先放所有扫描线的字节数（行 × 通道，每项 2 字节；PSB 是 4 字节），
  然后是 PackBits 压缩的逐行数据。行表让我们可以跳过不需要的行。
- **ZIP（2）** / **ZIP + prediction（3）**：一个 zlib 流覆盖所有平面；16/32-bit 的
  prediction 要先按行做差分还原，再切通道。
- 行字节数：8-bit 是 `width`，16-bit 是 `2 × width`，32-bit 是 `4 × width`；
  Bitmap 模式是 `ceil(width / 8)`。
- **32-bit**：通道是线性 float32；RGB/灰度先做 clamp 和线性→sRGB，HDR 值超过 1
  会裁剪，不做 HDR toning。32 位 CMYK/Lab 按倒置/偏移字节换算；CMYK/Lab ICC 不应用。
- 合并图没有 EXIF orientation；PSD 的像素本来就是正向的，`ImageOrientation.TopLeft`。

### 2.4 颜色模式

| mode | 名称 | 预览策略 | 阶段 |
| --- | --- | --- | --- |
| 3 | RGB | 3 或更多通道；基准 3 通道是颜色，多出的通道可能是透明，也可能是保存的 alpha/专色 | 已实现（`Mtrn` alpha 可选） |
| 1 | Grayscale | 1 或 2 通道；复制到 RGB | 已实现 |
| 4 | CMYK | 存的是**倒置**值；先取反，再做朴素换算 | 已实现 |
| 9 | Lab | L 0–255 → 0–100，a/b 0–255 → −128…127；Lab → XYZ → sRGB | 已实现（D50 近似） |
| 2 | Indexed | 1 通道索引 + 768 B 调色板；支持透明索引 | 已实现 |
| 0 | Bitmap | 1 bpp，按位展开；set bit = 黑 | 已实现 |
| 8 | Duotone | 按灰度显示 | P2 |
| 7 | Multichannel | 按灰度显示（或前 3 通道） | P2 |

**合并图的 alpha 有歧义。** header 的 `channels` 只说明通道数，不说明多出来的通道是
透明还是保存的选区和专色。把第 4 通道一律当 alpha，会把“不透明背景 + 一个保存的
alpha 通道”显示成透明空洞。可靠信号是 layer/mask 段里的 `Mtrn` / `Mt16` / `Mt32`
tagged block（“Saving Merged Transparency”）：出现才说明合并图保存了透明。
spike 已解析这几个 tag：存在时把第一个额外通道当 alpha 并预乘；不存在时按不透明输出。

CMYK 的倒置有公开实现佐证：psd-tools 在转 PIL 图像时明确执行
`ImageChops.invert(image)`（[pil_io.py](https://github.com/psd-tools/psd-tools/blob/main/src/psd_tools/api/pil_io.py)）。

### 2.5 图像资源里要看的三项

| ID | 内容 | 用途 |
| --- | --- | --- |
| 1039 | ICC profile 原始字节 | 信息面板显示描述；RGB 可选转 sRGB |
| 1036 | 缩略图：28 B 头 + JFIF JPEG（1033 是 Photoshop 4.0 的 BGR 版本） | 关闭兼容性时的回退，以及胶片条快速缩略图 |
| 1057 | Version Info：4 B 版本 + 1 B `hasRealMergedData` + 两个 Unicode 字符串 + 4 B 文件版本 | 判断合并图是否真实存在 |

`hasRealMergedData == 0`、或 image data 段为空/截断，都按“没有合并图”处理。
第三方写入器可能不写 1057；这种情况下仍然尝试解码合并图，失败才回退。

### 2.6 支持矩阵

| 能力 | spike | P1 | P2 |
| --- | --- | --- | --- |
| RGB 8-bit | ✓ | | |
| Grayscale 8-bit | ✓ | | |
| CMYK 8-bit（倒置 + 朴素） | ✓ | | |
| Lab 8/16-bit（D50 近似） | ✓ | | |
| Raw + RLE + ZIP（2） | ✓ | | |
| RGB/灰度/CMYK 16-bit | ✓ | | |
| ZIP + prediction（3） | 8/16/32-bit ✓ | | |
| 截断 image data（best effort） | ✓ | | |
| 内嵌 1036 缩略图回退（无合并图/超大） | ✓ | | |
| RGB ICC → sRGB | ✓ | | |
| 透明通道（`Mtrn` 判定） | ✓ | | |
| 1036 快路径（有合并图时） | ✓ | | |
| Indexed / Bitmap | ✓ | | |
| Duotone / Multichannel | ✓ | | |
| PSB（`.psb`） | ✓ | | |
| 32-bit float（含 CMYK/Lab） | ✓（HDR 裁剪） | | |
| 元数据（模式/图层数/分辨率/alpha） | ✓ | | |
| 100% tile 流式（>40 MP） | | | ✓ |
| 图层合成 | 不做 | 不做 | 不做 |

## 3. 方案比较

| 方案 | 合成图 | 图层/效果 | 模式/位深 | AOT | 内存 | 依赖/体积 | 结论 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 自研托管解码器 | ✓ | 不做 | 按阶段覆盖 | ✓ | 可流式，O(目标) | 0 依赖，约 0.1 MB | **采用** |
| PsdSharp（MIT） | ✓ | 不做 | RGB/CMYK/Lab/…/PSB | △ 反射 | 默认缓存所有图层 | 0.11 MB 包 | 不直接用 |
| psd_sdk 原生 shim | ✓ | 部分 | 仅 RGB/灰度 | ✓ | 全图 | 6 个 RID 构建 | 备选，不建议 |
| Magick.NET | ✓ | 部分 | 全 | 存疑 | 全图 | 97.19 / 41.71 MB 包 | 拒绝 |
| WIC / Shell 缩略图 | 仅缩略图 | 否 | 取决于扩展 | — | — | 系统组件 | 拒绝 |

如果目标只是两三天内做一个内部 demo，PsdSharp 可以临时接；但它的默认加载策略和
AOT 反射决定了它不适合进发布包。

### 3.1 PsdSharp

PsdSharp 是 MIT、纯托管、支持 PSD/PSB 和 RGB/CMYK/Lab/Indexed/Bitmap 的库，
包只有 0.11 MB（HEAD 实测），看起来正合适。但读源码后有三个硬问题：

1. **默认 `ImageDataLoading.Auto` 下，打开就会读所有图层像素。**
   `PsdParser.Parse()` 无条件解析 layer and mask 段；
   `LayerAndMaskInformationParser.ParseLayerInfo` 为每个图层的每个通道创建
   `PerChannelImageData`；而 `BufferedSource` 的构造函数会把数据读进 `byte[]`，
   `TempFileSource` 的构造函数会写临时文件。打开一个 500 MB 的分层 PSD，即使只想
   显示 160 px 缩略图，也会把图层像素全部读一遍/落盘一遍。
   `ImageDataLoading.Skip` 能避免这一点，但它同时把合并图也跳过，无法“只跳过图层”。
2. **RLE 路径也是全量。** `CompositeImageData.GetChannels()` 先读完所有行表，再为每个
   通道读出完整压缩数据并拼成 `ChannelData`，没有按行采样的入口。
3. **AOT 风险。** `LayerAndMaskInformationParser.ParseTaggedBlocks` 使用
   `Activator.CreateInstance(taggedBlockType, …)` 从运行时类型构造 tagged block；
   这正是 [architecture.md](../architecture.md) 明确排除的反射路径，NativeAOT 下会
   触发裁剪/反射告警，构造器也可能被裁掉。另外 `ZLibHelper.Decompress` 用无上限的
   `CopyTo`，再 `ToArray()` 复制一次，恶意 zlib 流可以放大内存。

结论：**不把 PsdSharp 作为运行时依赖**。它的源码可以作为 MIT 参考（颜色模式换算、
PSB 长度规则）；如果复制了代码片段，按 MIT 在 `THIRD-PARTY-NOTICES.md` 里保留版权
声明。

### 3.2 psd_sdk

BSD-2-Clause、C++、支持 8/16/32-bit 和全部压缩方式、可读图层；但 README 明确写的是
“8-bit, 16-bit, and 32-bit data in **grayscale and RGB** color mode”——没有 CMYK/Lab。
把它接进来需要像 AVIF 一样为六个 RID 构建 shim、处理 C++ 异常边界、再背一个原生依赖，
而它擅长的是我们不需要的图层读取。结论：只有在“必须读图层”时才值得考虑。

### 3.3 Magick.NET

`Magick.NET-Q8-AnyCPU` 的 nupkg 是 **97.19 MB**，`Magick.NET-Q8-x64` 是 **41.71 MB**
（对 NuGet flat container 发 HEAD 实测）。当前 Windows x64 发布 zip 是 22.32 MiB，
预算 30 MB；仅原生载荷就会把包推过线。它也没有把 NativeAOT 作为一等目标。结论：拒绝。

### 3.4 Windows WIC / Shell

Windows 自带的 WIC 编解码器里没有 PSD；Explorer 能显示 PSD 缩略图，是因为安装了
Photoshop 或第三方 shell 扩展/编解码器（[Microsoft Q&A](https://learn.microsoft.com/en-nz/answers/questions/5832132/how-to-get-file-explorer-to-open-a-psd-file-as-an)）。
这条路径依赖用户机器状态、只在 Windows 生效，不能作为应用内的确定性解码路径。

## 4. 推荐实现

### 4.1 新增文件

SkiaSharp 4.157 的 `SKCodec` 没有 PSD 解码器；只把 `.psd` 加进 `SupportedFormats`
会让文件出现在列表里，但打开时 `SKCodec.Create` 返回 null，被报成 `Corrupt`。
所以必须在 `ImageDecoder` 里新增专用分支。

- `src/AirGlance.Core/Imaging/PsdPreviewDecoder.cs`：头、资源、跳过图层、合并图解码、
  颜色模式转换、错误分类。
- `src/AirGlance.Core/Imaging/ImageDecoder.Psd.cs`：`DecodePsdRaw` 转发。
- `tests/AirGlance.Core.Tests/PsdFixtures.cs`、`PsdPreviewTests.cs`：运行时 fixture
  和 32 条测试。
- `docs/design/psd-preview.md`：本评估与 spike 记录。

### 4.2 预览解码流水线

```text
OpenRead (FileShare.ReadWrite | Delete, RandomAccess)
  -> 读 26 B header，校验 8BPS / version / channels / depth / mode / 尺寸
  -> 跳过 color mode data
  -> 读 image resources：1039 ICC、1057 hasRealMergedData
  -> 读 layer/mask 长度，Seek 过去（不分配、不解析）
  -> 读 2 B compression
  -> 每个通道：读行表 / 解 zlib / seek 到目标行
  -> 三个（或一个）目标平面 -> 合成 BGRA
  -> DecodedBitmap(SourceWidth/Height, Scale)
```

**按行采样，内存 O(目标)。** 预览目标 1600 × 1000 时，先分配三到四个
`targetWidth × targetHeight` 的 8-bit 平面（约 1.6 MB/平面，输出 BGRA 约 6.4 MB），
逐通道解码；每个目标行只解码它覆盖的源行，列方向按 `srcWidth / targetWidth` 取样本。
RLE 行表允许 seek 跳过不需要的行；ZIP 只能顺序解压，但仍然逐行写入目标平面。
全分辨率解码才分配 `width × height × 4` 的 BGRA。

**缩略图。** 无合并图但有 1036 JPEG 时，`Decode` 返回缩略图并把格式标为
`PSD thumbnail`；有合并图时仍走合并图，1036 快路径留作 P1。160 px 请求目前解合并图，
对 10.6 MB/185 层的文件 AOT 下约 10 ms。

### 4.3 全分辨率与 100%

`DecodeFullRaw` 对 ≤40 MP 的合并图直接解到非托管内存（40 MP BGRA 是 160 MB），
与 `TiledPixelThreshold = 40_000_000` 对齐。更大的 PSD 在 100% 时保持预览：
现有 `LoadFullResolutionAsync` 的 catch 会保留预览，不会崩；如果要给出“仅预览”提示，
需要额外加一条状态文案。P2 再给 PSD 加一个按行写 tile 的流式路径。

### 4.4 元数据

`ReadMetadata` 只读 header + resources，然后读 layer/mask 长度并 seek 过去；再 seek 到
image data 看压缩字段是否有效，用来判断有没有合并图；不解像素：

- `FormatName = "PSD"`；
- `BitDepth = header.Depth`（1/8/16/32）；
- `RawWidth/Height`、`DisplayWidth/Height` 相同，`Orientation = TopLeft`；
- `IccDescription` 从 1039 读出后交给 `IccProfile.ReadDescription`；RGB profile 能建
  色彩空间时 `IccAppliedToPixels = true`，CMYK/Lab 为 false；
- `FrameCount = 1`；
- 没有合并图但有 1036 时 `FormatName = "PSD thumbnail"`；
- `HasAlpha` 由 `Mtrn`/`Mt16`/`Mt32` 决定，输出预乘 alpha。

### 4.5 颜色策略

- **RGB + ICC**：已实现。用 `SKColorSpace.CreateIcc` 建源色彩空间，把解码后的 BGRA
  画进 sRGB surface；`IccAppliedToPixels = true`。
- **CMYK**：已实现倒置 + 朴素换算（`R = 255 − min(255, C + K)` 等），不应用 CMYK
  ICC，`IccAppliedToPixels = false`。
- **Lab**：已实现 D50 白点 → XYZ → D65/sRGB 的近似转换；不应用 Lab ICC。
- **没有 ICC 的 RGB**：按 sRGB 处理。

如果以后要求 CMYK 准确，再评估 lcms2（MIT，几百 KB 级原生）——但那是第二个原生
依赖，不应放进 MVP。

### 4.6 错误与安全

新增 `NoComposite`（合法 PSD，但没有合并图）和 `UnsupportedVariant`（PSD 的压缩方式
或颜色模式当前不支持）；`Corrupt` 只用于结构损坏。所有长度字段先做范围校验：

| 检查 | 上限 / 处理 |
| --- | --- |
| 尺寸 | PSD ≤30,000/边；预览源 ≤512 MP（建议值）；超过报 `TooLarge` |
| 通道 | 1–56；合并图通道数以 header 为准，数据不足即 `Corrupt`，多出的通道忽略 |
| 行表 | 每项 ≤ 文件剩余字节；总行字节 ≤ 文件剩余字节 |
| PackBits 行 | 解码输出必须恰好等于行字节数（Bitmap 是 `ceil(width/8)`），超出即 `Corrupt` |
| zlib | 已支持 ZIP 2 与 8/16 位 prediction；解压上限 512 MiB |
| ICC | ≤4 MiB，和现有 `ImageHeaderReader` 的上限一致 |
| 缩略图 | 1036 的 JPEG ≤4 MiB；只支持 format 1 |
| 资源块 | 数量 ≤10,000，每块长度 ≤ 文件剩余字节 |
| 图层段 | 长度 ≤ 文件剩余字节；只 seek，不分配 |
| 偏移 | 全部用 `long`；`FileStream` 用 `FileOptions.RandomAccess` |
| 取消 | 每 64 行检查一次 token |

纯托管代码没有反射、没有 `Assembly.Load`、没有动态代码，满足
`IsAotCompatible`；AOT 发布已通过。

## 5. 集成清单

| 位置 | 改动 |
| --- | --- |
| `src/AirGlance.Core/Files/SupportedFormats.cs` | 加 `.psd`；`IsPsd`；`Describe` 返回 `PSD` |
| `src/AirGlance.Core/Imaging/ImageDecoder.Skia.cs` | `Decode` 在 Skia 之前路由 `IsPsd` |
| `src/AirGlance.Core/Imaging/ImageDecoder.cs` | `DecodeFullRaw` / `ReadMetadata` 路由；`DecodeAnimation` 返回 null |
| `src/AirGlance.Core/Imaging/ImageDecoder.Psd.cs` | 新增 `DecodePsdRaw` |
| `src/AirGlance.Core/Imaging/PsdPreviewDecoder.cs` | 新增解码器 |
| `src/AirGlance.Core/Imaging/ImageLoadException.cs` | 加 `NoComposite` 和 `UnsupportedVariant` |
| `src/AirGlance.App/ViewModels/MainWindowViewModel.cs` | 错误文案和提示 |
| `src/AirGlance.App/Services/LocalizationService.cs` | 四条中英文文案 |
| `packaging/msix/AppxManifest.xml` | 加 `airglance-psd` 文件关联 |
| `packaging/macos/Info.plist` | 加 `com.adobe.photoshop-image` |
| `packaging/linux/airglance.desktop` | `MimeType` 加 `image/vnd.adobe.photoshop` |
| `README.md` / `README.zh-CN.md` | 格式表和限制 |
| `docs/formats.md` / `formats.zh-CN.md` | PSD 行和 spike 说明 |
| `docs/architecture.md` / `architecture.zh-CN.md` | 解码器列表 |
| `docs/shipping.md` / `shipping.zh-CN.md` | MSIX 文件关联列表 |
| `CHANGELOG.md` | Unreleased 条目 |
| `tests/AirGlance.Core.Tests` | fixture 和 32 条测试 |

`SupportedFormats.Extensions` 同时被文件夹扫描、打开对话框、拖放、命令行和
双视图的路径检查使用，所以加一个扩展名就自动覆盖这些入口。
PSD 元数据固定 `FrameCount = 1`，因此不会进入 `DecodeAnimation` 的 Skia 路径。

## 6. 性能与内存预算

结构事实（段长度直接从文件头读出）：

| 样本 | 文件大小 | 尺寸 / 模式 / 深度 | 图层 | 图层+蒙版段 | 合并图起点 | 行表 |
| --- | --- | --- | --- | --- | --- | --- |
| `Adidas1.psd` | 10,600,916 B | 420 × 420 / RGB / 8-bit / 4 ch | 185 | 10,274,732 B（**96.9%**） | 10,304,270 | 3,360 B |
| `test.psd` | 1,175,304 B | 1024 × 1024 / RGB / 8-bit / 4 ch | 254 | 624,700 B（53.1%） | 629,030 | 8,192 B |
| `4x4_16bit_cmyk.psd` | 577,422 B | 4 × 4 / CMYK / 16-bit / 4 ch | — | 2,016 B | 577,292 | 无（raw） |
| `4x4_8bit_lab.psd` | 20,100 B | 4 × 4 / Lab / 8-bit / 3 ch | 2 | 1,964 B | 20,050 | 无（raw） |

样本来自 [PsdSharp](https://github.com/kaelon141/PsdSharp) 的 MIT 测试资产；只用于检查
段结构，不作为画面验收。`Adidas1.psd` 是一个真实设计样本。抽查 `test.psd` 的第一条
RLE 行：行表计数 16，PackBits 解出 1024 字节，与 1024 px 行宽一致。

预算（设计目标；实测见第 11 节）：

| 场景 | 目标耗时 | 目标峰值增量 | 依据 |
| --- | --- | --- | --- |
| 420 × 420 / 185 层，fit 预览 | ≤50 ms | ≤30 MB | 跳过 10.27 MB 图层段，只解末尾 RLE |
| 24 MP RGB 8-bit RLE，fit 预览 | ≤500 ms | ≤150 MB | 目标平面 + 行缓冲 |
| 24 MP 16-bit ZIP，fit 预览 | ≤1.2 s | ≤250 MB | zlib 全流解压 + 16→8 转换 |
| 100 MP RGB 8-bit RLE，fit 预览 | ≤2.0 s | ≤300 MB | 按行采样，不分配 400 MB 全图 |
| 24 MP 全分辨率 | ≤1.5 s | ≤200 MB | 96 MB BGRA + 行缓冲 |
| 160 px 缩略图 | ≤30 ms | ≤10 MB | 无合并图时用 1036；有合并图时仍解合并图 |

参照现有目标：24 MP JPEG 首帧 ≤500 ms、峰值 ≤250 MB；Windows zip ≤30 MB
（[performance.md](../performance.md)、[README](../../README.md)）。

## 7. 风险与对策

| 风险 | 影响 | 概率 | 对策 |
| --- | --- | --- | --- |
| 关闭 Maximize Compatibility，没有合并图 | 打不开或只有缩略图 | 中 | 有 1036 时回退缩略图并标 `PSD thumbnail`；没有才报 `NoComposite` |
| CMYK/Lab 没有 ICC，颜色偏 | 画面不准 | 中 | RGB ICC 已用 Skia；CMYK/Lab 仍是朴素换算，信息面板标注 |
| 4 通道但没有 `Mtrn` | 透明被忽略 | 中 | 只认 `Mtrn`/`Mt16`/`Mt32`，不做启发式，避免把专色当透明 |
| 16/32-bit ZIP 内存峰值 | 大文件 OOM | 中低 | 有界 zlib、逐行采样、预览预算、拒绝超大源 |
| 恶意/损坏 PSD | 崩溃或内存放大 | 低 | 长度/行数/输出上限、corrupt fixtures、fuzz |
| >40 MP 的 100% | 只能看预览 | 低 | 状态栏说明；P2 加 tile 流式 |
| 用户以为能看图层 | 期望落差 | 高 | README/Store/界面统一写“合并图预览” |
| 第三方写入器没有 1057 或段长度不规范 | 误判/偏移 | 低 | 1057 只作否定证据；所有长度做范围校验 |
| PSB 长度/行表解析错位 | 解析错位 | 低 | 已按 8 B 图层长度、4 B RLE 行计数和 8 B big-key 长度实现；32 位已支持 RGB/灰度 |
| 样本资产许可 | 不能提交 | 低 | fixture 全部自己生成；真实文件只记录、不入库 |
| 胶片条扫大量 PSD | 变慢 | 中 | 160 px 目前解合并图；P1 加 1036 快路径 |
| 文件关联/Store 文案 | 审核/体验 | 低 | MSIX、Info.plist、desktop、Store listing 同步更新 |

## 8. 验证计划

### 8.1 Fixture

目前由 `tests/AirGlance.Core.Tests/PsdFixtures.cs` 在临时目录逐字节生成，不提交到
`tests/Assets`：

| Fixture | 证明 |
| --- | --- |
| RGB RLE 80 × 40 | 行表、PackBits run、四象限颜色 |
| RGB raw 80 × 40 | 无行表路径 |
| Gray RLE 80 × 40 | 1 通道灰度 |
| RGB 16-bit raw | 16 位大端取样 |
| CMYK 8-bit raw | 倒置与朴素换算 |
| ZIP（2） | zlib 平面解压 |
| ZIP + prediction（3） | 8/16 位逐行差分还原 |
| 16-bit ZIP（2） | 16 位大端取样 |
| Mtrn alpha | 额外通道识别、预乘 |
| 无 Mtrn 的 4 通道 | 第 4 通道按专色忽略、输出不透明 |
| RGB ICC | Display P3 → sRGB 像素变化 |
| 1036 缩略图 | 无合并图时回退，格式报告 `PSD thumbnail` / `PSB thumbnail` |
| PSB | version 2、8 B 图层段、4 B RLE 行表、PSB alpha/缩略图 |
| 32-bit float | raw/RLE/ZIP/prediction、线性→sRGB、HDR 裁剪、alpha |
| Bitmap / Indexed | 1 bpp 位序、调色板、透明索引 |
| Duotone / Multichannel | 灰度兜底、第一通道 |
| 32-bit CMYK/Lab | 倒置/偏移浮点换算 |
| 截断 image data | best-effort，缺失尾部填黑 |
| 带 ICC 资源 | 1039 元数据描述 |
| 非空图层段 | 按长度跳过 |
| 无合并图 | `NoComposite` |
| Lab 8-bit raw | D50 近似转换 |

### 8.2 单元测试

`PsdPreviewTests` 38 条：RLE/raw/ZIP 四象限、8/16/32 位 prediction、预览缩放、灰度、
Bit、Indexed、Duotone、Multichannel、32 位 CMYK/Lab、图层段跳过、ICC 元数据与转换、
Mtrn alpha、无合并图、1036 回退、截断 best-effort、CMYK、Lab、PSB 的 RLE/16 位 ZIP/
alpha/缩略图/扩展名、32 位 raw/RLE/ZIP/prediction/alpha/PSB、`DecodeFullRaw`、扩展名门禁。
Core 全套 **340 passed**，App **92 passed**。

### 8.3 真实文件验收

已人工查看：

- `Adidas1.psd`（10.6 MB，185 层）：预览是红色球衣，画面正确；
- `test.psd`（1024 × 1024，254 层）：预览是人物头像，画面正确；
- `rgb16.psd`（4 × 4，16-bit RGB）：解码成功；
- `cmyk16.psd`（4 × 4，16-bit CMYK）：解码成功；
- `lab8-4x4.psd`（4 × 4，8-bit Lab）：解码成功；
- 用户样本目录的 17 个 synthetic 文件：除 `no-composite.psd` 外都能解码；
- 用户 real 目录的 17 个文件（5 个 PSD + 2 个 PSB + 5 个 32 位 + 5 个特殊模式）：全部成功打开；
- `0layers.psb`（1600 × 1200，8 位 RLE）和 `16bit5x5.psb`（5 × 5，16 位 raw）：成功打开；
- `32bit5x5.psd`、`32bit5x5.psb`、`32bit.psd`：32 位 RGB 成功打开；
- `transparentbg.psd`、`transparentbg.psb`：32 位 alpha 成功，透明像素正确；
- Bitmap（raw/RLE）、Indexed（透明索引）、Duotone、16 位 Multichannel：全部成功打开。
- 32 位 CMYK/Lab 使用合成 fixture 验证；真实样本尚未覆盖。

尚未覆盖：关闭 Maximize Compatibility 的真实文件、100+ MP。后续按
[raw-validation.md](../raw-validation.md) 的格式新建 `docs/psd-validation.md` 记录。

### 8.4 应用级与发布

- AOT `win-x64` 发布通过；0.8.7 包的 AOT 二进制打开 `Adidas1.psd` 首帧 300.4 ms，
  decode 11.3 ms，峰值 65.5 MB。
- `--bench=decode` 的 JIT/AOT 结果见第 11 节。
- 打包脚本的 30 MB 预算通过（21.55 MB）；MSIX 关联未在本分支实测。

## 9. 工作量

| 阶段 | 内容 | 人日 |
| --- | --- | --- |
| D0 spike | 合并图解析 + RGB/RLE + 真实文件验证 | 1（已完成） |
| M1 MVP | header/resources/跳过图层/RLE+raw/RGB+gray 8-bit/预览/元数据/错误/fixture/接入 | 4–6 |
| M2 覆盖 | 16-bit、ZIP+prediction、CMYK/Lab/Indexed/Bitmap、alpha、RGB ICC、缩略图回退 | 4–6 |
| M3 边界 | 100% tile 流式、胶片条快路径 | 4–6 |
| 收尾 | 文案/文档/CI/AOT/真实验收/发布 | 2–3 |

MVP 约 1–1.5 周；完整版约 3–4.5 周（一个人、熟悉代码库）。

## 10. 建议

**Go，但把范围锁在“合并图预览”。** spike 已经证明核心路径可行；下一步按优先级：

1. 用 5 个真实 Photoshop 文件验收（RGB8、16-bit、CMYK、关闭兼容性、10 MB+ 多图层），
   记录到 `docs/psd-validation.md`；
2. 补 CMYK/Lab ICC、16 位输出和 100% tile，这是剩余的真实文件/大图长尾；
3. 补 1036 快路径（有合并图时）和 40 MP 以上的 tile/100%；
4. 优化 40 MP 的 100% 路径，避免 `DecodeRaw` 同时保留托管和非托管两份输出；
5. 16 位输出和 100% tile 属于应用级管线，按真实需求排期。

停止条件（如果要继续投入）：

- 目标用户的真实 PSD 里超过 30% 没有合并图；
- 24 MP 预览超过 1 s 或 300 MB；
- CMYK 的颜色偏差被判定为不可接受，而又不接受新增 lcms2 依赖。

另外两条产品建议：

- 错误文案要区分“PSD 没有合并图”和“PSD 损坏/不支持”，并告诉用户
  “在 Photoshop 的 File Handling 里把 Maximize Compatibility 设为 Always 后重存”；
- 不在界面上出现“图层”入口，避免用户以为这是 PSD 编辑器。

## 11. Spike 实现记录

### 已实现

- `PsdPreviewDecoder`：26 B header、resources（1005/1036/1039/1047/1057）、跳过
  layer/mask、raw/RLE/ZIP 合并图、Bitmap/Indexed/Duotone/Multichannel、RGB/灰度/
  CMYK/Lab 8/16/32 位、8/16/32 位 ZIP prediction、PSD/PSB、`Mtrn` alpha、RGB ICC →
  sRGB、1036 回退/快路径、元数据、截断 image data 的 best-effort 预览、
  `NoComposite` / `UnsupportedVariant` / `Corrupt`。
- `.psd` 进入 `SupportedFormats`；`Decode` / `ReadMetadata` / `DecodeFullRaw` 路由；
  `DecodeAnimation` 返回 null。
- App：`NoComposite` / `UnsupportedVariant` 的中英文错误和提示；MSIX、macOS、Linux
  文件关联。
- 测试：`PsdPreviewTests` 38 条，Core 340、App 92 通过。
- AOT `win-x64` 发布通过。

### 实测

环境：Windows 10 Pro 22H2，2 × Xeon E5-2697 v4，32 GB。JIT 指普通 Release 构建；
AOT 指 `PublishAot=true` 的 win-x64 发布。24 MP 文件是 harness 生成的 6000 × 4000
RGB 8-bit raw/RLE。

| 文件 | 路径 | 耗时 | 峰值 |
| --- | --- | --- | --- |
| `Adidas1.psd`（420 × 420，185 层） | JIT `--bench=decode` | 70.5 ms | 71.8 MB |
| `test.psd`（1024 × 1024，254 层） | JIT `--bench=decode` | 123.0 ms | 75.9 MB |
| 24 MP raw | JIT `--bench=decode` ×3 | 193.6 / 195.7 / 208.7 ms | 79.4–79.5 MB |
| 24 MP RLE | JIT `--bench=decode` ×3 | 211.2 / 212.0 / 221.9 ms | 80.7–80.8 MB |
| 24 MP raw，全分辨率 | harness | 1296 ms | 205 MB |
| 24 MP RLE，全分辨率 | harness | 1386 ms | 同进程两个文件总 376 MB |
| **AOT** `Adidas1.psd` | `--bench=decode` | **10.8 ms** | **31.0 MB** |
| **AOT** 24 MP raw | `--bench=decode` | **142.3 ms** | **40.3 MB** |
| **AOT** 24 MP RLE | `--bench=decode` | **150.2 ms** | **41.4 MB** |
| **AOT** `Adidas1.psd` 首帧 | `--bench=startup` | **285.7 ms**（decode 10.6 ms） | 65.1 MB |

结论：AOT 下 24 MP 预览 150 ms、峰值 41 MB，明显低于第 6 节预算；420 × 420/185 层
的文件 10.8 ms，说明“跳过图层段”的策略有效。胶片条路径也测了：AOT `--bench=scan`
在 `Adidas1.psd` + `test.psd` 两个文件上 `thumbnail_ms=26.5`、并行 2.9 ms、
`peak_ws_mb=31.1`。

本地包验证：`packaging/scripts/pack.ps1 -Version 0.8.7-psdspike -Runtime win-x64 -Aot`
生成 `artifacts/psd-spike/AirGlance-0.8.7-psdspike-win-x64.zip`，**21.55 MB**
（SHA256 `558edf2094c0bc7cc3cbb6216b1197d03915e1ce10ad166b2cd714907e8729b0`），
解压后没有 PDB，包含 `LICENSE` 和 `THIRD-PARTY-NOTICES.md`。解压出的
`AirGlance.exe --bench=startup Adidas1.psd` 首帧 **300.4 ms**、decode **11.3 ms**、
峰值 65.5 MB。用户 real 目录的 17 个文件（5 个 PSD + 2 个 PSB + 5 个 32 位 +
5 个特殊模式）全部打开；synthetic 目录的 17 个文件里，只有 `no-composite.psd`
按预期失败。Bitmap/Indexed/Duotone/Multichannel、32 位 CMYK/Lab、1036 快路径和
元数据均通过。

### 未做 / 当前限制

- 不合成图层，不读图层像素；图层段只按长度跳过。
- 支持 PSD/PSB 的 Bitmap/Indexed/Duotone/Multichannel、RGB/灰度/CMYK/Lab 8/16/32 位、
  raw/RLE/ZIP（含 8/16/32 位 prediction）；`Mtrn` alpha、RGB ICC、1036 回退/快路径
  和元数据已实现。CMYK/Lab ICC 未应用；16 位精度输出和 100% tile 流式未实现。
- 截断的 image data 按可用行预览，缺失尾部填黑；头部/资源/行表损坏仍报 `Corrupt`。
- 有合并图时 1036 不作为快路径；胶片条仍解合并图。
- CMYK/Lab 的 ICC 未应用；RGB ICC 已应用。`IccAppliedToPixels` 只在 RGB + 有效
  profile + 合并图时为 true。
- 预览是最近邻采样，不是 box/Lanczos；24 MP 全分辨率 205 MB，略高于 200 MB 预算。
- 40 MP 的 `DecodeFullRaw` 会同时保留托管输出和非托管副本，峰值更高；P2 直接写
  非托管内存。
- 100% 超过 40 MP 的文件会保留预览；tile 流式尚未实现。

### 下一步

1. 补 CMYK/Lab ICC 转换。
2. 补有合并图时的 1036 快路径优化；把 alpha/图层数信息显示在信息面板（已完成基础元数据）。
3. 补 16 位输出和 100% tile 流式（应用级管线）。
4. 用真实 Photoshop 文件验收 PSB/32 位/特殊模式，记录到 `docs/psd-validation.md`。

## 参考资料

- [Adobe Photoshop File Formats Specification](https://www.adobe.com/devnet-apps/photoshop/fileformatashtml/)：header、资源 ID、缩略图、ICC、`hasRealMergedData`、Maximize Compatibility 与 image data 段。
- [PsdSharp](https://github.com/kaelon141/PsdSharp)：MIT，纯托管 PSD/PSB 读取；本评估审阅了 `Parsing/LayerAndMaskInformationParser.cs`、`Images/BufferedSource.cs`、`Images/TempFileSource.cs`、`Images/CompositeImageData.cs`、`Compression/ZLibHelper.cs`。
- [psd_sdk](https://github.com/MolecularMatters/psd_sdk)：BSD-2-Clause，C++，README 声明仅灰度/RGB。
- [Magick.NET-Q8-AnyCPU](https://www.nuget.org/packages/Magick.NET-Q8-AnyCPU)：包体积实测来源。
- [psd-tools pil_io.py](https://github.com/psd-tools/psd-tools/blob/main/src/psd_tools/api/pil_io.py)：CMYK 倒置的公开实现。
- [Microsoft Q&A：Explorer 的 PSD 缩略图来源](https://learn.microsoft.com/en-nz/answers/questions/5832132/how-to-get-file-explorer-to-open-a-psd-file-as-an)。
- 仓库内：[architecture](../architecture.md)、[formats](../formats.md)、[performance](../performance.md)、[feature backlog](../feature-backlog.md)。
