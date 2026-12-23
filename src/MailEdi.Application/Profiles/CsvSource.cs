namespace MailEdi.Application.Profiles;

/// <summary>
/// Order lines, and optionally fields, from a CSV attachment. The file is chosen by its name and must carry the
/// item and quantity columns. <paramref name="Fields"/> maps a field name to a column header.
/// </summary>
public sealed record CsvSource(
    string FileNamePattern,
    char Delimiter,
    string ItemNumberColumn,
    string QuantityColumn,
    IReadOnlyDictionary<string, string> Fields);
