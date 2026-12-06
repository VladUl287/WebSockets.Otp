using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.ObjectPool;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using WebSockets.Otp.Abstractions.Attributes;
using WebSockets.Otp.Abstractions.Connection;
using WebSockets.Otp.Abstractions.Contracts;
using WebSockets.Otp.Abstractions.Endpoints;
using WebSockets.Otp.Abstractions.Middleware;
using WebSockets.Otp.Abstractions.Options;
using WebSockets.Otp.Abstractions.Serializers;
using WebSockets.Otp.Abstractions.Transport;
using WebSockets.Otp.Abstractions.Utils;
using WebSockets.Otp.Core.Processors;
using WebSockets.Otp.Core.Services;
using WebSockets.Otp.Core.Services.Endpoints;
using WebSockets.Otp.Core.Services.IdProviders;
using WebSockets.Otp.Core.Services.Serializers;
using WebSockets.Otp.Core.Services.Utils;

namespace WebSockets.Otp.Core.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddWsEndpoints(this IServiceCollection services, Action<WsConfig> configure, Assembly[] assemblies)
    {
        var options = new WsConfig();
        configure(options);
        return services.AddWsEndpointsCore(options, assemblies);
    }

    public static IServiceCollection AddWsEndpoints(this IServiceCollection services, WsConfig options, Assembly[] assemblies) =>
        services.AddWsEndpointsCore(options, assemblies);

    public static IServiceCollection AddWsEndpoints(this IServiceCollection services, Assembly[] assemblies) =>
        services.AddWsEndpointsCore(new(), assemblies);

    public static IServiceCollection AddWsEndpoints(this IServiceCollection services, Action<WsConfig> configure) =>
        services.AddWsEndpoints(configure, [Assembly.GetCallingAssembly()]);

    public static IServiceCollection AddWsEndpoints(this IServiceCollection services, WsConfig options) =>
        services.AddWsEndpoints(options, [Assembly.GetCallingAssembly()]);

    public static IServiceCollection AddWsEndpoints(this IServiceCollection services) =>
        services.AddWsEndpoints([Assembly.GetCallingAssembly()]);

    public static IServiceCollection AddJsonSerializer(this IServiceCollection services, Action<JsonSerializerOptions> configure)
    {
        var jsonOptions = new JsonSerializerOptions();
        configure(jsonOptions);
        return services.AddSingleton<IMessageSerializer>(new JsonMessageSerializer(jsonOptions));
    }

    private static IServiceCollection AddWsEndpointsCore(this IServiceCollection services, WsConfig options, Assembly[] assemblies)
    {
        services.AddSingleton(options);
        services.AddTransport(options);
        services.AddDefaultSerializers();
        services.AddCoreServices();
        services.AddConnectionServices();
        services.AddUtility();
        services.AddEndpoints(assemblies);

        return services;
    }

    private static IServiceCollection AddTransport(this IServiceCollection services, WsConfig options)
    {
        services.AddSingleton<ObjectPoolProvider, DefaultObjectPoolProvider>();
        services.AddSingleton(serviceProvider =>
        {
            var provider = serviceProvider.GetRequiredService<ObjectPoolProvider>();
            var policy = new NativeChunkedBufferPolicy(options);
            return provider.Create(policy);
        });
        services.AddSingleton(serviceProvider =>
        {
            var provider = serviceProvider.GetRequiredService<ObjectPoolProvider>();
            var policy = new BufferWriterPolicy(options);
            return provider.Create(policy);
        });
        services.AddSingleton<IMessageEnumerator, MessageEnumerator>();
        services.AddSingleton<IMessageProcessor, ParallelMessageProcessor>();
        return services;
    }

    private static IServiceCollection AddDefaultSerializers(this IServiceCollection services)
    {
        services.AddSingleton<ISerializerStore, DefaultSerializerStore>();

        services.AddJsonSerializer(options =>
        {
            options.PropertyNameCaseInsensitive = true;
            options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
            options.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
            options.IgnoreReadOnlyProperties = false;
            options.IgnoreReadOnlyFields = true;
            options.ReferenceHandler = ReferenceHandler.IgnoreCycles;
            options.WriteIndented = false;
            options.AllowTrailingCommas = false;
            options.ReadCommentHandling = JsonCommentHandling.Skip;
            options.UnknownTypeHandling = JsonUnknownTypeHandling.JsonElement;
        });

        return services;
    }

    private static IServiceCollection AddCoreServices(this IServiceCollection services)
    {
        services.AddSingleton<IConnectionHandler, DefaultConnectionHandler>();
        services.AddSingleton<IMessageDispatcher, DefaultMessageDispatcher>();
        services.AddSingleton<IHandshakeHandler, DefaultHandshakeHandler>();
        return services;
    }

    private static IServiceCollection AddConnectionServices(this IServiceCollection services)
    {
        services.AddSingleton<IWsConnectionManager, InMemoryConnectionManager>();
        services.AddSingleton<IWsConnectionFactory, DefaultConnectionFactory>();
        return services;
    }

    private static IServiceCollection AddUtility(this IServiceCollection services)
    {
        services.AddSingleton<IIdProvider, GuidIdProvider>();
        return services;
    }

    private static IServiceCollection AddEndpoints(this IServiceCollection services, params Assembly[] assemblies)
    {
        services.AddSingleton<IContextFactory, DefaultContextFactory>();
        services.AddSingleton<IEndpointAuthorizer, EndpointAuthorizer>();

        var endpointsTypes = assemblies
            .SelectMany(assembly => assembly
                .GetTypes()
                .Where(type => type.IsWsEndpoint())
            );

        var endpointsKeysBytes = new List<byte[]>();
        var endpointsKeys = new HashSet<string>();
        foreach (var endpointType in endpointsTypes)
        {
            var attribute = endpointType.GetCustomAttribute<WsEndpointAttribute>() ??
                throw new InvalidOperationException($"Type {endpointType.Name} is missing WsEndpointAttribute");

            var endpointKey = attribute.Key;

            if (!endpointsKeys.Add(endpointKey))
                throw new InvalidOperationException($"Duplicate WsEndpoint key detected: {endpointKey} in type {endpointType.Name}");

            var serviceType = typeof(IWsEndpoint);
            _ = attribute.Scope switch
            {
                ServiceLifetime.Singleton => services.AddSingleton(endpointType),
                ServiceLifetime.Scoped => services.AddScoped(endpointType),
                _ => services.AddTransient(endpointType),
            };

            endpointsKeysBytes.Add(Encoding.UTF8.GetBytes(endpointKey));
        }

        var endpoints = endpointsTypes
            .Select((endpointType) =>
            {
                var processorsAttrs = endpointType
                    .GetCustomAttributes(inherit: true)
                    .Where(c => c.GetType().IsGenericType &&
                                c.GetType().GetGenericTypeDefinition() == typeof(WsProcessorAttribute<>));

                var preProcessorsTypes = processorsAttrs
                    .Where(c =>
                    {
                        var arg = c.GetType().GetGenericArguments()[0];

                        return typeof(IWsPreProcessor).IsAssignableFrom(arg) ||
                            arg.GetInterfaces().Any(c =>
                                c.IsGenericType && c.GetGenericTypeDefinition() == typeof(IWsPreProcessor<>));
                    })
                    .Select(c => c.GetType().GetGenericArguments()[0])
                    .ToArray();

                var postProcessorsTypes = processorsAttrs
                    .Where(c =>
                    {
                        var arg = c.GetType().GetGenericArguments()[0];

                        return typeof(IWsPostProcessor).IsAssignableFrom(arg) ||
                            arg.GetInterfaces().Any(c =>
                                c.IsGenericType && (c.GetGenericTypeDefinition() == typeof(IWsPostProcessor<>) || c.GetGenericTypeDefinition() == typeof(IWsPostProcessor<,>)));
                    })
                    .Select(c => c.GetType().GetGenericArguments()[0])
                    .ToArray();

                foreach (var item in preProcessorsTypes)
                    services.TryAddSingleton(item);

                foreach (var item in postProcessorsTypes)
                    services.TryAddSingleton(item);

                Func<IServiceProvider, IEndpointInvoker>? invokerFactory = null;

                var endpointBaseType = endpointType.GetBaseEndpointType();
                if (endpointBaseType.IsGenericType)
                {
                    var genericArgs = endpointBaseType.GetGenericArguments();

                    if (genericArgs.Length == 2)
                    {
                        if (genericArgs[1].IsGenericType && genericArgs[1].GetGenericTypeDefinition() == typeof(WsResult<>))
                        {
                            var resultArgs = genericArgs[1].GetGenericArguments();

                            var invokerType = typeof(RequestTypedResponseEndpointInvoker<,,>)
                                .MakeGenericType(genericArgs[0], resultArgs[0], resultArgs[1]);

                            invokerFactory = (services) =>
                            {
                                var compileTypedPreProcessor = typeof(PreProcessorCompiler)
                                    .GetMethod(nameof(PreProcessorCompiler.CompileTyped))!
                                    .MakeGenericMethod(genericArgs[0]);
                                var preProcessors = compileTypedPreProcessor.Invoke(null, [services, preProcessorsTypes]);

                                var compileTypedPostProcessor = typeof(PostProcessoCompiler)
                                    .GetMethod(nameof(PostProcessoCompiler.CompileTyped), 2, [typeof(IServiceProvider), typeof(IReadOnlyList<Type>)])!
                                    .MakeGenericMethod(genericArgs[0], genericArgs[1]);
                                var postProcessors = compileTypedPostProcessor.Invoke(null, [services, postProcessorsTypes]);

                                return (IEndpointInvoker)Activator.CreateInstance(invokerType, preProcessors, postProcessors)!;
                            };
                        }
                        else
                        {
                            var invokerType = typeof(RequestResponseEndpointInvoker<,,>).MakeGenericType(endpointType, genericArgs[0], genericArgs[1]);

                            invokerFactory = (services) =>
                            {
                                var compileTypedPreProcessor = typeof(PreProcessorCompiler)
                                    .GetMethod(nameof(PreProcessorCompiler.CompileTyped))!
                                    .MakeGenericMethod(genericArgs[0]);
                                var preProcessors = compileTypedPreProcessor.Invoke(null, [services, preProcessorsTypes]);

                                var compileTypedPostProcessor = typeof(PostProcessoCompiler)
                                    .GetMethod(nameof(PostProcessoCompiler.CompileTyped), 2, [typeof(IServiceProvider), typeof(IReadOnlyList<Type>)])!
                                    .MakeGenericMethod(genericArgs[0], genericArgs[1]);
                                var postProcessors = compileTypedPostProcessor.Invoke(null, [services, postProcessorsTypes]);

                                return (IEndpointInvoker)Activator.CreateInstance(invokerType, preProcessors, postProcessors)!;
                            };
                        }
                    }
                    else if (genericArgs.Length == 1)
                    {
                        var invokerType = typeof(RequestEndpointInvoker<,>).MakeGenericType(endpointType, genericArgs[0]);

                        invokerFactory = (services) =>
                        {
                            var compileTypedPreProcessor = typeof(PreProcessorCompiler)
                                .GetMethod(nameof(PreProcessorCompiler.CompileTyped))!
                                .MakeGenericMethod(genericArgs[0]);
                            var preProcessors = compileTypedPreProcessor.Invoke(null, [services, preProcessorsTypes]);

                            var compileTypedPostProcessor = typeof(PostProcessoCompiler)
                               .GetMethod(nameof(PostProcessoCompiler.CompileTyped), 1, [typeof(IServiceProvider), typeof(IReadOnlyList<Type>)])!
                               .MakeGenericMethod(genericArgs[0], genericArgs[1]);
                            var postProcessors = compileTypedPostProcessor.Invoke(null, [services, postProcessorsTypes]);

                            return (IEndpointInvoker)Activator.CreateInstance(invokerType, preProcessors, postProcessors)!;
                        };
                    }
                }
                else
                {
                    var invokerType = typeof(EmptyEndpointInvoker<>).MakeGenericType(endpointType);

                    invokerFactory = (services) =>
                    {
                        var preProcessors = PreProcessorCompiler.CompileUntyped(services, preProcessorsTypes);
                        var postProcessors = PostProcessoCompiler.CompileUntyped(services, preProcessorsTypes);
                        return (IEndpointInvoker)Activator.CreateInstance(invokerType, preProcessors, postProcessors)!;
                    };
                }

                if (invokerFactory is null)
                    throw new NullReferenceException($"Could not resolve Endpoint invoker based on type ${endpointType.Name}");

                var endpointAttr = endpointType.GetCustomAttribute<WsEndpointAttribute>()!;
                var authAttrs = endpointType.GetCustomAttributes<AuthorizeAttribute>();
                return new WsEndpointInfo
                {
                    Key = endpointAttr.Key,
                    Scope = endpointAttr.Scope,
                    Type = endpointType,
                    Metadata = authAttrs?.Count() is > 0 ? new EndpointMetadataCollection(authAttrs) : [],
                    InvokerFactory = invokerFactory
                };
            })
            .ToArray();

        foreach (var item in endpoints)
            services.AddSingleton(item);

        services.AddSingleton<ITrieResolver<WsEndpointInfo>>(new EndpointResolver([.. endpointsKeysBytes], [.. endpoints]));
        return services;
    }
}
