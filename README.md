# ImageBox

把任意文件藏进一个"盒子"（表面文件）里的小工具：表面文件看起来和原来一样，可正常打开，需要时还能把隐藏的内容原样取出来。

单文件 WinForms 程序（C# 5 / .NET Framework 4.x），共一个 `MainForm` 类，无第三方依赖。

## 支持的表面文件与嵌入方式

| 表面文件 | 嵌入方式 | 说明 |
| --- | --- | --- |
| JPG / JPEG / PNG / WebP（以及 GIF、BMP 等任意文件） | 字节拼接：表面文件字节 + ZIP 字节 | 图片解码器读到 EOI / IEND / RIFF 尺寸即停止，画面不受影响；生成的 Box 用 WinRAR / ZArchiver 等也能直接当压缩包打开 |
| XML | 在根元素后追加注释 `<!--DATA:<base64>-->` | 根元素后的注释属于 XML 规范允许的 Misc 部分，文件仍是合法 XML |
| JSON | 往根对象 / 数组里插入 `"__data":"<base64>"` 键或元素 | 文件仍是合法 JSON |

隐藏内容如果不是 ZIP，会先自动打包成一层 ZIP（条目名为原文件名），因此任意文件在两种模式下都能解出。

> XML / JSON 模式使用 base64，体积会膨胀约 33%，且只能靠本工具取回；图片模式体积几乎不增加（只多出一个压缩包大小）。

## 使用方式

### 图形界面

双击 `output\ImageBox.exe`：

1. **表面文件**（盒子）：点"选择盒子"或直接拖入；默认自动带入 exe 同目录下的 `cat.jpg`，输出路径默认生成为 `cat_box.jpg`。
2. **隐藏内容**（礼物）：点"选择礼物"，或把文件拖进窗口。拖入单个文件时按内容自动判断是盒子还是礼物；拖入两个文件时，第一个当表面文件、第二个当隐藏内容。
3. 确认**输出路径**（可点"保存到..."修改），点 **"制作Box"** 生成。
4. 取出内容：把生成的 Box 选作表面文件，点 **"提取Box"**，再选择保存目录即可。

底部信息栏会显示识别到的格式、大小和制作/提取结果。

### 命令行（隐藏模式）

`winexe` 没有控制台输出，靠退出码判断成败（0 成功，1 失败）：

```
ImageBox.exe make    <表面文件> <要藏的文件> <输出路径>
ImageBox.exe extract <Box> <提取目录>
```

## 工作原理简述

- **拼接模式**：表面文件后直接追加 ZIP 数据。提取时从文件尾部反向搜索 ZIP 的 EOCD 记录，再根据中央目录修正因前缀导致的偏移错位，切出纯 ZIP 段解压（.NET Framework 自带的 `ZipArchive` 在前缀存在时偏移会失效，所以这里手动解析）。
- **嵌入模式**：把打包后的 ZIP 做 base64，写入 XML 注释或 JSON 字段。提取时优先查找这两种标记，再交给 ZIP 解压。
- 解压时做了路径穿越防护，不会把文件写到目标目录之外。

## 注意事项与已知限制

- **分享时请用"文件"方式发送**，不要走图片消息或压缩处理，否则隐藏数据会被破坏。
- XML / JSON 模式下，隐藏数据可通过注释 `<!--DATA:` 或字段 `"__data"` 定位；图片模式下追加的压缩包是标准 ZIP，可被直接识别为压缩包。
- XML / JSON 表面文件按 UTF-8 读写；声明为其他编码（如 GBK）的 XML、UTF-16 编码的 XML / JSON 不支持。
- 所有数据整文件读入内存，不支持 ZIP64，超大文件（> 2 GB）可能失败。
- 输出路径请勿与表面文件相同，否则会覆盖原表面文件。

## 文件结构

```
ImageBox/
├─ ImageBox.cs       全部源码
├─ icon.ico          程序图标
├─ README.md
├─ .gitignore
└─ output/           编译产物（已忽略，不入库）
   ├─ ImageBox.exe   编译好的可执行文件
   └─ cat.jpg        默认表面文件（示例图片）
```

## 编译

需要 Windows 自带的 .NET Framework 4.x 编译器 `csc.exe`（C# 5 语法），在项目根目录执行：

```bat
if not exist output mkdir output
csc /target:winexe /codepage:65001 /out:output\ImageBox.exe /win32icon:icon.ico ^
    ImageBox.cs ^
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
    /r:C:\Windows\Microsoft.NET\assembly\GAC_MSIL\System.IO.Compression.FileSystem\v4.0_4.0.0.0__b77a5c561934e089\System.IO.Compression.FileSystem.dll ^
    /r:C:\Windows\Microsoft.NET\assembly\GAC_MSIL\System.IO.Compression\v4.0_4.0.0.0__b77a5c561934e089\System.IO.Compression.dll
```

编译产物 `ImageBox.exe` 与默认表面文件 `cat.jpg` 都放在 `output\` 目录下（exe 启动时会自动找同目录的 `cat.jpg`）。`output/` 已在 `.gitignore` 中忽略。

`/codepage:65001` 用于让不带 BOM 的 UTF-8 源码正确解码中文；`/win32icon` 用于内嵌程序图标，窗口标题栏图标在程序启动时取自 exe 自身。