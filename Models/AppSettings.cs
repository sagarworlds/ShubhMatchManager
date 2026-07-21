using System.ComponentModel.DataAnnotations;

namespace ShubhMatchManager.Models;

public class AppSettings
{
    [Key]
    public int Id { get; set; } = 1; // always row 1

    [MaxLength(100)]
    public string BrokerName { get; set; } = string.Empty;

    [MaxLength(200)]
    public string BusinessName { get; set; } = "Shubh Match Manager";

    [MaxLength(20)]
    public string MobileNumber { get; set; } = string.Empty;

    /// <summary>"mr" = Marathi (default), "hi" = Hindi, "en" = English</summary>
    [MaxLength(5)]
    public string PreferredLanguage { get; set; } = "mr";

    public ThemePreference ThemePreference { get; set; } = ThemePreference.System;

    // Security
    public bool IsPinEnabled { get; set; } = false;

    [MaxLength(200)]
    public string? PinHash { get; set; }

    [MaxLength(100)]
    public string? PinSalt { get; set; }

    public bool IsBiometricEnabled { get; set; } = false;

    public DateTime? LastBackupDate { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
