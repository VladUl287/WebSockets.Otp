using Moq;
using WebSockets.Otp.Abstractions.Connection;
using WebSockets.Otp.Abstractions.Utils;
using WebSockets.Otp.Abstractions.Utils.Managers;

namespace WebSockets.Otp.Core.Tests.Endpoints;

public sealed class ResponseManagerTests
{
    private readonly Mock<IWsConnection> _caller;
    private readonly Mock<IWsConnectionManager> _manager;
    private readonly string _callerId;
    private readonly CorrelationId _correlationId;
    private readonly ResponseManager _sut;

    public ResponseManagerTests()
    {
        _callerId = Guid.NewGuid().ToString();

        _caller = new Mock<IWsConnection>();
        _caller.SetupGet(c => c.Id).Returns(_callerId);

        _manager = new Mock<IWsConnectionManager>();
        _manager
            .Setup(m => m.Send(It.IsAny<WsTarget>(), It.IsAny<WsMessage>(), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);

        _correlationId = (CorrelationId)1;
        _sut = new ResponseManager(_caller.Object, _correlationId, _manager.Object);
    }

    private ResponseManager CreateSut(CorrelationId cid) => new(_caller.Object, cid, _manager.Object);

    private void CaptureSend(out Func<WsMessage> envelope, out Func<WsTarget> target)
    {
        WsMessage capturedEnvelope = null!;
        WsTarget capturedTarget = default;

        _manager
            .Setup(m => m.Send(It.IsAny<WsTarget>(), It.IsAny<WsMessage>(), It.IsAny<CancellationToken>()))
            .Callback<WsTarget, WsMessage, CancellationToken>((t, e, _) =>
            {
                capturedTarget = t;
                capturedEnvelope = e;
            })
            .Returns(ValueTask.CompletedTask);

        envelope = () => capturedEnvelope;
        target = () => capturedTarget;
    }

    [Fact]
    public void Constructor_DoesNotSend()
    {
        _manager.Verify(
            m => m.Send(It.IsAny<WsTarget>(), It.IsAny<WsMessage>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public void IsCompleted_IsFalse_Initially() => Assert.False(_sut.IsCompleted);

    [Fact]
    public void CanReply_IsTrue_WhenCorrelationIdPresentAndNotCompleted()
        => Assert.True(_sut.CanReply);

    [Fact]
    public void CanReply_IsFalse_WhenCorrelationIdEmpty()
        => Assert.False(CreateSut(default).CanReply);

    [Fact]
    public async Task CompleteAsync_SendsToCallerConnection()
    {
        await _sut.CompleteAsync("payload");

        _manager.Verify(m => m.Send(
            It.Is<WsTarget>(t => t.Equals(WsTarget.ToConnection(_callerId))),
            It.IsAny<WsMessage>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CompleteAsync_SendsResponseMessage_WithCorrelationId()
    {
        CaptureSend(out var envelope, out _);

        await _sut.CompleteAsync("payload");

        var msg = Assert.IsType<ResponseMessage>(envelope());
        Assert.Equal(_correlationId, msg.CorrelationId);
        Assert.Equal("payload", msg.Value);
    }

    [Fact]
    public async Task CompleteAsync_SetsIsCompletedTrue()
    {
        await _sut.CompleteAsync("payload");
        Assert.True(_sut.IsCompleted);
    }

    [Fact]
    public async Task CompleteAsync_PropagatesCancellationToken()
    {
        using var cts = new CancellationTokenSource();
        await _sut.CompleteAsync("payload", cts.Token);

        _manager.Verify(m => m.Send(
            It.IsAny<WsTarget>(),
            It.IsAny<WsMessage>(),
            cts.Token), Times.Once);
    }

    [Fact]
    public async Task CompleteAsync_WhenAlreadyCompleted_ThrowsAndDoesNotSendAgain()
    {
        await _sut.CompleteAsync("first");
        _manager.Invocations.Clear();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _sut.CompleteAsync("second").AsTask());

        Assert.Contains("already settled", ex.Message, StringComparison.OrdinalIgnoreCase);
        _manager.Verify(
            m => m.Send(It.IsAny<WsTarget>(), It.IsAny<WsMessage>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task CompleteAsync_WhenCorrelationIdEmpty_ThrowsAndDoesNotSend()
    {
        var sut = CreateSut(default);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => sut.CompleteAsync("payload").AsTask());

        Assert.Contains("CorrelationId", ex.Message, StringComparison.OrdinalIgnoreCase);
        _manager.Verify(
            m => m.Send(It.IsAny<WsTarget>(), It.IsAny<WsMessage>(), It.IsAny<CancellationToken>()),
            Times.Never);
        Assert.False(sut.IsCompleted);
    }

    [Fact]
    public async Task CompleteAsync_WhenSendThrows_LeavesStateUnsettled()
    {
        _manager
            .Setup(m => m.Send(It.IsAny<WsTarget>(), It.IsAny<WsMessage>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("transport down"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.CompleteAsync("payload").AsTask());

        Assert.False(_sut.IsCompleted);
        Assert.True(_sut.CanReply);
    }

    [Fact]
    public async Task CompleteAsync_AfterSuccessfulSettle_CanReplyBecomesFalse()
    {
        await _sut.CompleteAsync("payload");
        Assert.False(_sut.CanReply);
    }

    [Fact]
    public async Task FailAsync_DefaultOverload_UsesHandlerFailedCode()
    {
        CaptureSend(out var envelope, out _);

        await _sut.FailAsync("boom");

        var msg = Assert.IsType<ErrorMessage>(envelope());
        Assert.Equal(_correlationId, msg.CorrelationId);
        Assert.Equal(WsErrorCode.HandlerFailed, msg.Code);
        Assert.Equal("boom", msg.Message);
    }

    [Fact]
    public async Task FailAsync_DefaultOverload_SendsToCallerConnection()
    {
        await _sut.FailAsync("boom");

        _manager.Verify(m => m.Send(
            It.Is<WsTarget>(t => t.Equals(WsTarget.ToConnection(_callerId))),
            It.IsAny<WsMessage>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task FailAsync_DefaultOverload_SetsIsCompletedTrue()
    {
        await _sut.FailAsync("boom");
        Assert.True(_sut.IsCompleted);
    }

    [Fact]
    public async Task FailAsync_WithExplicitCode_UsesThatCode()
    {
        CaptureSend(out var envelope, out _);

        await _sut.FailAsync("nope", WsErrorCode.InvalidPayload);

        var msg = Assert.IsType<ErrorMessage>(envelope());
        Assert.Equal(WsErrorCode.InvalidPayload, msg.Code);
        Assert.Equal("nope", msg.Message);
    }

    [Fact]
    public async Task FailAsync_WithExplicitCode_SetsIsCompletedTrue()
    {
        await _sut.FailAsync("nope", WsErrorCode.InvalidPayload);
        Assert.True(_sut.IsCompleted);
    }

    [Fact]
    public async Task FailAsync_PropagatesCancellationToken()
    {
        using var cts = new CancellationTokenSource();
        await _sut.FailAsync("boom", WsErrorCode.HandlerFailed, cts.Token);

        _manager.Verify(m => m.Send(
            It.IsAny<WsTarget>(),
            It.IsAny<WsMessage>(),
            cts.Token), Times.Once);
    }

    [Fact]
    public async Task FailAsync_WhenAlreadyCompleted_Throws()
    {
        await _sut.FailAsync("first");
        _manager.Invocations.Clear();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _sut.FailAsync("second").AsTask());

        Assert.Contains("already settled", ex.Message, StringComparison.OrdinalIgnoreCase);
        _manager.Verify(
            m => m.Send(It.IsAny<WsTarget>(), It.IsAny<WsMessage>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task FailAsync_WhenCorrelationIdEmpty_ThrowsAndDoesNotSend()
    {
        var sut = CreateSut(default);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => sut.FailAsync("boom").AsTask());

        Assert.Contains("CorrelationId", ex.Message, StringComparison.OrdinalIgnoreCase);
        _manager.Verify(
            m => m.Send(It.IsAny<WsTarget>(), It.IsAny<WsMessage>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task FailAsync_WhenSendThrows_LeavesStateUnsettled()
    {
        _manager
            .Setup(m => m.Send(It.IsAny<WsTarget>(), It.IsAny<WsMessage>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("transport down"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.FailAsync("boom").AsTask());

        Assert.False(_sut.IsCompleted);
        Assert.True(_sut.CanReply);
    }

    [Fact]
    public async Task CompleteThenFail_Throws_OnSecondCall()
    {
        await _sut.CompleteAsync("ok");
        await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.FailAsync("bad").AsTask());
    }

    [Fact]
    public async Task FailThenComplete_Throws_OnSecondCall()
    {
        await _sut.FailAsync("bad");
        await Assert.ThrowsAsync<InvalidOperationException>(() => _sut.CompleteAsync("ok").AsTask());
    }
}