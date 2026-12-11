using System.Globalization;
using System.Xml.Linq;
 
namespace Transitio.Office;
 
// word/numbering.xml. CT_Numbering requires every abstractNum BEFORE every num. There are two
// abstract definitions (0 = bullets, 1 = decimal numbers), and one w:num per list in the document
// pointing at the right one - numbered lists also carry a startOverride so each restarts at 1.
internal static class WordNumberingXmlFactory
{
    private const int LevelCount = 9;
    private const int IndentPerLevelTwips = 720;
    private const int HangingTwips = 360;
 
    private const int BulletAbstractNumId = 0;
    private const int NumberedAbstractNumId = 1;
 
    internal static XDocument Create(IReadOnlyList<WordListMembership> lists)
    {
        var w = WordXmlNamespaces.W;
 
        var numbering = new XElement(w + "numbering",
            new XAttribute(XNamespace.Xmlns + "w", w.NamespaceName),
            CreateAbstractNum(w, BulletAbstractNumId, WordListKind.Bulleted),
            CreateAbstractNum(w, NumberedAbstractNumId, WordListKind.Numbered));
 
        foreach (var list in lists)
        {
            var num = new XElement(w + "num",
                new XAttribute(w + "numId", list.ListId.ToString(CultureInfo.InvariantCulture)),
                new XElement(w + "abstractNumId",
                    new XAttribute(w + "val", (list.Kind == WordListKind.Bulleted ? BulletAbstractNumId : NumberedAbstractNumId).ToString(CultureInfo.InvariantCulture))));
 
            if (list.Kind == WordListKind.Numbered)
            {
                num.Add(new XElement(w + "lvlOverride",
                    new XAttribute(w + "ilvl", "0"),
                    new XElement(w + "startOverride", new XAttribute(w + "val", "1"))));
            }
 
            numbering.Add(num);
        }
 
        return new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), numbering);
    }
 
    private static XElement CreateAbstractNum(XNamespace w, int abstractNumId, WordListKind kind)
    {
        var abstractNum = new XElement(w + "abstractNum",
            new XAttribute(w + "abstractNumId", abstractNumId.ToString(CultureInfo.InvariantCulture)),
            new XElement(w + "multiLevelType", new XAttribute(w + "val", "hybridMultilevel")));
 
        for (var level = 0; level < LevelCount; level++)
            abstractNum.Add(CreateLevel(w, level, kind));
 
        return abstractNum;
    }
 
    // CT_Lvl children, in schema order: start, numFmt, lvlText, lvlJc, pPr.
    private static XElement CreateLevel(XNamespace w, int level, WordListKind kind)
    {
        var numberFormat = kind == WordListKind.Bulleted
            ? "bullet"
            : (level % 3) switch { 0 => "decimal", 1 => "lowerLetter", _ => "lowerRoman" };
 
        var text = kind == WordListKind.Bulleted
            ? "•"
            : $"%{(level + 1).ToString(CultureInfo.InvariantCulture)}.";
 
        return new XElement(w + "lvl",
            new XAttribute(w + "ilvl", level.ToString(CultureInfo.InvariantCulture)),
            new XElement(w + "start", new XAttribute(w + "val", "1")),
            new XElement(w + "numFmt", new XAttribute(w + "val", numberFormat)),
            new XElement(w + "lvlText", new XAttribute(w + "val", text)),
            new XElement(w + "lvlJc", new XAttribute(w + "val", "left")),
            new XElement(w + "pPr",
                new XElement(w + "ind",
                    new XAttribute(w + "left", ((level + 1) * IndentPerLevelTwips).ToString(CultureInfo.InvariantCulture)),
                    new XAttribute(w + "hanging", HangingTwips.ToString(CultureInfo.InvariantCulture)))));
    }
}