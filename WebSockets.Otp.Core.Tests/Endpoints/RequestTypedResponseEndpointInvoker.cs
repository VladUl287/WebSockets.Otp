using Moq;
using WebSockets.Otp.Abstractions.Connection;
using WebSockets.Otp.Abstractions.Endpoints;
using WebSockets.Otp.Abstractions.Middleware;
using WebSockets.Otp.Abstractions.Serializers;
using WebSockets.Otp.Abstractions.Utils;
using WebSockets.Otp.Abstractions.Utils.Managers;
using WebSockets.Otp.Core.Endpoints;

namespace WebSockets.Otp.Core.Tests.Endpoints;

public sealed class RequestTypedResponseEndpointInvokerTests : IDisposable
{
    private readonly Mock<IEndpointContext> _context;
    private readonly Mock<IWsConnection> _connection;
    private readonly Mock<IMessageSerializer> _serializer;
    private readonly MessageHeaders _headers;
    private readonly Mock<IWsConnectionManager> _manager;
    private readonly Mock<IServiceProvider> _services;
    private readonly ReadOnlyMemory<byte> _message;
    private readonly Mock<TestWsEndpoint<TestRequest1, WsResult<TestResponse1>>> _endpoint;
    private readonly Mock<IWsPreProcessor<TestRequest1>> _preProcessor;
    private readonly Mock<IWsPostProcessor<TestRequest1, WsResult<TestResponse1>>> _postProcessor;
    private readonly ResponseManager _responseManager;
    private readonly CancellationTokenSource _cts = new();

    private readonly TestRequest1 _requestInstance;
    private readonly TestResponse1 _responseInstance;
    private readonly WsResult<TestResponse1> _successResult;
    private readonly WsResult<TestResponse1> _errorResultWithCode;
    private readonly WsResult<TestResponse1> _errorResultNoCode;
    private readonly string _connId;
    private readonly CorrelationId _corrId;

    public RequestTypedResponseEndpointInvokerTests()
    {
        _requestInstance = new TestRequest1 { Value = "hello" };
        _responseInstance = new TestResponse1 { Value = "world" };
        _successResult = WsResult<TestResponse1>.Complete(_responseInstance);
        _errorResultWithCode = WsResult<TestResponse1>.Fail("handler error", WsErrorCode.HandlerFailed);
        _errorResultNoCode = WsResult<TestResponse1>.Fail("handler error");
        _connId = Guid.NewGuid().ToString();
        _corrId = (CorrelationId)(1);

        _message = default;

        _serializer = new Mock<IMessageSerializer>();
        _serializer
            .Setup(s => s.Deserialize<TestRequest1>(It.IsAny<ReadOnlyMemory<byte>>()))
            .Returns(_requestInstance);

        _connection = new Mock<IWsConnection>();
        _connection.SetupGet(c => c.Id).Returns(_connId);
        _connection.SetupGet(c => c.Serializer).Returns(_serializer.Object);

        _headers = new MessageHeaders(_corrId, default, default);

        _manager = new Mock<IWsConnectionManager>();
        _manager
            .Setup(m => m.Send(It.IsAny<WsTarget>(), It.IsAny<WsMessage>(), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);

        _responseManager = new ResponseManager(_connection.Object, _corrId, _manager.Object);

        _endpoint = new Mock<TestWsEndpoint<TestRequest1, WsResult<TestResponse1>>>();
        _endpoint
            .Setup(e => e.HandleAsync(It.IsAny<TestRequest1>(), It.IsAny<IEndpointContext>()))
            .ReturnsAsync(_successResult);

        _services = new Mock<IServiceProvider>();
        _services
            .Setup(s => s.GetService(typeof(TestWsEndpoint<TestRequest1, WsResult<TestResponse1>>)))
            .Returns(_endpoint.Object);

        _context = new Mock<IEndpointContext>();
        _context.SetupGet(c => c.Connection).Returns(_connection.Object);
        _context.SetupGet(c => c.Message).Returns(_message);
        _context.SetupGet(c => c.MessageHeaders).Returns(_headers);
        _context.SetupGet(c => c.Token).Returns(_cts.Token);
        _context.SetupGet(c => c.Response).Returns(_responseManager);
        _context.SetupGet(c => c.Services).Returns(_services.Object);
        _context.SetupGet(c => c.Manager).Returns(_manager.Object);

        _preProcessor = new Mock<IWsPreProcessor<TestRequest1>>();
        _preProcessor
            .Setup(p => p.PreProcessAsync(It.IsAny<TestRequest1>(), It.IsAny<IEndpointContext>()))
            .Returns(Task.CompletedTask);

        _postProcessor = new Mock<IWsPostProcessor<TestRequest1, WsResult<TestResponse1>>>();
        _postProcessor
            .Setup(p => p.PostProcessAsync(
                It.IsAny<TestRequest1>(),
                It.IsAny<WsResult<TestResponse1>>(),
                It.IsAny<IEndpointContext>()))
            .Returns(Task.CompletedTask);
    }

    public void Dispose() => _cts.Dispose();

    private static RequestTypedResponseEndpointInvoker<TestWsEndpoint<TestRequest1, WsResult<TestResponse1>>, TestRequest1, TestResponse1>
        CreateInvoker(
            IWsPreProcessor<TestRequest1>[]? preProcessors = null,
            IWsPostProcessor<TestRequest1, WsResult<TestResponse1>>[]? postProcessors = null)
        => new(preProcessors ?? [], postProcessors ?? []);

    private IEndpointContext CreateContextWithCorrelation(
        CorrelationId correlationId, out ResponseManager responseManager)
    {
        responseManager = new ResponseManager(_connection.Object, correlationId, _manager.Object);

        var headers = new MessageHeaders(correlationId, default, default);

        var ctx = new Mock<IEndpointContext>();
        ctx.SetupGet(c => c.Connection).Returns(_connection.Object);
        ctx.SetupGet(c => c.Message).Returns(_message);
        ctx.SetupGet(c => c.MessageHeaders).Returns(headers);
        ctx.SetupGet(c => c.Token).Returns(_cts.Token);
        ctx.SetupGet(c => c.Response).Returns(responseManager);
        ctx.SetupGet(c => c.Services).Returns(_services.Object);
        ctx.SetupGet(c => c.Manager).Returns(_manager.Object);
        return ctx.Object;
    }

    private void VerifyNoResponseMessageSent() =>
        _manager.Verify(m => m.Send(
            It.IsAny<WsTarget>(),
            It.IsAny<ResponseMessage>(),
            It.IsAny<CancellationToken>()), Times.Never);

    private void VerifyNoErrorMessageSent() =>
        _manager.Verify(m => m.Send(
            It.IsAny<WsTarget>(),
            It.IsAny<ErrorMessage>(),
            It.IsAny<CancellationToken>()), Times.Never);

    [Fact]
    public async Task Invoke_DeserializesFromContextMessage()
    {
        await CreateInvoker().Invoke(_context.Object);

        _serializer.Verify(s => s.Deserialize<TestRequest1>(_message), Times.Once);
    }

    [Fact]
    public async Task Invoke_DeserializationReturnsNull_SendsInvalidPayloadError()
    {
        _serializer
            .Setup(s => s.Deserialize<TestRequest1>(It.IsAny<ReadOnlyMemory<byte>>()))
            .Returns((TestRequest1)null!);

        await CreateInvoker().Invoke(_context.Object);

        _manager.Verify(m => m.Send(
            WsTarget.ToConnection(_connId),
            It.Is<ErrorMessage>(e =>
                e.CorrelationId == _corrId &&
                e.Code == WsErrorCode.InvalidPayload &&
                e.Message.Contains("Deserialization returned null") &&
                e.Message.Contains("TestRequest1") &&
                e.Message.Contains("TestWsEndpoint")),
            _cts.Token), Times.Once);

        VerifyNoResponseMessageSent();
    }

    [Fact]
    public async Task Invoke_DeserializationReturnsNull_SkipsPreHandlerPostAndResponse()
    {
        _serializer
            .Setup(s => s.Deserialize<TestRequest1>(It.IsAny<ReadOnlyMemory<byte>>()))
            .Returns((TestRequest1)null!);

        var invoker = CreateInvoker(
            new[] { _preProcessor.Object },
            new[] { _postProcessor.Object });

        await invoker.Invoke(_context.Object);

        _preProcessor.Verify(p => p.PreProcessAsync(
            It.IsAny<TestRequest1>(), It.IsAny<IEndpointContext>()), Times.Never);
        _services.Verify(s => s.GetService(It.IsAny<Type>()), Times.Never);
        _endpoint.Verify(e => e.HandleAsync(
            It.IsAny<TestRequest1>(), It.IsAny<IEndpointContext>()), Times.Never);
        _postProcessor.Verify(p => p.PostProcessAsync(
            It.IsAny<TestRequest1>(), It.IsAny<WsResult<TestResponse1>>(),
            It.IsAny<IEndpointContext>()), Times.Never);
    }

    [Fact]
    public async Task Invoke_DeserializerThrows_PropagatesAndSkipsEverythingElse()
    {
        _serializer
            .Setup(s => s.Deserialize<TestRequest1>(It.IsAny<ReadOnlyMemory<byte>>()))
            .Throws(new InvalidOperationException("deserialize boom"));

        var invoker = CreateInvoker(
            new[] { _preProcessor.Object },
            new[] { _postProcessor.Object });

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => invoker.Invoke(_context.Object));

        Assert.Equal("deserialize boom", ex.Message);
        _preProcessor.Verify(p => p.PreProcessAsync(
            It.IsAny<TestRequest1>(), It.IsAny<IEndpointContext>()), Times.Never);
        _manager.Verify(m => m.Send(
            It.IsAny<WsTarget>(), It.IsAny<WsMessage>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Invoke_NoProcessors_CallsHandlerWithRequestAndContext()
    {
        await CreateInvoker().Invoke(_context.Object);

        _endpoint.Verify(e => e.HandleAsync(_requestInstance, _context.Object), Times.Once);
    }

    [Fact]
    public async Task Invoke_HandlerReturnsSuccessResult_SendsResponseMessageWithExactValue()
    {
        await CreateInvoker().Invoke(_context.Object);

        _manager.Verify(m => m.Send(
            WsTarget.ToConnection(_connId),
            new ResponseMessage(_corrId, _responseInstance),
            _cts.Token), Times.Once);

        VerifyNoErrorMessageSent();
    }

    [Fact]
    public async Task Invoke_TryResponseSendsExactResponseReturnedByHandler()
    {
        var differentResponse = new TestResponse1 { Value = "different" };
        _endpoint
            .Setup(e => e.HandleAsync(It.IsAny<TestRequest1>(), It.IsAny<IEndpointContext>()))
            .ReturnsAsync(WsResult<TestResponse1>.Complete(differentResponse));

        await CreateInvoker().Invoke(_context.Object);

        _manager.Verify(m => m.Send(
            WsTarget.ToConnection(_connId),
            new ResponseMessage(_corrId, differentResponse),
            _cts.Token), Times.Once);
    }

    [Fact]
    public async Task Invoke_HandlerReturnsSuccessResult_DoesNotThrowFallThrough()
    {
        await CreateInvoker().Invoke(_context.Object);
        Assert.False(_responseManager.IsCompleted);
    }

    [Fact]
    public async Task Invoke_PreProcessors_RunInOrderAndReceiveRequestAndContext()
    {
        var calls = new List<string>();
        var pre1 = new Mock<IWsPreProcessor<TestRequest1>>();
        var pre2 = new Mock<IWsPreProcessor<TestRequest1>>();

        pre1.Setup(p => p.PreProcessAsync(It.IsAny<TestRequest1>(), It.IsAny<IEndpointContext>()))
            .Callback(() => calls.Add("pre1")).Returns(Task.CompletedTask);
        pre2.Setup(p => p.PreProcessAsync(It.IsAny<TestRequest1>(), It.IsAny<IEndpointContext>()))
            .Callback(() => calls.Add("pre2")).Returns(Task.CompletedTask);

        await CreateInvoker(new[] { pre1.Object, pre2.Object }).Invoke(_context.Object);

        Assert.Equal(new[] { "pre1", "pre2" }, calls);
        pre1.Verify(p => p.PreProcessAsync(_requestInstance, _context.Object), Times.Once);
        pre2.Verify(p => p.PreProcessAsync(_requestInstance, _context.Object), Times.Once);
    }

    [Fact]
    public async Task Invoke_PostProcessors_RunInOrderAndReceiveRequestResultAndContext()
    {
        var calls = new List<string>();
        var post1 = new Mock<IWsPostProcessor<TestRequest1, WsResult<TestResponse1>>>();
        var post2 = new Mock<IWsPostProcessor<TestRequest1, WsResult<TestResponse1>>>();

        post1.Setup(p => p.PostProcessAsync(
                It.IsAny<TestRequest1>(), It.IsAny<WsResult<TestResponse1>>(),
                It.IsAny<IEndpointContext>()))
             .Callback(() => calls.Add("post1")).Returns(Task.CompletedTask);
        post2.Setup(p => p.PostProcessAsync(
                It.IsAny<TestRequest1>(), It.IsAny<WsResult<TestResponse1>>(),
                It.IsAny<IEndpointContext>()))
             .Callback(() => calls.Add("post2")).Returns(Task.CompletedTask);

        await CreateInvoker(postProcessors: new[] { post1.Object, post2.Object })
            .Invoke(_context.Object);

        Assert.Equal(new[] { "post1", "post2" }, calls);
        post1.Verify(p => p.PostProcessAsync(
            _requestInstance, _successResult, _context.Object), Times.Once);
        post2.Verify(p => p.PostProcessAsync(
            _requestInstance, _successResult, _context.Object), Times.Once);
    }

    [Fact]
    public async Task Invoke_AllComponents_RunInExpectedOrder_OnSuccess()
    {
        var calls = new List<string>();
        var pre = new Mock<IWsPreProcessor<TestRequest1>>();
        var post = new Mock<IWsPostProcessor<TestRequest1, WsResult<TestResponse1>>>();

        _serializer
            .Setup(s => s.Deserialize<TestRequest1>(It.IsAny<ReadOnlyMemory<byte>>()))
            .Callback(() => calls.Add("deserialize"))
            .Returns(_requestInstance);
        pre.Setup(p => p.PreProcessAsync(It.IsAny<TestRequest1>(), It.IsAny<IEndpointContext>()))
           .Callback(() => calls.Add("pre")).Returns(Task.CompletedTask);
        _endpoint
            .Setup(e => e.HandleAsync(It.IsAny<TestRequest1>(), It.IsAny<IEndpointContext>()))
            .Returns((TestRequest1 r, IEndpointContext c) =>
            {
                calls.Add("handler");
                return Task.FromResult(_successResult);
            });
        post.Setup(p => p.PostProcessAsync(
                It.IsAny<TestRequest1>(), It.IsAny<WsResult<TestResponse1>>(),
                It.IsAny<IEndpointContext>()))
            .Callback(() => calls.Add("post")).Returns(Task.CompletedTask);
        _manager
            .Setup(m => m.Send(It.IsAny<WsTarget>(), It.IsAny<WsMessage>(), It.IsAny<CancellationToken>()))
            .Callback(() => calls.Add("response"))
            .Returns(ValueTask.CompletedTask);

        await CreateInvoker(new[] { pre.Object }, new[] { post.Object })
            .Invoke(_context.Object);

        Assert.Equal(new[] { "deserialize", "pre", "handler", "post", "response" }, calls);
    }

    [Fact]
    public async Task Invoke_HandlerReturnsErrorResult_SendsErrorMessageWithProvidedCode()
    {
        _endpoint
            .Setup(e => e.HandleAsync(It.IsAny<TestRequest1>(), It.IsAny<IEndpointContext>()))
            .ReturnsAsync(_errorResultWithCode);

        await CreateInvoker().Invoke(_context.Object);

        _manager.Verify(m => m.Send(
            WsTarget.ToConnection(_connId),
            new ErrorMessage(_corrId, WsErrorCode.HandlerFailed, "handler error"),
            _cts.Token), Times.Once);

        VerifyNoResponseMessageSent();
    }

    [Fact]
    public async Task Invoke_HandlerReturnsErrorResult_WithNullCode_FallsBackToHandlerFailed()
    {
        _endpoint
            .Setup(e => e.HandleAsync(It.IsAny<TestRequest1>(), It.IsAny<IEndpointContext>()))
            .ReturnsAsync(_errorResultNoCode);

        await CreateInvoker().Invoke(_context.Object);

        _manager.Verify(m => m.Send(
            WsTarget.ToConnection(_connId),
            It.Is<ErrorMessage>(e =>
                e.CorrelationId == _corrId &&
                e.Code == WsErrorCode.HandlerFailed &&
                e.Message == "handler error"),
            _cts.Token), Times.Once);
    }

    [Fact]
    public async Task Invoke_HandlerReturnsErrorResult_DoesNotSendResponseMessage()
    {
        _endpoint
            .Setup(e => e.HandleAsync(It.IsAny<TestRequest1>(), It.IsAny<IEndpointContext>()))
            .ReturnsAsync(_errorResultWithCode);

        await CreateInvoker().Invoke(_context.Object);

        VerifyNoResponseMessageSent();
    }

    [Fact]
    public async Task Invoke_HandlerReturnsErrorResult_PostProcessorsRunBeforeErrorSend()
    {
        var calls = new List<string>();
        var post = new Mock<IWsPostProcessor<TestRequest1, WsResult<TestResponse1>>>();
        post.Setup(p => p.PostProcessAsync(
                It.IsAny<TestRequest1>(), It.IsAny<WsResult<TestResponse1>>(),
                It.IsAny<IEndpointContext>()))
            .Callback(() => calls.Add("post")).Returns(Task.CompletedTask);

        _endpoint
            .Setup(e => e.HandleAsync(It.IsAny<TestRequest1>(), It.IsAny<IEndpointContext>()))
            .ReturnsAsync(_errorResultWithCode);
        _manager
            .Setup(m => m.Send(It.IsAny<WsTarget>(), It.IsAny<WsMessage>(), It.IsAny<CancellationToken>()))
            .Callback(() => calls.Add("send")).Returns(ValueTask.CompletedTask);

        await CreateInvoker(postProcessors: new[] { post.Object }).Invoke(_context.Object);

        Assert.Equal(new[] { "post", "send" }, calls);
    }

    [Fact]
    public async Task Invoke_PreProcessorCompletesResponse_SkipsRemainingPreProcessors()
    {
        var pre1 = new Mock<IWsPreProcessor<TestRequest1>>();
        var pre2 = new Mock<IWsPreProcessor<TestRequest1>>();

        pre1.Setup(p => p.PreProcessAsync(It.IsAny<TestRequest1>(), It.IsAny<IEndpointContext>()))
            .Returns(async (TestRequest1 _, IEndpointContext ctx) =>
                await ctx.Response.CompleteAsync("done"));

        await CreateInvoker(new[] { pre1.Object, pre2.Object }).Invoke(_context.Object);

        pre2.Verify(p => p.PreProcessAsync(
            It.IsAny<TestRequest1>(), It.IsAny<IEndpointContext>()), Times.Never);
    }

    [Fact]
    public async Task Invoke_PreProcessorCompletesResponse_SkipsHandlerPostAndInvokerSend()
    {
        _preProcessor
            .Setup(p => p.PreProcessAsync(It.IsAny<TestRequest1>(), It.IsAny<IEndpointContext>()))
            .Returns(async (TestRequest1 _, IEndpointContext ctx) =>
                await ctx.Response.CompleteAsync("done"));

        await CreateInvoker(
                new[] { _preProcessor.Object },
                new[] { _postProcessor.Object })
            .Invoke(_context.Object);

        _services.Verify(s => s.GetService(It.IsAny<Type>()), Times.Never);
        _endpoint.Verify(e => e.HandleAsync(
            It.IsAny<TestRequest1>(), It.IsAny<IEndpointContext>()), Times.Never);
        _postProcessor.Verify(p => p.PostProcessAsync(
            It.IsAny<TestRequest1>(), It.IsAny<WsResult<TestResponse1>>(),
            It.IsAny<IEndpointContext>()), Times.Never);

        _manager.Verify(m => m.Send(
            It.IsAny<WsTarget>(), It.IsAny<ResponseMessage>(), It.IsAny<CancellationToken>()), Times.Once);
        VerifyNoErrorMessageSent();
    }

    [Fact]
    public async Task Invoke_ResponseAlreadySettled_StillRunsFirstPreProcessorBeforeChecking()
    {
        await _responseManager.CompleteAsync("pre-settled");
        _manager.Invocations.Clear();

        await CreateInvoker(new[] { _preProcessor.Object }).Invoke(_context.Object);

        _preProcessor.Verify(p => p.PreProcessAsync(_requestInstance, _context.Object), Times.Once);
        _endpoint.Verify(e => e.HandleAsync(
            It.IsAny<TestRequest1>(), It.IsAny<IEndpointContext>()), Times.Never);
    }

    [Fact]
    public async Task Invoke_PostProcessorCompletesResponse_RemainingPostsRun_InvokerSendSkipped()
    {
        var post1 = new Mock<IWsPostProcessor<TestRequest1, WsResult<TestResponse1>>>();
        var post2 = new Mock<IWsPostProcessor<TestRequest1, WsResult<TestResponse1>>>();

        post1.Setup(p => p.PostProcessAsync(
                It.IsAny<TestRequest1>(), It.IsAny<WsResult<TestResponse1>>(),
                It.IsAny<IEndpointContext>()))
             .Returns(async (TestRequest1 _, WsResult<TestResponse1> resp, IEndpointContext ctx) =>
                 await ctx.Response.CompleteAsync(resp));
        post2.Setup(p => p.PostProcessAsync(
                It.IsAny<TestRequest1>(), It.IsAny<WsResult<TestResponse1>>(),
                It.IsAny<IEndpointContext>()))
             .Returns(Task.CompletedTask);

        await CreateInvoker(postProcessors: new[] { post1.Object, post2.Object })
            .Invoke(_context.Object);

        post1.Verify(p => p.PostProcessAsync(
            _requestInstance, _successResult, _context.Object), Times.Once);
        post2.Verify(p => p.PostProcessAsync(
            _requestInstance, _successResult, _context.Object), Times.Once);

        _manager.Verify(m => m.Send(
            It.IsAny<WsTarget>(), It.IsAny<ResponseMessage>(), It.IsAny<CancellationToken>()), Times.Once);

        Assert.True(_responseManager.IsCompleted);
        Assert.False(_responseManager.CanReply);
    }

    [Fact]
    public async Task Invoke_HandlerSettlesResponseAndReturnsSuccess_OnlyOneSendHappens()
    {
        _endpoint
            .Setup(e => e.HandleAsync(It.IsAny<TestRequest1>(), It.IsAny<IEndpointContext>()))
            .Returns(async (TestRequest1 r, IEndpointContext c) =>
            {
                await c.Response.CompleteAsync("already-sent");
                return _successResult;
            });

        await CreateInvoker().Invoke(_context.Object);

        _manager.Verify(m => m.Send(
            It.IsAny<WsTarget>(), It.IsAny<ResponseMessage>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Invoke_HandlerSettlesResponseAndReturnsPending_ReturnsWithoutSecondSend()
    {
        _endpoint
            .Setup(e => e.HandleAsync(It.IsAny<TestRequest1>(), It.IsAny<IEndpointContext>()))
            .Returns(async (TestRequest1 r, IEndpointContext c) =>
            {
                await c.Response.CompleteAsync(_responseInstance);
                return WsResult.None();
            });

        await CreateInvoker().Invoke(_context.Object);

        _manager.Verify(m => m.Send(
            It.IsAny<WsTarget>(), It.IsAny<ResponseMessage>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Invoke_HandlerReturnsPendingResult_AndResponseNotCompleted_Throws()
    {
        _endpoint
            .Setup(e => e.HandleAsync(It.IsAny<TestRequest1>(), It.IsAny<IEndpointContext>()))
            .ReturnsAsync(WsResult.None());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => CreateInvoker().Invoke(_context.Object));

        Assert.Contains("Response not provided", ex.Message);
        _manager.Verify(m => m.Send(
            It.IsAny<WsTarget>(), It.IsAny<WsMessage>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Invoke_HandlerReturnsPendingResult_PostsRun_StillThrows()
    {
        _endpoint
            .Setup(e => e.HandleAsync(It.IsAny<TestRequest1>(), It.IsAny<IEndpointContext>()))
            .ReturnsAsync(WsResult.None());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => CreateInvoker(postProcessors: new[] { _postProcessor.Object })
                    .Invoke(_context.Object));

        Assert.Contains("Response not provided", ex.Message);
        _postProcessor.Verify(p => p.PostProcessAsync(
            _requestInstance, It.IsAny<WsResult<TestResponse1>>(),
            _context.Object), Times.Once);
    }

    [Fact]
    public async Task Invoke_EmptyCorrelationId_AndSuccessResult_FallsThroughAndThrows()
    {
        var ctx = CreateContextWithCorrelation(default, out var responseManager);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => CreateInvoker().Invoke(ctx));

        _endpoint.Verify(e => e.HandleAsync(_requestInstance, ctx), Times.Once);
        _manager.Verify(m => m.Send(
            It.IsAny<WsTarget>(), It.IsAny<WsMessage>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.False(responseManager.CanReply);
    }

    [Fact]
    public async Task Invoke_EmptyCorrelationId_AndErrorResult_FallsThroughAndThrows()
    {
        var ctx = CreateContextWithCorrelation(default, out _);
        _endpoint
            .Setup(e => e.HandleAsync(It.IsAny<TestRequest1>(), It.IsAny<IEndpointContext>()))
            .ReturnsAsync(_errorResultWithCode);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => CreateInvoker().Invoke(ctx));

        VerifyNoErrorMessageSent();
        VerifyNoResponseMessageSent();
    }

    [Fact]
    public async Task Invoke_PreProcessorThrows_PropagatesAndSkipsHandlerPostAndSend()
    {
        var pre = new Mock<IWsPreProcessor<TestRequest1>>();
        pre.Setup(p => p.PreProcessAsync(It.IsAny<TestRequest1>(), It.IsAny<IEndpointContext>()))
           .ThrowsAsync(new InvalidOperationException("pre boom"));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => CreateInvoker(new[] { pre.Object }, new[] { _postProcessor.Object })
                    .Invoke(_context.Object));

        Assert.Equal("pre boom", ex.Message);
        _endpoint.Verify(e => e.HandleAsync(
            It.IsAny<TestRequest1>(), It.IsAny<IEndpointContext>()), Times.Never);
        _postProcessor.Verify(p => p.PostProcessAsync(
            It.IsAny<TestRequest1>(), It.IsAny<WsResult<TestResponse1>>(),
            It.IsAny<IEndpointContext>()), Times.Never);
        _manager.Verify(m => m.Send(
            It.IsAny<WsTarget>(), It.IsAny<WsMessage>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Invoke_HandlerThrows_PropagatesAndSkipsPostAndSend()
    {
        _endpoint
            .Setup(e => e.HandleAsync(It.IsAny<TestRequest1>(), It.IsAny<IEndpointContext>()))
            .ThrowsAsync(new InvalidOperationException("handler boom"));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => CreateInvoker(postProcessors: new[] { _postProcessor.Object })
                    .Invoke(_context.Object));

        Assert.Equal("handler boom", ex.Message);
        _postProcessor.Verify(p => p.PostProcessAsync(
            It.IsAny<TestRequest1>(), It.IsAny<WsResult<TestResponse1>>(),
            It.IsAny<IEndpointContext>()), Times.Never);
        _manager.Verify(m => m.Send(
            It.IsAny<WsTarget>(), It.IsAny<WsMessage>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Invoke_PostProcessorThrows_PropagatesAndSkipsLaterPostsAndSend()
    {
        var post1 = new Mock<IWsPostProcessor<TestRequest1, WsResult<TestResponse1>>>();
        var post2 = new Mock<IWsPostProcessor<TestRequest1, WsResult<TestResponse1>>>();

        post1.Setup(p => p.PostProcessAsync(
                It.IsAny<TestRequest1>(), It.IsAny<WsResult<TestResponse1>>(),
                It.IsAny<IEndpointContext>()))
             .ThrowsAsync(new InvalidOperationException("post boom"));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => CreateInvoker(postProcessors: new[] { post1.Object, post2.Object })
                    .Invoke(_context.Object));

        Assert.Equal("post boom", ex.Message);
        post2.Verify(p => p.PostProcessAsync(
            It.IsAny<TestRequest1>(), It.IsAny<WsResult<TestResponse1>>(),
            It.IsAny<IEndpointContext>()), Times.Never);
        _manager.Verify(m => m.Send(
            It.IsAny<WsTarget>(), It.IsAny<WsMessage>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Invoke_SendThrows_PropagatesAfterHandlerAndPostsRan()
    {
        _manager
            .Setup(m => m.Send(It.IsAny<WsTarget>(), It.IsAny<WsMessage>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("send boom"));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => CreateInvoker(postProcessors: new[] { _postProcessor.Object })
                    .Invoke(_context.Object));

        Assert.Equal("send boom", ex.Message);
        _endpoint.Verify(e => e.HandleAsync(_requestInstance, _context.Object), Times.Once);
        _postProcessor.Verify(p => p.PostProcessAsync(
            _requestInstance, _successResult, _context.Object), Times.Once);
    }

    [Fact]
    public async Task Invoke_EndpointNotRegistered_Throws()
    {
        _services
            .Setup(s => s.GetService(typeof(TestWsEndpoint<TestRequest1, WsResult<TestResponse1>>)))
            .Returns((object)null!);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => CreateInvoker(postProcessors: new[] { _postProcessor.Object })
                    .Invoke(_context.Object));

        _postProcessor.Verify(p => p.PostProcessAsync(
            It.IsAny<TestRequest1>(), It.IsAny<WsResult<TestResponse1>>(),
            It.IsAny<IEndpointContext>()), Times.Never);
        _manager.Verify(m => m.Send(
            It.IsAny<WsTarget>(), It.IsAny<WsMessage>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}