using Microsoft.Extensions.DependencyInjection;
using WebSockets.Otp.Abstractions.Connection;
using WebSockets.Otp.Abstractions.Endpoints;
using WebSockets.Otp.Abstractions.Middleware;
using WebSockets.Otp.Core.Extensions;

namespace WebSockets.Otp.Core.Services.Endpoints;

public sealed class RequestResponseEndpointInvoker<TWsEndpoint, TRequest, TResponse>(
    IWsPreProcessor<TRequest>[] preProcessors, IWsPostProcessor<TRequest, TResponse>[] postProcessors) : IEndpointInvoker
    where TWsEndpoint : WsEndpoint<TRequest, TResponse>
    where TRequest : notnull
    where TResponse : notnull
{
    public async Task Invoke(IEndpointContext context)
    {
        var conn = context.Connection;
        var corrId = context.MessageHeaders.CorrelationId;
        var connId = conn.Id;
        var ct = context.Token;

        var request = conn.Serializer.Deserialize<TRequest>(context.Message);
        if (request is null)
        {
            await context.Manager.TryFailAsync(connId, corrId, WsErrorCode.InvalidPayload,
                $"Deserialization returned null for {typeof(TRequest).Name} at endpoint {typeof(TWsEndpoint).Name}.", ct);
            return;
        }

        foreach (var preProcessor in preProcessors)
        {
            await preProcessor.PreProcessAsync(request, context);

            if (context.Response.IsCompleted)
                return;
        }

        var response = await context.Services
            .GetRequiredService<TWsEndpoint>()
            .HandleAsync(request, context);

        foreach (var postProcessor in postProcessors)
            await postProcessor.PostProcessAsync(request, response, context);

        if (context.Response.CanReply)
            await context.Manager.TryResponseAsync(connId, corrId, response, ct);
    }
}
