using System.Drawing;
using System.Windows.Forms;

namespace Quantumwake.Overlay;

/// <summary>One line asked of the pilot, from the tray: a layout's name.</summary>
internal static class NamePrompt
{
    public static string? Ask(string title, string label, string suggested)
    {
        using var form = new Form
        {
            Text = title, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
            StartPosition = FormStartPosition.CenterScreen, ClientSize = new Size(340, 104), TopMost = true,
            AutoScaleMode = AutoScaleMode.Dpi, ShowInTaskbar = false
        };
        var text = new Label { Text = label, Left = 12, Top = 12, Width = 316 };
        var box = new TextBox { Text = suggested, Left = 12, Top = 34, Width = 316, MaxLength = WidgetLayouts.MaxName };
        var save = new Button { Text = DesktopText.T("Save"), DialogResult = DialogResult.OK, Left = 172, Top = 68, Width = 75 };
        var cancel = new Button { Text = DesktopText.T("Cancel"), DialogResult = DialogResult.Cancel, Left = 253, Top = 68, Width = 75 };
        form.Controls.AddRange([text, box, save, cancel]);
        form.AcceptButton = save;
        form.CancelButton = cancel;
        form.Shown += (_, _) => { form.Activate(); box.SelectAll(); box.Focus(); };
        return form.ShowDialog() == DialogResult.OK && WidgetLayouts.CleanName(box.Text) is { } name ? name : null;
    }
}
