-- ---------------------------------------------------------------------------
-- 租户业务库：用户、角色、权限、数据范围、字典、审计、编号序列
-- Target: EACH tenant business database
-- Executed by Shark.MigrationRunner (DbUp-style versioned scripts).
-- Naming: numbers are the version; never edit an applied script.
-- ---------------------------------------------------------------------------

-- Migration journal. One per database; Shark.MigrationRunner records every applied script.
IF OBJECT_ID(N'[dbo].[schema_migration]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[schema_migration] (
        [id] bigint IDENTITY(1,1) NOT NULL,
        [script_name] nvarchar(255) NOT NULL,
        [checksum] nvarchar(64) NOT NULL,
        [applied_at] datetime2(3) NOT NULL CONSTRAINT [DF_schema_migration_applied] DEFAULT (SYSUTCDATETIME()),
        [applied_by] nvarchar(64) NOT NULL CONSTRAINT [DF_schema_migration_by] DEFAULT ('migration-runner'),
        CONSTRAINT [PK_schema_migration] PRIMARY KEY CLUSTERED ([id] ASC),
        CONSTRAINT [UQ_schema_migration_script] UNIQUE ([script_name])
    );
END
GO

-- 租户内用户
IF OBJECT_ID(N'[dbo].[sys_user]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[sys_user] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_sys_user_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_sys_user_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_sys_user_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_sys_user_deleted] DEFAULT (0),
        [user_name] nvarchar(64) NOT NULL, -- 登录名
        [password_hash] nvarchar(255) NOT NULL, -- PBKDF2 哈希
        [display_name] nvarchar(64) NULL, -- 显示名
        [status] nvarchar(32) NOT NULL, -- Active/Locked/Disabled
        [failed_login_count] int NOT NULL, -- 连续失败次数
        [locked_until] datetime2(3) NULL, -- 锁定截止时间（UTC）
        [refresh_token_hash] nvarchar(128) NULL, -- 刷新令牌哈希（可轮换）
        [refresh_token_expires_at] datetime2(3) NULL, -- 刷新令牌过期时间（UTC）
        CONSTRAINT [PK_sys_user] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_sys_user_1' AND object_id = OBJECT_ID(N'[dbo].[sys_user]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_sys_user_1] ON [dbo].[sys_user] ([user_name] ASC) WHERE [is_deleted] = 0;
END
GO

-- 租户内角色
IF OBJECT_ID(N'[dbo].[sys_role]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[sys_role] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_sys_role_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_sys_role_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_sys_role_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_sys_role_deleted] DEFAULT (0),
        [role_code] nvarchar(64) NOT NULL, -- 角色编码
        [role_name] nvarchar(128) NOT NULL, -- 角色名称
        [description] nvarchar(255) NULL, -- 说明
        [status] nvarchar(32) NOT NULL, -- Active/Disabled
        CONSTRAINT [PK_sys_role] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_sys_role_1' AND object_id = OBJECT_ID(N'[dbo].[sys_role]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_sys_role_1] ON [dbo].[sys_role] ([role_code] ASC) WHERE [is_deleted] = 0;
END
GO

-- 权限点
IF OBJECT_ID(N'[dbo].[sys_permission]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[sys_permission] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_sys_permission_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_sys_permission_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_sys_permission_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_sys_permission_deleted] DEFAULT (0),
        [permission_code] nvarchar(128) NOT NULL, -- 权限编码，如 wms.inbound.receive
        [permission_name] nvarchar(128) NOT NULL, -- 权限名称
        [module] nvarchar(32) NOT NULL, -- 归属模块
        CONSTRAINT [PK_sys_permission] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_sys_permission_1' AND object_id = OBJECT_ID(N'[dbo].[sys_permission]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_sys_permission_1] ON [dbo].[sys_permission] ([permission_code] ASC) WHERE [is_deleted] = 0;
END
GO

-- 用户-角色关联
IF OBJECT_ID(N'[dbo].[sys_user_role]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[sys_user_role] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_sys_user_role_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_sys_user_role_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_sys_user_role_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_sys_user_role_deleted] DEFAULT (0),
        [user_id] bigint NOT NULL, -- 用户 id
        [role_id] bigint NOT NULL, -- 角色 id
        CONSTRAINT [PK_sys_user_role] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_sys_user_role_1' AND object_id = OBJECT_ID(N'[dbo].[sys_user_role]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_sys_user_role_1] ON [dbo].[sys_user_role] ([user_id] ASC, [role_id] ASC) WHERE [is_deleted] = 0;
END
GO

-- 角色-权限关联
IF OBJECT_ID(N'[dbo].[sys_role_permission]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[sys_role_permission] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_sys_role_permission_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_sys_role_permission_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_sys_role_permission_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_sys_role_permission_deleted] DEFAULT (0),
        [role_id] bigint NOT NULL, -- 角色 id
        [permission_id] bigint NOT NULL, -- 权限 id
        CONSTRAINT [PK_sys_role_permission] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_sys_role_permission_1' AND object_id = OBJECT_ID(N'[dbo].[sys_role_permission]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_sys_role_permission_1] ON [dbo].[sys_role_permission] ([role_id] ASC, [permission_id] ASC) WHERE [is_deleted] = 0;
END
GO

-- 数据范围：仓库 + 货主双重隔离（风险表第 3 行）
IF OBJECT_ID(N'[dbo].[sys_data_scope]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[sys_data_scope] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_sys_data_scope_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_sys_data_scope_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_sys_data_scope_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_sys_data_scope_deleted] DEFAULT (0),
        [user_id] bigint NOT NULL, -- 用户 id
        [scope_type] nvarchar(32) NOT NULL, -- All/Warehouse/Owner
        [scope_value] nvarchar(64) NOT NULL, -- 仓库编码或货主编码；All 时为空
        CONSTRAINT [PK_sys_data_scope] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_sys_data_scope_1' AND object_id = OBJECT_ID(N'[dbo].[sys_data_scope]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_sys_data_scope_1] ON [dbo].[sys_data_scope] ([user_id] ASC, [scope_type] ASC, [scope_value] ASC) WHERE [is_deleted] = 0;
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_sys_data_scope_1' AND object_id = OBJECT_ID(N'[dbo].[sys_data_scope]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_sys_data_scope_1] ON [dbo].[sys_data_scope] ([user_id] ASC);
END
GO

-- 租户内审计日志
IF OBJECT_ID(N'[dbo].[sys_audit_log]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[sys_audit_log] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_sys_audit_log_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_sys_audit_log_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_sys_audit_log_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_sys_audit_log_deleted] DEFAULT (0),
        [actor] nvarchar(64) NOT NULL, -- 操作人
        [action] nvarchar(128) NOT NULL, -- 操作
        [resource] nvarchar(128) NULL, -- 资源
        [trace_id] nvarchar(64) NULL, -- 链路 id
        [payload] nvarchar(max) NULL, -- 结构化明细
        [occurred_at] datetime2(3) NOT NULL, -- 发生时间（UTC）
        CONSTRAINT [PK_sys_audit_log] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_sys_audit_log_1' AND object_id = OBJECT_ID(N'[dbo].[sys_audit_log]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_sys_audit_log_1] ON [dbo].[sys_audit_log] ([occurred_at] ASC);
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_sys_audit_log_2' AND object_id = OBJECT_ID(N'[dbo].[sys_audit_log]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_sys_audit_log_2] ON [dbo].[sys_audit_log] ([trace_id] ASC);
END
GO

-- 业务字典
IF OBJECT_ID(N'[dbo].[sys_dict_item]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[sys_dict_item] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_sys_dict_item_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_sys_dict_item_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_sys_dict_item_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_sys_dict_item_deleted] DEFAULT (0),
        [dict_type] nvarchar(64) NOT NULL, -- 字典类型
        [dict_code] nvarchar(64) NOT NULL, -- 字典项编码
        [dict_label] nvarchar(128) NOT NULL, -- 显示名
        [sort_order] int NOT NULL, -- 排序
        [status] nvarchar(32) NOT NULL, -- Active/Disabled
        CONSTRAINT [PK_sys_dict_item] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_sys_dict_item_1' AND object_id = OBJECT_ID(N'[dbo].[sys_dict_item]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_sys_dict_item_1] ON [dbo].[sys_dict_item] ([dict_type] ASC, [dict_code] ASC) WHERE [is_deleted] = 0;
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_sys_dict_item_1' AND object_id = OBJECT_ID(N'[dbo].[sys_dict_item]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_sys_dict_item_1] ON [dbo].[sys_dict_item] ([dict_type] ASC);
END
GO

-- 业务单号序列（OB202612090001）
IF OBJECT_ID(N'[dbo].[sys_number_sequence]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[sys_number_sequence] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_sys_number_sequence_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_sys_number_sequence_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_sys_number_sequence_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_sys_number_sequence_deleted] DEFAULT (0),
        [sequence_key] nvarchar(64) NOT NULL, -- 序列键，如 OB_20261209
        [current_value] bigint NOT NULL, -- 当前值
        [prefix] nvarchar(16) NOT NULL, -- 前缀
        CONSTRAINT [PK_sys_number_sequence] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_sys_number_sequence_1' AND object_id = OBJECT_ID(N'[dbo].[sys_number_sequence]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_sys_number_sequence_1] ON [dbo].[sys_number_sequence] ([sequence_key] ASC) WHERE [is_deleted] = 0;
END
GO
