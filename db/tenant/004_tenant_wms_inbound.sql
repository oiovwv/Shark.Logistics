-- ---------------------------------------------------------------------------
-- WMS 入库：ASN、收货、上架、差异、状态日志
-- Target: EACH tenant business database
-- Executed by Shark.MigrationRunner (DbUp-style versioned scripts).
-- Naming: numbers are the version; never edit an applied script.
-- ---------------------------------------------------------------------------

-- 入库通知单 ASN 头
IF OBJECT_ID(N'[dbo].[wms_asn_header]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[wms_asn_header] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_wms_asn_header_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_wms_asn_header_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_wms_asn_header_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_wms_asn_header_deleted] DEFAULT (0),
        [asn_no] nvarchar(32) NOT NULL, -- ASN 单号
        [external_no] nvarchar(64) NOT NULL, -- 外部单号
        [warehouse_id] bigint NOT NULL, -- 仓库 id
        [owner_id] bigint NOT NULL, -- 货主 id
        [project_id] bigint NULL, -- 项目 id
        [source_type] nvarchar(32) NOT NULL, -- OMS/ERP/MANUAL/API
        [expected_arrival] datetime2(3) NULL, -- 预计到货时间（UTC）
        [status] nvarchar(32) NOT NULL, -- Submitted/InTransit/Arrived/Receiving/Received/Putaway/Completed/Cancelled
        [idempotency_key] nvarchar(128) NOT NULL, -- 接入幂等键
        CONSTRAINT [PK_wms_asn_header] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_wms_asn_header_1' AND object_id = OBJECT_ID(N'[dbo].[wms_asn_header]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_wms_asn_header_1] ON [dbo].[wms_asn_header] ([asn_no] ASC) WHERE [is_deleted] = 0;
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_wms_asn_header_2' AND object_id = OBJECT_ID(N'[dbo].[wms_asn_header]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_wms_asn_header_2] ON [dbo].[wms_asn_header] ([warehouse_id] ASC, [external_no] ASC) WHERE [is_deleted] = 0;
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_wms_asn_header_1' AND object_id = OBJECT_ID(N'[dbo].[wms_asn_header]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_wms_asn_header_1] ON [dbo].[wms_asn_header] ([owner_id] ASC, [status] ASC);
END
GO

-- ASN 行
IF OBJECT_ID(N'[dbo].[wms_asn_line]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[wms_asn_line] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_wms_asn_line_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_wms_asn_line_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_wms_asn_line_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_wms_asn_line_deleted] DEFAULT (0),
        [asn_id] bigint NOT NULL, -- ASN id
        [line_no] int NOT NULL, -- 行号
        [sku_id] bigint NOT NULL, -- SKU id
        [qty] decimal(18,4) NOT NULL, -- 通知数量
        [uom] nvarchar(16) NOT NULL, -- 单位
        [batch_no] nvarchar(64) NOT NULL, -- 批次
        [expiry_date] datetime2(3) NULL, -- 效期
        [qty_received] decimal(18,4) NOT NULL, -- 累计实收
        [status] nvarchar(32) NOT NULL, -- Open/Partial/Completed/Cancelled
        CONSTRAINT [PK_wms_asn_line] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_wms_asn_line_1' AND object_id = OBJECT_ID(N'[dbo].[wms_asn_line]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_wms_asn_line_1] ON [dbo].[wms_asn_line] ([asn_id] ASC, [line_no] ASC) WHERE [is_deleted] = 0;
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_wms_asn_line_1' AND object_id = OBJECT_ID(N'[dbo].[wms_asn_line]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_wms_asn_line_1] ON [dbo].[wms_asn_line] ([sku_id] ASC);
END
GO

-- 收货单头
IF OBJECT_ID(N'[dbo].[wms_receipt_header]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[wms_receipt_header] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_wms_receipt_header_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_wms_receipt_header_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_wms_receipt_header_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_wms_receipt_header_deleted] DEFAULT (0),
        [receipt_no] nvarchar(32) NOT NULL, -- 收货单号
        [asn_id] bigint NOT NULL, -- ASN id
        [warehouse_id] bigint NOT NULL, -- 仓库 id
        [owner_id] bigint NOT NULL, -- 货主 id
        [received_at] datetime2(3) NOT NULL, -- 收货时间（UTC）
        [status] nvarchar(32) NOT NULL, -- Receiving/Received/Putaway/Completed/Cancelled
        [idempotency_key] nvarchar(128) NOT NULL, -- 收货动作幂等键
        CONSTRAINT [PK_wms_receipt_header] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_wms_receipt_header_1' AND object_id = OBJECT_ID(N'[dbo].[wms_receipt_header]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_wms_receipt_header_1] ON [dbo].[wms_receipt_header] ([receipt_no] ASC) WHERE [is_deleted] = 0;
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_wms_receipt_header_1' AND object_id = OBJECT_ID(N'[dbo].[wms_receipt_header]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_wms_receipt_header_1] ON [dbo].[wms_receipt_header] ([asn_id] ASC);
END
GO

-- 收货单行：实收/合格/不合格必须可校验
IF OBJECT_ID(N'[dbo].[wms_receipt_line]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[wms_receipt_line] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_wms_receipt_line_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_wms_receipt_line_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_wms_receipt_line_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_wms_receipt_line_deleted] DEFAULT (0),
        [receipt_id] bigint NOT NULL, -- 收货单 id
        [line_no] int NOT NULL, -- 收货行号，与 ASN 行号一致
        [asn_line_id] bigint NOT NULL, -- ASN 行 id
        [sku_id] bigint NOT NULL, -- SKU id
        [qty_received] decimal(18,4) NOT NULL, -- 实收数量
        [qty_accepted] decimal(18,4) NOT NULL, -- 合格数量
        [qty_rejected] decimal(18,4) NOT NULL, -- 不合格数量
        [batch_no] nvarchar(64) NOT NULL, -- 批次
        [expiry_date] datetime2(3) NULL, -- 效期
        [status] nvarchar(32) NOT NULL, -- Open/Completed
        CONSTRAINT [PK_wms_receipt_line] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_wms_receipt_line_1' AND object_id = OBJECT_ID(N'[dbo].[wms_receipt_line]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_wms_receipt_line_1] ON [dbo].[wms_receipt_line] ([receipt_id] ASC, [asn_line_id] ASC) WHERE [is_deleted] = 0;
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_wms_receipt_line_1' AND object_id = OBJECT_ID(N'[dbo].[wms_receipt_line]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_wms_receipt_line_1] ON [dbo].[wms_receipt_line] ([sku_id] ASC);
END
GO

-- 上架任务
IF OBJECT_ID(N'[dbo].[wms_putaway_task]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[wms_putaway_task] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_wms_putaway_task_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_wms_putaway_task_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_wms_putaway_task_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_wms_putaway_task_deleted] DEFAULT (0),
        [task_no] nvarchar(32) NOT NULL, -- 任务号
        [receipt_id] bigint NOT NULL, -- 收货单 id
        [warehouse_id] bigint NOT NULL, -- 仓库 id
        [assignee] nvarchar(64) NULL, -- 作业人
        [status] nvarchar(32) NOT NULL, -- Created/InProgress/Completed/Cancelled
        CONSTRAINT [PK_wms_putaway_task] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_wms_putaway_task_1' AND object_id = OBJECT_ID(N'[dbo].[wms_putaway_task]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_wms_putaway_task_1] ON [dbo].[wms_putaway_task] ([task_no] ASC) WHERE [is_deleted] = 0;
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_wms_putaway_task_1' AND object_id = OBJECT_ID(N'[dbo].[wms_putaway_task]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_wms_putaway_task_1] ON [dbo].[wms_putaway_task] ([receipt_id] ASC);
END
GO

-- 上架明细（上架后写库存流水）
IF OBJECT_ID(N'[dbo].[wms_putaway_detail]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[wms_putaway_detail] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_wms_putaway_detail_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_wms_putaway_detail_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_wms_putaway_detail_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_wms_putaway_detail_deleted] DEFAULT (0),
        [task_id] bigint NOT NULL, -- 任务 id
        [line_no] int NOT NULL, -- 收货行号
        [receipt_line_id] bigint NOT NULL, -- 收货行 id
        [location_id] bigint NOT NULL, -- 目标库位 id
        [qty] decimal(18,4) NOT NULL, -- 上架数量
        [idempotency_key] nvarchar(128) NOT NULL, -- 上架动作幂等键
        [status] nvarchar(32) NOT NULL, -- Created/Completed
        CONSTRAINT [PK_wms_putaway_detail] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_wms_putaway_detail_1' AND object_id = OBJECT_ID(N'[dbo].[wms_putaway_detail]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_wms_putaway_detail_1] ON [dbo].[wms_putaway_detail] ([idempotency_key] ASC) WHERE [is_deleted] = 0;
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_wms_putaway_detail_1' AND object_id = OBJECT_ID(N'[dbo].[wms_putaway_detail]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_wms_putaway_detail_1] ON [dbo].[wms_putaway_detail] ([task_id] ASC);
END
GO

-- 入库差异登记
IF OBJECT_ID(N'[dbo].[wms_inbound_discrepancy]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[wms_inbound_discrepancy] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_wms_inbound_discrepancy_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_wms_inbound_discrepancy_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_wms_inbound_discrepancy_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_wms_inbound_discrepancy_deleted] DEFAULT (0),
        [receipt_id] bigint NOT NULL, -- 收货单 id
        [receipt_line_id] bigint NOT NULL, -- 收货行 id
        [discrepancy_type] nvarchar(32) NOT NULL, -- SHORT/OVER/DAMAGED/WRONG_SKU
        [qty] decimal(18,4) NOT NULL, -- 差异数量
        [reason] nvarchar(255) NULL, -- 原因
        [status] nvarchar(32) NOT NULL, -- Open/Approved/Rejected/Closed
        CONSTRAINT [PK_wms_inbound_discrepancy] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_wms_inbound_discrepancy_1' AND object_id = OBJECT_ID(N'[dbo].[wms_inbound_discrepancy]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_wms_inbound_discrepancy_1] ON [dbo].[wms_inbound_discrepancy] ([receipt_id] ASC);
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_wms_inbound_discrepancy_2' AND object_id = OBJECT_ID(N'[dbo].[wms_inbound_discrepancy]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_wms_inbound_discrepancy_2] ON [dbo].[wms_inbound_discrepancy] ([status] ASC);
END
GO

-- 单据状态流转日志（所有状态变更必写）
IF OBJECT_ID(N'[dbo].[wms_document_status_log]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[wms_document_status_log] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_wms_document_status_log_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_wms_document_status_log_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_wms_document_status_log_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_wms_document_status_log_deleted] DEFAULT (0),
        [doc_type] nvarchar(32) NOT NULL, -- 单据类型
        [doc_no] nvarchar(64) NOT NULL, -- 单据编号
        [from_status] nvarchar(32) NULL, -- 原状态
        [to_status] nvarchar(32) NOT NULL, -- 新状态
        [operator] nvarchar(64) NULL, -- 操作人
        [reason] nvarchar(255) NULL, -- 原因
        [trace_id] nvarchar(64) NULL, -- 链路 id
        [occurred_at] datetime2(3) NOT NULL, -- 发生时间（UTC）
        CONSTRAINT [PK_wms_document_status_log] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_wms_document_status_log_1' AND object_id = OBJECT_ID(N'[dbo].[wms_document_status_log]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_wms_document_status_log_1] ON [dbo].[wms_document_status_log] ([doc_type] ASC, [doc_no] ASC);
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_wms_document_status_log_2' AND object_id = OBJECT_ID(N'[dbo].[wms_document_status_log]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_wms_document_status_log_2] ON [dbo].[wms_document_status_log] ([occurred_at] ASC);
END
GO
