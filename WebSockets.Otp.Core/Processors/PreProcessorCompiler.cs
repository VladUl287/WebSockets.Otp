using Microsoft.Extensions.DependencyInjection;
using WebSockets.Otp.Abstractions.Middleware;

namespace WebSockets.Otp.Core.Processors;

internal static class PreProcessorCompiler
{
    public static IWsPreProcessor<TRequest>[] CompileTyped<TRequest>(IServiceProvider rootServices, IReadOnlyList<Type> processorTypes)
    {
        var processors = new IWsPreProcessor<TRequest>[processorTypes.Count];

        for (int i = 0; i < processorTypes.Count; i++)
        {
            var instance = ActivatorUtilities.GetServiceOrCreateInstance(rootServices, processorTypes[i]);

            processors[i] = instance switch
            {
                IWsPreProcessor<TRequest> typed => typed,
                IWsPreProcessor untyped => new UntypedPreProcessorAdapter<TRequest>(untyped),
                _ => throw new InvalidOperationException(
                    $"{processorTypes[i].Name} is not a valid preprocessor for {typeof(TRequest).Name}.")
            };
        }

        return processors;
    }

    public static IWsPreProcessor[] CompileUntyped(IServiceProvider rootServices, IReadOnlyList<Type> processorTypes)
    {
        var processors = new IWsPreProcessor[processorTypes.Count];

        for (int i = 0; i < processorTypes.Count; i++)
        {
            var instance = ActivatorUtilities.GetServiceOrCreateInstance(rootServices, processorTypes[i]);

            if (instance is not IWsPreProcessor untyped)
            {
                throw new InvalidOperationException(
                    $"{processorTypes[i].Name} must implement non-generic IWsPreProcessor for requestless endpoints.");
            }

            processors[i] = untyped;
        }

        return processors;
    }
}

