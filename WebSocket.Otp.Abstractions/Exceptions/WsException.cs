using WebSockets.Otp.Abstractions.Connection;

namespace WebSockets.Otp.Abstractions.Exceptions;

public class WsException : Exception
{
    public WsException(string message) : base(message) { }

    public WsException(string message, Exception innerException) : base(message, innerException) { }

    public WsException(string message, WsErrorCode code) : base(message) =>
        Code = code;

    public WsException(string message, WsErrorCode code, Exception innerException) : base(message, innerException) =>
        Code = code;

    public WsErrorCode? Code { get; }
}
