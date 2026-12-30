using System.Globalization;
using System.Text;

namespace XivBackup.Core;

public static partial class ManifestRenderer
{
    const string Styles = """
:root {
  color-scheme: light dark;
  --bg: #F5F4F1;
  --surface: #FFFFFF;
  --well: #FAF9F7;
  --ink: #1C1B19;
  --muted: #636059;
  --border: #E2DFD9;
  --border-strong: #8A857B;
  --accent: #6F3A78;
  --primary-text: #FFFFFF;
  --accent-hover: #5E3065;
  --ok-text: #1E6B47;
  --ok-bg: #EEF6F1;
  --ok-border: #B7D9C8;
  --warn-text: #7A5200;
  --warn-bg: #FBF4E3;
  --warn-border: #E2CDA0;
  --neutral-bg: #EFECE7;
  --font-sans: "Segoe UI Variable Text", "Segoe UI", system-ui, -apple-system, sans-serif;
  --font-display: "Segoe UI Variable Display", "Segoe UI", system-ui, -apple-system, sans-serif;
  --font-mono: "Cascadia Mono", "Consolas", ui-monospace, "SFMono-Regular", Menlo, monospace;
  --text-xs: 0.75rem;
  --text-sm: 0.875rem;
  --text-base: 1rem;
  --text-lg: 1.25rem;
  --text-title: clamp(2rem, 4vw, 3rem);
  --space-1: 0.25rem;
  --space-2: 0.5rem;
  --space-3: 0.75rem;
  --space-4: 1rem;
  --space-5: 1.25rem;
  --space-6: 1.5rem;
  --space-8: 2rem;
  --space-10: 2.5rem;
  --space-12: 3rem;
  --radius-sm: 4px;
  --radius-md: 8px;
  --radius-lg: 10px;
  --content-width: 72rem;
}
@media (prefers-color-scheme: dark) {
  :root {
    --bg: #161615;
    --surface: #1E1E1C;
    --well: #252422;
    --ink: #F3F1EC;
    --muted: #B4AFA6;
    --border: #302E2B;
    --border-strong: #888379;
    --accent: #DCA8E8;
    --primary-text: #1C1020;
    --accent-hover: #E8C2F2;
    --ok-text: #84D6A7;
    --ok-bg: #17271F;
    --ok-border: #2F5C44;
    --warn-text: #EDCF7B;
    --warn-bg: #2B2416;
    --warn-border: #6B5525;
    --neutral-bg: #2B2A27;
  }
}
* { box-sizing: border-box; }
html { color-scheme: light dark; }
body {
  margin: 0;
  padding: clamp(1.25rem, 3vw, 2.75rem) clamp(1rem, 4vw, 3rem);
  background: var(--bg);
  color: var(--ink);
  font-family: var(--font-sans);
  font-size: var(--text-base);
  line-height: 1.55;
}
main { max-width: var(--content-width); margin: 0 auto; }
h1, h2, h3 { margin: 0; color: var(--ink); font-family: var(--font-display); }
h1 { font-size: var(--text-title); line-height: 1.08; letter-spacing: -0.025em; }
h2 { margin-bottom: var(--space-4); font-size: var(--text-lg); line-height: 1.25; letter-spacing: -0.01em; }
.brand-lockup { display: flex; align-items: center; gap: var(--space-3); margin-bottom: var(--space-5); }
.brand-mark {
  display: inline-grid;
  place-items: center;
  width: 2.25rem;
  height: 2.25rem;
  border-radius: var(--radius-md);
  background: var(--accent);
  color: var(--primary-text);
  font-family: var(--font-display);
  font-size: 0.75rem;
  font-weight: 700;
  letter-spacing: 0.04em;
}
.eyebrow {
  color: var(--muted);
  font-family: var(--font-mono);
  font-size: var(--text-xs);
  font-weight: 600;
  letter-spacing: 0.14em;
  text-transform: uppercase;
}
.tagline { max-width: 48rem; margin: var(--space-3) 0 0; color: var(--muted); font-size: 1.0625rem; }
.summary {
  display: grid;
  grid-template-columns: minmax(0, 1.4fr) repeat(3, minmax(0, 1fr));
  gap: 1px;
  margin: var(--space-8) 0 0;
  overflow: hidden;
  background: var(--border);
  border: 1px solid var(--border);
  border-radius: var(--radius-lg);
}
.summary-item { min-width: 0; padding: var(--space-4) var(--space-5); background: var(--surface); }
.summary dt {
  color: var(--muted);
  font-family: var(--font-mono);
  font-size: 0.6875rem;
  font-weight: 600;
  letter-spacing: 0.09em;
  text-transform: uppercase;
  overflow-wrap: anywhere;
}
.summary dd {
  margin: var(--space-2) 0 0;
  font-size: 1.5rem;
  font-weight: 650;
  font-variant-numeric: tabular-nums;
  line-height: 1.2;
  overflow-wrap: anywhere;
}
.summary-item--generated dd { padding-top: 0.4rem; font-family: var(--font-mono); font-size: 1rem; font-weight: 500; }
.summary-item--warn dd { color: var(--warn-text); }
.summary-item--excluded dd { color: var(--muted); }
.mods, .orphans { margin-top: var(--space-10); }
.orphans { margin-top: var(--space-12); }
.orphans > p { max-width: 70ch; margin: 0 0 var(--space-4); color: var(--muted); }
.mod-list, .orphan-list { display: grid; gap: var(--space-4); margin: 0; padding: 0; list-style: none; }
.mod-entry {
  min-width: 0;
  padding: var(--space-5) var(--space-6);
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: var(--radius-lg);
}
.entry-header { display: flex; flex-wrap: wrap; align-items: flex-start; justify-content: space-between; gap: var(--space-2) var(--space-4); }
.entry-header h3 { flex: 1 1 16rem; min-width: 0; font-size: 1.2rem; line-height: 1.3; letter-spacing: -0.01em; overflow-wrap: anywhere; }
.status-wrap { flex: 0 0 auto; }
.sr-only { position: absolute; width: 1px; height: 1px; padding: 0; margin: -1px; overflow: hidden; clip: rect(0, 0, 0, 0); white-space: nowrap; border: 0; }
.badge {
  display: inline-flex;
  align-items: center;
  min-height: 1.75rem;
  padding: 0.15rem 0.6rem;
  border: 1px solid var(--border-strong);
  border-radius: 999px;
  font-family: var(--font-mono);
  font-size: var(--text-xs);
  font-weight: 600;
  letter-spacing: 0.02em;
  white-space: nowrap;
}
.badge--ok { background: var(--ok-bg); border-color: var(--ok-border); color: var(--ok-text); }
.badge--warning { background: var(--warn-bg); border-color: var(--warn-border); color: var(--warn-text); }
.badge--neutral { background: var(--neutral-bg); border-color: var(--border-strong); color: var(--ink); }
.entry-warning {
  margin: var(--space-4) 0 0;
  padding: var(--space-3) var(--space-4);
  background: var(--warn-bg);
  border: 1px solid var(--warn-border);
  border-left: 4px solid var(--warn-text);
  border-radius: var(--radius-sm);
  color: var(--warn-text);
  overflow-wrap: anywhere;
}
.fields {
  display: grid;
  grid-template-columns: minmax(0, 1.6fr) minmax(0, 1fr) minmax(0, 0.7fr);
  grid-template-areas:
    "folder author version"
    "website website website"
    "description description description"
    "collections collections collections";
  gap: var(--space-4) var(--space-6);
  margin: var(--space-5) 0 0;
}
.field { min-width: 0; }
.field--folder { grid-area: folder; }
.field--author { grid-area: author; }
.field--version { grid-area: version; }
.field--website { grid-area: website; }
.field--description { grid-area: description; }
.field--collections { grid-area: collections; }
.field dt, .field-label {
  display: block;
  color: var(--muted);
  font-family: var(--font-mono);
  font-size: 0.6875rem;
  font-weight: 600;
  letter-spacing: 0.09em;
  text-transform: uppercase;
}
.field dd { min-width: 0; margin: var(--space-1) 0 0; overflow-wrap: anywhere; }
.field code, .orphan-item code { font-family: var(--font-mono); font-size: 0.9em; overflow-wrap: anywhere; }
.field--description dd { max-width: 72ch; }
a.website-link {
  display: inline-block;
  min-height: 1.5rem;
  color: var(--accent);
  text-decoration: underline;
  text-decoration-thickness: 1px;
  text-underline-offset: 0.18em;
  overflow-wrap: anywhere;
}
a.website-link:hover { color: var(--accent-hover); text-decoration-thickness: 2px; }
a.website-link:focus-visible { outline: 2px solid var(--accent); outline-offset: 2px; border-radius: 2px; }
.empty { color: var(--muted); font-style: italic; }
.collection-list { display: flex; flex-wrap: wrap; gap: var(--space-2); margin: 0; padding: 0; list-style: none; }
.collection-chip {
  max-width: 100%;
  padding: 0.25rem 0.6rem;
  background: var(--well);
  border: 1px solid var(--border);
  border-radius: 999px;
  font-size: var(--text-sm);
  line-height: 1.35;
  overflow-wrap: anywhere;
}
.collection-chip--on { border-color: var(--ok-border); }
.collection-chip--off { color: var(--muted); }
.orphan-item {
  display: grid;
  grid-template-columns: minmax(12rem, 0.8fr) minmax(0, 1.6fr);
  gap: var(--space-4) var(--space-6);
  min-width: 0;
  padding: var(--space-4) var(--space-5);
  background: var(--surface);
  border: 1px solid var(--border);
  border-radius: var(--radius-md);
}
.orphan-folder, .orphan-collections { min-width: 0; }
.orphan-folder code { display: block; margin-top: var(--space-1); overflow-wrap: anywhere; }
.orphan-collections .collection-list { margin-top: var(--space-2); }
.empty-state {
  margin: 0;
  padding: var(--space-6);
  background: var(--surface);
  border: 1px dashed var(--border-strong);
  border-radius: var(--radius-lg);
  color: var(--muted);
  text-align: center;
}
@media (max-width: 48rem) {
  .summary { grid-template-columns: repeat(2, minmax(0, 1fr)); }
  .fields {
    grid-template-columns: minmax(0, 1fr);
    grid-template-areas:
      "folder"
      "author"
      "version"
      "website"
      "description"
      "collections";
    gap: var(--space-3);
  }
  .mod-entry { padding: var(--space-4) var(--space-5); }
  .orphan-item { grid-template-columns: minmax(0, 1fr); }
}
@media (max-width: 30rem) {
  .summary { grid-template-columns: minmax(0, 1fr); }
}
@media print {
  :root {
    color-scheme: light;
    --bg: #FFFFFF;
    --surface: #FFFFFF;
    --well: #FFFFFF;
    --ink: #000000;
    --muted: #333333;
    --border: #999999;
    --border-strong: #555555;
    --accent: #000000;
    --primary-text: #FFFFFF;
    --accent-hover: #000000;
    --ok-text: #000000;
    --ok-bg: #FFFFFF;
    --ok-border: #555555;
    --warn-text: #000000;
    --warn-bg: #FFFFFF;
    --warn-border: #555555;
    --neutral-bg: #FFFFFF;
  }
  @page { margin: 14mm; }
  body { padding: 0; background: #FFFFFF; color: #000000; font-size: 10pt; }
  main { max-width: none; }
  .brand-mark { display: none; }
  .summary { background: #FFFFFF; border-color: #777777; }
  .summary-item { background: #FFFFFF; }
  .summary-item--warn dd, .summary-item--excluded dd, .entry-warning, .collection-chip--off, .empty, a.website-link { color: #000000; }
  .badge, .collection-chip { background: #FFFFFF; border-color: #555555; color: #000000; }
  .entry-warning { background: #FFFFFF; border-color: #555555; border-left-color: #000000; }
  .mod-list > li[hidden], .orphan-list > li[hidden], .orphans[hidden] { display: block; }
  .mod-entry, .orphan-item { break-inside: avoid; }
  h2, h3 { break-after: avoid; }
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

    static string Placeholder(string text) => $"<span class=\"empty\">{text}</span>";

    static string ScalarValue(string? value, string placeholder = "Not provided") =>
        string.IsNullOrWhiteSpace(value) ? Placeholder(placeholder) : Text(value);

    static string CollectionList(IReadOnlyList<CollectionEntry> entries)
    {
        if (entries.Count == 0) return Placeholder("Not in any Penumbra collection");
        var b = new StringBuilder("<ul class=\"collection-list\">");
        foreach (var entry in entries)
            b.Append("<li class=\"collection-chip collection-chip--")
                .Append(entry.Enabled ? "on" : "off")
                .Append("\">")
                .Append(Text(entry.Collection))
                .Append(entry.Enabled ? " (On, Prio " : " (Off, Prio ")
                .Append(Invariant(entry.Priority))
                .Append(")</li>");
        b.Append("</ul>");
        return b.ToString();
    }

    static string WebsiteValue(string? website)
    {
        string value = (website ?? "").Trim();
        if (value.Length == 0) return Placeholder("Not provided");
        if (!value.Any(char.IsControl) && Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && !string.IsNullOrEmpty(uri.Host)
            && (uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                || uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)))
            return $"<a class=\"website-link\" href=\"{Escape(value)}\" target=\"_blank\" rel=\"noopener noreferrer\">{Text(value)}</a>";
        return Text(value);
    }

    static string StatusBadge(ModEntry mod)
    {
        const string prefix = "<span class=\"status-wrap\"><span class=\"sr-only\">Status: </span>";
        if (string.IsNullOrWhiteSpace(mod.Status)) return prefix + Placeholder("Not provided") + "</span>";
        string tone = !string.IsNullOrEmpty(mod.Warning) ? "warning"
            : mod.Status.Equals("OK", StringComparison.OrdinalIgnoreCase) ? "ok" : "neutral";
        return prefix + $"<span class=\"badge badge--{tone}\">{Text(mod.Status)}</span></span>";
    }

    static string Field(string label, string modifier, string html) =>
        $"<div class=\"field field--{modifier}\"><dt>{label}</dt><dd>{html}</dd></div>";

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
            .AppendLine("<header class=\"page-header\">")
            .AppendLine("<div class=\"brand-lockup\"><span class=\"brand-mark\" aria-hidden=\"true\">XB</span><span class=\"eyebrow\">XivBackup</span></div>")
            .AppendLine("<h1>FFXIV Mod Inventory</h1>")
            .AppendLine("<p class=\"tagline\">A self-contained reference for the mod folders and Penumbra collections in this backup.</p>")
            .AppendLine("<dl class=\"summary\">")
            .AppendLine($"<div class=\"summary-item summary-item--generated\"><dt>Generated</dt><dd>{Stamp(generatedAt)}</dd></div>")
            .AppendLine($"<div class=\"summary-item\"><dt>Total mod folders</dt><dd>{Invariant(inventory.TotalFolders)}</dd></div>")
            .AppendLine($"<div class=\"summary-item{(inventory.WarningCount > 0 ? " summary-item--warn" : "")}\"><dt>Warnings</dt><dd>{Invariant(inventory.WarningCount)}</dd></div>")
            .AppendLine($"<div class=\"summary-item{(includeOrphans ? "" : " summary-item--excluded")}\"><dt>Orphaned Penumbra entries</dt><dd>{Invariant(inventory.Orphans.Count)}{(includeOrphans ? "" : " (excluded)")}</dd></div>")
            .AppendLine("</dl>")
            .AppendLine("</header>")
            .AppendLine("<section class=\"mods\" aria-labelledby=\"mods-heading\">")
            .AppendLine("<h2 id=\"mods-heading\">Mods</h2>");
        if (inventory.Mods.Count == 0)
        {
            b.AppendLine("<p class=\"empty-state\">No mod folders were found in this backup.</p>");
        }
        else
        {
            b.AppendLine("<ol id=\"mod-list\" class=\"mod-list\">");
            foreach (var mod in inventory.Mods)
            {
                bool hasWarning = !string.IsNullOrEmpty(mod.Warning);
                b.AppendLine($"<li class=\"mod-item\" data-warning=\"{(hasWarning ? "true" : "false")}\">")
                    .AppendLine("<article class=\"mod-entry\">")
                    .AppendLine("<div class=\"entry-header\">")
                    .AppendLine($"<h3>{ScalarValue(mod.Name, "Unnamed mod")}</h3>")
                    .AppendLine(StatusBadge(mod))
                    .AppendLine("</div>");
                if (hasWarning)
                    b.AppendLine($"<p class=\"entry-warning\"><strong>Warning:</strong> {Text(mod.Warning)}</p>");
                b.AppendLine("<dl class=\"fields\">")
                    .AppendLine(Field("Exact Folder", "folder", $"<code>{ScalarValue(mod.FolderName)}</code>"))
                    .AppendLine(Field("Author", "author", ScalarValue(mod.Author)))
                    .AppendLine(Field("Version", "version", $"<code>{ScalarValue(mod.Version)}</code>"))
                    .AppendLine(Field("Website", "website", WebsiteValue(mod.Website)))
                    .AppendLine(Field("Description", "description", ScalarValue(mod.Description, "No description")))
                    .AppendLine(Field("Penumbra Collections", "collections", CollectionList(mod.Collections)))
                    .AppendLine("</dl>")
                    .AppendLine("</article>")
                    .AppendLine("</li>");
            }
            b.AppendLine("</ol>");
        }
        b.AppendLine("</section>");
        if (includeOrphans && inventory.Orphans.Count > 0)
        {
            b.AppendLine("<section class=\"orphans\" aria-labelledby=\"orphans-heading\">")
                .AppendLine("<h2 id=\"orphans-heading\">Orphaned Penumbra Entries</h2>")
                .AppendLine("<p>These folder names appear in Penumbra collection JSONs but were not found on disk:</p>")
                .AppendLine("<ul id=\"orphan-list\" class=\"orphan-list\">");
            foreach (var orphan in inventory.Orphans)
            {
                b.AppendLine("<li class=\"orphan-item\">")
                    .AppendLine("<div class=\"orphan-folder\"><span class=\"field-label\">Exact Folder</span>")
                    .AppendLine($"<code>{ScalarValue(orphan.FolderName)}</code></div>")
                    .AppendLine("<div class=\"orphan-collections\"><span class=\"field-label\">Penumbra Collections</span>")
                    .AppendLine(CollectionList(orphan.Collections))
                    .AppendLine("</div>")
                    .AppendLine("</li>");
            }
            b.AppendLine("</ul>")
                .AppendLine("</section>");
        }
        b.AppendLine("</main>")
            .AppendLine("</body>")
            .AppendLine("</html>");
        return b.ToString();
    }
}
