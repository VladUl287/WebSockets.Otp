using WebSockets.Otp.Abstractions.Connection;

namespace WebSockets.Otp.Abstractions.Utils.Managers;

public sealed class ResponseManager(
    IWsConnection caller,
    CorrelationId correlationId,
    IWsConnectionManager manager)
{
    public bool IsCompleted { get; private set; }
    public bool CanReply => !IsCompleted && !correlationId.IsEmpty;

    public ValueTask CompleteAsync<TResponse>(TResponse value, CancellationToken ct = default)
        where TResponse : notnull =>
        SendAsync(new ResponseMessage(correlationId, value), ct);

    public ValueTask FailAsync(string message, CancellationToken ct = default) =>
        FailAsync(message, WsErrorCode.HandlerFailed, ct);

    public ValueTask FailAsync(string message, WsErrorCode code, CancellationToken ct = default) =>
        SendAsync(new ErrorMessage(correlationId, code, message), ct);

    private async ValueTask SendAsync<TEnvelope>(TEnvelope envelope, CancellationToken ct)
        where TEnvelope : WsMessage
    {
        if (IsCompleted)
            throw new InvalidOperationException("Response already settled.");

        if (correlationId.IsEmpty)
            throw new InvalidOperationException("Client not expecting response. CorrelationId not presented.");

        await manager.Send(WsTarget.ToConnection(caller.Id), envelope, ct);
        IsCompleted = true;
    }
}

