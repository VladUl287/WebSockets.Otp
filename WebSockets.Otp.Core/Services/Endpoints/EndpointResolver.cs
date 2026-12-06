using Microsoft.CodeAnalysis;
using System.Diagnostics.CodeAnalysis;
using WebSockets.Otp.Abstractions.Endpoints;
using WebSockets.Otp.Abstractions.Utils;
using WebSockets.Otp.Core.Utils;

namespace WebSockets.Otp.Core.Services.Endpoints;

public unsafe sealed class EndpointResolver : ITrieResolver<WsEndpointInfo>
{
    private readonly WsEndpointInfo[] _types;
    private readonly Func<ReadOnlyMemory<byte>, int, int> _resolve;

    public EndpointResolver(IReadOnlyList<(byte[], WsEndpointInfo)> values)
    {
        _types = [.. values.Select(c => c.Item2)];

        var references = new[]
        {
            MetadataReference.CreateFromFile(typeof(object).Assembly.Location)
        };

        var code = CSharpTrieCodeGenerator.GenerateTrie([.. values.Select(c => c.Item1)]);
        var assembly = CSharpCompiler.Compile(code, references);
        var type = assembly.GetType("GeneratedTrie") ?? throw new NullReferenceException();
        var method = type.GetMethod("Resolve") ?? throw new NullReferenceException();

        _resolve = method.CreateDelegate<Func<ReadOnlyMemory<byte>, int, int>>();
    }

    public bool TryResolve(ReadOnlyMemory<byte> sequence, [NotNullWhen(true)] out WsEndpointInfo? value)
    {
        value = null;

        var index = _resolve(sequence, 0);

        if (index == -1)
            return false;

        value = _types[index];
        return true;
    }
}
