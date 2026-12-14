using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using OsbbBilling.Web.Data;
using OsbbBilling.Web.Models;

namespace OsbbBilling.Web.Services;

public class FinancialReportService(OsbbDbContext database, ChargeQueryService charges, ReferenceDataService referenceData)
{
    public async Task LoadOptionsAsync(FinancialReportViewModel model, CancellationToken cancellationToken)
    {
        model.PaymentStatusLabel = string.IsNullOrEmpty(model.PaymentStatus)
            ? "Усі стани оплати" : referenceData.PaymentStatus(model.PaymentStatus);
        model.Buildings = await database.Buildings.AsNoTracking().OrderBy(x => x.Address)
            .Select(x => new SelectListItem(x.Address, x.BuildingId.ToString())).ToListAsync(cancellationToken);
        model.Premises = await database.Premises.AsNoTracking().OrderBy(x => x.Building.Address).ThenBy(x => x.Number)
            .Select(x => new SelectListItem(x.Building.Address + " · " + x.Number, x.PremiseId.ToString())).ToListAsync(cancellationToken);
        model.Services = await database.Services.AsNoTracking().OrderBy(x => x.Name)
            .Select(x => new SelectListItem(x.Name, x.ServiceId.ToString())).ToListAsync(cancellationToken);
    }

    public Task<List<ServiceReportRow>> GetRowsAsync(ChargeFilters filters, CancellationToken cancellationToken) =>
        SqlReadRetry.ExecuteAsync(() => charges.Query(filters)
            .GroupBy(x => new { x.PremiseService.ServiceId, x.PremiseService.Service.Name, x.PremiseService.Service.Unit })
            .Select(group => new ServiceReportRow
            {
                ServiceId = group.Key.ServiceId, ServiceName = group.Key.Name, Unit = group.Key.Unit,
                ChargeCount = group.Count(), AccountCount = group.Select(x => x.AccountId).Distinct().Count(),
                Quantity = group.Sum(x => x.Quantity), Charged = group.Sum(x => x.Amount),
                Settled = group.Sum(x => x.PaymentAllocations.Sum(a => (decimal?)a.Amount) ?? 0)
            }).OrderBy(x => x.ServiceName).ThenBy(x => x.ServiceId).ToListAsync(cancellationToken), cancellationToken);
}
