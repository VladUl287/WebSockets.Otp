using WebSockets.Otp.Abstractions.Connection;
using WebSockets.Otp.Abstractions.Utils;

namespace WebSockets.Otp.Core.Extensions;

public static class ConnectionManagerExtensions
{
    public static ValueTask Send(
        this IWsConnectionManager manager, string connectionId, WsMessage message, CancellationToken ct = default) =>
        manager.Send(WsTarget.ToConnection(connectionId), message, ct);

    public static ValueTask TrySendErrorAsync(
       this IWsConnectionManager manager, string connectionId, CorrelationId correlationId,
       WsErrorCode code, string message, CancellationToken ct = default)
    {
        if (correlationId.IsEmpty)
            return ValueTask.CompletedTask;

        return manager.Send(
            WsTarget.ToConnection(connectionId),
            new ErrorMessage(correlationId, code, message),
            ct);
    }
}
