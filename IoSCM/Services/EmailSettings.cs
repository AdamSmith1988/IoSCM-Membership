using MailKit.Security;

namespace IoSCM.Services;   // use your project's actual namespace

public class EmailSettings
{
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 25;
    public SecureSocketOptions Security { get; set; } = SecureSocketOptions.None;
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string FromAddress { get; set; } = "no-reply@ioscm.com";
    public string FromName { get; set; } = "IoSCM";
}