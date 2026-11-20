namespace ChurchManagement.Api.Helpers;

// 402 Payment Required: the request is fine, but the church's plan or subscription does not allow it.
// The web app shows the message as it is, so write it for the person who reads it.
public class PlanLimitException(string message) : AppException(message, StatusCodes.Status402PaymentRequired, "Plan limit");
