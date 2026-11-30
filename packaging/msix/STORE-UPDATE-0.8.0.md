# AirGlance Microsoft Store 更新包说明：0.8.0

## 包信息

| 项目 | 值 |
| --- | --- |
| 应用版本 | `0.8.0`（`ProductVersion 0.8.0+56c0873`） |
| Store 包版本 | `1.0.5.0`（上次 Store 包为 `1.0.4.0`，应用 0.7.2） |
| 架构 | `x64` |
| 文件 | `artifacts/AirGlance_1.0.5.0_x64.msix` |
| 大小 | 22.11 MiB（23,182,572 字节） |
| SHA-256 | `3091403C43732AE5EA7B169FB1E908D64A55C0F6AE9E7EE8ED9D0CC6F408C7D4` |
| 签名 | **未签名**；Microsoft Store 认证通过后由 Store 重新签名 |

包内确认包含（14 个文件）：

- `AirGlance.exe` — 0.8.0 NativeAOT，34,040,832 字节
- `airglance_avif.dll` — libavif + dav1d 的 Windows x64 解码器，2,129,920 字节
- `libSkiaSharp.dll` — 4.157.0，13,187,896 字节；`libHarfBuzzSharp.dll`、`av_libglesv2.dll`
- `Assets/` 四个 logo、`LICENSE`、`THIRD-PARTY-NOTICES.md`
- `AppxManifest.xml` 版本 `1.0.5.0`、架构 `x64`、包标识 `RyzenWang.AirGlance`、publisher identity 未变
  （`CN=D87D6846-5A2B-4D82-BDB7-8E739EB3F35B`），`.avif` 文件关联仍在

关于 `56c0873`：打包时的 HEAD 比 tag `v0.8.0`（`4280a31`）晚若干提交，这些提交只改文档、测试与
`THIRD-PARTY-NOTICES.md`——**`src/` 与 `native/` 零改动，代码与 tag 完全一致**，差异只是 AOT 二进制里嵌入的提交号。

这份包是在修正 `THIRD-PARTY-NOTICES.md` 之后重建的：包内的声明文件原先还写着 Avalonia 11.3.22、SkiaSharp 4.150.1、
Svg.Skia/ShimSkiaSharp 5.2.3，而实际依赖是 11.3.23 / 4.157.0 / 5.2.4。现在包内声明与实际一致
（可从解包后的 `THIRD-PARTY-NOTICES.md` 核对）。上一份包（23,182,555 字节，SHA-256 `02597C95…A39DA3`）作废。

## Store 列表用的「此版本新增功能」

Partner Center 的「此版本的新增功能」每个语言上限 1500 字符。下面两段可直接复制，纯文本、无 Markdown。

### English（English (United States) listing）

```text
This update adds camera RAW support and new ways to find a photo in a folder.

Camera RAW: DNG, CR2, CR3, NEF, ARW, RAF, ORF and RW2 files now open. AirGlance shows the JPEG preview the camera stored inside the file, so no RAW development is involved and the app stays small. The information panel reports the camera, lens, exposure time, aperture, ISO, focal length and capture time, and portraits appear upright.

Raw frame: when a camera's preview is much smaller than its sensor, the info panel says so (for example a 1616 x 1080 preview of a 9600 x 6376 frame), so 100% zoom is not mistaken for full resolution.

Browsing: sort a folder by name, date, size or type, ascending or descending; pick a folder again from the ten most recent ones; jump to a file by typing its name with Ctrl+F; fit height on key 3; keep an explicit zoom level when you switch images.

Smaller improvements: camera RAW thumbnails decode in parallel, so a folder of RAW files fills faster. A very large preview is decoded at half size to keep memory in check, and the info panel says when that happened.
```

### 中文（Chinese (Simplified) listing）

```text
本次更新加入相机 RAW 支持，并新增在文件夹里定位照片的方式。

相机 RAW：现在可以直接打开 DNG、CR2、CR3、NEF、ARW、RAF、ORF 和 RW2。AirGlance 显示相机存在文件里的 JPEG 预览，不做 RAW 显影，所以应用体积几乎不变。信息面板会给出相机、镜头、曝光时间、光圈、ISO、焦距和拍摄时间，竖拍照片会正确竖过来。

RAW 画幅：当相机的预览明显小于传感器时，信息面板会写明（例如 9600 x 6376 的画面只内嵌 1616 x 1080 预览），避免把 100% 缩放误当成全分辨率。

浏览：文件夹可按名称、日期、大小或类型排序，并支持升序／降序；可从最近打开的十个文件夹中再次选择；按 Ctrl+F 输入文件名直接跳转；按 3 适应高度；切换图片时保留你设定的缩放比例。

其它改进：相机 RAW 的缩略图改为并行解码，RAW 文件夹填充更快；超大预览按二分之一尺寸解码以控制内存，信息面板会注明。
```

### 如果商店描述里列举了支持的格式

`docs/formats.md` 的格式表已经加上 RAW。若商店列表的「描述」也逐项列举格式，建议在两处各加一句：

- English: `Camera RAW (DNG, CR2, CR3, NEF, ARW, RAF, ORF, RW2) opens through the camera's embedded preview.`
- 中文：`相机 RAW（DNG、CR2、CR3、NEF、ARW、RAF、ORF、RW2）通过相机内嵌的预览打开。`

## 距离上次 Store 版本更新了什么（1.0.4.0 → 1.0.5.0）

上次 `1.0.4.0` = 应用 0.7.2；本次 `1.0.5.0` = 应用 0.8.0。中间跨过 0.7.3 与 0.8.0 两个版本，
所以下面按版本分组。`0.7.1` 的单实例转发与"不支持格式"提示**早已在 `1.0.4.0` 里**，本次不重复。

### 0.7.3：浏览与查找

1. **文件夹排序**：可按名称、修改日期、文件大小、文件类型排序，各支持升序／降序；选项存成一个设置字符串，
   右键菜单会标出当前选择；排序键相同的两个文件回落到自然名称顺序，胶片条不会抖动。
2. **最近文件夹**：右键菜单列出最近打开的十个文件夹，悬停显示完整路径，并有一项清空列表。
3. **`Ctrl+F` 按文件名跳转**：输入前缀时视图就跳到第一个匹配项，退格放宽，Esc 或 Enter 结束。
4. **适应高度（键 `3`）**，以及新的"切换图片时保留缩放"设置——显式缩放或手动比例在换图时不再被重置。
5. 性能：0.7.3 的 AOT 构建实测首窗 254.8 ms、24 MP 首帧 272.7 ms、解码 56.8 ms、峰值工作集 68.1 MB，
   落在 0.7.2 的波动范围内。

### 0.8.0：相机 RAW

6. **八种 RAW 格式可直接打开**：DNG、CR2、CR3、NEF、ARW、RAF、ORF、RW2。显示的是相机内嵌的 JPEG 预览，
   不做去马赛克、不引入新的原生库，包体只增加 0.01 MB。
7. **RAW 元数据**：相机、镜头、曝光时间、光圈、ISO、焦距、曝光补偿、拍摄时间。来源覆盖 IFD0 + Exif 子 IFD
   （TIF 家族）、预览自带 APP1（RAF）、`CMT1`/`CMT2` box（CR3）、私有标签（RW2 的 ISO）。
8. **竖拍方向**：CR3 用 `CMT1` 的方向、RAF 用预览 APP1 的方向；应用一次，不重复旋转。
9. **RAW 画幅行**：预览明显小于传感器时，信息面板在预览尺寸旁给出真实画幅（9600 × 6376 配 1616 × 1080 会显示，
   6080 × 4044 配 6048 × 4032 不显示）。
10. **超大预览的内存上限**：超过 32 MP 的预览按二分之一子集解码。D810 的 36.1 MP 预览显示为 2456 × 3680，
    峰值工作集 140 MB；同一文件若全尺寸解码，实测峰值 453 MB。信息面板写明「decoded at half size for memory」。
11. **RAW 缩略图并行解码**（最多四个 worker）：RAW 文件夹前八张缩略图 287 ms → 77 ms。
12. **`--bench=raw` 诊断命令**：单文件打印容器结构、找到的每张预览、RAW 画幅、EXIF 与解码结果；传目录
    每张文件打印一行。用户报告打不开某张 RAW 时可以直接粘贴。
13. 修复：CR2 打开时崩溃（无损 JPEG 传感器数据被当成预览 + 从托管流解码导致进程退出）；CR3/ORF 预览
    报 `IncompleteInput`；ORF/RW2 被报成"不是 TIFF 容器"；索尼/松下预览 0 × 0。

## 提交清单

- [ ] Partner Center → 提交更新 → 上传 `AirGlance_1.0.5.0_x64.msix`
- [ ] 确认包版本显示 `1.0.5.0`、架构 `x64`、包标识 `RyzenWang.AirGlance`
- [ ] 「此版本的新增功能」：English 与 Chinese (Simplified) 两个语言各贴一份上面的文本
- [ ] 若「描述」里列举了格式，补上 RAW 那一句
- [ ] 商店截图：现有截图仍适用（界面布局未变）；可选补一张 RAW 照片的信息面板，展示镜头/ISO 与 RAW 画幅行
- [ ] 提交认证

## 验证记录

把 MSIX **完整解包**到临时目录，用包内 `AirGlance.exe` 做冒烟，27 个样本退出码全 0。

格式夹具（`--bench=decode`，11 个）：

| 夹具 | decode | 夹具 | decode |
| --- | --- | --- | --- |
| `sample.avif` | 57.2 ms | `animated.gif` | 1.4 ms |
| `clap.avif` | 56.9 ms | `sample.bmp` | 1.2 ms |
| `animated.webp` | 2.1 ms | `sample.ico` | 9.5 ms |
| `orientation-6.png` | 2.0 ms | `bigtiff-lzw.tif` | 3.2 ms |
| `vector.svg` | 10.3 ms | `rgb-lzw.tif` | 4.0 ms |
| `exif-full.jpg` | 2.2 ms | | |

真实相机 RAW（`--bench=raw`，16 个）：

| 样本 | 解码 | 峰值 |
| --- | --- | --- |
| `CR2_Canon_EOS_7D.CR2` | 5184 × 3456 / 303.8 ms | 98.9 MB |
| `CR3_Canon_EOS_R10_portrait.CR3` | 4000 × 6000 / 852.3 ms（竖拍） | 212.9 MB |
| `CR3_Canon_IMG_0482.CR3` | 6000 × 4000 / 362.0 ms | 130.4 MB |
| `CR3_Canon_R8_MG_0039.CR3` | 6000 × 4000 / 384.1 ms | 133.9 MB |
| `NEF_Nikon_D3X.NEF` | 4032 × 6048 / 824.3 ms | 215.6 MB |
| `NEF_Nikon_D810.nef` | 2456 × 3680 / 347.3 ms（限幅） | 98.5 MB |
| `ARW_Sony_A7M3.ARW` | 1080 × 1616 / 48.9 ms | 42.5 MB |
| `ARW_Sony_A300.ARW` | 1616 × 1080 / 36.4 ms | 35.5 MB |
| `ARW_Sony_A7R4_61MP.ARW` | 1616 × 1080 / 35.0 ms | 35.7 MB |
| `DNG_Pentax_Q-S1.DNG` | 4000 × 3000 / 250.0 ms | 77.5 MB |
| `ORF_Olympus_E3.ORF` | 1600 × 1200 / 43.2 ms | 37.3 MB |
| `RW2_Panasonic_GF1.RW2` | 1920 × 1440 / 67.5 ms | 48.2 MB |
| `RW2_Panasonic_G1.RW2` | 1920 × 1440 / 66.5 ms | 48.2 MB |
| `RAF_Fujifilm_X-E1.RAF` | 1920 × 1280 / 48.5 ms | 38.6 MB |
| `RAF_Fujifilm_GFX100_102MP.RAF` | 4000 × 3000 / 224.6 ms | 77.4 MB |
| `RAF_Fujifilm_X-H2_portrait.RAF` | 2944 × 4416 / 493.4 ms（竖拍） | 131.8 MB |

其它检查：

- 包内 `AirGlance.exe` 报告 `0.8.0+bea1adc`，`AppxManifest` 为 `1.0.5.0` / `x64` / `RyzenWang.AirGlance`
- 14 个文件，**没有** `AppxSignature.p7x`，符合"未签名、由 Store 重签"的流程
- 包内 `THIRD-PARTY-NOTICES.md` 与实际依赖一致：Avalonia 11.3.23、SkiaSharp 4.157.0、Svg.Skia 5.2.4、
  ShimSkiaSharp 5.2.4
- 只解出 exe 单独运行不是受支持的布局：原生 payload（`airglance_avif.dll`、`libSkiaSharp.dll` 等）是独立文件
- `store.yml`（[run 46384185436](https://github.com/RyzenWang/AirGlance/actions/runs/46384185436)）在
  `windows-latest` 上重新构建了同名包并运行 WACK：appcert 完成测试，报告 `wack-AirGlance_1.0.5.0_x64.xml`
  随 artifact `airglance-msix` 上传。未签名预检的签名类失败属预期，认证由 Store 完成
- CI 构建的包是 23,090,231 字节，与本地这份 23,182,555 字节不同：同一提交、不同构建机的产物差异，两者都有效；
  **提交时用本地这份**，其 SHA-256 已记录在上表
