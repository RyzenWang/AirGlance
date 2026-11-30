# 相机 RAW 验证记录

[English](raw-validation.md) · **简体中文**

AirGlance 通过相机写进 RAW 文件里的 JPEG 预览来显示它。`tests/Assets` 里的夹具是合成的 TIFF 容器，
只能证明管线（遍历 IFD、字节区间、方向、预览选择），证明不了厂商的布局。本页记录实际验证过的真实文件，
每个品牌一张。

这些文件不在仓库里。它们从本地目录读取，每一行都由 `AirGlance.exe --bench=raw <文件>` 产生——该命令打印
容器结构、找到的预览、全图与缩略图分别选中哪一张，以及解码结果。

## 结果

| 文件 | 预览位置 | 预览尺寸 | 解码 | 适应窗口解码 |
| --- | --- | --- | --- | --- |
| `CR2_Canon_EOS_7D.CR2` | IFD strip，压缩 6 | 5184 × 3456 | ok | 216 ms |
| `CR3_Canon_IMG_0482.CR3` | `PRVW` box | 6000 × 4000 | ok | 105 ms |
| `NEF_Nikon_D3X.NEF` | SubIFD，标签 513/514 | 6048 × 4032 | ok | 178 ms |
| `ARW_Sony_A7M3.ARW` | IFD，标签 513/514 | 1616 × 1080 | ok | 130 ms |
| `DNG_Pentax_Q-S1.DNG` | SubIFD strip，压缩 7 | 4000 × 3000 | ok | 182 ms |
| `ORF_Olympus_E3.ORF` | 扫描找到的 JPEG（无指针） | 1600 × 1200 | ok | 117 ms |
| `RW2_Panasonic_GF1.RW2` | 扫描找到的 JPEG（无指针） | 1920 × 1440 | ok | 126 ms |
| `RAF_Fujifilm_X-E1.RAF` | RAF 头，第 84/88 字节字段 | 1920 × 1280 | ok | 93 ms |
| `ARW_Sony_A7R4_61MP.ARW` | IFD，标签 513/514 | 1616 × 1080 | ok | 110 ms |
| `RAF_Fujifilm_GFX100_102MP.RAF` | RAF 头，第 84/88 字节字段 | 4000 × 3000 | ok | 152 ms |

十张全部打开。预览尺寸就是相机实际写入的尺寸，不是估算：A7M3、X-E1、A7R IV 和 GFX 100 存的是缩小预览，
CR3、NEF、DNG 存的是全分辨率预览。

两张高像素文件是最有意思的情况。6100 万像素的 A7R IV 内嵌 **1616 × 1080** 预览，1 亿像素的 GFX 100 内嵌
**4000 × 3000**：这两台机器上看到的是相机的缩小预览，不是传感器分辨率，100% 会比文件暗示的软。元数据报告的是
预览尺寸，所以信息面板写 4000 × 3000，而不是 11648 × 8736。两张都没有触发 32 MP 上限，因为它们都没内嵌
全分辨率预览。

## 真实文件改变了什么

下面每一条都来自上表某一行，现在都变成 `RawPreviewScanner` 里的规则或测试：

1. **无损 JPEG 不是预览。** CR2 与 NEF 把传感器数据存成无损 JPEG（SOF3），它的起止标记和普通 JPEG 一样、
   还报告一个合理的尺寸，所以 strip 扫描会接受它；在 CR2 样本上，19 MB 的传感器 strip 被选中做适应窗口解码，
   直接让进程崩溃。现在只接受 SOF0/SOF1/SOF2。
2. **CR2 的预览用压缩 6。** 全尺寸预览位于压缩标签为 6（old-style JPEG）的 strip 里，不是 7，所以不能靠标签
   判断，改为读取字节并校验。
3. **厂商魔数。** ORF 用 0x4F52、RW2 用 0x0055，而不是 TIFF 的 42，在扫描器接受它们之前，两者都被报成
   "不是 TIFF 容器"。
4. **有些容器什么都不指向。** ORF 与 RW2 样本根本没有预览标签；改为在前 8 MB 内做有界扫描来找它们的 JPEG。
5. **索尼与松下省略尺寸标签。** 这些预览报告 0 × 0，导致选择是随机的；现在用 JPEG 自己的帧头补上尺寸。
6. **RAF 与 CR3 需要各自的布局。** RAF 把偏移与长度放在头的第 84、88 字节；CR3 把预览放在 ISO-BMFF 的
   `PRVW` box 里。
7. **JPEG 长度必须测量而不是猜。** 从预览开头就找结束标记，会在内嵌 EXIF 缩略图的结束处截断 CR3 与 ORF 的
   预览，SkiaSharp 报 `IncompleteInput`。现在扫描器遍历标记段，只在熵编码数据里找结束标记。
9. **EXIF 存在两个地方。** TIFF 家族把信息放在 IFD0 与 Exif 子 IFD；富士放在预览 JPEG 的 APP1 段，
   所以读取器有两个来源并优先容器。佳能 CR3 两者都用 ISO-BMFF box，是唯一仍然什么都不报的品牌。

8. **从内存解码会崩。** 通过托管流上缩放的 `SKCodec` 解码选中的预览，在 CR2 上直接杀掉进程，而同样的字节
   写成文件解码完全正常。现在字节区间直接从内存解码（`SKCodec.Create(SKData)`），这条路线是安全的，
   不写任何磁盘文件。

## RAW 画幅

信息面板会把预览尺寸和相机声明的原始画幅对比：

| 文件 | RAW 画幅 | 预览 | 是否显示该行 |
| --- | --- | --- | --- |
| `ARW_Sony_A7R4_61MP.ARW` | 9600 × 6376 | 1616 × 1080 | 是 |
| `ORF_Olympus_E3.ORF` | 3720 × 2800 | 1600 × 1200 | 是 |
| `NEF_Nikon_D3X.NEF` | 6080 × 4044 | 6048 × 4032 | 否（1% 差异属于噪声） |
| `DNG_Pentax_Q-S1.DNG` | 4064 × 3000 | 4000 × 3000 | 否 |
| `CR2_Canon_EOS_7D.CR2` | 未声明（佳能头） | 5184 × 3456 | 否 |
| `CR3_Canon_IMG_0482.CR3`、`RAF_*.RAF`、`RW2_Panasonic_GF1.RW2` | 未声明 | 见上表 | 否 |

这样 A7R IV 的情况就说清楚了：查看器显示的是 9600 × 6376 画幅中的 1616 × 1080，100% 看到的是相机的
预览而不是传感器，信息面板现在会写明。

## EXIF

信息面板的相机数据来自容器，下面每个 TIFF 家族文件都能报出来：

| 文件 | 报告内容 |
| --- | --- |
| `CR2_Canon_EOS_7D.CR2` | Canon EOS 7D，1/320 s，f/2.8，ISO 100，200 mm，2009-10-09 14:18:45 |
| `NEF_Nikon_D3X.NEF` | NIKON CORPORATION NIKON D3X，1/50 s，f/5.6，ISO 100，70 mm |
| `ARW_Sony_A7M3.ARW` | SONY ILCE-7M3，FE 24-105mm F4 G OSS，1/80 s，f/4，ISO 3200，24 mm |
| `ARW_Sony_A7R4_61MP.ARW` | SONY ILCE-7RM4，FE 24-70mm F4 ZA OSS，4 s，f/22，ISO 50，25 mm |
| `DNG_Pentax_Q-S1.DNG` | PENTAX Q-S1，02 STANDARD ZOOM，1/250 s，f/4，ISO 100，10.7 mm |
| `ORF_Olympus_E3.ORF` | OLYMPUS IMAGING CORP. E-3，1/320 s，f/2，ISO 200，50 mm |
| `RW2_Panasonic_GF1.RW2` | Panasonic DMC-GF1，1/1000 s，f/2，20 mm（ISO 在 MakerNote 里，未读取） |
| `RAF_Fujifilm_X-E1.RAF` | FUJIFILM X-E1，XF18-55mmF2.8-4 R LM OIS，1/30 s，f/8，ISO 3200，55 mm |
| `RAF_Fujifilm_GFX100_102MP.RAF` | FUJIFILM GFX 100，GF32-64mmF4 R LM WR，1/25 s，f/9，ISO 100，64 mm |
| `CR3_Canon_IMG_0482.CR3` | **无**：佳能把 CR3 元数据放在 ISO-BMFF box 里，不是 Exif IFD 或 APP1 |

十张里有九张报出完整信息。RAF 来自预览的 Exif APP1 段，其余来自 IFD0 与 Exif 子 IFD，读取方式是定位而不
是把文件读进内存。

## 尺寸上限

这里没有一个文件触发 32 MP 上限：6100 万与 1 亿像素机型内嵌的是缩小预览（1616 × 1080 与 4000 × 3000），
实测最大光栅只有 48 MB BGRA，峰值工作集 115 MB。上限由 `RawPreviewCacheTests` 覆盖——用 GFX 100 的
传感器几何（11648 × 8736）验证结果落在 32 MP 内且比例不变。超过预算时按最大可容纳比例解码，位图保留
真实源尺寸、缩放比例小于 1，信息面板写明「detail capped at 32 MP」，所以 11648 × 8736 的预览只会分配
约 128 MB 而不是 435 MB。**内嵌全分辨率预览且超过 32 MP 的机型还没有被测过。**

## 重复这项检查

```text
AirGlance.exe --bench=raw path\to\file.CR2
AirGlance.exe --bench=raw path\to\folder
```

第二种形式对文件夹里每个 RAW 文件（最多 24 个）打印一行：预览尺寸、RAW 画幅和解码时间，上表的数字
就是这样得到的。

能解码时退出码为 0，不能时为 1，并打印一份可以直接贴进 bug 报告的内容。每拿到一个新品牌的真实文件，就加到
上面的表里；合成夹具继续作为快速、确定性的测试。
