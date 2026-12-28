using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using WebSockets.Otp.Abstractions.Connection;
using WebSockets.Otp.Abstractions.Endpoints;
using WebSockets.Otp.Abstractions.Exceptions;
using WebSockets.Otp.Abstractions.Middleware;
using WebSockets.Otp.Abstractions.Serializers;
using WebSockets.Otp.Abstractions.Transport;
using WebSockets.Otp.Abstractions.Utils;
using WebSockets.Otp.Core.Extensions;
using WebSockets.Otp.Core.Logging;

namespace WebSockets.Otp.Core.Messages;

public class DefaultMessageDispatcher(
    IServiceScopeFactory scopeFactory, IContextFactory contextFactory, ITrieResolver<WsEndpointInfo> endpointResolver,
    IWsConnectionManager manager, IEndpointAuthorizer endpointAuthorizer, ILogger<DefaultMessageDispatcher> logger) : IMessageDispatcher
{
    public async Task DispatchMessage(
        IGlobalContext context, IMessageSerializer serializer, IMessageBuffer payload, CancellationToken ct)
    {
        WsTelemetry.MessagesReceived.Add(1);
        WsTelemetry.BytesReceived.Add(payload.Memory.Length);

        var startTimestamp = Stopwatch.GetTimestamp();

        var headers = serializer.ReadHeaders(payload.Memory);

        var connId = context.Connection.Id;
        var corrId = headers.CorrelationId;

        try
        {
            var hKey = headers.Key;

            if (hKey.IsEmpty || !endpointResolver.TryResolve(hKey, out var endpointInfo))
            {
                var key = serializer.Deserialize<string>(hKey);

                logger.EndpointNotFound(key);
                await manager.TryFailAsync(connId, corrId, WsErrorCode.UnknownRoute, $"Endpoint not found by key: {key}", ct);
                return;
            }

            await using var scope = scopeFactory.CreateAsyncScope();
            var services = scope.ServiceProvider;

            if (endpointInfo is { Metadata.Count: > 0 })
            {
                var authResult = await endpointAuthorizer.AuthorizeAsync(services, context.Context, endpointInfo);

                if (authResult.IsError)
                {
                    var error = authResult.Error;

                    logger.AuthorizationFailed(error);
                    await manager.TryFailAsync(connId, corrId, WsErrorCode.Unauthorized, error, ct);
                    return;
                }
            }

            var endpointContext = contextFactory.Create(context, services, endpointInfo, headers, ct);
            await endpointInfo
                .GetOrCreateInvoker(services)
                .Invoke(endpointContext);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return;
        }
        catch (WsException ex)
        {
            var code = ex.Code ?? WsErrorCode.Internal;

            if (ex.InnerException is not null)
                logger.InternalError(ex.InnerException);

            await manager.TryFailAsync(connId, corrId, code, ex.Message, ct);
        }
        catch (Exception ex)
        {
            logger.InternalError(ex);

            await manager.TryFailAsync(connId, corrId, WsErrorCode.Internal, "An error occurred while processing the message.", ct);
        }
        finally
        {
            var elapsedMs = Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds;
            WsTelemetry.DispatchDuration.Record(elapsedMs);
        }
    }
}
