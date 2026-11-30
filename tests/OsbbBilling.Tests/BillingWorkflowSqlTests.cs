using System.Net;
using System.Text;
using static OsbbBilling.Tests.TestForms;

namespace OsbbBilling.Tests;

[Trait("Category", "Integration")]
[Trait("Database", "SqlWrite")]
[Collection("SQL Server")]
public class BillingWorkflowSqlTests : SqlDatabaseTestBase
{
    [SqlServerWriteFact]
    public async Task MonthlyWorkflowKeepsAmountsConsistentAcrossAllThreeRoles()
    {
        using var accountant = Client();
        Assert.Equal(HttpStatusCode.Redirect, (await LoginAsync(accountant, "accountant", "OsbbDemo2026!")).StatusCode);

        // Показання вносяться через ті самі форми, що й у застосунку.
        foreach (var (meter, value) in new[] { (1, "112"), (2, "215") })
            Assert.Equal(HttpStatusCode.Redirect, (await SubmitAsync(accountant, $"/MeterReadings/Create?meterId={meter}", new()
            {
                ["MeterId"] = meter.ToString(), ["Period"] = "2026-12-01",
                ["ReadingDate"] = "2026-12-31", ["ReadingValue"] = value
            })).StatusCode);

        var month = new Dictionary<string, string> { ["Period"] = "2026-12-01" };
        Assert.Equal(HttpStatusCode.Redirect, (await SubmitAsync(accountant, "/Charges/Generate", month)).StatusCode);
        Assert.Equal(8, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.Charges WHERE Period='20261201'"));
        Assert.Equal(1491.25m, await ScalarAsync<decimal>("SELECT SUM(Amount) FROM dbo.Charges WHERE Period='20261201'"));
        Assert.Equal(HttpStatusCode.Redirect, (await SubmitAsync(accountant, "/Charges/Generate", month)).StatusCode);
        Assert.Equal(24, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.Charges"));

        var payment = new Dictionary<string, string>
        {
            ["AccountId"] = "2", ["PaymentDate"] = "2026-12-31", ["Amount"] = "500.25", ["Reference"] = "WORKFLOW-001"
        };
        Assert.Equal(HttpStatusCode.Redirect, (await SubmitAsync(accountant, "/Payments/Create", payment)).StatusCode);
        var duplicate = await SubmitAsync(accountant, "/Payments/Create", payment);
        Assert.Equal(HttpStatusCode.OK, duplicate.StatusCode);
        Assert.Contains("вже зареєстровано", WebUtility.HtmlDecode(await duplicate.Content.ReadAsStringAsync()));
        Assert.Equal(1, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.Payments WHERE Reference=N'WORKFLOW-001'"));
        Assert.Equal(1809.75m, await ScalarAsync<decimal>("SELECT DebtAmount FROM dbo.v_AccountBalances WHERE AccountId=2"));
        Assert.Equal(562.50m, await ScalarAsync<decimal>("SELECT DebtAmount FROM dbo.v_AccountBalances WHERE AccountId=1"));
        Assert.Equal(3281.25m, await ScalarAsync<decimal>("SELECT SUM(Amount) FROM dbo.Charges WHERE Period<'20261201'"));

        using var chair = Client();
        Assert.Equal(HttpStatusCode.Redirect, (await LoginAsync(chair, "chair", "OsbbDemo2026!")).StatusCode);
        var overview = WebUtility.HtmlDecode(await chair.GetStringAsync("/Overview"));
        Assert.Matches("2372[.,]25", overview);
        var csv = await chair.GetStringAsync("/Overview/ExportDebtors?minimumDebt=1000");
        Assert.Contains("OSBB-0002", csv);
        Assert.Contains("1809,75", csv);
        Assert.DoesNotContain("OSBB-0001", csv);
        var forbidden = await chair.GetAsync("/Payments/Create");
        Assert.Equal(HttpStatusCode.Redirect, forbidden.StatusCode);
        Assert.Contains("/Account/AccessDenied", forbidden.Headers.Location!.ToString());

        using var owner = Client();
        Assert.Equal(HttpStatusCode.Redirect, (await LoginAsync(owner, "owner2", "OsbbDemo2026!")).StatusCode);
        var account = WebUtility.HtmlDecode(await owner.GetStringAsync("/OwnerAccounts/Details/2"));
        Assert.Matches("1809[.,]75", account);
        var invoice = WebUtility.HtmlDecode(await owner.GetStringAsync("/Invoices/Details/2?period=2026-12-01"));
        Assert.Matches("855[.,]00", invoice);
        using var pdf = await owner.GetAsync("/Invoices/Pdf/2?period=2026-12-01");
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(await pdf.Content.ReadAsByteArrayAsync()));
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync("/OwnerAccounts/Details/1")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync("/Invoices/Pdf/1?period=2026-12-01")).StatusCode);

        var logoutToken = await TokenAsync(owner, "/Workspace/Owner");
        Assert.Equal(HttpStatusCode.Redirect, (await owner.PostAsync("/Account/Logout", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = logoutToken
        }))).StatusCode);
        var signedOut = await owner.GetAsync("/OwnerAccounts/Details/2");
        Assert.Equal(HttpStatusCode.Redirect, signedOut.StatusCode);
        Assert.Contains("/Account/Login", signedOut.Headers.Location!.ToString());
        Assert.Equal(4, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.Payments"));
        Assert.Equal(0, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.v_ChargeBalances WHERE DebtAmount<0"));
    }
}
