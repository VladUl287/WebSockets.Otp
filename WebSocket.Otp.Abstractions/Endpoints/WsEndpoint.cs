namespace WebSockets.Otp.Abstractions.Endpoints;

public interface IWsEndpoint
{ }

public abstract class WsEndpoint : IWsEndpoint
{
    public abstract Task HandleAsync(IEndpointContext context);
}

public abstract class WsEndpoint<TRequest> : IWsEndpoint
{
    public abstract Task HandleAsync(TRequest request, IEndpointContext context);
}

public abstract class WsEndpoint<TRequest, TResponse> : IWsEndpoint
{
    public abstract Task<TResponse> HandleAsync(TRequest request, IEndpointContext context);
}
