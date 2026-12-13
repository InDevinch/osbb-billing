using System.Globalization;
using System.Text;
using OsbbBilling.Web.Models;

namespace OsbbBilling.Web.Services;

public static class CsvExportService
{
    private static string Text(string value)
    {
        var first = value.TrimStart(' ', '\t', '\r', '\n', '\uFEFF');
        // Текст із користувацьких полів не повинен виконуватися як формула в Excel.
        if (first.Length > 0 && "=+-@".Contains(first[0])) value = "'" + value;
        return Quote(value);
    }

    private static string Quote(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
    private static string Money(decimal value) => Quote(value.ToString("0.00", CultureInfo.GetCultureInfo("uk-UA")));
    private static byte[] Encode(StringBuilder csv) => [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(csv.ToString())];

    public static byte[] Balances(IEnumerable<AccountBalanceViewModel> accounts)
    {
        var csv = new StringBuilder();
        csv.AppendJoin(';', new[] { "Рахунок", "Платник", "Адреса", "Приміщення", "Нараховано, грн", "Сплачено, грн", "Борг, грн", "Аванс, грн", "Сальдо, грн" }.Select(Text)).Append("\r\n");
        foreach (var x in accounts)
            csv.AppendJoin(';', Text(x.AccountNumber), Text(x.OwnerName), Text(x.Address), Text(x.PremiseNumber),
                Money(x.TotalCharged), Money(x.TotalPaid), Money(x.DebtAmount), Money(x.CreditAmount), Money(x.NetBalance)).Append("\r\n");
        return Encode(csv);
    }

    public static byte[] Debtors(IEnumerable<AccountBalanceViewModel> accounts)
    {
        var csv = new StringBuilder();
        csv.AppendJoin(';', new[] { "Рахунок", "Платник", "Адреса", "Приміщення", "Борг, грн" }.Select(Text)).Append("\r\n");
        foreach (var x in accounts)
            csv.AppendJoin(';', Text(x.AccountNumber), Text(x.OwnerName), Text(x.Address), Text(x.PremiseNumber), Money(x.DebtAmount)).Append("\r\n");
        return Encode(csv);
    }

    public static byte[] Report(IEnumerable<ServiceReportRow> rows)
    {
        var csv = new StringBuilder();
        csv.AppendJoin(';', new[] { "Послуга", "Одиниця", "Рахунків", "Нарахувань", "Кількість", "Нараховано, грн", "Погашено, грн", "Залишок, грн" }.Select(Text)).Append("\r\n");
        foreach (var row in rows)
            csv.AppendJoin(';', Text(row.ServiceName), Text(row.Unit), Quote(row.AccountCount.ToString()),
                Quote(row.ChargeCount.ToString()), Quote(row.Quantity.ToString("0.###", CultureInfo.GetCultureInfo("uk-UA"))),
                Money(row.Charged), Money(row.Settled), Money(row.Debt)).Append("\r\n");
        return Encode(csv);
    }
}
