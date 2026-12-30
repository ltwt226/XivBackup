using System.Net;
using System.Security.Cryptography;
using System.Text;
using XivBackup.Core;

namespace XivBackup.Tests;

internal static class UpdateCheckerTests
{
    const string ReleaseDigest = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    const string Release = """
        {"tag_name":"v1.2.0","html_url":"https://github.com/ltwt226/XivBackup/releases/tag/v1.2.0",
         "assets":[{"name":"XivBackup-Setup-win-x64.exe","browser_download_url":"https://github.com/ltwt226/XivBackup/releases/download/v1.2.0/XivBackup-Setup-win-x64.exe","digest":"sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef"}]}
        """;

    public static async Task NewerReleaseAndVersionBoundaries()
    {
        using var client = Client(Release);
        var checker = new UpdateChecker(client);
        var release = await checker.CheckAsync(new Version(1, 1, 0, 0), default);
        Assert.Equal(new Version(1, 2, 0, 0), release!.Version);
        Assert.Equal("https://github.com/ltwt226/XivBackup/releases/tag/v1.2.0", release.ReleaseUrl.ToString());
        Assert.True(release.InstallerUrl is not null);
        Assert.Equal(ReleaseDigest, release.InstallerSha256);
        Assert.True(await checker.CheckAsync(new Version(1, 2, 0), default) is null);
        Assert.True(await checker.CheckAsync(new Version(1, 2, 0, 0), default) is null);
        Assert.True(await checker.CheckAsync(new Version(1, 2, 0, 1), default) is null);
    }

    public static async Task InstallerDigestIsParsedAndNormalized()
    {
        const string Digest = "0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF";
        string json = $$"""{"tag_name":"v2.0.0","html_url":"https://github.com/ltwt226/XivBackup/releases/tag/v2.0.0","assets":[{"name":"XivBackup-Setup-win-x64.exe","browser_download_url":"https://github.com/ltwt226/XivBackup/releases/download/v2.0.0/XivBackup-Setup-win-x64.exe","digest":"sha256:{{Digest}}"}]}""";
        using var client = Client(json);
        var release = await new UpdateChecker(client).CheckAsync(new Version(1, 0), default);
        Assert.True(release?.InstallerUrl is not null);
        Assert.Equal(Digest.ToLowerInvariant(), release!.InstallerSha256);
    }

    public static async Task MissingOrMalformedDigestOffersReleaseOnly()
    {
        string[] extras =
        [
            "", ",\"digest\":null", ",\"digest\":\"md5:abc\"", ",\"digest\":\"sha256:xyz\"",
            ",\"digest\":\"sha256:" + new string('a', 63) + "\"", ",\"digest\":123"
        ];
        foreach (var extra in extras)
        {
            string json = $$"""{"tag_name":"v2.0.0","html_url":"https://github.com/ltwt226/XivBackup/releases/tag/v2.0.0","assets":[{"name":"XivBackup-Setup-win-x64.exe","browser_download_url":"https://github.com/ltwt226/XivBackup/releases/download/v2.0.0/XivBackup-Setup-win-x64.exe"{{extra}}}]}""";
            using var client = Client(json);
            var release = await new UpdateChecker(client).CheckAsync(new Version(1, 0), default);
            Assert.True(release is not null);
            Assert.True(release!.ReleaseUrl is not null);
            Assert.True(release.InstallerUrl is null);
            Assert.True(release.InstallerSha256 is null);
        }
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

    public static async Task MalformedInstallerAssetIsAnError()
    {
        foreach (var asset in new[]
        {
            """{"name":"XivBackup-Setup-win-x64.exe"}""",
            """{"name":"XivBackup-Setup-win-x64.exe","browser_download_url":"not a URL"}"""
        })
        {
            using var client = Client("""{"tag_name":"v2.0.0","html_url":"https://github.com/ltwt226/XivBackup/releases/tag/v2.0.0","assets":[""" + asset + "]}");
            await Assert.ThrowsAsync<InvalidDataException>(() => new UpdateChecker(client).CheckAsync(new Version(1, 0), default));
        }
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

    static UpdateRelease DownloadRelease(bool hasInstaller = true, string? sha256 = null) => new(new Version(1, 2, 0),
        new Uri("https://github.com/ltwt226/XivBackup/releases/tag/v1.2.0"),
        hasInstaller ? new Uri("https://github.com/ltwt226/XivBackup/releases/download/v1.2.0/XivBackup-Setup-win-x64.exe") : null,
        hasInstaller ? sha256 ?? Convert.ToHexStringLower(SHA256.HashData([1, 2, 3])) : null);

    public static async Task DownloadCompletesAndReportsProgress()
    {
        using var temp = new TempDirectory();
        using var client = new HttpClient(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new StreamContent(new UnknownLengthStream([1, 2, 3])) }));
        var reports = new List<UpdateDownloadProgress>();
        var path = await new UpdateChecker(client).DownloadInstallerAsync(DownloadRelease(), temp.Path,
            new InlineProgress<UpdateDownloadProgress>(reports.Add), default);
        Assert.True(File.ReadAllBytes(path).SequenceEqual(new byte[] { 1, 2, 3 }));
        Assert.Equal(3L, reports.Last().BytesReceived);
        Assert.True(reports.Last().TotalBytes is null);
        Assert.Equal(1, Directory.GetFiles(temp.Path).Length);
    }

    public static async Task CanceledDownloadRemovesPartialFile()
    {
        using var temp = new TempDirectory();
        using var cancel = new CancellationTokenSource();
        using var client = new HttpClient(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new ByteArrayContent([1, 2, 3]) }));
        var progress = new InlineProgress<UpdateDownloadProgress>(_ => cancel.Cancel());
        await Assert.ThrowsAsync<OperationCanceledException>(() => new UpdateChecker(client)
            .DownloadInstallerAsync(DownloadRelease(), temp.Path, progress, cancel.Token));
        Assert.Equal(0, Directory.GetFiles(temp.Path).Length);
    }

    public static async Task DownloadFailuresPreserveExistingFiles()
    {
        using var temp = new TempDirectory();
        using var failed = Client("unavailable", HttpStatusCode.ServiceUnavailable);
        await Assert.ThrowsAsync<HttpRequestException>(() => new UpdateChecker(failed)
            .DownloadInstallerAsync(DownloadRelease(), temp.Path, null, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => new UpdateChecker(failed)
            .DownloadInstallerAsync(DownloadRelease(false), temp.Path, null, default));
        var existing = Path.Combine(temp.Path, "XivBackup-Setup-win-x64.exe");
        File.WriteAllText(existing, "keep");
        using var client = new HttpClient(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new ByteArrayContent([1, 2, 3]) }));
        await Assert.ThrowsAsync<IOException>(() => new UpdateChecker(client)
            .DownloadInstallerAsync(DownloadRelease(), temp.Path, null, default));
        Assert.Equal("keep", File.ReadAllText(existing));
        Assert.Equal(1, Directory.GetFiles(temp.Path).Length);
    }

    public static async Task DownloadRejectsDigestMismatch()
    {
        using var temp = new TempDirectory();
        using var client = new HttpClient(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new ByteArrayContent([1, 2, 3]) }));
        var wrong = Convert.ToHexStringLower(SHA256.HashData([4, 5, 6]));
        await Assert.ThrowsAsync<InvalidDataException>(() => new UpdateChecker(client)
            .DownloadInstallerAsync(DownloadRelease(sha256: wrong), temp.Path, null, default));
        Assert.Equal(0, Directory.GetFiles(temp.Path).Length);
    }

    public static async Task DownloadWithoutDigestIsRejected()
    {
        using var temp = new TempDirectory();
        using var client = new HttpClient(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new ByteArrayContent([1, 2, 3]) }));
        var release = DownloadRelease() with { InstallerSha256 = null };
        await Assert.ThrowsAsync<InvalidOperationException>(() => new UpdateChecker(client)
            .DownloadInstallerAsync(release, temp.Path, null, default));
        Assert.Equal(0, Directory.GetFiles(temp.Path).Length);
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

    sealed class InlineProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }

    sealed class UnknownLengthStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
    }
}
