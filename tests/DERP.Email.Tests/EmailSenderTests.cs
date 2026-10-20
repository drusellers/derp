using DERP.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MimeKit;

namespace DERP.Email.Tests;

public sealed class EmailSenderTests
{
    private string directory = null!;
    private static EmailMessage Message() => new("DERP <sender@example.com>", ["one@example.com", "Two <two@example.com>"],
        "Invoice — café", "Hello 🌍\nSecond line", "<p>Hello 🌍</p>");
    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.Parse("2026-01-01T12:00:00Z");
    }

    [SetUp]
    public void SetUp() => directory = Path.Combine(Path.GetTempPath(), "derp_email_test_" + Guid.NewGuid().ToString("N"));
    [TearDown]
    public void TearDown() { if (Directory.Exists(directory)) Directory.Delete(directory, true); }

    [Test]
    public async Task Null_discards_without_creating_a_directory()
    {
        await new NullEmailSender().SendAsync(Message());
        Assert.That(Directory.Exists(directory), Is.False);
    }

    [Test]
    public async Task Files_are_complete_unique_parseable_MIME_with_unicode_alternative_bodies_and_headers()
    {
        var sender = new FileSystemEmailSender(directory, new Clock());
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => sender.SendAsync(Message())));
        var files = Directory.GetFiles(directory);
        Assert.That(files.Length, Is.EqualTo(8));
        Assert.That(files.All(f => Path.GetExtension(f) == ".eml"), Is.True);
        var ids = new List<string>();
        foreach (var file in files)
        {
            using var mime = await MimeMessage.LoadAsync(file);
            Assert.That(mime.Subject, Is.EqualTo(Message().Subject));
            Assert.That(mime.From.Mailboxes.Single().Address, Is.EqualTo("sender@example.com"));
            Assert.That(mime.To.Mailboxes.Select(a => a.Address), Is.EqualTo(new[] { "one@example.com", "two@example.com" }));
            Assert.That(mime.TextBody!.Replace("\r\n", "\n").TrimEnd('\n'), Is.EqualTo(Message().TextBody));
            Assert.That(mime.HtmlBody!.TrimEnd('\r', '\n'), Is.EqualTo(Message().HtmlBody));
            Assert.That(mime.Date, Is.EqualTo(new Clock().GetUtcNow()));
            ids.Add(mime.MessageId!);
        }
        Assert.That(ids.Distinct().Count(), Is.EqualTo(8));
    }

    [Test]
    public void Invalid_messages_and_cancellation_never_publish_files()
    {
        var sender = new FileSystemEmailSender(directory, new Clock());
        foreach (var message in new[] { Message() with { Subject = "Hello\r\nBcc: evil@example.com" },
            Message() with { To = [] }, Message() with { From = "bad\r\nX: injected" } })
            Assert.ThrowsAsync<ArgumentException>(() => sender.SendAsync(message));
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.ThrowsAsync<OperationCanceledException>(() => sender.SendAsync(Message(), cts.Token));
        Assert.Throws<OperationCanceledException>(() => new NullEmailSender().SendAsync(Message(), cts.Token));
        Assert.That(Directory.Exists(directory), Is.False);
    }

    [Test]
    public async Task A_filesystem_failure_is_not_swallowed()
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "not-a-directory");
        await File.WriteAllTextAsync(path, "occupied");
        Assert.ThrowsAsync<IOException>(() => new FileSystemEmailSender(path, new Clock()).SendAsync(Message()));
        Assert.That(Directory.GetFiles(directory).Length, Is.EqualTo(1));
    }

    [Test]
    public async Task DI_uses_current_configuration_and_reloads_provider_and_directory_without_rebuilding()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        var services = new ServiceCollection();
        services.AddDerpEmail(config);
        await using var provider = services.BuildServiceProvider();
        var sender = provider.GetRequiredService<IEmailSender>();
        await sender.SendAsync(Message()); // Missing selection is safely null.
        Assert.That(Directory.Exists(directory), Is.False);
        config["Email:Provider"] = "filesystem";
        config["Email:Directory"] = directory;
        config.Reload();
        await sender.SendAsync(Message());
        Assert.That(Directory.GetFiles(directory, "*.eml").Length, Is.EqualTo(1));
        config["Email:Provider"] = "null";
        config.Reload();
        await sender.SendAsync(Message());
        Assert.That(Directory.GetFiles(directory, "*.eml").Length, Is.EqualTo(1));
        config["Email:Provider"] = "smtp";
        config.Reload();
        Assert.Throws<InvalidOperationException>(() => sender.SendAsync(Message()));
    }

    [TestCase("")]
    [TestCase("relative/path")]
    [TestCase("/tmp/mail\nother")]
    public void Filesystem_requires_an_explicit_absolute_single_line_path(string path) =>
        Assert.Throws<InvalidOperationException>(() => new EmailOptions { Provider = "filesystem", Directory = path }.Validate());
}
