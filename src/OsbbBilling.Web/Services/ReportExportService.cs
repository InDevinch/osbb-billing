using System.Globalization;
using ClosedXML.Excel;
using OsbbBilling.Web.Models;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace OsbbBilling.Web.Services;

public class ReportExportService
{
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("uk-UA");
    private static readonly string[] Headers = ["Послуга", "Одиниця", "Рахунків", "Нарахувань", "Кількість", "Нараховано, грн", "Погашено, грн", "Залишок, грн"];

    public byte[] Pdf(FinancialReportViewModel report) => Document.Create(document => document.Page(page =>
    {
        page.Size(PageSizes.A4.Landscape());
        page.Margin(30);
        page.DefaultTextStyle(x => x.FontFamily("Lato").FontSize(10));
        page.Header().PaddingBottom(12).Column(column =>
        {
            column.Spacing(3);
            column.Item().Text("Звіт за послугами ОСББ").FontSize(22).SemiBold();
            column.Item().Text($"Місяці нарахувань: {report.PeriodLabel}");
            column.Item().Text($"Будинок: {report.BuildingLabel}");
            column.Item().Text($"Приміщення: {report.PremiseLabel}");
            column.Item().Text($"Послуга: {report.ServiceLabel}; стан: {report.PaymentStatusLabel}");
            column.Item().Text($"Погашення на момент формування: {report.GeneratedAtUtc:dd.MM.yyyy HH:mm} UTC").FontSize(9);
        });
        page.Content().Column(column =>
        {
            column.Spacing(10);
            if (report.Rows.Count == 0) column.Item().Text("Нарахувань за обраними умовами не знайдено.");
            else column.Item().Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.RelativeColumn(3); columns.RelativeColumn(1);
                    columns.RelativeColumn(1); columns.RelativeColumn(1.2f); columns.RelativeColumn(1.4f);
                    for (var i = 0; i < 3; i++) columns.RelativeColumn(1.8f);
                });
                table.Header(header =>
                {
                    foreach (var title in Headers)
                        header.Cell().Element(Cell).Background(Colors.Grey.Lighten3).Text(title).FontSize(9).SemiBold();
                });
                foreach (var row in report.Rows)
                {
                    var values = new[] { row.ServiceName, row.Unit, row.AccountCount.ToString(), row.ChargeCount.ToString(),
                        row.Quantity.ToString("0.###", Culture), row.Charged.ToString("0.00", Culture),
                        row.Settled.ToString("0.00", Culture), row.Debt.ToString("0.00", Culture) };
                    foreach (var value in values) table.Cell().Element(Cell).Text(value).FontSize(9);
                }
            });
            column.Item().EnsureSpace(60).Column(summary =>
            {
                summary.Item().Text($"Нараховано: {report.TotalCharged.ToString("0.00", Culture)} грн").SemiBold();
                summary.Item().Text($"Погашено: {report.TotalSettled.ToString("0.00", Culture)} грн");
                summary.Item().Text($"Залишок: {report.TotalDebt.ToString("0.00", Culture)} грн").SemiBold();
            });
            column.Item().Text("Період стосується місяців нарахувань. Погашення враховує всі вже зареєстровані оплати цих нарахувань; це не архівний баланс на минулу дату.").FontSize(9);
        });
        page.Footer().AlignCenter().Text(text => { text.Span("Сторінка "); text.CurrentPageNumber(); text.Span(" з "); text.TotalPages(); });
    })).GeneratePdf();

    public byte[] Excel(FinancialReportViewModel report)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Нарахування за послугами");
        sheet.Cell(1, 1).Value = "Звіт за послугами ОСББ";
        sheet.Cell(1, 1).Style.Font.SetBold().Font.SetFontSize(16);
        sheet.Cell(2, 1).Value = "Місяці нарахувань: " + report.PeriodLabel;
        sheet.Cell(3, 1).Value = "Будинок: " + report.BuildingLabel;
        sheet.Cell(4, 1).Value = "Приміщення: " + report.PremiseLabel;
        sheet.Cell(5, 1).Value = "Послуга: " + report.ServiceLabel + "; стан: " + report.PaymentStatusLabel;
        sheet.Cell(6, 1).Value = $"Погашення на момент формування: {report.GeneratedAtUtc:dd.MM.yyyy HH:mm} UTC";
        sheet.Cell(7, 1).Value = "Період стосується нарахувань; це не архівний баланс на минулу дату.";
        for (var column = 1; column <= Headers.Length; column++) sheet.Cell(8, column).Value = Headers[column - 1];
        sheet.Range(8, 1, 8, 8).Style.Font.SetBold();
        sheet.Range(8, 1, 8, 8).Style.Fill.BackgroundColor = XLColor.LightGray;
        var index = 9;
        foreach (var row in report.Rows)
        {
            sheet.Cell(index, 1).Value = row.ServiceName;
            sheet.Cell(index, 2).Value = row.Unit;
            sheet.Cell(index, 3).Value = row.AccountCount;
            sheet.Cell(index, 4).Value = row.ChargeCount;
            sheet.Cell(index, 5).Value = (double)row.Quantity;
            Money(sheet.Cell(index, 6), row.Charged);
            Money(sheet.Cell(index, 7), row.Settled);
            Money(sheet.Cell(index, 8), row.Debt);
            index++;
        }
        sheet.Cell(index, 1).Value = "Разом";
        Money(sheet.Cell(index, 6), report.TotalCharged);
        Money(sheet.Cell(index, 7), report.TotalSettled);
        Money(sheet.Cell(index, 8), report.TotalDebt);
        sheet.Range(index, 1, index, 8).Style.Font.SetBold();
        sheet.Range(9, 5, index, 5).Style.NumberFormat.Format = "0.###";
        sheet.Range(9, 6, index, 8).Style.NumberFormat.Format = "0.00";
        // Фіксовані ширини працюють і на сервері без установлених шрифтів Office.
        sheet.Column(1).Width = 45;
        sheet.Column(2).Width = 12;
        sheet.Columns(3, 4).Width = 14;
        sheet.Column(5).Width = 18;
        sheet.Columns(6, 8).Width = 22;
        sheet.Range(9, 1, index, 1).Style.Alignment.WrapText = true;
        sheet.Rows(9, index).Height = 36;
        sheet.Row(1).Height = 28;
        for (var row = 2; row <= 7; row++)
        {
            sheet.Range(row, 1, row, 8).Merge().Style.Alignment.WrapText = true;
            sheet.Row(row).Height = 30;
        }
        sheet.Range(8, 1, 8, 8).Style.Alignment.WrapText = true;
        sheet.Row(8).Height = 30;
        sheet.SheetView.FreezeRows(8);
        sheet.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        sheet.PageSetup.FitToPages(1, 0);
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void Money(IXLCell cell, decimal value)
    {
        // Excel має обмеження точності; дуже великі суми зберігаємо точним текстом.
        if (Math.Abs(value) < 10000000000000m) cell.Value = (double)value;
        else cell.Value = value.ToString("0.00", Culture);
    }

    private static IContainer Cell(IContainer container) => container.ShowEntire().BorderBottom(0.5f)
        .BorderColor(Colors.Grey.Lighten2).Padding(4);
}
