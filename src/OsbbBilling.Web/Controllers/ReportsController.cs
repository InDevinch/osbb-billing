using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OsbbBilling.Web.Models;
using OsbbBilling.Web.Security;
using OsbbBilling.Web.Services;

namespace OsbbBilling.Web.Controllers;

[Authorize(Roles = Roles.Accountant + "," + Roles.Chairperson)]
public class ReportsController(FinancialReportService reports, ReportExportService export) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(FinancialReportViewModel model, CancellationToken cancellationToken)
    {
        await LoadAsync(model, cancellationToken);
        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> Pdf(FinancialReportViewModel model, CancellationToken cancellationToken)
    {
        await LoadAsync(model, cancellationToken);
        if (!ModelState.IsValid) return BadRequest("Некоректні фільтри звіту.");
        return File(export.Pdf(model), "application/pdf", "osbb-report.pdf");
    }

    [HttpGet]
    public async Task<IActionResult> Csv(FinancialReportViewModel model, CancellationToken cancellationToken)
    {
        await LoadAsync(model, cancellationToken);
        if (!ModelState.IsValid) return BadRequest("Некоректні фільтри звіту.");
        return File(CsvExportService.Report(model.Rows), "text/csv; charset=utf-8", "osbb-report.csv");
    }

    [HttpGet]
    public async Task<IActionResult> Excel(FinancialReportViewModel model, CancellationToken cancellationToken)
    {
        await LoadAsync(model, cancellationToken);
        if (!ModelState.IsValid) return BadRequest("Некоректні фільтри звіту.");
        return File(export.Excel(model), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "osbb-report.xlsx");
    }

    private async Task LoadAsync(FinancialReportViewModel model, CancellationToken cancellationToken)
    {
        await reports.LoadOptionsAsync(model, cancellationToken);
        if (model.BuildingId.HasValue && !model.Buildings.Any(x => x.Value == model.BuildingId.ToString()))
            ModelState.AddModelError(nameof(model.BuildingId), "Оберіть будинок зі списку.");
        if (model.PremiseId.HasValue && !model.Premises.Any(x => x.Value == model.PremiseId.ToString()))
            ModelState.AddModelError(nameof(model.PremiseId), "Оберіть приміщення зі списку.");
        if (model.ServiceId.HasValue && !model.Services.Any(x => x.Value == model.ServiceId.ToString()))
            ModelState.AddModelError(nameof(model.ServiceId), "Оберіть послугу зі списку.");
        model.GeneratedAtUtc = DateTime.UtcNow;
        model.Rows = ModelState.IsValid ? await reports.GetRowsAsync(model, cancellationToken) : [];
    }
}
