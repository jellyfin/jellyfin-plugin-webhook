using System;
using HandlebarsDotNet;
using Jellyfin.Plugin.Webhook.Helpers;

namespace Jellyfin.Plugin.Webhook.Destinations.Apprise;

/// <summary>
/// Apprise specific options.
/// </summary>
public class AppriseOption : BaseOption
{
    private HandlebarsTemplate<object, string>? _compiledTitleTemplate;

    /// <summary>
    /// Gets or sets the Apprise configuration id.
    /// </summary>
    public string? ConfigId { get; set; }

    /// <summary>
    /// Gets or sets the tags to notify.
    /// </summary>
    public string? Tags { get; set; }

    /// <summary>
    /// Gets or sets the Apprise urls to notify.
    /// </summary>
    public string[] Urls { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Gets or sets the username.
    /// </summary>
    public string? Username { get; set; }

    /// <summary>
    /// Gets or sets the password.
    /// </summary>
    public string? Password { get; set; }

    /// <summary>
    /// Gets or sets the title template.
    /// </summary>
    public string TitleTemplate { get; set; } = string.Empty;

    /// <summary>
    /// Gets the compiled handlebars title template.
    /// </summary>
    /// <returns>The compiled handlebars title template.</returns>
    public HandlebarsTemplate<object, string> GetCompiledTitleTemplate()
    {
        return _compiledTitleTemplate ??= Handlebars.Compile(HandlebarsFunctionHelpers.Base64Decode(TitleTemplate));
    }
}
