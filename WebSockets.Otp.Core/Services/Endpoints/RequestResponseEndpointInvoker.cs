using Microsoft.Extensions.DependencyInjection;
using WebSockets.Otp.Abstractions.Connection;
using WebSockets.Otp.Abstractions.Endpoints;
using WebSockets.Otp.Core.Extensions;

namespace WebSockets.Otp.Core.Services.Endpoints;

public sealed class RequestResponseEndpointInvoker<TWsEndpoint, TRequest, TResponse> : IEndpointInvoker
    where TWsEndpoint : WsEndpoint<TRequest, TResponse>
    where TRequest : notnull
    where TResponse : notnull
{
    public async Task Invoke(IEndpointContext context)
    {
        var correlationId = context.MessageHeaders.CorrelationId;
        var connection = context.Connection;
        var ct = context.Token;

        var request = connection.Serializer.Deserialize<TRequest>(context.Message);
        if (request is null)
        {
            await context.Manager.TryFailAsync(
                connection.Id, correlationId, WsErrorCode.InvalidPayload, 
                $"Deserialization returned null for {typeof(TRequest).Name} at endpoint {typeof(TWsEndpoint).Name}.", ct);
            return;
        }

        var response = await context.Services
            .GetRequiredService<TWsEndpoint>()
            .HandleAsync(request, context);

        if (context.Response.CanReply)
        {
            await context.Manager.TryResponseAsync(connection.Id, correlationId, response, ct);
        }
    }
}
