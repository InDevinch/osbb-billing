using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace OsbbBilling.Web.Models;

public class ChargeFilters : IValidatableObject
{
    [DataType(DataType.Date)]
    public DateOnly? FromPeriod { get; set; }
    [DataType(DataType.Date)]
    public DateOnly? ToPeriod { get; set; }
    public int? BuildingId { get; set; }
    public int? PremiseId { get; set; }
    public int? ServiceId { get; set; }
    public string? PaymentStatus { get; set; }

    public static IReadOnlyList<SelectListItem> PaymentStatuses =>
    [
        new("Не оплачено", "Unpaid"), new("Частково оплачено", "Partial"), new("Оплачено", "Paid")
    ];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (FromPeriod.HasValue && FromPeriod.Value.Day != 1)
            yield return new("Оберіть початковий місяць.", [nameof(FromPeriod)]);
        if (ToPeriod.HasValue && ToPeriod.Value.Day != 1)
            yield return new("Оберіть кінцевий місяць.", [nameof(ToPeriod)]);
        if (FromPeriod > ToPeriod)
            yield return new("Кінцевий місяць не може передувати початковому.", [nameof(ToPeriod)]);
        if (!string.IsNullOrEmpty(PaymentStatus) && !PaymentStatuses.Any(x => x.Value == PaymentStatus))
            yield return new("Оберіть стан оплати зі списку.", [nameof(PaymentStatus)]);
    }
}
