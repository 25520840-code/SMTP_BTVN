using GmailSmtpClient.Models;
using GmailSmtpClient.Services;

namespace GmailSmtpClient.Forms;

public partial class MainForm : Form
{
    private readonly SendController controller;
    private CancellationTokenSource? active;
    private bool closing;

    private sealed record Entry(string Path, long Size)
    {
        public override string ToString() => $"{System.IO.Path.GetFileName(Path)}    •    {Size:N0} byte";
    }

    public MainForm() : this(new SmtpEmailService()) { }

    public MainForm(IEmailService service)
    {
        controller = new SendController(service);
        InitializeComponent();
        add.Click += (_, _) => ChooseFiles();
        files.SelectedIndexChanged += (_, _) => remove.Enabled = files.SelectedIndex >= 0;
        remove.Click += (_, _) =>
        {
            foreach (var item in files.SelectedItems.Cast<Entry>().ToArray()) files.Items.Remove(item);
        };
        reset.Click += (_, _) =>
        {
            foreach (var field in new[] { senderBox, password, recipients, cc, bcc, subject, body, history })
                field.Clear();
            files.Items.Clear();
            status.Text = "Sẵn sàng";
            senderBox.Focus();
        };
        send.Click += async (_, _) => await SubmitAsync();
        cancel.Click += (_, _) => active?.Cancel();
        FormClosing += (_, e) =>
        {
            if (active is null) return;
            closing = e.Cancel = true;
            active.Cancel();
        };
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.Enter)) { send.PerformClick(); return true; }
        if (keyData == Keys.Escape && active != null) { active.Cancel(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void ChooseFiles()
    {
        using var dialog = new OpenFileDialog { Multiselect = true, Title = "Chọn tệp đính kèm", RestoreDirectory = true };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        foreach (var path in dialog.FileNames)
        {
            if (files.Items.Cast<Entry>().Any(e => string.Equals(e.Path, path, StringComparison.OrdinalIgnoreCase))) continue;
            try { files.Items.Add(new Entry(path, new FileInfo(path).Length)); }
            catch (FileNotFoundException) { Notify(Result.Missing); }
            catch (Exception) { Notify(Result.Unreadable); }
        }
    }

    private void Notify(Result result)
    {
        status.Text = Notices.Describe(result);
        history.AppendText(Notices.Log(result) + Environment.NewLine);
    }

    private async Task SubmitAsync()
    {
        if (active != null) return;
        using var cancellation = new CancellationTokenSource();
        active = cancellation;
        editor.Enabled = reset.Enabled = send.Enabled = false;
        cancel.Enabled = progress.Visible = true;
        progress.Style = ProgressBarStyle.Marquee;
        void Report(string line)
        {
            if (InvokeRequired)
            {
                BeginInvoke(() => Report(line));
                return;
            }
            if (active != cancellation) return;
            status.Text = line;
            history.AppendText($"[{DateTime.Now:HH:mm:ss}] {line}{Environment.NewLine}");
        }
        try
        {
            var draft = new Draft(senderBox.Text, recipients.Text, cc.Text, bcc.Text, subject.Text,
                body.Text, files.Items.Cast<Entry>().Select(e => e.Path).ToArray());
            var result = await controller.SendAsync(draft, password.Text, cancellation.Token, Report);
            password.Clear();
            Notify(result);
            if (!closing && result != Result.Cancelled)
                MessageBox.Show(this, status.Text, Text, MessageBoxButtons.OK,
                    result == Result.Accepted ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }
        finally
        {
            password.Clear();
            active = null;
            editor.Enabled = reset.Enabled = send.Enabled = true;
            cancel.Enabled = progress.Visible = false;
            if (closing) Close();
        }
    }
}
