using Microsoft.Extensions.DependencyInjection;
using WebSockets.Otp.Abstractions.Endpoints;
using WebSockets.Otp.Abstractions.Middleware;

namespace WebSockets.Otp.Core.Services.Endpoints;

public sealed class EmptyEndpointInvoker<TWsEndpoint>
    (IWsPreProcessor[] preProcessors, IWsPostProcessor[] postProcessors) : IEndpointInvoker
    where TWsEndpoint : WsEndpoint
{
    public async Task Invoke(IEndpointContext context)
    {
        foreach (var preProcessor in preProcessors)
        {
            await preProcessor.PreProcessAsync(context);

            if (context.Response.IsCompleted)
                return;
        }

        await context.Services
            .GetRequiredService<TWsEndpoint>()
            .HandleAsync(context);

        foreach (var postProcessor in postProcessors)
            await postProcessor.PostProcessAsync(context);
    }
}
