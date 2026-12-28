using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace WebSockets.Otp.Core;

internal static class WsTelemetry
{
    public const string Name = "WebSockets.Otp";
    public const string Version = "0.1.3";

    public static readonly ActivitySource ActivitySource = new(Name, Version);

    public static readonly Meter Meter = new(Name, Version);

    public static readonly Counter<long> MessagesReceived =
        Meter.CreateCounter<long>(
            "ws.otp.messages.received",
            unit: "{message}",
            description: "Total number of WebSocket messages received");

    public static readonly Counter<long> BytesReceived =
        Meter.CreateCounter<long>(
            "ws.otp.bytes.received",
            unit: "By",
            description: "Total number of bytes received over WebSocket");

    public static readonly Histogram<double> DispatchDuration =
        Meter.CreateHistogram<double>(
            "ws.otp.dispatch.duration",
            unit: "ms",
            description: "Duration of incoming message dispatch");

    

    public static readonly UpDownCounter<int> ActiveConnections =
       Meter.CreateUpDownCounter<int>(
           "ws.otp.connections.active",
           unit: "{connection}",
           description: "Number of active WebSocket connections");

    public static readonly Counter<long> TotalConnections =
        Meter.CreateCounter<long>(
            "ws.otp.connections.total",
            unit: "{connection}",
            description: "Total WebSocket connections established");

    public static readonly Histogram<double> ConnectionDuration =
        Meter.CreateHistogram<double>(
            "ws.otp.connection.duration",
            unit: "s",
            description: "Duration of WebSocket connections");



    public static readonly Counter<long> MessagesSent =
       Meter.CreateCounter<long>(
           "ws.otp.messages.sent",
           unit: "{message}",
           description: "Total number of WebSocket messages sent");

    public static readonly Counter<long> BytesSent =
        Meter.CreateCounter<long>(
            "ws.otp.bytes.sent",
            unit: "By",
            description: "Total number of bytes sent over WebSocket");

    public static readonly Histogram<double> SendDuration =
        Meter.CreateHistogram<double>(
            "ws.otp.send.duration",
            unit: "ms",
            description: "Duration of outgoing message serialization and send");
}
