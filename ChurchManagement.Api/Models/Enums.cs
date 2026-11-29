namespace ChurchManagement.Api.Models;

public enum Gender { Male, Female }
public enum MaritalStatus { Single, Married, Divorced, Widowed }
public enum MembershipStatus { Visitor, Active, Inactive, Transferred, Deceased }
public enum HouseholdRole { Head, Spouse, Child, Other }
public enum MinistryRole { Leader, Assistant, Volunteer }
// A ministry is ongoing and open to see; a special group exists for one task and only its members (and Admin, Pastor) see it
public enum MinistryKind { Ministry, SpecialGroup }
public enum GatheringType { SundayService, Midweek, Prayer, Youth, Special }
public enum GivingBatchStatus { Open, Closed }
public enum GiftClaimStatus { Pending, Confirmed, Rejected }
public enum NotificationType { General, GiftConfirmed, GiftRejected, Announcement, Group }
public enum PaymentMethod { Cash, MobileMoney, Cheque, BankTransfer, Card }
public enum SmsBroadcastStatus { Queued, Sending, Completed }
public enum SmsRecipientStatus { Pending, Sent, Failed }
public enum SmsAudienceKind { ActiveMembers, FirstTimeVisitors, Ministry, SelectedMembers }