using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OsbbBilling.Web.Data;
using OsbbBilling.Web.Models.Entities;
using OsbbBilling.Web.Security;
using OsbbBilling.Web.Services;

namespace OsbbBilling.Web.Controllers;

[Authorize(Roles = Roles.Accountant + "," + Roles.Chairperson + "," + Roles.Owner)]
public class InvoicesController(OsbbDbContext database, InvoiceService invoices, InvoicePdfService pdf) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Details([FromRoute] int id, DateOnly? period, CancellationToken cancellationToken)
    {
        if (await FindAccountAsync(id, cancellationToken) is null) return NotFound();
        if (!ModelState.IsValid || period.HasValue && period.Value.Day != 1) return BadRequest("Оберіть перше число місяця.");
        period ??= await database.Charges.Where(x => x.AccountId == id).OrderByDescending(x => x.Period)
            .Select(x => (DateOnly?)x.Period).FirstOrDefaultAsync(cancellationToken);
        var today = DateTime.Today;
        period ??= new DateOnly(today.Year, today.Month, 1);
        var invoice = await invoices.GetAsync(id, period.Value, cancellationToken);
        return invoice is null ? NotFound() : View(invoice);
    }

    [HttpGet]
    public async Task<IActionResult> Pdf([FromRoute] int id, DateOnly? period, CancellationToken cancellationToken)
    {
        if (await FindAccountAsync(id, cancellationToken) is null) return NotFound();
        if (!ModelState.IsValid || !period.HasValue || period.Value.Day != 1) return BadRequest("Оберіть перше число місяця.");
        var invoice = await invoices.GetAsync(id, period.Value, cancellationToken);
        if (invoice is null || invoice.Lines.Count == 0) return NotFound();
        return File(pdf.Generate(invoice), "application/pdf", $"invoice-{id}-{period.Value:yyyy-MM}.pdf");
    }

    private Task<Account?> FindAccountAsync(int id, CancellationToken cancellationToken)
    {
        var query = database.Accounts.AsNoTracking().Where(x => x.AccountId == id);
        if (User.IsInRole(Roles.Owner))
        {
            if (!int.TryParse(User.FindFirstValue("OwnerId"), out var ownerId)) return Task.FromResult<Account?>(null);
            query = query.Where(x => x.OwnerId == ownerId);
        }
        return SqlReadRetry.ExecuteAsync(() => query.SingleOrDefaultAsync(cancellationToken), cancellationToken);
    }
}
