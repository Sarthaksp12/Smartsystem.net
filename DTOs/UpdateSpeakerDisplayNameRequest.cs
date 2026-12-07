using System.ComponentModel.DataAnnotations;

namespace Smartsystem.DTOs;

/// <summary>Assigns or clears the user-provided display name for a transcript speaker.</summary>
public sealed record UpdateSpeakerDisplayNameRequest
{
    /// <summary>The real-world name to display, or null/empty to clear the assignment.</summary>
    [MaxLength(200)]
    public string? DisplayName { get; init; }
}
