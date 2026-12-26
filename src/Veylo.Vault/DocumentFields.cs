namespace Veylo.Vault;

/// <summary>
/// The properties of Bitwarden's bank account, driver's licence and passport items, in the order the official clients
/// declare them. Every value is encrypted on the wire; dates are free text. Properties a newer server adds are not
/// listed here and pass through edits and moves untouched. The app words the labels.
/// </summary>
public sealed record DocumentField(
    /// <summary>The property's name in the cipher's JSON object, such as "accountNumber".</summary>
    string Key,
    /// <summary>Masked until revealed.</summary>
    bool Secret = false)
{
    public static IReadOnlyList<DocumentField> BankAccount { get; } =
    [
        new("bankName"), new("nameOnAccount"), new("accountType"), new("accountNumber", true), new("routingNumber"),
        new("branchNumber"), new("pin", true), new("swiftCode"), new("iban", true), new("bankContactPhone"),
    ];

    public static IReadOnlyList<DocumentField> DriversLicense { get; } =
    [
        new("firstName"), new("middleName"), new("lastName"), new("dateOfBirth"), new("licenseNumber", true),
        new("issuingCountry"), new("issuingState"), new("issueDate"), new("issuingAuthority"), new("expirationDate"),
        new("licenseClass"),
    ];

    public static IReadOnlyList<DocumentField> Passport { get; } =
    [
        new("surname"), new("givenName"), new("dateOfBirth"), new("sex"), new("birthPlace"), new("nationality"),
        new("passportNumber", true), new("passportType"), new("issuingCountry"), new("issuingAuthority"),
        new("issueDate"), new("expirationDate"), new("nationalIdentificationNumber", true),
    ];

    public static IReadOnlyList<DocumentField> For(CipherKind kind) => kind switch
    {
        CipherKind.BankAccount => BankAccount,
        CipherKind.DriversLicense => DriversLicense,
        CipherKind.Passport => Passport,
        _ => [],
    };

    /// <summary>
    /// The line under the item's name in a list, as the official clients build it: the bank's name; the holder's name
    /// and issuing state; the holder's name and issuing country. Null when nothing is filled in.
    /// </summary>
    public static string? Subtitle(CipherKind kind, Func<string, string?> value)
    {
        static string? Join(string separator, params ReadOnlySpan<string?> parts)
        {
            var filled = new List<string>(parts.Length);
            foreach (var part in parts)
            {
                if (!string.IsNullOrEmpty(part))
                {
                    filled.Add(part);
                }
            }

            return Filled(string.Join(separator, filled));
        }

        static string? Filled(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;

        return kind switch
        {
            CipherKind.BankAccount => Filled(value("bankName")) ?? Filled(value("nameOnAccount")),
            CipherKind.DriversLicense =>
                Join(", ", Join(" ", value("firstName"), value("lastName")), value("issuingState") ?? value("issuingCountry")),
            CipherKind.Passport => Join(", ", Join(" ", value("givenName"), value("surname")), value("issuingCountry")),
            _ => null,
        };
    }
}
