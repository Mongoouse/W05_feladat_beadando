using System.ComponentModel.DataAnnotations;
namespace MeetingNotesAPI.Identity;
public sealed class MeetingJob
{
    [Key] [MaxLength(32)] public string Id { get; set; } = "";
    [Required] [MaxLength(450)] public string OwnerId { get; set; } = "";
    [MaxLength(150)] public string Title { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    /// <summary>
    /// W05: az OmegaAI-ból utoljára lekért feldolgozási státusz (gyorsítótár a statisztikához).
    /// null = még nem ismert. A lezárt státuszt (completed/failed/canceled) nem kérdezzük újra.
    /// </summary>
    [MaxLength(20)] public string? LastStatus { get; set; }
}
