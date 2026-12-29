using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;
using RectI = System.Drawing.Rectangle;

namespace ShiBiao {
// A block's bounds are in page pixels. The order of this list is the reading order.
sealed class WordPart {
    internal Sheet Table;
    internal string Text = "";
    internal RectI Box;
    internal CellLook Look = new CellLook();
}

static class WordExport {
    const string W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    const string P = "http://schemas.openxmlformats.org/package/2006/relationships";
    const string D = "http://schemas.openxmlformats.org/drawingml/2006/";
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

    // Create the complete ZIP next to the chosen file, then replace it in one operation.
    internal static void Write(string path, Picture page, List<WordPart> blocks, bool imageOnly) {
        string full = Path.GetFullPath(path);
        if (!string.Equals(Path.GetExtension(full), ".docx", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("请使用 .docx 扩展名保存 Word 文档。");
        if (page == null && imageOnly) throw new InvalidDataException("请先选择要保存的图片。");
        if (!imageOnly && (blocks == null || !blocks.Any(b => b != null && (b.Table != null || !string.IsNullOrWhiteSpace(b.Text)))))
            throw new InvalidDataException("没有可导出的文字或表格。可以改用原图版式。");
        string temp = Path.Combine(Path.GetDirectoryName(full), ".shibiao-" + Guid.NewGuid().ToString("N") + ".tmp");
        try {
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var zip = new ZipArchive(output, ZipArchiveMode.Create, true)) {
                WritePackage(zip, page, imageOnly ? new List<WordPart>() : blocks.Where(b => b != null).ToList(), imageOnly);
            }
            if (File.Exists(full)) File.Replace(temp, full, null);
            else File.Move(temp, full);
        } finally {
            try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) {} catch (UnauthorizedAccessException) {}
        }
    }

    static void Part(ZipArchive zip, string path, string xml) {
        using (Stream s = zip.CreateEntry(path, CompressionLevel.Optimal).Open())
        using (var writer = new StreamWriter(s, Utf8)) writer.Write(xml);
    }
    static void WritePackage(ZipArchive zip, Picture page, List<WordPart> blocks, bool imageOnly) {
        Part(zip, "[Content_Types].xml",
             "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
             "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
             "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
             (imageOnly ? "<Default Extension=\"png\" ContentType=\"image/png\"/>" : "") +
             "<Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/>" +
             "<Override PartName=\"/word/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.styles+xml\"/></Types>");
        Part(zip, "_rels/.rels",
             "<Relationships xmlns=\"" + P + "\"><Relationship Id=\"rIdDoc\" Type=\"" + R + "/officeDocument\" Target=\"word/document.xml\"/></Relationships>");
        Part(zip, "word/_rels/document.xml.rels",
             "<Relationships xmlns=\"" + P + "\"><Relationship Id=\"rIdStyles\" Type=\"" + R + "/styles\" Target=\"styles.xml\"/>" +
             (imageOnly ? "<Relationship Id=\"rIdImage\" Type=\"" + R + "/image\" Target=\"media/image1.png\"/>" : "") + "</Relationships>");
        Part(zip, "word/styles.xml",
             "<w:styles xmlns:w=\"" + W + "\">" +
             "<w:docDefaults><w:rPrDefault><w:rPr><w:rFonts w:ascii=\"Times New Roman\" w:hAnsi=\"Times New Roman\" w:eastAsia=\"宋体\"/>" +
             "<w:sz w:val=\"22\"/><w:lang w:val=\"en-US\" w:eastAsia=\"zh-CN\"/></w:rPr></w:rPrDefault>" +
             "<w:pPrDefault><w:pPr><w:spacing w:before=\"0\" w:after=\"0\"/></w:pPr></w:pPrDefault></w:docDefaults>" +
             "<w:style w:type=\"paragraph\" w:default=\"1\" w:styleId=\"Normal\"><w:name w:val=\"Normal\"/><w:qFormat/></w:style>" +
             "<w:style w:type=\"paragraph\" w:styleId=\"Heading1\"><w:name w:val=\"heading 1\"/><w:basedOn w:val=\"Normal\"/>" +
             "<w:next w:val=\"Normal\"/><w:qFormat/><w:pPr><w:keepNext/><w:keepLines/><w:outlineLvl w:val=\"0\"/></w:pPr>" +
             "<w:rPr><w:rFonts w:eastAsia=\"黑体\"/><w:b/><w:sz w:val=\"32\"/></w:rPr></w:style></w:styles>");
        if (imageOnly) {
            // No source file paths, metadata or links. Encode the page presented to the user.
            using (var bitmap = page.ToBitmap())
            using (var buffer = new MemoryStream()) {
                bitmap.Save(buffer, System.Drawing.Imaging.ImageFormat.Png);
                buffer.Position = 0;
                using (Stream s = zip.CreateEntry("word/media/image1.png", CompressionLevel.NoCompression).Open()) buffer.CopyTo(s);
            }
        }
        using (Stream s = zip.CreateEntry("word/document.xml", CompressionLevel.Optimal).Open())
        using (var x = XmlWriter.Create(s, new XmlWriterSettings { Encoding = Utf8, CloseOutput = false })) {
            new Document(x, page, blocks, imageOnly).Render();
        }
    }

    static int Clamp(double value, int min, int max) {
        return (int)Math.Round(Math.Max(min, Math.Min(max, value)));
    }
    static string Rgb(string s, string fallback) {
        if (s == null || s.Length != 6) return fallback;
        for (int i = 0; i < 6; ++i) if (!Uri.IsHexDigit(s[i])) return fallback;
        return s.ToUpperInvariant();
    }
    static string Clean(string value) {
        if (string.IsNullOrEmpty(value)) return "";
        var b = new StringBuilder(value.Length);
        for (int i = 0; i < value.Length; ++i) {
            char c = value[i];
            if (c == '\r') {
                b.Append('\n');
                if (i + 1 < value.Length && value[i + 1] == '\n') ++i;
            } else if (XmlConvert.IsXmlChar(c)) b.Append(c);
            else if (char.IsSurrogatePair(value, i)) { b.Append(c); b.Append(value[++i]); }
            else b.Append('\uFFFD');
        }
        return b.ToString();
    }
    // Estimated longest line in em units. A long edit wraps, never disappears.
    static double WidthEm(string text) {
        double longest = 0, width = 0;
        foreach (char c in text ?? "") {
            if (c == '\r' || c == '\n') { longest = Math.Max(longest, width); width = 0; }
            else if (c == '\t') width += 2.5;
            else if (char.IsLowSurrogate(c)) continue;
            else if (c >= 0x2e80) width += 1;
            else if (" .,:;!ilI|/".IndexOf(c) >= 0) width += .3;
            else if ("wmWM@%".IndexOf(c) >= 0) width += .86;
            else width += char.IsUpper(c) ? .69 : .51;
        }
        return Math.Max(longest, width);
    }
    static int Ink(WordPart block) {
        if (block.Look != null && block.Look.InkHeight > 0) return block.Look.InkHeight;
        return block.Box.Height / Math.Max(1, 1 + (block.Text ?? "").Count(c => c == '\n'));
    }
    static string Alignment(int value) { return value == 2 ? "right" : value == 1 ? "center" : "left"; }

    sealed class Document {
        readonly XmlWriter x;
        readonly Picture image;
        readonly List<WordPart> parts;
        readonly bool exact, landscape;
        readonly int pageWidth, pageHeight, margin, areaWidth, areaHeight, normal;
        readonly RectI content;
        readonly double scale;

        internal Document(XmlWriter xml, Picture page, List<WordPart> blocks, bool imageOnly) {
            x = xml; image = page; parts = blocks; exact = imageOnly;
            RectI bounds = RectI.Empty;
            foreach (var p in blocks) if (p.Box.Width > 0 && p.Box.Height > 0)
                bounds = bounds.IsEmpty ? p.Box : RectI.Union(bounds, p.Box);
            if (bounds.IsEmpty) bounds = page == null ? new RectI(0, 0, 900, 1200) : page.Bounds;
            content = bounds;
            int ordinary = Layout.Median(parts.Where(b => b.Table == null && (b.Look == null || !b.Look.Heading))
                .Select(Ink).Where(n => n >= 4));
            if (ordinary < 4) ordinary = Layout.Median(parts.Where(b => b.Table != null).SelectMany(b => b.Table.Data)
                .SelectMany(row => row).Where(c => c.Look.InkHeight >= 4 && !c.Look.Heading).Select(c => c.Look.InkHeight));
            normal = ordinary >= 4 ? ordinary : 20;
            landscape = bounds.Width > bounds.Height * (exact ? 1.0 : 1.15) &&
                (exact || parts.Any(p => p.Table != null) || bounds.Width > normal * 40);
            pageWidth = landscape ? 16838 : 11906;
            pageHeight = landscape ? 11906 : 16838;
            margin = exact ? 360 : parts.Any(p => p.Table != null) ? 660 : 1000;
            areaWidth = pageWidth - 2 * margin;
            areaHeight = pageHeight - 2 * margin;
            scale = (double)areaWidth / Math.Max(1, bounds.Width);
        }
        void Start(string element, params object[] attrs) {
            x.WriteStartElement("w", element, W);
            for (int i = 0; i + 1 < attrs.Length; i += 2)
                x.WriteAttributeString("w", (string)attrs[i], W, Convert.ToString(attrs[i + 1], Inv));
        }
        void End() { x.WriteEndElement(); }
        void Tag(string element, params object[] attrs) { Start(element, attrs); End(); }
        void Value(string element, object value) { Tag(element, "val", value); }

        internal void Render() {
            x.WriteStartDocument(true);
            Start("document");
            x.WriteAttributeString("xmlns", "r", null, R);
            Start("body");
            if (exact) PictureOnly();
            else {
                for (int i = 0; i < parts.Count; i++) {
                    WordPart p = parts[i];
                    if (p.Table == null) { i = Paragraph(i); continue; }
                    if (i > 0 && (parts[i - 1].Table != null || Gap(i) > 24)) Spacer(Math.Max(28, Gap(i)));
                    Table(p);
                }
                if (parts.Count > 0 && parts[parts.Count - 1].Table != null) Spacer(20);
            }
            Start("sectPr");
            Tag("pgSz", "w", pageWidth, "h", pageHeight, "orient", landscape ? "landscape" : "portrait");
            Tag("pgMar", "top", margin, "left", margin, "right", margin, "bottom", margin,
                "header", margin / 2, "footer", margin / 2, "gutter", 0);
            if (exact) Value("vAlign", "center");
            End(); End(); End();
            x.WriteEndDocument();
        }
        void PictureOnly() {
            double ratio = Math.Min((double)(areaWidth - 36) / image.W, (double)(areaHeight - 200) / image.H);
            string size = " cx=\"" + Math.Round(image.W * ratio * 635).ToString(Inv) +
                          "\" cy=\"" + Math.Round(image.H * ratio * 635).ToString(Inv) + "\"";
            Start("p"); Start("pPr"); Value("snapToGrid", 0);
            Tag("spacing", "before", 0, "after", 0, "line", 240, "lineRule", "auto");
            Value("jc", "center");
            Start("rPr"); Value("sz", 2); End(); End();
            Start("r"); Start("rPr"); Value("sz", 2); End(); Start("drawing");
            x.WriteRaw("<wp:inline xmlns:wp=\"" + D + "wordprocessingDrawing\" xmlns:a=\"" + D + "main\" xmlns:pic=\"" + D + "picture\" distT=\"0\" distB=\"0\" distL=\"0\" distR=\"0\">" +
                "<wp:extent" + size + "/><wp:docPr id=\"1\" name=\"页面原图\" descr=\"页面原图\"/>" +
                "<wp:cNvGraphicFramePr><a:graphicFrameLocks noChangeAspect=\"1\"/></wp:cNvGraphicFramePr>" +
                "<a:graphic><a:graphicData uri=\"" + D + "picture\"><pic:pic>" +
                "<pic:nvPicPr><pic:cNvPr id=\"1\" name=\"image1.png\"/><pic:cNvPicPr><a:picLocks noChangeAspect=\"1\"/></pic:cNvPicPr></pic:nvPicPr>" +
                "<pic:blipFill><a:blip r:embed=\"rIdImage\"/><a:stretch><a:fillRect/></a:stretch></pic:blipFill>" +
                "<pic:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext" + size + "/></a:xfrm>" +
                "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></pic:spPr>" +
                "</pic:pic></a:graphicData></a:graphic></wp:inline>");
            End(); End(); End();
        }
        void Spacer(int amount) {
            Start("p"); Start("pPr");
            Tag("spacing", "before", 0, "after", 0, "line", amount, "lineRule", "exact");
            Start("rPr"); Value("sz", 2); End(); End(); End();
        }
        void Run(string text, CellLook look, int size, bool bold, bool heading, bool breakBefore) {
            Start("r"); Start("rPr");
            Tag("rFonts", "ascii", "Times New Roman", "hAnsi", "Times New Roman", "eastAsia", heading ? "黑体" : "宋体");
            if (bold || heading) Tag("b");
            Value("color", Rgb(look.Foreground, "151515")); Value("sz", size); Value("szCs", size); End();
            if (breakBefore) Tag("br");
            string s = Clean(text);
            int first = 0;
            for (int i = 0; i <= s.Length; i++) {
                if (i < s.Length && s[i] != '\n' && s[i] != '\t') continue;
                if (i > first) {
                    Start("t");
                    x.WriteAttributeString("xml", "space", "http://www.w3.org/XML/1998/namespace", "preserve");
                    x.WriteString(s.Substring(first, i - first)); End();
                }
                if (i < s.Length) Tag(s[i] == '\t' ? "tab" : "br");
                first = i + 1;
            }
            End();
        }
        int Gap(int idx) {
            if (idx == 0) return 0;
            var a = parts[idx - 1]; var b = parts[idx];
            if (a.Box.IsEmpty || b.Box.IsEmpty) return 0;
            int pixels = b.Box.Top - a.Box.Bottom;
            double natural = normal * (a.Table != null || b.Table != null ? .08 : .27);
            return Clamp((pixels - natural) * Math.Min(scale, 250.0 / normal), 0, 1200);
        }
        bool IsHeading(int i) {
            var b = parts[i];
            if (b.Look != null && b.Look.Heading) return true;
            if (b.Box.IsEmpty || string.IsNullOrWhiteSpace(b.Text) || b.Text.Length > 66) return false;
            return Ink(b) >= 1.28 * normal && (i == 0 || b.Box.Width < .84 * content.Width ||
                (b.Look != null && b.Look.Weight >= 26));
        }
        int Align(WordPart b) {
            int marked = b.Look == null ? 0 : b.Look.Alignment;
            if (b.Box.IsEmpty) return marked == 2 ? 2 : 0;
            double left = b.Box.Left - content.Left, right = content.Right - b.Box.Right;
            if (left > normal && Math.Abs(left - right) < Math.Max(normal, .05 * content.Width)) return 1;
            if (left > .32 * content.Width && right < .10 * content.Width) return 2;
            return marked == 1 && Math.Abs(left - right) > normal * .8 ? 0 : marked;
        }
        bool Continues(int prior, int next) {
            var a = parts[prior]; var b = parts[next];
            if (a.Table != null || b.Table != null || a.Box.IsEmpty || b.Box.IsEmpty ||
                string.IsNullOrEmpty(a.Text) || string.IsNullOrEmpty(b.Text) ||
                IsHeading(prior) || IsHeading(next) || Align(a) != 0 || Align(b) != 0) return false;
            if (a.Text.IndexOfAny(new [] { '\t', '\n', '\r' }) >= 0 || b.Text.IndexOfAny(new [] { '\t', '\n', '\r' }) >= 0)
                return false;
            if ("。！？：;:!?".IndexOf(a.Text[a.Text.Length - 1]) >= 0) return false;
            int delta = b.Box.Top - a.Box.Bottom;
            return a.Box.Width > .62 * content.Width && content.Right - a.Box.Right < normal * 1.45 &&
                Math.Abs(Ink(a) - Ink(b)) < .25 * normal && Math.Abs(b.Box.Left - content.Left) < .66 * normal &&
                delta >= -normal * .28 && delta < normal * .81 &&
                (a.Look == null || b.Look == null || a.Look.Background == b.Look.Background);
        }
        int Paragraph(int i) {
            WordPart block = parts[i];
            CellLook look = block.Look ?? new CellLook();
            bool heading = IsHeading(i);
            int align = Align(block), last = i;
            while (last + 1 < parts.Count && Continues(last, last + 1)) last++;
            int left = 0, right = 0, first = 0;
            if (!block.Box.IsEmpty && align != 1) {
                if (align == 2) right = Clamp((content.Right - block.Box.Right) * scale, 0, areaWidth / 2);
                else {
                    int offset = last == i ? block.Box.Left : parts[last].Box.Left;
                    left = Clamp((offset - content.Left) * scale, 0, areaWidth * 3 / 4);
                    first = Clamp((block.Box.Left - offset) * scale, 0, areaWidth / 4);
                }
            }
            int sz = Clamp((Ink(block) > 0 ? Ink(block) : normal) * Math.Min(scale, 245.0 / normal) / 10.0,
                heading ? 28 : 16, heading ? 54 : 32);
            double em = WidthEm(block.Text);
            if (em > 0) sz = Math.Min(sz, Clamp((areaWidth - left - right - first) / (em * 10.2), 14, 54));
            Start("p"); Start("pPr");
            if (heading) Value("pStyle", "Heading1");
            string fill = Rgb(look.Background, "FFFFFF");
            if (fill != "FFFFFF") Tag("shd", "val", "clear", "fill", fill);
            int tabs = (block.Text ?? "").Count(c => c == '\t');
            if (tabs > 0) {
                tabs = Math.Min(63, tabs);
                Start("tabs");
                for (int t = 1; t <= tabs; t++) Tag("tab", "val", "left", "pos", left + (areaWidth - left - right) * t / (tabs + 1));
                End();
            }
            Value("wordWrap", 1); Value("autoSpaceDE", 0); Value("autoSpaceDN", 0); Value("snapToGrid", 0);
            Tag("spacing", "before", Gap(i), "after", 0, "line", 255, "lineRule", "auto");
            Tag("ind", "left", left, "right", right, "firstLine", first);
            Value("jc", Alignment(align)); End();
            for (int j = i; j <= last; j++) {
                var p = parts[j]; var style = p.Look ?? look;
                Run(p.Text, style, sz, style.Weight >= 28, heading, j != i);
            }
            End();
            return last;
        }

        // Widths are measured from unmerged cell extents. Keep enough space for narrow
        // columns and distribute rounding errors cumulatively, so the table fits the page.
        static int[] ColumnWidths(Sheet table, int start, int end, int total) {
            int n = end - start;
            var width = new int[n];
            for (int c = start; c < end; c++) {
                int col = c;
                int px = Layout.Median(table.Data.Select(row => row[col])
                    .Select(cell => cell.OriginalBox.Width > 0 ? cell.OriginalBox.Width :
                        cell.Box.Width / Math.Max(1, cell.ColSpan)).Where(v => v > 0));
                if (px <= 0) px = Clamp(30 + table.Data.Max(row => WidthEm(row[col].Text) * 20 / Math.Max(1, row[col].ColSpan)), 50, 380);
                width[c - start] = px;
            }
            int minimum = Math.Min(280, total / n / 2);
            double factor = (double)total / width.Sum();
            for (int i = 0; i < n; i++) width[i] = Math.Max(minimum, (int)Math.Round(width[i] * factor));
            double k = (double)total / width.Sum();
            int raw = 0, prior = 0;
            for (int i = 0; i < n; i++) {
                raw += width[i];
                int boundary = i == n - 1 ? total : (int)Math.Round(raw * k);
                width[i] = boundary - prior; prior = boundary;
            }
            return width;
        }
        void Table(WordPart block) {
            Sheet sheet = block.Table;
            if (sheet.Rows == 0 || sheet.Cols == 0) return;
            var owner = new int[sheet.Rows, sheet.Cols];
            for (int r = 0; r < sheet.Rows; r++) for (int c = 0; c < sheet.Cols; c++) {
                var cell = sheet[r,c];
                if (owner[r,c] > 0) continue;
                int index = 1 + r * sheet.Cols + c;
                for (int y = r; y < Math.Min(sheet.Rows, r + Math.Max(1, cell.RowSpan)); y++)
                    for (int z = c; z < Math.Min(sheet.Cols, c + Math.Max(1, cell.ColSpan)); z++)
                        owner[y,z] = index;
            }
            // Word supports up to 63 grid columns. Split larger sheets into consecutive panels.
            int step = sheet.Cols <= 63 ? sheet.Cols : 40;
            for (int start = 0; start < sheet.Cols; start += step) {
                if (start > 0) Spacer(130);
                Panel(block, owner, start, Math.Min(start + step, sheet.Cols));
            }
        }
        void Panel(WordPart block, int[,] owner, int start, int end) {
            Sheet t = block.Table;
            int n = end - start;
            int width = (block.Box.IsEmpty || t.Cols > 63) ? areaWidth :
                Clamp(block.Box.Width * scale, Math.Min(areaWidth, Math.Max(n * 370, areaWidth / 3)), areaWidth);
            int indent = Clamp((block.Box.Left - content.Left) * scale, 0, areaWidth - width);
            int[] widths = ColumnWidths(t, start, end, width);
            int side = Math.Min(52, widths.Min() / 9);
            int localNormal = Layout.Median(t.Data.SelectMany(row => row)
                .Where(c => c.Look.InkHeight > 3 && !c.Look.Heading).Select(c => c.Look.InkHeight));
            if (localNormal < 4) localNormal = normal;
            double localScale = block.Box.Width > 0 && t.Cols == n ? (double)width / block.Box.Width : 210.0 / localNormal;
            int bodySize = Clamp(localScale * localNormal / 10, 13, 24);
            Start("tbl"); Start("tblPr");
            Tag("tblW", "w", width, "type", "dxa"); Value("jc", "left");
            Tag("tblInd", "w", indent, "type", "dxa");
            Start("tblBorders");
            foreach (string edge in new [] { "top", "left", "bottom", "right", "insideH", "insideV" }) {
                if (t.Ruled) Tag(edge, "val", "single", "sz", 4, "space", 0, "color", "434343");
                else Value(edge, "nil");
            }
            End(); Tag("tblLayout", "type", "fixed");
            Start("tblCellMar");
            Tag("top", "w", 12, "type", "dxa"); Tag("left", "w", side, "type", "dxa");
            Tag("bottom", "w", 12, "type", "dxa"); Tag("right", "w", side, "type", "dxa");
            End(); End();
            Start("tblGrid"); foreach (int w in widths) Tag("gridCol", "w", w); End();
            for (int r = 0; r < t.Rows; r++) {
                int height = Layout.Median(t.Data[r].Select(c => c.OriginalBox.Height > 0 ?
                    c.OriginalBox.Height : c.Box.Height / Math.Max(1, c.RowSpan)).Where(v => v > 0));
                int ht = Clamp(height * localScale, bodySize * 11 + 24, Math.Min(2700, areaHeight / 3));
                Start("tr"); Start("trPr");
                if (ht <= 960 && t.Data[r].All(c => c.Text.Length <= 120)) Tag("cantSplit");
                Tag("trHeight", "val", ht, "hRule", "atLeast"); End();
                for (int c = start; c < end;) {
                    int index = owner[r,c] - 1;
                    int anchorR = index / t.Cols, anchorC = index % t.Cols;
                    Cell cell = t[anchorR, anchorC];
                    int stop = c + 1, twips = widths[c - start];
                    while (stop < end && owner[r,stop] == index + 1) { twips += widths[stop - start]; ++stop; }
                    var look = cell.Look;
                    bool head = look.Heading || cell.ColSpan == t.Cols && t.Cols > 1;
                    bool continuation = anchorR != r;
                    string val = continuation || anchorC < start ? "" : cell.Text;
                    double ratio = look.InkHeight <= 0 ? 1 : (double)look.InkHeight / localNormal;
                    int size = Clamp(bodySize * ratio, head ? bodySize + 4 : bodySize * 4 / 5, head ? 44 : bodySize + 6);
                    double em = WidthEm(val);
                    if (em > 0) size = Math.Min(size, Clamp((twips - 2 * side) / (10.3 * em), Math.Max(12, bodySize * 3 / 4), 44));
                    Start("tc"); Start("tcPr"); Tag("tcW", "w", twips, "type", "dxa");
                    if (stop - c > 1) Value("gridSpan", stop - c);
                    if (cell.RowSpan > 1) Value("vMerge", continuation ? "continue" : "restart");
                    Tag("shd", "val", "clear", "fill", Rgb(look.Background, "FFFFFF"));
                    Value("vAlign", "center"); End();
                    Start("p"); Start("pPr");
                    Value("wordWrap", 1); Value("autoSpaceDE", 0); Value("autoSpaceDN", 0); Value("snapToGrid", 0);
                    Tag("spacing", "before", 0, "after", 0, "line", 240, "lineRule", "auto");
                    Value("jc", head ? "center" : Alignment(look.Alignment));
                    Start("rPr"); Value("sz", val.Length == 0 ? 2 : size); End(); End();
                    if (val.Length > 0) Run(val, look, size, look.Weight >= 27, head, false);
                    End(); End();
                    c = stop;
                }
                End();
            }
            End();
        }
    }
}
}
