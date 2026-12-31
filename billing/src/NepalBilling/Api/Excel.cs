using System.Globalization;
using System.IO.Compression;
using System.Xml;

namespace NepalBilling.Api;

/// <summary>Writes a table as an Excel file (.xlsx): a zip with a few small XML files, so it needs no extra library.</summary>
public static class Excel
{
    const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main", Rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships", Pack = "http://schemas.openxmlformats.org/package/2006/";

    public static IResult File(string[] head, IReadOnlyList<string?[]> rows, string name) =>
        Results.File(Write(head, rows), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", name + ".xlsx");

    public static byte[] Write(string[] head, IReadOnlyList<string?[]> rows)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            Text(zip, "[Content_Types].xml", $"""<Types xmlns="{Pack}content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/><Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/></Types>""");
            Text(zip, "_rels/.rels", $"""<Relationships xmlns="{Pack}relationships"><Relationship Id="r1" Type="{Rel}/officeDocument" Target="xl/workbook.xml"/></Relationships>""");
            Text(zip, "xl/workbook.xml", $"""<workbook xmlns="{Main}" xmlns:r="{Rel}"><sheets><sheet name="Book" sheetId="1" r:id="r1"/></sheets></workbook>""");
            Text(zip, "xl/_rels/workbook.xml.rels", $"""<Relationships xmlns="{Pack}relationships"><Relationship Id="r1" Type="{Rel}/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="r2" Type="{Rel}/styles" Target="styles.xml"/></Relationships>""");
            // Style 1 is the bold heading, 2 an amount with two decimals.
            Text(zip, "xl/styles.xml", $"""<styleSheet xmlns="{Main}"><fonts count="2"><font><sz val="11"/><name val="Calibri"/></font><font><b/><sz val="11"/><name val="Calibri"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border/></borders><cellStyleXfs count="1"><xf/></cellStyleXfs><cellXfs count="3"><xf/><xf fontId="1" applyFont="1"/><xf numFmtId="4" applyNumberFormat="1"/></cellXfs></styleSheet>""");
            using var x = XmlWriter.Create(zip.CreateEntry("xl/worksheets/sheet1.xml").Open(), new() { CloseOutput = true });
            x.WriteStartElement("worksheet", Main);
            x.WriteStartElement("sheetData", Main);
            Row(x, head, 1);
            foreach (var r in rows) Row(x, r, 0);
            x.WriteEndElement();
            x.WriteEndElement();
        }
        return buffer.ToArray();
    }

    static void Row(XmlWriter x, string?[] cells, int style)
    {
        x.WriteStartElement("row", Main);
        foreach (var c in cells)
        {
            x.WriteStartElement("c", Main);
            // Only amounts ("12.50") become numbers. PANs and bill numbers stay text, so no zero in front is lost, and text is never run as a formula.
            if (style == 0 && c is { Length: > 3 } && c[^3] == '.' && decimal.TryParse(c, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _))
            {
                x.WriteAttributeString("s", "2");
                x.WriteElementString("v", Main, c);
            }
            else if (!string.IsNullOrEmpty(c))
            {
                if (style > 0) x.WriteAttributeString("s", style.ToString(CultureInfo.InvariantCulture));
                x.WriteAttributeString("t", "inlineStr");
                x.WriteStartElement("is", Main);
                x.WriteElementString("t", Main, new string([.. c.Where(XmlConvert.IsXmlChar)]));
                x.WriteEndElement();
            }
            x.WriteEndElement();
        }
        x.WriteEndElement();
    }

    static void Text(ZipArchive zip, string path, string xml)
    {
        using var w = new StreamWriter(zip.CreateEntry(path).Open());
        w.Write("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""" + xml);
    }
}
