using System.Diagnostics.CodeAnalysis;
using WebSockets.Otp.Abstractions.Connection;

namespace WebSockets.Otp.Abstractions.Utils;

public readonly record struct WsNone();
public readonly record struct WsFailure(string Error, WsErrorCode? Code = null, Exception? InnerException = null);

public static class WsResult
{
    public static WsNone None() => new();
    public static WsFailure Fail(string message, WsErrorCode? code = null, Exception? inner = null) => new(message, code, inner);
}

public readonly record struct WsResult<TValue>
    where TValue : notnull
{
    private readonly bool _isCompleted;
    private readonly bool _isFailed;

    private WsResult(TValue value)
    {
        Value = value;
        _isCompleted = true;
    }

    private WsResult(string message, WsErrorCode? code, Exception? innerException)
    {
        Error = message;
        Code = code;
        InnerException = innerException;
        _isFailed = true;
        _isCompleted = true;
    }

    public TValue? Value { get; }
    public string? Error { get; }
    public WsErrorCode? Code { get; }
    public Exception? InnerException { get; }

    public bool IsCompleted => _isCompleted;

    [MemberNotNullWhen(true, nameof(Value))]
    [MemberNotNullWhen(false, nameof(Error))]
    public bool IsSuccess => !_isFailed && Value is not null;

    [MemberNotNullWhen(false, nameof(Value))]
    [MemberNotNullWhen(true, nameof(Error))]
    public bool IsError => _isFailed && Error is not null;

    public static WsResult<TValue> Complete(TValue value) => new(value);
    public static WsResult<TValue> Fail(string message) => new(message, null, null);
    public static WsResult<TValue> Fail(string message, Exception innerException) => new(message, null, innerException);
    public static WsResult<TValue> Fail(string message, WsErrorCode code) => new(message, code, null);
    public static WsResult<TValue> Fail(string message, WsErrorCode code, Exception innerException) => new(message, code, innerException);

    public static implicit operator WsResult<TValue>(TValue value) => new(value);

    public static implicit operator WsResult<TValue>(WsFailure failure) => new(failure.Error, failure.Code, failure.InnerException);

    public static implicit operator WsResult<TValue>(WsNone _) => new();
}
