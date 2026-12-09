using BenchmarkDotNet.Running;
using WebSockets.Otp.Benchmark;

//var bench = new WebSocketComparisonBenchmarks();
//await bench.Setup();
//await bench.MyLib_RequestResponse();

BenchmarkRunner.Run<WebSocketComparisonBenchmarks>();