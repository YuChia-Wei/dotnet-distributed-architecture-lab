using Lab.BuildingBlocks.Integrations.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SaleOrders.Applications.Diagnostics;
using SaleOrders.Consumer.Diagnostics;
using SaleOrders.Consumer.Messaging;
using Wolverine;

namespace SaleProducts.Tests;

public sealed class LocalParallelFixture : IAsyncLifetime, IParallelWorkFixture
{
    private IHost consumer = null!;
    public ParallelWorkProbeState State { get; } = new();

    public async ValueTask InitializeAsync()
    {
        consumer = BuildConsumer(State, Guid.NewGuid().ToString("N"), _ => { });
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        await consumer.StartAsync(timeout.Token);
    }

    public async Task PublishAsync<T>(T message) where T : class
    {
        await using var scope = consumer.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IMessageBus>().PublishAsync(message);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var probe in State.Probes.Values) probe.ReleaseBoth();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        try { await consumer.StopAsync(timeout.Token); }
        finally { consumer.Dispose(); }
    }

    internal static IHost BuildConsumer(ParallelWorkProbeState state, string name, Action<WolverineOptions> configure) =>
        Host.CreateDefaultBuilder()
            .ConfigureLogging(logging => logging.SetMinimumLevel(LogLevel.Warning))
            .ConfigureServices(services =>
            {
                services.AddParallelWorkExamples();
                services.AddSingleton(state);
                services.RemoveAll<IParallelAuditWriter>();
                services.RemoveAll<IParallelStatisticsWriter>();
                services.AddScoped<IParallelAuditWriter, GatedAuditWriter>();
                services.AddScoped<IParallelStatisticsWriter, GatedStatisticsWriter>();
            })
            .UseWolverine(options =>
            {
                options.ServiceName = "parallel-consumer-" + name;
                options.Discovery.DisableConventionalDiscovery()
                    .IncludeType(typeof(WhenAllWorkHandler))
                    .IncludeType(typeof(IndependentAuditHandler))
                    .IncludeType(typeof(IndependentStatisticsHandler));
                options.ConfigureParallelWorkExamples();
                ConsumerFailurePolicy.Configure(options);
                configure(options);
            }).Build();
}
