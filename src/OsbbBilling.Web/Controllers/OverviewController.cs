using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using OsbbBilling.Web.Data;
using OsbbBilling.Web.Models;
using OsbbBilling.Web.Security;
using OsbbBilling.Web.Services;

namespace OsbbBilling.Web.Controllers;

[Authorize(Roles = Roles.Accountant + "," + Roles.Chairperson)]
public class OverviewController(OsbbDbContext database, FinancialOverviewService overview,
    ChargeQueryService charges) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(int? buildingId, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid) return BadRequest("Некоректний фільтр будинку.");
        if (buildingId.HasValue && !await database.Buildings.AnyAsync(x => x.BuildingId == buildingId, cancellationToken))
            return NotFound();
        return View(await overview.GetAsync(buildingId, cancellationToken));
    }

    [HttpGet]
    public async Task<IActionResult> Debtors(int? buildingId, string? search, decimal? minimumDebt, int page = 1,
        DateOnly? fromPeriod = null, DateOnly? toPeriod = null, int? serviceId = null,
        CancellationToken cancellationToken = default)
    {
        if (buildingId.HasValue && !await database.Buildings.AnyAsync(x => x.BuildingId == buildingId, cancellationToken))
            return NotFound();
        ValidateMinimumDebt(minimumDebt);
        var filters = new ChargeFilters { BuildingId = buildingId, FromPeriod = fromPeriod, ToPeriod = toPeriod, ServiceId = serviceId };
        TryValidateModel(filters);
        if (serviceId.HasValue && !await database.Services.AnyAsync(x => x.ServiceId == serviceId, cancellationToken)) return NotFound();
        search = search?.Trim();
        var rows = ModelState.IsValid ? await DebtorsAsync(filters, search, minimumDebt, cancellationToken) : [];
        var totalPages = Math.Max(1, (int)Math.Ceiling(rows.Count / 20.0));
        page = Math.Clamp(page, 1, totalPages);
        return View(new DebtorListViewModel
        {
            Debtors = rows.Skip((page - 1) * 20).Take(20).ToList(),
            Buildings = await database.Buildings.AsNoTracking().OrderBy(x => x.Address)
                .Select(x => new SelectListItem(x.Address, x.BuildingId.ToString())).ToListAsync(cancellationToken),
            BuildingId = buildingId, Search = search, MinimumDebt = minimumDebt,
            FromPeriod = fromPeriod, ToPeriod = toPeriod, ServiceId = serviceId,
            Services = await database.Services.AsNoTracking().OrderBy(x => x.Name)
                .Select(x => new SelectListItem(x.Name, x.ServiceId.ToString())).ToListAsync(cancellationToken),
            Page = page, TotalPages = totalPages, TotalCount = rows.Count, TotalDebt = rows.Sum(x => x.DebtAmount)
        });
    }

    [HttpGet]
    public async Task<IActionResult> ExportDebtors(int? buildingId, string? search, decimal? minimumDebt,
        CancellationToken cancellationToken, DateOnly? fromPeriod = null, DateOnly? toPeriod = null, int? serviceId = null)
    {
        ValidateMinimumDebt(minimumDebt);
        var filters = new ChargeFilters { BuildingId = buildingId, FromPeriod = fromPeriod, ToPeriod = toPeriod, ServiceId = serviceId };
        TryValidateModel(filters);
        if (!ModelState.IsValid) return BadRequest("Некоректні фільтри експорту.");
        if (buildingId.HasValue && !await database.Buildings.AnyAsync(x => x.BuildingId == buildingId, cancellationToken))
            return NotFound();
        if (serviceId.HasValue && !await database.Services.AnyAsync(x => x.ServiceId == serviceId, cancellationToken)) return NotFound();
        var rows = await DebtorsAsync(filters, search?.Trim(), minimumDebt, cancellationToken);
        return File(CsvExportService.Debtors(rows), "text/csv; charset=utf-8", "debtors.csv");
    }

    private Task<List<AccountBalanceViewModel>> DebtorsAsync(ChargeFilters filters, string? search,
        decimal? minimumDebt, CancellationToken cancellationToken)
    {
        var query = charges.Debtors(filters);
        if (minimumDebt.HasValue) query = query.Where(x => x.DebtAmount >= minimumDebt);
        if (!string.IsNullOrEmpty(search))
            query = query.Where(x => x.AccountNumber.Contains(search) || x.OwnerName.Contains(search)
                || x.Address.Contains(search) || x.PremiseNumber.Contains(search));
        return SqlReadRetry.ExecuteAsync(() => query.OrderByDescending(x => x.DebtAmount)
            .ThenBy(x => x.AccountNumber).ThenBy(x => x.AccountId).ToListAsync(cancellationToken), cancellationToken);
    }

    private void ValidateMinimumDebt(decimal? minimumDebt)
    {
        if (minimumDebt.HasValue && (minimumDebt < 0 || minimumDebt > 99999999999999999.99m
            || minimumDebt != decimal.Round(minimumDebt.Value, 2)))
            ModelState.AddModelError(nameof(DebtorListViewModel.MinimumDebt), "Вкажіть невід’ємну суму до 99 999 999 999 999 999,99 грн, не більше двох знаків після коми.");
    }
}
