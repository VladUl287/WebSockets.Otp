using WebSockets.Otp.Abstractions.Attributes;
using WebSockets.Otp.Abstractions.Endpoints;

namespace WebSockets.Otp.Api.Endpoints;

[WsProcessor<TestPreProcessor>]
//[WsProcessor<LogPreProcessor<int>>]
[WsProcessor<TestProcessor>]
//[WsProcessor<LogPostProcessor<int>>]
//[WsProcessor<Test3Processor<int, int>>]
[WsEndpoint("echo")]
public class TestEndpoints : WsEndpoint
{
    public override Task HandleAsync(IEndpointContext context)
    {
        return Task.CompletedTask;
    }
}
