namespace ChurchManagement.Api.Dtos;

// The back office view of texting: what is left on the provider account, and how much each church has used this month.
public class PlatformSmsDto
{
    public bool ProviderConfigured { get; set; }
    public decimal? ProviderBalance { get; set; }
    public decimal? ProviderBonus { get; set; }
    // Why the balance could not be read (null when it was)
    public string? BalanceError { get; set; }
    public int LowBalanceWarning { get; set; }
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
