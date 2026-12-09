using BenchmarkDotNet.Attributes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using System.Net.WebSockets;
using System.Text.Json;
using WebSockets.Otp.Abstractions.Attributes;
using WebSockets.Otp.Abstractions.Endpoints;
using WebSockets.Otp.Core.Extensions;
using WebSockets.Otp.Core.Middleware;
using WebSockets.Otp.Core.Serializers;
using static WebSockets.Otp.Benchmark.MyCustomClient;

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

public sealed class MyCustomClient(WebSocket socket) : IDisposable
{
    private readonly JsonMessageSerializer _serializer = new(JsonSerializerOptions.Web);
    private readonly Memory<byte> _buffer = new byte[4096];

    public async Task HandshakeAsync()
    {
        var handshakeMessage = JsonSerializer.SerializeToUtf8Bytes(new { protocol = "json" });
        await socket.SendAsync(handshakeMessage, WebSocketMessageType.Text, true, default);
        await socket.ReceiveAsync(_buffer, default);
    }

    public sealed record LibResponse<TRes>(uint Id, TRes Value);

    public async Task<TRes> SendAsync<TReq, TRes>(string key, TReq req)
    {
        var reqBytes = JsonSerializer.SerializeToUtf8Bytes(new { id = 1, key, value = req }, JsonSerializerOptions.Web);
        await socket.SendAsync(reqBytes, WebSocketMessageType.Text, true, default);

        var data = await socket.ReceiveAsync(_buffer, default);
        var response = _serializer.Deserialize<LibResponse<TRes>>(_buffer[..data.Count]);
        return response!.Value;
    }

    public void Dispose() => socket.Dispose();
}

[MemoryDiagnoser]
public class WebSocketComparisonBenchmarks
{
    private TestServer _signalRServer = null!;
    private HubConnection _hubConnection = null!;

    private TestServer _myLibServer = null!;
    private MyCustomClient _myLibClient = null!;

    [GlobalSetup]
    public async Task Setup()
    {
        var srBuilder = WebApplication.CreateBuilder();
        srBuilder.WebHost.UseTestServer();
        srBuilder.Services.AddSignalR();
        var srApp = srBuilder.Build();
        srApp.MapHub<EchoHub>("/hub");
        await srApp.StartAsync();
        _signalRServer = srApp.GetTestServer();

        _hubConnection = new HubConnectionBuilder()
            .WithUrl("ws://localhost/hub", options =>
            {
                options.Transports = HttpTransportType.WebSockets;
                options.SkipNegotiation = true;
                options.WebSocketFactory = async (ctx, ct) =>
                {
                    var wsClient = _signalRServer.CreateWebSocketClient();
                    return await wsClient.ConnectAsync(ctx.Uri, ct);
                };
            })
            .Build();
        await _hubConnection.StartAsync();

        var libBuilder = WebApplication.CreateBuilder();
        libBuilder.WebHost.UseTestServer();
        libBuilder.Services.AddWsEndpoints();
        var libApp = libBuilder.Build();
        libApp.UseWebSockets();
        libApp.MapWsEndpoints("/ws");
        await libApp.StartAsync();
        _myLibServer = libApp.GetTestServer();

        var wsClient = _myLibServer.CreateWebSocketClient();
        var socket = await wsClient.ConnectAsync(new Uri("ws://localhost/ws"), default);
        _myLibClient = new MyCustomClient(socket);
        await _myLibClient.HandshakeAsync();
    }

    [Benchmark(Baseline = true)]
    public Task<MyResponse> SignalR_RequestResponse()
    {
        return _hubConnection.InvokeAsync<MyResponse>("Echo", new MyRequest("hello"));
    }

    [Benchmark]
    public Task<MyResponse> MyLib_RequestResponse()
    {
        return _myLibClient.SendAsync<MyRequest, MyResponse>("Echo", new MyRequest("hello"));
    }

    [GlobalCleanup]
    public async Task Cleanup()
    {
        await _hubConnection.DisposeAsync();
        _signalRServer.Dispose();

        _myLibClient.Dispose();
        _myLibServer.Dispose();
    }
}

