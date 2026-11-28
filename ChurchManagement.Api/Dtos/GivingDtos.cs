using System.ComponentModel.DataAnnotations;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;

namespace ChurchManagement.Api.Dtos;

public class GivingTypeDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsActive { get; set; }
    public string RowVersion { get; set; } = string.Empty;
}

public abstract class GivingTypeWriteModel
{
    [Required, StringLength(80, MinimumLength = 2)]
    public string Name { get; set; } = string.Empty;

    [StringLength(300)]
    public string? Description { get; set; }

    public bool IsActive { get; set; } = true;
}

public class CreateGivingTypeRequest : GivingTypeWriteModel;

public class UpdateGivingTypeRequest : GivingTypeWriteModel
{
    [Required]
    public string RowVersion { get; set; } = string.Empty;
}

public class GivingTypeListQuery : PagedQuery
{
    public bool? IsActive { get; set; }
}

public class GivingBatchDto
{
    public Guid Id { get; set; }
    public DateOnly Date { get; set; }
    public string? Description { get; set; }
    public Guid? GatheringId { get; set; }
    public decimal DeclaredTotal { get; set; }
    public decimal RecordsTotal { get; set; }
    public int RecordCount { get; set; }

    // Declared total minus the records total. Must be 0 before the batch can be closed.
    public decimal Difference => DeclaredTotal - RecordsTotal;

    public GivingBatchStatus Status { get; set; }
    public DateTime? ClosedAt { get; set; }
    public string? ClosedByName { get; set; }
    public DateOnly? BankedOn { get; set; }
    public string? BankedReference { get; set; }
    public string? BankedByName { get; set; }
    public bool IsBanked => BankedOn is not null;
    public string RowVersion { get; set; } = string.Empty;
    public AuditDto Audit { get; set; } = new();
}

public abstract class GivingBatchWriteModel
{
    [Required]
    public DateOnly? Date { get; set; }

    [StringLength(200)]
    public string? Description { get; set; }

    public Guid? GatheringId { get; set; }

    [Range(0, 10000000)]
    public decimal DeclaredTotal { get; set; }
}

public class CreateGivingBatchRequest : GivingBatchWriteModel;

public class UpdateGivingBatchRequest : GivingBatchWriteModel
{
    [Required]
    public string RowVersion { get; set; } = string.Empty;
}

public class CloseGivingBatchRequest
{
    [Required]
    public string RowVersion { get; set; } = string.Empty;
}

public class BankGivingBatchRequest
{
    [Required]
    public string RowVersion { get; set; } = string.Empty;

    [Required]
    public DateOnly? BankedOn { get; set; }

    // Deposit slip number, MoMo-to-bank transfer reference...
    [StringLength(60)]
    public string? Reference { get; set; }
}

public class UnbankGivingBatchRequest
{
    [Required]
    public string RowVersion { get; set; } = string.Empty;

    [Required, StringLength(300, MinimumLength = 3)]
    public string Reason { get; set; } = string.Empty;
}

public class ReopenGivingBatchRequest
{
    // Reopening a closed batch is an exceptional step, so the reason is mandatory and logged
    [Required, StringLength(300, MinimumLength = 5)]
    public string Reason { get; set; } = string.Empty;
}

public class GivingBatchListQuery : PagedQuery
{
    public GivingBatchStatus? Status { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }

    // true = banked only, false = not banked yet
    public bool? Banked { get; set; }
}

public class GivingRecordDto
{
    public Guid Id { get; set; }
    public Guid BatchId { get; set; }
    public Guid? MemberId { get; set; }
    public string? MemberName { get; set; }
    public Guid GivingTypeId { get; set; }
    public string GivingTypeName { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "GHS";
    public PaymentMethod Method { get; set; }
    public string? Reference { get; set; }
    public DateOnly GivenOn { get; set; }
    public string? Notes { get; set; }
    public string RowVersion { get; set; } = string.Empty;
    public AuditDto Audit { get; set; } = new();
}

public abstract class GivingRecordWriteModel
{
    // Leave empty for an anonymous gift
    public Guid? MemberId { get; set; }

    [Required]
    public Guid? GivingTypeId { get; set; }

    [Range(0.01, 10000000)]
    public decimal Amount { get; set; }

    [Required, EnumDataType(typeof(PaymentMethod))]
    public PaymentMethod? Method { get; set; }

    [StringLength(60)]
    public string? Reference { get; set; }

    [Required]
    public DateOnly? GivenOn { get; set; }

    [StringLength(300)]
    public string? Notes { get; set; }
}

public class CreateGivingRecordRequest : GivingRecordWriteModel;

public class UpdateGivingRecordRequest : GivingRecordWriteModel
{
    [Required]
    public string RowVersion { get; set; } = string.Empty;
}

public class VoidGivingRecordRequest
{
    [Required, StringLength(300, MinimumLength = 5)]
    public string Reason { get; set; } = string.Empty;

    [Required]
    public string RowVersion { get; set; } = string.Empty;
}

public class MyGivingQuery : PagedQuery
{
    [Range(2000, 2100)]
    public int? Year { get; set; }
}

public class MyGivingDto
{
    public Guid Id { get; set; }
    public DateOnly GivenOn { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "GHS";
    public string GivingTypeName { get; set; } = string.Empty;
    public PaymentMethod Method { get; set; }
}

public class MyGivingPage : PagedResult<MyGivingDto>
{
    // Total of all matching records (not only just this page).
    public decimal TotalAmount { get; init; }
}
