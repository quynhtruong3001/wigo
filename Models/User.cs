namespace Wigo.Models;

using Microsoft.AspNetCore.Identity;
using System.ComponentModel.DataAnnotations;

public class User : IdentityUser
{
    [Required]
    [StringLength(256)]
    public override string? UserName { get; set; } = string.Empty;
    [StringLength(100)]
    public string? FullName { get; set; }
    [Required]
    [EmailAddress]
    public override string? Email { get; set; } = string.Empty;

    [Required]
    [StringLength(256)]
    public override string? NormalizedUserName { get; set; } = string.Empty;

    [Required]
    [StringLength(256)]
    public override string? NormalizedEmail { get; set; } = string.Empty;
}