using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace OsbbBilling.Web.TagHelpers;

[HtmlTargetElement("input", Attributes = "asp-for")]
[HtmlTargetElement("select", Attributes = "asp-for")]
[HtmlTargetElement("textarea", Attributes = "asp-for")]
public class FormFieldTagHelper : TagHelper
{
    public override int Order => 1000;
    [HtmlAttributeName("asp-for")]
    public ModelExpression For { get; set; } = null!;
    [ViewContext, HtmlAttributeNotBound]
    public ViewContext ViewContext { get; set; } = null!;

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        var type = output.Attributes["type"]?.Value?.ToString();
        if (type is "hidden" or "checkbox" or "radio") return;
        if (For.Metadata.IsRequired) output.Attributes.SetAttribute("required", "required");
        var name = ViewContext.ViewData.TemplateInfo.GetFullHtmlFieldName(For.Name);
        if (ViewContext.ViewData.ModelState.TryGetValue(name, out var state) && state.Errors.Count > 0)
            output.Attributes.SetAttribute("aria-invalid", "true");
        if (type == "number")
        {
            var range = For.Metadata.ValidatorMetadata.OfType<RangeAttribute>().FirstOrDefault();
            if (range is not null)
            {
                if (!output.Attributes.ContainsName("min"))
                    output.Attributes.SetAttribute("min", Convert.ToString(range.Minimum, CultureInfo.InvariantCulture));
                if (!output.Attributes.ContainsName("max"))
                    output.Attributes.SetAttribute("max", Convert.ToString(range.Maximum, CultureInfo.InvariantCulture));
            }
        }
        if (output.Attributes.ContainsName("data-month-start"))
            output.PostElement.AppendHtml("<noscript><p class=\"form-text\">Укажіть перше число потрібного місяця.</p></noscript>");
    }
}
