# 格式支持

[English](formats.md) · **简体中文**

AirGlance 在图像显示到屏幕之前会做两项检查：

1. 文件扩展名必须位于受支持列表中（`SupportedFormats`）。这决定了该文件是否会出现在文件夹列表中，以及命令行或拖放处理程序是否接受它。
2. 普通位图格式由 SkiaSharp 的 `SKCodec` 解码；TIFF 走 LibTiff，SVG 由 Svg.Skia 光栅化，AVIF 在 Windows x64、macOS 和 Linux 构建中由随包分发的 libavif + dav1d 解码，PSD 由托管解码器只读合并图。扩展名受支持但内容无法读取的文件会报告为损坏，而不是不受支持。

### 相机 RAW 是预览，不是显影

`RawPreviewScanner` 由便宜到贵尝试三种策略：

1. TIFF 的 IFD 链以及一层 SubIFD，找 `JPEGInterchangeFormat`/`Length`（标签 513/514），
   或整条都装着一张 JPEG 的 strip。佳能 CR2 的全尺寸预览用的压缩标签是 6 而不是 7，
   所以由字节而不是标签决定。
2. 容器自己的布局：富士 RAF 的固定头字段，佳能 CR3 的 `PRVW` 与 `THMB` box，并辅以下面的
   有界扫描——佳能的 box 在不同机型间并不统一（一张样本把 6000 x 4000 的预览放在没有
   `PRVW` 标签的 box 里，而 `uuid` box 以 16 字节标识符开头，必须跳过才能读子 box）。
   奥林巴斯 ORF 与松下 RW2 仍是 TIFF 布局，但魔数是 0x4F52 与 0x0055，而不是 42。
3. 对什么都没指向的容器，在前 8 MB 内有界扫描，取能解析成可显示帧、短边至少 320 像素的
   最大 JPEG。

需要知道的后果：

- 像素是相机的成片（白平衡、色调曲线、锐化、镜头校正），不是中性显影；预览分辨率由相机
  决定——多数机型等于传感器尺寸，部分机型只有 1616 x 1080 或更小。
- **帧类型决定候选是不是预览**：CR2 与 NEF 把传感器数据存成*无损* JPEG（SOF3），起止标记
  和普通 JPEG 一样、还报告合理的尺寸；只有 SOF0/SOF1/SOF2 才算预览，无损的那些会被丢弃。
  没有这条规则时，一张 CR2 样本会选中自己 19 MB 的传感器 strip 并让解码器崩溃。
- 预览选择优先取"能覆盖请求的最小预览"，所以胶片条解的是相机那张 160 x 120 缩略图，
  而不是一张 2400 万像素的 JPEG。
- 方向从 IFD0 取；若内嵌 JPEG 自带 EXIF 方向，则以后者为准，两者都应用会转两次。
- 选中的预览直接从内存解码：字节区间变成 `SKData`，由 `SKCodec.Create(SKData)` 驱动与文件
  路径相同的缩放与降采样。用托管流（`SKManagedStream`）解码同样字节会在那张 CR2 上让进程
  崩溃，在验证 `SKData` 路线之前临时方案是先写一份临时文件；**现在不写任何磁盘文件。**
  预览发现结果按文件（长度与时间戳）缓存，所以同一张图触发的三次解码不会重复遍历容器。
- 当预览明显小于原始画幅时，信息面板会在预览尺寸旁给出「RAW 画幅」行：9600 x 6376 的画幅
  配 1616 x 1080 的预览才显示，6080 x 4044 配 6048 x 4032 则不显示。CR2 把画幅尺寸放在
  佳能头里，CR3/RAF/RW2 不在 IFD 里声明，因此这些容器不报告。
- 相机、镜头、曝光时间、光圈、ISO、焦距、曝光补偿和拍摄时间来自 IFD0 与 Exif 子 IFD
  （标签 0x8769），用定位读取，不会把 100 MB 的文件读进内存。富士 RAF 没有 IFD，但它的
  预览以 Exif APP1 段开头，用 JPEG 路径同一个读取器解析。佳能 CR3 把同样的数据放在 `CMT1`
  （IFD0）与 `CMT2`（Exif IFD）box 里，两者的负载都是自包含的 TIFF 块，也一并解析；
  竖拍 CR3 正是靠 `CMT1` 的方向才正过来。松下 RW2 是另一套：预览是私有 IFD0 标签 0x002e
  的值（值是偏移、count 是长度），ISO 是标签 0x0017，两者都从 IFD0 读取而不是 MakerNote。
- **超过 32 MP 全光栅预算**的预览不会拒绝打开，而是按能放进预算的最大 JPEG 子集（二分之一）
  解码，而不是分配 250–450 MB；位图保留预览的真实源尺寸、缩放比例小于 1，信息面板写明
  「decoded at half size for memory」。尼康 D810 样本（36.1 MP 预览）实测 140 MB / 424 ms；
  若改用任意 0.94 比例，解码器会把请求顶回全分辨率，峰值 453 MB。

## 支持的格式

| 格式 | 扩展名 | 解码方式 | 帧数 | Alpha 通道 | EXIF 方向 | ICC 配置文件 | 测试证据 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| JPEG | `.jpg`、`.jpeg`、`.jfif` | 8 位 BGRA 输出；报告为 8 位 | 1 | 否；保存的 JPEG 副本会被压平为白色 | 已应用，EXIF 1–8 | 从 APP2 读取并转换为 sRGB；无配置文件的 CMYK 使用内置印刷配置文件 | `orientation-1..8.jpg`、`display-p3.jpg`、`adobe-rgb.jpg`、`srgb.jpg`、`exif-full.jpg`、`cmyk.jpg`、`cmyk-tagged.jpg` |
| PNG | `.png` | BGRA 输出；源位深从 IHDR 报告（测试夹具中为 8 或 16） | 1 | 保留 | 为信息面板从 `eXIf` 读取；不应用到像素 | 从 `iCCP` 读取并转换为 sRGB | `alpha.png`、`display-p3.png`、`gradient-16bit.png` |
| WebP | `.webp` | 8 位 BGRA 输出 | 1 | 保留 | 为信息面板读取 EXIF；没有显示方向测试夹具 | 从 `ICCP` 读取并转换为 sRGB | `alpha.webp` |
| AVIF | `.avif` | libavif + dav1d 输出 8 位 BGRA；报告源位深 8/10/12 | 1（第一帧） | 保留，预乘 | 从 `irot`/`imir` 应用，缺失时回退到 EXIF 方向 | 为信息面板读取 AVIF ICC 项；像素暂不做 ICC 色彩管理 | `sample.avif`、`alpha.avif`、`irot.avif`、`icc-exif.avif`、`animated.avif`、`white-1x1.avif` |
| BMP | `.bmp` | 由 `SKCodec` 解码 | 1 | 未纳入测试覆盖 | 未读取 | 未读取 | 无测试夹具 |
| GIF | `.gif` | 8 位 BGRA 输出；按 GIF 处置规则合成每一帧 | 全部帧 | 通过合成输出保留；没有专门的透明度测试夹具 | 未读取 | 未读取 | `animated.gif` |
| ICO | `.ico` | 由编解码器选择的一幅图像 | 1 | 沿 BGRA 解码路径保留；未做测试夹具验证 | 未读取 | 未读取 | 无测试夹具 |
| TIFF | `.tif`、`.tiff` | 第一页，由 LibTiff.NET 解码为 RGBA；测试覆盖 LZW、Deflate 和 JPEG 压缩 | 1（第一页） | 保留 | 从 TIFF 方向标签读取并应用 | 为信息面板读取标签；像素不做 TIFF ICC 色彩管理 | `rgb-lzw.tif`、`alpha.tif`、`orientation-6.tif` |
| PSD / PSB（spike） | `.psd`、`.psb` | 文件末尾的合并图；图层/蒙版段按长度跳过。PSD 上限 30,000 px，PSB 上限 300,000 px；PSB 使用 8 字节图层段长度和 4 字节 RLE 行计数。RGB/灰度/CMYK/Lab/Duotone/Multichannel、Bitmap（1 位）与 Indexed；raw/RLE/ZIP（8/16/32 位 prediction）；RGB ICC；CMYK 走内置印刷查找表；`Mtrn` alpha；1036 回退与快路径；颜色模式、图层数、分辨率元数据 | 1 | 只在存在合并透明标签 `Mtrn`/`Mt16`/`Mt32` 时解码，输出预乘 | 不适用 | RGB 转 sRGB；CMYK 优先按文件自带的 A2B 表转换（lut16Type 形式），否则用内置 CGATS001 印刷查找表；Lab 按解析式转换；32 位 HDR 超过 1 的高光裁剪 | 测试时由 `PsdFixtures.cs` 生成；真实文件 `Adidas1.psd`（185 层）、`test.psd`（254 层）、CMYK/Lab、PSB、32 位、Bitmap、Indexed、Duotone 和 Multichannel 样本已人工查看 |
| SVG | `.svg` | 由 Svg.Skia 按请求的显示尺寸光栅化 | 1 | 保留透明背景 | 不适用 | 未读取 | `vector.svg` |
| 相机 RAW | `.dng`、`.cr2`、`.cr3`、`.nef`、`.arw`、`.raf`、`.orf`、`.rw2` | 相机内嵌的 JPEG 预览：三条策略（IFD 链、RAF 头与 CR3 box、最后是有界扫描），传感器数据从不解码 | 1 | 预览自身携带的内容 | 从 IFD0 应用一次，除非预览自带 EXIF 方向 | 不读取（忽略预览的 ICC） | `preview-two-of-them.dng`、`preview-in-subifd.nef`、`preview-in-box.cr3`、`preview-private-tag.rw2`、`preview-missing.orf`，另有每个品牌一张真实文件（见 [raw-validation.md](raw-validation.md)） |

“保留”指解码后的缓冲区是带预乘 Alpha 的 BGRA，并且 PNG/WebP 编码器会保留该 Alpha。GIF 帧会先合成到透明画布再交给查看器；SVG 会渲染到透明的 BGRA 表面。JPEG 副本会先绘制到白色背景上，因此透明像素会变成白色。参见 [Alpha 与位深](#alpha-与位深)。

### PSD（spike）

`PsdPreviewDecoder` 只读 Photoshop 写在文件末尾的合并图：不合成图层、不读图层像素、不写
PSD。它读取 26 字节头、图像资源（ICC 1039、`hasRealMergedData` 1057）和图像数据段；
图层/蒙版段按声明长度跳过，所以一个 10.6 MB、185 层的文件约 70 ms（JIT）就能生成预览，
不会碰图层像素。

- 本次 spike 支持：PSD 和 PSB；RGB/灰度/CMYK/Lab/Duotone/Multichannel、1 位 Bitmap
  和 8 位 Indexed；raw、RLE 与 ZIP（含 8/16/32 位 prediction）；`Mtrn`/`Mt16`/`Mt32`
  alpha；RGB ICC 转 sRGB；1036 缩略图回退与快路径；颜色模式、图层数和分辨率元数据。
  PSB 支持 300,000 像素上限、8 字节图层段长度和 4 字节 RLE 行计数。
- 暂不支持：非 lut16Type 形式的 CMYK 配置（这类会回退到内置印刷查找表）、16 位输出精度，
  以及超过 full-raster 预算时的 100% tile 流式。
- 没有内嵌配置的 CMYK 文件（PSD 或 JPEG）按「假定的印刷空间」转换。内置的是 CGATS001
  （SWOP 类，随包的 CC0 配置）；**设置 → 色彩 → 未嵌配置的 CMYK 文件假定空间** 可以
  指向另一张 ICC 配置，通常就是 Photoshop 用的工作空间（中日区常见 Japan Color 2001
  Coated）。所选文件必须是 lut16Type（mft2）、Lab PCS 的 CMYK 配置，也就是 PSD 求值器
  支持的形式；其它文件会被拒绝并给出提示，原选择保持不变。之后未嵌配置的 PSD 和 JPEG
  都按它转换，当前图片立即重绘；自带配置的文件不受影响。
- 不合成专色通道。彩色版与合并透明之外的通道会在信息面板的「额外通道」里标为
  「未合成」；如果彩色版本身是空的（画面只在专色里，Photoshop 会把专色当额外油墨
  画出来），界面会直接说明原因，而不是留下一张没有解释的白图。
- 截断的 image data 会 best effort 预览：已经到达的行照常解码，缺失的尾部填黑；头部、
  资源或 RLE 行表损坏仍报 `Corrupt`。
- 关闭 “Maximize Compatibility” 的文件没有合并图：如果有 1036 JPEG 或 raw RGB
  缩略图，就显示缩略图并把格式报告为 `PSD thumbnail` 或 `PSB thumbnail`；否则报
  `NoComposite`。1036 也会用于小尺寸胶片条请求，以及预览预算过大的文件兜底。真正
  不支持的变体仍报 `UnsupportedVariant`。
- 测试夹具由 `tests/AirGlance.Core.Tests/PsdFixtures.cs` 在测试时生成，不提交到
  `tests/Assets`。

### “转换为 sRGB”的含义

解码器向 `SKCodec` 提供 sRGB `SKImageInfo`，其中使用 `Bgra8888` 和 `Premul`。Skia 在生成这些像素时会把内嵌的 ICC 配置文件转换为 sRGB。应用本身不执行颜色变换，也不在像素缓冲区中保留源配置文件。

信息面板会单独从文件头读取配置文件：

- JPEG：APP2 `ICC_PROFILE` 分段，按序列顺序重新组装。
- PNG：`iCCP`，使用 zlib 解压缩。
- WebP：`ICCP` 块。

`IccProfile` 从 `desc`、`text` 或 `mluc` 标签中读取人类可读的描述，并将 `A98C`/`A98` 映射为 “Adobe RGB (1998)”，将 `sP3`/`P3` 映射为 “Display P3”。随后，`ImageMetadata.ColorSpaceDisplay` 在没有配置文件或描述中已提及 sRGB 时报告 `sRGB`，否则报告 `<profile> → sRGB`。

### AVIF

Windows x64、macOS 和 Linux 构建把 libavif 1.4.2 和 dav1d 1.5.5 打成 `airglance_avif.dll`、`libairglance_avif.dylib` 或 `libairglance_avif.so`。`LibAvifDecoder` 解析容器、解第一帧，并要求 libavif 输出 8 位预乘 BGRA；像素之后走与其他格式相同的方向和位图路径。Windows arm64 归档不带该库：交叉构建的解码器在 arm64 硬件上解码会崩溃（P0-7），因此应用在 arm64 上隐藏 `.avif`，而不是发布一个会崩溃的包。

- `irot`/`imir` 由 libavif 的 transform 属性驱动；两者都没有时使用 EXIF 方向。映射使用 libavif 文档中的八种组合（irot 先于 imir）。
- `clap` clean aperture 在方向之前裁剪。
- 10/12 位源由 libavif 转成 8 位；信息面板报告源位深。
- Alpha 保留并预乘。
- AVIF 序列对查看器仍是静态图：只显示第一帧，`FrameCount` 报告 1。
- ICC 和 EXIF 会读取用于信息面板；与 JPEG/PNG/WebP 不同，AVIF 像素暂不从 ICC 转换到 sRGB，信息面板里的配置文件只作描述。
- `avifDecoder.imageSizeLimit` 和 `imageDimensionLimit` 限制解码像素量；超过应用上限的文件会被拒绝，而不是先分配巨量内存。
- 不支持 AVIF 输出。另存副本仍写 JPEG、PNG 或 WebP。

原生库由 `native/avif/build.ps1`（Windows x64）、`build-win-arm64.ps1`（Windows arm64，LLVM 交叉构建；P0-7 未关闭期间不打包）或 `build.sh`（macOS/Linux）构建，不提交到 git。MSIX 清单为 x64 Windows 包声明 `.avif` 文件关联。

## 不支持的格式

| 格式 | v0.1 行为 |
| --- | --- |
| HEIC / HEIF | 不列出，也不打开 |
| 动画 AVIF（AVIF 序列） | 只把第 1 帧当作静态图显示；没有动画循环 |
| 动画 WebP | 与 GIF 一样逐帧播放 |
| APNG | 只把第 1 帧当作静态图显示；没有动画循环 |
| 视频（MP4、MOV、WebM、MKV 等） | 不列出，也不打开 |

HEIC、HEIF、RAW 等格式是有意不支持的，而不是尚未完成的工作。HEIC 需要未随包分发的原生 HEVC 解码器；AVIF 使用 AV1，Windows x64、macOS 和 Linux 构建已经随包支持。动画 WebP 会播放；APNG 是受支持的容器，但查看器只使用它的第一帧。把不受支持的文件重命名为受支持的扩展名没有用处：内容检查仍然会失败，文件会被报告为损坏。

## 确切行为

### EXIF 方向

JPEG 的方向会被应用。`ImageDecoder` 读取 `SKCodec.EncodedOrigin`，把方向 1–8 映射为像素重排，并对 5–8 交换宽度和高度。测试套件会解码全部八个测试夹具，并检查每个结果四个角的颜色。

PNG 的 `eXIf` 元数据会被读取，但其方向不会作为显示变换应用。解码只使用 `SKCodec.EncodedOrigin`；PNG 编解码器不会把来自 `eXIf` 的方向提供给这条路径。有一个细节源自元数据代码：当编解码器报告 TopLeft 时，`ImageDecoder.ReadMetadata` 会回退到文件头中的 EXIF 方向，因此对于像素未被旋转的 PNG，信息面板可能显示一个方向编号和交换后的显示尺寸。在 0.1 中，请将 PNG `eXIf` 的方向仅视为提示信息。

WebP 的 EXIF 也会为信息面板而读取。没有 WebP 方向测试夹具，因此 WebP 的显示旋转未经测量。不要假定 WebP 的 EXIF 方向会旋转图像。

BMP、GIF、ICO 和 SVG 没有 EXIF 块读取器。TIFF 方向从 TIFF 标签读取并应用到像素。

### ICC 转换

JPEG、PNG 和 WebP 的配置文件在解码过程中会转换为 sRGB。覆盖范围有所不同：

- JPEG 的 Display P3 经过像素级测试：与 `srgb.jpg` 中相同的数值颜色相比，解码后的 P3 红色通道更高、绿色通道更低，这正是把更宽色域转换为 sRGB 的预期结果。
- JPEG 中的 Adobe RGB 通过配置文件描述来测试，而不是通过像素值。
- PNG 的 Display P3 通过读取 `iCCP` 描述来测试，而不是比较像素。
- WebP 的 ICC 转换已实现，但没有测试夹具，也未经过测试验证。

缺少配置文件时会按 sRGB 处理，只有一个例外。没有配置文件的 CMYK JPEG 没有可用的源色彩空间，libjpeg 会退回油墨补色换算，把每种油墨都渲染成饱和的原色：纯青色得到 (0, 255, 255)，而按印刷配置文件转换是 (0, 174, 239)。这种情况下解码器会把假定的印刷配置——默认是内置的 CC0 `CGATS001`（按 SWOP v2 建模），在设置 → 色彩里选了别的就用那个——以 APP2 分段写入文件的内存副本，再交给 Skia 转换。在 `cmyk.jpg` 上，四个油墨色块与 LittleCMS 的结果相差不超过两个码值。自带配置文件的 CMYK 文件按原样解码（`cmyk-tagged.jpg`），信息面板会把替代的色彩空间标注为推定。特殊传递曲线和超大配置文件没有单独测试。超过 4 MiB 的 ICC 载荷和不完整的 JPEG APP2 分段集合会被元数据读取器忽略，因此信息面板没有配置文件描述；像素解码仍遵循 Skia 对该文件的处理。

### Alpha 与位深

PNG 和 WebP 的 Alpha 会被保留。测试夹具中有一个完全透明的角和一个完全不透明的中心；`alpha.png` 检查解码后的 Alpha 值，`alpha.webp` 检查 WebP 解码后的透明角。PNG 导出会保留透明度。JPEG 导出会压平到白色背景上，这一点会在一块透明 PNG 上检查。

ICO 使用相同的预乘 BGRA 路径，并且 `HasAlpha` 会为 ICO 容器设置，但没有 ICO 测试夹具。GIF 帧会在合成时处理透明度；没有专门的透明度测试夹具。TIFF 的 RGBA 透明度会保留（`alpha.tif`）。BMP 的 Alpha 既未记录也未测试。

16 位 PNG 会从 IHDR 报告为 16 位。它会被解码为 8 位 BGRA，并以 8 位显示和导出。测试断言的是所报告的位深，而不是结果像素的精度。没有 16 位导出路径。

### 动画

动画 GIF 会逐帧解码并由查看器自动播放。`ImageDecoder.DecodeAnimation` 按 GIF 的处置与混合规则合成每一帧，记录每帧延迟，并通过在长动画超出预算时降低光栅化尺寸，把总帧内存限制在 2400 万像素以内。查看器使用 Avalonia `DispatcherTimer` 循环播放这组帧。

`animated.gif` 有三帧、每帧延迟 100 ms；`ImageDecoderTests.Animated_gif_decodes_every_frame_and_delay` 检查三帧颜色和延迟，窗口测试检查显示的位图会随时间变化。旋转、另存和复制操作使用第 1 帧；动画按解码后的预览尺寸播放（较大的 GIF 在 100% 下可能偏软）。

动画 WebP 走同一套代码：`SKCodec` 会给出它的帧、消隐与混合规则以及每帧延迟，帧预算同样适用。`animated.webp` 为 3 帧，延迟分别是 100、200 和 300 ms。APNG 仍按静态图处理，视频不支持。

### 元数据

`ExifReader` 读取信息面板使用的字段：

- 相机厂商和型号；
- 镜头型号；
- 曝光时间；
- 光圈值；
- ISO；
- 焦距；
- 曝光补偿；
- 原始日期/时间；
- 方向。

它读取 IFD0 和 Exif 子 IFD，其中子 IFD 优先。支持 RATIONAL（类型 5）和有符号 RATIONAL（类型 10）值，也支持以 SHORT（类型 3）或 SSHORT（类型 8）写成的 Pillow 风格数对。JPEG APP1 载荷上限为 1 MiB，PNG `eXIf` 载荷上限为 1 MiB，ICC 载荷上限为 4 MiB。格式错误的元数据会返回空详情，绝不会阻止图像打开。

XMP、IPTC、厂商注释以及 `eXIf` 之外的 PNG 文本块不会被读取。

## 测试夹具

所有路径都在 `tests/Assets` 下，并会被复制到测试二进制文件旁边。

| 测试夹具 | 尺寸 / 大小 | 使用方 | 验证内容 |
| --- | --- | --- | --- |
| `orientation-1.jpg` … `orientation-8.jpg` | 存储为 80 × 40；方向 5–8 显示为 40 × 80 | `ImageDecoderTests.Exif_orientations_are_applied_to_decoded_pixels` | 全部八种 EXIF 方向都会应用到像素和尺寸 |
| `orientation-6.jpg` | 存储为 80 × 40 | `ImageDecoderTests.Metadata_reports_orientation_adjusted_size` | 元数据分别报告原始尺寸和显示尺寸 |
| `display-p3.jpg` | 64 × 32 | `ImageDecoderTests.Display_p3_is_converted_to_srgb` | Display P3 JPEG 被正确命名，并转换为不同的 sRGB 像素值 |
| `display-p3.png` | 64 × 32 | `ImageDecoderTests.Png_icc_profile_is_read` | PNG 的 `iCCP` 配置文件被读取 |
| `adobe-rgb.jpg` | 64 × 32 | `ImageDecoderTests.Adobe_rgb_profile_is_named` | 紧凑的 `A98C` 描述变为 “Adobe RGB (1998)” |
| `srgb.jpg` | 64 × 32 | `ImageDecoderTests.Display_p3_is_converted_to_srgb` | 用于 P3 转换比较的 sRGB 参考图像 |
| `alpha.png` | 48 × 32 | `ImageDecoderTests.Png_alpha_is_preserved_and_premultiplied`、`ImageExporterTests.Jpeg_flattens_transparency_to_white`、`ImageExporterTests.Png_keeps_transparency` | PNG 的 Alpha 被解码、在 PNG 导出时保留，并在 JPEG 导出时被压平 |
| `alpha.webp` | 48 × 32 | `ImageDecoderTests.Webp_decodes` | WebP 能解码并保留透明角 |
| `rgb-lzw.tif` | 80 × 40 | `ImageDecoderTests.Tiff_decodes_rgb_and_lzw`、`Tiff_scaled_decode_respects_the_requested_box` | LZW RGB TIFF、颜色通道和缩放解码 |
| `alpha.tif` | 48 × 32 | `ImageDecoderTests.Tiff_alpha_is_preserved` | TIFF Alpha 保留 |
| `orientation-6.tif` | 存储 80 × 40；显示 40 × 80 | `ImageDecoderTests.Tiff_orientation_is_applied`、`Tiff_raw_decode_carries_the_orientation_for_the_tile_writer` | TIFF 方向应用并传给瓦片路径 |
| `animated.gif` | 40 × 40，3 帧 | `ImageDecoderTests.Animated_gif_decodes_every_frame_and_delay`、`MainWindowTests.Animated_gif_is_presented_as_an_animation` | 验证 GIF 的帧、延迟和播放 |
| `vector.svg` | 64 × 48 | `ImageDecoderTests.Svg_renders_at_its_intrinsic_size`、`Svg_scaled_decode_keeps_the_vector_aspect_ratio` | 验证 SVG 在固有尺寸和缩放尺寸下的光栅化 |
| `gradient-16bit.png` | 64 × 32 | `ImageDecoderTests.Sixteen_bit_png_reports_its_source_bit_depth` | 报告 PNG 源位深为 16 |
| `sample.avif` | 1440 × 900 | `ImageDecoderTests.Avif_decodes_a_still_image`、`Avif_preview_respects_the_requested_box` | AVIF 静态解码、中心颜色和预览缩放 |
| `alpha.avif` | 80 × 80 | `ImageDecoderTests.Avif_alpha_is_preserved` | AVIF Alpha 保留并预乘 |
| `irot.avif` | 存储 12 × 34；显示 34 × 12 | `ImageDecoderTests.Avif_irot_is_applied_and_bit_depth_is_reported` | `irot` 方向和 10 位源报告 |
| `icc-exif.avif` | 403 × 302 | `ImageDecoderTests.Avif_icc_and_exif_are_read` | AVIF ICC 描述和 EXIF 相机字段 |
| `clap.avif` | 编码 1440 × 900；显示 1438 × 898 | `ImageDecoderTests.Avif_clean_aperture_crops_the_decoded_frame` | 完整解码后再应用 clean-aperture 属性 |
| `animated.avif` | 150 × 150，5 帧 | `ImageDecoderTests.Avif_animation_uses_the_first_frame` | 动画 AVIF 只显示第一帧 |
| `white-1x1.avif` | 1 × 1 | `ImageDecoderTests.Avif_one_pixel_image_decodes` | 最小 AVIF 尺寸 |
| `corrupt.avif` | 100 字节（截断） | `ImageDecoderTests.Avif_corrupt_file_reports_corrupt` | 截断 AVIF 报告损坏 |
| `corrupt.jpg` | 18 字节 | `ImageDecoderTests.Corrupt_file_reports_corrupt` | 受支持的扩展名搭配无效内容时会报告图像损坏 |
| `exif-full.jpg` | 120 × 80 | `ImageDecoderTests.Exif_fields_are_read` | IFD0/子 IFD 字段、有理数值和 Pillow 风格数对 |
| `orientation-6.png` | 存储 40 × 20；显示 20 × 40 | `ImageDecoderTests.Png_exif_orientation_is_applied_to_pixels` | PNG `eXIf` 的方向会应用到像素 |
| `animated.webp` | 40 × 40，3 帧，100/200/300 ms | `ImageDecoderTests.Animated_webp_decodes_every_frame_and_delay`、`Animated_webp_metadata_reports_frame_count` | 动画 WebP 的帧、延迟与帧数 |
| `icc-exif.webp` | 48 × 32 | `ImageDecoderTests.Webp_icc_and_exif_are_read` | WebP 的 `ICCP` 配置文件描述与相机 EXIF |
| `sample.bmp` | 32 × 16 | `ImageDecoderTests.Bmp_decodes_its_quadrants` | BMP 基线解码 |
| `sample.ico` | 32 × 32 | `ImageDecoderTests.Ico_decodes_with_alpha` | ICO 解码与透明角 |
| `bigtiff-lzw.tif` | 64 × 32 | `ImageDecoderTests.Bigtiff_decodes` | 使用 64 位偏移的 BigTIFF + LZW |
| `profiles/DisplayP3.icc` | 480 字节 | 测试资产生成以及 `display-p3.*` | Display P3 配置文件测试夹具 |
| `profiles/AdobeCompat.icc` | 374 字节 | 测试资产生成以及 `adobe-rgb.jpg` | 兼容 Adobe RGB 的配置文件测试夹具 |
| `preview-two-of-them.dng` | 32 × 24 CFA + 640 × 427、160 × 160 两张预览 | `RawPreviewTests` | IFD 链、按请求选预览、方向只应用一次 |
| `preview-in-subifd.nef` | 320 × 213，仅经 SubIFD 可达 | `RawPreviewTests` | SubIFD 递归与压缩 7 的 strip 预览 |
| `preview-in-box.cr3` | 200 × 150，CMT1/CMT2 + PRVW | `RawCr3Tests` | ISO-BMFF box 遍历、CMT 元数据、CMT1 方向 |
| `preview-private-tag.rw2` | 240 × 180，魔数 0x0055 | `RawPrivateTagTests` | 私有标签 0x002e 的预览与 0x0017 的 ISO |
| `preview-missing.orf` | 无预览 | `RawPreviewTests` | 无预览时报告 `NoCameraPreview`，而不是损坏 |

这两个 ICC 文件来自 saucecontrol/Compact-ICC-Profiles，采用 CC0 许可。它们只是测试夹具，不随应用一起分发。参见 [THIRD-PARTY-NOTICES](../THIRD-PARTY-NOTICES.md)。

`orientation-6.png`、`animated.webp`、`icc-exif.webp`、`sample.bmp`、`sample.ico` 和 `bigtiff-lzw.tif` 由 `tools/make-extra-fixtures.py` 用 Pillow 的绘图调用生成，不含第三方内容。

`clap.avif` 由 `tools/make-clap-avif.py` 从 `sample.avif` 生成：AV1 负载完全相同，只在 item property 容器里加了一个 clean-aperture 属性并作为必要属性关联，所以不需要编码器，可以逐字节重现。

五个 RAW 夹具由 `tools/make-raw-fixtures.py` 按字节构造：TIFF 头、IFD 链、SubIFD、ISO-BMFF box、以及 TIFF 家族（CR2/NEF/ARW/DNG）使用的 CFA 桩，预览 JPEG 来自 Pillow。它们证明的是管线，证明不了任何具体相机的布局——那部分由 [raw-validation.md](raw-validation.md) 里的真实文件记录。

### TIFF 夹具

每种样本布局各一张 quadrants 图，由 `TiffPreviewDecoderTests` 和 `TiffRegionReaderTests` 共用。基线用的 `rgb-lzw.tif`、`alpha.tif` 和 `orientation-6.tif` 已在上表中。

| 夹具 | 证明的内容 |
| --- | --- |
| `cmyk-quadrants.tif`、`cmyk-quadrants-jpeg.tif`、`cmyk-large-single-strip.tif` | CMYK 转换、JPEG 压缩的 CMYK，以及单条带大于条带缓存的情况 |
| `planar-rgb.tif`、`planar-tiled-rgb.tif`、`planar-cmyk.tif`、`planar16-rgb.tif`、`planar16-cmyk.tif`、`planar16-rgba.tif` | 平面（planar）配置，条带与瓦片两种排布，8 位与 16 位，含与不含 Alpha |
| `palette-quadrants.tif`、`palette16-quadrants.tif` | 8 位与 16 位调色板颜色表 |
| `ycbcr-quadrants.tif`、`ycbcr-quadrants-jpeg.tif`、`ycbcr-subsampled.tif`、`ycbcr-subsampled-lzw.tif`、`ycbcr-subsampled-deflate.tif` | YCbCr 的三种形态：未压缩、JPEG 压缩、子采样并配合 LZW 或 Deflate |
| `int16-quadrants.tif`、`float16-quadrants.tif`、`float32-quadrants.tif` | 有符号 16 位样本，以及半精度/单精度浮点样本 |
| `rgba-quadrants.tif`、`rgba16-quadrants.tif` | 8 位与 16 位 RGBA |
| `subifd-levels.tif` | 优先使用降采样金字塔层，而不是全分辨率目录 |
| `bigtiff-lzw.tif` | 使用 64 位偏移的 BigTIFF 与经典 TIFF 表现一致 |

## 覆盖缺口

该矩阵描述的是已测试的行为，并不声称每种受支持的格式都有测试夹具。以下各点未被当前测试套件测量：

- BMP 和 ICO 已有象限颜色与 ICO 透明角的夹具测试。BMP 的 Alpha 和多尺寸 ICO 条目尚未覆盖。
- AVIF 的 `clap` 已用静图夹具测试；`imir` 及 `irot`/`imir` 组合按 libavif 文档映射，但没有夹具测试。ICC 只为信息面板读取，AVIF 像素暂不转换到 sRGB。HDR/gain map 和 AVIF 编码不支持。
- AVIF 测试和夹具只在原生解码器存在的平台运行。Windows CI 构建 x64 和 arm64 解码器；macOS 和 Linux CI 为当前架构构建。Windows arm64 DLL 是交叉构建并做了 PE 校验，2026-12-07 首次在 arm64 硬件上运行时就出现解码崩溃，因此不再打包；发布冒烟测试在原生 `windows-11-arm` 运行器上执行，但不包含 AVIF。
- PNG `eXIf` 的方向已应用到像素并有夹具测试。隔行扫描（interlaced）PNG 没有夹具覆盖。
- 动画 WebP 已按动画解码并有夹具测试；APNG 仍只显示单帧。
- GIF 的透明度和 BMP 的 Alpha 没有专门的测试夹具覆盖。
- TIFF 的多页文件和 TIFF 内 12 位 JPEG 没有夹具覆盖；BigTIFF 已覆盖（`bigtiff-lzw.tif`）。条带式、瓦片式、金字塔、平面、CMYK、调色板、YCbCr、浮点以及有符号/无符号 16 位路径都有覆盖，对应夹具见上方分组表。
- 渐进式 JPEG 和超大 JPEG 没有单独测试；CMYK JPEG 已覆盖（`cmyk.jpg`、`cmyk-tagged.jpg`）。
- 16 位 PNG 测试检查的是所报告的位深，而不是 8 位结果的精度。
- 格式测试在 `build.yml` 中的每个主机上运行（Windows、Linux 和 macOS），但没有按操作系统分开的测试夹具或预期结果矩阵。
- 相机 RAW 的夹具是合成的容器：IFD 链、SubIFD、CR3 的 box、RW2 的私有标签和无预览的负例都有覆盖，但没有真实相机文件入库，也没有逐机型的预期结果矩阵。八个品牌十六个真实文件的结果记录在 [raw-validation.md](raw-validation.md)，MIE 读取器覆盖 TIF 家族、RAF、CR3 与 RW2 的四种元数据来源，MakerNote 里的预览和 CR3/RAF 的 raw frame 尺寸仍未读取。
- PSD/PSB 的覆盖范围是 spike 范围：RGB/灰度/CMYK/Lab/Duotone/Multichannel、Bitmap 和 Indexed、raw/RLE/ZIP（8/16/32 位 prediction）、`Mtrn` alpha、RGB ICC、1036 回退/快路径和元数据，截断的 image data 采用 best effort。CMYK/Lab ICC、16 位输出精度和 100% tile 流式尚未覆盖；测试夹具在测试时生成，不提交入库。
- `tools/testdata/photo-100mp.jpg` 和 `photo-24mp.jpg` 是基准测试图像，不是格式测试夹具，并且被 gitignore 忽略。

## 运行格式测试

```text
dotnet test AirGlance.sln -c Release
```

只运行解码器测试：

```text
dotnet test tests/AirGlance.Core.Tests/AirGlance.Core.Tests.csproj -c Release --filter FullyQualifiedName~ImageDecoderTests
```

测试项目会把 `tests/Assets` 复制到各自的输出目录，因此测试夹具不需要单独的安装步骤。仓库没有捆绑 .NET SDK；请使用 `global.json` 中的 SDK 版本。

只运行 RAW 相关测试：

```text
dotnet test tests/AirGlance.Core.Tests/AirGlance.Core.Tests.csproj -c Release --filter FullyQualifiedName~Raw
```

## 相关文档

- [架构](architecture.zh-CN.md)
- [交付 AirGlance](shipping.zh-CN.md)
- [更新日志](../CHANGELOG.md)
- [README](../README.zh-CN.md)
