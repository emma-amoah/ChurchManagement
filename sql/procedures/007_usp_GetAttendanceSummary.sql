/*
  usp_GetAttendanceSummary
  Why a stored procedure: it counts attendance rows for EVERY gathering in a date range.
  Doing that as a set-based GROUP/APPLY inside SQL Server is far cheaper than loading thousands of
  attendance rows into the API to count them in C#.
  Tenant-aware: only the gatherings of ONE church (@TenantId). Safe to run again (CREATE OR ALTER).
  Result: one row per gathering, oldest first.
*/
CREATE OR ALTER PROCEDURE dbo.usp_GetAttendanceSummary
    @TenantId uniqueidentifier,
    @From     date,
    @To       date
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
    WHERE g.TenantId = @TenantId
      AND g.IsDeleted = 0
      AND g.[Date] BETWEEN @From AND @To
    ORDER BY g.[Date], g.Title;
END
