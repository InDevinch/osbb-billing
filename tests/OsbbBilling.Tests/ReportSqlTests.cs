using System.Net;
using System.Text;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OsbbBilling.Web.Models;
using OsbbBilling.Web.Services;
using static OsbbBilling.Tests.TestForms;

namespace OsbbBilling.Tests;

[Trait("Category", "Integration")]
[Trait("Database", "SqlWrite")]
[Collection("SQL Server")]
public class ReportSqlTests : SqlDatabaseTestBase
{
    [SqlServerWriteFact]
    public async Task ReportUsesRecordedAmountsAndCombinesPeriodPremiseServiceAndPaymentState()
    {
        using var scope = Scope();
        var reports = scope.ServiceProvider.GetRequiredService<FinancialReportService>();
        var all = await reports.GetRowsAsync(new ChargeFilters(), default);
        Assert.Equal(4, all.Count);
        Assert.Equal(16, all.Sum(x => x.ChargeCount));
        Assert.Equal(3281.25m, all.Sum(x => x.Charged));
        Assert.Equal(1826.25m, all.Sum(x => x.Settled));
        Assert.Equal(1455m, all.Sum(x => x.Debt));
        var november = await reports.GetRowsAsync(new ChargeFilters
        {
            FromPeriod = new DateOnly(2026, 11, 1), ToPeriod = new DateOnly(2026, 11, 1)
        }, default);
        Assert.Equal(1731.25m, november.Sum(x => x.Charged));
        Assert.Equal(756.25m, november.Sum(x => x.Settled));
        Assert.Equal(975m, november.Sum(x => x.Debt));
        var filters = new ChargeFilters { FromPeriod = new DateOnly(2026, 11, 1), ToPeriod = new DateOnly(2026, 11, 1),
            BuildingId = 1, PremiseId = 2, ServiceId = 1, PaymentStatus = "Unpaid" };
        var row = Assert.Single(await reports.GetRowsAsync(filters, default));
        Assert.Equal(595m, row.Charged);
        Assert.Equal(0m, row.Settled);
        Assert.Equal(1, row.AccountCount);
        var statusCount = 0;
        foreach (var status in new[] { "Paid", "Partial", "Unpaid" })
        {
            var rows = await reports.GetRowsAsync(new ChargeFilters { PaymentStatus = status }, default);
            statusCount += rows.Sum(x => x.ChargeCount);
            Assert.All(rows, x => Assert.True(status == "Paid" ? x.Debt == 0 : x.Debt > 0));
        }
        Assert.Equal(16, statusCount);
        using var client = Client();
        await LoginAsync(client, "chair", "OsbbDemo2026!");
        const string query = "?fromPeriod=2026-11-01&toPeriod=2026-11-01&buildingId=1&premiseId=2&serviceId=1&paymentStatus=Unpaid";
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/Reports" + query));
        Assert.Contains("595.00", html.Replace(',', '.'));
        Assert.Contains("/Reports/Pdf?", html);
        Assert.Contains("paymentStatus=Unpaid", html);
        var csv = await client.GetStringAsync("/Reports/Csv" + query);
        Assert.Equal(2, csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.Contains("\"595,00\"", csv);
        using var excel = new MemoryStream(await client.GetByteArrayAsync("/Reports/Excel" + query));
        using var workbook = new XLWorkbook(excel);
        Assert.Equal(595, workbook.Worksheet(1).Cell(9, 6).GetDouble());
        Assert.Equal(0, workbook.Worksheet(1).Cell(9, 7).GetDouble());
        var pdf = await client.GetAsync("/Reports/Pdf" + query);
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString((await pdf.Content.ReadAsByteArrayAsync())[..8]));
        var directory = Environment.GetEnvironmentVariable("OSBB_PDF_QA_DIRECTORY");
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
            await File.WriteAllBytesAsync(Path.Combine(directory, "report-demo.pdf"), await pdf.Content.ReadAsByteArrayAsync());
            await File.WriteAllBytesAsync(Path.Combine(directory, "report-demo.xlsx"), excel.ToArray());
        }
        await AssertFinancialHistoryAsync();
    }

    [SqlServerWriteFact]
    public async Task PeriodDebtUsesSelectedChargeMonthsAndIncludesPaymentsRegisteredLater()
    {
        using var scope = Scope();
        var query = scope.ServiceProvider.GetRequiredService<ChargeQueryService>();
        var filters = new ChargeFilters { FromPeriod = new DateOnly(2026, 11, 1), ToPeriod = new DateOnly(2026, 11, 1) };
        Assert.Equal(975m, (await query.Debtors(filters).SingleAsync()).DebtAmount);
        await ExecuteAsync("EXEC dbo.usp_RegisterPayment 2,'20261215',500.25,N'REPORT-LATE-PAYMENT',1");
        Assert.Equal(954.75m, (await query.Debtors(filters).SingleAsync()).DebtAmount);
        using var client = Client();
        await LoginAsync(client, "chair", "OsbbDemo2026!");
        const string months = "?fromPeriod=2026-11-01&toPeriod=2026-11-01";
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/Overview/Debtors" + months));
        Assert.Contains("954.75", html.Replace(',', '.'));
        Assert.DoesNotContain("OSBB-0001", html);
        Assert.Contains("fromPeriod=2026-11-01", html);
        var csv = await client.GetStringAsync("/Overview/ExportDebtors" + months);
        Assert.Contains("\"954,75\"", csv);
        Assert.DoesNotContain("OSBB-0001", csv);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/Overview/ExportDebtors?fromPeriod=2026-12-01&toPeriod=2026-11-01")).StatusCode);
    }
}
