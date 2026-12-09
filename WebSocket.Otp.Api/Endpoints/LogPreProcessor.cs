using System.IO.Hashing;
using WebSockets.Otp.Abstractions.Endpoints;
using WebSockets.Otp.Abstractions.Middleware;

namespace WebSockets.Otp.Api.Endpoints;

public class TestPreProcessor : IWsPreProcessor
{
    public Task PreProcessAsync(IEndpointContext context)
    {
        var hash = XxHash64.HashToUInt64(context.Message.Span);
        return Task.CompletedTask;
    }
}

public class LogPreProcessor<TRequest>(ILogger<LogPreProcessor<TRequest>> logger) : IWsPreProcessor<TRequest>
{
    public Task PreProcessAsync(TRequest request, IEndpointContext context)
    {
        logger.LogInformation(request.ToString());
        return Task.CompletedTask;
    }
}

public class TestProcessor : IWsPostProcessor
{
    public Task PostProcessAsync(IEndpointContext context)
    {
        return Task.CompletedTask;
    }
}

public class LogPostProcessor<TRequest>(ILogger<LogPostProcessor<TRequest>> logger) : IWsPostProcessor<TRequest>
{
    public Task PostProcessAsync(TRequest request, IEndpointContext context)
    {
        return Task.CompletedTask;
    }
}

public class Test3Processor<TRequest, TResponse> : IWsPostProcessor<TRequest, TResponse>
{
    public Task PostProcessAsync(TRequest request, TResponse response, IEndpointContext context)
    {
        return Task.CompletedTask;
    }
}
