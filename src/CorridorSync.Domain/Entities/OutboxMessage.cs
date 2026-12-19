namespace CorridorSync.Domain.Entities;

public sealed class OutboxMessage
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public string Type { get; private set; } = string.Empty;
    public string Payload { get; private set; } = string.Empty;
    public DateTime OccurredAt { get; private set; } = DateTime.UtcNow;
    public DateTime? ProcessedAt { get; private set; }
    public DateTime? NextAttemptAt { get; private set; }
    public int AttemptCount { get; private set; }
    public string? LastError { get; private set; }
    public string? CustomsMrn { get; private set; }

    public OutboxMessage(string type, string payload) { Type = type; Payload = payload; }
    private OutboxMessage() { }
    public void Claim() => NextAttemptAt = DateTime.UtcNow.AddMinutes(1);
    public void MarkProcessed(string mrn) { CustomsMrn = mrn; ProcessedAt = DateTime.UtcNow; LastError = null; }
    public void MarkFailed(string error)
    {
        AttemptCount++;
        LastError = error;
        var seconds = Math.Min(300L, 1L << Math.Min(AttemptCount, 8));
        NextAttemptAt = DateTime.UtcNow.AddTicks(TimeSpan.TicksPerSecond * seconds);
    }
}
