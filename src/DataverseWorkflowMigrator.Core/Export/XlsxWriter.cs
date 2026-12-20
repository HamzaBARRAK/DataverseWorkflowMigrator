using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;

namespace DataverseWorkflowMigrator.Core.Export
{
    /// <summary>A worksheet: a header row, data rows and column widths.</summary>
    public sealed class XlsxSheet
    {
        public XlsxSheet(string name, IEnumerable<string> headers)
        {
            Name = name;
            Headers = headers.ToList();
        }

        public string Name { get; }
        public IReadOnlyList<string> Headers { get; }

        /// <summary>Cells: string, bool, DateTime, a number type, or null for an empty cell.</summary>
        public List<object?[]> Rows { get; } = new List<object?[]>();

        /// <summary>Column widths in characters; missing columns get a width computed from their content.</summary>
        public Dictionary<int, double> Widths { get; } = new Dictionary<int, double>();

        public void Add(params object?[] cells) => Rows.Add(cells);
    }

    /// <summary>
    /// Minimal Office Open XML spreadsheet writer, without any dependency: inline strings, a bold header row with a filter,
    /// a frozen header, numbers and dates. Enough for audit exports; not a general purpose library.
    /// </summary>
    public static class XlsxWriter
    {
        private const string MainNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private const string RelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private const string PackageRelNs = "http://schemas.openxmlformats.org/package/2006/relationships";

        // Styles (cellXfs indexes): 0 normal, 1 bold header, 2 date and time, 3 percentage, 4 decimal.
        private const int HeaderStyle = 1;
        private const int DateStyle = 2;

        public static void Write(Stream output, IReadOnlyList<XlsxSheet> sheets)
        {
            if (sheets.Count == 0) throw new ArgumentException("At least one sheet is required.", nameof(sheets));
            var names = UniqueSheetNames(sheets);

            using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
            {
                Entry(zip, "[Content_Types].xml", w =>
                {
                    w.WriteStartElement("Types", "http://schemas.openxmlformats.org/package/2006/content-types");
                    Default(w, "rels", "application/vnd.openxmlformats-package.relationships+xml");
                    Default(w, "xml", "application/xml");
                    Override(w, "/xl/workbook.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml");
                    Override(w, "/xl/styles.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml");
                    for (var i = 0; i < sheets.Count; i++)
                        Override(w, "/xl/worksheets/sheet" + (i + 1) + ".xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml");
                    w.WriteEndElement();
                });

                Entry(zip, "_rels/.rels", w =>
                {
                    w.WriteStartElement("Relationships", PackageRelNs);
                    Relationship(w, "rId1", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument", "xl/workbook.xml");
                    w.WriteEndElement();
                });

                Entry(zip, "xl/workbook.xml", w =>
                {
                    w.WriteStartElement("workbook", MainNs);
                    w.WriteAttributeString("xmlns", "r", null, RelNs);
                    w.WriteStartElement("sheets", MainNs);
                    for (var i = 0; i < sheets.Count; i++)
                    {
                        w.WriteStartElement("sheet", MainNs);
                        w.WriteAttributeString("name", names[i]);
                        w.WriteAttributeString("sheetId", (i + 1).ToString(CultureInfo.InvariantCulture));
                        w.WriteAttributeString("id", RelNs, "rId" + (i + 1));
                        w.WriteEndElement();
                    }
                    w.WriteEndElement();
                    w.WriteStartElement("definedNames", MainNs);
                    for (var i = 0; i < sheets.Count; i++)
                    {
                        if (sheets[i].Headers.Count == 0) continue;
                        w.WriteStartElement("definedName", MainNs);
                        w.WriteAttributeString("name", "_xlnm._FilterDatabase");
                        w.WriteAttributeString("localSheetId", i.ToString(CultureInfo.InvariantCulture));
                        w.WriteAttributeString("hidden", "1");
                        w.WriteString("'" + names[i].Replace("'", "''") + "'!" + FilterRange(sheets[i], absolute: true));
                        w.WriteEndElement();
                    }
                    w.WriteEndElement();
                    w.WriteEndElement();
                });

                Entry(zip, "xl/_rels/workbook.xml.rels", w =>
                {
                    w.WriteStartElement("Relationships", PackageRelNs);
                    for (var i = 0; i < sheets.Count; i++)
                        Relationship(w, "rId" + (i + 1), "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet", "worksheets/sheet" + (i + 1) + ".xml");
                    Relationship(w, "rId" + (sheets.Count + 1), "http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles", "styles.xml");
                    w.WriteEndElement();
                });

                Entry(zip, "xl/styles.xml", WriteStyles);

                for (var i = 0; i < sheets.Count; i++)
                {
                    var sheet = sheets[i];
                    Entry(zip, "xl/worksheets/sheet" + (i + 1) + ".xml", w => WriteSheet(w, sheet));
                }
            }
        }

        private static void WriteSheet(XmlWriter w, XlsxSheet sheet)
        {
            var columnCount = Math.Max(sheet.Headers.Count, sheet.Rows.Select(r => r.Length).DefaultIfEmpty(0).Max());
            w.WriteStartElement("worksheet", MainNs);

            if (sheet.Headers.Count > 0)
            {
                w.WriteStartElement("sheetViews", MainNs);
                w.WriteStartElement("sheetView", MainNs);
                w.WriteAttributeString("workbookViewId", "0");
                w.WriteStartElement("pane", MainNs);
                w.WriteAttributeString("ySplit", "1");
                w.WriteAttributeString("topLeftCell", "A2");
                w.WriteAttributeString("activePane", "bottomLeft");
                w.WriteAttributeString("state", "frozen");
                w.WriteEndElement();
                w.WriteEndElement();
                w.WriteEndElement();
            }

            if (columnCount > 0)
            {
                w.WriteStartElement("cols", MainNs);
                for (var c = 0; c < columnCount; c++)
                {
                    w.WriteStartElement("col", MainNs);
                    var index = (c + 1).ToString(CultureInfo.InvariantCulture);
                    w.WriteAttributeString("min", index);
                    w.WriteAttributeString("max", index);
                    w.WriteAttributeString("width", Width(sheet, c).ToString("0.##", CultureInfo.InvariantCulture));
                    w.WriteAttributeString("customWidth", "1");
                    w.WriteEndElement();
                }
                w.WriteEndElement();
            }

            w.WriteStartElement("sheetData", MainNs);
            var rowIndex = 0;
            if (sheet.Headers.Count > 0)
                WriteRow(w, ++rowIndex, sheet.Headers.Cast<object?>().ToArray(), HeaderStyle);
            foreach (var row in sheet.Rows)
                WriteRow(w, ++rowIndex, row, null);
            w.WriteEndElement();

            if (sheet.Headers.Count > 0)
            {
                w.WriteStartElement("autoFilter", MainNs);
                w.WriteAttributeString("ref", FilterRange(sheet, absolute: false));
                w.WriteEndElement();
            }
            w.WriteEndElement();
        }

        private static void WriteRow(XmlWriter w, int rowIndex, object?[] cells, int? style)
        {
            w.WriteStartElement("row", MainNs);
            w.WriteAttributeString("r", rowIndex.ToString(CultureInfo.InvariantCulture));
            for (var c = 0; c < cells.Length; c++)
            {
                var value = cells[c];
                if (value == null) continue;
                w.WriteStartElement("c", MainNs);
                w.WriteAttributeString("r", ColumnName(c) + rowIndex.ToString(CultureInfo.InvariantCulture));
                switch (value)
                {
                    case bool b:
                        w.WriteAttributeString("t", "b");
                        if (style != null) w.WriteAttributeString("s", style.Value.ToString(CultureInfo.InvariantCulture));
                        w.WriteElementString("v", MainNs, b ? "1" : "0");
                        break;
                    case DateTime date:
                        w.WriteAttributeString("s", DateStyle.ToString(CultureInfo.InvariantCulture));
                        w.WriteElementString("v", MainNs, date.ToOADate().ToString("R", CultureInfo.InvariantCulture));
                        break;
                    case XlsxNumber number:
                        w.WriteAttributeString("s", number.Style.ToString(CultureInfo.InvariantCulture));
                        w.WriteElementString("v", MainNs, number.Value.ToString("R", CultureInfo.InvariantCulture));
                        break;
                    case int _:
                    case long _:
                    case double _:
                    case float _:
                    case decimal _:
                        if (style != null) w.WriteAttributeString("s", style.Value.ToString(CultureInfo.InvariantCulture));
                        w.WriteElementString("v", MainNs, Convert.ToString(value, CultureInfo.InvariantCulture));
                        break;
                    default:
                        w.WriteAttributeString("t", "inlineStr");
                        if (style != null) w.WriteAttributeString("s", style.Value.ToString(CultureInfo.InvariantCulture));
                        w.WriteStartElement("is", MainNs);
                        w.WriteStartElement("t", MainNs);
                        var text = CleanText(Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty);
                        if (text.Length > 0 && (char.IsWhiteSpace(text[0]) || char.IsWhiteSpace(text[text.Length - 1])))
                            w.WriteAttributeString("xml", "space", "http://www.w3.org/XML/1998/namespace", "preserve");
                        w.WriteString(text);
                        w.WriteEndElement();
                        w.WriteEndElement();
                        break;
                }
                w.WriteEndElement();
            }
            w.WriteEndElement();
        }

        private static void WriteStyles(XmlWriter w)
        {
            w.WriteStartElement("styleSheet", MainNs);

            w.WriteStartElement("numFmts", MainNs);
            w.WriteAttributeString("count", "1");
            w.WriteStartElement("numFmt", MainNs);
            w.WriteAttributeString("numFmtId", "164");
            w.WriteAttributeString("formatCode", "yyyy-mm-dd hh:mm");
            w.WriteEndElement();
            w.WriteEndElement();

            w.WriteStartElement("fonts", MainNs);
            w.WriteAttributeString("count", "2");
            Font(w, bold: false);
            Font(w, bold: true);
            w.WriteEndElement();

            w.WriteStartElement("fills", MainNs);
            w.WriteAttributeString("count", "2");
            Fill(w, "none");
            Fill(w, "gray125");
            w.WriteEndElement();

            w.WriteStartElement("borders", MainNs);
            w.WriteAttributeString("count", "1");
            w.WriteStartElement("border", MainNs);
            foreach (var side in new[] { "left", "right", "top", "bottom", "diagonal" })
            {
                w.WriteStartElement(side, MainNs);
                w.WriteEndElement();
            }
            w.WriteEndElement();
            w.WriteEndElement();

            w.WriteStartElement("cellStyleXfs", MainNs);
            w.WriteAttributeString("count", "1");
            Xf(w, 0, 0, inCellXfs: false);
            w.WriteEndElement();

            w.WriteStartElement("cellXfs", MainNs);
            w.WriteAttributeString("count", "5");
            Xf(w, 0, 0, inCellXfs: true);
            Xf(w, 0, 1, inCellXfs: true);
            Xf(w, 164, 0, inCellXfs: true);
            Xf(w, 9, 0, inCellXfs: true);
            Xf(w, 2, 0, inCellXfs: true);
            w.WriteEndElement();

            w.WriteStartElement("cellStyles", MainNs);
            w.WriteAttributeString("count", "1");
            w.WriteStartElement("cellStyle", MainNs);
            w.WriteAttributeString("name", "Normal");
            w.WriteAttributeString("xfId", "0");
            w.WriteAttributeString("builtinId", "0");
            w.WriteEndElement();
            w.WriteEndElement();

            w.WriteEndElement();
        }

        private static void Font(XmlWriter w, bool bold)
        {
            w.WriteStartElement("font", MainNs);
            if (bold)
            {
                w.WriteStartElement("b", MainNs);
                w.WriteEndElement();
            }
            w.WriteStartElement("sz", MainNs);
            w.WriteAttributeString("val", "11");
            w.WriteEndElement();
            w.WriteStartElement("name", MainNs);
            w.WriteAttributeString("val", "Calibri");
            w.WriteEndElement();
            w.WriteEndElement();
        }

        private static void Fill(XmlWriter w, string pattern)
        {
            w.WriteStartElement("fill", MainNs);
            w.WriteStartElement("patternFill", MainNs);
            w.WriteAttributeString("patternType", pattern);
            w.WriteEndElement();
            w.WriteEndElement();
        }

        private static void Xf(XmlWriter w, int numFmtId, int fontId, bool inCellXfs)
        {
            w.WriteStartElement("xf", MainNs);
            w.WriteAttributeString("numFmtId", numFmtId.ToString(CultureInfo.InvariantCulture));
            w.WriteAttributeString("fontId", fontId.ToString(CultureInfo.InvariantCulture));
            w.WriteAttributeString("fillId", "0");
            w.WriteAttributeString("borderId", "0");
            if (inCellXfs)
            {
                w.WriteAttributeString("xfId", "0");
                if (numFmtId != 0) w.WriteAttributeString("applyNumberFormat", "1");
                if (fontId != 0) w.WriteAttributeString("applyFont", "1");
            }
            w.WriteEndElement();
        }

        private static void Entry(ZipArchive zip, string path, Action<XmlWriter> write)
        {
            var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
            using (var stream = entry.Open())
            using (var writer = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = false }))
            {
                writer.WriteStartDocument(true);
                write(writer);
                writer.WriteEndDocument();
            }
        }

        private static void Default(XmlWriter w, string extension, string contentType)
        {
            w.WriteStartElement("Default", "http://schemas.openxmlformats.org/package/2006/content-types");
            w.WriteAttributeString("Extension", extension);
            w.WriteAttributeString("ContentType", contentType);
            w.WriteEndElement();
        }

        private static void Override(XmlWriter w, string part, string contentType)
        {
            w.WriteStartElement("Override", "http://schemas.openxmlformats.org/package/2006/content-types");
            w.WriteAttributeString("PartName", part);
            w.WriteAttributeString("ContentType", contentType);
            w.WriteEndElement();
        }

        private static void Relationship(XmlWriter w, string id, string type, string target)
        {
            w.WriteStartElement("Relationship", PackageRelNs);
            w.WriteAttributeString("Id", id);
            w.WriteAttributeString("Type", type);
            w.WriteAttributeString("Target", target);
            w.WriteEndElement();
        }

        private static string FilterRange(XlsxSheet sheet, bool absolute)
        {
            var last = ColumnName(Math.Max(1, sheet.Headers.Count) - 1);
            var lastRow = (sheet.Rows.Count + 1).ToString(CultureInfo.InvariantCulture);
            return absolute ? "$A$1:$" + last + "$" + lastRow : "A1:" + last + lastRow;
        }

        private static double Width(XlsxSheet sheet, int column)
        {
            if (sheet.Widths.TryGetValue(column, out var width)) return width;
            var longest = sheet.Rows.Select(r => column < r.Length ? Display(r[column]).Length : 0)
                .Concat(new[] { column < sheet.Headers.Count ? sheet.Headers[column].Length + 3 : 0 })
                .Max();
            return Math.Min(60, Math.Max(8, longest + 2));
        }

        private static string Display(object? value) =>
            value is DateTime ? "yyyy-mm-dd hh:mm" : value is XlsxNumber n ? n.Value.ToString("0.00", CultureInfo.InvariantCulture) : Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;

        /// <summary>Column letters: 0 → A, 25 → Z, 26 → AA.</summary>
        public static string ColumnName(int index)
        {
            var name = string.Empty;
            for (var i = index + 1; i > 0; i = (i - 1) / 26)
                name = (char)('A' + (i - 1) % 26) + name;
            return name;
        }

        /// <summary>Removes the characters XML 1.0 forbids and truncates to the Excel cell limit.</summary>
        private static string CleanText(string text)
        {
            var builder = new StringBuilder(text.Length);
            foreach (var c in text)
                if (c == '\t' || c == '\n' || c == '\r' || (c >= 0x20 && c != 0xFFFE && c != 0xFFFF)) builder.Append(c);
            return builder.Length > 32767 ? builder.ToString(0, 32767) : builder.ToString();
        }

        /// <summary>Sheet names: at most 31 characters, none of []:*?/\, unique ignoring case.</summary>
        private static List<string> UniqueSheetNames(IReadOnlyList<XlsxSheet> sheets)
        {
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var names = new List<string>();
            foreach (var sheet in sheets)
            {
                var clean = new string(sheet.Name.Where(c => "[]:*?/\\".IndexOf(c) < 0).ToArray()).Trim('\'').Trim();
                if (clean.Length == 0) clean = "Sheet";
                if (clean.Length > 31) clean = clean.Substring(0, 31);
                var candidate = clean;
                for (var n = 2; !used.Add(candidate); n++)
                {
                    var suffix = " (" + n + ")";
                    candidate = (clean.Length + suffix.Length > 31 ? clean.Substring(0, 31 - suffix.Length) : clean) + suffix;
                }
                names.Add(candidate);
            }
            return names;
        }
    }

    /// <summary>A number with a display style: <see cref="Percent"/> or <see cref="Decimal"/>.</summary>
    public readonly struct XlsxNumber
    {
        private XlsxNumber(double value, int style)
        {
            Value = value;
            Style = style;
        }

        public double Value { get; }
        public int Style { get; }

        public static XlsxNumber Percent(double value) => new XlsxNumber(value, 3);
        public static XlsxNumber Decimal(double value) => new XlsxNumber(value, 4);
    }
}
