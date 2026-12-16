namespace GmailSmtpClient.Forms;

partial class MainForm
{
    private readonly TextBox senderBox = new(), password = new(), recipients = new(),
        cc = new(), bcc = new(), subject = new(), body = new(), history = new();
    private readonly ListBox files = new();
    private readonly Button add = new(), remove = new(), reset = new(), send = new(), cancel = new();
    private readonly Label status = new();
    private readonly ProgressBar progress = new();
    private readonly TableLayoutPanel editor = new();

    private void InitializeComponent()
    {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 10);
        ForeColor = Color.FromArgb(30, 48, 74);
        BackColor = Color.FromArgb(242, 246, 251);
        Text = "Gmail SMTP Client";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(930, 795);
        MinimumSize = new Size(540, 450);
        AutoScroll = true;
        var blue = Color.FromArgb(21, 87, 186);
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Padding = new Padding(18, 10, 18, 12),
            MinimumSize = new Size(730, 750), ColumnCount = 1, RowCount = 5
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (int size in new[] { 50, 0, 49, 34, 74 })
            layout.RowStyles.Add(size == 0 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, size));
        layout.Controls.Add(new Label { Text = "Gmail SMTP Client", Font = new Font("Segoe UI", 18, FontStyle.Bold),
            Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = blue }, 0, 0);
        editor.Dock = DockStyle.Fill;
        editor.BackColor = Color.White;
        editor.Padding = new Padding(12);
        editor.ColumnCount = 2;
        editor.RowCount = 9;
        editor.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 175));
        editor.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < 6; i++) editor.RowStyles.Add(new RowStyle(SizeType.Absolute, 37));
        editor.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        editor.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
        editor.RowStyles.Add(new RowStyle(SizeType.Absolute, 43));
        layout.Controls.Add(editor, 0, 1);
        password.UseSystemPasswordChar = true;
        password.ShortcutsEnabled = false;
        recipients.PlaceholderText = "ten@example.org, ten2@example.org";
        cc.PlaceholderText = bcc.PlaceholderText = "Không bắt buộc";
        body.Multiline = true;
        body.AcceptsReturn = true;
        body.ScrollBars = ScrollBars.Vertical;
        files.IntegralHeight = false;
        files.SelectionMode = SelectionMode.MultiExtended;
        files.HorizontalScrollbar = true;
        void Field(int row, string title, Control control)
        {
            var label = new Label { Text = title, Dock = DockStyle.Fill, Padding = new Padding(0, 3, 0, 0),
                TabIndex = row * 2 };
            control.TabIndex = row * 2 + 1;
            control.AccessibleName = title.Replace("&", "");
            control.Dock = DockStyle.Fill;
            editor.Controls.Add(label, 0, row);
            editor.Controls.Add(control, 1, row);
        }
        Field(0, "&Người gửi", senderBox);
        Field(1, "&Mật khẩu ứng dụng", password);
        Field(2, "Người nhận (T&o)", recipients);
        Field(3, "&Cc", cc);
        Field(4, "&Bcc", bcc);
        Field(5, "&Tiêu đề", subject);
        Field(6, "Nộ&i dung", body);
        Field(7, "Tệ&p đính kèm", files);
        void Style(Button button, string text)
        {
            button.Text = text;
            button.Size = new Size(133, 34);
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderColor = Color.FromArgb(192, 208, 231);
            button.ForeColor = button == send ? Color.White : blue;
            button.BackColor = button == send ? blue : Color.White;
        }
        Style(add, "Th&êm tệp…");
        Style(remove, "&Xóa tệp");
        Style(send, "&Gửi  Ctrl+Enter");
        Style(reset, "&Làm mới");
        Style(cancel, "&Hủy gửi");
        var tools = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, TabIndex = 16 };
        tools.Controls.AddRange([add, remove]);
        editor.Controls.Add(tools, 1, 8);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        actions.Controls.AddRange([send, cancel, reset, progress]);
        progress.Size = new Size(145, 12);
        progress.Margin = new Padding(8, 14, 8, 0);
        progress.Visible = false;
        layout.Controls.Add(actions, 0, 2);
        status.Dock = DockStyle.Fill;
        status.Text = "Sẵn sàng   •   smtp.gmail.com   /   587   /   STARTTLS";
        status.TextAlign = ContentAlignment.MiddleLeft;
        layout.Controls.Add(status, 0, 3);
        history.AccessibleName = "Nhật ký gửi";
        history.Multiline = history.ReadOnly = true;
        history.ScrollBars = ScrollBars.Vertical;
        history.Dock = DockStyle.Fill;
        history.BackColor = Color.White;
        layout.Controls.Add(history, 0, 4);
        AutoScrollMinSize = layout.MinimumSize;
        Controls.Add(layout);
        cancel.Enabled = false;
        remove.Enabled = false;
        ResumeLayout(true);
    }
}
