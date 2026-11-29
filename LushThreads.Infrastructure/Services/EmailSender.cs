using Microsoft.AspNetCore.Identity.UI.Services;
using MailKit.Net.Smtp;
using MimeKit;
using MimeKit.Text;
using Microsoft.Extensions.Configuration;

namespace LushThreads.Infrastructure.Services
{
    public class EmailSender : IEmailSender
    {
        private readonly string _host;
        private readonly int _port;
        private readonly string _username;
        private readonly string _password;
        private readonly string _fromAddress;
        private readonly int _timeoutMs;

        public EmailSender(IConfiguration config)
        {
            _host = config["GoogleSMTP:Host"] ?? string.Empty;
            _port = config.GetValue<int?>("GoogleSMTP:Port") ?? 587;
            _username = config["GoogleSMTP:Username"] ?? string.Empty;
            _password = config["GoogleSMTP:Password"] ?? string.Empty;
            _fromAddress = config["GoogleSMTP:FromEmail"] ?? "LushThreads15@gmail.com";
            _timeoutMs = config.GetValue<int?>("GoogleSMTP:TimeoutMs") ?? 15000;
        }

        public async Task SendEmailAsync(string email, string subject, string htmlMessage)
        {
            if (string.IsNullOrWhiteSpace(_host) || string.IsNullOrWhiteSpace(_username) || string.IsNullOrWhiteSpace(_password))
            {
                throw new InvalidOperationException("SMTP configuration (GoogleSMTP) is incomplete.");
            }

            var emailMessage = new MimeMessage();

            // Set From address
            emailMessage.From.Add(new MailboxAddress("LushThreads", _fromAddress));

            // Set To address
            emailMessage.To.Add(MailboxAddress.Parse(email));

            // Set subject and body
            emailMessage.Subject = subject;
            emailMessage.Body = new TextPart(TextFormat.Html)
            {
                Text = htmlMessage
            };

            using var client = new SmtpClient
            {
                Timeout = _timeoutMs
            };

            // Connect to Google's SMTP server
            await client.ConnectAsync(_host, _port, MailKit.Security.SecureSocketOptions.StartTls);

            // Authenticate with credentials
            await client.AuthenticateAsync(_username, _password);

            // Send email
            await client.SendAsync(emailMessage);

            // Disconnect
            await client.DisconnectAsync(true);
        }
    }
}