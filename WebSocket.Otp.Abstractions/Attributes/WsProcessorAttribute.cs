using WebSockets.Otp.Abstractions.Middleware;

namespace WebSockets.Otp.Abstractions.Attributes;

[AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
public sealed class WsProcessorAttribute<TProcessor> : Attribute where TProcessor : IWsProcessor
{ }
