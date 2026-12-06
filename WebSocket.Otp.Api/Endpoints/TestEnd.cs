
using FastEndpoints;
using WebSockets.Otp.Api.Models;

namespace WebSockets.Otp.Api.Endpoints;

public class TestEnd : FastEndpoints.Endpoint<ChatMessage, ChatMessage>
{
    public override void Configure()
    {
        base.Configure();
    }

    public override Task HandleAsync(ChatMessage req, CancellationToken ct)
    {
        return base.HandleAsync(req, ct);
    }
}
