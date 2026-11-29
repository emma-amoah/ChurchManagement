namespace ChurchManagement.Api.Models;

public enum Gender { Male, Female }
public enum MaritalStatus { Single, Married, Divorced, Widowed }
public enum MembershipStatus { Visitor, Active, Inactive, Transferred, Deceased }
public enum HouseholdRole { Head, Spouse, Child, Other }
public enum MinistryRole { Leader, Assistant, Volunteer }
public enum GatheringType { SundayService, Midweek, Prayer, Youth, Special }
public enum GivingBatchStatus { Open, Closed }
public enum GiftClaimStatus { Pending, Confirmed, Rejected }
public enum NotificationType { General, GiftConfirmed, GiftRejected, Announcement }
public enum PaymentMethod { Cash, MobileMoney, Cheque, BankTransfer, Card }
public enum SmsBroadcastStatus { Queued, Sending, Completed }
public enum SmsRecipientStatus { Pending, Sent, Failed }
public enum SmsAudienceKind { ActiveMembers, FirstTimeVisitors, Ministry, SelectedMembers }