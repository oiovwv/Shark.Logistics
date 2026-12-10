-- ---------------------------------------------------------------------------
-- 控制库（每个部署环境 1 个）：租户注册、连接、功能开关、平台账号、开通日志
-- Target: control database
-- Executed by Shark.MigrationRunner (DbUp-style versioned scripts).
-- Naming: numbers are the version; never edit an applied script.
-- ---------------------------------------------------------------------------

-- Migration journal. One per database; Shark.MigrationRunner records every applied script.
IF OBJECT_ID(N'[dbo].[plt_schema_migration]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[plt_schema_migration] (
        [id] bigint IDENTITY(1,1) NOT NULL,
        [script_name] nvarchar(255) NOT NULL,
        [checksum] nvarchar(64) NOT NULL,
        [applied_at] datetime2(3) NOT NULL CONSTRAINT [DF_plt_schema_migration_applied] DEFAULT (SYSUTCDATETIME()),
        [applied_by] nvarchar(64) NOT NULL CONSTRAINT [DF_plt_schema_migration_by] DEFAULT ('migration-runner'),
        CONSTRAINT [PK_plt_schema_migration] PRIMARY KEY CLUSTERED ([id] ASC),
        CONSTRAINT [UQ_plt_schema_migration_script] UNIQUE ([script_name])
    );
END
GO

-- 租户（3PL 公司）注册
IF OBJECT_ID(N'[dbo].[plt_tenant]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[plt_tenant] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_plt_tenant_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_plt_tenant_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_plt_tenant_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_plt_tenant_deleted] DEFAULT (0),
        [tenant_code] nvarchar(32) NOT NULL, -- 租户编码，全局唯一
        [tenant_name] nvarchar(128) NOT NULL, -- 3PL 公司名称
        [contact_name] nvarchar(64) NULL, -- 联系人
        [contact_phone] nvarchar(32) NULL, -- 联系电话
        [product_version] nvarchar(32) NOT NULL, -- 产品版本
        [status] nvarchar(32) NOT NULL, -- Active/Suspended/Disabled
        [remark] nvarchar(255) NULL, -- 备注
        CONSTRAINT [PK_plt_tenant] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_plt_tenant_1' AND object_id = OBJECT_ID(N'[dbo].[plt_tenant]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_plt_tenant_1] ON [dbo].[plt_tenant] ([tenant_code] ASC) WHERE [is_deleted] = 0;
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_plt_tenant_1' AND object_id = OBJECT_ID(N'[dbo].[plt_tenant]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_plt_tenant_1] ON [dbo].[plt_tenant] ([status] ASC);
END
GO

-- 租户业务库连接（连接串加密存储）
IF OBJECT_ID(N'[dbo].[plt_tenant_database]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[plt_tenant_database] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_plt_tenant_database_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_plt_tenant_database_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_plt_tenant_database_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_plt_tenant_database_deleted] DEFAULT (0),
        [tenant_id] bigint NOT NULL, -- 租户 id
        [db_type] nvarchar(32) NOT NULL, -- SqlServer/MySql/PostgreSQL ...
        [encrypted_connection] nvarchar(max) NOT NULL, -- 加密后的连接串，禁止写日志
        [database_name] nvarchar(128) NOT NULL, -- 业务库名
        [status] nvarchar(32) NOT NULL, -- Active/Disabled
        [schema_version] nvarchar(32) NOT NULL, -- 已应用的最新迁移脚本名
        CONSTRAINT [PK_plt_tenant_database] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_plt_tenant_database_1' AND object_id = OBJECT_ID(N'[dbo].[plt_tenant_database]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_plt_tenant_database_1] ON [dbo].[plt_tenant_database] ([tenant_id] ASC) WHERE [is_deleted] = 0;
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_plt_tenant_database_1' AND object_id = OBJECT_ID(N'[dbo].[plt_tenant_database]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_plt_tenant_database_1] ON [dbo].[plt_tenant_database] ([status] ASC);
END
GO

-- 租户功能开关
IF OBJECT_ID(N'[dbo].[plt_tenant_feature]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[plt_tenant_feature] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_plt_tenant_feature_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_plt_tenant_feature_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_plt_tenant_feature_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_plt_tenant_feature_deleted] DEFAULT (0),
        [tenant_id] bigint NOT NULL, -- 租户 id
        [feature_code] nvarchar(64) NOT NULL, -- WMS/OMS/TMS/Billing/EDI
        [enabled] bit NOT NULL, -- 是否启用
        CONSTRAINT [PK_plt_tenant_feature] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_plt_tenant_feature_1' AND object_id = OBJECT_ID(N'[dbo].[plt_tenant_feature]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_plt_tenant_feature_1] ON [dbo].[plt_tenant_feature] ([tenant_id] ASC, [feature_code] ASC) WHERE [is_deleted] = 0;
END
GO

-- 平台运维账号（不进入租户业务库）
IF OBJECT_ID(N'[dbo].[plt_platform_user]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[plt_platform_user] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_plt_platform_user_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_plt_platform_user_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_plt_platform_user_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_plt_platform_user_deleted] DEFAULT (0),
        [user_name] nvarchar(64) NOT NULL, -- 登录名
        [password_hash] nvarchar(255) NOT NULL, -- PBKDF2 哈希
        [display_name] nvarchar(64) NULL, -- 显示名
        [status] nvarchar(32) NOT NULL, -- Active/Locked/Disabled
        [failed_login_count] int NOT NULL, -- 连续失败次数
        [locked_until] datetime2(3) NULL, -- 锁定截止时间（UTC）
        CONSTRAINT [PK_plt_platform_user] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_plt_platform_user_1' AND object_id = OBJECT_ID(N'[dbo].[plt_platform_user]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_plt_platform_user_1] ON [dbo].[plt_platform_user] ([user_name] ASC) WHERE [is_deleted] = 0;
END
GO

-- 租户开通/升级/备份记录（独立审计）
IF OBJECT_ID(N'[dbo].[plt_tenant_provision_log]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[plt_tenant_provision_log] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_plt_tenant_provision_log_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_plt_tenant_provision_log_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_plt_tenant_provision_log_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_plt_tenant_provision_log_deleted] DEFAULT (0),
        [tenant_id] bigint NULL, -- 租户 id
        [action] nvarchar(64) NOT NULL, -- Provision/Upgrade/Backup/Disable
        [operator] nvarchar(64) NOT NULL, -- 操作人
        [detail] nvarchar(max) NULL, -- 明细
        [occurred_at] datetime2(3) NOT NULL, -- 发生时间（UTC）
        [trace_id] nvarchar(64) NULL, -- 链路 id
        CONSTRAINT [PK_plt_tenant_provision_log] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_plt_tenant_provision_log_1' AND object_id = OBJECT_ID(N'[dbo].[plt_tenant_provision_log]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_plt_tenant_provision_log_1] ON [dbo].[plt_tenant_provision_log] ([tenant_id] ASC);
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_plt_tenant_provision_log_2' AND object_id = OBJECT_ID(N'[dbo].[plt_tenant_provision_log]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_plt_tenant_provision_log_2] ON [dbo].[plt_tenant_provision_log] ([occurred_at] ASC);
END
GO
