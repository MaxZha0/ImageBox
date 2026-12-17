// ImageBox：把任意文件藏进"盒子"（表面文件），表面看起来不变，礼物（隐藏内容）可再取出。
// 三类表面文件，两种嵌入方式：
//   图片（jpg/jpeg/png/webp）：字节拼接，ZIP 跟在图片数据后，WinRAR/ZArchiver 可直接打开提取；
//   XML：隐藏内容（非 zip 先包一层 zip）base64 后追加为根元素后的注释 <!--DATA:...-->，
//        根元素后允许注释是 XML 规范定义的 Misc 部分，文件仍是合法 XML；
//   JSON：同样内容 base64 后插入根对象/数组的 "__data" 键，文件仍是合法 JSON。
// 原理：图片解码器读到 JPEG EOI / PNG IEND / WebP RIFF 尺寸即停止；ZIP 解析器从尾部反向找 EOCD。
// 注意：XML/JSON 模式的提取只能靠本工具（约定式），base64 有约 33% 体积膨胀。
// 用系统自带 csc 编译（C# 5 语法）：
// csc /target:winexe /out:ImageBox.exe ImageBox.cs
//     /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll
//     /r:System.IO.Compression.FileSystem.dll /r:System.IO.Compression.dll
// 注意：System.IO.Compression.* 在 GAC，编译时需用 /lib 指定 GAC_MSIL 目录或写完整路径。

using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows.Forms;

namespace ImageBox
{
    public class MainForm : Form
    {
        // 图片默认值：exe 同目录下的文件名（相对路径，可按需修改）
        private const string DefaultImageName = "cat.jpg";

        private TextBox txtImage;
        private TextBox txtFile;
        private TextBox txtOutput;
        private TextBox txtInfo;

        public MainForm()
        {
            Text = "ImageBox";
            // 窗口图标取自 exe 内嵌图标（编译时 /win32icon 指定）
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new System.Drawing.Size(560, 200);

            var lbl1 = new Label();
            lbl1.Text = "表面文件:";
            lbl1.Location = new System.Drawing.Point(20, 24);
            lbl1.AutoSize = true;
            Controls.Add(lbl1);

            txtImage = new TextBox();
            txtImage.Location = new System.Drawing.Point(90, 21);
            txtImage.Width = 340;
            txtImage.ReadOnly = true;
            Controls.Add(txtImage);

            var btnPickImage = new Button();
            btnPickImage.Text = "选择盒子";
            btnPickImage.Location = new System.Drawing.Point(445, 19);
            btnPickImage.Width = 95;
            btnPickImage.Click += OnPickImage;
            Controls.Add(btnPickImage);

            var lbl2 = new Label();
            lbl2.Text = "隐藏内容:";
            lbl2.Location = new System.Drawing.Point(20, 58);
            lbl2.AutoSize = true;
            Controls.Add(lbl2);

            txtFile = new TextBox();
            txtFile.Location = new System.Drawing.Point(90, 55);
            txtFile.Width = 340;
            txtFile.ReadOnly = true;
            Controls.Add(txtFile);

            var btnPickFile = new Button();
            btnPickFile.Text = "选择礼物";
            btnPickFile.Location = new System.Drawing.Point(445, 53);
            btnPickFile.Width = 95;
            btnPickFile.Click += OnPickFile;
            Controls.Add(btnPickFile);

            var lbl3 = new Label();
            lbl3.Text = "输出路径:";
            lbl3.Location = new System.Drawing.Point(20, 92);
            lbl3.AutoSize = true;
            Controls.Add(lbl3);

            txtOutput = new TextBox();
            txtOutput.Location = new System.Drawing.Point(90, 89);
            txtOutput.Width = 340;
            Controls.Add(txtOutput);

            var btnBrowseOutput = new Button();
            btnBrowseOutput.Text = "保存到...";
            btnBrowseOutput.Location = new System.Drawing.Point(445, 87);
            btnBrowseOutput.Width = 95;
            btnBrowseOutput.Click += OnBrowseOutput;
            Controls.Add(btnBrowseOutput);

            var btnMake = new Button();
            btnMake.Text = "制作Box";
            btnMake.Location = new System.Drawing.Point(90, 125);
            btnMake.Width = 120;
            btnMake.Height = 32;
            btnMake.Click += OnMake;
            Controls.Add(btnMake);

            var btnExtract = new Button();
            btnExtract.Text = "提取Box";
            btnExtract.Location = new System.Drawing.Point(240, 125);
            btnExtract.Width = 120;
            btnExtract.Height = 32;
            btnExtract.Click += OnExtract;
            Controls.Add(btnExtract);

            // 底部信息栏：显示格式识别、制作/提取结果等相关信息
            txtInfo = new TextBox();
            txtInfo.Location = new System.Drawing.Point(10, 168);
            txtInfo.Width = 540;
            txtInfo.ReadOnly = true;
            txtInfo.Text = "就绪";
            Controls.Add(txtInfo);

            AllowDrop = true;
            DragEnter += OnDragEnter;
            DragDrop += OnDragDrop;

            // 默认图片：exe 同目录下的 DefaultImageName，存在才填
            string defaultImage = Path.Combine(Application.StartupPath, DefaultImageName);
            if (File.Exists(defaultImage))
                SetImage(defaultImage);
        }

        // 底部信息栏输出
        private void SetInfo(string msg)
        {
            txtInfo.Text = msg;
        }

        // 统一设置表面文件输入：填输出路径并在信息栏显示识别出的格式与模式
        private void SetImage(string path)
        {
            txtImage.Text = path;
            txtOutput.Text = DefaultOutputPath(path);
            string fmt = DetectSurfaceFormat(path);
            string kb = (new FileInfo(path).Length / 1024.0).ToString("F0") + "KB";
            string mode;
            if (fmt == "")
                mode = "非 jpg/png/webp/xml/json，按原始拼接";
            else if (fmt == "XML" || fmt == "JSON")
                mode = fmt + " " + kb + "（嵌入模式）";
            else
                mode = fmt + " " + kb + "（拼接模式）";
            SetInfo("盒子: " + Path.GetFileName(path) + "  |  " + mode +
                "  |  输出: " + Path.GetFileName(txtOutput.Text));
        }

        // 识别表面文件格式：图片按魔数返回 "PNG"/"JPEG"/"WEBP"，
        // 文本类按开头内容识别，扩展名兜底，返回 "XML"/"JSON"，都不是返回 ""
        private static string DetectSurfaceFormat(string path)
        {
            byte[] head = new byte[12];
            int n;
            using (var fs = File.OpenRead(path))
            {
                n = fs.Read(head, 0, 12);
            }
            if (n >= 8 && head[0] == 0x89 && head[1] == 0x50 && head[2] == 0x4E && head[3] == 0x47 &&
                head[4] == 0x0D && head[5] == 0x0A && head[6] == 0x1A && head[7] == 0x0A)
                return "PNG";
            if (n >= 2 && head[0] == 0xFF && head[1] == 0xD8)
                return "JPEG";
            // WebP: "RIFF" + 4 字节尺寸 + "WEBP"
            if (n >= 12 && head[0] == 0x52 && head[1] == 0x49 && head[2] == 0x46 && head[3] == 0x46 &&
                head[8] == 0x57 && head[9] == 0x45 && head[10] == 0x42 && head[11] == 0x50)
                return "WEBP";
            // 文本类：跳过 UTF-8 BOM 后看开头
            int start = (n >= 3 && head[0] == 0xEF && head[1] == 0xBB && head[2] == 0xBF) ? 3 : 0;
            if (n > start)
            {
                string prefix = Encoding.UTF8.GetString(head, start, n - start).TrimStart();
                if (prefix.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase))
                    return "XML";
                if (prefix.StartsWith("{") || prefix.StartsWith("["))
                    return "JSON";
            }
            // 内容看不出来时按扩展名兜底（如无声明头的 xml）
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".xml") return "XML";
            if (ext == ".json") return "JSON";
            return "";
        }

        // 支持：第一个表面文件（图片/xml/json），第二个文件作为隐藏内容
        private void OnDragDrop(object sender, DragEventArgs e)
        {
            var files = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (files == null || files.Length == 0) return;

            // 两个文件时第一个固定当表面文件；单个文件按内容判断
            bool firstIsSurface = files.Length >= 2 || DetectSurfaceFormat(files[0]) != "";
            if (firstIsSurface)
            {
                SetImage(files[0]);
                if (files.Length >= 2)
                    txtFile.Text = files[1];
            }
            else
            {
                // 只拖了一个非表面文件，当作隐藏内容
                txtFile.Text = files[0];
                txtImage.Text = "";
                txtOutput.Text = "";
                SetInfo("礼物: " + Path.GetFileName(files[0]) + "  |  请再选择盒子（表面文件）");
            }
        }

        private void OnDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
                e.Effect = DragDropEffects.Copy;
        }

        private static string DefaultOutputPath(string imagePath)
        {
            string dir = Path.GetDirectoryName(imagePath);
            string name = Path.GetFileNameWithoutExtension(imagePath);
            string ext = Path.GetExtension(imagePath);
            return Path.Combine(dir, name + "_box" + ext);
        }

        private void OnPickImage(object sender, EventArgs e)
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Filter = "表面文件|*.jpg;*.jpeg;*.png;*.webp;*.xml;*.json;*.bmp;*.gif|所有文件|*.*";
                if (dlg.ShowDialog() == DialogResult.OK)
                    SetImage(dlg.FileName);
            }
        }

        private void OnPickFile(object sender, EventArgs e)
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Filter = "所有文件|*.*";
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    txtFile.Text = dlg.FileName;
                    SetInfo("礼物: " + Path.GetFileName(dlg.FileName) + "  |  " +
                        (new FileInfo(dlg.FileName).Length / 1024.0).ToString("F0") + "KB" +
                        "  |  选好盒子后点\"制作Box\"");
                }
            }
        }

        private void OnBrowseOutput(object sender, EventArgs e)
        {
            using (var dlg = new SaveFileDialog())
            {
                dlg.Filter = "表面文件|*.jpg;*.jpeg;*.png;*.webp;*.xml;*.json;*.bmp;*.gif|所有文件|*.*";
                if (!string.IsNullOrEmpty(txtImage.Text))
                {
                    dlg.FileName = Path.GetFileName(txtOutput.Text);
                    dlg.InitialDirectory = Path.GetDirectoryName(txtOutput.Text);
                }
                if (dlg.ShowDialog() == DialogResult.OK)
                    txtOutput.Text = dlg.FileName;
            }
        }

        // 制作：按表面格式分流（图片拼接 / XML、JSON 嵌入）
        private void OnMake(object sender, EventArgs e)
        {
            if (!CheckInput(txtImage.Text, "请先选择表面文件")) return;
            if (!CheckInput(txtFile.Text, "请先选择要隐藏的文件")) return;
            if (string.IsNullOrWhiteSpace(txtOutput.Text))
            {
                MessageBox.Show("请填写输出路径", "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (DetectSurfaceFormat(txtImage.Text) == "" &&
                MessageBox.Show("所选表面文件不是 jpg/png/webp/xml/json 格式，" +
                    "拼出来的文件可能无法正常打开，确定继续吗？",
                    "确认", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
                return;

            try
            {
                MakeCore(txtImage.Text, txtFile.Text, txtOutput.Text);
                long size = new FileInfo(txtOutput.Text).Length;
                SetInfo("制作Box成功: " + txtOutput.Text + "  |  " +
                    (size / 1024.0).ToString("F0") + "KB");
                MessageBox.Show("Box已生成：\n" + txtOutput.Text +
                    "\n\n大小 " + (size / 1024.0).ToString("F1") + " KB" +
                    "\n\n注意：分享时请用\"文件\"方式发送，图片消息会被重新压缩导致隐藏内容丢失。",
                    "完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                SetInfo("制作失败: " + ex.Message);
                MessageBox.Show("制作失败：" + ex.Message, "错误",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static void MakeCore(string surfacePath, string payloadPath, string outputPath)
        {
            string fmt = DetectSurfaceFormat(surfacePath);
            if (fmt == "XML" || fmt == "JSON")
                MakeEmbedded(surfacePath, payloadPath, outputPath, fmt);
            else
                MakeConcat(surfacePath, payloadPath, outputPath);
        }

        // 图片拼接：表面字节 + 礼物字节 顺序写入（礼物非 zip 时自动打包）
        private static void MakeConcat(string imagePath, string payloadPath, string outputPath)
        {
            byte[] payload = PreparePayload(payloadPath);
            using (var output = new FileStream(outputPath, FileMode.Create))
            using (var image = File.OpenRead(imagePath))
            {
                image.CopyTo(output);
                output.Write(payload, 0, payload.Length);
            }
        }

        // 礼物统一准备：非 zip（PK\x03\x04）的先包一层 zip（条目名为原文件名），
        // 保证任意文件在拼接和嵌入两种模式下都能解出
        private static byte[] PreparePayload(string payloadPath)
        {
            byte[] payload = File.ReadAllBytes(payloadPath);
            if (!(payload.Length > 3 && payload[0] == 0x50 && payload[1] == 0x4B &&
                  payload[2] == 0x03 && payload[3] == 0x04))
                payload = ZipBytes(payloadPath);
            return payload;
        }

        // XML/JSON 嵌入：隐藏内容（非 zip 先包一层 zip）base64 后写进表面文件
        private static void MakeEmbedded(string surfacePath, string payloadPath,
            string outputPath, string fmt)
        {
            byte[] surfaceBytes = File.ReadAllBytes(surfacePath);
            if (surfaceBytes.Length >= 2 &&
                ((surfaceBytes[0] == 0xFF && surfaceBytes[1] == 0xFE) ||
                 (surfaceBytes[0] == 0xFE && surfaceBytes[1] == 0xFF)))
                throw new InvalidDataException("暂不支持 UTF-16 编码的 xml/json 表面文件");
            bool hasBom = surfaceBytes.Length >= 3 &&
                surfaceBytes[0] == 0xEF && surfaceBytes[1] == 0xBB && surfaceBytes[2] == 0xBF;

            byte[] payload = PreparePayload(payloadPath);
            string b64 = Convert.ToBase64String(payload);

            string text = Encoding.UTF8.GetString(surfaceBytes);
            // GetString 会把文件原有的 BOM 解成 U+FEFF 字符保留下来，
            // 写文件时编码还会再加一个 BOM，必须去掉避免双 BOM
            if (text.Length > 0 && text[0] == '\uFEFF')
                text = text.Substring(1);
            if (fmt == "XML")
            {
                text = text.TrimEnd() + "\r\n<!--DATA:" + b64 + "-->\r\n";
            }
            else
            {
                // 找根对象/数组的收尾括号（其后仅允许空白），插入 "__data" 键/元素
                int end = text.Length - 1;
                while (end >= 0 && char.IsWhiteSpace(text[end])) end--;
                if (end < 0)
                    throw new InvalidDataException("JSON 表面文件内容为空");
                char prev = PrevNonWs(text, end - 1);
                if (text[end] == '}')
                {
                    string sep = (prev == '{') ? "" : ",";
                    text = text.Substring(0, end) + sep + "\"__data\":\"" + b64 + "\"" +
                        text.Substring(end);
                }
                else if (text[end] == ']')
                {
                    // 数组根：插入一个对象元素 {"__data":"<base64>"}
                    string sep = (prev == '[') ? "" : ",";
                    text = text.Substring(0, end) + sep + "{\"__data\":\"" + b64 + "\"}" +
                        text.Substring(end);
                }
                else
                    throw new InvalidDataException("仅支持根为对象或数组的 JSON 表面文件");
            }
            File.WriteAllText(outputPath, text, new UTF8Encoding(hasBom));
        }

        // 把单文件包成 zip（条目名为原文件名）
        private static byte[] ZipBytes(string payloadPath)
        {
            using (var ms = new MemoryStream())
            {
                using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
                {
                    ZipArchiveEntry entry =
                        zip.CreateEntry(Path.GetFileName(payloadPath), CompressionLevel.Optimal);
                    using (var es = entry.Open())
                    using (var ps = File.OpenRead(payloadPath))
                        ps.CopyTo(es);
                }
                return ms.ToArray();
            }
        }

        private static char PrevNonWs(string s, int i)
        {
            while (i >= 0 && char.IsWhiteSpace(s[i])) i--;
            return i >= 0 ? s[i] : '\0';
        }

        // 提取：先手动定位内嵌 ZIP，再交给 ZipArchive 解出
        private void OnExtract(object sender, EventArgs e)
        {
            if (!CheckInput(txtImage.Text, "请先选择含隐藏内容的表面文件")) return;
            if (!File.Exists(txtImage.Text))
            {
                MessageBox.Show("文件不存在：" + txtImage.Text, "错误",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            string destDir;
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = "选择提取文件的保存目录";
                if (dlg.ShowDialog() != DialogResult.OK) return;
                destDir = dlg.SelectedPath;
            }

            try
            {
                int count = ExtractCore(txtImage.Text, destDir);
                if (count == 0)
                {
                    SetInfo("提取Box: 未发现隐藏数据  |  " + txtImage.Text);
                    MessageBox.Show("该文件里没有找到隐藏数据（可能不是Box，" +
                        "或图片消息传输时被压缩破坏了）", "提取结果",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                else
                {
                    SetInfo("提取Box成功: " + count + " 个文件 → " + destDir);
                    MessageBox.Show("已提取 " + count + " 个文件到：\n" + destDir,
                        "完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (InvalidDataException)
            {
                SetInfo("提取Box: 未发现隐藏数据  |  " + txtImage.Text);
                MessageBox.Show("该文件里没有找到隐藏数据（可能不是Box）", "提取结果",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch (Exception ex)
            {
                SetInfo("提取失败: " + ex.Message);
                MessageBox.Show("提取失败：" + ex.Message, "错误",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static int ExtractCore(string surfacePath, string destDir)
        {
            string destRoot = Path.GetFullPath(destDir);
            if (!destRoot.EndsWith("" + Path.DirectorySeparatorChar))
                destRoot += Path.DirectorySeparatorChar;
            Directory.CreateDirectory(destRoot);

            // XML/JSON 嵌入式优先
            byte[] embedded = TryGetEmbeddedPayload(surfacePath);
            if (embedded != null)
                return ExtractZipBytes(embedded, destRoot);

            // 图片拼接式：手动定位内嵌 ZIP 区域
            using (var zipStream = OpenEmbeddedZipStream(surfacePath))
            using (var zip = new ZipArchive(zipStream, ZipArchiveMode.Read))
                return ExtractZipEntries(zip, destRoot);
        }

        // 读取 XML 注释 / JSON 字段里的 base64 嵌入数据，没有则返回 null
        private static byte[] TryGetEmbeddedPayload(string surfacePath)
        {
            string text = Encoding.UTF8.GetString(File.ReadAllBytes(surfacePath));

            int xmlMark = text.LastIndexOf("<!--DATA:", StringComparison.Ordinal);
            if (xmlMark >= 0)
            {
                int dataStart = xmlMark + "<!--DATA:".Length;
                int commentEnd = text.IndexOf("-->", dataStart, StringComparison.Ordinal);
                if (commentEnd < 0)
                    throw new InvalidDataException("XML 嵌入数据不完整");
                return Convert.FromBase64String(text.Substring(dataStart, commentEnd - dataStart));
            }

            int jsonKey = text.LastIndexOf("\"__data\"", StringComparison.Ordinal);
            if (jsonKey >= 0)
            {
                int colon = text.IndexOf(':', jsonKey);
                int q1 = (colon < 0) ? -1 : text.IndexOf('"', colon + 1);
                int q2 = (q1 < 0) ? -1 : text.IndexOf('"', q1 + 1);
                if (q2 < 0)
                    throw new InvalidDataException("JSON 嵌入数据不完整");
                return Convert.FromBase64String(text.Substring(q1 + 1, q2 - q1 - 1));
            }
            return null;
        }

        private static int ExtractZipBytes(byte[] zipBytes, string destRoot)
        {
            using (var ms = new MemoryStream(zipBytes, false))
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Read))
                return ExtractZipEntries(zip, destRoot);
        }

        private static int ExtractZipEntries(ZipArchive zip, string destRoot)
        {
            int count = 0;
            foreach (ZipArchiveEntry entry in zip.Entries)
            {
                if (string.IsNullOrEmpty(entry.Name)) continue; // 目录项跳过
                string target = Path.GetFullPath(Path.Combine(destRoot, entry.FullName));
                // 防路径穿越：不允许解出 destRoot 之外
                if (!target.StartsWith(destRoot, StringComparison.OrdinalIgnoreCase))
                    continue;
                string targetDir = Path.GetDirectoryName(target);
                if (!string.IsNullOrEmpty(targetDir))
                    Directory.CreateDirectory(targetDir);
                entry.ExtractToFile(target, true);
                count++;
            }
            return count;
        }

        // 从"任意前缀 + ZIP"的文件中切出纯 ZIP 区域。
        // .NET Framework 的 ZipArchive 按 EOCD 里记录的绝对偏移找中央目录，
        // 文件前缀存在时偏移对不上会得到 0 个条目，所以这里手动解析 EOCD 修正偏移。
        private static Stream OpenEmbeddedZipStream(string path)
        {
            byte[] all = File.ReadAllBytes(path);
            int fileLen = all.Length;
            if (fileLen < 22)
                throw new InvalidDataException("未找到压缩包数据");

            // 从尾部反向搜索 EOCD 签名 0x06054b50，注释长度必须刚好对齐到文件末尾
            int eocd = -1;
            int minPos = Math.Max(0, fileLen - 22 - 65535);
            for (int i = fileLen - 22; i >= minPos; i--)
            {
                if (all[i] == 0x50 && all[i + 1] == 0x4B && all[i + 2] == 0x05 && all[i + 3] == 0x06)
                {
                    int commentLen = all[i + 20] | (all[i + 21] << 8);
                    if (i + 22 + commentLen == fileLen) { eocd = i; break; }
                }
            }
            if (eocd < 0)
                throw new InvalidDataException("未找到压缩包数据");

            int totalEntries = all[eocd + 10] | (all[eocd + 11] << 8);
            int cdSize = ReadInt32LE(all, eocd + 12);
            int cdOffsetStated = ReadInt32LE(all, eocd + 16);
            int cdActual = eocd - cdSize;
            if (totalEntries <= 0 || cdActual < 0 || cdActual + 46 > eocd ||
                all[cdActual] != 0x50 || all[cdActual + 1] != 0x4B ||
                all[cdActual + 2] != 0x01 || all[cdActual + 3] != 0x02)
                throw new InvalidDataException("压缩包数据不完整");

            // zip 起点 = 前缀长度 + 第一条中央目录记录里的本地头偏移（字段在 +42）
            int firstLocalStated = ReadInt32LE(all, cdActual + 42);
            int zipStart = cdActual - cdOffsetStated + firstLocalStated;
            if (zipStart < 0 || zipStart >= cdActual)
                throw new InvalidDataException("压缩包数据不完整");

            return new MemoryStream(all, zipStart, fileLen - zipStart, false);
        }

        private static int ReadInt32LE(byte[] b, int offset)
        {
            return b[offset] | (b[offset + 1] << 8) | (b[offset + 2] << 16) | (b[offset + 3] << 24);
        }

        private static bool CheckInput(string value, string message)
        {
            if (string.IsNullOrWhiteSpace(value) || !File.Exists(value))
            {
                MessageBox.Show(message, "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            return true;
        }

        // 隐藏 CLI 模式（winexe 无控制台输出，靠退出码 0/1 判断成败）：
        //   ImageBox.exe make   <表面文件> <要藏的文件> <输出路径>
        //   ImageBox.exe extract <Box> <提取目录>
        [STAThread]
        static void Main(string[] args)
        {
            if (args.Length >= 4 && args[0] == "make")
            {
                try { MakeCore(args[1], args[2], args[3]); Environment.ExitCode = 0; }
                catch { Environment.ExitCode = 1; }
                return;
            }
            if (args.Length >= 3 && args[0] == "extract")
            {
                try { ExtractCore(args[1], args[2]); Environment.ExitCode = 0; }
                catch { Environment.ExitCode = 1; }
                return;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
