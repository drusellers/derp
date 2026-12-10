using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using DERP.Abstractions;
using MailKit.Net.Smtp;

namespace DERP.Email.Tests;

public sealed class SmtpSenderTests
{
    private static EmailMessage Message => new("sender@example.com", ["recipient@example.com"], "SMTP café", "Hello", "<p>Hello</p>");

    private sealed class Server : IAsyncDisposable
    {
        private readonly TcpListener listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource stop = new(TimeSpan.FromSeconds(15));
        private readonly Task run;
        public readonly X509Certificate2 Certificate;
        public readonly List<string> Commands = [];
        public string? Data;
        public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;
        public Server(bool startTls = false, bool rejectAuth = false, bool rejectRecipient = false, bool stall = false, bool noTls = false)
        {
            using var rsa = RSA.Create(2048);
            var request = new CertificateRequest("CN=localhost", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var san = new SubjectAlternativeNameBuilder(); san.AddIpAddress(IPAddress.Loopback); san.AddDnsName("localhost");
            request.CertificateExtensions.Add(san.Build());
            Certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
            listener.Start();
            run = Run();
            async Task Run()
            {
                try
                {
                    using var peer = await listener.AcceptTcpClientAsync(stop.Token);
                    Stream stream = peer.GetStream();
                    if (stall) { await Task.Delay(Timeout.Infinite, stop.Token); return; }
                    if (!startTls) stream = await Tls(stream);
                    using var initial = stream;
                    var reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
                    var writer = Writer(stream);
                    await writer.WriteLineAsync("220 local test SMTP");
                    while (await reader.ReadLineAsync(stop.Token) is { } line)
                    {
                        Commands.Add(line.StartsWith("AUTH ") ? "AUTH [redacted]" : line);
                        if (line.StartsWith("EHLO"))
                        {
                            await writer.WriteLineAsync("250-localhost");
                            if (startTls && stream is not SslStream && !noTls) await writer.WriteLineAsync("250-STARTTLS");
                            await writer.WriteLineAsync("250 AUTH PLAIN");
                        }
                        else if (line == "STARTTLS")
                        {
                            await writer.WriteLineAsync("220 Begin TLS");
                            reader.Dispose(); writer.Dispose();
                            stream = await Tls(stream);
                            reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true); writer = Writer(stream);
                        }
                        else if (line.StartsWith("AUTH")) await writer.WriteLineAsync(rejectAuth ? "535 credentials-secret-should-not-escape" : "235 Authenticated");
                        else if (line.StartsWith("RCPT")) await writer.WriteLineAsync(rejectRecipient ? "550 secret-server-reply" : "250 OK");
                        else if (line == "DATA")
                        {
                            await writer.WriteLineAsync("354 Continue");
                            var data = new StringBuilder();
                            while (await reader.ReadLineAsync(stop.Token) is { } body && body != ".") data.AppendLine(body);
                            Data = data.ToString();
                            await writer.WriteLineAsync("250 Accepted");
                        }
                        else if (line == "QUIT") { await writer.WriteLineAsync("221 Bye"); break; }
                        else await writer.WriteLineAsync("250 OK");
                    }
                    reader.Dispose(); writer.Dispose();
                    if (!ReferenceEquals(initial, stream)) await stream.DisposeAsync();
                }
                catch (Exception ex) when (ex is IOException or OperationCanceledException or System.Security.Authentication.AuthenticationException or SocketException) { }
            }
            async Task<Stream> Tls(Stream stream)
            {
                var tls = new SslStream(stream, leaveInnerStreamOpen: true);
                await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = Certificate }, stop.Token);
                return tls;
            }
        }
        private static StreamWriter Writer(Stream stream) => new(stream, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true, NewLine = "\r\n" };
        public SmtpOptions Options(bool startTls = false) => new() { Host = "127.0.0.1", Port = Port, Security = startTls ? "starttls" : "tls", From = "sender@example.com", TimeoutSeconds = 5 };
        // Test-only trust of an ephemeral certificate; the production constructor retains platform validation.
        public SmtpClient TrustedClient() => new() { ServerCertificateValidationCallback = (_, cert, _, _) => cert?.GetCertHashString() == Certificate.GetCertHashString() };
        public async ValueTask DisposeAsync() { await stop.CancelAsync(); listener.Stop(); await run; Certificate.Dispose(); stop.Dispose(); }
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task TLS_submission_and_password_authentication_use_shared_MIME(bool startTls)
    {
        await using var server = new Server(startTls);
        var options = server.Options(startTls); options.Authentication = "password"; options.UserName = "user"; options.Password = "secret";
        await new SmtpEmailSender(options, TimeProvider.System, server.TrustedClient).SendAsync(Message);
        Assert.That(server.Commands, Does.Contain("AUTH [redacted]"));
        Assert.That(server.Data, Does.Contain("multipart/alternative").And.Contain("Message-Id:"));
    }

    [Test]
    public async Task Unauthenticated_relay_does_not_authenticate()
    {
        await using var server = new Server();
        await new SmtpEmailSender(server.Options(), TimeProvider.System, server.TrustedClient).SendAsync(Message);
        Assert.That(server.Commands.Any(c => c.StartsWith("AUTH")), Is.False);
        Assert.That(server.Data, Is.Not.Null);
    }

    [Test]
    public async Task Production_certificate_validation_rejects_untrusted_certificate()
    {
        await using var server = new Server();
        Assert.ThrowsAsync<EmailDeliveryException>(() => new SmtpEmailSender(server.Options(), TimeProvider.System).SendAsync(Message));
        Assert.That(server.Data, Is.Null);
    }

    [Test]
    public async Task Required_STARTTLS_cannot_downgrade()
    {
        await using var server = new Server(startTls: true, noTls: true);
        Assert.ThrowsAsync<EmailDeliveryException>(() => new SmtpEmailSender(server.Options(true), TimeProvider.System, server.TrustedClient).SendAsync(Message));
        Assert.That(server.Data, Is.Null);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Authentication_and_recipient_failures_are_sanitized_without_fallback(bool auth)
    {
        await using var server = new Server(rejectAuth: auth, rejectRecipient: !auth);
        var options = server.Options(); options.Authentication = "password"; options.UserName = "user"; options.Password = "secret";
        var error = Assert.ThrowsAsync<EmailDeliveryException>(() => new SmtpEmailSender(options, TimeProvider.System, server.TrustedClient).SendAsync(Message));
        Assert.That(error!.ToString(), Does.Not.Contain("secret").And.Not.Contain("535").And.Not.Contain("550"));
        Assert.That(server.Data, Is.Null);
    }

    [Test]
    public async Task Deadline_and_caller_cancellation_bound_connection_handshake()
    {
        await using (var server = new Server(stall: true))
        {
            var options = server.Options(); options.TimeoutSeconds = 1;
            Assert.ThrowsAsync<EmailDeliveryException>(() => new SmtpEmailSender(options, TimeProvider.System).SendAsync(Message));
        }
        await using (var server = new Server(stall: true))
        {
            using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
            Assert.ThrowsAsync<OperationCanceledException>(() => new SmtpEmailSender(server.Options(), TimeProvider.System).SendAsync(Message, cancel.Token));
        }
    }

    [Test]
    public void Invalid_SMTP_settings_fail_before_network_access()
    {
        var options = new SmtpOptions { Host = "smtp.example.com", From = "sender@example.com" };
        options.Validate();
        options.Security = "auto"; Assert.Throws<InvalidOperationException>(options.Validate);
        options.Security = "starttls"; options.Authentication = "password"; Assert.Throws<InvalidOperationException>(options.Validate);
        options.UserName = "user"; options.Password = "secret"; options.TimeoutSeconds = 121; Assert.Throws<InvalidOperationException>(options.Validate);
        options.TimeoutSeconds = 30; options.From = "sender@example.com\r\nBcc: evil@example.com"; Assert.Throws<InvalidOperationException>(options.Validate);
    }
}
