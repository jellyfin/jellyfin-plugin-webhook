using System.IO;
using System.Text.Json;
using System.Xml.Serialization;
using Jellyfin.Extensions.Json;
using Jellyfin.Plugin.Webhook.Configuration;
using Xunit;

namespace Jellyfin.Plugin.Webhook.Destinations.Apprise.Tests;

public class AppriseOptionTests
{
    [Fact]
    public void Deserialize_DashboardJson_Success()
    {
        const string Json = """
            {
                "WebhookUri": "http://apprise:8000",
                "ConfigId": "jellyfin",
                "Tags": "tv",
                "Username": "user",
                "Password": "pass",
                "TitleTemplate": "e3tOYW1lfX0=",
                "BodyFormat": "Markdown"
            }
            """;

        var option = JsonSerializer.Deserialize<AppriseOption>(Json, JsonDefaults.Options)!;

        Assert.Equal("http://apprise:8000", option.WebhookUri);
        Assert.Equal("jellyfin", option.ConfigId);
        Assert.Equal("tv", option.Tags);
        Assert.Equal("user", option.Username);
        Assert.Equal("pass", option.Password);
        Assert.Equal("e3tOYW1lfX0=", option.TitleTemplate);
        Assert.Equal(AppriseBodyFormat.Markdown, option.BodyFormat);
    }

    [Fact]
    public void Deserialize_ConfigurationWithoutApprise_HasNoAppriseOptions()
    {
        const string Xml = """
            <?xml version="1.0" encoding="utf-8"?>
            <PluginConfiguration xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xmlns:xsd="http://www.w3.org/2001/XMLSchema">
              <ServerUrl>http://jellyfin:8096</ServerUrl>
            </PluginConfiguration>
            """;

        using var reader = new StringReader(Xml);
        var configuration = (PluginConfiguration)new XmlSerializer(typeof(PluginConfiguration)).Deserialize(reader)!;

        Assert.NotNull(configuration.AppriseOptions);
        Assert.Empty(configuration.AppriseOptions);
    }

    [Fact]
    public void Deserialize_OptionWithoutBodyFormat_UsesText()
    {
        var option = JsonSerializer.Deserialize<AppriseOption>("{}", JsonDefaults.Options)!;

        Assert.Equal(AppriseBodyFormat.Text, option.BodyFormat);
    }

    [Fact]
    public void Serialize_Configuration_RoundTrips()
    {
        var configuration = new PluginConfiguration
        {
            AppriseOptions = new[]
            {
                new AppriseOption
                {
                    WebhookUri = "http://apprise:8000",
                    ConfigId = "jellyfin",
                    Tags = "tv, movies",
                    BodyFormat = AppriseBodyFormat.Html,
                    NotificationTypes = new[] { NotificationType.ItemAdded }
                }
            }
        };

        var serializer = new XmlSerializer(typeof(PluginConfiguration));
        using var writer = new StringWriter();
        serializer.Serialize(writer, configuration);
        using var reader = new StringReader(writer.ToString());
        var result = (PluginConfiguration)serializer.Deserialize(reader)!;

        var option = Assert.Single(result.AppriseOptions);
        Assert.Equal("http://apprise:8000", option.WebhookUri);
        Assert.Equal("jellyfin", option.ConfigId);
        Assert.Equal("tv, movies", option.Tags);
        Assert.Equal(AppriseBodyFormat.Html, option.BodyFormat);
        Assert.Equal(NotificationType.ItemAdded, Assert.Single(option.NotificationTypes));
    }
}
