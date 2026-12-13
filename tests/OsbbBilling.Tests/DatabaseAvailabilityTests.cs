using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using OsbbBilling.Web.Data;
using OsbbBilling.Web.Middleware;
using OsbbBilling.Web.Security;
using static OsbbBilling.Tests.TestForms;

namespace OsbbBilling.Tests;

public class DatabaseAvailabilityTests
{
    [Theory]
    [InlineData("Development", "GET")]
    [InlineData("Production", "GET")]
    [InlineData("Development", "POST")]
    public async Task FailedSessionReadReturns503WithoutLosingCookieOrRepeatingAWrite(string environment, string method)
    {
        // Закритий локальний порт дає справжню SqlException без зупинки робочого SQL Server.
        await using var connection = new SqlConnection("Server=127.0.0.1,1;Integrated Security=True;Encrypt=True;TrustServerCertificate=True;Connect Timeout=1;ConnectRetryCount=0;Pooling=False");
        var failure = await Assert.ThrowsAsync<SqlException>(() => connection.OpenAsync());
        var unavailable = false;
        await using var factory = new AuthWebApplicationFactory(environment, services =>
            services.AddScoped<UserCookieEvents>(provider => new ToggleCookieEvents(
                provider.GetRequiredService<OsbbDbContext>(), () => unavailable ? failure : null)));
        using var client = factory.CreateSeededClient();
        await LoginAsync(client, "accountant");
        unavailable = true;
        using var response = method == "GET" ? await client.GetAsync("/Charges")
            : await client.PostAsync("/Payments/Create", new FormUrlEncodedContent(new Dictionary<string, string>()));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("5", response.Headers.RetryAfter!.ToString());
        Assert.True(response.Headers.CacheControl!.NoStore);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("База даних тимчасово недоступна", html);
        Assert.DoesNotContain("SqlException", html);
        Assert.DoesNotContain("TEST-OWNER", html);
        if (method == "POST") Assert.Contains("спочатку перевірте результат", html);
        using var scope = factory.Services.CreateScope();
        Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<OsbbDbContext>().Payments.CountAsync());
        unavailable = false;
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Charges")).StatusCode);
    }

    [Fact]
    public async Task LogoutValidationDoesNotNeedAWorkingDatabase()
    {
        var options = new DbContextOptionsBuilder<OsbbDbContext>().UseSqlServer(
            "Server=127.0.0.1,1;Integrated Security=True;Encrypt=True;TrustServerCertificate=True;Connect Timeout=1;ConnectRetryCount=0;Pooling=False").Options;
        await using var database = new OsbbDbContext(options);
        var http = new DefaultHttpContext();
        http.Request.Path = "/Account/Logout";
        http.Request.Method = "POST";
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, "1")], CookieAuthenticationDefaults.AuthenticationScheme));
        var scheme = new AuthenticationScheme(CookieAuthenticationDefaults.AuthenticationScheme, null, typeof(CookieAuthenticationHandler));
        var ticket = new AuthenticationTicket(principal, CookieAuthenticationDefaults.AuthenticationScheme);
        var context = new CookieValidatePrincipalContext(http, scheme, new CookieAuthenticationOptions(), ticket);
        await new UserCookieEvents(database).ValidatePrincipal(context);
        Assert.Same(principal, context.Principal);
    }

    [Fact]
    public async Task OtherProgrammingErrorsAreNotDisguisedAsDatabaseOutages()
    {
        var middleware = new DatabaseAvailabilityMiddleware(_ => throw new InvalidOperationException("test"),
            NullLogger<DatabaseAvailabilityMiddleware>.Instance);
        await Assert.ThrowsAsync<InvalidOperationException>(() => middleware.InvokeAsync(new DefaultHttpContext()));
    }

    private sealed class ToggleCookieEvents(OsbbDbContext database, Func<Exception?> failure) : UserCookieEvents(database)
    {
        public override Task ValidatePrincipal(CookieValidatePrincipalContext context) =>
            failure() is { } exception ? Task.FromException(exception) : base.ValidatePrincipal(context);
    }
}
