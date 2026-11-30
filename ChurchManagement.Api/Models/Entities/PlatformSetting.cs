namespace ChurchManagement.Api.Models.Entities;

// Settings that belong to the whole platform, not to one church. There is only ever one row.
public class PlatformSetting : BaseEntity
{
    // The platform owner's own "text credit is low" level. null = use the default from configuration.
    public int? SmsLowBalanceWarning { get; set; }
}
