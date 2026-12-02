using WebSockets.Otp.Abstractions.Connection;

namespace WebSockets.Otp.Abstractions.Utils.Managers;

public sealed class ResponseManager(
    IWsConnection caller, CorrelationId correlationId, IWsConnectionManager manager)
{
    public bool IsCompleted { get; private set; }
    public bool CanReply => !IsCompleted && !correlationId.IsEmpty;

    public async ValueTask CompleteAsync<TResponse>(TResponse value, CancellationToken ct = default)
        where TResponse : notnull
    {
        EnsureCanReply();

        var envelope = new ResponseMessage(correlationId, value);
        await manager.Send(WsTarget.ToConnection(caller.Id), envelope, ct);
        IsCompleted = true;
    }

    public ValueTask FailAsync(string message, CancellationToken ct = default) =>
        FailAsync(message, WsErrorCode.HandlerFailed, ct);

    public async ValueTask FailAsync(string message, WsErrorCode code, CancellationToken ct = default)
    {
        EnsureCanReply();

        var envelope = new ErrorMessage(correlationId, code, message);
        await manager.Send(WsTarget.ToConnection(caller.Id), envelope, ct);
        IsCompleted = true;
    }

    private void EnsureCanReply()
    {
        if (IsCompleted)
            throw new InvalidOperationException("Response already settled.");

        if (correlationId.IsEmpty)
            throw new InvalidOperationException("Client not expecting response. CorrelationId not presented.");
    }
}
