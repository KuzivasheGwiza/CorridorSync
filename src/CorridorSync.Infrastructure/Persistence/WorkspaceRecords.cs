using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace CorridorSync.Infrastructure.Persistence;

public static class Roles
{
    public const string Agent = "Agent", Compliance = "Compliance", Border = "Border";
    public static bool IsValid(string role) => role is Agent or Compliance or Border;
}

[Index(nameof(Email), IsUnique = true)]
public sealed class WorkspaceUser
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid WorkspaceId { get; init; }
    [MaxLength(100)] public required string Workspace { get; init; }
    [MaxLength(80)] public required string Name { get; init; }
    [MaxLength(254)] public required string Email { get; init; }
    [MaxLength(32)] public required string Role { get; init; }
    public bool IsOwner { get; init; }
    public string PasswordHash { get; set; } = "";
    public Guid SessionStamp { get; set; } = Guid.NewGuid();
    public bool Disabled { get; set; }
}

public sealed class PermitDocument
{
    [Key] public Guid LineId { get; init; }
    public required byte[] Content { get; init; }
}

public sealed class TeamInvite
{
    [Key, MaxLength(64)] public required string CodeHash { get; init; }
    public Guid OwnerId { get; init; }
    [MaxLength(254)] public required string Email { get; init; }
    [MaxLength(32)] public required string Role { get; init; }
    public DateTime ExpiresAt { get; init; }
}

[Index(nameof(ShipmentId))]
public sealed class ShipmentEvent
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid ShipmentId { get; init; }
    public Guid? UserId { get; init; }
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;
    [MaxLength(500)] public required string Message { get; init; }
}
