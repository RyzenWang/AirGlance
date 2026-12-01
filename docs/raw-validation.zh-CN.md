# 相机 RAW 验证记录

[English](raw-validation.md) · **简体中文**

AirGlance 通过相机写进 RAW 文件里的 JPEG 预览来显示它。`tests/Assets` 里的夹具是合成的容器，只能证明
管线（IFD 遍历、box 遍历、字节区间、方向、预览选择），证明不了厂商的布局。本页记录实际验证过的真实文件。

这些文件不在仓库里。每一行都由 `AirGlance.exe --bench=raw <文件>` 产生——该命令打印容器结构、找到的预览、
RAW 画幅、读到的 EXIF、全图与缩略图分别选中哪一张，以及解码结果。传目录则每个文件打印一行汇总。

## 结果

| 文件 | 预览位置 | 预览尺寸 | 解码 | 适应窗口解码 |
| --- | --- | --- | --- | --- |
| `CR2_Canon_EOS_7D.CR2` | IFD strip，压缩 6 | 5184 × 3456 | ok | 200 ms |
| `CR3_Canon_IMG_0482.CR3` | `PRVW` box | 6000 × 4000 | ok | 105 ms |
| `CR3_Canon_EOS_R10_portrait.CR3` | `PRVW` box + 扫描 | 6000 × 4000 | ok（4000 × 6000） | 350 ms |
| `NEF_Nikon_D3X.NEF` | SubIFD，标签 513/514 | 6048 × 4032 | ok | 178 ms |
| `ARW_Sony_A7M3.ARW` | IFD，标签 513/514 | 1616 × 1080 | ok | 130 ms |
| `ARW_Sony_A300.ARW` | IFD，标签 513/514 | 1616 × 1080 | ok | 91 ms |
| `ARW_Sony_A7R4_61MP.ARW` | IFD，标签 513/514 | 1616 × 1080 | ok | 110 ms |
| `DNG_Pentax_Q-S1.DNG` | SubIFD strip，压缩 7 | 4000 × 3000 | ok | 182 ms |
| `ORF_Olympus_E3.ORF` | 扫描找到的 JPEG（无指针） | 1600 × 1200 | ok | 117 ms |
| `RW2_Panasonic_GF1.RW2` | IFD0 私有标签 0x002e | 1920 × 1440 | ok | 126 ms |
| `RW2_Panasonic_G1.RW2` | IFD0 私有标签 0x002e | 1920 × 1440 | ok | 101 ms |
| `RAF_Fujifilm_X-E1.RAF` | RAF 头，第 84/88 字节 | 1920 × 1280 | ok | 93 ms |
| `RAF_Fujifilm_GFX100_102MP.RAF` | RAF 头，第 84/88 字节 | 4000 × 3000 | ok | 152 ms |
| `RAF_Fujifilm_X-H2_portrait.RAF` | RAF 头 + 预览 EXIF | 4416 × 2944 | ok（2944 × 4416） | 401 ms |
| `NEF_Nikon_D810.nef` | SubIFD，标签 513/514 | 7360 × 4912（36.1 MP） | ok（2456 × 3680，已限幅） | 424 ms |
| `CR3_Canon_R8_MG_0039.CR3` | `PRVW` box | 6000 × 4000 | ok | 105 ms |

**十六张全部打开。** 预览尺寸就是相机实际写入的尺寸，不是估算：索尼、富士、松下存的是缩小预览，
CR3、NEF、DNG 存的是全分辨率预览。

两张高像素文件是最有意思的情况。6100 万像素的 A7R IV 内嵌 **1616 × 1080** 预览，1 亿像素的 GFX 100
内嵌 **4000 × 3000**：这两台机器上看到的是相机的缩小预览，不是传感器分辨率，100% 会比文件暗示的软。
元数据报告的是预览尺寸，所以信息面板写 4000 × 3000，而不是 11648 × 8736。两张都没有触发 32 MP 上限，
因为它们都没内嵌全分辨率预览。

## 真实文件改变了什么

下面每一条都来自上表某一行，现在都变成读取器里的规则或测试：

1. **无损 JPEG 不是预览。** CR2 与 NEF 把传感器数据存成无损 JPEG（SOF3），起止标记和普通 JPEG 一样、
   还报告合理的尺寸，所以 strip 扫描会接受它；在 CR2 样本上，19 MB 的传感器 strip 被选中做适应窗口
   解码，直接让进程崩溃。现在只接受 SOF0/SOF1/SOF2。
2. **CR2 的预览用压缩 6。** 全尺寸预览位于压缩标签为 6（old-style JPEG）的 strip 里，不是 7，所以不能靠
   标签判断，改为读取字节并校验。
3. **厂商魔数。** ORF 用 0x4F52、RW2 用 0x0055，而不是 TIFF 的 42，在扫描器接受它们之前，两者都被报成
   "不是 TIFF 容器"。
4. **有些容器什么都不指向。** ORF 样本根本没有预览标签，RW2 用私有标签而不是标准标签；当其它路径都
   找不到时，前 8 MB 的有界扫描会找到它们的 JPEG。
5. **索尼与松下省略尺寸标签。** 这些预览报告 0 × 0，导致选择是随机的；现在用 JPEG 自己的帧头补上尺寸。
6. **RAF 与 CR3 需要各自的布局。** RAF 把偏移与长度放在头的第 84、88 字节。CR3 把预览放在 `PRVW`/`THMB`
   box 里，而这些 box 并不统一：`uuid` box 以 16 字节标识符开头，佳能预览容器的子 box 从 +24 开始，
   容器可能比它持有的子 box 短 4 字节，还有机型把 6000 × 4000 的预览放在没有 `PRVW` 标签的 box 里——
   所以 CR3 还会合并一次有界扫描。
7. **JPEG 长度必须测量而不是猜。** 从预览开头就找结束标记，会在内嵌 EXIF 缩略图的结束处截断 CR3 与 ORF
   的预览，SkiaSharp 报 `IncompleteInput`。现在扫描器遍历标记段，只在熵编码数据里找结束标记。
8. **从内存解码会崩。** 通过托管流上缩放的 `SKCodec` 解码选中的预览，在 CR2 上直接杀掉进程，而同样的
   字节写成文件解码完全正常。现在字节区间直接内存解码（`SKCodec.Create(SKData)`），这条路线是安全的，
   不写任何磁盘文件。
9. **EXIF 存在三个地方。** TIFF 家族放在 IFD0 与 Exif 子 IFD；富士放在预览 JPEG 的 APP1 段；佳能 CR3
   放在 `CMT1`（IFD0）与 `CMT2`（Exif IFD）box 里，两者的负载都是自包含的 TIFF 块，其中 `CMT1` 还带着
   竖拍 CR3 所需的方向。
10. **松下把两样东西放在私有标签里。** ISO 是 IFD0 标签 0x0017（不在 Exif 子 IFD），预览是 IFD0 标签
    0x002e 的值、长度在 count 里。两台机身（GF1 与 G1）都证实这是品牌惯例。

## RAW 画幅

信息面板会把预览尺寸和相机声明的原始画幅对比：

| 文件 | RAW 画幅 | 预览 | 是否显示该行 |
| --- | --- | --- | --- |
| `ARW_Sony_A7R4_61MP.ARW` | 9600 × 6376 | 1616 × 1080 | 是 |
| `ARW_Sony_A300.ARW` | 3880 × 2600 | 1616 × 1080 | 是 |
| `ORF_Olympus_E3.ORF` | 3720 × 2800 | 1600 × 1200 | 是 |
| `NEF_Nikon_D3X.NEF` | 6080 × 4044 | 6048 × 4032 | 否（1% 差异属于噪声） |
| `DNG_Pentax_Q-S1.DNG` | 4064 × 3000 | 4000 × 3000 | 否 |
| `CR2_Canon_EOS_7D.CR2` | 未声明（佳能头） | 5184 × 3456 | 否 |
| `CR3_*`、`RAF_*`、`RW2_*` | 未声明 | 见上表 | 否 |

这样 A7R IV 的情况就说清楚了：查看器显示的是 9600 × 6376 画幅中的 1616 × 1080，100% 看到的是相机的
预览而不是传感器，信息面板现在会写明。

## EXIF

| 文件 | 报告内容 |
| --- | --- |
| `CR2_Canon_EOS_7D.CR2` | Canon EOS 7D，1/320 s，f/2.8，ISO 100，200 mm，2009-10-09 14:18:45 |
| `CR3_Canon_IMG_0482.CR3` | Canon EOS M50，EF-M15-45mm f/3.5-6.3 IS STM，1/640 s，f/8，ISO 100，15 mm |
| `CR3_Canon_EOS_R10_portrait.CR3` | Canon EOS R10，EF50mm f/1.8 STM，1/1000 s，f/1.8，ISO 200，50 mm |
| `NEF_Nikon_D3X.NEF` | NIKON CORPORATION NIKON D3X，1/50 s，f/5.6，ISO 100，70 mm |
| `ARW_Sony_A7M3.ARW` | SONY ILCE-7M3，FE 24-105mm F4 G OSS，1/80 s，f/4，ISO 3200，24 mm |
| `ARW_Sony_A300.ARW` | SONY DSLR-A300，1/60 s，f/5.6，ISO 400，35 mm，2008-08-10 23:16:11 |
| `ARW_Sony_A7R4_61MP.ARW` | SONY ILCE-7RM4，FE 24-70mm F4 ZA OSS，4 s，f/22，ISO 50，25 mm |
| `DNG_Pentax_Q-S1.DNG` | PENTAX Q-S1，02 STANDARD ZOOM，1/250 s，f/4，ISO 100，10.7 mm |
| `ORF_Olympus_E3.ORF` | OLYMPUS IMAGING CORP. E-3，1/320 s，f/2，ISO 200，50 mm |
| `RW2_Panasonic_GF1.RW2` | Panasonic DMC-GF1，1/1000 s，f/2，ISO 100，20 mm（ISO 来自私有标签 0x0017） |
| `RW2_Panasonic_G1.RW2` | Panasonic DMC-G1，1/400 s，f/6.3，ISO 100，14 mm（ISO 来自私有标签 0x0017） |
| `RAF_Fujifilm_X-E1.RAF` | FUJIFILM X-E1，XF18-55mmF2.8-4 R LM OIS，1/30 s，f/8，ISO 3200，55 mm |
| `RAF_Fujifilm_GFX100_102MP.RAF` | FUJIFILM GFX 100，GF32-64mmF4 R LM WR，1/25 s，f/9，ISO 100，64 mm |
| `RAF_Fujifilm_X-H2_portrait.RAF` | FUJIFILM X-H2，23mmF1.4XM，1/250 s，f/1.4，ISO 125，23 mm；方向 6 来自预览 APP1 |
| `NEF_Nikon_D810.nef` | NIKON CORPORATION NIKON D810，1/800 s，f/3.5，ISO 100，50 mm，2015-05-13 19:49:55 |
| `CR3_Canon_R8_MG_0039.CR3` | Canon EOS R8，RF24-240mm F4-6.3 IS USM，1/250 s，f/10，ISO 25600，240 mm |

十六张全部报出信息。RAF 来自预览的 Exif APP1 段，CR3 来自 `CMT1`/`CMT2`，松下的 ISO 来自私有标签，
其余来自 IFD0 与 Exif 子 IFD，读取方式是定位而不是把文件读进内存。

## 尺寸上限

尼康 D810 是第一个真正触发上限的文件：预览 7360 × 4912（36.1 MP），超过 32 MP 光栅预算。解码器取能放下的
最大 JPEG 子集，也就是二分之一，因此显示 2456 × 3680（9 MP），峰值工作集 **140 MB**，耗时 424 ms。
同一个文件上还有两次错误尝试，值得记录：

- 用任意 0.94 比例（想正好落在 32 MP）会让解码器把请求顶回全分辨率、再对 36 MP 光栅做软件降采样：
  **453 MB、2.3 s**，比不限幅还差。
- 用存储尺寸而不是方向应用后的尺寸计算上限，会把竖拍 D810 的两轴弄反，限到 14 MP 而不是 32 MP。

6100 万与 1 亿像素机型内嵌的是缩小预览，因此永远不会触到上限。预算以内行为不变：R8 的 24 MP 预览仍按
原尺寸解码（6000 × 4000，170 MB）。

## 预览本身是黑白的

奥林巴斯 E-3 这张样张在 AirGlance 里是黑白的，而照片本身是彩色的。问题在文件，不在查看器：
文件里的两张 JPEG 预览都是中性的。

- 1600 x 1200 的预览解码后是 1600 x 1200 的 RGB，每个像素都满足 R = G = B。Pillow 在四条水平
  带里测得的饱和度中位数都是 0.000；Windows Imaging Component 解码器（与 Pillow、SkiaSharp
  没有共用代码）采样的 6,745 个像素里，非灰像素为 0。
- 160 x 120 的缩略图同样是中性的，也就是说相机把两张预览都写成了黑白。
- 预览是完整的：测得的长度正好结束在第一个 `FFD9`，即扫描数据开始后 403,323 字节处。
- 文件里没有别的图像：签名扫描找不到 JPEG 2000、PNG、GIF 或内嵌 TIFF，全文件只有上面两张 JPEG。
- 颜色只可能在传感器数据里：同一个目录把它描述为 3720 x 2800、16 位、photometric 1、每像素
  一个样本——一块需要去马赛克、白平衡和色彩矩阵的 Bayer 阵列。AirGlance 不做 RAW 显影，
  因此无法凭空造出颜色。

彩色拍摄却写出黑白预览，原因通常是相机自己的画质模式（奥林巴斯有 Monochrome），或者有工具替换过
预览；这份文件的标准 EXIF 没有记录是哪一种，MakerNote 的图像处理块也没有明确的标志。

## 重复这项检查

```text
AirGlance.exe --bench=raw path\to\file.CR2
AirGlance.exe --bench=raw path\to\folder
```

能解码时退出码为 0，不能时为 1，并打印一份可以直接贴进 bug 报告的内容。每拿到一个新品牌的真实文件，就加到
上面的表里；合成夹具继续作为快速、确定性的测试。
