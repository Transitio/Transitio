namespace Transitio.Office;
 
// Marker for the block-level elements WordDocumentBuilder accumulates before Build() turns
// them into document.xml - keeps the public builder API decoupled from XML generation.
internal interface IWordBlock
{
}