using System;
using System.Threading.Tasks;
using System.Net;
using System.Net.Sockets;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.IO;

public static class SageHealthFixture
{
    public static async Task Serve(X509Certificate2 cert, string status, string json)
    {
        using var server = new TcpListener(IPAddress.Loopback,7243);
        server.Start();
        using var client = await server.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(6));
        using var tls = new SslStream(client.GetStream());
        await tls.AuthenticateAsServerAsync(cert);
        using var reader = new StreamReader(tls);
        while (!String.IsNullOrEmpty(await reader.ReadLineAsync())) {}
        var headers = "HTTP/1.1 " + status + "\r\nContent-Type: application/json\r\nLocation: https://localhost:7243/api/live\r\nConnection: close\r\nContent-Length: "+json.Length+"\r\n\r\n";
        await tls.WriteAsync(Encoding.ASCII.GetBytes(headers+json));
    }
}
