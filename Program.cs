using SmtpServer;
using SmtpServer.ComponentModel;
using System.Threading;
using SmtpServer.Storage;
using SmtpServer.Protocol;
using System.Buffers;
using MimeKit;
using System;
using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.ComponentModel;
using System.Text;

Console.WriteLine("PocketBook SMTP Relay Server is running...");

// config
int server_port = Convert.ToInt32(Environment.GetEnvironmentVariable("PBRELAY_PORT") ?? "2525");
string smtp_server = Environment.GetEnvironmentVariable("PBRELAY_SMTP_SERVER") ?? "smtp.example.com";
int smtp_port = Convert.ToInt32(Environment.GetEnvironmentVariable("PBRELAY_SMTP_PORT") ?? "465");
string smtp_user = Environment.GetEnvironmentVariable("PBRELAY_SMTP_USER") ?? "user";
string smtp_password = Environment.GetEnvironmentVariable("PBRELAY_SMTP_PASSWORD") ?? "password";
bool use_ssl = (Environment.GetEnvironmentVariable("PBRELAY_SMTP_USE_SSL") ?? "true").ToLower() == "true";

Console.WriteLine($"Listening on port {server_port}...");
Console.WriteLine($"Forwarding to SMTP server: {smtp_server}:{smtp_port} (SSL: {use_ssl})");

var options = new SmtpServerOptionsBuilder()
    .ServerName("localhost")
    .Endpoint(builder =>
        builder
            .Port(server_port, false)
            .AllowUnsecureAuthentication(true))
    .Build();

RelayMessageStore rms = new RelayMessageStore();
rms.smtp_server = smtp_server;
rms.smtp_port = smtp_port;
rms.smtp_user = smtp_user;
rms.smtp_password = smtp_password;
rms.use_ssl = use_ssl;

var serviceProvider = new ServiceProvider();
serviceProvider.Add(rms);

var smtpServer = new SmtpServer.SmtpServer(options, serviceProvider);
await smtpServer.StartAsync(CancellationToken.None);

public class RelayMessageStore : MessageStore
{
    public string smtp_server = "smtp.example.com";
    public int smtp_port = 465;
    public string smtp_user = "";
    public string smtp_password = "";
    public bool use_ssl = false;

    public string ConvertToAscii(string input)
    {
        byte[] asciiBytes = Encoding.ASCII.GetBytes(input);
        return Encoding.ASCII.GetString(asciiBytes);
    }

    public override async Task<SmtpResponse> SaveAsync(ISessionContext context, IMessageTransaction transaction, ReadOnlySequence<byte> buffer, CancellationToken cancellationToken)
    {
        await using var stream = new MemoryStream();

        var position = buffer.GetPosition(0);
        while (buffer.TryGet(ref position, out var memory))
        {
            await stream.WriteAsync(memory, cancellationToken);
        }

        stream.Position = 0;

        MimeKit.MimeMessage message = await MimeKit.MimeMessage.LoadAsync(stream, cancellationToken);
        
        Console.WriteLine("Received email from: " + message.From);
        Console.WriteLine("Recipients: " + string.Join(", ", message.To));
        Console.WriteLine("Subject: " + message.Subject);
        Console.WriteLine("Body: " + message.TextBody);
        Console.WriteLine("Attachments: " + (message.Attachments != null ? string.Join(", ", message.Attachments.Select(a => a.ContentDisposition?.FileName ?? "unknown")) : "none"));

        if (message.Attachments == null || !message.Attachments.Any())
        {
            return SmtpResponse.MailboxUnavailable;
        }

        foreach (var attachment in message.Attachments)
        {
            if (attachment.ContentDisposition != null && attachment.ContentDisposition.FileName != null)
            {
                string extension = attachment.ContentDisposition.FileName.Split('.').LastOrDefault() ?? "epub";
                string fn = ConvertToAscii(attachment.ContentDisposition.FileName).Substring(0, attachment.ContentDisposition.FileName.Length - (extension?.Length ?? 0) - 1);
                fn = fn.Replace(".", "").Replace(",", "").Replace(" ", "_") + "." + extension;
                
                if (fn != attachment.ContentDisposition.FileName)
                {
                    Console.WriteLine("Original: " + attachment.ContentDisposition.FileName);
                    Console.WriteLine("Fixed:    " + fn);
                    attachment.ContentDisposition.FileName = fn;
                }
            }
        }

        try {
            Console.WriteLine("Forwarding email with fixed filenames...");
            var smtp = new MailKit.Net.Smtp.SmtpClient();
            smtp.Connect(smtp_server, smtp_port, use_ssl ? MailKit.Security.SecureSocketOptions.SslOnConnect : MailKit.Security.SecureSocketOptions.Auto);
            smtp.Authenticate(smtp_user, smtp_password);
            smtp.Send(message);
            smtp.Disconnect(true);
        } catch (Exception ex) {
            Console.WriteLine("Error sending email: " + ex.Message);
            return SmtpResponse.TransactionFailed;
        }
        Console.WriteLine("Email forwarded successfully.");

        return SmtpResponse.Ok;
    }
}
