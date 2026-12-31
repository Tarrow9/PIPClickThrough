using System;
using System.Drawing;
using System.Windows.Forms;

internal sealed class HotkeyDialog : Form
{
    private readonly Hotkey hotkey;
    private readonly Font dialogFont = SystemFonts.MessageBoxFont;
    private readonly Font previewFont = new Font("Segoe UI", 16, FontStyle.Bold);
    private readonly CheckBox ctrl = new CheckBox { Text = "Ctrl", AutoSize = true };
    private readonly CheckBox alt = new CheckBox { Text = "Alt", AutoSize = true };
    private readonly CheckBox shift = new CheckBox { Text = "Shift", AutoSize = true };
    private readonly ComboBox key = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Label preview = new Label { TextAlign = ContentAlignment.MiddleCenter };
    private readonly Label hint = new Label { TextAlign = ContentAlignment.MiddleCenter };
    private readonly Button save = new Button { Text = "저장" };

    internal HotkeyDialog(Hotkey hotkey)
    {
        this.hotkey = hotkey;
        Text = "단축키 설정";
        Font = dialogFont;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = ShowIcon = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(416, 222);
        BackColor = SystemColors.Window;
        ForeColor = SystemColors.WindowText;

        preview.Font = previewFont;
        preview.SetBounds(12, 15, 392, 39);
        ctrl.Location = new Point(35, 73);
        alt.Location = new Point(112, 73);
        shift.Location = new Point(181, 73);
        key.SetBounds(264, 73, 117, 26);
        key.AccessibleName = "기본 키";
        foreach (Keys k in Hotkey.MainKeys) key.Items.Add(Hotkey.Format(k));
        hint.SetBounds(15, 103, 386, 44);
        Controls.AddRange(new Control[] { preview, ctrl, alt, shift, key, hint });

        var footer = new Panel { Dock = DockStyle.Bottom, Height = 62, BackColor = SystemColors.Control };
        var reset = new Button { Text = "기본값" };
        var cancel = new Button { Text = "취소", DialogResult = DialogResult.Cancel };
        reset.SetBounds(16, 15, 82, 32);
        save.SetBounds(228, 15, 82, 32);
        cancel.SetBounds(318, 15, 82, 32);
        footer.Controls.AddRange(new Control[] { reset, save, cancel });
        Controls.Add(footer);
        AcceptButton = save;
        CancelButton = cancel;

        SetShortcut(hotkey.Current);
        ctrl.CheckedChanged += delegate { UpdatePreview(); };
        alt.CheckedChanged += delegate { UpdatePreview(); };
        shift.CheckedChanged += delegate { UpdatePreview(); };
        key.SelectedIndexChanged += delegate { UpdatePreview(); };
        reset.Click += delegate { SetShortcut(Hotkey.Default); };
        save.Click += delegate
        {
            string error;
            if (hotkey.TryChange(Selected, out error, AllowSessionOnly)) DialogResult = DialogResult.OK;
            else ShowHint(error);
        };
        if (!hotkey.Registered) ShowHint("저장된 단축키를 등록할 수 없어요. 다른 조합을 선택해 주세요.");
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing) return;
        previewFont.Dispose();
        dialogFont.Dispose();
    }

    private bool AllowSessionOnly()
    {
        return MessageBox.Show(this, "실행 파일에 단축키를 저장할 수 없어요.\n이번 실행 중에만 새 단축키를 사용할까요?",
            Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;
    }

    private Keys Selected
    {
        get
        {
            if (key.SelectedIndex < 0) return Keys.None;
            return Hotkey.MainKeys[key.SelectedIndex] | (ctrl.Checked ? Keys.Control : Keys.None)
                | (alt.Checked ? Keys.Alt : Keys.None) | (shift.Checked ? Keys.Shift : Keys.None);
        }
    }

    internal void SetShortcut(Keys value)
    {
        ctrl.Checked = (value & Keys.Control) != 0;
        alt.Checked = (value & Keys.Alt) != 0;
        shift.Checked = (value & Keys.Shift) != 0;
        key.SelectedIndex = Array.IndexOf(Hotkey.MainKeys, value & Keys.KeyCode);
        UpdatePreview();
    }

    private void UpdatePreview()
    {
        Keys selected = Selected;
        preview.Text = selected == Keys.None ? "키 선택" : Hotkey.Format(selected);
        save.Enabled = Hotkey.Valid(selected);
        ShowHint(save.Enabled ? null : "기능 키 외에는 Ctrl, Alt, Shift 중 하나 이상을 선택해 주세요.");
    }

    private void ShowHint(string error)
    {
        bool dark = BackColor.GetBrightness() < 0.5f;
        hint.ForeColor = SystemInformation.HighContrast ? SystemColors.WindowText
            : error == null ? (dark ? Color.Silver : Color.DimGray)
            : (dark ? Color.LightSalmon : Color.Firebrick);
        hint.Text = error ?? "원하는 키 조합을 누르거나 위에서 선택해 주세요.";
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        Keys code = keyData & Keys.KeyCode;
        if (code == Keys.F12)
        {
            key.SelectedIndex = -1;
            ShowHint("F12는 Windows 예약 키예요. 다른 키를 선택해 주세요.");
            return true;
        }
        if (keyData != (Keys.Alt | Keys.F4) && (Hotkey.Valid(keyData)
            || (code >= Keys.A && code <= Keys.Z) || (code >= Keys.D0 && code <= Keys.D9)))
        {
            SetShortcut(keyData);
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}
