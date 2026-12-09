using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Columns;
using BenchmarkDotNet.Jobs;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Net.WebSockets;
using System.Text;
using WebSockets.Otp.Abstractions.Attributes;
using WebSockets.Otp.Abstractions.Endpoints;
using WebSockets.Otp.Core.Extensions;
using WebSockets.Otp.Core.Middleware;

namespace WebSockets.Otp.Benchmark;

public class EchoHub : Hub
{
    public Task<MyResponse> Echo(MyRequest request) => Task.FromResult(new MyResponse(request.Value));
}

[WsEndpoint("Echo")]
public class EchoEndpoint : WsEndpoint<MyRequest, MyResponse>
{
    public override Task<MyResponse> HandleAsync(MyRequest request, IEndpointContext context) =>
        Task.FromResult(new MyResponse(request.Value));
}

public sealed record MyRequest(string Value);
public sealed record MyResponse(string Value);

public sealed class RawWebSocketHarness(WebSocket socket) : IDisposable
{
    private readonly byte[] _receiveBuffer = new byte[4096];

    public async Task HandshakeAsync(ReadOnlyMemory<byte> handshakePayload)
    {
        await socket.SendAsync(handshakePayload, WebSocketMessageType.Text, endOfMessage: true, CancellationToken.None);
        await DrainMessageAsync();
    }

    public async Task SendAndReceiveAsync(ReadOnlyMemory<byte> requestPayload)
    {
        await socket.SendAsync(requestPayload, WebSocketMessageType.Text, endOfMessage: true, CancellationToken.None);
        await DrainMessageAsync();
    }

    private async Task DrainMessageAsync()
    {
        ValueWebSocketReceiveResult result;
        do
        {
            result = await socket.ReceiveAsync(_receiveBuffer.AsMemory(), CancellationToken.None);
        }
        while (!result.EndOfMessage);
    }

    public void Dispose() => socket.Dispose();
}

[MemoryDiagnoser]
[HideColumns(Column.Runtime)]
[SimpleJob(RuntimeMoniker.Net80, baseline: true)]
[SimpleJob(RuntimeMoniker.Net90)]
[SimpleJob(RuntimeMoniker.Net10_0)]
public class WebSocketComparisonBenchmarks
{
    private TestServer _signalRServer = null!;
    private RawWebSocketHarness _signalRClient = null!;

    private TestServer _myLibServer = null!;
    private RawWebSocketHarness _myLibClient = null!;

    private static readonly ReadOnlyMemory<byte> SignalRHandshake =
        Encoding.UTF8.GetBytes("{\"protocol\":\"json\",\"version\":1}\u001e");

    private static readonly ReadOnlyMemory<byte> SignalREchoRequest =
        Encoding.UTF8.GetBytes("{\"type\":1,\"invocationId\":\"1\",\"target\":\"Echo\",\"arguments\":[{\"value\":\"hello\"}]}\u001e");

    private static readonly ReadOnlyMemory<byte> MyLibHandshake =
        Encoding.UTF8.GetBytes("{\"protocol\":\"json\"}");

    private static readonly ReadOnlyMemory<byte> MyLibEchoRequest =
        Encoding.UTF8.GetBytes("{\"id\":1,\"key\":\"Echo\",\"value\":{\"value\":\"hello\"}}");

    [GlobalSetup]
    public async Task Setup()
    {
        //SignalR
        var srBuilder = WebApplication.CreateBuilder();
        srBuilder.Logging.ClearProviders();
        srBuilder.WebHost.UseTestServer();
        srBuilder.Services.AddSignalR();

        var srApp = srBuilder.Build();
        srApp.MapHub<EchoHub>("/hub");
        await srApp.StartAsync();

        _signalRServer = srApp.GetTestServer();
        var srSocket = await _signalRServer.CreateWebSocketClient().ConnectAsync(new Uri("ws://localhost/hub"), CancellationToken.None);
        _signalRClient = new RawWebSocketHarness(srSocket);
        await _signalRClient.HandshakeAsync(SignalRHandshake);

        //WebSockets.Otp
        var libBuilder = WebApplication.CreateBuilder();
        libBuilder.Logging.ClearProviders();
        libBuilder.WebHost.UseTestServer();
        libBuilder.Services.AddWsEndpoints();

        var libApp = libBuilder.Build();
        libApp.UseWebSockets();
        libApp.MapWsEndpoints("/ws");
        await libApp.StartAsync();

        _myLibServer = libApp.GetTestServer();
        var libSocket = await _myLibServer.CreateWebSocketClient().ConnectAsync(new Uri("ws://localhost/ws"), CancellationToken.None);
        _myLibClient = new RawWebSocketHarness(libSocket);
        await _myLibClient.HandshakeAsync(MyLibHandshake);
    }

    [Benchmark(Baseline = true)]
    public Task SignalR()
    {
        return _signalRClient.SendAndReceiveAsync(SignalREchoRequest);
    }

    [Benchmark]
    public Task WebSocketsOtp()
    {
        return _myLibClient.SendAndReceiveAsync(MyLibEchoRequest);
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _signalRClient.Dispose();
        _signalRServer.Dispose();

        _myLibClient.Dispose();
        _myLibServer.Dispose();
    }
}
