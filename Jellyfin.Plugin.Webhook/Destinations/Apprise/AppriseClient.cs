using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Mime;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using MediaBrowser.Common.Net;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Webhook.Destinations.Apprise;

/// <summary>
/// Client for the <see cref="AppriseOption"/>.
/// </summary>
public class AppriseClient : BaseClient, IWebhookClient<AppriseOption>
{
    // The header Apprise uses to check credentials against a configuration.
    private const string ConfigIdHeader = "X-Apprise-Config-ID";

    // The longest config id Apprise accepts.
    private const int ConfigIdMaxLength = 128;

    // The most characters of an error response to write to the log.
    private const int MaxLoggedResponseLength = 500;

    private readonly ILogger<AppriseClient> _logger;
    private readonly IHttpClientFactory _httpClientFactory;

    /// <summary>
    /// Initializes a new instance of the <see cref="AppriseClient"/> class.
    /// </summary>
    /// <param name="logger">Instance of the <see cref="ILogger{AppriseClient}"/> interface.</param>
    /// <param name="httpClientFactory">Instance of the <see cref="IHttpClientFactory"/>.</param>
    public AppriseClient(ILogger<AppriseClient> logger, IHttpClientFactory httpClientFactory)
    {
        _logger = logger;
        _httpClientFactory = httpClientFactory;
    }

    /// <inheritdoc />
    public async Task SendAsync(AppriseOption option, Dictionary<string, object> data)
    {
        try
        {
            if (!Uri.TryCreate(option.WebhookUri?.Trim(), UriKind.Absolute, out var serverUri)
                || (serverUri.Scheme != Uri.UriSchemeHttp && serverUri.Scheme != Uri.UriSchemeHttps))
            {
                _logger.LogWarning("The Apprise server url must start with http:// or https://");
                return;
            }

            var configId = option.ConfigId?.Trim();
            if (!string.IsNullOrEmpty(configId) && !IsValidConfigId(configId))
            {
                _logger.LogWarning("The Apprise config id can only contain letters (a-z), numbers, - and _ (up to {MaxLength} characters)", ConfigIdMaxLength);
                return;
            }

            if (!SendWebhook(_logger, option, data))
            {
                return;
            }

            // Quotes in the webhook data are escaped for templates that build json by hand.
            // The Apprise request is built here instead, so the quotes are put back.
            var messageData = data.ToDictionary(
                d => d.Key,
                d => d.Value is string value ? value.Replace("\\\"", "\"", StringComparison.Ordinal) : d.Value,
                data.Comparer);

            var body = option.GetMessageBody(messageData);
            if (!SendMessageBody(_logger, option, body))
            {
                return;
            }

            // The notification type is stored by name in the webhook data.
            var notificationType = Enum.TryParse(data[nameof(NotificationType)].ToString(), out NotificationType parsedType)
                ? parsedType
                : NotificationType.None;
            var urls = option.Urls
                .Where(u => !string.IsNullOrWhiteSpace(u))
                .Select(u => u.Trim())
                .ToArray();
            // Tags only apply to a saved configuration, so they need a config id.
            var tags = string.IsNullOrEmpty(configId) ? null : option.Tags?.Trim();
            var payload = new Dictionary<string, object>
            {
                ["title"] = option.GetCompiledTitleTemplate()(messageData),
                ["body"] = body,
                ["type"] = GetNotifyType(notificationType),
                ["format"] = "text"
            };

            _logger.LogDebug("SendAsync Body: {@Body}", body);

            // Apprise urls can't be tagged, so they are always sent without a tag.
            if (urls.Length is not 0)
            {
                var urlPayload = new Dictionary<string, object>(payload)
                {
                    ["urls"] = urls
                };
                await PostAsync(option, GetNotifyUri(serverUri, null), configId, urlPayload).ConfigureAwait(false);
            }

            // The saved configuration (or the server's default urls) is notified:
            // - when there are no Apprise urls. With no tags, its untagged services are notified.
            // - alongside the Apprise urls only when tags are set, so its untagged services are not notified too.
            if (urls.Length is 0 || !string.IsNullOrEmpty(tags))
            {
                if (!string.IsNullOrEmpty(tags))
                {
                    payload["tag"] = tags;
                }

                await PostAsync(option, GetNotifyUri(serverUri, configId), configId, payload).ConfigureAwait(false);
            }
        }
        catch (Exception e)
        {
            _logger.LogWarning(e, "Error sending notification");
        }
    }

    private async Task PostAsync(AppriseOption option, Uri uri, string? configId, Dictionary<string, object> payload)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, uri);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(MediaTypeNames.Application.Json));

        // The config id is also sent with Apprise urls, so a server that needs a login can check it.
        if (!string.IsNullOrEmpty(configId))
        {
            request.Headers.Add(ConfigIdHeader, configId);
        }

        if (!string.IsNullOrEmpty(option.Username) || !string.IsNullOrEmpty(option.Password))
        {
            var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{option.Username}:{option.Password}"));
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
        }

        request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, MediaTypeNames.Application.Json);
        using var response = await _httpClientFactory
            .CreateClient(NamedClient.Default)
            .SendAsync(request)
            .ConfigureAwait(false);

        // The request is not logged because Apprise urls can contain passwords and tokens.
        // The response is shortened so an html error page does not flood the log.
        if (!response.IsSuccessStatusCode)
        {
            var responseStr = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (responseStr.Length > MaxLoggedResponseLength)
            {
                responseStr = responseStr[..MaxLoggedResponseLength] + "...";
            }

            _logger.LogWarning("Apprise notification failed with response status code {StatusCode}: {Content}", response.StatusCode, responseStr);
        }
    }

    private static bool IsValidConfigId(string configId)
    {
        // Apprise only accepts letters, numbers, - and _ in a config id.
        // Only plain ascii is allowed because the id is also sent as a header.
        return configId.Length <= ConfigIdMaxLength
            && configId.All(c => char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_');
    }

    private static Uri GetNotifyUri(Uri serverUri, string? configId)
    {
        // A saved configuration is notified through its id.
        var path = string.IsNullOrEmpty(configId)
            ? "notify/"
            : "notify/" + configId;

        // Keep any base path (such as a reverse proxy sub folder) on the server url.
        var baseUrl = serverUri.GetLeftPart(UriPartial.Path);
        return new Uri(new Uri(baseUrl.EndsWith('/') ? baseUrl : baseUrl + "/"), path);
    }

    private static string GetNotifyType(NotificationType notificationType)
    {
        return notificationType switch
        {
            NotificationType.AuthenticationFailure
                or NotificationType.PluginInstallationFailed
                or NotificationType.SubtitleDownloadFailure
                or NotificationType.UserLockedOut => "failure",
            NotificationType.PendingRestart
                or NotificationType.PluginInstallationCancelled => "warning",
            _ => "info"
        };
    }
}
