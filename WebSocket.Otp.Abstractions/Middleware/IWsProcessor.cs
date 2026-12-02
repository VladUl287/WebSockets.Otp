using WebSockets.Otp.Abstractions.Endpoints;

namespace WebSockets.Otp.Abstractions.Middleware;

public interface IWsProcessor
{ }

public interface IWsPreProcessor : IWsProcessor
{
    Task PreProcessAsync(IEndpointContext context);
}

public interface IWsPreProcessor<in TRequest> : IWsProcessor
    where TRequest : notnull
{
    Task PreProcessAsync(TRequest request, IEndpointContext context);
}

public interface IWsPostProcessor : IWsProcessor
{
    Task PostProcessAsync(IEndpointContext context);
}

public interface IWsPostProcessor<TRequest> : IWsProcessor
{
    Task PostProcessAsync(TRequest request, IEndpointContext context);
}

public interface IWsPostProcessor<TRequest, TResponse> : IWsProcessor
    where TRequest : notnull
    where TResponse : notnull
{
    Task PostProcessAsync(TRequest request, TResponse response, IEndpointContext context);
}
