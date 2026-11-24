/*
  usp_GetGivingByDay
  Why a stored procedure: same reason as usp_GetGivingSummary. The money is added up in the database, and the rule
  "voided records never count" (IsDeleted = 0) stays in one place so the chart and the totals always agree.
  Tenant-aware: only the gifts of ONE church (@TenantId). Safe to run again (CREATE OR ALTER).
  Result: one row per day that has gifts, oldest first. Days with no gifts are left out (the API fills them in as 0).
*/
CREATE OR ALTER PROCEDURE dbo.usp_GetGivingByDay
    @TenantId uniqueidentifier,
    @From     date,
    @To       date
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        r.GivenOn                AS Day,
        ISNULL(SUM(r.Amount), 0) AS Total
    FROM dbo.GivingRecords r
    WHERE r.TenantId = @TenantId
      AND r.IsDeleted = 0
      AND r.GivenOn BETWEEN @From AND @To
    GROUP BY r.GivenOn
    ORDER BY r.GivenOn;
END
