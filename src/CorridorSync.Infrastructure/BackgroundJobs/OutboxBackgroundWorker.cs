using CorridorSync.Application.Abstractions;
using CorridorSync.Domain.Entities;
using System.Text.Json;
using CorridorSync.Domain.Enums;
using CorridorSync.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CorridorSync.Infrastructure.BackgroundJobs;

public sealed class OutboxBackgroundWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<OutboxBackgroundWorker> logger) : BackgroundService
{
    internal const string ClaimSql = """
        SELECT TOP (20) * FROM [OutboxMessages] WITH (UPDLOCK, READPAST)
        WHERE [ProcessedAt] IS NULL
          AND ([NextAttemptAt] IS NULL OR [NextAttemptAt] <= SYSUTCDATETIME())
        ORDER BY [OccurredAt]
        """;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try { await ProcessBatchAsync(stoppingToken); }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            { logger.LogError(ex, "Outbox batch failed; retrying after lease expiry"); }
        }
    }

    private async Task ProcessBatchAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CorridorSyncDbContext>();
        var gateway = scope.ServiceProvider.GetRequiredService<ICustomsEdiGateway>();
        List<OutboxMessage> messages;

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            messages = await db.OutboxMessages.FromSqlRaw(ClaimSql).ToListAsync(cancellationToken);
            foreach (var message in messages) message.Claim();
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        foreach (var message in messages)
        {
            try
            {
                var mrn = await gateway.SubmitAsync(message.Payload, message.Id.ToString("N"), cancellationToken);
                if (message.Type == "SubmitCustomsDeclarationEvent")
                {
                    using var payload = JsonDocument.Parse(message.Payload);
                    var shipmentId = payload.RootElement.GetProperty("ShipmentId").GetGuid();
                    var shipment = await db.Shipments.SingleAsync(s => s.Id == shipmentId, cancellationToken);
                    if (shipment.Status == ShipmentStatus.ReadyForPreLodgement)
                    {
                        shipment.MarkPreLodged();
                        db.ShipmentEvents.Add(new ShipmentEvent { ShipmentId = shipmentId, Message = "Simulator accepted · MRN " + mrn });
                    }
                }
                message.MarkProcessed(mrn);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "EDI dispatch failed for outbox message {MessageId}", message.Id);
                message.MarkFailed(ex.Message);
            }
        }
        await db.SaveChangesAsync(cancellationToken);
    }
}
