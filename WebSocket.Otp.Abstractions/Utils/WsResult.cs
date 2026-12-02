using WebSockets.Otp.Abstractions.Connection;

namespace WebSockets.Otp.Abstractions.Utils;

public readonly record struct WsResult<TValue>
    where TValue : notnull
{
    private WsResult(TValue value)
    {
        Value = value;
        IsComplete = true;
    }

    private WsResult(string message, WsErrorCode? code, Exception? innerException)
    {
        Error = message;
        Code = code;
        InnerException = innerException;
        IsComplete = false;
    }

    public TValue? Value { get; }
    public string? Error { get; }
    public WsErrorCode? Code { get; }
    public Exception? InnerException { get; }
    public bool IsComplete { get; }

    public static WsResult<TValue> Complete(TValue value) => new(value);
    public static WsResult<TValue> Fail(string message) => new(message, null, null);
    public static WsResult<TValue> Fail(string message, Exception innerException) => new(message, null, innerException);
    public static WsResult<TValue> Fail(string message, WsErrorCode code) => new(message, code, null);
    public static WsResult<TValue> Fail(string message, WsErrorCode code, Exception innerException) => new(message, code, innerException);

    public static implicit operator WsResult<TValue>(TValue value) => new(value);
}
