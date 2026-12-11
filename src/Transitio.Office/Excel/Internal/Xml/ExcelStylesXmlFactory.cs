using System.Globalization;
using System.Xml.Linq;
 
namespace Transitio.Office;
 
// xl/styles.xml. CT_Stylesheet requires its children in a fixed order:
// numFmts, fonts, fills, borders, cellStyleXfs, cellXfs, cellStyles.
internal static class ExcelStylesXmlFactory
{
    internal static XDocument Create(ExcelStyleRegistry registry)
    {
        var main = ExcelXmlNamespaces.Main;
        var styleSheet = new XElement(main + "styleSheet");
 
        if (registry.CustomNumberFormats.Count > 0)
        {
            var numFmts = new XElement(main + "numFmts", Count(registry.CustomNumberFormats.Count));
            for (var i = 0; i < registry.CustomNumberFormats.Count; i++)
            {
                numFmts.Add(new XElement(main + "numFmt",
                    new XAttribute("numFmtId", (ExcelStyleRegistry.CustomNumberFormatIdStart + i).ToString(CultureInfo.InvariantCulture)),
                    new XAttribute("formatCode", registry.CustomNumberFormats[i])));
            }
            styleSheet.Add(numFmts);
        }
 
        var fonts = new XElement(main + "fonts", Count(registry.Fonts.Count));
        foreach (var font in registry.Fonts)
            fonts.Add(CreateFont(main, font));
        styleSheet.Add(fonts);
 
        var fills = new XElement(main + "fills", Count(2 + registry.SolidFillColors.Count),
            CreatePatternFill(main, "none"),
            CreatePatternFill(main, "gray125"));
        foreach (var color in registry.SolidFillColors)
        {
            fills.Add(new XElement(main + "fill",
                new XElement(main + "patternFill",
                    new XAttribute("patternType", "solid"),
                    new XElement(main + "fgColor", new XAttribute("rgb", "FF" + color)),
                    new XElement(main + "bgColor", new XAttribute("indexed", "64")))));
        }
        styleSheet.Add(fills);
 
        var borders = new XElement(main + "borders", Count(registry.UsesBorders ? 2 : 1), CreateEmptyBorder(main));
        if (registry.UsesBorders)
            borders.Add(CreateThinBorder(main));
        styleSheet.Add(borders);
 
        styleSheet.Add(new XElement(main + "cellStyleXfs", Count(1),
            new XElement(main + "xf",
                new XAttribute("numFmtId", "0"), new XAttribute("fontId", "0"),
                new XAttribute("fillId", "0"), new XAttribute("borderId", "0"))));
 
        var cellXfs = new XElement(main + "cellXfs", Count(registry.Xfs.Count));
        foreach (var xf in registry.Xfs)
            cellXfs.Add(CreateXf(main, xf));
        styleSheet.Add(cellXfs);
 
        styleSheet.Add(new XElement(main + "cellStyles", Count(1),
            new XElement(main + "cellStyle",
                new XAttribute("name", "Normal"), new XAttribute("xfId", "0"), new XAttribute("builtinId", "0"))));
 
        return new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), styleSheet);
    }
 
    private static XAttribute Count(int count) => new("count", count.ToString(CultureInfo.InvariantCulture));
 
    private static XElement CreateFont(XNamespace main, ExcelFontDef font)
    {
        // Conventional child order (b, i, sz, color, name, family) - Excel is stricter about this
        // than the schema's choice group technically requires.
        var element = new XElement(main + "font");
        if (font.Bold)
            element.Add(new XElement(main + "b"));
        if (font.Italic)
            element.Add(new XElement(main + "i"));
        element.Add(new XElement(main + "sz", new XAttribute("val", font.Size.ToString(CultureInfo.InvariantCulture))));
        if (font.ColorHex != null)
            element.Add(new XElement(main + "color", new XAttribute("rgb", "FF" + font.ColorHex)));
        element.Add(new XElement(main + "name", new XAttribute("val", "Calibri")));
        element.Add(new XElement(main + "family", new XAttribute("val", "2")));
        return element;
    }
 
    private static XElement CreatePatternFill(XNamespace main, string patternType)
        => new(main + "fill", new XElement(main + "patternFill", new XAttribute("patternType", patternType)));
 
    private static XElement CreateEmptyBorder(XNamespace main)
        => new(main + "border",
            new XElement(main + "left"), new XElement(main + "right"),
            new XElement(main + "top"), new XElement(main + "bottom"), new XElement(main + "diagonal"));
 
    private static XElement CreateThinBorder(XNamespace main)
    {
        XElement Side(string name) => new(main + name,
            new XAttribute("style", "thin"),
            new XElement(main + "color", new XAttribute("auto", "1")));
 
        return new XElement(main + "border",
            Side("left"), Side("right"), Side("top"), Side("bottom"), new XElement(main + "diagonal"));
    }
 
    private static XElement CreateXf(XNamespace main, ExcelXfDef xf)
    {
        var element = new XElement(main + "xf",
            new XAttribute("numFmtId", xf.NumberFormatId.ToString(CultureInfo.InvariantCulture)),
            new XAttribute("fontId", xf.FontId.ToString(CultureInfo.InvariantCulture)),
            new XAttribute("fillId", xf.FillId.ToString(CultureInfo.InvariantCulture)),
            new XAttribute("borderId", xf.BorderId.ToString(CultureInfo.InvariantCulture)),
            new XAttribute("xfId", "0"));
 
        if (xf.NumberFormatId != 0)
            element.Add(new XAttribute("applyNumberFormat", "1"));
        if (xf.FontId != 0)
            element.Add(new XAttribute("applyFont", "1"));
        if (xf.FillId != 0)
            element.Add(new XAttribute("applyFill", "1"));
        if (xf.BorderId != 0)
            element.Add(new XAttribute("applyBorder", "1"));
 
        if (xf.Alignment != null || xf.WrapText)
        {
            element.Add(new XAttribute("applyAlignment", "1"));
            var alignment = new XElement(main + "alignment");
            if (xf.Alignment is { } horizontal)
                alignment.Add(new XAttribute("horizontal", horizontal.ToString().ToLowerInvariant()));
            if (xf.WrapText)
                alignment.Add(new XAttribute("wrapText", "1"));
            element.Add(alignment);
        }
 
        return element;
    }
}