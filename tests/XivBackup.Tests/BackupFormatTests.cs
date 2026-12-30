using System.IO.Compression;
using System.Text;
using System.Text.Json;
using XivBackup.Core;

namespace XivBackup.Tests;

internal static class BackupFormatTests
{
    public static Task ManifestRendersSortedAndParses()
    {
        var json = ChecksumManifest.Render([
            new("b.txt", 3, "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"),
            new("a.txt", 1, "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("SHA-256", root.GetProperty("algorithm").GetString());
        Assert.Equal("a.txt", root.GetProperty("entries")[0].GetProperty("name").GetString());
        Assert.Equal("b.txt", root.GetProperty("entries")[1].GetProperty("name").GetString());
        Assert.True(ChecksumManifest.TryParse(json, out var parsed, out _));
        Assert.Equal(2, parsed.Count);
        Assert.True(!ChecksumManifest.TryParse("""{"schemaVersion":2,"algorithm":"SHA-256","entries":[]}""", out _, out _));
        Assert.True(!ChecksumManifest.TryParse("""{"schemaVersion":1,"algorithm":"MD5","entries":[]}""", out _, out _));
        Assert.True(!ChecksumManifest.TryParse("""{"schemaVersion":1,"algorithm":"SHA-256","entries":[{"name":"x","length":1,"sha256":"zz"}]}""", out _, out _));
        Assert.True(!ChecksumManifest.TryParse("""{"schemaVersion":1,"algorithm":"SHA-256","entries":[{"name":"x","length":1,"sha256":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"},{"name":"x","length":2,"sha256":"bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb"}]}""", out _, out _));
        return Task.CompletedTask;
    }

    public static async Task WriterAddsVerifiedChecksumManifest()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Path, "out.zip");
        var report = "report text";
        var result = await new VerifiedZipWriter().WriteAsync(path, [
            new("RESTORE.md", Content: Encoding.UTF8.GetBytes("restore"), Required: true),
            new("data/a.txt", Content: [1, 2, 3], Required: true)
        ], _ => report, default);
        Assert.Equal("RESTORE.md|data/a.txt", string.Join("|", result.Summary.EntryNames.OrderBy(n => n, StringComparer.Ordinal)));
        using var zip = ZipFile.OpenRead(path);
        string[] names = zip.Entries.Select(e => e.FullName).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        Assert.Equal("RESTORE.md|data/a.txt|manifest/backup-report.txt|manifest/checksums.json", string.Join("|", names));
        using var reader = new StreamReader(zip.GetEntry("manifest/checksums.json")!.Open());
        Assert.True(ChecksumManifest.TryParse(await reader.ReadToEndAsync(), out var entries, out _));
        Assert.Equal("RESTORE.md|data/a.txt|manifest/backup-report.txt",
            string.Join("|", entries.Select(e => e.Name).OrderBy(n => n, StringComparer.Ordinal)));
        foreach (var entry in entries)
        {
            var zipEntry = zip.GetEntry(entry.Name)!;
            using var stream = zipEntry.Open();
            Assert.Equal(zipEntry.Length, entry.Length);
            Assert.Equal(await ZipHashing.Sha256Async(stream, default), entry.Sha256);
        }
        await Assert.ThrowsAsync<IOException>(() => new VerifiedZipWriter().WriteAsync(
            Path.Combine(temp.Path, "dupe.zip"), [new("manifest/checksums.json", Content: [1])], _ => "r", default));
    }
}
