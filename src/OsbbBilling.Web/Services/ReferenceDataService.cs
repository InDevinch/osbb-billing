using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Options;
using OsbbBilling.Web.Configuration;
using OsbbBilling.Web.Models;
using OsbbBilling.Web.Models.Entities;

namespace OsbbBilling.Web.Services;

public class ReferenceDataService(IOptions<ReferenceDataOptions> options)
{
    private readonly ReferenceDataOptions data = options.Value;

    public string CalculationMethod(string code) => data.CalculationMethods.GetValueOrDefault(code, code);
    public string Role(string? code) => code is null ? "" : data.Roles.GetValueOrDefault(code, code);
    public string PaymentStatus(string? code) => code is null ? "" : data.PaymentStatuses.GetValueOrDefault(code, code);
    public string AccountStatus(Account account) => data.AccountStatuses[AccountStatuses.Code(account)];
    public string PremiseKind(string code) => data.PremiseKinds.GetValueOrDefault(code, code);

    public IReadOnlyList<SelectListItem> CalculationMethodOptions => Options(data.CalculationMethods);
    public IReadOnlyList<SelectListItem> PaymentStatusOptions => Options(data.PaymentStatuses);
    public IReadOnlyList<SelectListItem> PremiseKindOptions => Options(data.PremiseKinds);
    public IReadOnlyList<SelectListItem> AccountStatusOptions => data.AccountStatuses
        .Select(x => new SelectListItem(x.Value, x.Key.ToLowerInvariant())).ToList();

    private static List<SelectListItem> Options(Dictionary<string, string> labels) =>
        labels.Select(x => new SelectListItem(x.Value, x.Key)).ToList();
}
