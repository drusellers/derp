using System.Net;
using System.Net.Sockets;
using DERP.Development;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Server.Kestrel.Transport.Sockets;
using Serilog;

namespace DERP.Web.Development;

internal sealed class WorktreeHttp(DevelopmentWorktree worktree, DevelopmentPorts ports)
{
    private readonly DevelopmentState state = new(worktree);
    private int? boundPort;

    public void Configure(IWebHostBuilder host)
    {
        if (!ports.UsesWorktreeBinding) return;
        var endpoint = new IPEndPoint(IPAddress.Loopback, 0);
        host.ConfigureKestrel(options => options.Listen(endpoint));
        host.UseSockets(options =>
        {
            var original = options.CreateBoundListenSocket;
            options.CreateBoundListenSocket = requested => ReferenceEquals(requested, endpoint)
                ? Bind(options.Backlog) : original(requested);
        });
    }

    private Socket Bind(int backlog)
    {
        SocketException? collision = null;
        foreach (var port in ports.Candidates(state.AssignedPort))
        {
            var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            try
            {
                socket.Bind(new IPEndPoint(IPAddress.Loopback, port));
                // Keep the actual listening socket. On platforms that defer a conflict until
                // listen(), catch it here too. Kestrel can safely call Listen again on this socket.
                socket.Listen(backlog);
                boundPort = port;
                return socket;
            }
            catch (SocketException error) when (error.SocketErrorCode is SocketError.AddressAlreadyInUse or SocketError.AccessDenied)
            {
                socket.Dispose();
                collision = error;
            }
            catch { socket.Dispose(); throw; }
        }
        throw new IOException(ports.ExplicitPort is { } configured
            ? $"Development:Port {configured} is {(collision?.SocketErrorCode == SocketError.AddressAlreadyInUse ? "already in use" : "unavailable")} on 127.0.0.1. Stop its listener or choose a different Development__Port."
            : $"No development HTTP port is available in {ports.Minimum}–{ports.Maximum}. Free a port or change Development__PortMin/Development__PortMax.", collision);
    }

    public void ReportWhenStarted(WebApplication app)
    {
        app.Lifetime.ApplicationStarted.Register(() =>
        {
            var urls = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()?.Addresses.ToArray();
            if (urls is not { Length: > 0 }) return;
            var database = DevelopmentConfiguration.DatabaseName(app.Configuration.GetConnectionString("Derp"));
            Log.Information("Development database {Database}; listening on {ListeningUrls}", database, string.Join(", ", urls));
            try
            {
                var path = state.Publish(database, ports, urls, boundPort);
                app.Lifetime.ApplicationStopping.Register(() =>
                {
                    try { File.Delete(path); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    { Log.Warning("Could not remove development diagnostics file {Path}", path); }
                });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { Log.Warning("Could not persist development listener state under {Worktree}", worktree.Root); }
        });
    }
}
