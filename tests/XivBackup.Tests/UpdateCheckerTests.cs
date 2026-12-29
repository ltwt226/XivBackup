using System.Net;
using System.Text;
using XivBackup.Core;

namespace XivBackup.Tests;

internal static class UpdateCheckerTests
{
    const string Release = """
        {"tag_name":"v1.2.0","html_url":"https://github.com/ltwt226/XivBackup/releases/tag/v1.2.0",
         "assets":[{"name":"XivBackup-Setup-win-x64.exe","browser_download_url":"https://github.com/ltwt226/XivBackup/releases/download/v1.2.0/XivBackup-Setup-win-x64.exe"}]}
        """;

    public static async Task NewerReleaseAndVersionBoundaries()
    {
        using var client = Client(Release);
        var checker = new UpdateChecker(client);
        var release = await checker.CheckAsync(new Version(1, 1, 0, 0), default);
        Assert.Equal(new Version(1, 2, 0, 0), release!.Version);
        Assert.Equal("https://github.com/ltwt226/XivBackup/releases/tag/v1.2.0", release.ReleaseUrl.ToString());
        Assert.True(release.InstallerUrl is not null);
        Assert.True(await checker.CheckAsync(new Version(1, 2, 0), default) is null);
        Assert.True(await checker.CheckAsync(new Version(1, 2, 0, 0), default) is null);
        Assert.True(await checker.CheckAsync(new Version(1, 2, 0, 1), default) is null);
    }

    public static async Task MissingInstallerStillOffersRelease()
    {
        using var client = Client("""{"tag_name":"v2.0.0","html_url":"https://github.com/ltwt226/XivBackup/releases/tag/v2.0.0","assets":[]}""");
        var release = await new UpdateChecker(client).CheckAsync(new Version(1, 0), default);
        Assert.Equal(new Version(2, 0, 0, 0), release!.Version);
        Assert.True(release.InstallerUrl is null);
    }

    public static async Task InvalidReleaseAndHttpFailureAreErrors()
    {
        foreach (var json in new[] { "not json", "{}", """{"tag_name":"v1.2.0-beta","html_url":"https://github.com/ltwt226/XivBackup/releases","assets":[]}""" })
        {
            using var client = Client(json);
            await Assert.ThrowsAsync<InvalidDataException>(() => new UpdateChecker(client).CheckAsync(new Version(1, 0), default));
        }
        using var failed = Client("unavailable", HttpStatusCode.ServiceUnavailable);
        await Assert.ThrowsAsync<HttpRequestException>(() => new UpdateChecker(failed).CheckAsync(new Version(1, 0), default));
    }

    public static async Task RequestIdentifiesApp()
    {
        string? userAgent = null;
        using var client = new HttpClient(new StubHandler(request =>
        {
            userAgent = request.Headers.UserAgent.ToString();
            Assert.Equal("https://api.github.com/repos/ltwt226/XivBackup/releases/latest", request.RequestUri!.ToString());
            return Response(Release);
        }));
        await new UpdateChecker(client).CheckAsync(new Version(1, 0), default);
        Assert.True(userAgent?.Contains("XivBackup", StringComparison.Ordinal) == true);
    }

    static HttpClient Client(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(new StubHandler(_ => Response(json, status)));

    static HttpResponseMessage Response(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }
}
