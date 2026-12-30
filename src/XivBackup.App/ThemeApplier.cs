using System.Runtime.InteropServices;

namespace XivBackup.App;

internal static class ThemeApplier
{
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public static void Apply(Control root, ThemePalette p)
    {
        string role = root.Tag as string ?? "";
        root.ForeColor = p["Ink"];
        if (root is Form || root is Panel || root is TableLayoutPanel) root.BackColor = p["Background"];
        if (root is TextBox) { root.BackColor = p["Input"]; root.ForeColor = p["Ink"]; }
        if (root is Label) root.BackColor = Color.Transparent;
        if (root is RoundedSurface surface)
        {
            surface.FillColor = p[role == "input" ? "Input" : role == "logframe" ? "Log" : "Surface"];
            surface.EdgeColor = p[role == "input" ? "BorderStrong" : "Border"];
            surface.ForeColor = p["Accent"];
        }
        if (root is BrandMark mark) mark.ApplyPalette(p);
        if (root is StatusMark) root.BackColor = p["Background"];
        if (root is ThemeProgressBar progress) progress.ApplyPalette(p);
        if (root is LogScrollBar scroll) scroll.ApplyPalette(p);
        if (root is ThemeButton button) button.ApplyPalette(p);
        if (root is OptionCheckBox option) { option.BackColor = p["Surface"]; option.ApplyPalette(p); }
        foreach (Control child in root.Controls) Apply(child, p);
        switch (role)
        {
            case "surface": root.BackColor = p["Surface"]; break;
            case "hairline": root.BackColor = p["Border"]; break;
            case "muted": root.ForeColor = p["Muted"]; break;
            case "log": root.BackColor = p["Log"]; root.ForeColor = p["LogText"]; break;
            case "cardbody": root.BackColor = p["Surface"]; break;
            case "logframe": root.BackColor = p["Log"]; break;
            case "loglayout": root.BackColor = p["Log"]; break;
        }
        root.Invalidate();
    }

    public static void Status(Label label, StatusMark mark, ThemePalette p, string kind)
    {
        string key = kind switch { "Success" => "Success", "Warnings" => "Warning", "Failed" => "Failed", "Running" => "Running", _ => "Ready" };
        label.ForeColor = p[key + "Text"];
        mark.SetColor(p[key + "Text"]);
    }

    public static void TitleBar(Form form, bool dark)
    {
        if (!form.IsHandleCreated) return;
        try { int value = dark ? 1 : 0; if (DwmSetWindowAttribute(form.Handle, 20, ref value, 4) != 0) _ = DwmSetWindowAttribute(form.Handle, 19, ref value, 4); }
        catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
    }
}
