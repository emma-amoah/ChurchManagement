/*
  usp_GetGivingSummary
  Why a stored procedure: it aggregates money (SUM / COUNT DISTINCT) across all giving records in a
  period. Aggregation belongs in the database, and keeping the rule "voided records never count"
  (IsDeleted = 0) in exactly one place stops reports from disagreeing with each other.
  Tenant-aware: only the giving types and gifts of ONE church (@TenantId). Safe to run again (CREATE OR ALTER).
  Result: one row per giving type, biggest total first. Types with no gifts show 0.
*/
CREATE OR ALTER PROCEDURE dbo.usp_GetGivingSummary
    @TenantId uniqueidentifier,
    @From     date,
    @To       date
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
          AND r.TenantId = @TenantId
          AND r.IsDeleted = 0
          AND r.GivenOn BETWEEN @From AND @To
    WHERE t.TenantId = @TenantId
      AND t.IsDeleted = 0
    GROUP BY t.Id, t.Name
    ORDER BY TotalAmount DESC, t.Name;
END
