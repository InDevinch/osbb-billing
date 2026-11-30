using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using OsbbBilling.Web.Data;
using OsbbBilling.Web.Models.Entities;
using static OsbbBilling.Tests.TestForms;

namespace OsbbBilling.Tests;

public class FormUxTests
{
    [Fact]
    public async Task StaffNavigationIsGroupedAndIncludesKeyboardSkipLink()
    {
        await using var factory = new AuthWebApplicationFactory();
        using var client = factory.CreateSeededClient();
        await LoginAsync(client, "accountant");
        var html = WebUtility.HtmlDecode(await client.GetStringAsync("/Workspace/Accountant"));
        Assert.Equal(3, Regex.Matches(html, "<details class=\"nav-group\">").Count);
        Assert.Contains("<summary>Довідники</summary>", html);
        Assert.Contains("<summary>Облік</summary>", html);
        Assert.Contains("<summary>Фінанси</summary>", html);
        Assert.Contains("href=\"#main-content\"", html);
        Assert.Contains("id=\"main-content\"", html);
        Assert.Contains("/js/site.js", html);
    }

    [Theory]
    [InlineData("/Charges/Generate", "Period")]
    [InlineData("/Accounts/Create", "ValidFrom")]
    [InlineData("/Accounts/Create", "ValidTo")]
    [InlineData("/Meters/Create", "InstalledOn")]
    [InlineData("/Tariffs/Create", "ValidFrom")]
    public async Task MonthlyFieldsKeepServerDateContractAndHaveProgressiveEnhancement(string path, string field)
    {
        await using var factory = new AuthWebApplicationFactory();
        using var client = factory.CreateSeededClient();
        using (var scope = factory.Services.CreateScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<OsbbDbContext>();
            database.Services.Add(new Service { ServiceId = 1, Name = "Вода", Unit = "м³", CalculationMethod = "Meter" });
            database.PremiseServices.Add(new PremiseService { PremiseServiceId = 1, PremiseId = 1, ServiceId = 1, ValidFrom = new DateOnly(2026, 1, 1) });
            await database.SaveChangesAsync();
        }
        await LoginAsync(client, "accountant");
        var html = await client.GetStringAsync(path);
        var input = Regex.Match(html, "<input[^>]*name=\"" + field + "\"[^>]*>");
        Assert.True(input.Success);
        Assert.Contains("data-month-start=\"true\"", input.Value);
        Assert.Contains("type=\"date\"", input.Value);
        Assert.Contains("<noscript>", html);
    }

    [Fact]
    public async Task OptionalFiltersRemainOptionalAndPaymentSelectRequiresChoice()
    {
        await using var factory = new AuthWebApplicationFactory();
        using var client = factory.CreateSeededClient();
        await LoginAsync(client, "accountant");
        var html = await client.GetStringAsync("/Charges");
        var period = Regex.Match(html, "<input[^>]*name=\"Period\"[^>]*>").Value;
        Assert.DoesNotContain("required=", period);
        html = await client.GetStringAsync("/Payments/Create");
        var account = Regex.Match(html, "<select[^>]*name=\"AccountId\"[^>]*>").Value;
        Assert.Contains("required=", account);
        var date = Regex.Match(html, "<input[^>]*name=\"PaymentDate\"[^>]*>").Value;
        Assert.DoesNotContain("data-month-start", date);
        var amount = Regex.Match(html, "<input[^>]*name=\"Amount\"[^>]*>").Value;
        Assert.Contains("max=\"99999999999999999.99\"", amount);
    }

    [Fact]
    public async Task ServerValidationIsLocalizedPreservesValuesAndMarksInvalidFields()
    {
        await using var factory = new AuthWebApplicationFactory();
        using var client = factory.CreateSeededClient();
        await LoginAsync(client, "accountant");
        var response = await SubmitAsync(client, "/Payments/Create", new()
        {
            ["AccountId"] = "1", ["PaymentDate"] = "not-a-date", ["Amount"] = "not-a-number", ["Reference"] = "KEEP-THIS-REFERENCE"
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Contains("Перевірте формат введеного значення.", html);
        Assert.DoesNotContain("The value", html);
        Assert.Contains("value=\"KEEP-THIS-REFERENCE\"", html);
        Assert.Contains("validation-summary-errors", html);
        var amount = Regex.Match(html, "<input[^>]*name=\"Amount\"[^>]*>").Value;
        Assert.Contains("aria-invalid=\"true\"", amount);
    }

    [Fact]
    public async Task UnknownResourceShowsRecoveryPageAndKeepsNotFoundStatus()
    {
        await using var factory = new AuthWebApplicationFactory();
        using var client = factory.CreateSeededClient();
        await LoginAsync(client, "owner1");
        var response = await client.GetAsync("/OwnerAccounts/Details/999");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Contains("Сторінку не знайдено", html);
        Assert.Contains("До мого кабінету", html);
        Assert.DoesNotContain("TEST-OWNER-2", html);
        Assert.True(response.Headers.CacheControl!.NoStore);
    }

    [Fact]
    public async Task InvalidListFilterHasVisibleSummaryAndNoExportLink()
    {
        await using var factory = new AuthWebApplicationFactory();
        using var client = factory.CreateSeededClient();
        await LoginAsync(client, "chair");
        var html = await client.GetStringAsync("/Balances?buildingId=bad");
        Assert.Contains("validation-summary-errors", html);
        Assert.DoesNotContain("/Balances/Export", html);
    }
}
