using System.Windows.Forms.Automation;
using XivBackup.Core;

namespace XivBackup.App;

internal enum PasswordDialogMode { Create, Prompt }

internal sealed class BackupPasswordDialog : Form, IZoomFactorProvider
{
    readonly ThemePalette palette;
    readonly PasswordDialogMode mode;
    readonly double zoomFactor;
    readonly Icon appIcon;

    internal TextBox PasswordBox { get; }
    internal TextBox? ConfirmBox { get; }
    internal Label ErrorLabel { get; }
    internal ThemeButton PrimaryButton { get; }
    internal ThemeButton CancelButtonControl { get; }
    internal string? ResultPassword { get; private set; }
    public double ZoomFactor => zoomFactor;

    public BackupPasswordDialog(ThemePalette palette, UiFonts fonts, double zoomFactor, PasswordDialogMode mode,
        string title, string message, string acceptText, string? initialError = null)
    {
        this.palette = palette;
        this.mode = mode;
        this.zoomFactor = zoomFactor;
        appIcon = AppIcon.Load();
        Icon = appIcon;
        Text = title;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        SuspendLayout();
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF((float)(96.0 / zoomFactor), (float)(96.0 / zoomFactor));
        ClientSize = new Size(460, mode == PasswordDialogMode.Create ? 340 : 290);
        BackColor = palette["Background"];
        Padding = new Padding(20);
        Font = fonts.Get(UiFontRole.Body);

        bool create = mode == PasswordDialogMode.Create;
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = create ? 7 : 5,
            GrowStyle = TableLayoutPanelGrowStyle.FixedSize,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            Tag = "surface"
        };
        layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        Controls.Add(layout);

        var messageLabel = new Label
        {
            Text = message,
            Tag = "muted",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = Padding.Empty,
            AutoEllipsis = true
        };
        messageLabel.Font = fonts.Get(UiFontRole.Body);
        layout.RowStyles.Add(new(SizeType.Absolute, create ? 62 : 72));
        layout.Controls.Add(messageLabel, 0, 0);

        layout.RowStyles.Add(new(SizeType.Absolute, 18));
        layout.Controls.Add(FieldLabel("Password", fonts), 0, 1);
        PasswordBox = CreatePasswordBox("Backup password", fonts);
        layout.RowStyles.Add(new(SizeType.Absolute, 42));
        layout.Controls.Add(FieldFrame(PasswordBox), 0, 2);

        if (create)
        {
            layout.RowStyles.Add(new(SizeType.Absolute, 18));
            layout.Controls.Add(FieldLabel("Confirm password", fonts), 0, 3);
            ConfirmBox = CreatePasswordBox("Confirm backup password", fonts);
            layout.RowStyles.Add(new(SizeType.Absolute, 42));
            layout.Controls.Add(FieldFrame(ConfirmBox), 0, 4);
        }

        ErrorLabel = new Label
        {
            Text = initialError ?? "",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = Padding.Empty,
            AutoEllipsis = true,
            LiveSetting = AutomationLiveSetting.Assertive
        };
        ErrorLabel.Font = fonts.Get(UiFontRole.Caption);
        layout.RowStyles.Add(new(SizeType.Absolute, 36));
        layout.Controls.Add(ErrorLabel, 0, create ? 5 : 3);

        var buttons = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            Tag = "surface"
        };
        buttons.ColumnStyles.Add(new(SizeType.Percent, 100));
        buttons.ColumnStyles.Add(new(SizeType.Absolute, 120));
        buttons.ColumnStyles.Add(new(SizeType.Absolute, 144));
        buttons.RowStyles.Add(new(SizeType.Percent, 100));
        CancelButtonControl = new ThemeButton
        {
            Text = "Cancel",
            AccessibleName = "Cancel",
            Dock = DockStyle.Fill,
            Margin = new(0, 0, 8, 0)
        };
        CancelButtonControl.Font = fonts.Get(UiFontRole.BodyStrong);
        CancelButtonControl.Click += (_, _) =>
        {
            ResultPassword = null;
            DialogResult = DialogResult.Cancel;
        };
        PrimaryButton = new ThemeButton
        {
            Text = acceptText,
            Tag = "primary",
            AccessibleName = acceptText,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty
        };
        PrimaryButton.Font = fonts.Get(UiFontRole.BodyStrong);
        PrimaryButton.Click += (_, _) =>
        {
            if (ValidateAndCapture()) DialogResult = DialogResult.OK;
        };
        buttons.Controls.Add(CancelButtonControl, 1, 0);
        buttons.Controls.Add(PrimaryButton, 2, 0);
        layout.RowStyles.Add(new(SizeType.Absolute, 42));
        layout.Controls.Add(buttons, 0, create ? 6 : 4);

        AcceptButton = PrimaryButton;
        CancelButton = CancelButtonControl;
        ApplyTheme();
        ResumeLayout(true);
    }

    static Label FieldLabel(string text, UiFonts fonts)
    {
        var label = new Label
        {
            Text = text,
            Tag = "muted",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = Padding.Empty
        };
        label.Font = fonts.Get(UiFontRole.Caption);
        return label;
    }

    static TextBox CreatePasswordBox(string accessibleName, UiFonts fonts)
    {
        var box = new TextBox
        {
            BorderStyle = BorderStyle.None,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            UseSystemPasswordChar = true,
            MaxLength = BackupEncryption.MaxPasswordLength,
            AccessibleName = accessibleName
        };
        box.Font = fonts.Get(UiFontRole.Path);
        return box;
    }

    static RoundedSurface FieldFrame(TextBox box)
    {
        var frame = new RoundedSurface
        {
            Tag = "input",
            CornerRadius = 4,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            Padding = new Padding(8, 6, 8, 5)
        };
        frame.Controls.Add(box);
        box.GotFocus += (_, _) => { frame.Highlighted = true; frame.Invalidate(); };
        box.LostFocus += (_, _) => { frame.Highlighted = false; frame.Invalidate(); };
        return frame;
    }

    void ApplyTheme()
    {
        ThemeApplier.Apply(this, palette);
        ErrorLabel.ForeColor = palette["FailedText"];
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ThemeApplier.TitleBar(this, palette.Name == "Dark");
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        UiMotion.PrepareDialog(this);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        UiMotion.PlayDialogEntrance(this);
        PasswordBox.Focus();
        PasswordBox.SelectAll();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) appIcon.Dispose();
        base.Dispose(disposing);
    }

    internal bool ValidateAndCapture()
    {
        string password = PasswordBox.Text;
        string error;
        if (mode == PasswordDialogMode.Create)
        {
            if (!BackupPasswordPolicy.TryValidateNewPassword(password, ConfirmBox?.Text, out error))
            {
                ShowError(error);
                return false;
            }
        }
        else if (!BackupPasswordPolicy.TryValidatePromptPassword(password, out error))
        {
            ShowError(error);
            return false;
        }
        ErrorLabel.Text = "";
        ResultPassword = password;
        return true;
    }

    void ShowError(string error)
    {
        ErrorLabel.Text = error;
        if (mode == PasswordDialogMode.Prompt || string.IsNullOrEmpty(PasswordBox.Text))
        {
            PasswordBox.Focus();
            PasswordBox.SelectAll();
        }
        else
        {
            ConfirmBox?.Focus();
            ConfirmBox?.SelectAll();
        }
    }
}
