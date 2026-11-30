using System.ComponentModel.DataAnnotations;

namespace ChurchManagement.Api.Dtos;

// The back office view of texting: what is left on the provider account, and how much each church has used this month.
public class PlatformSmsDto
{
    public bool ProviderConfigured { get; set; }
    public decimal? ProviderBalance { get; set; }
    public decimal? ProviderBonus { get; set; }
    // Why the balance could not be read (null when it was)
    public string? BalanceError { get; set; }
    // The level the platform owner chose, or the default when none was chosen
    public int LowBalanceWarning { get; set; }
    // What the warning falls back to when no level is chosen (from configuration)
    public int DefaultLowBalanceWarning { get; set; }
    // True when the owner has chosen their own level
    public bool WarningIsCustom { get; set; }
    public bool IsLow { get; set; }

    // Message parts sent by all churches this month (failed ones left out)
    public int TotalUsedThisMonth { get; set; }
    public IReadOnlyList<ChurchSmsUsageDto> Churches { get; set; } = [];
}

public class ChurchSmsUsageDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string PlanName { get; set; } = string.Empty;
    public int Used { get; set; }
    // Null = no limit
    public int? Limit { get; set; }
    // The church's own sender ID when it is approved and the plan allows it, otherwise null (the shared default is used)
    public string? SenderId { get; set; }
}

public class SetSmsWarningRequest
{
    // null = go back to the default
    [Range(0, 1_000_000)]
    public int? LowBalanceWarning { get; set; }
}
