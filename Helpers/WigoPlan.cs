namespace Wigo.Helpers;

/// <summary>
/// Current subscription plan, read from appsettings "Wigo:Plan" (Free | Pro | Business).
///   Free          → reports always carry the WIGO watermark.
///   Pro/Business  → watermark is optional (toggle on the report page).
/// Access control and "Lịch sử thao tác" are on for every plan.
/// </summary>
public static class WigoPlan
{
    public const string Free = "Free";
    public const string Pro = "Pro";
    public const string Business = "Business";

    public static string Current { get; private set; } = Free;

    public static void Configure(string? plan) =>
        Current = plan?.Trim().ToLowerInvariant() switch { "pro" => Pro, "business" => Business, _ => Free };

    public static bool ForcesWatermark => Current == Free;

    /// <summary>Free: always on. Pro/Business: what the user asked for.</summary>
    public static bool Watermark(bool requested) => ForcesWatermark || requested;

    public static string Label => Current switch { Pro => "Gói Pro", Business => "Gói Business", _ => "Gói Free" };
}
