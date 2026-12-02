using easy_blazor_bulma.Components.Errors;
using Microsoft.AspNetCore.Components;

namespace easy_blazor_bulma;

/// <summary>
/// Displays an error message detailing a 400 Bad Request response code.
/// </summary>
/// <remarks>
/// <see href="https://developer.mozilla.org/en-US/docs/Web/HTTP/Status">Mozilla Reference</see>
/// </remarks>
public partial class _400 : HttpErrorBase
{
    /// <inheritdoc/>
    [Parameter]
    public override string? Icon { get; set; } = "warning_amber";

    /// <inheritdoc/>
    [Parameter]
    public override string Title { get; set; } = "Bad Request";

    /// <inheritdoc/>
    [Parameter]
    public override BulmaColors Color { get; set; } = BulmaColors.Yellow;

    /// <inheritdoc/>
    [Parameter]
    public override string? Message { get; set; } = "The server returned an error on your request.\n" +
        "Contact support for additional help.";
}
