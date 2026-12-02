using System.Globalization;
using System.Xml.Linq;
 
namespace Transitio.Office;
 
// One xl/drawings/drawingN.xml part per sheet that has images - a one-cell anchor per image,
// referencing the image via a relationship local to this drawing part (see
// ExcelDrawingRelationshipsXmlFactory).
internal static class ExcelDrawingXmlFactory
{
    private const long EmuPerPoint = 12700;
 
    internal static XDocument Create(IReadOnlyList<ExcelImage> images)
    {
        var xdr = ExcelXmlNamespaces.SpreadsheetDrawing;
        var a = ExcelXmlNamespaces.DrawingMain;
        var r = ExcelXmlNamespaces.Relationships;
 
        var root = new XElement(xdr + "wsDr",
            new XAttribute(XNamespace.Xmlns + "xdr", xdr.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "a", a.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "r", r.NamespaceName));
 
        for (var i = 0; i < images.Count; i++)
        {
            var image = images[i];
            var id = (i + 1).ToString(CultureInfo.InvariantCulture);
            var name = $"Picture {id}";
            var cx = (long)Math.Round(image.WidthPoints * EmuPerPoint);
            var cy = (long)Math.Round(image.HeightPoints * EmuPerPoint);
 
            var anchor = new XElement(xdr + "oneCellAnchor",
                new XElement(xdr + "from",
                    new XElement(xdr + "col", image.Column - 1),
                    new XElement(xdr + "colOff", 0),
                    new XElement(xdr + "row", image.Row - 1),
                    new XElement(xdr + "rowOff", 0)),
                new XElement(xdr + "ext", new XAttribute("cx", cx), new XAttribute("cy", cy)),
                new XElement(xdr + "pic",
                    new XElement(xdr + "nvPicPr",
                        new XElement(xdr + "cNvPr", new XAttribute("id", id), new XAttribute("name", name)),
                        new XElement(xdr + "cNvPicPr")),
                    new XElement(xdr + "blipFill",
                        new XElement(a + "blip", new XAttribute(r + "embed", $"rId{id}")),
                        new XElement(a + "stretch", new XElement(a + "fillRect"))),
                    new XElement(xdr + "spPr",
                        new XElement(a + "xfrm",
                            new XElement(a + "off", new XAttribute("x", 0), new XAttribute("y", 0)),
                            new XElement(a + "ext", new XAttribute("cx", cx), new XAttribute("cy", cy))),
                        new XElement(a + "prstGeom", new XAttribute("prst", "rect"), new XElement(a + "avLst")))),
                new XElement(xdr + "clientData"));
 
            root.Add(anchor);
        }
 
        return new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), root);
    }
}