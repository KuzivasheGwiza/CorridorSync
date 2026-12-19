using CorridorSync.Application.Abstractions;
using CorridorSync.Infrastructure.BackgroundJobs;
using CorridorSync.Infrastructure.ExternalGateways;
using CorridorSync.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Polly;

namespace CorridorSync.Infrastructure;

public static class DependencyInjection
{
    // Only the embedded outbox client may call this process's local simulator.
    public static readonly string SimulatorKey = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString,
        Func<IServiceProvider, Uri> simulatorAddress)
    {
        services.AddDbContext<CorridorSyncDbContext>(options => options.UseSqlServer(connectionString));
        services.AddHttpClient<ICustomsEdiGateway, SimulatedCustomsEdiClient>((provider, client) =>
        {
            client.BaseAddress = simulatorAddress(provider);
            client.DefaultRequestHeaders.Add("X-Simulator-Key", SimulatorKey);
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
            .AddStandardResilienceHandler(options =>
            {
                options.Retry.MaxRetryAttempts = 3;
                options.Retry.BackoffType = DelayBackoffType.Exponential;
                options.Retry.UseJitter = true;
                options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(30);
                options.CircuitBreaker.MinimumThroughput = 5;
                options.CircuitBreaker.FailureRatio = 0.5;
                options.CircuitBreaker.BreakDuration = TimeSpan.FromSeconds(30);
            });
        services.AddHostedService<OutboxBackgroundWorker>();
        return services;
    }
}
