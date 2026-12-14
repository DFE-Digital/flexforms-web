namespace GovUK.Dfe.FlexForms.Web.Constants;

/// <summary>
/// User-facing messages for failures that are not the user's fault and not a permission problem,
/// for example a request blocked by the Application Gateway / Front Door firewall in front of the API.
/// The error summary adds the request's error reference after these.
/// Avoid the words "token", "expired" and "unauthorized": the exception filters read those as a
/// sign-in failure (see <see cref="ApplicationAccessMessages.NotAuthorisedForTenant"/>).
/// </summary>
public static class ServiceErrorMessages
{
    public const string FileUploadFailed =
        "Your file could not be uploaded. Try again.";

    public const string FileDeleteFailed =
        "Your file could not be deleted. Try again.";

    public const string ChangesNotSaved =
        "Your changes could not be saved. Try again.";
}
