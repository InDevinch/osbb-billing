using System.ComponentModel.DataAnnotations;

namespace OsbbBilling.Web.Models;

public class InvoiceViewModel
{
    public AccountBalanceViewModel Account { get; init; } = new();
    [DataType(DataType.Date)]
    public DateOnly Period { get; init; }
    public DateTime GeneratedAtUtc { get; init; }
    public IReadOnlyList<InvoiceLine> Lines { get; init; } = [];
    public decimal TotalCharged => Lines.Sum(x => x.Amount);
    public decimal TotalPaid => Lines.Sum(x => x.PaidAmount);
    public decimal RemainingDebt => Lines.Sum(x => x.DebtAmount);
}

public class InvoiceLine
{
    public string ServiceName { get; init; } = "";
    public string Unit { get; init; } = "";
    public decimal Quantity { get; init; }
    public decimal UnitPrice { get; init; }
    public decimal Amount { get; init; }
    public decimal PaidAmount { get; init; }
    public decimal DebtAmount { get; init; }
}
