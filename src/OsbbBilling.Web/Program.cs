using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using OsbbBilling.Web.Data;
using OsbbBilling.Web.Models.Entities;
using OsbbBilling.Web.Security;
using OsbbBilling.Web.Services;
using OsbbBilling.Web.Middleware;
using Microsoft.Data.SqlClient;
using System.Threading.RateLimiting;
using OsbbBilling.Web.Configuration;

var builder = WebApplication.CreateBuilder(args);
QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
builder.Services.AddOptions<ReferenceDataOptions>()
    .BindConfiguration("ReferenceData")
    .Validate(options => options.HasValidLabels(),
        "Перевірте ReferenceData в appsettings.json: потрібні всі підтримувані коди та непорожні підписи до 80 символів.")
    .ValidateOnStart();
builder.Services.AddSingleton<ReferenceDataService>();
builder.Services.AddControllersWithViews(options =>
{
    options.ModelBindingMessageProvider.SetValueMustNotBeNullAccessor(_ => "Вкажіть значення.");
    options.ModelBindingMessageProvider.SetAttemptedValueIsInvalidAccessor((_, _) => "Перевірте формат введеного значення.");
    options.ModelBindingMessageProvider.SetValueIsInvalidAccessor(_ => "Вкажіть коректне значення.");
    options.ModelBindingMessageProvider.SetValueMustBeANumberAccessor(_ => "Вкажіть коректне число.");
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
    options.Filters.Add(new ResponseCacheAttribute { NoStore = true, Location = ResponseCacheLocation.None });
});
builder.Services.AddScoped<DatabaseConnectionCheck>();
builder.Services.AddScoped<AccountService>();
builder.Services.AddScoped<TariffService>();
builder.Services.AddScoped<PremiseServiceManager>();
builder.Services.AddScoped<MeterService>();
builder.Services.AddScoped<MeterReadingService>();
builder.Services.AddScoped<ChargeGenerationService>();
builder.Services.AddScoped<PaymentRegistrationService>();
builder.Services.AddScoped<AccountBalanceService>();
builder.Services.AddScoped<FinancialOverviewService>();
builder.Services.AddScoped<InvoiceService>();
builder.Services.AddSingleton<InvoicePdfService>();
builder.Services.AddScoped<ChargeQueryService>();
builder.Services.AddScoped<FinancialReportService>();
builder.Services.AddSingleton<ReportExportService>();
builder.Services.AddDbContext<OsbbDbContext>(options =>
{
    var connectionString = builder.Configuration.GetConnectionString("OsbbBilling");
    if (!string.IsNullOrWhiteSpace(connectionString))
    {
        var settings = new SqlConnectionStringBuilder(connectionString)
        {
            ApplicationName = "OsbbBilling", ConnectTimeout = 5
        };
        connectionString = settings.ConnectionString;
    }
    options.UseSqlServer(connectionString);
});
builder.Services.AddScoped<IPasswordHasher<AppUser>, PasswordHasher<AppUser>>();
builder.Services.AddScoped<UserCookieEvents>();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "OsbbBilling.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;
        options.LoginPath = "/Account/Login";
        options.AccessDeniedPath = "/Account/AccessDenied";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
        options.EventsType = typeof(UserCookieEvents);
    });
builder.Services.AddAuthorization(options =>
    options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.ContentType = "text/plain; charset=utf-8";
        await context.HttpContext.Response.WriteAsync(
            "Забагато спроб входу. Спробуйте через хвилину.", cancellationToken);
    };
    options.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "local",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 5,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));
});

var app = builder.Build();
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
    app.UseHttpsRedirection();
}
app.UseMiddleware<DatabaseAvailabilityMiddleware>();
app.UseStatusCodePagesWithReExecute("/Home/Status", "?code={0}");
app.UseRouting();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.MapStaticAssets().AllowAnonymous();
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();
app.Run();

public partial class Program;
