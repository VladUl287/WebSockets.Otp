using WebSockets.Otp.Abstractions.Endpoints;
using WebSockets.Otp.Abstractions.Middleware;

namespace WebSockets.Otp.Core.Processors;

internal sealed class RequestOnlyPostProcessorAdapter<TRequest, TResponse>(
    IWsPostProcessor<TRequest> postProcessor) : IWsPostProcessor<TRequest, TResponse>
{
    public Task PostProcessAsync(TRequest request, TResponse response, IEndpointContext context) =>
        postProcessor.PostProcessAsync(request, context);
}
