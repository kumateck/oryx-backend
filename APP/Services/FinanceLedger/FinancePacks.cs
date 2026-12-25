using System.Text.Json;
using System.Text.Json.Serialization;
using DOMAIN.Entities.FinanceLedger;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>
/// The setup packs, read once from the data files in Packs. A released file never changes: a correction is a new file
/// with the next version, and companies are offered what it adds.
/// </summary>
public static class FinancePacks
{
    public static readonly Error Unknown = Error.Validation("FinanceLedger.Pack", "Choose a setup pack from the list.");
    public static readonly IReadOnlyList<FinancePackDto> All = Read();
    public static readonly IReadOnlyList<FinancePackDto> LatestOfEach =
        All.GroupBy(pack => pack.Key).Select(versions => versions.MaxBy(pack => pack.Version)).OrderBy(pack => pack.Kind).ThenBy(pack => pack.Name).ToList();

    public static FinancePackDto Latest(string key) => LatestOfEach.FirstOrDefault(pack => pack.Key == key);

    public static FinancePackDto Find(string key, int? version) => All.FirstOrDefault(pack => pack.Key == key && pack.Version == version);

    public static void Record(FinanceCompany company, FinancePackDto pack)
    {
        if (pack.Kind == FinancePackKind.Country) (company.CountryPack, company.CountryPackVersion) = (pack.Key, pack.Version);
        else (company.IndustryPack, company.IndustryPackVersion) = (pack.Key, pack.Version);
    }

    public static FinanceAccount Account(Guid companyId, FinancePackAccountDto item, Guid actor) => new()
    {
        Id = Guid.NewGuid(), CompanyId = companyId, Number = item.Number, Name = item.Name, Type = item.Type, Role = item.Role, Group = item.Group,
        Control = FinanceMatching.Holds(item.Role) ? item.Role : null, Stock = FinanceStockCosting.Holds(item.Role) ? item.Role : null,
        Register = FinanceExpensePosting.Holds(item.Role) ? item.Role : null, Internal = FinanceGroupAccess.Holds(item.Role) ? item.Role : null, Funding = FinanceFundingLedger.Holds(item.Role) ? item.Role : null,
        CreatedAt = DateTime.UtcNow, CreatedById = actor,
    };

    /// <summary>Data files name every choice in words and may not hold a field ORYX does not know.</summary>
    internal static JsonSerializerOptions FileOptions => new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(null, allowIntegerValues: false) }, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    private static List<FinancePackDto> Read()
    {
        var options = FileOptions;
        var assembly = typeof(FinancePacks).Assembly;
        return assembly.GetManifestResourceNames().Where(name => name.StartsWith("FinancePacks/")).Order().Select(name =>
        {
            using var file = assembly.GetManifestResourceStream(name)!;
            return JsonSerializer.Deserialize<FinancePackDto>(file, options);
        }).ToList();
    }
}
