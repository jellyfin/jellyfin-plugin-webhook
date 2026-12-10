using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Moq;
using Moq.Protected;
using Xunit;

namespace Jellyfin.Plugin.Webhook.Destinations.Apprise.Tests;

public class AppriseClientTests
{
    private const string ServerUrl = "http://apprise:8000";

    private readonly Mock<HttpMessageHandler> _messageHandler;
    private readonly Mock<ILogger<AppriseClient>> _logger;
    private readonly AppriseClient _appriseClient;
    private HttpRequestMessage? _request;
    private string? _requestBody;
    private int _requestCount;
    private HttpStatusCode _statusCode = HttpStatusCode.OK;
    private string _responseBody = "{}";

    public AppriseClientTests()
    {
        _messageHandler = new Mock<HttpMessageHandler>();
        _messageHandler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .Returns<HttpRequestMessage, CancellationToken>(
                async (m, _) =>
                {
                    _request = m;
                    _requestBody = m.Content is null ? null : await m.Content.ReadAsStringAsync().ConfigureAwait(false);
                    _requestCount++;
                    return new HttpResponseMessage(_statusCode)
                    {
                        Content = new StringContent(_responseBody)
                    };
                });

        var http = new Mock<IHttpClientFactory>();
        http.Setup(x => x.CreateClient(It.IsAny<string>()))
            .Returns(() => new HttpClient(_messageHandler.Object));

        _logger = new Mock<ILogger<AppriseClient>>();
        _appriseClient = new AppriseClient(_logger.Object, http.Object);
    }

    [Fact]
    public async Task SendAsync_ConfigId_PostsToConfigIdPath()
    {
        await _appriseClient.SendAsync(CreateOption(configId: "jellyfin"), CreateData());

        Assert.Equal(1, _requestCount);
        Assert.Equal(HttpMethod.Post, _request!.Method);
        Assert.Equal(new Uri("http://apprise:8000/notify/jellyfin"), _request.RequestUri);
        Assert.Equal("application/json", Assert.Single(_request.Headers.Accept).MediaType);
        Assert.Equal("application/json", _request.Content!.Headers.ContentType!.MediaType);

        using var payload = JsonDocument.Parse(_requestBody!);
        Assert.Equal("Movie", payload.RootElement.GetProperty("body").GetString());
        Assert.Equal(string.Empty, payload.RootElement.GetProperty("title").GetString());
        Assert.Equal("info", payload.RootElement.GetProperty("type").GetString());
        Assert.Equal("text", payload.RootElement.GetProperty("format").GetString());
        Assert.False(payload.RootElement.TryGetProperty("tag", out _));
    }

    [Fact]
    public async Task SendAsync_Tags_SendsTag()
    {
        await _appriseClient.SendAsync(CreateOption(configId: "jellyfin", tags: " tv, movies admin "), CreateData());

        Assert.Equal(1, _requestCount);
        Assert.Equal(new Uri("http://apprise:8000/notify/jellyfin"), _request!.RequestUri);
        using var payload = JsonDocument.Parse(_requestBody!);
        Assert.Equal("tv, movies admin", payload.RootElement.GetProperty("tag").GetString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task SendAsync_BlankTags_NotifiesUntagged(string tags)
    {
        await _appriseClient.SendAsync(CreateOption(configId: "jellyfin", tags: tags), CreateData());

        Assert.Equal(1, _requestCount);
        Assert.Equal(new Uri("http://apprise:8000/notify/jellyfin"), _request!.RequestUri);
        using var payload = JsonDocument.Parse(_requestBody!);
        Assert.False(payload.RootElement.TryGetProperty("tag", out _));
    }

    [Fact]
    public async Task SendAsync_TagsWithoutConfigId_DoesNotSendTag()
    {
        await _appriseClient.SendAsync(CreateOption(tags: "tv"), CreateData());

        Assert.Equal(new Uri("http://apprise:8000/notify/"), _request!.RequestUri);
        using var payload = JsonDocument.Parse(_requestBody!);
        Assert.False(payload.RootElement.TryGetProperty("tag", out _));
    }

    [Fact]
    public async Task SendAsync_NoConfigId_PostsToStatelessPath()
    {
        await _appriseClient.SendAsync(CreateOption(), CreateData());

        Assert.Equal(1, _requestCount);
        Assert.Equal(new Uri("http://apprise:8000/notify/"), _request!.RequestUri);
    }

    [Theory]
    [InlineData("http://apprise:8000/", "http://apprise:8000/notify/jellyfin")]
    [InlineData(" https://apprise.example.com ", "https://apprise.example.com/notify/jellyfin")]
    [InlineData("https://example.com/apprise", "https://example.com/apprise/notify/jellyfin")]
    [InlineData("https://example.com/apprise/?ignored=1#fragment", "https://example.com/apprise/notify/jellyfin")]
    public async Task SendAsync_ServerUrl_KeepsBasePath(string serverUrl, string expected)
    {
        await _appriseClient.SendAsync(CreateOption(serverUrl: serverUrl, configId: "jellyfin"), CreateData());

        Assert.Equal(new Uri(expected), _request!.RequestUri);
    }

    [Theory]
    [InlineData("jellyfin", "jellyfin")]
    [InlineData(" jellyfin_tv-2 ", "jellyfin_tv-2")]
    [InlineData("été", "été")]
    public async Task SendAsync_ValidConfigId_IsSent(string configId, string expected)
    {
        await _appriseClient.SendAsync(CreateOption(configId: configId), CreateData());

        Assert.Equal(new Uri("http://apprise:8000/notify/" + expected), _request!.RequestUri);
    }

    [Fact]
    public async Task SendAsync_LongestConfigId_IsSent()
    {
        var configId = new string('a', 128);

        await _appriseClient.SendAsync(CreateOption(configId: configId), CreateData());

        Assert.Equal("/notify/" + configId, _request!.RequestUri!.AbsolutePath);
    }

    [Theory]
    [InlineData("my key")]
    [InlineData("a/../b")]
    [InlineData("tv.movies")]
    [InlineData("tv?tag=all")]
    [InlineData("bad\r\nX-Injected: yes")]
    public async Task SendAsync_InvalidConfigId_DoesNotSend(string configId)
    {
        await _appriseClient.SendAsync(CreateOption(configId: configId), CreateData());

        Assert.Equal(0, _requestCount);
        VerifyWarning(Times.Once());
    }

    [Fact]
    public async Task SendAsync_TooLongConfigId_DoesNotSend()
    {
        await _appriseClient.SendAsync(CreateOption(configId: new string('a', 129)), CreateData());

        Assert.Equal(0, _requestCount);
        VerifyWarning(Times.Once());
    }

    [Theory]
    [InlineData("user", "pass")]
    [InlineData("user", null)]
    [InlineData(null, "pass")]
    [InlineData("üser", "p:ss")]
    public async Task SendAsync_Credentials_SendsBasicAuth(string? username, string? password)
    {
        await _appriseClient.SendAsync(CreateOption(username: username, password: password), CreateData());

        var authorization = _request!.Headers.Authorization!;
        Assert.Equal("Basic", authorization.Scheme);
        Assert.Equal($"{username}:{password}", Encoding.UTF8.GetString(Convert.FromBase64String(authorization.Parameter!)));
    }

    [Fact]
    public async Task SendAsync_NoCredentials_SendsNoAuth()
    {
        await _appriseClient.SendAsync(CreateOption(username: string.Empty, password: string.Empty), CreateData());

        Assert.Null(_request!.Headers.Authorization);
    }

    [Theory]
    [InlineData(NotificationType.AuthenticationFailure, "failure")]
    [InlineData(NotificationType.PluginInstallationFailed, "failure")]
    [InlineData(NotificationType.SubtitleDownloadFailure, "failure")]
    [InlineData(NotificationType.UserLockedOut, "failure")]
    [InlineData(NotificationType.PendingRestart, "warning")]
    [InlineData(NotificationType.PluginInstallationCancelled, "warning")]
    [InlineData(NotificationType.ItemAdded, "info")]
    [InlineData(NotificationType.PlaybackStart, "info")]
    [InlineData(NotificationType.None, "info")]
    public async Task SendAsync_NotificationType_SendsAppriseType(NotificationType notificationType, string expected)
    {
        await _appriseClient.SendAsync(CreateOption(), CreateData(notificationType));

        using var payload = JsonDocument.Parse(_requestBody!);
        Assert.Equal(expected, payload.RootElement.GetProperty("type").GetString());
    }

    [Fact]
    public async Task SendAsync_UnknownNotificationType_SendsInfo()
    {
        var data = CreateData();
        data[nameof(NotificationType)] = "SomethingNew";

        await _appriseClient.SendAsync(CreateOption(), data);

        using var payload = JsonDocument.Parse(_requestBody!);
        Assert.Equal("info", payload.RootElement.GetProperty("type").GetString());
    }

    [Fact]
    public async Task SendAsync_TitleTemplate_SendsTitle()
    {
        var option = CreateOption();
        option.TitleTemplate = Base64("{{{Name}}} \"added\"\n<{{ServerName}}>");

        await _appriseClient.SendAsync(option, CreateData());
        await _appriseClient.SendAsync(option, CreateData());

        Assert.Equal(2, _requestCount);
        using var payload = JsonDocument.Parse(_requestBody!);
        Assert.Equal("Movie \"added\"\n<Home>", payload.RootElement.GetProperty("title").GetString());
    }

    [Theory]
    [InlineData(AppriseBodyFormat.Text, "text")]
    [InlineData(AppriseBodyFormat.Markdown, "markdown")]
    [InlineData(AppriseBodyFormat.Html, "html")]
    public async Task SendAsync_BodyFormat_SendsAppriseFormat(AppriseBodyFormat bodyFormat, string expected)
    {
        var option = CreateOption();
        option.BodyFormat = bodyFormat;

        await _appriseClient.SendAsync(option, CreateData());

        using var payload = JsonDocument.Parse(_requestBody!);
        Assert.Equal(expected, payload.RootElement.GetProperty("format").GetString());
    }

    [Fact]
    public async Task SendAsync_DefaultBodyFormat_SendsText()
    {
        await _appriseClient.SendAsync(CreateOption(), CreateData());

        using var payload = JsonDocument.Parse(_requestBody!);
        Assert.Equal("text", payload.RootElement.GetProperty("format").GetString());
    }

    [Fact]
    public async Task SendAsync_HtmlTemplate_IsSentUnchanged()
    {
        var option = CreateOption();
        option.Template = Base64("<b>{{{Name}}}</b> & <i>{{ServerName}}</i>");
        option.BodyFormat = AppriseBodyFormat.Html;

        await _appriseClient.SendAsync(option, CreateData());

        using var payload = JsonDocument.Parse(_requestBody!);
        Assert.Equal("<b>Movie</b> & <i>Home</i>", payload.RootElement.GetProperty("body").GetString());
    }

    [Fact]
    public async Task SendAsync_EscapedQuotes_AreRestored()
    {
        var option = CreateOption();
        option.TitleTemplate = Base64("{{{Name}}}");
        option.Template = Base64("{{{Overview}}}");
        var data = CreateData();
        data["Name"] = "The \\\"Best\\\" Movie";
        data["Overview"] = "A path C:\\\\\"Movies\\\" and \\\"quotes\\\"";

        await _appriseClient.SendAsync(option, data);

        using var payload = JsonDocument.Parse(_requestBody!);
        Assert.Equal("The \"Best\" Movie", payload.RootElement.GetProperty("title").GetString());
        Assert.Equal("A path C:\\\"Movies\" and \"quotes\"", payload.RootElement.GetProperty("body").GetString());
        Assert.Equal("The \\\"Best\\\" Movie", data["Name"]);
    }

    [Fact]
    public async Task SendAsync_TemplateNames_IgnoreCase()
    {
        var option = CreateOption();
        option.TitleTemplate = Base64("{{{servername}}}");
        option.Template = Base64("{{{NAME}}}");
        var data = new Dictionary<string, object>(CreateData(), StringComparer.OrdinalIgnoreCase);

        await _appriseClient.SendAsync(option, data);

        using var payload = JsonDocument.Parse(_requestBody!);
        Assert.Equal("Home", payload.RootElement.GetProperty("title").GetString());
        Assert.Equal("Movie", payload.RootElement.GetProperty("body").GetString());
    }

    [Fact]
    public async Task SendAsync_NumberValue_IsSent()
    {
        var option = CreateOption();
        option.Template = Base64("{{{Name}}} ({{Year}})");
        var data = CreateData();
        data["Year"] = 2024;

        await _appriseClient.SendAsync(option, data);

        using var payload = JsonDocument.Parse(_requestBody!);
        Assert.Equal("Movie (2024)", payload.RootElement.GetProperty("body").GetString());
    }

    [Fact]
    public async Task SendAsync_SendAllProperties_SendsJsonBody()
    {
        var option = CreateOption();
        option.SendAllProperties = true;

        await _appriseClient.SendAsync(option, CreateData());

        using var payload = JsonDocument.Parse(_requestBody!);
        using var body = JsonDocument.Parse(payload.RootElement.GetProperty("body").GetString()!);
        Assert.Equal("Movie", body.RootElement.GetProperty("Name").GetString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("apprise:8000")]
    [InlineData("apprise")]
    [InlineData("/notify")]
    [InlineData("ftp://apprise")]
    [InlineData("file:///etc/passwd")]
    public async Task SendAsync_InvalidServerUrl_DoesNotSend(string? serverUrl)
    {
        await _appriseClient.SendAsync(CreateOption(serverUrl: serverUrl), CreateData());

        Assert.Equal(0, _requestCount);
        VerifyWarning(Times.Once());
    }

    [Fact]
    public async Task SendAsync_UserFiltered_DoesNotSend()
    {
        var option = CreateOption();
        option.UserFilter = new[] { Guid.NewGuid() };
        var data = CreateData();
        data["UserId"] = Guid.NewGuid();

        await _appriseClient.SendAsync(option, data);

        Assert.Equal(0, _requestCount);
    }

    [Fact]
    public async Task SendAsync_SkipEmptyMessageBody_DoesNotSend()
    {
        var option = CreateOption();
        option.Template = Base64("   ");
        option.SkipEmptyMessageBody = true;

        await _appriseClient.SendAsync(option, CreateData());

        Assert.Equal(0, _requestCount);
    }

    [Fact]
    public async Task SendAsync_Success_LogsNoWarning()
    {
        await _appriseClient.SendAsync(CreateOption(), CreateData());

        Assert.Equal(1, _requestCount);
        VerifyWarning(Times.Never());
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.FailedDependency)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task SendAsync_ErrorResponse_LogsWarningWithoutSecrets(HttpStatusCode statusCode)
    {
        _statusCode = statusCode;
        _responseBody = "{\"error\": \"Apprise said no\"}";

        await _appriseClient.SendAsync(CreateOption(configId: "private-config", password: "hunter2"), CreateData());

        _logger.Verify(
            x => x.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, _) => v.ToString()!.Contains("Apprise said no", StringComparison.Ordinal)
                    && !v.ToString()!.Contains("private-config", StringComparison.Ordinal)
                    && !v.ToString()!.Contains("hunter2", StringComparison.Ordinal)),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once());
    }

    [Fact]
    public async Task SendAsync_LongErrorResponse_IsShortened()
    {
        _statusCode = HttpStatusCode.NotFound;
        _responseBody = "<html>" + new string('x', 1000) + "</html>";

        await _appriseClient.SendAsync(CreateOption(), CreateData());

        _logger.Verify(
            x => x.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, _) => v.ToString()!.Contains("<html>" + new string('x', 494) + "...", StringComparison.Ordinal)
                    && !v.ToString()!.Contains("</html>", StringComparison.Ordinal)),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once());
    }

    [Fact]
    public async Task SendAsync_ConnectionError_DoesNotThrow()
    {
        SetupHandlerException(new HttpRequestException("Connection refused"));

        await _appriseClient.SendAsync(CreateOption(), CreateData());

        VerifyWarning(Times.Once());
    }

    [Fact]
    public async Task SendAsync_Timeout_DoesNotThrow()
    {
        SetupHandlerException(new TaskCanceledException("Timed out"));

        await _appriseClient.SendAsync(CreateOption(), CreateData());

        VerifyWarning(Times.Once());
    }

    [Fact]
    public async Task SendAsync_InvalidTitleTemplate_DoesNotThrow()
    {
        var option = CreateOption();
        option.TitleTemplate = "not base64!";

        await _appriseClient.SendAsync(option, CreateData());

        Assert.Equal(0, _requestCount);
        VerifyWarning(Times.Once());
    }

    private static string Base64(string value)
    {
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(value));
    }

    private static AppriseOption CreateOption(
        string? serverUrl = ServerUrl,
        string? configId = null,
        string? tags = null,
        string? username = null,
        string? password = null)
    {
        return new AppriseOption
        {
            WebhookUri = serverUrl,
            ConfigId = configId,
            Tags = tags,
            Username = username,
            Password = password,
            Template = Base64("{{{Name}}}")
        };
    }

    private static Dictionary<string, object> CreateData(NotificationType notificationType = NotificationType.ItemAdded)
    {
        return new Dictionary<string, object>
        {
            [nameof(NotificationType)] = notificationType.ToString(),
            ["Name"] = "Movie",
            ["ServerName"] = "Home"
        };
    }

    private void SetupHandlerException(Exception exception)
    {
        _messageHandler.Protected()
            .Setup<Task<HttpResponseMessage>>("SendAsync", ItExpr.IsAny<HttpRequestMessage>(), ItExpr.IsAny<CancellationToken>())
            .ThrowsAsync(exception);
    }

    private void VerifyWarning(Times times)
    {
        _logger.Verify(
            x => x.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            times);
    }
}
