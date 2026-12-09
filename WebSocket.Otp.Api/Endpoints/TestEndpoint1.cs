using WebSockets.Otp.Abstractions.Attributes;
using WebSockets.Otp.Abstractions.Endpoints;
using WebSockets.Otp.Api.Models;

namespace WebSockets.Otp.Api.Endpoints;

[WsProcessor<TestPreProcessor>]
[WsProcessor<LogPreProcessor<int>>]
[WsProcessor<TestProcessor>]
[WsProcessor<LogPostProcessor<int>>]
[WsEndpoint("test1")]
public class TestEndpoint1 : WsEndpoint<int>
{
    public override Task HandleAsync(int request, IEndpointContext context)
    {
        return Task.CompletedTask;
    }
}
