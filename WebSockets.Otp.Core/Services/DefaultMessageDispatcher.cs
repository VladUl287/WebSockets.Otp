using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WebSockets.Otp.Abstractions.Connection;
using WebSockets.Otp.Abstractions.Contracts;
using WebSockets.Otp.Abstractions.Endpoints;
using WebSockets.Otp.Abstractions.Serializers;
using WebSockets.Otp.Abstractions.Transport;
using WebSockets.Otp.Abstractions.Utils;
using WebSockets.Otp.Core.Extensions;
using WebSockets.Otp.Core.Logging;

namespace WebSockets.Otp.Core.Services;

public class DefaultMessageDispatcher(
    IServiceScopeFactory scopeFactory, IContextFactory contextFactory, ITrieResolver<WsEndpointInfo> endpointResolver,
    IWsConnectionManager manager, ILogger<DefaultMessageDispatcher> logger) : IMessageDispatcher
{
    public async Task DispatchMessage(
        IGlobalContext context, IMessageSerializer serializer, IMessageBuffer payload, CancellationToken ct)
    {
        var headers = serializer.ReadHeaders(payload.Memory);

        var connId = context.Connection.Id;
        var corrId = headers.CorrelationId;
        try
        {
            if (headers.Key.IsEmpty || !endpointResolver.TryResolve(headers.Key, out var endpointInfo))
            {
                var key = serializer.Deserialize<string>(headers.Key);
                logger.EndpointNotFound(key);
                await manager.TryFailAsync(connId, corrId, WsErrorCode.UnknownRoute, $"Endpoint not found by key: {key}", ct);
                return;
            }

            await using var scope = scopeFactory.CreateAsyncScope();
            var services = scope.ServiceProvider;

            if (endpointInfo is { Metadata.Count: > 0 })
            {
                var result = await services
                    .GetRequiredService<IEndpointAuthorizer>()
                    .AuthorizeAsync(services, context.Context, endpointInfo);

                if (result.IsError)
                {
                    var msg = result.Error.Value;
                    logger.AuthorizationFailed(msg);
                    await manager.TryFailAsync(connId, corrId, WsErrorCode.Unauthorized, msg, ct);
                    return;
                }
            }

            var endpointContext = contextFactory.Create(context, services, endpointInfo, headers, ct);
            await endpointInfo.Invoker.Invoke(endpointContext);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex)
        {
            logger.InternalError(ex);

            await manager.TryFailAsync(
                context.Connection.Id, headers.CorrelationId, WsErrorCode.Internal, "An error occurred while processing the message.", ct);
        }
    }
}
