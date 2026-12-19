namespace CorridorSync.Application.Abstractions;

public interface ICustomsEdiGateway
{
    Task<string> SubmitAsync(string payload, string idempotencyKey, CancellationToken cancellationToken);
}
