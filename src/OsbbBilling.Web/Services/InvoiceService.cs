using Microsoft.EntityFrameworkCore;
using OsbbBilling.Web.Data;
using OsbbBilling.Web.Models;

namespace OsbbBilling.Web.Services;

public class InvoiceService(OsbbDbContext database, AccountBalanceService balances)
{
    public async Task<InvoiceViewModel?> GetAsync(int accountId, DateOnly period, CancellationToken cancellationToken)
    {
        var account = await balances.FindAsync(accountId, cancellationToken);
        if (account is null) return null;
        var lines = await SqlReadRetry.ExecuteAsync(() => database.Charges.AsNoTracking()
            .Where(x => x.AccountId == accountId && x.Period == period).OrderBy(x => x.ChargeId)
            .Select(x => new InvoiceLine
            {
                ServiceName = x.PremiseService.Service.Name, Unit = x.PremiseService.Service.Unit,
                Quantity = x.Quantity, UnitPrice = x.UnitPrice, Amount = x.Amount,
                PaidAmount = x.PaymentAllocations.Sum(a => (decimal?)a.Amount) ?? 0,
                DebtAmount = x.Amount - (x.PaymentAllocations.Sum(a => (decimal?)a.Amount) ?? 0)
            }).ToListAsync(cancellationToken), cancellationToken);
        return new InvoiceViewModel { Account = account, Period = period, GeneratedAtUtc = DateTime.UtcNow, Lines = lines };
    }
}
