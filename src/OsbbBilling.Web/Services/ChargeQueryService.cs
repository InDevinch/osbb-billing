using Microsoft.EntityFrameworkCore;
using OsbbBilling.Web.Data;
using OsbbBilling.Web.Models;
using OsbbBilling.Web.Models.Entities;

namespace OsbbBilling.Web.Services;

public class ChargeQueryService(OsbbDbContext database)
{
    public IQueryable<Charge> Query(ChargeFilters filters)
    {
        var query = database.Charges.AsNoTracking();
        if (filters.FromPeriod.HasValue) query = query.Where(x => x.Period >= filters.FromPeriod);
        if (filters.ToPeriod.HasValue) query = query.Where(x => x.Period <= filters.ToPeriod);
        if (filters.BuildingId.HasValue) query = query.Where(x => x.Account.Premise.BuildingId == filters.BuildingId);
        if (filters.PremiseId.HasValue) query = query.Where(x => x.Account.PremiseId == filters.PremiseId);
        if (filters.ServiceId.HasValue) query = query.Where(x => x.PremiseService.ServiceId == filters.ServiceId);
        // Стан визначається за сумою погашення саме цього нарахування.
        return filters.PaymentStatus switch
        {
            PaymentStatuses.Unpaid => query.Where(x => x.Amount > 0 && !x.PaymentAllocations.Any()),
            PaymentStatuses.Partial => query.Where(x => x.PaymentAllocations.Any()
                && (x.PaymentAllocations.Sum(a => (decimal?)a.Amount) ?? 0) < x.Amount),
            PaymentStatuses.Paid => query.Where(x => (x.PaymentAllocations.Sum(a => (decimal?)a.Amount) ?? 0) >= x.Amount),
            _ => query
        };
    }

    public IQueryable<AccountBalanceViewModel> Debtors(ChargeFilters filters) => Query(filters)
        .GroupBy(x => new
        {
            x.AccountId, x.Account.AccountNumber, x.Account.Owner.FullName,
            x.Account.Premise.BuildingId, x.Account.Premise.Building.Address, x.Account.Premise.Number
        })
        .Select(group => new AccountBalanceViewModel
        {
            AccountId = group.Key.AccountId, AccountNumber = group.Key.AccountNumber,
            OwnerName = group.Key.FullName, BuildingId = group.Key.BuildingId,
            Address = group.Key.Address, PremiseNumber = group.Key.Number,
            TotalCharged = group.Sum(x => x.Amount),
            TotalPaid = group.Sum(x => x.PaymentAllocations.Sum(a => (decimal?)a.Amount) ?? 0),
            DebtAmount = group.Sum(x => x.Amount) - group.Sum(x => x.PaymentAllocations.Sum(a => (decimal?)a.Amount) ?? 0)
        }).Where(x => x.DebtAmount > 0);
}
