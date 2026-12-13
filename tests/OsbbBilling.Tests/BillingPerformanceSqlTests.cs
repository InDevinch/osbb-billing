using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using OsbbBilling.Web.Services;
using Xunit.Abstractions;
using static OsbbBilling.Tests.TestForms;

namespace OsbbBilling.Tests;

public sealed class SqlServerPerformanceFactAttribute : FactAttribute
{
    public SqlServerPerformanceFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("OSBB_RUN_PERFORMANCE_TESTS") != "1"
            || string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("OSBB_SQLSERVER_TEST_CONNECTION_STRING")))
            Skip = "Set SQL test connection and OSBB_RUN_PERFORMANCE_TESTS=1 for the 300-premise workload.";
    }
}

[Trait("Category", "Integration")]
[Trait("Category", "Performance")]
[Trait("Database", "SqlWrite")]
[Collection("SQL Server")]
public class BillingPerformanceSqlTests(ITestOutputHelper output) : SqlDatabaseTestBase
{
    [SqlServerPerformanceFact]
    public async Task MonthlyBillingAndTenUsersMeetTheLocalPerformanceTargets()
    {
        await ExecuteAsync("""
            DECLARE @i int=3,@premise int;
            WHILE @i<=300
            BEGIN
                INSERT dbo.Premises(BuildingId,Number,Kind,Area,ResidentsCount)
                    VALUES(1,N'LOAD-'+CONVERT(nvarchar(10),@i),'Apartment',50,2);
                SET @premise=CONVERT(int,SCOPE_IDENTITY());
                INSERT dbo.Accounts(AccountNumber,OwnerId,PremiseId,ValidFrom)
                    VALUES(N'LOAD-'+CONVERT(nvarchar(10),@i),1,@premise,'20261201');
                INSERT dbo.PremiseServices(PremiseId,ServiceId,ValidFrom)
                    SELECT @premise,ServiceId,'20261201' FROM dbo.Services;
                SET @i+=1;
            END;
            INSERT dbo.Meters(PremiseServiceId,SerialNumber,InstalledOn,InitialReading)
                SELECT ps.PremiseServiceId,N'LOAD-METER-'+CONVERT(nvarchar(10),ps.PremiseId),'20261201',0
                FROM dbo.PremiseServices ps JOIN dbo.Services s ON s.ServiceId=ps.ServiceId
                WHERE ps.PremiseId>2 AND s.CalculationMethod='Meter';
            INSERT dbo.MeterReadings(MeterId,Period,ReadingDate,ReadingValue)
                SELECT m.MeterId,'20261201','20261231',
                    COALESCE((SELECT TOP(1) r.ReadingValue FROM dbo.MeterReadings r
                        WHERE r.MeterId=m.MeterId ORDER BY r.Period DESC),m.InitialReading)+5
                FROM dbo.Meters m;
            SET @i=1;
            WHILE @i<=8
            BEGIN
                INSERT dbo.Users(Login,PasswordHash,RoleCode)
                    SELECT N'load-user-'+CONVERT(nvarchar(10),@i),PasswordHash,
                        CASE WHEN @i%2=0 THEN 'Chairperson' ELSE 'Accountant' END
                    FROM dbo.Users WHERE Login=N'accountant';
                SET @i+=1;
            END;
            """);
        Assert.Equal(300, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.Premises"));
        using var scope = Scope();
        var timer = Stopwatch.StartNew();
        await scope.ServiceProvider.GetRequiredService<ChargeGenerationService>()
            .GenerateAsync(new DateOnly(2026, 12, 1), 1, default);
        timer.Stop();
        var generationMs = timer.Elapsed.TotalMilliseconds;
        Assert.Equal(1200, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.Charges WHERE Period='20261201'"));
        Assert.Equal(211731.25m, await ScalarAsync<decimal>("SELECT SUM(Amount) FROM dbo.Charges WHERE Period='20261201'"));
        Assert.True(generationMs < 30000, $"Monthly billing took {generationMs:F0} ms.");
        var clients = new List<HttpClient>();
        var paths = new List<string>();
        var durations = new List<double>();
        try
        {
            for (var index = 0; index < 10; index++)
            {
                // Зберігаємо справжній ліміт входу 5/хв з однієї адреси; підготовка не входить у вимір.
                if (index == 5) await Task.Delay(TimeSpan.FromSeconds(61));
                var client = Client();
                clients.Add(client);
                var login = index < 8 ? $"load-user-{index + 1}" : $"owner{index - 7}";
                using var response = await LoginAsync(client, login, "OsbbDemo2026!");
                Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
                var path = index switch
                {
                    8 => "/Workspace/Owner",
                    9 => "/OwnerAccounts/Charges/2",
                    _ => (index % 3) switch
                    {
                        0 => "/Charges?period=2026-12-01",
                        1 => "/Reports?fromPeriod=2026-12-01&toPeriod=2026-12-01",
                        _ => "/Overview/Debtors?fromPeriod=2026-12-01&toPeriod=2026-12-01"
                    }
                };
                paths.Add(path);
                // Перший запит компілює LINQ і Razor; навантаження вимірюємо після прогрівання.
                using var warmup = await client.GetAsync(path);
                Assert.Equal(HttpStatusCode.OK, warmup.StatusCode);
            }
            for (var round = 0; round < 3; round++)
            {
                var requests = clients.Select(async (client, index) =>
                {
                    var requestTimer = Stopwatch.StartNew();
                    using var response = await client.GetAsync(paths[index]);
                    await response.Content.ReadAsByteArrayAsync();
                    requestTimer.Stop();
                    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                    return requestTimer.Elapsed.TotalMilliseconds;
                });
                durations.AddRange(await Task.WhenAll(requests));
            }
        }
        finally { foreach (var client in clients) client.Dispose(); }
        var sorted = durations.Order().ToArray();
        var result = new
        {
            premises = 300, services = 4, generatedCharges = 1200, concurrentUsers = 10,
            roles = new[] { "Accountant", "Chairperson", "Owner" }, rounds = 3, requests = sorted.Length,
            warmedRequests = true, generationMs = Math.Round(generationMs, 2),
            medianRequestMs = Math.Round(sorted[sorted.Length / 2], 2),
            p95RequestMs = Math.Round(sorted[(int)Math.Ceiling(sorted.Length * 0.95) - 1], 2),
            maximumRequestMs = Math.Round(sorted[^1], 2), measuredAtUtc = DateTime.UtcNow
        };
        var json = JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true });
        output.WriteLine(json);
        var directory = Environment.GetEnvironmentVariable("OSBB_PERFORMANCE_QA_DIRECTORY");
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
            await File.WriteAllTextAsync(Path.Combine(directory, "performance.json"), json);
        }
        Assert.All(sorted, duration => Assert.True(duration < 3000, $"Concurrent request took {duration:F0} ms."));
    }
}
