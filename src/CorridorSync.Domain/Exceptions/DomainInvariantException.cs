namespace CorridorSync.Domain.Exceptions;

public class DomainInvariantException(string message) : InvalidOperationException(message);
