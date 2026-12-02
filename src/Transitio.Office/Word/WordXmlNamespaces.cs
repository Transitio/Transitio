using System.Xml.Linq;
 
namespace Transitio.Office;
 
internal static class WordXmlNamespaces
{
    internal static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    internal static readonly XNamespace ContentTypes = "http://schemas.openxmlformats.org/package/2006/content-types";
    internal static readonly XNamespace PackageRelationships = "http://schemas.openxmlformats.org/package/2006/relationships";
    internal static readonly XNamespace CorePropertiesCp = "http://schemas.openxmlformats.org/package/2006/metadata/core-properties";
    internal static readonly XNamespace DublinCoreDc = "http://purl.org/dc/elements/1.1/";
    internal static readonly XNamespace DublinCoreTerms = "http://purl.org/dc/terms/";
    internal static readonly XNamespace XsiInstance = "http://www.w3.org/2001/XMLSchema-instance";
    internal static readonly XNamespace ExtendedProperties = "http://schemas.openxmlformats.org/officeDocument/2006/extended-properties";
 
    // DrawingML namespaces needed for inline images.
    internal static readonly XNamespace Wp = "http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing";
    internal static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    internal static readonly XNamespace Pic = "http://schemas.openxmlformats.org/drawingml/2006/picture";
    internal static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
}