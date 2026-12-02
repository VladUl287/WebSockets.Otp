using WebSockets.Otp.Abstractions.Endpoints;

namespace WebSockets.Otp.Abstractions.Middleware;

public interface IProcessor
{ }

public interface IPreProcessor : IProcessor
{
    Task PreProcessAsync(IEndpointContext context);
}

public interface IPreProcessor<in TRequest> : IProcessor
    where TRequest : notnull
{
    Task PreProcessAsync(TRequest request, IEndpointContext context);
}

public interface IPreProcessor<in TRequest, TResponse> : IProcessor
    where TRequest : notnull
{
    Task PreProcessAsync(TRequest request, IEndpointContext context);
}

public interface IPostProcessor : IProcessor
{
    Task PostProcessAsync(IEndpointContext context);
}

public interface IPostProcessor<TRequest> : IProcessor
{
    Task PostProcessAsync(TRequest request, IEndpointContext context);
}

public interface IPostProcessor<TRequest, TResponse> : IProcessor
    where TRequest : notnull
    where TResponse : notnull
{
    Task PostProcessAsync(TRequest request, TResponse response, IEndpointContext context);
}
