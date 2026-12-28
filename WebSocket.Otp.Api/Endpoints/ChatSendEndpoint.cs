using WebSockets.Otp.Abstractions.Attributes;
using WebSockets.Otp.Abstractions.Endpoints;
using WebSockets.Otp.Abstractions.Exceptions;
using WebSockets.Otp.Abstractions.Utils;
using WebSockets.Otp.Api.Models;

namespace WebSockets.Otp.Api.Endpoints;


////[Authorize(Policy = "test")]
//[WsProcessor<TestPreProcessor>]
//[WsProcessor<LogPreProcessor<ChatMessage>>]
//[WsProcessor<TestProcessor>]
//[WsProcessor<LogPostProcessor<ChatMessage>>]
//[WsProcessor<Test3Processor<ChatMessage, WsResult<ChatMessage>>>]
[WsEndpoint("chat/message/send", ServiceLifetime.Scoped)]
public sealed class ChatSendEndpoint : WsEndpoint<ChatMessage, WsResult<ChatMessage>>
{
    public override async Task<WsResult<ChatMessage>> HandleAsync(ChatMessage request, IEndpointContext ctx)
    {
        if (string.IsNullOrEmpty(request.Content))
        {
            throw new WsException("");
            //await ctx.Response.FailAsync("");
            return WsResult.Fail("");
        }

        var result = new ChatMessage
        {
            Content = request.Content,
            Timestamp = request.Timestamp,
            ChatId = request.ChatId,
        };

        //await ctx.Response.CompleteAsync(result);
        return WsResult.None();
    }
}
