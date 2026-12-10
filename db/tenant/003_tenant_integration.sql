-- ---------------------------------------------------------------------------
-- 租户业务库：Outbox / Inbox / 幂等记录 / 集成端点
-- Target: EACH tenant business database
-- Executed by Shark.MigrationRunner (DbUp-style versioned scripts).
-- Naming: numbers are the version; never edit an applied script.
-- ---------------------------------------------------------------------------

-- Outbox 事件（至少一次投递，可重放）
IF OBJECT_ID(N'[dbo].[plt_outbox_event]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[plt_outbox_event] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_plt_outbox_event_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_plt_outbox_event_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_plt_outbox_event_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_plt_outbox_event_deleted] DEFAULT (0),
        [event_id] nvarchar(64) NOT NULL, -- 事件 id，消费方按此幂等
        [event_type] nvarchar(128) NOT NULL, -- 事件类型，如 wms.outbound.shipped
        [aggregate_type] nvarchar(64) NOT NULL, -- 聚合类型
        [aggregate_id] nvarchar(64) NOT NULL, -- 聚合 id（业务单号）
        [payload] nvarchar(max) NOT NULL, -- 最小事件载荷 JSON
        [status] nvarchar(32) NOT NULL, -- Pending/Sent/DeadLetter
        [retry_count] int NOT NULL, -- 已重试次数
        [next_retry_at] datetime2(3) NULL, -- 下次重试时间（UTC）
        [last_error] nvarchar(max) NULL, -- 最近错误
        [trace_id] nvarchar(64) NULL, -- 链路 id
        CONSTRAINT [PK_plt_outbox_event] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_plt_outbox_event_1' AND object_id = OBJECT_ID(N'[dbo].[plt_outbox_event]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_plt_outbox_event_1] ON [dbo].[plt_outbox_event] ([event_id] ASC) WHERE [is_deleted] = 0;
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_plt_outbox_event_1' AND object_id = OBJECT_ID(N'[dbo].[plt_outbox_event]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_plt_outbox_event_1] ON [dbo].[plt_outbox_event] ([status] ASC, [next_retry_at] ASC);
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_plt_outbox_event_2' AND object_id = OBJECT_ID(N'[dbo].[plt_outbox_event]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_plt_outbox_event_2] ON [dbo].[plt_outbox_event] ([event_type] ASC);
END
GO

-- Inbox 消息（消费方幂等）
IF OBJECT_ID(N'[dbo].[plt_inbox_message]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[plt_inbox_message] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_plt_inbox_message_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_plt_inbox_message_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_plt_inbox_message_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_plt_inbox_message_deleted] DEFAULT (0),
        [message_id] nvarchar(64) NOT NULL, -- 外部消息 id
        [source] nvarchar(64) NOT NULL, -- 来源系统
        [event_type] nvarchar(128) NOT NULL, -- 事件类型
        [payload] nvarchar(max) NOT NULL, -- 原始载荷
        [status] nvarchar(32) NOT NULL, -- Received/Processed/Failed
        [received_at] datetime2(3) NOT NULL, -- 接收时间（UTC）
        CONSTRAINT [PK_plt_inbox_message] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_plt_inbox_message_1' AND object_id = OBJECT_ID(N'[dbo].[plt_inbox_message]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_plt_inbox_message_1] ON [dbo].[plt_inbox_message] ([source] ASC, [message_id] ASC) WHERE [is_deleted] = 0;
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_plt_inbox_message_1' AND object_id = OBJECT_ID(N'[dbo].[plt_inbox_message]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_plt_inbox_message_1] ON [dbo].[plt_inbox_message] ([status] ASC);
END
GO

-- 写接口幂等记录（默认保留 7 天）
IF OBJECT_ID(N'[dbo].[plt_idempotency_record]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[plt_idempotency_record] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_plt_idempotency_record_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_plt_idempotency_record_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_plt_idempotency_record_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_plt_idempotency_record_deleted] DEFAULT (0),
        [idempotency_key] nvarchar(128) NOT NULL, -- 幂等键
        [scope] nvarchar(128) NOT NULL, -- 租户 + 接口 + Key
        [request_hash] nvarchar(128) NOT NULL, -- 请求报文哈希
        [response] nvarchar(max) NULL, -- 首次响应快照
        [status] nvarchar(32) NOT NULL, -- InProgress/Completed
        [expire_at] datetime2(3) NOT NULL, -- 过期时间（UTC）
        CONSTRAINT [PK_plt_idempotency_record] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_plt_idempotency_record_1' AND object_id = OBJECT_ID(N'[dbo].[plt_idempotency_record]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_plt_idempotency_record_1] ON [dbo].[plt_idempotency_record] ([scope] ASC, [idempotency_key] ASC) WHERE [is_deleted] = 0;
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_plt_idempotency_record_1' AND object_id = OBJECT_ID(N'[dbo].[plt_idempotency_record]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_plt_idempotency_record_1] ON [dbo].[plt_idempotency_record] ([expire_at] ASC);
END
GO

-- 集成端点（Webhook/API 配置）
IF OBJECT_ID(N'[dbo].[plt_integration_endpoint]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[plt_integration_endpoint] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_plt_integration_endpoint_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_plt_integration_endpoint_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_plt_integration_endpoint_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_plt_integration_endpoint_deleted] DEFAULT (0),
        [system_code] nvarchar(64) NOT NULL, -- 系统编码，如 OMS
        [base_url] nvarchar(255) NOT NULL, -- 基地址
        [auth_type] nvarchar(32) NOT NULL, -- API_KEY/HMAC/OAUTH2/NONE
        [secret_ref] nvarchar(128) NOT NULL, -- 凭据引用（不存明文）
        [status] nvarchar(32) NOT NULL, -- Active/Disabled
        CONSTRAINT [PK_plt_integration_endpoint] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_plt_integration_endpoint_1' AND object_id = OBJECT_ID(N'[dbo].[plt_integration_endpoint]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_plt_integration_endpoint_1] ON [dbo].[plt_integration_endpoint] ([system_code] ASC) WHERE [is_deleted] = 0;
END
GO
