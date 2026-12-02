namespace Transitio.Office;
 
internal static class ExcelSheetNameValidator
{
    private static readonly char[] ForbiddenCharacters = { ':', '\\', '/', '?', '*', '[', ']' };
 
    internal static void Validate(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Sheet name must not be null, empty, or whitespace.", nameof(name));
 
        if (name.Length > 31)
            throw new ArgumentException("Sheet name must not exceed 31 characters.", nameof(name));
 
        if (name.IndexOfAny(ForbiddenCharacters) >= 0)
            throw new ArgumentException(
                "Sheet name must not contain any of the following characters: : \\ / ? * [ ]", nameof(name));
 
        if (name.StartsWith('\'') || name.EndsWith('\''))
            throw new ArgumentException("Sheet name must not start or end with an apostrophe.", nameof(name));
    }
}