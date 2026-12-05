using Microsoft.Extensions.DependencyInjection;
using WebSockets.Otp.Abstractions.Endpoints;
using WebSockets.Otp.Abstractions.Middleware;

namespace WebSockets.Otp.Core.Services.Endpoints;

public sealed class RequestEndpointInvoker<TWsEndpoint, TRequest>
    (IWsPreProcessor<TRequest>[] preProcessors, IWsPostProcessor<TRequest>[] postProcessors) : IEndpointInvoker
    where TWsEndpoint : WsEndpoint<TRequest>
    where TRequest : notnull
{
    public async Task Invoke(IEndpointContext context)
    {
        var request = context.Connection.Serializer.Deserialize<TRequest>(context.Message) ??
             throw new NullReferenceException(
                $"Deserialization returned null for {typeof(TRequest).Name} at endpoint {typeof(TWsEndpoint).Name}.");

        foreach (var preProcessor in preProcessors)
        {
            await preProcessor.PreProcessAsync(request, context);

            if (context.Response.IsCompleted)
                return;
        }

        await context.Services
            .GetRequiredService<TWsEndpoint>()
            .HandleAsync(request, context);

        foreach (var postProcessor in postProcessors)
            await postProcessor.PostProcessAsync(request, context);
    }
}
