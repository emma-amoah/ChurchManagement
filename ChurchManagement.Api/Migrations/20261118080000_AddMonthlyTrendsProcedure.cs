using ChurchManagement.Api.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChurchManagement.Api.Migrations;

// Creates usp_GetMonthlyTrends (month-end counts and giving totals for the dashboard's trend lines).
// It uses CREATE OR ALTER, so it is safe on a database where the procedure was already created by hand.
// To change it later: add another empty migration with the new CREATE OR ALTER PROCEDURE in Up
// and this version in Down. The same text is kept in sql/procedures/005_usp_GetMonthlyTrends.sql for reference.
[DbContext(typeof(AppDbContext))]
[Migration("20261118080000_AddMonthlyTrendsProcedure")]
public partial class AddMonthlyTrendsProcedure : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            /*
              usp_GetMonthlyTrends
              Why a stored procedure: the dashboard's trend lines need several counts and sums "as of" the end of each of the
              last N months. As EF queries that is dozens of round trips (and the member status needs a per-member lookup);
              here it is ONE round trip and one result set.
              Result: one row per calendar month, oldest first. For the current month the "end of month" is @Today.

                ActiveMembers    members whose status was Active at the end of the month (from dbo.MembershipStatusHistory)
                Visitors         people whose status was Visitor at the end of the month
                Households       households that existed at the end of the month (created before it, not archived before it)
                ActiveMinistries ministries that existed at the end of the month and are active today
                Giving           sum of gifts given in the month (voided gifts are soft-deleted and never counted)
                Contributions    number of those gifts

              How the status at the end of a month is found, per member:
                1. the newest history line written on or before that moment, else
                2. the status the member had BEFORE their first recorded change (their first line's FromStatus), else
                3. for a member with no history lines at all (added before history existed), the current status.
              A member only counts from the day their record was created, and stops counting once archived.
              Limits: history is written from the day it was introduced; for earlier months the figures are an estimate
              built from creation and archive dates. A ministry's active/inactive switch is not logged, so past months use today's flag.
            */
            CREATE OR ALTER PROCEDURE dbo.usp_GetMonthlyTrends
                @Months int,
                @Today  date = NULL
            AS
            BEGIN
                SET NOCOUNT ON;

                SET @Today  = ISNULL(@Today, CAST(SYSUTCDATETIME() AS date));
                SET @Months = CASE WHEN @Months < 1 THEN 1 WHEN @Months > 12 THEN 12 ELSE @Months END;

                DECLARE @ThisMonth date = DATEFROMPARTS(YEAR(@Today), MONTH(@Today), 1);
                DECLARE @First     date = DATEADD(MONTH, -(@Months - 1), @ThisMonth);

                -- One row per month, with the first moment AFTER the month's last day (exclusive upper bound)
                DECLARE @MonthRows TABLE (MonthStart date PRIMARY KEY, NextMonth date, AsOfEnd datetime2);

                WITH months AS (
                    SELECT @First AS MonthStart
                    UNION ALL
                    SELECT DATEADD(MONTH, 1, MonthStart) FROM months WHERE MonthStart < @ThisMonth
                )
                INSERT INTO @MonthRows (MonthStart, NextMonth, AsOfEnd)
                SELECT MonthStart,
                       DATEADD(MONTH, 1, MonthStart),
                       CAST(DATEADD(DAY, 1, CASE WHEN EOMONTH(MonthStart) > @Today THEN @Today ELSE EOMONTH(MonthStart) END) AS datetime2)
                FROM months
                OPTION (MAXRECURSION 24);

                -- Each member's status at the end of each month in which they existed
                DECLARE @Status TABLE (MonthStart date, Status varchar(15));

                INSERT INTO @Status (MonthStart, Status)
                SELECT mr.MonthStart,
                       COALESCE(
                           (SELECT TOP (1) h.ToStatus
                              FROM dbo.MembershipStatusHistory h
                             WHERE h.MemberId = x.Id AND h.ChangedAt < mr.AsOfEnd
                             ORDER BY h.ChangedAt DESC, h.Id DESC),
                           (SELECT TOP (1) h.FromStatus
                              FROM dbo.MembershipStatusHistory h
                             WHERE h.MemberId = x.Id
                             ORDER BY h.ChangedAt ASC, h.Id ASC),
                           CASE WHEN NOT EXISTS (SELECT 1 FROM dbo.MembershipStatusHistory h WHERE h.MemberId = x.Id)
                                THEN x.MembershipStatus END)
                FROM @MonthRows mr
                JOIN dbo.Members x
                  ON x.CreatedAt < mr.AsOfEnd
                 AND (x.IsDeleted = 0 OR x.DeletedAt >= mr.AsOfEnd);

                SELECT
                    mr.MonthStart,

                    (SELECT COUNT(*) FROM @Status s WHERE s.MonthStart = mr.MonthStart AND s.Status = 'Active')    AS ActiveMembers,
                    (SELECT COUNT(*) FROM @Status s WHERE s.MonthStart = mr.MonthStart AND s.Status = 'Visitor')   AS Visitors,

                    (SELECT COUNT(*) FROM dbo.Households h
                      WHERE h.CreatedAt < mr.AsOfEnd
                        AND (h.IsDeleted = 0 OR h.DeletedAt >= mr.AsOfEnd))                                         AS Households,

                    (SELECT COUNT(*) FROM dbo.Ministries mi
                      WHERE mi.IsActive = 1
                        AND mi.CreatedAt < mr.AsOfEnd
                        AND (mi.IsDeleted = 0 OR mi.DeletedAt >= mr.AsOfEnd))                                       AS ActiveMinistries,

                    ISNULL((SELECT SUM(r.Amount) FROM dbo.GivingRecords r
                             WHERE r.IsDeleted = 0
                               AND r.GivenOn >= mr.MonthStart
                               AND r.GivenOn <  mr.NextMonth
                               AND r.GivenOn <= @Today), 0)                                                         AS Giving,

                    (SELECT COUNT(*) FROM dbo.GivingRecords r
                      WHERE r.IsDeleted = 0
                        AND r.GivenOn >= mr.MonthStart
                        AND r.GivenOn <  mr.NextMonth
                        AND r.GivenOn <= @Today)                                                                    AS Contributions
                FROM @MonthRows mr
                ORDER BY mr.MonthStart;
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP PROCEDURE IF EXISTS dbo.usp_GetMonthlyTrends;");
    }
}
