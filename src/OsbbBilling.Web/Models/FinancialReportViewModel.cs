using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace OsbbBilling.Web.Models;

public class FinancialReportViewModel : ChargeFilters
{
    public IReadOnlyList<SelectListItem> Buildings { get; set; } = [];
    public IReadOnlyList<SelectListItem> Premises { get; set; } = [];
    public IReadOnlyList<SelectListItem> Services { get; set; } = [];
    public IReadOnlyList<ServiceReportRow> Rows { get; set; } = [];
    public DateTime GeneratedAtUtc { get; set; } = DateTime.UtcNow;
    public decimal TotalCharged => Rows.Sum(x => x.Charged);
    public decimal TotalSettled => Rows.Sum(x => x.Settled);
    public decimal TotalDebt => Rows.Sum(x => x.Debt);
    public string PeriodLabel => $"{FromPeriod?.ToString("MM.yyyy") ?? "початок обліку"} — {ToPeriod?.ToString("MM.yyyy") ?? "останній місяць"}";
    public string BuildingLabel => Buildings.FirstOrDefault(x => x.Value == BuildingId?.ToString())?.Text ?? "Усі будинки";
    public string PremiseLabel => Premises.FirstOrDefault(x => x.Value == PremiseId?.ToString())?.Text ?? "Усі приміщення";
    public string ServiceLabel => Services.FirstOrDefault(x => x.Value == ServiceId?.ToString())?.Text ?? "Усі послуги";
    [BindNever]
    public string PaymentStatusLabel { get; set; } = "Усі стани оплати";
}

public class ServiceReportRow
{
    public int ServiceId { get; init; }
    public string ServiceName { get; init; } = "";
    public string Unit { get; init; } = "";
    public int ChargeCount { get; init; }
    public int AccountCount { get; init; }
    public decimal Quantity { get; init; }
    public decimal Charged { get; init; }
    public decimal Settled { get; init; }
    public decimal Debt => Charged - Settled;
}
