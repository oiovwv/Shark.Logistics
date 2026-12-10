-- ---------------------------------------------------------------------------
-- Tenant bootstrap data: default roles/permissions/dictionaries (docs 5.2 B08)
-- Target: EACH tenant business database
-- Executed by Shark.MigrationRunner (DbUp-style versioned scripts).
-- Naming: numbers are the version; never edit an applied script.
-- ---------------------------------------------------------------------------

-- Default tenant bootstrap data (docs 5.2 B08). Idempotent: safe to re-run.
IF NOT EXISTS (SELECT 1 FROM [dbo].[sys_role] WHERE [role_code] = N'TENANT_ADMIN')
    INSERT INTO [dbo].[sys_role] ([id],[role_code],[role_name],[description],[status],[create_by])
    VALUES (1, N'TENANT_ADMIN', N'租户管理员', N'新租户开通后的默认管理员角色', N'Active', N'migration');
GO
IF NOT EXISTS (SELECT 1 FROM [dbo].[sys_role] WHERE [role_code] = N'OPERATOR')
    INSERT INTO [dbo].[sys_role] ([id],[role_code],[role_name],[description],[status],[create_by])
    VALUES (2, N'OPERATOR', N'仓库作业员', N'收货/上架/库存查询', N'Active', N'migration');
GO
IF NOT EXISTS (SELECT 1 FROM [dbo].[sys_permission] WHERE [permission_code] = N'wms.inbound.receive')
    INSERT INTO [dbo].[sys_permission] ([id],[permission_code],[permission_name],[module],[create_by])
    VALUES (1, N'wms.inbound.receive', N'收货', N'WMS', N'migration'),
           (2, N'wms.inbound.putaway', N'上架', N'WMS', N'migration'),
           (3, N'wms.inventory.query', N'库存查询', N'WMS', N'migration'),
           (4, N'wms.inventory.adjust', N'库存调整', N'WMS', N'migration'),
           (5, N'master.write', N'主数据维护', N'Platform', N'migration');
GO
IF NOT EXISTS (SELECT 1 FROM [dbo].[sys_role_permission] WHERE [role_id] = 1 AND [permission_id] = 1)
    INSERT INTO [dbo].[sys_role_permission] ([id],[role_id],[permission_id],[create_by])
    VALUES (1,1,1,N'migration'),(2,1,2,N'migration'),(3,1,3,N'migration'),(4,1,4,N'migration'),(5,1,5,N'migration');
GO
IF NOT EXISTS (SELECT 1 FROM [dbo].[sys_dict_item] WHERE [dict_type] = N'ORDER_TYPE' AND [dict_code] = N'B2C')
    INSERT INTO [dbo].[sys_dict_item] ([id],[dict_type],[dict_code],[dict_label],[sort_order],[status],[create_by])
    VALUES (1, N'ORDER_TYPE', N'B2C', N'电商件', 10, N'Active', N'migration'),
           (2, N'ORDER_TYPE', N'B2B', N'整批出库', 20, N'Active', N'migration'),
           (3, N'ORDER_TYPE', N'RETURN', N'退货入库', 30, N'Active', N'migration'),
           (4, N'CHANNEL', N'TMALL', N'天猫', 10, N'Active', N'migration'),
           (5, N'CHANNEL', N'JD', N'京东', 20, N'Active', N'migration'),
           (6, N'CHANNEL', N'DOUYIN', N'抖音', 30, N'Active', N'migration');
GO
