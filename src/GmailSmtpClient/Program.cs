using GmailSmtpClient.Forms;
using GmailSmtpClient.Services;

namespace GmailSmtpClient;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm(new SmtpEmailService()));
    }
}
