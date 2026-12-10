namespace Jellyfin.Plugin.Webhook.Destinations.Apprise;

/// <summary>
/// The format the Apprise message template is written in.
/// </summary>
public enum AppriseBodyFormat
{
    /// <summary>
    /// Plain text.
    /// </summary>
    Text = 0,

    /// <summary>
    /// Markdown.
    /// </summary>
    Markdown = 1,

    /// <summary>
    /// Html.
    /// </summary>
    Html = 2
}
