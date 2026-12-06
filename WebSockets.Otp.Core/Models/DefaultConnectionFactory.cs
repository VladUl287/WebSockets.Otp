using System.Net.WebSockets;
using WebSockets.Otp.Abstractions.Connection;
using WebSockets.Otp.Abstractions.Serializers;
using WebSockets.Otp.Abstractions.Utils;

namespace WebSockets.Otp.Core.Models;

public sealed class DefaultConnectionFactory(IIdProvider idProvider) : IWsConnectionFactory
{
    public IWsConnection Create(WebSocket socket, IMessageSerializer serializer) =>
        new WsConnection(idProvider.Create(), socket, serializer);
}
