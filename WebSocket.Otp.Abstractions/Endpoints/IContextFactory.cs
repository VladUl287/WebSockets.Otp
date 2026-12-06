using Microsoft.AspNetCore.Http;
using WebSockets.Otp.Abstractions.Connection;

namespace WebSockets.Otp.Abstractions.Endpoints;

public interface IContextFactory
{
    IGlobalContext Create(IWsConnection connection, HttpContext context);

    IEndpointContext Create(
        IGlobalContext global,
        IServiceProvider services,
        WsEndpointInfo endpoint,
        MessageHeaders headers,
        CancellationToken token);
}
