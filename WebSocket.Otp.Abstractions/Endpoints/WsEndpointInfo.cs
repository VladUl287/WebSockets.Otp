using Microsoft.AspNetCore.Http;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace WebSockets.Otp.Abstractions.Endpoints;

public sealed class WsEndpointInfo
{
    public required string Key { get; init; }
    public required ServiceLifetime Scope { get; init; }
    public required Type Type { get; init; }
    public required EndpointMetadataCollection Metadata { get; init; }

    private Func<IServiceProvider, IEndpointInvoker>? _invokerFactory;
    public required Func<IServiceProvider, IEndpointInvoker> InvokerFactory
    {
        init => _invokerFactory = value;
    }

    private IEndpointInvoker? _invoker;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IEndpointInvoker GetOrCreateInvoker(IServiceProvider rootServices)
       => _invoker ?? CreateInvokerSlow(rootServices);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private IEndpointInvoker CreateInvokerSlow(IServiceProvider rootServices)
    {
        lock (_gate)
        {
            if (_invoker is not null)
                return _invoker;

            var factory = _invokerFactory
                ?? throw new InvalidOperationException("InvokerFactory must be provided.");

            _invoker = factory(rootServices);
            _invokerFactory = null;
            return _invoker;
        }
    }

#if NET9_0_OR_GREATER
    private readonly Lock _gate = new();
#else
    private readonly object _gate = new();
#endif

    private Task<AuthorizationPolicy?>? _policyTask;
    private AuthorizationPolicy? _policy;
    private volatile bool _policySet;

    public ValueTask<AuthorizationPolicy?> GetOrComputePolicy(
        Func<WsEndpointInfo, IServiceProvider, Task<AuthorizationPolicy?>> factory, IServiceProvider provider)
    {
        if (_policySet) return ValueTask.FromResult(_policy);

        lock (_gate)
        {
            _policyTask ??= RunAsync(factory, provider);

            return new ValueTask<AuthorizationPolicy?>(_policyTask);
        }
    }

    private async Task<AuthorizationPolicy?> RunAsync(
        Func<WsEndpointInfo, IServiceProvider, Task<AuthorizationPolicy?>> factory, IServiceProvider provider)
    {
        var policy = await factory(this, provider);
        _policy = policy;
        _policySet = true;
        return policy;
    }
}
