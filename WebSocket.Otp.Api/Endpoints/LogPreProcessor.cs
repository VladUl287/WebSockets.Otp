using WebSockets.Otp.Abstractions.Endpoints;
using WebSockets.Otp.Abstractions.Middleware;

namespace WebSockets.Otp.Api.Endpoints;

public class LogPreProcessor<TRequest>(ILogger<LogPreProcessor<TRequest>> logger) : IWsPreProcessor<TRequest>
{
    public Task PreProcessAsync(TRequest request, IEndpointContext context)
    {
        logger.LogInformation(request.ToString());
        return Task.CompletedTask;
    }
}
