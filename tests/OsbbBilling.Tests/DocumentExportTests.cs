using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using OsbbBilling.Web.Data;
using OsbbBilling.Web.Models;
using OsbbBilling.Web.Models.Entities;
using OsbbBilling.Web.Services;
using static OsbbBilling.Tests.TestForms;

namespace OsbbBilling.Tests;

public class DocumentExportTests
{
    private static async Task SeedChargesAsync(AuthWebApplicationFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<OsbbDbContext>();
        database.Services.Add(new Service { ServiceId = 1, Name = "Утримання під’їзду та ґанку", Unit = "м²", CalculationMethod = "Area" });
        database.Tariffs.Add(new Tariff { TariffId = 1, BuildingId = 1, ServiceId = 1, ValidFrom = new DateOnly(2026, 1, 1) });
        for (var id = 1; id <= 2; id++)
        {
            database.PremiseServices.Add(new PremiseService { PremiseServiceId = id, PremiseId = id, ServiceId = 1, ValidFrom = new DateOnly(2026, 1, 1) });
            database.Charges.Add(new Charge { ChargeId = id, AccountId = id, PremiseServiceId = id, TariffId = 1, Period = new DateOnly(2026, 11, 1), Quantity = 50, UnitPrice = 0, CreatedBy = 1 });
        }
        await database.SaveChangesAsync();
    }

    [Theory]
    [InlineData("owner1", 1, 2)]
    [InlineData("owner2", 2, 1)]
    public async Task OwnerCanDownloadOnlyOwnInvoiceAndCannotExportOverallData(string login, int own, int other)
    {
        await using var factory = new AuthWebApplicationFactory();
        using var client = factory.CreateSeededClient();
        await SeedChargesAsync(factory);
        await LoginAsync(client, login);
        var html = await client.GetStringAsync($"/Invoices/Details/{own}?ownerId={other}&accountId={other}");
        Assert.Contains("TEST-OWNER-" + own, html);
        Assert.DoesNotContain("TEST-OWNER-" + other, html);
        Assert.Contains($"/Invoices/Pdf/{own}?period=2026-11-01", html);
        var pdf = await client.GetAsync($"/Invoices/Pdf/{own}?period=2026-11-01&id={other}&ownerId={other}");
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
        Assert.True(pdf.Headers.CacheControl!.NoStore);
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString((await pdf.Content.ReadAsByteArrayAsync())[..8]));
        Assert.Contains($"invoice-{own}-2026-11.pdf", pdf.Content.Headers.ContentDisposition!.ToString());
        foreach (var action in new[] { "Details", "Pdf" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/Invoices/{action}/{other}?period=2026-11-01")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/Invoices/{action}/999?period=2026-11-01")).StatusCode);
        }
        foreach (var path in new[] { "/Balances/Export", "/Overview/ExportDebtors" })
        {
            var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Contains("AccessDenied", response.Headers.Location!.ToString());
        }
    }

    [Theory]
    [InlineData("accountant")]
    [InlineData("chair")]
    public async Task StaffCanReadInvoicesAndExportAllFilteredPages(string login)
    {
        await using var factory = new AuthWebApplicationFactory();
        using var client = factory.CreateSeededClient();
        await SeedChargesAsync(factory);
        using (var scope = factory.Services.CreateScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<OsbbDbContext>();
            for (var id = 100; id <= 124; id++)
            {
                var from = new DateOnly(2000, 1, 1).AddMonths(id - 100);
                database.Accounts.Add(new Account { AccountId = id, AccountNumber = "QA-EXPORT-" + id, OwnerId = 1, PremiseId = 1, ValidFrom = from, ValidTo = from.AddMonths(1) });
            }
            await database.SaveChangesAsync();
        }
        await LoginAsync(client, login);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Invoices/Pdf/2?period=2026-11-01")).StatusCode);
        var response = await client.GetAsync("/Balances/Export?search=QA-EXPORT&buildingId=1&page=2");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType!.MediaType);
        Assert.True(response.Headers.CacheControl!.NoStore);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.Equal(new byte[] { 239, 187, 191 }, bytes[..3]);
        var csv = Encoding.UTF8.GetString(bytes[3..]);
        Assert.Equal(26, csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.Contains("QA-EXPORT-100", csv);
        Assert.Contains("QA-EXPORT-124", csv);
        Assert.DoesNotContain("TEST-OWNER-2", csv);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Overview/ExportDebtors")).StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("?period=bad")]
    [InlineData("?period=2026-11-02")]
    public async Task PdfRequiresValidMonth(string query)
    {
        await using var factory = new AuthWebApplicationFactory();
        using var client = factory.CreateSeededClient();
        await SeedChargesAsync(factory);
        await LoginAsync(client, "owner1");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/Invoices/Pdf/1" + query)).StatusCode);
    }

    [Fact]
    public async Task EmptyMonthCannotProducePdfAndAnonymousCannotDownload()
    {
        await using var factory = new AuthWebApplicationFactory();
        using var client = factory.CreateSeededClient();
        foreach (var path in new[] { "/Invoices/Pdf/1?period=2026-11-01", "/Balances/Export", "/Overview/ExportDebtors" })
        {
            var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Contains("/Account/Login", response.Headers.Location!.ToString());
        }
        await LoginAsync(client, "owner1");
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/Invoices/Details/1?period=2026-11-01"));
        Assert.Contains("Нарахувань за цей місяць немає", html);
        Assert.DoesNotContain("/Invoices/Pdf/", html);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/Invoices/Pdf/1?period=2026-11-01")).StatusCode);
    }

    [Theory]
    [InlineData("/Balances/Export?buildingId=bad", HttpStatusCode.BadRequest)]
    [InlineData("/Balances/Export?buildingId=999", HttpStatusCode.NotFound)]
    [InlineData("/Overview/ExportDebtors?minimumDebt=-1", HttpStatusCode.BadRequest)]
    [InlineData("/Overview/ExportDebtors?minimumDebt=bad", HttpStatusCode.BadRequest)]
    [InlineData("/Overview/ExportDebtors?minimumDebt=1.001", HttpStatusCode.BadRequest)]
    [InlineData("/Overview/ExportDebtors?buildingId=bad", HttpStatusCode.BadRequest)]
    [InlineData("/Overview/ExportDebtors?buildingId=999", HttpStatusCode.NotFound)]
    public async Task InvalidExportFiltersDoNotDownloadUnfilteredData(string path, HttpStatusCode status)
    {
        await using var factory = new AuthWebApplicationFactory();
        using var client = factory.CreateSeededClient();
        await LoginAsync(client, "chair");
        Assert.Equal(status, (await client.GetAsync(path)).StatusCode);
    }

    [Theory]
    [InlineData("=1+1")]
    [InlineData("+SUM(A1)")]
    [InlineData("-SUM(A1)")]
    [InlineData("@SUM(A1)")]
    [InlineData("\t=1+1")]
    [InlineData("\uFEFF=1+1")]
    public void CsvEscapesFormulaTextButKeepsNumericNegativeBalance(string value)
    {
        var csv = Encoding.UTF8.GetString(CsvExportService.Balances([new AccountBalanceViewModel
        {
            AccountNumber = "A;\"B", OwnerName = value, Address = "Рядок 1\r\nРядок 2", NetBalance = -73.75m
        }]));
        Assert.Contains("\"'" + value + "\"", csv);
        Assert.Contains("\"A;\"\"B\"", csv);
        Assert.Contains("\"Рядок 1\r\nРядок 2\"", csv);
        Assert.Contains("\"-73,75\"", csv);
        Assert.DoesNotContain("\"'-73,75\"", csv);
    }

    [Fact]
    public async Task InvalidPageFiltersDoNotOfferUnfilteredExportLink()
    {
        await using var factory = new AuthWebApplicationFactory();
        using var client = factory.CreateSeededClient();
        await LoginAsync(client, "chair");
        Assert.DoesNotContain("/Balances/Export", await client.GetStringAsync("/Balances?buildingId=bad"));
        Assert.DoesNotContain("/Overview/ExportDebtors", await client.GetStringAsync("/Overview/Debtors?minimumDebt=bad"));
    }

    [Fact]
    public async Task PdfCanPaginateLongUkrainianInvoice()
    {
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        var invoice = new InvoiceViewModel
        {
            Account = new AccountBalanceViewModel { AccountId = 1, AccountNumber = "OSBB-0001", OwnerName = new string('Ш', 150), Address = "м. Київ, вул. Навчальна, 10", PremiseNumber = "1", DebtAmount = 315 },
            Period = new DateOnly(2026, 11, 1), GeneratedAtUtc = new DateTime(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc),
            Lines = Enumerable.Range(1, 45).Select(i => new InvoiceLine
            {
                ServiceName = $"Послуга {i}: утримання під’їзду, ґанку та прибудинкової території", Unit = "місяць",
                Quantity = 1, UnitPrice = 10, Amount = 10, PaidAmount = 3, DebtAmount = 7
            }).ToList()
        };
        var bytes = new InvoicePdfService().Generate(invoice);
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(bytes[..8]));
        Assert.True(bytes.Length > 1000);
        var directory = Environment.GetEnvironmentVariable("OSBB_PDF_QA_DIRECTORY");
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
            await File.WriteAllBytesAsync(Path.Combine(directory, "long-invoice.pdf"), bytes);
        }
    }
}
