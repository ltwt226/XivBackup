using System.Globalization;
using System.Text;

namespace XivBackup.Core;

public static partial class ManifestRenderer
{
    const string Styles = """
:root {
  color-scheme: light dark;
  --bg: #f7f7f5;
  --surface: #fff;
  --ink: #1f2328;
  --muted: #57606a;
  --line: #d0d7de;
  --header: #eef1f4;
  --stripe: #f4f6f8;
  --link: #0b5cad;
  --warning: #9a3412;
}
@media (prefers-color-scheme: dark) {
  :root {
    --bg: #16181c;
    --surface: #1f2329;
    --ink: #e6edf3;
    --muted: #9da7b3;
    --line: #3a414b;
    --header: #272c33;
    --stripe: #242931;
    --link: #7cb7ff;
    --warning: #ffb37a;
  }
}
* { box-sizing: border-box; }
body { margin: 0; padding: 2rem; background: var(--bg); color: var(--ink); font-family: system-ui, -apple-system, "Segoe UI", sans-serif; line-height: 1.45; }
main { max-width: 1500px; margin: 0 auto; }
h1 { margin: 0 0 1rem; font-size: 1.75rem; line-height: 1.2; }
h2 { margin: 2rem 0 0.5rem; font-size: 1.25rem; }
p { margin: 0.5rem 0 1rem; }
.summary { display: grid; grid-template-columns: repeat(auto-fit, minmax(13rem, 1fr)); gap: 0.75rem 1.5rem; margin: 0 0 1.5rem; padding: 1rem; background: var(--surface); border: 1px solid var(--line); border-radius: 0.5rem; }
.summary dt { color: var(--muted); font-size: 0.8rem; font-weight: 600; text-transform: uppercase; letter-spacing: 0.04em; }
.summary dd { margin: 0.15rem 0 0; font-weight: 600; overflow-wrap: anywhere; }
.table-wrap { overflow-x: auto; background: var(--surface); border: 1px solid var(--line); border-radius: 0.5rem; }
table { width: 100%; border-collapse: collapse; font-size: 0.925rem; }
.mods-table { min-width: 72rem; }
th, td { padding: 0.55rem 0.7rem; border-bottom: 1px solid var(--line); text-align: left; vertical-align: top; overflow-wrap: anywhere; }
thead th { background: var(--header); font-size: 0.8rem; letter-spacing: 0.02em; white-space: nowrap; }
tbody tr:nth-child(even) { background: var(--stripe); }
tbody tr:last-child td { border-bottom: 0; }
a { color: var(--link); text-underline-offset: 0.15em; }
a:hover { text-decoration-thickness: 2px; }
a:focus-visible { outline: 2px solid var(--link); outline-offset: 2px; }
.status-warning { color: var(--warning); font-weight: 600; }
@media print {
  body { padding: 0; background: #fff; color: #000; }
  .table-wrap { overflow: visible; border-color: #999; }
  .mods-table { min-width: 0; }
  thead { display: table-header-group; }
  tbody tr:nth-child(even) { background: transparent; }
}
""";

    static string Escape(string? value) => (value ?? "")
        .Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal)
        .Replace("\"", "&quot;", StringComparison.Ordinal)
        .Replace("'", "&#39;", StringComparison.Ordinal);

    static string Text(string? value) => Escape(value)
        .Replace("\r\n", "<br>", StringComparison.Ordinal)
        .Replace("\r", "<br>", StringComparison.Ordinal)
        .Replace("\n", "<br>", StringComparison.Ordinal);

    static string Invariant(int value) => value.ToString(CultureInfo.InvariantCulture);

    static string HtmlCollections(IReadOnlyList<CollectionEntry> entries) =>
        string.Join("; ", entries.Select(c => FormattableString.Invariant(
            $"{c.Collection} ({(c.Enabled ? "On" : "Off")}, Prio {c.Priority})")));

    static string WebsiteCell(string? website)
    {
        string value = (website ?? "").Trim();
        if (value.Length == 0) return "";
        if (!value.Any(char.IsControl) && Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && !string.IsNullOrEmpty(uri.Host)
            && (uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                || uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)))
            return $"<a href=\"{Escape(value)}\" target=\"_blank\" rel=\"noopener noreferrer\">{Text(value)}</a>";
        return Text(value);
    }

    public static string Html(Inventory inventory, DateTime generatedAt, bool includeOrphans)
    {
        var b = new StringBuilder();
        b.AppendLine("<!DOCTYPE html>")
            .AppendLine("<html lang=\"en\">")
            .AppendLine("<head>")
            .AppendLine("<meta charset=\"utf-8\">")
            .AppendLine("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">")
            .AppendLine("<meta name=\"color-scheme\" content=\"light dark\">")
            .AppendLine("<title>FFXIV Mod Inventory</title>")
            .AppendLine("<style>")
            .AppendLine(Styles)
            .AppendLine("</style>")
            .AppendLine("</head>")
            .AppendLine("<body>")
            .AppendLine("<main>")
            .AppendLine("<header>")
            .AppendLine("<h1>FFXIV Mod Inventory</h1>")
            .AppendLine("<dl class=\"summary\">")
            .AppendLine($"<div><dt>Generated</dt><dd>{Stamp(generatedAt)}</dd></div>")
            .AppendLine($"<div><dt>Total mod folders</dt><dd>{Invariant(inventory.TotalFolders)}</dd></div>")
            .AppendLine($"<div><dt>Warnings</dt><dd>{Invariant(inventory.WarningCount)}</dd></div>")
            .AppendLine($"<div><dt>Orphaned Penumbra entries</dt><dd>{Invariant(inventory.Orphans.Count)}{(includeOrphans ? "" : " (excluded)")}</dd></div>")
            .AppendLine("</dl>")
            .AppendLine("</header>")
            .AppendLine("<section aria-labelledby=\"mods-heading\">")
            .AppendLine("<h2 id=\"mods-heading\">Mods</h2>")
            .AppendLine("<div class=\"table-wrap\">")
            .AppendLine("<table class=\"mods-table\">")
            .AppendLine("<thead>")
            .AppendLine("<tr>")
            .AppendLine("<th scope=\"col\">Name</th>")
            .AppendLine("<th scope=\"col\">Exact Folder</th>")
            .AppendLine("<th scope=\"col\">Author</th>")
            .AppendLine("<th scope=\"col\">Version</th>")
            .AppendLine("<th scope=\"col\">Description</th>")
            .AppendLine("<th scope=\"col\">Website</th>")
            .AppendLine("<th scope=\"col\">Penumbra Collections</th>")
            .AppendLine("<th scope=\"col\">Status</th>")
            .AppendLine("</tr>")
            .AppendLine("</thead>")
            .AppendLine("<tbody>");
        foreach (var m in inventory.Mods)
        {
            b.AppendLine("<tr>")
                .AppendLine($"<td>{Text(m.Name)}</td>")
                .AppendLine($"<td>{Text(m.FolderName)}</td>")
                .AppendLine($"<td>{Text(m.Author)}</td>")
                .AppendLine($"<td>{Text(m.Version)}</td>")
                .AppendLine($"<td>{Text(m.Description)}</td>")
                .AppendLine($"<td>{WebsiteCell(m.Website)}</td>")
                .AppendLine($"<td>{Text(HtmlCollections(m.Collections))}</td>");
            if (string.IsNullOrEmpty(m.Warning)) b.AppendLine($"<td>{Text(m.Status)}</td>");
            else b.AppendLine($"<td class=\"status-warning\">{Text(m.Status)}: {Text(m.Warning)}</td>");
            b.AppendLine("</tr>");
        }
        b.AppendLine("</tbody>")
            .AppendLine("</table>")
            .AppendLine("</div>")
            .AppendLine("</section>");
        if (includeOrphans && inventory.Orphans.Count > 0)
        {
            b.AppendLine("<section aria-labelledby=\"orphans-heading\">")
                .AppendLine("<h2 id=\"orphans-heading\">Orphaned Penumbra Entries</h2>")
                .AppendLine("<p>These folder names appear in Penumbra collection JSONs but were not found on disk:</p>")
                .AppendLine("<div class=\"table-wrap\">")
                .AppendLine("<table>")
                .AppendLine("<thead>")
                .AppendLine("<tr>")
                .AppendLine("<th scope=\"col\">Exact Folder</th>")
                .AppendLine("<th scope=\"col\">Penumbra Collections</th>")
                .AppendLine("</tr>")
                .AppendLine("</thead>")
                .AppendLine("<tbody>");
            foreach (var o in inventory.Orphans)
            {
                b.AppendLine("<tr>")
                    .AppendLine($"<td>{Text(o.FolderName)}</td>")
                    .AppendLine($"<td>{Text(HtmlCollections(o.Collections))}</td>")
                    .AppendLine("</tr>");
            }
            b.AppendLine("</tbody>")
                .AppendLine("</table>")
                .AppendLine("</div>")
                .AppendLine("</section>");
        }
        b.AppendLine("</main>")
            .AppendLine("</body>")
            .AppendLine("</html>");
        return b.ToString();
    }
}
