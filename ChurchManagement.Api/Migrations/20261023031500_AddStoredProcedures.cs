using ChurchManagement.Api.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChurchManagement.Api.Migrations;

// Creates the stored procedures used by the reports.
// To change one later: add an empty migration and put the new CREATE OR ALTER PROCEDURE in Up
// (and the previous version in Down), so every environment gets the change through migrations.
[DbContext(typeof(AppDbContext))]
[Migration("20261023031500_AddStoredProcedures")]
public partial class AddStoredProcedures : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // usp_GetDashboardStatistics
        migrationBuilder.Sql("""
            /*
              usp_GetDashboardStatistics
              Why a stored procedure: the dashboard needs about ten counts and sums from seven tables.
              One procedure answers it in ONE database round trip and one execution plan, instead of ten
              separate EF queries. The SQL is the same for every caller and can be tuned without redeploying.
              Result: exactly one row.
            */
            CREATE OR ALTER PROCEDURE dbo.usp_GetDashboardStatistics
                @Today date = NULL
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
                      WHERE IsDeleted = 0 AND MembershipStatus = 'Active')                         AS ActiveMembers,

                    (SELECT COUNT(*) FROM dbo.Members
                      WHERE IsDeleted = 0 AND MembershipStatus = 'Visitor')                        AS Visitors,

                    (SELECT COUNT(*) FROM dbo.Households
                      WHERE IsDeleted = 0)                                                         AS Households,

                    (SELECT COUNT(*) FROM dbo.Ministries
                      WHERE IsDeleted = 0 AND IsActive = 1)                                        AS ActiveMinistries,

                    (SELECT COUNT(DISTINCT mm.MemberId)
                       FROM dbo.MinistryMembers mm
                       JOIN dbo.Ministries mi ON mi.Id = mm.MinistryId AND mi.IsDeleted = 0
                      WHERE mm.IsDeleted = 0 AND mm.LeftOn IS NULL)                                AS VolunteersServing,

                    (SELECT COUNT(*) FROM dbo.Gatherings
                      WHERE IsDeleted = 0 AND [Date] BETWEEN @Last30Days AND @Today)               AS GatheringsLast30Days,

                    CAST(ISNULL((
                        SELECT AVG(CAST(t.Total AS decimal(18, 2)))
                          FROM (SELECT (SELECT COUNT(*) FROM dbo.AttendanceRecords a
                                         WHERE a.GatheringId = g.Id AND a.IsDeleted = 0) + g.VisitorCount AS Total
                                  FROM dbo.Gatherings g
                                 WHERE g.IsDeleted = 0
                                   AND g.[Type] = 'SundayService'
                                   AND g.[Date] BETWEEN @Last8Weeks AND @Today) t
                    ), 0) AS decimal(18, 1))                                                       AS AverageSundayAttendance,

                    ISNULL((SELECT SUM(r.Amount) FROM dbo.GivingRecords r
                             WHERE r.IsDeleted = 0
                               AND r.GivenOn >= @MonthStart AND r.GivenOn <= @Today), 0)           AS GivingThisMonth,

                    ISNULL((SELECT SUM(r.Amount) FROM dbo.GivingRecords r
                             WHERE r.IsDeleted = 0
                               AND r.GivenOn >= @PrevMonthStart AND r.GivenOn < @MonthStart), 0)   AS GivingLastMonth;
            END
            """);

        // usp_GetAttendanceSummary
        migrationBuilder.Sql("""
            /*
              usp_GetAttendanceSummary
              Why a stored procedure: it counts attendance rows for EVERY gathering in a date range.
              Doing that as a set-based GROUP/APPLY inside SQL Server is far cheaper than loading thousands of
              attendance rows into the API to count them in C#.
              Result: one row per gathering, oldest first.
            */
            CREATE OR ALTER PROCEDURE dbo.usp_GetAttendanceSummary
                @From date,
                @To   date
            AS
            BEGIN
                SET NOCOUNT ON;

                SELECT
                    g.Id                                   AS GatheringId,
                    g.Title                                AS Title,
                    g.[Type]                               AS [Type],
                    g.[Date]                               AS [Date],
                    ISNULL(a.Cnt, 0)                       AS MemberAttendance,
                    g.VisitorCount                         AS Visitors,
                    ISNULL(a.Cnt, 0) + g.VisitorCount      AS TotalAttendance
                FROM dbo.Gatherings g
                OUTER APPLY (SELECT COUNT(*) AS Cnt
                               FROM dbo.AttendanceRecords ar
                              WHERE ar.GatheringId = g.Id AND ar.IsDeleted = 0) a
                WHERE g.IsDeleted = 0
                  AND g.[Date] BETWEEN @From AND @To
                ORDER BY g.[Date], g.Title;
            END
            """);

        // usp_GetGivingSummary
        migrationBuilder.Sql("""
            /*
              usp_GetGivingSummary
              Why a stored procedure: it aggregates money (SUM / COUNT DISTINCT) across all giving records in a
              period. Aggregation belongs in the database, and keeping the rule "voided records never count"
              (IsDeleted = 0) in exactly one place stops reports from disagreeing with each other.
              Result: one row per giving type, biggest total first. Types with no gifts show 0.
            */
            CREATE OR ALTER PROCEDURE dbo.usp_GetGivingSummary
                @From date,
                @To   date
            AS
            BEGIN
                SET NOCOUNT ON;

                SELECT
                    t.Id                              AS GivingTypeId,
                    t.Name                            AS GivingType,
                    COUNT(r.Id)                       AS RecordCount,
                    ISNULL(SUM(r.Amount), 0)          AS TotalAmount,
                    COUNT(DISTINCT r.MemberId)        AS DistinctGivers
                FROM dbo.GivingTypes t
                LEFT JOIN dbo.GivingRecords r
                       ON r.GivingTypeId = t.Id
                      AND r.IsDeleted = 0
                      AND r.GivenOn BETWEEN @From AND @To
                WHERE t.IsDeleted = 0
                GROUP BY t.Id, t.Name
                ORDER BY TotalAmount DESC, t.Name;
            END
            """);

        // usp_PurgeExpiredRefreshTokens
        migrationBuilder.Sql("""
            /*
              usp_PurgeExpiredRefreshTokens
              Why a stored procedure: housekeeping. The RefreshTokens table grows with every login and refresh.
              This deletes, in one set-based statement, tokens that expired or were revoked more than @RetainDays
              days ago. Recently revoked tokens are kept on purpose: they are how token-reuse (theft) is detected.
              Result: one row, column Value = number of rows deleted.
            */
            CREATE OR ALTER PROCEDURE dbo.usp_PurgeExpiredRefreshTokens
                @RetainDays int = 30
            AS
            BEGIN
                SET NOCOUNT ON;

                DECLARE @Cutoff datetime2 = DATEADD(DAY, -@RetainDays, SYSUTCDATETIME());
                DECLARE @Deleted int;

                DELETE FROM dbo.RefreshTokens
                 WHERE ExpiresAt < @Cutoff
                    OR (RevokedAt IS NOT NULL AND RevokedAt < @Cutoff);

                SET @Deleted = @@ROWCOUNT;

                SELECT @Deleted AS Value;
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP PROCEDURE IF EXISTS dbo.usp_GetDashboardStatistics;");
        migrationBuilder.Sql("DROP PROCEDURE IF EXISTS dbo.usp_GetAttendanceSummary;");
        migrationBuilder.Sql("DROP PROCEDURE IF EXISTS dbo.usp_GetGivingSummary;");
        migrationBuilder.Sql("DROP PROCEDURE IF EXISTS dbo.usp_PurgeExpiredRefreshTokens;");
    }
}
