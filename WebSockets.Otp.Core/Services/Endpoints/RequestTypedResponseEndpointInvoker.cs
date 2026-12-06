using Microsoft.Extensions.DependencyInjection;
using System.Reflection.Metadata.Ecma335;
using WebSockets.Otp.Abstractions.Connection;
using WebSockets.Otp.Abstractions.Endpoints;
using WebSockets.Otp.Abstractions.Middleware;
using WebSockets.Otp.Abstractions.Utils;
using WebSockets.Otp.Core.Extensions;

namespace WebSockets.Otp.Core.Services.Endpoints;

public sealed class RequestTypedResponseEndpointInvoker<TWsEndpoint, TRequest, TResponse>(
    IWsPreProcessor<TRequest>[] preProcessors, IWsPostProcessor<TRequest, WsResult<TResponse>>[] postProcessors) : IEndpointInvoker
    where TWsEndpoint : WsEndpoint<TRequest, WsResult<TResponse>>
    where TRequest : notnull
    where TResponse : notnull
{
    public async Task Invoke(IEndpointContext context)
    {
        var connection = context.Connection;
        var token = context.Token;
        var correlationId = context.MessageHeaders.CorrelationId;

        var request = connection.Serializer.Deserialize<TRequest>(context.Message);
        if (request is null)
        {
            await context.Manager.TryFailAsync(
                connection.Id, correlationId, WsErrorCode.InvalidPayload, $"Deserialization returned null for {typeof(TRequest).Name} at endpoint {typeof(TWsEndpoint).Name}.", token);
            return;
        }

        foreach (var preProcessor in preProcessors)
        {
            await preProcessor.PreProcessAsync(request, context);

            if (context.Response.IsCompleted)
                return;
        }

        var response = await context.Services
            .GetRequiredService<TWsEndpoint>()
            .HandleAsync(request, context);

        foreach (var postProcessor in postProcessors)
            await postProcessor.PostProcessAsync(request, response, context);

        if (response.IsCompleted && context.Response.CanReply)
        {
            if (response.IsError)
            {
                var errorCode = response.Code ?? WsErrorCode.HandlerFailed;
                var errorResponse = new ErrorMessage(correlationId, errorCode, response.Error);
                await context.Manager.Send(connection.Id, errorResponse, token);
                return;
            }

            if (response.IsSuccess)
            {
                var responseMessage = new ResponseMessage(correlationId, response.Value);
                await context.Manager.Send(connection.Id, responseMessage, token);
                return;
            }
        }

        if (context.Response.IsCompleted)
            return;

        throw new InvalidOperationException("Response not provided by Endpoint");
    }
}
