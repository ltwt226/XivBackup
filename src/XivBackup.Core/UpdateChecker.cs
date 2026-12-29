using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;

namespace XivBackup.Core;

public sealed record UpdateRelease(Version Version, Uri ReleaseUrl, Uri? InstallerUrl);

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
            foreach (var asset in assets.EnumerateArray())
                if (asset.ValueKind == JsonValueKind.Object && TryString(asset, "name", out var name) && name == InstallerName &&
                    TryUrl(asset, "browser_download_url", out var url)) { installer = url; break; }

            var normalized = new Version(current.Major, current.Minor, Math.Max(0, current.Build), Math.Max(0, current.Revision));
            return version > normalized ? new UpdateRelease(version, page!, installer) : null;
        }
        catch (JsonException ex) { throw new InvalidDataException("The release information is invalid.", ex); }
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
