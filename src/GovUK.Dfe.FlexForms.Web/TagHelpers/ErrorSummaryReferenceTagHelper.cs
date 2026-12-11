using System.Text.Encodings.Web;
using GovUK.Dfe.FlexForms.Web.Telemetry;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace GovUK.Dfe.FlexForms.Web.TagHelpers;

/// <summary>
/// Adds "quote error reference 123456" to every GOV.UK error summary
/// (<c>&lt;div class="govuk-error-summary"&gt;</c> and <c>&lt;govuk-error-summary&gt;</c>) rendered
/// on a request that has an <see cref="ErrorReference"/>. A summary that only lists the user's own
/// input mistakes has no reference, so nothing is added. This is how inline errors from any page get
/// a reference without each view having to show one.
/// </summary>
[HtmlTargetElement("div", Attributes = "[class=govuk-error-summary]")]
[HtmlTargetElement("govuk-error-summary")]
public sealed class ErrorSummaryReferenceTagHelper : TagHelper
{
    /// <summary>Run after GovUk.Frontend.AspNetCore's ErrorSummaryTagHelper so its rendered output can be augmented.</summary>
    public override int Order => int.MaxValue;

    [ViewContext]
    [HtmlAttributeNotBound]
    public ViewContext ViewContext { get; set; } = default!;

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        var reference = ErrorReference.Get(ViewContext.HttpContext);
        if (reference is null)
            return;

        if (string.Equals(context.TagName, "govuk-error-summary", StringComparison.OrdinalIgnoreCase))
        {
            // GovUk.Frontend.AspNetCore replaces <govuk-error-summary> with a <div class="govuk-error-summary">
            // inside output.Content (with output.TagName = null), or suppresses output when there are no items.
            if (!output.IsContentModified)
                return;

            var html = output.Content.GetContent();
            var closingDiv = html.LastIndexOf("</div>", StringComparison.OrdinalIgnoreCase);
            if (closingDiv < 0)
                return;

            output.Content.SetHtmlContent(html.Insert(closingDiv, Render(reference)));
            return;
        }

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
