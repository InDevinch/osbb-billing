using System.Net;
using System.Text;
using ClosedXML.Excel;
using OsbbBilling.Web.Models;
using OsbbBilling.Web.Services;
using static OsbbBilling.Tests.TestForms;

namespace OsbbBilling.Tests;

public class ReportTests
{
    [Theory]
    [InlineData("accountant")]
    [InlineData("chair")]
    public async Task StaffCanReadAndExportAnEmptyReport(string login)
    {
        await using var factory = new AuthWebApplicationFactory();
        using var client = factory.CreateSeededClient();
        await LoginAsync(client, login);
        foreach (var path in new[] { "/Reports", "/Reports/Pdf", "/Reports/Csv", "/Reports/Excel" })
        {
            using var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(response.Headers.CacheControl!.NoStore);
        }
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/Reports"));
        Assert.Contains("Нарахувань за обраними умовами не знайдено", html);
        Assert.Contains("/Reports/Excel", html);
    }

    [Theory]
    [InlineData("owner1")]
    [InlineData("owner2")]
    public async Task ReportsAndAllExportsRejectAnonymousAndOwnerAccess(string login)
    {
        await using var factory = new AuthWebApplicationFactory();
        using var client = factory.CreateSeededClient();
        foreach (var path in new[] { "/Reports", "/Reports/Pdf", "/Reports/Csv", "/Reports/Excel" })
            Assert.Contains("/Account/Login", (await client.GetAsync(path)).Headers.Location!.ToString());
        await LoginAsync(client, login);
        foreach (var path in new[] { "/Reports?ownerId=1", "/Reports/Pdf?buildingId=1", "/Reports/Csv", "/Reports/Excel" })
            Assert.Contains("AccessDenied", (await client.GetAsync(path)).Headers.Location!.ToString());
    }

    [Theory]
    [InlineData("fromPeriod=wrong")]
    [InlineData("fromPeriod=2026-11-02")]
    [InlineData("fromPeriod=2026-12-01&toPeriod=2026-11-01")]
    [InlineData("serviceId=999")]
    [InlineData("premiseId=bad")]
    [InlineData("buildingId=999")]
    [InlineData("paymentStatus=unknown")]
    public async Task InvalidReportFiltersNeverExportUnfilteredData(string query)
    {
        await using var factory = new AuthWebApplicationFactory();
        using var client = factory.CreateSeededClient();
        await LoginAsync(client, "chair");
        var html = await client.GetStringAsync("/Reports?" + query);
        Assert.Contains("field-validation-error", html);
        Assert.DoesNotContain("/Reports/Pdf", html);
        foreach (var action in new[] { "Pdf", "Csv", "Excel" })
            Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/Reports/{action}?{query}")).StatusCode);
    }

    [Fact]
    public void ExportsPreserveUkrainianTextTotalsAndLargeAmountsWithoutFormulas()
    {
        var report = new FinancialReportViewModel
        {
            FromPeriod = new DateOnly(2026, 11, 1), ToPeriod = new DateOnly(2026, 11, 1),
            Rows = [new ServiceReportRow { ServiceName = "=1+1", Unit = "м²", Quantity = 52.5m,
                AccountCount = 1, ChargeCount = 1, Charged = 446.25m, Settled = 100.10m },
                new ServiceReportRow { ServiceName = "Велика сума", Unit = "місяць", Charged = 99999999999999999.99m }]
        };
        var csv = Encoding.UTF8.GetString(CsvExportService.Report(report.Rows));
        Assert.Contains("\"'=1+1\"", csv);
        Assert.Contains("\"346,15\"", csv);
        using var stream = new MemoryStream(new ReportExportService().Excel(report));
        using var workbook = new XLWorkbook(stream);
        var sheet = workbook.Worksheet(1);
        Assert.Equal("=1+1", sheet.Cell(9, 1).GetString());
        Assert.False(sheet.Cell(9, 1).HasFormula);
        Assert.Equal(446.25, sheet.Cell(9, 6).GetDouble(), 2);
        Assert.Equal("99999999999999999,99", sheet.Cell(10, 6).GetString());
        Assert.Equal("0.00", sheet.Cell(9, 6).Style.NumberFormat.Format);
        Assert.Contains("11.2026", sheet.Cell(2, 1).GetString());
    }

    [Fact]
    public async Task LongReportCanProduceAMultipagePdf()
    {
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        var report = new FinancialReportViewModel
        {
            Rows = Enumerable.Range(1, 60).Select(i => new ServiceReportRow
            {
                ServiceId = i, ServiceName = $"Послуга {i}: утримання під’їзду, ґанку та прибудинкової території",
                Unit = "місяць", AccountCount = 300, ChargeCount = 600, Quantity = 600, Charged = 12345.67m, Settled = 2345.67m
            }).ToList()
        };
        var bytes = new ReportExportService().Pdf(report);
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(bytes[..8]));
        var directory = Environment.GetEnvironmentVariable("OSBB_PDF_QA_DIRECTORY");
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
            await File.WriteAllBytesAsync(Path.Combine(directory, "report-long.pdf"), bytes);
        }
    }
}
