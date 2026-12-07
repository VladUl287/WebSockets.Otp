using System.Text.RegularExpressions;
using WebSockets.Otp.Abstractions.Connection;
using WebSockets.Otp.Abstractions.Utils;

namespace WebSockets.Otp.Core.Extensions;

public static class ConnectionManagerExtensions
{
    public static ValueTask Send(this IWsConnectionManager manager, WsMessage message, CancellationToken ct = default) => 
        manager.Send(WsTarget.Broadcast(), message, ct);

    public static ValueTask Send(this IWsConnectionManager manager, string connectionId, WsMessage message, CancellationToken ct = default) =>
        manager.Send(WsTarget.ToConnection(connectionId), message, ct);

    public static ValueTask Send(this IWsConnectionManager manager, IEnumerable<string> connections, WsMessage message, CancellationToken ct = default) =>
        manager.Send(WsTarget.ToMany(connections: [.. connections]), message, ct);

    public static ValueTask SendToGroup(this IWsConnectionManager manager, string group, WsMessage message, CancellationToken ct = default) =>
        manager.Send(WsTarget.ToGroup(group), message, ct);

    public static ValueTask SendToGroup(this IWsConnectionManager manager, IEnumerable<string> groups, WsMessage message, CancellationToken ct = default) =>
        manager.Send(WsTarget.ToMany(groups: [.. groups]), message, ct);

    public static async ValueTask<bool> TryResponseAsync<TValue>(
        this IWsConnectionManager manager, string connectionId, CorrelationId correlationId, TValue value, CancellationToken ct = default)
    {
        if (correlationId.IsEmpty)
            return false;

        var envelope = new ResponseMessage(correlationId, value);
        await manager.Send(WsTarget.ToConnection(connectionId), envelope, ct);
        return true;
    }

    public static async ValueTask<bool> TryFailAsync(
       this IWsConnectionManager manager,
       string connectionId,
       CorrelationId correlationId,
       WsErrorCode code,
       string message,
       CancellationToken ct = default)
    {
        if (correlationId.IsEmpty)
            return false;

        var envelope = new ErrorMessage(correlationId, code, message);
        await manager.Send(WsTarget.ToConnection(connectionId), envelope, ct);
        return true;
    }
}
