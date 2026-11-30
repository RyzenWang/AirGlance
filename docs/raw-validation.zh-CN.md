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

八张全部打开。预览尺寸就是相机实际写入的尺寸，不是估算：A7M3、EOS 7D 的内嵌缩略图和 X-E1 存的是缩小预览，
CR3、NEF、DNG 存的是全分辨率预览。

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
8. **从内存解码会崩。** 通过托管流上缩放的 `SKCodec` 解码选中的预览，在 CR2 上直接杀掉进程，而同样的字节
   写成文件解码完全正常。现在预览会先写一份到 `%TEMP%/airglance-raw-preview`，再走普通 JPEG 路径解码。

## 重复这项检查

```text
AirGlance.exe --bench=raw path\to\file.CR2
```

能解码时退出码为 0，不能时为 1，并打印一份可以直接贴进 bug 报告的内容。每拿到一个新品牌的真实文件，就加到
上面的表里；合成夹具继续作为快速、确定性的测试。
