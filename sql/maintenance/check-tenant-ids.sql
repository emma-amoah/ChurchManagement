-- Run BEFORE deploying the migration that adds the TenantId foreign keys (it fails if any row points at no church).
-- Every count should be 0. This is a read-only check; it changes nothing.
-- If a count is above 0 those are rows left from the single-church days that were not adopted yet: start the API once with the
-- previous version (it assigns them to the default church) and run this again.
SELECT 'AttendanceRecords' AS [Table], COUNT(*) AS Orphans FROM dbo.AttendanceRecords t WHERE NOT EXISTS (SELECT 1 FROM dbo.Tenants c WHERE c.Id = t.TenantId)
UNION ALL SELECT 'Events', COUNT(*) FROM dbo.Events t WHERE NOT EXISTS (SELECT 1 FROM dbo.Tenants c WHERE c.Id = t.TenantId)
UNION ALL SELECT 'ChurchProfiles', COUNT(*) FROM dbo.ChurchProfiles t WHERE NOT EXISTS (SELECT 1 FROM dbo.Tenants c WHERE c.Id = t.TenantId)
UNION ALL SELECT 'Gatherings', COUNT(*) FROM dbo.Gatherings t WHERE NOT EXISTS (SELECT 1 FROM dbo.Tenants c WHERE c.Id = t.TenantId)
UNION ALL SELECT 'GivingBatches', COUNT(*) FROM dbo.GivingBatches t WHERE NOT EXISTS (SELECT 1 FROM dbo.Tenants c WHERE c.Id = t.TenantId)
UNION ALL SELECT 'GivingRecords', COUNT(*) FROM dbo.GivingRecords t WHERE NOT EXISTS (SELECT 1 FROM dbo.Tenants c WHERE c.Id = t.TenantId)
UNION ALL SELECT 'GivingTypes', COUNT(*) FROM dbo.GivingTypes t WHERE NOT EXISTS (SELECT 1 FROM dbo.Tenants c WHERE c.Id = t.TenantId)
UNION ALL SELECT 'Households', COUNT(*) FROM dbo.Households t WHERE NOT EXISTS (SELECT 1 FROM dbo.Tenants c WHERE c.Id = t.TenantId)
UNION ALL SELECT 'Members', COUNT(*) FROM dbo.Members t WHERE NOT EXISTS (SELECT 1 FROM dbo.Tenants c WHERE c.Id = t.TenantId)
UNION ALL SELECT 'MembershipStatusHistory', COUNT(*) FROM dbo.MembershipStatusHistory t WHERE NOT EXISTS (SELECT 1 FROM dbo.Tenants c WHERE c.Id = t.TenantId)
UNION ALL SELECT 'Ministries', COUNT(*) FROM dbo.Ministries t WHERE NOT EXISTS (SELECT 1 FROM dbo.Tenants c WHERE c.Id = t.TenantId)
UNION ALL SELECT 'MinistryMembers', COUNT(*) FROM dbo.MinistryMembers t WHERE NOT EXISTS (SELECT 1 FROM dbo.Tenants c WHERE c.Id = t.TenantId)
UNION ALL SELECT 'SmsBroadcasts', COUNT(*) FROM dbo.SmsBroadcasts t WHERE NOT EXISTS (SELECT 1 FROM dbo.Tenants c WHERE c.Id = t.TenantId)
UNION ALL SELECT 'SmsRecipients', COUNT(*) FROM dbo.SmsRecipients t WHERE NOT EXISTS (SELECT 1 FROM dbo.Tenants c WHERE c.Id = t.TenantId)
UNION ALL SELECT 'AspNetUsers', COUNT(*) FROM dbo.AspNetUsers t WHERE t.TenantId IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.Tenants c WHERE c.Id = t.TenantId);
