namespace CorridorSync.Application.Compliance;

public static class TariffIndex
{
    private static readonly Dictionary<string, string> Names = Load();

    private static Dictionary<string, string> Load()
    {
        // Keep existing demo codes searchable without presenting them as live classifications.
        var names = new Dictionary<string, string>
        {
            ["87089990"] = "Vehicle parts and accessories",
            ["84713000"] = "Laptop computers and notebooks",
            ["72142000"] = "Steel reinforcing bars",
            ["30049090"] = "Medicine and medicaments",
            ["22042100"] = "Bottled wine"
        };
        using var reader = new StreamReader(typeof(TariffIndex).Assembly.GetManifestResourceStream("hs.tsv")!);
        while (reader.ReadLine() is { } row)
        {
            var tab = row.IndexOf('\t');
            names.TryAdd(row[..tab], row[(tab + 1)..]);
        }
        return names;
    }

    public static bool Contains(string code) => Names.ContainsKey(code);

    public static IEnumerable<KeyValuePair<string, string>> Search(string? query)
    {
        var parts = (query ?? "").Replace(".", "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return Names.Where(entry => parts.All(term => entry.Key.StartsWith(term, StringComparison.Ordinal)
            || entry.Value.Contains(term, StringComparison.OrdinalIgnoreCase))).Take(30);
    }
}
