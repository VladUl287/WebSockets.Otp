using Moq;
using WebSockets.Otp.Abstractions.Connection;
using WebSockets.Otp.Abstractions.Endpoints;
using WebSockets.Otp.Abstractions.Middleware;
using WebSockets.Otp.Abstractions.Serializers;
using WebSockets.Otp.Abstractions.Utils;
using WebSockets.Otp.Abstractions.Utils.Managers;
using WebSockets.Otp.Core.Endpoints;

namespace WebSockets.Otp.Core.Tests.Endpoints;

public sealed class TestRequest
{
    public required string Value { get; init; }
}

public class TestWsEndpoint<TRequest> : WsEndpoint<TRequest> where TRequest : notnull
{
    public override Task HandleAsync(TRequest request, IEndpointContext context)
        => Task.CompletedTask;
}

public sealed class RequestEndpointInvokerTests
{
    private readonly Mock<IEndpointContext> _context;
    private readonly Mock<IWsConnection> _connection;
    private readonly Mock<IMessageSerializer> _serializer;
    private readonly Mock<IServiceProvider> _services;
    private readonly Mock<TestWsEndpoint<TestRequest>> _endpoint;
    private readonly Mock<IWsPreProcessor<TestRequest>> _preProcessor;
    private readonly Mock<IWsPostProcessor<TestRequest>> _postProcessor;
    private readonly Mock<IWsConnectionManager> _wsManager;
    private readonly Mock<IWsConnection> _caller;
    private readonly ResponseManager _responseManager;
    private readonly ReadOnlyMemory<byte> _message;
    private readonly TestRequest _requestInstance;

    public RequestEndpointInvokerTests()
    {
        _requestInstance = new TestRequest { Value = "hello" };
        _message = default;

        _serializer = new Mock<IMessageSerializer>();
        _serializer
            .Setup(s => s.Deserialize<TestRequest>(It.IsAny<ReadOnlyMemory<byte>>()))
            .Returns(_requestInstance);

        _connection = new Mock<IWsConnection>();
        _connection.SetupGet(c => c.Serializer).Returns(_serializer.Object);
        _connection.SetupGet(c => c.Id).Returns(Guid.NewGuid().ToString());

        _caller = new Mock<IWsConnection>();
        _caller.SetupGet(c => c.Id).Returns(Guid.NewGuid().ToString());

        _wsManager = new Mock<IWsConnectionManager>();
        _wsManager
            .Setup(m => m.Send(It.IsAny<WsTarget>(), It.IsAny<WsMessage>(), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);

        _responseManager = new ResponseManager(_caller.Object, (CorrelationId)(1), _wsManager.Object);

        _endpoint = new Mock<TestWsEndpoint<TestRequest>>();
        _endpoint
            .Setup(e => e.HandleAsync(It.IsAny<TestRequest>(), It.IsAny<IEndpointContext>()))
            .Returns(Task.CompletedTask);

        _services = new Mock<IServiceProvider>();
        _services
            .Setup(s => s.GetService(typeof(TestWsEndpoint<TestRequest>)))
            .Returns(_endpoint.Object);

        _context = new Mock<IEndpointContext>();
        _context.SetupGet(c => c.Connection).Returns(_connection.Object);
        _context.SetupGet(c => c.Message).Returns(_message);
        _context.SetupGet(c => c.Response).Returns(_responseManager);
        _context.SetupGet(c => c.Services).Returns(_services.Object);

        _preProcessor = new Mock<IWsPreProcessor<TestRequest>>();
        _preProcessor
            .Setup(p => p.PreProcessAsync(It.IsAny<TestRequest>(), It.IsAny<IEndpointContext>()))
            .Returns(Task.CompletedTask);

        _postProcessor = new Mock<IWsPostProcessor<TestRequest>>();
        _postProcessor
            .Setup(p => p.PostProcessAsync(It.IsAny<TestRequest>(), It.IsAny<IEndpointContext>()))
            .Returns(Task.CompletedTask);
    }

    private static RequestEndpointInvoker<TestWsEndpoint<TestRequest>, TestRequest> CreateInvoker(
        IWsPreProcessor<TestRequest>[]? preProcessors = null,
        IWsPostProcessor<TestRequest>[]? postProcessors = null)
        => new(preProcessors ?? [], postProcessors ?? []);

    [Fact]
    public async Task Invoke_DeserializesFromContextMessage()
    {
        var invoker = CreateInvoker();

        await invoker.Invoke(_context.Object);

        _serializer.Verify(s => s.Deserialize<TestRequest>(_message), Times.Once);
    }

    [Fact]
    public async Task Invoke_DeserializationReturnsNull_ThrowsNullReferenceException()
    {
        _serializer
            .Setup(s => s.Deserialize<TestRequest>(It.IsAny<ReadOnlyMemory<byte>>()))
            .Returns((TestRequest)null!);

        var invoker = CreateInvoker();

        await Assert.ThrowsAsync<NullReferenceException>(
            () => invoker.Invoke(_context.Object));
    }

    [Fact]
    public async Task Invoke_DeserializationReturnsNull_MessageIdentifiesTypeAndEndpoint()
    {
        _serializer
            .Setup(s => s.Deserialize<TestRequest>(It.IsAny<ReadOnlyMemory<byte>>()))
            .Returns((TestRequest)null!);

        var invoker = CreateInvoker();

        var ex = await Assert.ThrowsAsync<NullReferenceException>(
            () => invoker.Invoke(_context.Object));

        Assert.Contains("TestRequest", ex.Message);
        Assert.Contains("TestWsEndpoint", ex.Message);
        Assert.Contains("Deserialization returned null", ex.Message);
    }

    [Fact]
    public async Task Invoke_DeserializationReturnsNull_SkipsEverythingElse()
    {
        _serializer
            .Setup(s => s.Deserialize<TestRequest>(It.IsAny<ReadOnlyMemory<byte>>()))
            .Returns((TestRequest)null!);

        var invoker = CreateInvoker(
            new[] { _preProcessor.Object },
            new[] { _postProcessor.Object });

        await Assert.ThrowsAsync<NullReferenceException>(
            () => invoker.Invoke(_context.Object));

        _preProcessor.Verify(
            p => p.PreProcessAsync(It.IsAny<TestRequest>(), It.IsAny<IEndpointContext>()), Times.Never);
        _services.Verify(s => s.GetService(It.IsAny<Type>()), Times.Never);
        _endpoint.Verify(
            e => e.HandleAsync(It.IsAny<TestRequest>(), It.IsAny<IEndpointContext>()), Times.Never);
        _postProcessor.Verify(
            p => p.PostProcessAsync(It.IsAny<TestRequest>(), It.IsAny<IEndpointContext>()), Times.Never);
    }

    [Fact]
    public async Task Invoke_PreProcessorsOnly_RunsInOrder()
    {
        var calls = new List<string>();
        var pre1 = new Mock<IWsPreProcessor<TestRequest>>();
        var pre2 = new Mock<IWsPreProcessor<TestRequest>>();
        var pre3 = new Mock<IWsPreProcessor<TestRequest>>();

        pre1.Setup(p => p.PreProcessAsync(It.IsAny<TestRequest>(), It.IsAny<IEndpointContext>()))
            .Callback(() => calls.Add("pre1")).Returns(Task.CompletedTask);
        pre2.Setup(p => p.PreProcessAsync(It.IsAny<TestRequest>(), It.IsAny<IEndpointContext>()))
            .Callback(() => calls.Add("pre2")).Returns(Task.CompletedTask);
        pre3.Setup(p => p.PreProcessAsync(It.IsAny<TestRequest>(), It.IsAny<IEndpointContext>()))
            .Callback(() => calls.Add("pre3")).Returns(Task.CompletedTask);

        var invoker = CreateInvoker(new[] { pre1.Object, pre2.Object, pre3.Object });

        await invoker.Invoke(_context.Object);

        Assert.Equal(new[] { "pre1", "pre2", "pre3" }, calls);
    }

    [Fact]
    public async Task Invoke_PreProcessorsOnly_PassesDeserializedRequestToEach()
    {
        var pre1 = new Mock<IWsPreProcessor<TestRequest>>();
        var pre2 = new Mock<IWsPreProcessor<TestRequest>>();

        var invoker = CreateInvoker(new[] { pre1.Object, pre2.Object });

        await invoker.Invoke(_context.Object);

        pre1.Verify(p => p.PreProcessAsync(_requestInstance, _context.Object), Times.Once);
        pre2.Verify(p => p.PreProcessAsync(_requestInstance, _context.Object), Times.Once);
    }

    [Fact]
    public async Task Invoke_NoProcessors_ResolvesEndpointFromServices()
    {
        var invoker = CreateInvoker();

        await invoker.Invoke(_context.Object);

        _services.Verify(s => s.GetService(typeof(TestWsEndpoint<TestRequest>)), Times.Once);
    }

    [Fact]
    public async Task Invoke_NoProcessors_CallsEndpointHandlerWithRequestAndContext()
    {
        var invoker = CreateInvoker();

        await invoker.Invoke(_context.Object);

        _endpoint.Verify(
            e => e.HandleAsync(_requestInstance, _context.Object), Times.Once);
    }

    [Fact]
    public async Task Invoke_EndpointNotRegistered_Throws()
    {
        _services
            .Setup(s => s.GetService(typeof(TestWsEndpoint<TestRequest>)))
            .Returns((object)null!);

        var invoker = CreateInvoker();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => invoker.Invoke(_context.Object));
    }

    [Fact]
    public async Task Invoke_PostProcessorsOnly_RunsInOrder()
    {
        var calls = new List<string>();
        var post1 = new Mock<IWsPostProcessor<TestRequest>>();
        var post2 = new Mock<IWsPostProcessor<TestRequest>>();

        post1.Setup(p => p.PostProcessAsync(It.IsAny<TestRequest>(), It.IsAny<IEndpointContext>()))
             .Callback(() => calls.Add("post1")).Returns(Task.CompletedTask);
        post2.Setup(p => p.PostProcessAsync(It.IsAny<TestRequest>(), It.IsAny<IEndpointContext>()))
             .Callback(() => calls.Add("post2")).Returns(Task.CompletedTask);

        var invoker = CreateInvoker(postProcessors: new[] { post1.Object, post2.Object });

        await invoker.Invoke(_context.Object);

        Assert.Equal(new[] { "post1", "post2" }, calls);
    }

    [Fact]
    public async Task Invoke_PostProcessorsOnly_PassesDeserializedRequestToEach()
    {
        var post1 = new Mock<IWsPostProcessor<TestRequest>>();

        var invoker = CreateInvoker(postProcessors: new[] { post1.Object });

        await invoker.Invoke(_context.Object);

        post1.Verify(p => p.PostProcessAsync(_requestInstance, _context.Object), Times.Once);
    }

    [Fact]
    public async Task Invoke_AllComponents_RunInExpectedOrder()
    {
        var calls = new List<string>();
        var pre = new Mock<IWsPreProcessor<TestRequest>>();
        var post = new Mock<IWsPostProcessor<TestRequest>>();

        pre.Setup(p => p.PreProcessAsync(It.IsAny<TestRequest>(), It.IsAny<IEndpointContext>()))
           .Callback(() => calls.Add("pre")).Returns(Task.CompletedTask);
        _endpoint.Setup(e => e.HandleAsync(It.IsAny<TestRequest>(), It.IsAny<IEndpointContext>()))
                 .Callback(() => calls.Add("handler")).Returns(Task.CompletedTask);
        post.Setup(p => p.PostProcessAsync(It.IsAny<TestRequest>(), It.IsAny<IEndpointContext>()))
            .Callback(() => calls.Add("post")).Returns(Task.CompletedTask);

        var invoker = CreateInvoker(new[] { pre.Object }, new[] { post.Object });

        await invoker.Invoke(_context.Object);

        Assert.Equal(new[] { "pre", "handler", "post" }, calls);
    }

    [Fact]
    public async Task Invoke_AllComponents_ReceiveSameRequestInstance()
    {
        var invoker = CreateInvoker(
            new[] { _preProcessor.Object },
            new[] { _postProcessor.Object });

        await invoker.Invoke(_context.Object);

        _preProcessor.Verify(p => p.PreProcessAsync(_requestInstance, _context.Object), Times.Once);
        _endpoint.Verify(e => e.HandleAsync(_requestInstance, _context.Object), Times.Once);
        _postProcessor.Verify(p => p.PostProcessAsync(_requestInstance, _context.Object), Times.Once);
    }

    [Fact]
    public async Task Invoke_PreProcessorCompletesResponse_SkipsRemainingPreProcessors()
    {
        var pre1 = new Mock<IWsPreProcessor<TestRequest>>();
        var pre2 = new Mock<IWsPreProcessor<TestRequest>>();

        pre1.Setup(p => p.PreProcessAsync(It.IsAny<TestRequest>(), It.IsAny<IEndpointContext>()))
            .Returns(async (TestRequest _, IEndpointContext ctx) =>
                await ctx.Response.CompleteAsync("done"));

        var invoker = CreateInvoker(new[] { pre1.Object, pre2.Object });

        await invoker.Invoke(_context.Object);

        pre2.Verify(
            p => p.PreProcessAsync(It.IsAny<TestRequest>(), It.IsAny<IEndpointContext>()),
            Times.Never);
    }

    [Fact]
    public async Task Invoke_PreProcessorCompletesResponse_SkipsEndpointAndPostProcessors()
    {
        _preProcessor
            .Setup(p => p.PreProcessAsync(It.IsAny<TestRequest>(), It.IsAny<IEndpointContext>()))
            .Returns(async (TestRequest _, IEndpointContext ctx) =>
                await ctx.Response.CompleteAsync("done"));

        var invoker = CreateInvoker(
            new[] { _preProcessor.Object },
            new[] { _postProcessor.Object });

        await invoker.Invoke(_context.Object);

        _services.Verify(s => s.GetService(typeof(TestWsEndpoint<TestRequest>)), Times.Never);
        _endpoint.Verify(e => e.HandleAsync(It.IsAny<TestRequest>(), It.IsAny<IEndpointContext>()), Times.Never);
        _postProcessor.Verify(p => p.PostProcessAsync(It.IsAny<TestRequest>(), It.IsAny<IEndpointContext>()), Times.Never);

        Assert.True(_responseManager.IsCompleted);
        Assert.False(_responseManager.CanReply);
    }

    [Fact]
    public async Task Invoke_ResponseAlreadySettled_StillRunsFirstPreProcessorBeforeChecking()
    {
        await _responseManager.CompleteAsync("pre-settled");
        _wsManager.Invocations.Clear();

        var invoker = CreateInvoker(new[] { _preProcessor.Object });

        await invoker.Invoke(_context.Object);

        _preProcessor.Verify(
            p => p.PreProcessAsync(_requestInstance, _context.Object), Times.Once);
        _endpoint.Verify(
            e => e.HandleAsync(It.IsAny<TestRequest>(), It.IsAny<IEndpointContext>()), Times.Never);
    }

    [Fact]
    public async Task Invoke_PreProcessorThrows_PropagatesAndSkipsEndpoint()
    {
        var pre = new Mock<IWsPreProcessor<TestRequest>>();
        pre.Setup(p => p.PreProcessAsync(It.IsAny<TestRequest>(), It.IsAny<IEndpointContext>()))
           .ThrowsAsync(new InvalidOperationException("pre boom"));

        var invoker = CreateInvoker(new[] { pre.Object });

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => invoker.Invoke(_context.Object));

        Assert.Equal("pre boom", ex.Message);
        _endpoint.Verify(
            e => e.HandleAsync(It.IsAny<TestRequest>(), It.IsAny<IEndpointContext>()), Times.Never);
    }

    [Fact]
    public async Task Invoke_HandlerThrows_PropagatesAndSkipsPostProcessors()
    {
        _endpoint
            .Setup(e => e.HandleAsync(It.IsAny<TestRequest>(), It.IsAny<IEndpointContext>()))
            .ThrowsAsync(new InvalidOperationException("handler boom"));

        var invoker = CreateInvoker(postProcessors: new[] { _postProcessor.Object });

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => invoker.Invoke(_context.Object));

        Assert.Equal("handler boom", ex.Message);
        _postProcessor.Verify(
            p => p.PostProcessAsync(It.IsAny<TestRequest>(), It.IsAny<IEndpointContext>()), Times.Never);
    }

    [Fact]
    public async Task Invoke_PostProcessorThrows_PropagatesAfterHandlerRan()
    {
        var post = new Mock<IWsPostProcessor<TestRequest>>();
        post.Setup(p => p.PostProcessAsync(It.IsAny<TestRequest>(), It.IsAny<IEndpointContext>()))
            .ThrowsAsync(new InvalidOperationException("post boom"));

        var invoker = CreateInvoker(postProcessors: new[] { post.Object });

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => invoker.Invoke(_context.Object));

        Assert.Equal("post boom", ex.Message);
        _endpoint.Verify(
            e => e.HandleAsync(_requestInstance, _context.Object), Times.Once);
    }

    [Fact]
    public async Task Invoke_DeserializerThrows_PropagatesWithoutInvokingAnythingElse()
    {
        _serializer
            .Setup(s => s.Deserialize<TestRequest>(It.IsAny<ReadOnlyMemory<byte>>()))
            .Throws(new InvalidOperationException("deserialize boom"));

        var invoker = CreateInvoker(
            new[] { _preProcessor.Object },
            new[] { _postProcessor.Object });

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => invoker.Invoke(_context.Object));

        Assert.Equal("deserialize boom", ex.Message);
        _preProcessor.Verify(
            p => p.PreProcessAsync(It.IsAny<TestRequest>(), It.IsAny<IEndpointContext>()), Times.Never);
        _endpoint.Verify(
            e => e.HandleAsync(It.IsAny<TestRequest>(), It.IsAny<IEndpointContext>()), Times.Never);
        _postProcessor.Verify(
            p => p.PostProcessAsync(It.IsAny<TestRequest>(), It.IsAny<IEndpointContext>()), Times.Never);
    }

    [Fact]
    public async Task Invoke_WithIntRequest_UsesGenericSerializerCorrectly()
    {
        var serializer = new Mock<IMessageSerializer>();
        serializer.Setup(s => s.Deserialize<int>(It.IsAny<ReadOnlyMemory<byte>>())).Returns(42);

        var conn = new Mock<IWsConnection>();
        conn.SetupGet(c => c.Serializer).Returns(serializer.Object);
        conn.SetupGet(c => c.Id).Returns(Guid.NewGuid().ToString());

        var wsMgr = new Mock<IWsConnectionManager>();
        wsMgr.Setup(m => m.Send(It.IsAny<WsTarget>(), It.IsAny<WsMessage>(), It.IsAny<CancellationToken>()))
             .Returns(ValueTask.CompletedTask);

        var respMgr = new ResponseManager(
            new Mock<IWsConnection>(MockBehavior.Loose).Object, (CorrelationId)(1), wsMgr.Object);

        var endpoint = new Mock<TestWsEndpoint<int>>();
        endpoint
            .Setup(e => e.HandleAsync(It.IsAny<int>(), It.IsAny<IEndpointContext>()))
            .Returns(Task.CompletedTask);

        var services = new Mock<IServiceProvider>();
        services.Setup(s => s.GetService(typeof(TestWsEndpoint<int>))).Returns(endpoint.Object);

        var ctx = new Mock<IEndpointContext>();
        ctx.SetupGet(c => c.Connection).Returns(conn.Object);
        ctx.SetupGet(c => c.Message).Returns(ReadOnlyMemory<byte>.Empty);
        ctx.SetupGet(c => c.Response).Returns(respMgr);
        ctx.SetupGet(c => c.Services).Returns(services.Object);

        var invoker = new RequestEndpointInvoker<TestWsEndpoint<int>, int>(
            Array.Empty<IWsPreProcessor<int>>(),
            Array.Empty<IWsPostProcessor<int>>());

        await invoker.Invoke(ctx.Object);

        serializer.Verify(s => s.Deserialize<int>(It.IsAny<ReadOnlyMemory<byte>>()), Times.Once);
        endpoint.Verify(e => e.HandleAsync(42, ctx.Object), Times.Once);
    }
}