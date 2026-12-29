namespace Transitio.Mapper;
 
/// <summary>What the projection builder needs to know about a mapping that the <see cref="TypeMap"/> does not record.</summary>
internal interface IProjectableMapping
{
    /// <summary><c>true</c> when <c>Using(...)</c> replaced the member-by-member mapping with a delegate.</summary>
    bool UsesCustomFunction { get; }
}