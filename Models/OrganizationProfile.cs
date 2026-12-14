namespace Wigo.Models;

using System.ComponentModel.DataAnnotations;

/// <summary>Branding used on the sponsor report page (logo, stamp, signer). Single row.</summary>
public class OrganizationProfile
{
    [Key]
    public int Id { get; set; }

    [StringLength(200)]
    public string Name { get; set; } = "Nhóm Nắng Ấm";

    [StringLength(300)]
    public string? LogoUrl { get; set; }

    [StringLength(300)]
    public string? StampUrl { get; set; }

    [StringLength(150)]
    public string? SignerName { get; set; }

    [StringLength(150)]
    public string? SignerTitle { get; set; }

    /// <summary>Pro/Business may turn the watermark on or off. Free always has it.</summary>
    public bool ReportWatermark { get; set; }

    public DateTime UpdatedAt { get; set; }
}
