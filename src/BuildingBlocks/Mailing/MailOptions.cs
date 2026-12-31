using MailKit.Security;

namespace GhaylAI.Framework.Mailing;

public sealed class MailOptions
{
    public bool UseSendGrid { get; set; }
    public string? From { get; set; }
    public string? DisplayName { get; set; }
    public SmtpOptions? Smtp { get; set; }
    public SendGridOptions? SendGrid { get; set; }
}

public sealed class SmtpOptions
{
    public SmtpOptions()
    {
        // A configured port alone must never relax transport security.
        Security = SecureSocketOptions.StartTls;
    }

    public string? Host { get; set; }
    public int Port { get; set; }
    public string? UserName { get; set; }
    public string? Password { get; set; }
    public SecureSocketOptions Security { get; set; }
}

public sealed class SendGridOptions
{
    public string? ApiKey { get; set; }
    public string? From { get; set; }
    public string? DisplayName { get; set; }
}
