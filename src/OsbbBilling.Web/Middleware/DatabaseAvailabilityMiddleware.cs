using Microsoft.Data.SqlClient;

namespace OsbbBilling.Web.Middleware;

public class DatabaseAvailabilityMiddleware(RequestDelegate next, ILogger<DatabaseAvailabilityMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try { await next(context); }
        catch (Exception exception) when (!context.Response.HasStarted
            && !context.RequestAborted.IsCancellationRequested && IsUnavailable(exception))
        {
            logger.LogError(exception, "SQL Server is unavailable for {Method} {Path}.", context.Request.Method, context.Request.Path);
            context.Response.Clear();
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            context.Response.ContentType = "text/html; charset=utf-8";
            context.Response.Headers.RetryAfter = "5";
            context.Response.Headers.CacheControl = "no-store";
            var instruction = HttpMethods.IsGet(context.Request.Method)
                ? "Спробуйте відкрити сторінку ще раз за кілька секунд."
                : "Якщо ви зберігали дані, спочатку перевірте результат у відповідному списку. Не надсилайте форму повторно, доки не переконаєтесь, що запису немає.";
            // Сторінка не звертається до БД і не повторює запит або фінансове проведення.
            await context.Response.WriteAsync($$"""
                <!doctype html><html lang="uk"><head><meta charset="utf-8">
                <meta name="viewport" content="width=device-width, initial-scale=1">
                <title>База даних тимчасово недоступна — ОСББ</title>
                <style>body{font:18px/1.6 system-ui,sans-serif;margin:8vh auto;padding:24px;max-width:720px;color:#20252b}h1{font-size:30px}a{color:#165dcc}</style>
                </head><body><main><h1>База даних тимчасово недоступна</h1>
                <p>Не вдалося отримати відповідь від SQL Server. Доступ до облікових даних зараз призупинено.</p>
                <p>{{instruction}}</p><p><a href="/">На головну</a></p></main></body></html>
                """, context.RequestAborted);
        }
    }

    private static bool IsUnavailable(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
            if (current is SqlException sql && (sql.Class >= 20 || sql.Number is
                -2 or 0 or 2 or 20 or 53 or 64 or 233 or 258 or 701 or 802 or 1205 or 1222 or 4060
                or 8645 or 8651 or 10053 or 10054 or 10060 or 11001 or 18456 or 40197 or 40501 or 40613))
                return true;
        return false;
    }
}
