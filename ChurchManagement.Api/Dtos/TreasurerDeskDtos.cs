namespace ChurchManagement.Api.Dtos;

// What needs the treasurer's attention right now. Totals only, no individual members.
public class TreasurerDeskDto
{
    public string Currency { get; set; } = "GHS";

    // Mobile money gifts waiting to be confirmed
    public int PendingClaimCount { get; set; }
    public decimal PendingClaimAmount { get; set; }
    public DateOnly? OldestPendingSentOn { get; set; }

    // Counted (closed) but not yet banked
    public int NotBankedCount { get; set; }
    public decimal NotBankedAmount { get; set; }
    public DateOnly? OldestNotBankedDate { get; set; }

    public int OpenBatchCount { get; set; }

    // This calendar month
    public decimal ConfirmedMomoThisMonth { get; set; }
    public decimal BankedThisMonth { get; set; }

    // Open or counted-but-not-banked batches, oldest first
    public IReadOnlyList<DeskBatchDto> Batches { get; set; } = [];
}

public class DeskBatchDto
{
    public Guid Id { get; set; }
    public DateOnly Date { get; set; }
    public string? Description { get; set; }
    public decimal DeclaredTotal { get; set; }
    public decimal RecordsTotal { get; set; }

    // "OutOfBalance" (open, declared total differs), "ReadyToClose" (open and balanced), "NotBanked" (closed)
    public string State { get; set; } = string.Empty;
}
