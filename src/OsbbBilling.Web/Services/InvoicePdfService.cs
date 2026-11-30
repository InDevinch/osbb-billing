using System.Globalization;
using OsbbBilling.Web.Models;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace OsbbBilling.Web.Services;

public class InvoicePdfService
{
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("uk-UA");
    private static string Money(decimal value) => value.ToString("0.00", Culture);

    public byte[] Generate(InvoiceViewModel invoice) => Document.Create(document => document.Page(page =>
    {
        page.Size(PageSizes.A4);
        page.Margin(32);
        page.DefaultTextStyle(x => x.FontFamily("Lato").FontSize(10));
        page.Header().Repeat().PaddingBottom(16).Column(column =>
        {
            column.Item().Text("ОСББ - облік послуг").FontSize(11).FontColor(Colors.Grey.Darken2);
            column.Item().Text($"Квитанція за {invoice.Period:MM.yyyy}").FontSize(20).SemiBold();
            column.Item().PaddingTop(5).Text($"Особовий рахунок: {invoice.Account.AccountNumber}");
        });
        page.Content().Column(column =>
        {
            column.Spacing(10);
            column.Item().Text($"Платник: {invoice.Account.OwnerName}");
            column.Item().Text($"Адреса: {invoice.Account.Address}, приміщення {invoice.Account.PremiseNumber}");
            column.Item().Text($"Сформовано: {invoice.GeneratedAtUtc:dd.MM.yyyy HH:mm} UTC").FontSize(9).FontColor(Colors.Grey.Darken2);
            column.Item().Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.RelativeColumn(2.8f);
                    columns.RelativeColumn(1.3f);
                    for (var i = 0; i < 4; i++) columns.RelativeColumn(1.5f);
                });
                table.Header(header =>
                {
                    foreach (var title in new[] { "Послуга", "Кількість", "Ціна, грн", "Нараховано, грн", "Сплачено, грн", "Борг, грн" })
                        header.Cell().Element(Cell).Background(Colors.Grey.Lighten3).Text(title).FontSize(9).SemiBold();
                });
                foreach (var line in invoice.Lines)
                {
                    table.Cell().Element(Cell).Text(line.ServiceName).FontSize(9);
                    table.Cell().Element(Cell).Text($"{line.Quantity.ToString("0.###", Culture)} {line.Unit}").FontSize(9);
                    table.Cell().Element(Cell).AlignRight().Text(line.UnitPrice.ToString("0.####", Culture)).FontSize(9);
                    foreach (var amount in new[] { line.Amount, line.PaidAmount, line.DebtAmount })
                        table.Cell().Element(Cell).AlignRight().Text(Money(amount)).FontSize(9);
                }
            });
            column.Item().EnsureSpace(130).Column(summary =>
            {
                summary.Spacing(4);
                summary.Item().Text($"Нараховано за місяць: {Money(invoice.TotalCharged)} грн").SemiBold();
                summary.Item().Text($"Сплачено за ці нарахування: {Money(invoice.TotalPaid)} грн");
                summary.Item().Text($"Залишок за місяць: {Money(invoice.RemainingDebt)} грн").SemiBold();
                summary.Item().PaddingTop(8).Text($"Поточний борг рахунку за всі місяці: {Money(invoice.Account.DebtAmount)} грн");
                summary.Item().Text($"Поточний аванс рахунку: {Money(invoice.Account.CreditAmount)} грн");
            });
            column.Item().Text("Стан оплати наведено на момент формування. Це квитанція з нарахуваннями, а не підтвердження оплати. Реквізити для оплати надає бухгалтер ОСББ.")
                .FontSize(9).FontColor(Colors.Grey.Darken2);
        });
        page.Footer().PaddingTop(12).AlignCenter().Text(text =>
        {
            text.Span("Сторінка "); text.CurrentPageNumber(); text.Span(" з "); text.TotalPages();
        });
    })).GeneratePdf();

    private static IContainer Cell(IContainer container) => container.ShowEntire().BorderBottom(0.5f)
        .BorderColor(Colors.Grey.Lighten2).PaddingVertical(5).PaddingHorizontal(3);
}
