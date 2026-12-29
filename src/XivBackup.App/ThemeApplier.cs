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
        if (root is Label) root.BackColor = Color.Transparent;
        if (root is TextBox) { root.BackColor = p["Input"]; root.ForeColor = p["Ink"]; }
        if (root is ThemeProgressBar progress) progress.ApplyPalette(p);
        if (root is CheckBox cb) { cb.BackColor = p["Surface"]; cb.FlatStyle = FlatStyle.Flat; cb.FlatAppearance.CheckedBackColor = p["Accent"]; cb.FlatAppearance.BorderColor = p["Border"]; }
        if (root is ThemeButton b)
        {
            b.BackColor = p["Surface"]; b.ForeColor = p["Ink"]; b.DisabledBack = p["DisabledBack"]; b.DisabledText = p["DisabledText"];
            b.FlatAppearance.BorderSize = 1; b.FlatAppearance.BorderColor = p["Border"]; b.FlatAppearance.MouseOverBackColor = p["Hover"];
            if (role == "primary") { b.BackColor = p["Accent"]; b.ForeColor = p["PrimaryText"]; b.FlatAppearance.BorderSize = 0; b.FlatAppearance.MouseOverBackColor = p["PrimaryHover"]; }
            if (role == "theme") { b.BackColor = p["HeaderButton"]; b.ForeColor = p["HeaderText"]; }
        }
        foreach (Control child in root.Controls) Apply(child, p);
        switch (role)
        {
            case "header": root.BackColor = p["Header"]; break;
            case "stripe": root.BackColor = p["Stripe"]; break;
            case "section": root.BackColor = p["Surface"]; break;
            case "title": root.ForeColor = p["HeaderText"]; break;
            case "subtitle": root.ForeColor = p["HeaderMuted"]; break;
            case "muted": root.ForeColor = p["Muted"]; break;
            case "log": root.BackColor = p["Log"]; root.ForeColor = p["LogText"]; break;
        }
        root.Invalidate();
    }

    public static void Status(Label label, ThemePalette p, string kind)
    {
        string key = kind switch { "Success" => "Success", "Warnings" => "Warning", "Failed" => "Failed", "Running" => "Running", _ => "Ready" };
        label.BackColor = p[key + "Back"]; label.ForeColor = p[key + "Text"];
    }
    public static void TitleBar(Form form, bool dark)
    {
        if (!form.IsHandleCreated) return;
        try { int value = dark ? 1 : 0; if (DwmSetWindowAttribute(form.Handle, 20, ref value, 4) != 0) _ = DwmSetWindowAttribute(form.Handle, 19, ref value, 4); }
        catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
    }
}
