namespace OsbbBilling.Web.Configuration;

public class ReferenceDataOptions
{
    public Dictionary<string, string> CalculationMethods { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> Roles { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> PaymentStatuses { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> AccountStatuses { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> PremiseKinds { get; set; } = new(StringComparer.Ordinal);

    // Коди узгоджені з алгоритмами, правами доступу та SQL. У JSON змінюються лише підписи.
    public bool HasValidLabels() =>
        HasLabels(CalculationMethods, ["Area", "Residents", "Meter", "Fixed"])
        && HasLabels(Roles, ["Accountant", "Chairperson", "Owner"])
        && HasLabels(PaymentStatuses, ["Unpaid", "Partial", "Paid"])
        && HasLabels(AccountStatuses, ["Planned", "Closed", "Active"])
        && HasLabels(PremiseKinds, ["Apartment", "Nonres"]);

    private static bool HasLabels(Dictionary<string, string> labels, string[] codes) =>
        labels.Count == codes.Length && codes.All(code => labels.TryGetValue(code, out var label)
            && !string.IsNullOrWhiteSpace(label) && label.Length <= 80);
}
