using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.Net.WebSockets;
using WebSockets.Otp.Abstractions.Connection;
using WebSockets.Otp.Abstractions.Contracts;
using WebSockets.Otp.Abstractions.Endpoints;
using WebSockets.Otp.Abstractions.Middleware;
using WebSockets.Otp.Abstractions.Options;
using WebSockets.Otp.Abstractions.Serializers;
using WebSockets.Otp.Abstractions.Transport;
using WebSockets.Otp.Abstractions.Utils;
using WebSockets.Otp.Core.Logging;

namespace WebSockets.Otp.Core.Middleware;

public sealed class DefaultConnectionHandler(
    IWsConnectionManager connectionManager, IWsConnectionFactory connectionFactory, IHandshakeHandler handshakeService,
    IContextFactory contextFactory, IMessageProcessor messageProcessor, ISerializerStore serializerStore,
    ILogger<DefaultConnectionHandler> logger) : IConnectionHandler
{
    public async Task HandleAsync(HttpContext context, WsOptions options)
    {
        var startTimestamp = Stopwatch.GetTimestamp();

        WsTelemetry.ActiveConnections.Add(1);
        WsTelemetry.TotalConnections.Add(1);

        var token = context.RequestAborted;
        if (token.IsCancellationRequested)
            return;

        using var socket = await context.WebSockets.AcceptWebSocketAsync();

        var negotiateResult = await NegotiateAsync(context, socket, options, token);
        if (negotiateResult.IsError)
            return;

        var serializer = negotiateResult.Value;
        var connection = connectionFactory.Create(socket, serializer);
        if (!await connectionManager.TryAdd(connection, token))
        {
            logger.ConnectionAddFailed(connection.Id, context);
            return;
        }

        logger.ConnectionEstablished(connection.Id, context);

        var globalContext = contextFactory.Create(connection, context);
        try
        {
            if (options.OnConnected is not null)
                await options.OnConnected(globalContext);

            await messageProcessor.Process(globalContext, serializer, options, token);
        }
        finally
        {
            await connectionManager.TryRemove(connection.Id, token);

            if (options.OnDisconnected is not null)
                await options.OnDisconnected(globalContext);

            WsTelemetry.ActiveConnections.Add(-1);

            var elapsedSeconds = Stopwatch.GetElapsedTime(startTimestamp).TotalSeconds;
            WsTelemetry.ConnectionDuration.Record(elapsedSeconds);
        }
    }

    private async ValueTask<Result<IMessageSerializer, Error>> NegotiateAsync(
       HttpContext context, WebSocket socket, WsOptions options, CancellationToken token)
    {
        try
        {
            var handshake = await handshakeService.HandleAsync(socket, options, token);
            if (handshake.IsError)
            {
                logger.HandshakeFailed(handshake.Error.Value, context);
                return new Error();
            }

            var protocol = handshake.Value.Protocol;
            if (!serializerStore.TryGet(protocol, out var serializer))
            {
                logger.SerializerNotFound(protocol, context);
                return new Error();
            }

            logger.HandshakeCompleted(protocol, context);
            return Result<IMessageSerializer, Error>.Success(serializer);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return new Error();
        }
        catch (Exception ex)
        {
            logger.HandshakeThrew(ex, context);
            return new Error();
        }
    }
}
