using WebSockets.Otp.Abstractions.Endpoints;

namespace WebSockets.Otp.Abstractions.Middleware;

public interface IWsProcessor
{ }

public interface IWsPreProcessor : IWsProcessor
{
    Task PreProcessAsync(IEndpointContext context);
}

public interface IWsPreProcessor<in TRequest> : IWsProcessor
{
    Task PreProcessAsync(TRequest request, IEndpointContext context);
}

public interface IWsPostProcessor : IWsProcessor
{
    Task PostProcessAsync(IEndpointContext context);
}

public interface IWsPostProcessor<in TRequest> : IWsProcessor
{
    Task PostProcessAsync(TRequest request, IEndpointContext context);
}

public interface IWsPostProcessor<in TRequest, in TResponse> : IWsProcessor
{
    Task PostProcessAsync(TRequest request, TResponse response, IEndpointContext context);
}
