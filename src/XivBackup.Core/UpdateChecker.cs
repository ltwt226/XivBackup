using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace XivBackup.Core;

public sealed record UpdateRelease(Version Version, Uri ReleaseUrl, Uri? InstallerUrl, string? InstallerSha256 = null);
public sealed record UpdateDownloadProgress(long BytesReceived, long? TotalBytes);

public sealed class UpdateChecker(HttpClient client)
{
    static readonly Uri LatestRelease = new("https://api.github.com/repos/ltwt226/XivBackup/releases/latest");
    const string InstallerName = "XivBackup-Setup-win-x64.exe";

    public async Task<UpdateRelease?> CheckAsync(Version current, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, LatestRelease);
        request.Headers.UserAgent.ParseAdd("XivBackup");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        try
        {
            using var json = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !TryString(root, "tag_name", out var tag) ||
                !TryVersion(tag, out var version) || !TryUrl(root, "html_url", out var page) ||
                !root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException("The release information is invalid.");

            Uri? installer = null;
            string? installerDigest = null;
            foreach (var asset in assets.EnumerateArray())
            {
                if (asset.ValueKind != JsonValueKind.Object || !TryString(asset, "name", out var name) || name != InstallerName) continue;
                if (!TryUrl(asset, "browser_download_url", out var url))
                    throw new InvalidDataException("The installer information is invalid.");
                if (TryDigest(asset, out var digest)) { installer = url; installerDigest = digest; }
                break;
            }

            var normalized = new Version(current.Major, current.Minor, Math.Max(0, current.Build), Math.Max(0, current.Revision));
            return version > normalized ? new UpdateRelease(version, page!, installer, installerDigest) : null;
        }
        catch (JsonException ex) { throw new InvalidDataException("The release information is invalid.", ex); }
    }

    public async Task<string> DownloadInstallerAsync(UpdateRelease release, string directory,
        IProgress<UpdateDownloadProgress>? progress, CancellationToken cancellationToken)
    {
        if (release.InstallerUrl is null || release.InstallerSha256 is null)
            throw new InvalidOperationException("This release has no verified Windows installer.");
        using var request = new HttpRequestMessage(HttpMethod.Get, release.InstallerUrl);
        request.Headers.UserAgent.ParseAdd("XivBackup");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        long? total = response.Content.Headers.ContentLength;
        using var input = await response.Content.ReadAsStreamAsync(cancellationToken);
        Directory.CreateDirectory(directory);
        string destination = Path.Combine(directory, InstallerName), partial = destination + ".partial";
        bool created = false;
        try
        {
            await using (var output = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                created = true;
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer = new byte[81920];
                long received = 0;
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    int count = await input.ReadAsync(buffer, cancellationToken);
                    if (count == 0) break;
                    await output.WriteAsync(buffer.AsMemory(0, count), cancellationToken);
                    hash.AppendData(buffer, 0, count);
                    received += count;
                    progress?.Report(new(received, total));
                }
                if (received == 0 || (total.HasValue && received != total.Value))
                    throw new InvalidDataException("The installer download was incomplete.");
                var actual = Convert.ToHexStringLower(hash.GetHashAndReset());
                if (!actual.Equals(release.InstallerSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The installer digest did not match the expected SHA-256 value.");
            }
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(partial, destination);
            created = false;
            return destination;
        }
        finally
        {
            if (created) File.Delete(partial);
        }
    }

    static bool TryString(JsonElement element, string property, out string value)
    {
        value = "";
        if (!element.TryGetProperty(property, out var item) || item.ValueKind != JsonValueKind.String) return false;
        value = item.GetString() ?? "";
        return value.Length > 0;
    }

    static bool TryUrl(JsonElement element, string property, out Uri? url)
    {
        url = null;
        return TryString(element, property, out var value) && Uri.TryCreate(value, UriKind.Absolute, out url) && url.Scheme == Uri.UriSchemeHttps;
    }

    static bool TryDigest(JsonElement asset, out string digest)
    {
        digest = "";
        if (!asset.TryGetProperty("digest", out var value) || value.ValueKind != JsonValueKind.String) return false;
        var text = value.GetString() ?? "";
        const string prefix = "sha256:";
        if (!text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
        var hex = text[prefix.Length..];
        if (hex.Length != 64 || !hex.All(Uri.IsHexDigit)) return false;
        digest = hex.ToLowerInvariant();
        return true;
    }

    static bool TryVersion(string tag, out Version version)
    {
        version = new Version(0, 0, 0, 0);
        if (!tag.StartsWith('v')) return false;
        var parts = tag[1..].Split('.');
        if (parts.Length != 3 || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int major) ||
            !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int minor) ||
            !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int patch)) return false;
        version = new Version(major, minor, patch, 0);
        return true;
    }
}
