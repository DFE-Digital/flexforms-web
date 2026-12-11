using System.Text.Encodings.Web;
using GovUK.Dfe.FlexForms.Web.Telemetry;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace GovUK.Dfe.FlexForms.Web.TagHelpers;

/// <summary>
/// Adds "quote error reference 123456" to every GOV.UK error summary
/// (<c>&lt;div class="govuk-error-summary"&gt;</c>) rendered on a request that has an
/// <see cref="ErrorReference"/>. A summary that only lists the user's own input mistakes has no
/// reference, so nothing is added. This is how inline errors from any page get a reference without
/// each view having to show one.
/// </summary>
[HtmlTargetElement("div", Attributes = "[class=govuk-error-summary]")]
public sealed class ErrorSummaryReferenceTagHelper : TagHelper
{
    [ViewContext]
    [HtmlAttributeNotBound]
    public ViewContext ViewContext { get; set; } = default!;

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        var reference = ErrorReference.Get(ViewContext.HttpContext);
        if (reference is null)
            return;

        output.PostContent.AppendHtml(Render(reference));
    }

    internal static string Render(string reference)
    {
        var encoded = HtmlEncoder.Default.Encode(reference);
        return "<p class=\"govuk-body govuk-!-margin-top-4 govuk-!-margin-bottom-0\" data-error-reference=\"" + encoded + "\">"
               + "If the problem continues, contact the support team and quote error reference "
               + "<strong>" + encoded + "</strong>.</p>";
    }
}
