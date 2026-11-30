using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using OsbbBilling.Web.Services;
using static OsbbBilling.Tests.TestForms;

namespace OsbbBilling.Tests;

[Trait("Category", "Integration")]
[Trait("Database", "SqlWrite")]
[Collection("SQL Server")]
public class DocumentExportSqlTests : SqlDatabaseTestBase
{
    [SqlServerWriteFact]
    public async Task InvoiceUsesRecordedMonthAndShowsCurrentAccountDebtSeparately()
    {
        await ExecuteAsync("""
            UPDATE dbo.Tariffs SET ValidTo='20261201' WHERE TariffId=2;
            INSERT dbo.Tariffs(BuildingId,ServiceId,UnitPrice,ValidFrom) VALUES(1,1,9.5,'20261201');
            """);
        using var scope = Scope();
        var service = scope.ServiceProvider.GetRequiredService<InvoiceService>();
        var invoice = await service.GetAsync(2, new DateOnly(2026, 11, 1), default);
        Assert.NotNull(invoice);
        Assert.Equal(4, invoice.Lines.Count);
        Assert.Equal(975m, invoice.TotalCharged);
        Assert.Equal(0m, invoice.TotalPaid);
        Assert.Equal(975m, invoice.RemainingDebt);
        Assert.Equal(1455m, invoice.Account.DebtAmount);
        Assert.Contains(invoice.Lines, x => x.UnitPrice == 8.5m && x.Quantity == 70 && x.Amount == 595m);
        Assert.Equal(await ScalarAsync<decimal>("SELECT SUM(Amount) FROM dbo.Charges WHERE AccountId=2 AND Period='20261101'"), invoice.TotalCharged);
        using var client = Client();
        await LoginAsync(client, "owner2", "OsbbDemo2026!");
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/Invoices/Details/2?period=2026-11-01"));
        Assert.Contains("Нараховано за місяць", html);
        Assert.Matches("975[.,]00 грн", html);
        Assert.Matches("1455[.,]00 грн", html);
        var response = await client.GetAsync("/Invoices/Pdf/2?period=2026-11-01");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var directory = Environment.GetEnvironmentVariable("OSBB_PDF_QA_DIRECTORY");
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
            await File.WriteAllBytesAsync(Path.Combine(directory, "invoice-demo.pdf"), await response.Content.ReadAsByteArrayAsync());
        }
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/Invoices/Pdf/1?period=2026-11-01")).StatusCode);
        await AssertFinancialHistoryAsync();
    }

    [SqlServerWriteFact]
    public async Task CsvContainsAllFilteredDebtorsAndProtectsNamesFromFormulas()
    {
        await ExecuteAsync("""
            INSERT dbo.Buildings(Address) VALUES(N'Будинок експорту');
            INSERT dbo.Owners(FullName) VALUES(N'=1+1');
            INSERT dbo.Tariffs(BuildingId,ServiceId,UnitPrice,ValidFrom) VALUES(2,4,100,'20260101');
            DECLARE @tariff int=CONVERT(int,SCOPE_IDENTITY()),@i int=1,@premise int,@account int,@service int;
            WHILE @i<=21
            BEGIN
                INSERT dbo.Premises(BuildingId,Number,Kind,Area,ResidentsCount) VALUES(2,CONVERT(nvarchar(10),@i),'Apartment',40,1);
                SET @premise=CONVERT(int,SCOPE_IDENTITY());
                INSERT dbo.Accounts(AccountNumber,OwnerId,PremiseId,ValidFrom)
                    VALUES(N'EXPORT-'+RIGHT(N'000'+CONVERT(nvarchar(3),@i),3),3,@premise,'20260101');
                SET @account=CONVERT(int,SCOPE_IDENTITY());
                INSERT dbo.PremiseServices(PremiseId,ServiceId,ValidFrom) VALUES(@premise,4,'20260101');
                SET @service=CONVERT(int,SCOPE_IDENTITY());
                INSERT dbo.Charges(AccountId,PremiseServiceId,TariffId,Period,Quantity,UnitPrice,CreatedBy)
                    VALUES(@account,@service,@tariff,'20261201',1,100,1);
                SET @i+=1;
            END;
            """);
        using var client = Client();
        await LoginAsync(client, "chair", "OsbbDemo2026!");
        var csv = await client.GetStringAsync("/Overview/ExportDebtors?buildingId=2&search=EXPORT-&minimumDebt=100&page=2");
        Assert.Equal(22, csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.Contains("EXPORT-001", csv);
        Assert.Contains("EXPORT-021", csv);
        Assert.Contains("\"'=1+1\"", csv);
        Assert.DoesNotContain("OSBB-0002", csv);
        csv = await client.GetStringAsync("/Overview/ExportDebtors?buildingId=2&minimumDebt=100.01");
        Assert.Single(csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries));
        csv = await client.GetStringAsync("/Balances/Export?buildingId=1");
        Assert.Equal(3, csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.Contains("\"-73,75\"", csv);
        Assert.Contains("\"1455,00\"", csv);
    }
}
