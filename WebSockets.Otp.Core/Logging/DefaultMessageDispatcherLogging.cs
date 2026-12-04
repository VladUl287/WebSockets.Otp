using Microsoft.Extensions.Logging;

namespace WebSockets.Otp.Core.Logging;

internal static partial class DefaultMessageDispatcherLogging
{
    [LoggerMessage(Level = LogLevel.Error, Message = "Authorization failed. Reason: '{Reason}'")]
    internal static partial void AuthorizationFailed(this ILogger logger, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "Endpoint not found for key '{Key}'")]
    internal static partial void EndpointNotFound(this ILogger logger, string? key);

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to dispatch message")]
    internal static partial void InternalError(this ILogger logger, Exception exception);
}
