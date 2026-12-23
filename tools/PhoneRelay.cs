using System.Net;
using System.Net.Sockets;
using System.Text;

var local = IPAddress.Parse(args[0]);
var phone = IPAddress.Parse(args[1]);
var listener = new TcpListener(local, 8081);
listener.Start();
using var ttl = new CancellationTokenSource(TimeSpan.FromHours(24));
try
{
    while (!ttl.IsCancellationRequested)
    {
        var client = await listener.AcceptTcpClientAsync(ttl.Token);
        var peer = (IPEndPoint)client.Client.RemoteEndPoint!;
        if (!peer.Address.Equals(phone)) { client.Dispose(); continue; }
        _ = Forward(client, peer, ttl.Token);
    }
}
catch (OperationCanceledException) { }
finally { listener.Stop(); }

async Task Forward(TcpClient client, IPEndPoint peer, CancellationToken token)
{
    using var incoming = client;
    using var upstream = new TcpClient();
    try
    {
        await upstream.ConnectAsync(IPAddress.Loopback, 18081, token);
        var source = incoming.GetStream();
        var target = upstream.GetStream();
        var header = $"PROXY TCP4 {peer.Address} {local} {peer.Port} 8081\r\n";
        await target.WriteAsync(Encoding.ASCII.GetBytes(header), token);
        await Task.WhenAny(source.CopyToAsync(target, token), target.CopyToAsync(source, token));
    }
    catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException)
    {
        Console.Error.WriteLine(ex.Message);
    }
}
