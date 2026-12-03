using System.ComponentModel.DataAnnotations;

namespace ChurchManagement.Api.Dtos;

// What a church sees on Settings, Plans
public class PlanOverviewDto
{
    public string CurrentPlanCode { get; set; } = string.Empty;
    public string CurrentPlanName { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;     // Trial, Active, PastDue, Expired...
    public DateTime? TrialEndsAt { get; set; }
    public DateTime? CurrentPeriodEnd { get; set; }
    public PlanUsageDto Usage { get; set; } = new();
    public IReadOnlyList<PublicPlanDto> Plans { get; set; } = [];
    public PendingPlanRequestDto? Pending { get; set; }
}

// null limit = no limit
public class PlanUsageDto
{
    public int Members { get; set; }
    public int? MaxMembers { get; set; }
    public int Users { get; set; }
    public int? MaxUsers { get; set; }
    public bool AllowMessaging { get; set; }
    public int TextsThisMonth { get; set; }
    public int? MaxTextsPerMonth { get; set; }
    public int TextCredit { get; set; }                    // prepaid texts left
}

public class PendingPlanRequestDto
{
    public string PlanCode { get; set; } = string.Empty;
    public string PlanName { get; set; } = string.Empty;
    public DateTime RequestedAt { get; set; }
}

public class CreatePlanChangeRequest
{
    [Required, StringLength(30)]
    public string PlanCode { get; set; } = string.Empty;
}

public class DeclinePlanRequest
{
    [StringLength(300)]
    public string? Reason { get; set; }
}

// A request as the back office sees it
public class PlanRequestDto
{
    public Guid Id { get; set; }
    public Guid ChurchId { get; set; }
    public string ChurchName { get; set; } = string.Empty;
    public string ChurchCode { get; set; } = string.Empty;
    public string ChurchStatus { get; set; } = string.Empty;
    public string FromPlanName { get; set; } = string.Empty;
    public string PlanName { get; set; } = string.Empty;
    public decimal? MonthlyPrice { get; set; }
    public string Currency { get; set; } = "GHS";
    public string Status { get; set; } = string.Empty;
    public DateTime RequestedAt { get; set; }
    public string? RequestedByName { get; set; }
    public string? RequestedByEmail { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? DecisionNote { get; set; }

    // Things to look at before approving a waiting request (for example more members than the new plan allows)
    public IReadOnlyList<string> Warnings { get; set; } = [];
}
