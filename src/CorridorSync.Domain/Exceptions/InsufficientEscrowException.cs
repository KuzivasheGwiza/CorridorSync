namespace CorridorSync.Domain.Exceptions;

public sealed class InsufficientEscrowException(decimal available, decimal required)
    : DomainInvariantException($"Insufficient escrow. Available: {available:F4}; required: {required:F4}.");
