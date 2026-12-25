using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

namespace DormLink.Server.Services;

public sealed class LanDiscovery(IServer server, IHostApplicationLifetime lifetime, ILogger<LanDiscovery> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var socket = new UdpClient(5079);
            while (!stoppingToken.IsCancellationRequested)
            {
                var packet = await socket.ReceiveAsync(stoppingToken);
                if (!lifetime.ApplicationStarted.IsCancellationRequested || packet.Buffer.Length != 50) continue;
                var query = Encoding.ASCII.GetString(packet.Buffer);
                if (!query.StartsWith("DORMLINK_DISCOVER ", StringComparison.Ordinal) ||
                    !Guid.TryParseExact(query.AsSpan(18), "N", out _)) continue;
                var addresses = server.Features.Get<IServerAddressesFeature>()?.Addresses;
                if (addresses is null || !addresses.Contains("http://0.0.0.0:5079")) continue;
                var response = Encoding.ASCII.GetBytes("DORMLINK_READY " + query[18..]);
                await socket.SendAsync(response, packet.RemoteEndPoint, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        catch (SocketException ex) { logger.LogWarning(ex, "宿联局域网发现未启动"); }
    }
}
