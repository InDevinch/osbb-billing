using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using ClosedXML.Excel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OsbbBilling.Web.Data;
using static OsbbBilling.Tests.TestForms;

namespace OsbbBilling.Tests;

public class ReferenceDataTests
{
    private static AuthWebApplicationFactory ConfiguredFactory(Action<JsonObject> change)
    {
        var json = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "appsettings.json")))!.AsObject();
        change(json["ReferenceData"]!.AsObject());
        return new AuthWebApplicationFactory(configuration: config =>
        {
            config.Sources.Clear();
            config.AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(json.ToJsonString())));
        });
    }

    [Fact]
    public async Task JsonLabelsAppearInFormsAndListsButStoredCodesStayTheSame()
    {
        await using var factory = ConfiguredFactory(data =>
        {
            data["CalculationMethods"]!["Area"] = "За загальною площею";
            data["PremiseKinds"]!["Apartment"] = "Житлове приміщення";
        });
        using var client = factory.CreateSeededClient();
        await LoginAsync(client, "accountant");
        var form = WebUtility.HtmlDecode(await client.GetStringAsync("/Services/Create"));
        Assert.Contains("За загальною площею", form);
        Assert.Contains("value=\"Area\"", form);
        foreach (var path in new[] { "/Premises", "/Premises/Details/1", "/Premises/Create" })
            Assert.Contains("Житлове приміщення", WebUtility.HtmlDecode(await client.GetStringAsync(path)));
        var token = await TokenAsync(client, "/Services/Create");
        var saved = await client.PostAsync("/Services/Create", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["Name"] = "Тестовий внесок", ["Unit"] = "м²", ["CalculationMethod"] = "Area"
        }));
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        Assert.Contains("За загальною площею", WebUtility.HtmlDecode(await client.GetStringAsync("/Services")));
        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<OsbbDbContext>();
        Assert.Equal("Area", Assert.Single(database.Services).CalculationMethod);
    }

    [Fact]
    public async Task RenamingOwnerRoleDoesNotGrantStaffPermissions()
    {
        await using var factory = ConfiguredFactory(data => data["Roles"]!["Owner"] = "Співвласник");
        using var client = factory.CreateSeededClient();
        await LoginAsync(client, "owner1");
        Assert.Contains("Співвласник", WebUtility.HtmlDecode(await client.GetStringAsync("/Workspace/Owner")));
        foreach (var path in new[] { "/Services/Create", "/Reports", "/Workspace/Accountant" })
        {
            var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Contains("AccessDenied", response.Headers.Location!.ToString());
        }
    }

    [Fact]
    public async Task AccountStatusLabelsAgreeInFilterDetailsAndPaymentForm()
    {
        await using var factory = ConfiguredFactory(data =>
        {
            data["AccountStatuses"]!["Active"] = "Чинний";
            data["AccountStatuses"]!["Planned"] = "Майбутній";
            data["AccountStatuses"]!["Closed"] = "Закритий";
        });
        using var client = factory.CreateSeededClient();
        await LoginAsync(client, "accountant");
        var accounts = WebUtility.HtmlDecode(await client.GetStringAsync("/Accounts"));
        foreach (var name in new[] { "Чинний", "Майбутній", "Закритий" }) Assert.Contains(name, accounts);
        Assert.Contains("value=\"active\"", accounts);
        foreach (var path in new[] { "/Accounts/Details/1", "/Payments/Create" })
            Assert.Contains("Чинний", WebUtility.HtmlDecode(await client.GetStringAsync(path)));
    }

    [Fact]
    public async Task ReportPageAndExcelUseConfiguredStatusLabelAndIgnoreForgedLabel()
    {
        await using var factory = ConfiguredFactory(data => data["PaymentStatuses"]!["Paid"] = "Повністю погашено");
        using var client = factory.CreateSeededClient();
        await LoginAsync(client, "chair");
        foreach (var path in new[] { "/Reports", "/Charges" })
        {
            var html = WebUtility.HtmlDecode(await client.GetStringAsync(path + "?paymentStatus=Paid"));
            Assert.Contains("Повністю погашено", html);
            Assert.Contains("value=\"Paid\"", html);
        }
        using var response = await client.GetAsync("/Reports/Excel?paymentStatus=Paid&paymentStatusLabel=FORGED");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var stream = new MemoryStream(await response.Content.ReadAsByteArrayAsync());
        using var book = new XLWorkbook(stream);
        var label = book.Worksheet(1).Cell(5, 1).GetString();
        Assert.Contains("Повністю погашено", label);
        Assert.DoesNotContain("FORGED", label);
    }

    [Fact]
    public async Task ConfiguredLabelsAreEncodedAsTextInHtml()
    {
        await using var factory = ConfiguredFactory(data => data["Roles"]!["Owner"] = "<script>alert(1)</script>");
        using var client = factory.CreateSeededClient();
        await LoginAsync(client, "owner1");
        var html = await client.GetStringAsync("/Workspace/Owner");
        Assert.DoesNotContain("<script>alert(1)</script>", html);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", html);
    }

    [Theory]
    [InlineData("CalculationMethods", "Area", " ")]
    [InlineData("Roles", "Owner", "")]
    [InlineData("PaymentStatuses", "Paid", null)]
    [InlineData("AccountStatuses", "Active", " ")]
    [InlineData("PremiseKinds", "Nonres", "")]
    [InlineData("CalculationMethods", "UnknownMethod", "Невідомий спосіб")]
    [InlineData("Roles", "Administrator", "Адміністратор")]
    public async Task InvalidJsonDictionaryStopsApplicationStartup(string group, string code, string? label)
    {
        await using var factory = ConfiguredFactory(data => data[group]![code] = label);
        var error = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());
        Assert.Contains("ReferenceData", error.Message);
    }

    [Fact]
    public async Task MissingCodeOrTooLongLabelCannotPassStartupValidation()
    {
        foreach (var missing in new[] { true, false })
        {
            await using var factory = ConfiguredFactory(data =>
            {
                if (missing) data["CalculationMethods"]!.AsObject().Remove("Meter");
                else data["Roles"]!["Owner"] = new string('а', 81);
            });
            Assert.Throws<OptionsValidationException>(() => factory.CreateClient());
        }
    }
}
