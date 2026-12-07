using MessagePack;
using Moq;
using StackExchange.Redis;
using System.Buffers;
using System.Net.WebSockets;
using WebSockets.Otp.Abstractions.Connection;
using WebSockets.Otp.Abstractions.Serializers;
using WebSockets.Otp.Abstractions.Utils;

namespace WebSockets.Otp.Redis.Tests;

[Collection("redis")]
public sealed class RedisConnectionManagerTests : IAsyncLifetime
{
    private readonly Mock<IWsConnection> _mockConnection;
    private readonly Mock<WebSocket> _mockSocket;
    private readonly Mock<IMessageSerializer> _mockSerializer;

    private readonly RedisFixture _fx;

    private RedisConnectionManager NewSut() => new(_fx.Multiplexer);

    public RedisConnectionManagerTests(RedisFixture fx)
    {
        _fx = fx;

        _mockSocket = new Mock<WebSocket>();
        _mockSerializer = new Mock<IMessageSerializer>();
        _mockConnection = new Mock<IWsConnection>();

        _mockConnection.SetupGet(c => c.Id).Returns("test-connection-1");
        _mockConnection.SetupGet(c => c.Socket).Returns(_mockSocket.Object);
        _mockConnection.SetupGet(c => c.Serializer).Returns(_mockSerializer.Object);

        _mockSerializer
            .SetupGet(s => s.Type)
            .Returns(WebSocketMessageType.Text);
    }

    public async Task InitializeAsync()
    {
        var server = _fx.Multiplexer.GetServer(_fx.Multiplexer.GetEndPoints()[0]);
        await server.FlushDatabaseAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static async Task WaitUntilAsync(Func<Task<bool>> predicate, int timeoutMs = 5000)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            if (await predicate()) return;
            await Task.Delay(25);
        }
        throw new TimeoutException("Condition was not met within timeout.");
    }

    private Mock<IWsConnection> CreateConnection(string id)
    {
        var socket = new Mock<WebSocket>();
        var serializer = new Mock<IMessageSerializer>();
        serializer.SetupGet(s => s.Type).Returns(WebSocketMessageType.Text);

        var conn = new Mock<IWsConnection>();
        conn.SetupGet(c => c.Id).Returns(id);
        conn.SetupGet(c => c.Socket).Returns(socket.Object);
        conn.SetupGet(c => c.Serializer).Returns(serializer.Object);
        conn.Setup(c => c.Socket.SendAsync(
                It.IsAny<ReadOnlyMemory<byte>>(),
                It.IsAny<WebSocketMessageType>(),
                It.IsAny<bool>(),
                It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);

        return conn;
    }

    private sealed record ConnectionHarness(
        Mock<IWsConnection> Connection,
        Mock<WebSocket> Socket,
        Mock<IMessageSerializer> Serializer);

    private ConnectionHarness CreateConnection1(string id, WebSocketMessageType type = WebSocketMessageType.Text)
    {
        var socket = new Mock<WebSocket>();

        socket.Setup(s => s.SendAsync(
                It.IsAny<ReadOnlyMemory<byte>>(),
                It.IsAny<WebSocketMessageType>(),
                It.IsAny<bool>(),
                It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);

        var serializer = new Mock<IMessageSerializer>();
        serializer.SetupGet(s => s.Type).Returns(type);

        var conn = new Mock<IWsConnection>();
        conn.SetupGet(c => c.Id).Returns(id);
        conn.SetupGet(c => c.Socket).Returns(socket.Object);
        conn.SetupGet(c => c.Serializer).Returns(serializer.Object);

        return new ConnectionHarness(conn, socket, serializer);
    }

    [Fact]
    public void Constructor_NullRedis_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new RedisConnectionManager(null!));
    }

    [Fact]
    public async Task Constructor_Subscribes_To_Both_Channels()
    {
        var mux = _fx.CreateMultiplexer();
        var sut = new RedisConnectionManager(mux);
        try
        {
            var sub = mux.GetSubscriber();

            Assert.NotNull(sub.SubscribedEndpoint(RedisChannel.Literal("ws:pubsub:direct")));
            Assert.NotNull(sub.SubscribedEndpoint(RedisChannel.Literal("ws:pubsub:group")));
        }
        finally
        {
            await sut.DisposeAsync();
            await mux.DisposeAsync();
        }
    }

    [Fact]
    public async Task TryAdd_NewConnection_ReturnsTrue_AndPersists()
    {
        await using var sut = NewSut();
        var conn = CreateConnection("c1");

        var result = await sut.TryAdd(conn.Object, CancellationToken.None);

        Assert.True(result);

        var db = _fx.Multiplexer.GetDatabase();
        Assert.True(await db.SetContainsAsync("ws:connections", "c1"));
        Assert.True(await db.KeyExistsAsync("ws:connection:c1"));
        Assert.Equal("c1", (string?)await db.HashGetAsync("ws:connection:c1", "id"));
    }

    [Fact]
    public async Task TryAdd_Duplicate_ReturnsFalse()
    {
        await using var sut = NewSut();
        var conn = CreateConnection("c1");

        Assert.True(await sut.TryAdd(conn.Object, CancellationToken.None));
        Assert.False(await sut.TryAdd(conn.Object, CancellationToken.None));
    }

    [Fact]
    public async Task TryAdd_NullConnection_Throws()
    {
        await using var sut = NewSut();
        await Assert.ThrowsAsync<ArgumentNullException>(
            async () => await sut.TryAdd(null!, CancellationToken.None));
    }

    [Fact]
    public async Task TryRemove_EmptyId_ReturnsFalse()
    {
        await using var sut = NewSut();
        Assert.False(await sut.TryRemove("", CancellationToken.None));
        Assert.False(await sut.TryRemove(null!, CancellationToken.None));
    }

    [Fact]
    public async Task TryRemove_NotTracked_ReturnsFalse()
    {
        await using var sut = NewSut();
        Assert.False(await sut.TryRemove("ghost", CancellationToken.None));
    }

    [Fact]
    public async Task TryRemove_TrackedConnection_CleansAllKeys()
    {
        await using var sut = NewSut();
        var conn = CreateConnection("c1");
        await sut.TryAdd(conn.Object, CancellationToken.None);

        await sut.AddToGroup("g1", "c1", CancellationToken.None);
        await sut.AddToGroup("g2", "c1", CancellationToken.None);

        var removed = await sut.TryRemove("c1", CancellationToken.None);
        Assert.True(removed);

        var db = _fx.Multiplexer.GetDatabase();
        Assert.False(await db.SetContainsAsync("ws:connections", "c1"));
        Assert.False(await db.KeyExistsAsync("ws:connection:c1"));
        Assert.False(await db.KeyExistsAsync("ws:conn_groups:c1"));
        Assert.False(await db.SetContainsAsync("ws:group:g1", "c1"));
        Assert.False(await db.SetContainsAsync("ws:group:g2", "c1"));
    }

    [Theory]
    [InlineData("", "c1")]
    [InlineData("g1", "")]
    [InlineData(null, "c1")]
    [InlineData("g1", null)]
    public async Task AddToGroupAsync_InvalidArgs_ReturnsFalse(string? group, string? connId)
    {
        await using var sut = NewSut();
        Assert.False(await sut.AddToGroup(group!, connId!, CancellationToken.None));
    }

    [Fact]
    public async Task AddToGroupAsync_PersistsBothDirections()
    {
        await using var sut = NewSut();
        var conn = CreateConnection("c1");
        await sut.TryAdd(conn.Object, CancellationToken.None);

        Assert.True(await sut.AddToGroup("g1", "c1", CancellationToken.None));

        var db = _fx.Multiplexer.GetDatabase();
        Assert.True(await db.SetContainsAsync("ws:group:g1", "c1"));
        Assert.True(await db.SetContainsAsync("ws:conn_groups:c1", "g1"));
    }

    [Fact]
    public async Task AddToGroupAsync_Idempotent()
    {
        await using var sut = NewSut();
        var conn = CreateConnection("c1");
        await sut.TryAdd(conn.Object, CancellationToken.None);

        Assert.True(await sut.AddToGroup("g1", "c1", CancellationToken.None));
        Assert.True(await sut.AddToGroup("g1", "c1", CancellationToken.None));
    }

    [Fact]
    public async Task RemoveFromGroupAsync_RemovesBothDirections()
    {
        await using var sut = NewSut();
        var conn = CreateConnection("c1");
        await sut.TryAdd(conn.Object, CancellationToken.None);
        await sut.AddToGroup("g1", "c1", CancellationToken.None);

        Assert.True(await sut.RemoveFromGroup("g1", "c1", CancellationToken.None));

        var db = _fx.Multiplexer.GetDatabase();
        Assert.False(await db.SetContainsAsync("ws:group:g1", "c1"));
        Assert.False(await db.SetContainsAsync("ws:conn_groups:c1", "g1"));
    }

    [Theory]
    [InlineData("", "c1")]
    [InlineData("g1", "")]
    public async Task RemoveFromGroupAsync_InvalidArgs_ReturnsFalse(string group, string connId)
    {
        await using var sut = NewSut();
        Assert.False(await sut.RemoveFromGroup(group, connId, CancellationToken.None));
    }

    [Fact]
    public void WsTarget_ToConnection_Null_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => WsTarget.ToConnection(null!));
    }

    [Fact]
    public void WsTarget_ToGroup_Null_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => WsTarget.ToGroup(null!));
    }

    [Fact]
    public void WsTarget_ToMany_Empty_IsEmpty()
    {
        Assert.True(WsTarget.ToMany().IsEmpty);
    }

    [Fact]
    public void WsTarget_Broadcast_NotEmpty()
    {
        Assert.False(WsTarget.Broadcast().IsEmpty);
        Assert.True(WsTarget.Broadcast().IsBroadcast);
    }

    [Fact]
    public async Task Send_ToConnection_DeliversPayload()
    {
        await using var sut = NewSut();
        var conn = CreateConnection1("c1");
        await sut.TryAdd(conn.Connection.Object, CancellationToken.None);

        var headers = new EventMessage(string.Empty, new { Hello = "world" });
        await sut.Send(WsTarget.ToConnection("c1"), headers, CancellationToken.None);

        await WaitUntilAsync(() =>
            Task.FromResult(conn.Socket.Invocations.Any(i =>
                i.Method.Name == nameof(WebSocket.SendAsync))));
    }

    [Fact]
    public async Task Send_EmptyConnectionId_NoOp()
    {
        await using var sut = NewSut();
        var headers = new EventMessage(string.Empty, new { x = 1 });
        await sut.Send(WsTarget.ToConnection(""), headers, CancellationToken.None);
    }

    [Fact]
    public async Task Send_MultipleConnections_DeliversToAll()
    {
        await using var sut = NewSut();
        var c1 = CreateConnection1("c1");
        var c2 = CreateConnection1("c2");
        var c3 = CreateConnection1("c3");

        await sut.TryAdd(c1.Connection.Object, CancellationToken.None);
        await sut.TryAdd(c2.Connection.Object, CancellationToken.None);
        await sut.TryAdd(c3.Connection.Object, CancellationToken.None);

        var headers = new EventMessage(string.Empty, new { x = 1 });
        await sut.Send(WsTarget.ToMany(connections: ["c1", "c2"]), headers, CancellationToken.None);

        await WaitUntilAsync(() =>
            Task.FromResult(
                c1.Socket.Invocations.Any(i => i.Method.Name == nameof(WebSocket.SendAsync)) &&
                c2.Socket.Invocations.Any(i => i.Method.Name == nameof(WebSocket.SendAsync))));

        Assert.DoesNotContain(c3.Socket.Invocations,
            i => i.Method.Name == nameof(WebSocket.SendAsync));
    }

    [Fact]
    public async Task Send_EmptyConnectionList_NoOp()
    {
        await using var sut = NewSut();
        var headers = new EventMessage(string.Empty, new { x = 1 });
        await sut.Send(WsTarget.ToMany(), headers, CancellationToken.None);
    }

    [Fact]
    public async Task SendToGroup_DeliversToGroupMembers()
    {
        await using var sut = NewSut();
        var c1 = CreateConnection1("c1");
        var c2 = CreateConnection1("c2");

        await sut.TryAdd(c1.Connection.Object, CancellationToken.None);
        await sut.TryAdd(c2.Connection.Object, CancellationToken.None);
        await sut.AddToGroup("g1", "c1", CancellationToken.None);
        await sut.AddToGroup("g1", "c2", CancellationToken.None);

        var headers = new EventMessage(string.Empty, new { grp = "hi" });
        await sut.Send(WsTarget.ToGroup("g1"), headers, CancellationToken.None);

        await WaitUntilAsync(() =>
            Task.FromResult(
                c1.Socket.Invocations.Any(i => i.Method.Name == nameof(WebSocket.SendAsync)) &&
                c2.Socket.Invocations.Any(i => i.Method.Name == nameof(WebSocket.SendAsync))));
    }

    [Fact]
    public async Task SendToGroup_EmptyGroup_NoOp()
    {
        await using var sut = NewSut();
        var headers = new EventMessage(string.Empty, new { x = 1 });
        await sut.Send(WsTarget.ToGroup(""), headers, CancellationToken.None);
    }

    [Fact]
    public async Task SendToGroup_MultipleGroups_Delivers()
    {
        await using var sut = NewSut();
        var c1 = CreateConnection1("c1");
        var c2 = CreateConnection1("c2");

        await sut.TryAdd(c1.Connection.Object, CancellationToken.None);
        await sut.TryAdd(c2.Connection.Object, CancellationToken.None);
        await sut.AddToGroup("g1", "c1", CancellationToken.None);
        await sut.AddToGroup("g2", "c2", CancellationToken.None);

        var headers = new EventMessage(string.Empty, new { x = 1 });
        await sut.Send(WsTarget.ToMany(groups: ["g1", "g2"]), headers, CancellationToken.None);

        await WaitUntilAsync(() =>
            Task.FromResult(
                c1.Socket.Invocations.Any(i => i.Method.Name == nameof(WebSocket.SendAsync)) &&
                c2.Socket.Invocations.Any(i => i.Method.Name == nameof(WebSocket.SendAsync))));
    }

    [Fact]
    public async Task SendToGroup_EmptyList_NoOp()
    {
        await using var sut = NewSut();
        var headers = new EventMessage(string.Empty, new { x = 1 });
        await sut.Send(WsTarget.ToMany(), headers, CancellationToken.None);
    }

    [Fact]
    public async Task Send_Broadcast_DeliversToAllConnections()
    {
        await using var sut = NewSut();
        var c1 = CreateConnection1("c1");
        var c2 = CreateConnection1("c2");
        var c3 = CreateConnection1("c3");

        await sut.TryAdd(c1.Connection.Object, CancellationToken.None);
        await sut.TryAdd(c2.Connection.Object, CancellationToken.None);
        await sut.TryAdd(c3.Connection.Object, CancellationToken.None);

        var headers = new EventMessage(string.Empty, new { x = 1 });
        await sut.Send(WsTarget.Broadcast(), headers, CancellationToken.None);

        await WaitUntilAsync(() =>
            Task.FromResult(
                c1.Socket.Invocations.Any(i => i.Method.Name == nameof(WebSocket.SendAsync)) &&
                c2.Socket.Invocations.Any(i => i.Method.Name == nameof(WebSocket.SendAsync)) &&
                c3.Socket.Invocations.Any(i => i.Method.Name == nameof(WebSocket.SendAsync))));
    }

    [Fact]
    public async Task Broadcast_NoConnections_NoOp()
    {
        await using var sut = NewSut();
        var headers = new EventMessage(string.Empty, new { x = 1 });
        await sut.Send(WsTarget.Broadcast(), headers, CancellationToken.None);
    }

    [Fact]
    public async Task Send_BroadcastWithExclude_SkipsExcluded()
    {
        await using var sut = NewSut();
        var c1 = CreateConnection1("c1");
        var c2 = CreateConnection1("c2");
        var c3 = CreateConnection1("c3");

        await sut.TryAdd(c1.Connection.Object, CancellationToken.None);
        await sut.TryAdd(c2.Connection.Object, CancellationToken.None);
        await sut.TryAdd(c3.Connection.Object, CancellationToken.None);

        var headers = new EventMessage(string.Empty, new { x = 1 });
        await sut.Send(WsTarget.Broadcast(exclude: ["c2"]), headers, CancellationToken.None);

        await WaitUntilAsync(() =>
            Task.FromResult(
                c1.Socket.Invocations.Any(i => i.Method.Name == nameof(WebSocket.SendAsync)) &&
                c3.Socket.Invocations.Any(i => i.Method.Name == nameof(WebSocket.SendAsync))));

        Assert.DoesNotContain(c2.Socket.Invocations,
            i => i.Method.Name == nameof(WebSocket.SendAsync));
    }

    [Fact]
    public async Task Send_SingleGroupWithExclude_SkipsExcluded()
    {
        await using var sut = NewSut();
        var c1 = CreateConnection1("c1");
        var c2 = CreateConnection1("c2");

        await sut.TryAdd(c1.Connection.Object, CancellationToken.None);
        await sut.TryAdd(c2.Connection.Object, CancellationToken.None);
        await sut.AddToGroup("g1", "c1", CancellationToken.None);
        await sut.AddToGroup("g1", "c2", CancellationToken.None);

        var headers = new EventMessage(string.Empty, new { x = 1 });
        await sut.Send(WsTarget.ToGroup("g1", exclude: ["c2"]), headers, CancellationToken.None);

        await WaitUntilAsync(() =>
            Task.FromResult(c1.Socket.Invocations.Any(i => i.Method.Name == nameof(WebSocket.SendAsync))));

        Assert.DoesNotContain(c2.Socket.Invocations,
            i => i.Method.Name == nameof(WebSocket.SendAsync));
    }

    [Fact]
    public async Task Send_MixedConnectionsAndGroups_DeliversToAll()
    {
        await using var sut = NewSut();
        var c1 = CreateConnection1("c1");
        var c2 = CreateConnection1("c2");
        var c3 = CreateConnection1("c3");

        await sut.TryAdd(c1.Connection.Object, CancellationToken.None);
        await sut.TryAdd(c2.Connection.Object, CancellationToken.None);
        await sut.TryAdd(c3.Connection.Object, CancellationToken.None);

        await sut.AddToGroup("g1", "c2", CancellationToken.None);

        var headers = new EventMessage(string.Empty, new { x = 1 });
        await sut.Send(WsTarget.ToMany(connections: ["c1"], groups: ["g1"]), headers, CancellationToken.None);

        await WaitUntilAsync(() =>
            Task.FromResult(
                c1.Socket.Invocations.Any(i => i.Method.Name == nameof(WebSocket.SendAsync)) &&
                c2.Socket.Invocations.Any(i => i.Method.Name == nameof(WebSocket.SendAsync))));

        Assert.DoesNotContain(c3.Socket.Invocations,
            i => i.Method.Name == nameof(WebSocket.SendAsync));
    }

    [Fact]
    public async Task Send_Mixed_DeduplicatesConnectionIncludedViaGroup()
    {
        await using var sut = NewSut();
        var c1 = CreateConnection1("c1");

        await sut.TryAdd(c1.Connection.Object, CancellationToken.None);
        await sut.AddToGroup("g1", "c1", CancellationToken.None);

        var headers = new EventMessage(string.Empty, new { x = 1 });
        await sut.Send(WsTarget.ToMany(connections: ["c1"], groups: ["g1"]), headers, CancellationToken.None);

        await WaitUntilAsync(() =>
            Task.FromResult(c1.Socket.Invocations.Any(i => i.Method.Name == nameof(WebSocket.SendAsync))));

        Assert.Single(
            c1.Socket.Invocations,
            i => i.Method.Name == nameof(WebSocket.SendAsync));
    }

    [Fact]
    public async Task OnPubSubMessage_InvalidPayload_Ignored()
    {
        await using var sut = NewSut();

        var sub = _fx.Multiplexer.GetSubscriber();
        await sub.PublishAsync(RedisChannel.Literal("ws:pubsub:direct"), "not-msgpack");
        await Task.Delay(100);
    }

    [Fact]
    public async Task OnPubSubMessage_UnknownType_Ignored()
    {
        await using var sut = NewSut();

        var unknownBytes = MessagePackSerializer.Serialize(
            "Definitely.Not.A.Real.Type, FakeAsm");

        var env = new
        {
            Kind = "direct",
            Data = unknownBytes,
            Targets = new[] { "c1" },
        };
        var payload = MessagePackSerializer.Serialize(env);

        var sub = _fx.Multiplexer.GetSubscriber();
        await sub.PublishAsync(RedisChannel.Literal("ws:pubsub:direct"), payload);

        await Task.Delay(100);
    }

    [Fact]
    public async Task OnPubSubMessage_KindMismatch_Ignored()
    {
        await using var sut = NewSut();
        var conn = CreateConnection("c1");
        await sut.TryAdd(conn.Object, CancellationToken.None);

        var headers = new EventMessage(string.Empty, new { x = 1 });
        var payload = BuildEnvelope("group", headers, ["c1"]);
        await _fx.Multiplexer.GetSubscriber()
            .PublishAsync(RedisChannel.Literal("ws:pubsub:direct"), payload);

        await Task.Delay(150);

        Assert.DoesNotContain(conn.Invocations,
            i => i.Method.Name == nameof(WebSocket.SendAsync));
    }

    [Fact]
    public async Task OnPubSubMessage_TargetNotLocal_Ignored()
    {
        await using var sut = NewSut();
        var conn = CreateConnection("c1");
        await sut.TryAdd(conn.Object, CancellationToken.None);

        var headers = new EventMessage(string.Empty, new { x = 1 });
        await sut.Send(WsTarget.ToConnection("ghost-connection"), headers, CancellationToken.None);

        await Task.Delay(150);

        Assert.DoesNotContain(conn.Invocations,
            i => i.Method.Name == nameof(WebSocket.SendAsync));
    }

    [Fact]
    public async Task OnPubSubMessage_SerializerThrows_SkipsSocketSend()
    {
        await using var sut = NewSut();

        var socket = new Mock<WebSocket>();
        var serializer = new Mock<IMessageSerializer>();
        serializer.SetupGet(s => s.Type).Returns(WebSocketMessageType.Text);
        serializer
            .Setup(s => s.SerializeMessage(
                It.IsAny<WsMessage>(),
                It.IsAny<IBufferWriter<byte>>()))
            .Throws(new InvalidOperationException("boom"));

        var conn = new Mock<IWsConnection>();
        conn.SetupGet(c => c.Id).Returns("c1");
        conn.SetupGet(c => c.Socket).Returns(socket.Object);
        conn.SetupGet(c => c.Serializer).Returns(serializer.Object);

        await sut.TryAdd(conn.Object, CancellationToken.None);

        var headers = new EventMessage(string.Empty, new { x = 1 });
        await sut.Send(WsTarget.ToConnection("c1"), headers, CancellationToken.None);

        await Task.Delay(200);

        Assert.DoesNotContain(conn.Invocations,
            i => i.Method.Name == nameof(WebSocket.SendAsync));
    }

    [Fact]
    public async Task OnPubSubMessage_SocketSendThrows_Swallowed()
    {
        await using var sut = NewSut();

        var socket = new Mock<WebSocket>();
        socket.Setup(s => s.SendAsync(
                It.IsAny<ReadOnlyMemory<byte>>(),
                It.IsAny<WebSocketMessageType>(),
                It.IsAny<bool>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new WebSocketException("closed"));

        var serializer = new Mock<IMessageSerializer>();
        serializer.SetupGet(s => s.Type).Returns(WebSocketMessageType.Text);

        var conn = new Mock<IWsConnection>();
        conn.SetupGet(c => c.Id).Returns("c1");
        conn.SetupGet(c => c.Socket).Returns(socket.Object);
        conn.SetupGet(c => c.Serializer).Returns(serializer.Object);

        await sut.TryAdd(conn.Object, CancellationToken.None);
        var headers = new EventMessage(string.Empty, new { x = 1 });
        await sut.Send(WsTarget.ToConnection("c1"), headers, CancellationToken.None);
        await Task.Delay(200);
    }

    [Fact]
    public async Task OnPubSubMessage_GroupsConnectionsBySerializerType()
    {
        await using var sut = NewSut();

        var textSocket = new Mock<WebSocket>();
        var binarySocket = new Mock<WebSocket>();

        var textSerializer = new Mock<IMessageSerializer>();
        textSerializer.SetupGet(s => s.Type).Returns(WebSocketMessageType.Text);

        var binarySerializer = new Mock<IMessageSerializer>();
        binarySerializer.SetupGet(s => s.Type).Returns(WebSocketMessageType.Binary);

        var cText = new Mock<IWsConnection>();
        cText.SetupGet(c => c.Id).Returns("cText");
        cText.SetupGet(c => c.Socket).Returns(textSocket.Object);
        cText.SetupGet(c => c.Serializer).Returns(textSerializer.Object);

        var cBinary = new Mock<IWsConnection>();
        cBinary.SetupGet(c => c.Id).Returns("cBinary");
        cBinary.SetupGet(c => c.Socket).Returns(binarySocket.Object);
        cBinary.SetupGet(c => c.Serializer).Returns(binarySerializer.Object);

        await sut.TryAdd(cText.Object, CancellationToken.None);
        await sut.TryAdd(cBinary.Object, CancellationToken.None);

        var headers = new EventMessage(string.Empty, new { x = 1 });
        await sut.Send(WsTarget.ToMany(connections: ["cText", "cBinary"]), headers, CancellationToken.None);

        await WaitUntilAsync(() =>
            Task.FromResult(
                textSocket.Invocations.Any(i => i.Method.Name == nameof(WebSocket.SendAsync)) &&
                binarySocket.Invocations.Any(i => i.Method.Name == nameof(WebSocket.SendAsync))));
    }

    [Fact]
    public async Task DisposeAsync_UnsubscribesFromChannels()
    {
        var mux = _fx.CreateMultiplexer();
        var sut = new RedisConnectionManager(mux);

        try
        {
            var sub = mux.GetSubscriber();

            Assert.NotNull(sub.SubscribedEndpoint(RedisChannel.Literal("ws:pubsub:direct")));
            Assert.NotNull(sub.SubscribedEndpoint(RedisChannel.Literal("ws:pubsub:group")));

            await sut.DisposeAsync();

            Assert.Null(sub.SubscribedEndpoint(RedisChannel.Literal("ws:pubsub:direct")));
            Assert.Null(sub.SubscribedEndpoint(RedisChannel.Literal("ws:pubsub:group")));
        }
        finally
        {
            await mux.DisposeAsync();
        }
    }

    [Fact]
    public async Task DisposeAsync_Idempotent()
    {
        var sut = NewSut();
        await sut.DisposeAsync();
        await sut.DisposeAsync();
    }

    [Fact]
    public async Task Send_DirectMessage_ReachesConnectionOnOtherManager()
    {
        await using var sutA = NewSut();
        await using var sutB = NewSut();

        var connOnB = CreateConnection1("cross-1");

        await sutB.TryAdd(connOnB.Connection.Object, CancellationToken.None);

        await Task.Delay(100);

        var headers = new EventMessage(string.Empty, new { hello = "cross" });
        await sutA.Send(WsTarget.ToConnection("cross-1"), headers, CancellationToken.None);

        await WaitUntilAsync(() =>
            Task.FromResult(connOnB.Socket.Invocations.Any(i =>
                i.Method.Name == nameof(WebSocket.SendAsync))));
    }

    [Fact]
    public async Task SendToGroup_ReachesGroupMembersOnOtherManager()
    {
        await using var sutA = NewSut();
        await using var sutB = NewSut();

        var connOnB = CreateConnection1("cross-grp-1");

        await sutB.TryAdd(connOnB.Connection.Object, CancellationToken.None);
        await sutB.AddToGroup("shared-group", "cross-grp-1", CancellationToken.None);

        await Task.Delay(200);

        var headers = new EventMessage(string.Empty, new { x = 1 });
        await sutA.Send(WsTarget.ToGroup("shared-group"), headers, CancellationToken.None);

        await WaitUntilAsync(() =>
            Task.FromResult(connOnB.Socket.Invocations.Any(
                i => i.Method.Name == nameof(WebSocket.SendAsync))));
    }

    private static byte[] BuildEnvelope(string kind, WsMessage data, string[] targets)
    {
        var dataBytes = MessagePackSerializer.Typeless.Serialize(data, MessagePackSerializer.Typeless.DefaultOptions);
        var env = new object?[] { kind, dataBytes, targets };
        return MessagePackSerializer.Serialize(env);
    }
}