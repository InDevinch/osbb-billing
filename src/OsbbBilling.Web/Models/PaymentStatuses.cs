namespace OsbbBilling.Web.Models;

public static class PaymentStatuses
{
    public const string Unpaid = "Unpaid";
    public const string Partial = "Partial";
    public const string Paid = "Paid";

    public static bool IsValid(string? code) => string.IsNullOrEmpty(code)
        || code is Unpaid or Partial or Paid;
}
