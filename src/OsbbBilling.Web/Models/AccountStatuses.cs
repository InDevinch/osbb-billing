using OsbbBilling.Web.Models.Entities;

namespace OsbbBilling.Web.Models;

public static class AccountStatuses
{
    public const string Planned = "Planned";
    public const string Closed = "Closed";
    public const string Active = "Active";

    public static string Code(Account account)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        if (account.ValidFrom > today) return Planned;
        if (account.ValidTo.HasValue && account.ValidTo <= today) return Closed;
        return Active;
    }
}
