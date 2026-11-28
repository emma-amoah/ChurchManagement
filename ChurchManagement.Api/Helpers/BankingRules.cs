using ChurchManagement.Api.Models;

namespace ChurchManagement.Api.Helpers;

// Rules for marking a giving batch as banked, kept apart from the service so they can be tested without a database.
public static class BankingRules
{
    /// <summary>Null when the batch may be marked banked, otherwise the sentence to show the user.</summary>
    public static string? CheckBanking(GivingBatchStatus status, bool alreadyBanked, DateOnly bankedOn, DateOnly batchDate, DateOnly today)
    {
        if (alreadyBanked) return "This batch is already marked as banked.";
        if (status != GivingBatchStatus.Closed) return "Close the batch first. Only a counted, closed batch can be banked.";
        if (bankedOn > today) return "The banking date cannot be in the future.";
        if (bankedOn < batchDate) return "The banking date cannot be before the batch date.";
        return null;
    }
}
