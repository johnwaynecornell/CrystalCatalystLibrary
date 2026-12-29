namespace CrystalSkia.net;

/// <summary>Consumer-owned UTF-8 representation and explicit ordered read/offer policy.
/// No registration or mutable global state is required.</summary>
public sealed class CrystalClipboardTextFormat
{
    public string Name { get; }
    public IReadOnlyList<string> ReadFallbacks { get; }
    public IReadOnlyList<string> OfferAliases { get; }

    public CrystalClipboardTextFormat(string name, IEnumerable<string>? readFallbacks = null,
        IEnumerable<string>? offerAliases = null)
    {
        ValidateName(name);
        Name = name;
        ReadFallbacks = Copy(readFallbacks);
        OfferAliases = Copy(offerAliases);
    }

    private static IReadOnlyList<string> Copy(IEnumerable<string>? values)
    {
        var result = values?.Distinct(StringComparer.Ordinal).ToArray() ?? [];
        foreach (var name in result) ValidateName(name);
        return Array.AsReadOnly(result);
    }

    // Portable subset of MIME tokens; case-sensitive on Linux, canonical lowercase
    // avoids Windows registered-format case folding. Leave room for native framing.
    internal static bool IsPortableName(string? name) =>
        name is { Length: > 2 and <= 200 } && name.Count(c => c == '/') == 1 &&
        name[0] != '/' && name[^1] != '/' &&
        name.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '/' or '!' or '#' or '$' or '&' or '^' or '_' or '.' or '+' or '-');

    internal static void ValidateName(string name)
    {
        if (!IsPortableName(name))
            throw new ArgumentException("Use a lowercase MIME type/subtype (up to 200 ASCII characters).", nameof(name));
    }
}
