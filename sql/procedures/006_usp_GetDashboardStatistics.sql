/*
  usp_GetDashboardStatistics
  Why a stored procedure: the dashboard needs about ten counts and sums from seven tables.
  One procedure answers it in ONE database round trip and one execution plan, instead of ten
  separate EF queries. The SQL is the same for every caller and can be tuned without redeploying.
  Tenant-aware: every figure is for ONE church (@TenantId). Safe to run again (CREATE OR ALTER).
  Result: exactly one row.
*/
CREATE OR ALTER PROCEDURE dbo.usp_GetDashboardStatistics
    @TenantId uniqueidentifier,
    @Today    date = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SET @Today = ISNULL(@Today, CAST(SYSUTCDATETIME() AS date));

    DECLARE @MonthStart     date = DATEFROMPARTS(YEAR(@Today), MONTH(@Today), 1);
    DECLARE @PrevMonthStart date = DATEADD(MONTH, -1, @MonthStart);
    DECLARE @Last30Days     date = DATEADD(DAY, -30, @Today);
    DECLARE @Last8Weeks     date = DATEADD(WEEK, -8, @Today);

    SELECT
        (SELECT COUNT(*) FROM dbo.Members
          WHERE TenantId = @TenantId AND IsDeleted = 0 AND MembershipStatus = 'Active')       AS ActiveMembers,

        (SELECT COUNT(*) FROM dbo.Members
          WHERE TenantId = @TenantId AND IsDeleted = 0 AND MembershipStatus = 'Visitor')      AS Visitors,

        (SELECT COUNT(*) FROM dbo.Households
          WHERE TenantId = @TenantId AND IsDeleted = 0)                                       AS Households,

        (SELECT COUNT(*) FROM dbo.Ministries
          WHERE TenantId = @TenantId AND IsDeleted = 0 AND IsActive = 1
            AND Kind = 'Ministry')                                                            AS ActiveMinistries, -- special groups are not ministries

        (SELECT COUNT(DISTINCT mm.MemberId)
           FROM dbo.MinistryMembers mm
           JOIN dbo.Ministries mi ON mi.Id = mm.MinistryId AND mi.IsDeleted = 0 AND mi.TenantId = @TenantId
                              AND mi.Kind = 'Ministry'
          WHERE mm.TenantId = @TenantId AND mm.IsDeleted = 0 AND mm.LeftOn IS NULL)           AS VolunteersServing,

        (SELECT COUNT(*) FROM dbo.Gatherings
          WHERE TenantId = @TenantId AND IsDeleted = 0
            AND [Date] BETWEEN @Last30Days AND @Today)                                        AS GatheringsLast30Days,

        CAST(ISNULL((
            SELECT AVG(CAST(t.Total AS decimal(18, 2)))
              FROM (SELECT (SELECT COUNT(*) FROM dbo.AttendanceRecords a
                             WHERE a.GatheringId = g.Id AND a.IsDeleted = 0) + g.VisitorCount AS Total
                      FROM dbo.Gatherings g
                     WHERE g.TenantId = @TenantId
                       AND g.IsDeleted = 0
                       AND g.[Type] = 'SundayService'
                       AND g.[Date] BETWEEN @Last8Weeks AND @Today) t
        ), 0) AS decimal(18, 1))                                                              AS AverageSundayAttendance,

        ISNULL((SELECT SUM(r.Amount) FROM dbo.GivingRecords r
                 WHERE r.TenantId = @TenantId AND r.IsDeleted = 0
                   AND r.GivenOn >= @MonthStart AND r.GivenOn <= @Today), 0)                  AS GivingThisMonth,

        ISNULL((SELECT SUM(r.Amount) FROM dbo.GivingRecords r
                 WHERE r.TenantId = @TenantId AND r.IsDeleted = 0
                   AND r.GivenOn >= @PrevMonthStart AND r.GivenOn < @MonthStart), 0)          AS GivingLastMonth;
END
