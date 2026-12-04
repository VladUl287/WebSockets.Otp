using WebSockets.Otp.Abstractions.Endpoints;
using WebSockets.Otp.Abstractions.Middleware;

namespace WebSockets.Otp.Core.Processors;

internal sealed class UntypedPreProcessorAdapter<TRequest>(IWsPreProcessor inner)
    : IWsPreProcessor<TRequest>
{
    public Task PreProcessAsync(TRequest request, IEndpointContext context) => inner.PreProcessAsync(context);
}
