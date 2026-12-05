using WebSockets.Otp.Abstractions.Endpoints;
using WebSockets.Otp.Abstractions.Middleware;

namespace WebSockets.Otp.Core.Processors;

internal sealed class UntypedPostProcessorAdapter<TRequest, TResponse>(
    IWsPostProcessor postProcessor) : IWsPostProcessor<TRequest, TResponse>
{
    public Task PostProcessAsync(TRequest request, TResponse response, IEndpointContext context) =>
        postProcessor.PostProcessAsync(context);
}

internal sealed class UntypedPostProcessorAdapter<TRequest>(IWsPostProcessor postProcessor)
    : IWsPostProcessor<TRequest>
{
    public Task PostProcessAsync(TRequest request, IEndpointContext context) =>
        postProcessor.PostProcessAsync(context);
}