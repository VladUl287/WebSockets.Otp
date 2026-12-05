using Microsoft.Extensions.DependencyInjection;
using WebSockets.Otp.Abstractions.Middleware;

namespace WebSockets.Otp.Core.Processors;

internal static class PostProcessoCompiler
{
    public static IWsPostProcessor<TRequest, TResponse>[] CompileTyped<TRequest, TResponse>(IServiceProvider rootServices, IReadOnlyList<Type> processorTypes)
    {
        var processors = new IWsPostProcessor<TRequest, TResponse>[processorTypes.Count];

        for (int i = 0; i < processorTypes.Count; i++)
        {
            var instance = ActivatorUtilities.GetServiceOrCreateInstance(rootServices, processorTypes[i]);

            processors[i] = instance switch
            {
                IWsPostProcessor<TRequest, TResponse> typed => typed,
                IWsPostProcessor<TRequest> typed => new RequestOnlyPostProcessorAdapter<TRequest, TResponse>(typed),
                IWsPostProcessor typed => new UntypedPostProcessorAdapter<TRequest, TResponse>(typed),
                _ => throw new InvalidOperationException(
                    $"{processorTypes[i].Name} is not a valid preprocessor for {typeof(TRequest).Name}.")
            };
        }

        return processors;
    }

    public static IWsPostProcessor<TRequest>[] CompileTyped<TRequest>(IServiceProvider rootServices, IReadOnlyList<Type> processorTypes)
    {
        var processors = new IWsPostProcessor<TRequest>[processorTypes.Count];

        for (int i = 0; i < processorTypes.Count; i++)
        {
            var instance = ActivatorUtilities.GetServiceOrCreateInstance(rootServices, processorTypes[i]);

            processors[i] = instance switch
            {
                IWsPostProcessor<TRequest> typed => typed,
                IWsPostProcessor typed => new UntypedPostProcessorAdapter<TRequest>(typed),
                _ => throw new InvalidOperationException(
                    $"{processorTypes[i].Name} is not a valid preprocessor for {typeof(TRequest).Name}.")
            };
        }

        return processors;
    }

    public static IWsPostProcessor[] CompileUntyped(IServiceProvider rootServices, IReadOnlyList<Type> processorTypes)
    {
        var processors = new IWsPostProcessor[processorTypes.Count];

        for (int i = 0; i < processorTypes.Count; i++)
        {
            var instance = ActivatorUtilities.GetServiceOrCreateInstance(rootServices, processorTypes[i]);

            if (instance is not IWsPostProcessor untyped)
            {
                throw new InvalidOperationException(
                    $"{processorTypes[i].Name} must implement non-generic IWsPreProcessor for requestless endpoints.");
            }

            processors[i] = untyped;
        }

        return processors;
    }
}