using WebSockets.Otp.Abstractions.Attributes;
using WebSockets.Otp.Abstractions.Endpoints;
using WebSockets.Otp.Api.Models;

namespace WebSockets.Otp.Api.Endpoints;

[WsProcessor<TestPreProcessor>]
[WsProcessor<LogPreProcessor<int>>]
[WsProcessor<TestProcessor>]
[WsProcessor<LogPostProcessor<int>>]
[WsProcessor<Test3Processor<int, int>>]
[WsEndpoint("test3")]
public class TestEndpoint2 : WsEndpoint<int, int>
{
    public override Task<int> HandleAsync(int request, IEndpointContext context)
    {
        return Task.FromResult(request);
    }
}
