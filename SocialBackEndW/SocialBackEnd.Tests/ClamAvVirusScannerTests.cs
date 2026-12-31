using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Options;
using SocialBackEnd.Infrastructure.ClamAv;

namespace SocialBackEnd.Tests;

/// <summary>Runs only when SOCIALTECH_TEST_CLAMAV names a ClamAV server, for example "localhost:3310".</summary>
public sealed class ClamAvFactAttribute : FactAttribute
{
    public static string? Server => Environment.GetEnvironmentVariable("SOCIALTECH_TEST_CLAMAV");

    public ClamAvFactAttribute()
    {
        if (string.IsNullOrEmpty(Server)) Skip = "SOCIALTECH_TEST_CLAMAV is not set.";
    }
}

public sealed class ClamAvVirusScannerTests
{
    // The harmless standard test virus, backwards: written normally it would make a virus scanner delete this file.
    private static readonly byte[] Eicar = Encoding.ASCII.GetBytes(string.Concat("*H+H$!ELIF-TSET-SURIVITNA-DRADNATS-RACIE$}7)CC7)^P(45XZP\\4[PA@%P!O5X".Reverse()));

    private static ClamAvVirusScanner Scanner(string host, int port) => new(Options.Create(new ClamAvOptions { Host = host, Port = port })) { ConnectPatience = TimeSpan.Zero };

    /// <summary>Only a clear "OK" means clean; a refusal or a broken connection must not.</summary>
    [Theory]
    [InlineData("stream: OK\0", null)]
    [InlineData("stream: Win.Test.EICAR_HDB-1 FOUND\0", "Win.Test.EICAR_HDB-1")]
    [InlineData("INSTREAM size limit exceeded. ERROR\0", "error")]
    [InlineData("", "error")]
    public async Task Reply_is_understood(string reply, string? expected)
    {
        using var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        var received = AnswerAsync(server, reply);
        var scan = Scanner("127.0.0.1", ((IPEndPoint)server.LocalEndpoint).Port).FindVirusAsync(new MemoryStream([1, 2, 3]));

        if (expected == "error") await Assert.ThrowsAsync<InvalidOperationException>(() => scan);
        else Assert.Equal(expected, await scan);
        Assert.Equal([.. "zINSTREAM\0"u8, 0, 0, 0, 3, 1, 2, 3, 0, 0, 0, 0], await received);
    }

    [Fact]
    public async Task Unreachable_server_is_an_error()
        => await Assert.ThrowsAsync<SocketException>(() => Scanner("127.0.0.1", 1).FindVirusAsync(new MemoryStream([1])));

    /// <summary>The real server finds the test virus, also and accepts 28 MB, close to the largest upload the API allows.</summary>
    [ClamAvFact]
    public async Task Real_server_finds_the_test_virus()
    {
        var address = ClamAvFactAttribute.Server!.Split(':');
        var scanner = Scanner(address[0], int.Parse(address[1]));
        Assert.Contains("eicar", await scanner.FindVirusAsync(new MemoryStream(Eicar)), StringComparison.OrdinalIgnoreCase);
        Assert.Null(await scanner.FindVirusAsync(new MemoryStream(new byte[28 * 1024 * 1024])));
    }

    /// <summary>Reads one whole request, answers it and closes the connection.</summary>
    private static async Task<byte[]> AnswerAsync(TcpListener server, string reply)
    {
        using var client = await server.AcceptTcpClientAsync();
        var stream = client.GetStream();
        var request = new byte[21];
        await stream.ReadExactlyAsync(request);
        await stream.WriteAsync(Encoding.ASCII.GetBytes(reply));
        return request;
    }
}
