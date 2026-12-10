-- ---------------------------------------------------------------------------
-- WMS 库存：流水（只追加）、快照、占用、批次、序列号、调整单
-- Target: EACH tenant business database
-- Executed by Shark.MigrationRunner (DbUp-style versioned scripts).
-- Naming: numbers are the version; never edit an applied script.
-- ---------------------------------------------------------------------------

-- 库存流水：只追加，不更新不删除
IF OBJECT_ID(N'[dbo].[wms_stock_txn]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[wms_stock_txn] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_wms_stock_txn_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_wms_stock_txn_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_wms_stock_txn_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_wms_stock_txn_deleted] DEFAULT (0),
        [txn_no] nvarchar(32) NOT NULL, -- 流水号
        [txn_type] nvarchar(32) NOT NULL, -- InboundReceipt/Putaway/OutboundShip/ReturnIn/Adjustment/TransferIn/TransferOut/CountGain/CountLoss
        [warehouse_id] bigint NOT NULL, -- 仓库 id
        [owner_id] bigint NOT NULL, -- 货主 id
        [sku_id] bigint NOT NULL, -- SKU id
        [batch_no] nvarchar(64) NOT NULL, -- 批次；非批次商品为空串
        [location_id] bigint NOT NULL, -- 库位 id
        [qty_delta] decimal(18,4) NOT NULL, -- 正数入库，负数出库
        [uom] nvarchar(16) NOT NULL, -- 单位
        [ref_doc_type] nvarchar(32) NULL, -- 来源单据类型
        [ref_doc_no] nvarchar(64) NULL, -- 来源单号
        [ref_line_no] int NULL, -- 来源行号
        [idempotency_key] nvarchar(128) NOT NULL, -- 唯一索引，防重复记账
        [occurred_at] datetime2(3) NOT NULL, -- 业务发生时间（UTC）
        CONSTRAINT [PK_wms_stock_txn] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_wms_stock_txn_1' AND object_id = OBJECT_ID(N'[dbo].[wms_stock_txn]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_wms_stock_txn_1] ON [dbo].[wms_stock_txn] ([txn_no] ASC) WHERE [is_deleted] = 0;
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_wms_stock_txn_2' AND object_id = OBJECT_ID(N'[dbo].[wms_stock_txn]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_wms_stock_txn_2] ON [dbo].[wms_stock_txn] ([idempotency_key] ASC) WHERE [is_deleted] = 0;
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_wms_stock_txn_1' AND object_id = OBJECT_ID(N'[dbo].[wms_stock_txn]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_wms_stock_txn_1] ON [dbo].[wms_stock_txn] ([warehouse_id] ASC, [owner_id] ASC, [sku_id] ASC);
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_wms_stock_txn_2' AND object_id = OBJECT_ID(N'[dbo].[wms_stock_txn]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_wms_stock_txn_2] ON [dbo].[wms_stock_txn] ([occurred_at] ASC);
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_wms_stock_txn_3' AND object_id = OBJECT_ID(N'[dbo].[wms_stock_txn]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_wms_stock_txn_3] ON [dbo].[wms_stock_txn] ([ref_doc_type] ASC, [ref_doc_no] ASC);
END
GO

-- 库存快照（投影，可由流水重算）；available 不落库
IF OBJECT_ID(N'[dbo].[wms_stock_snapshot]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[wms_stock_snapshot] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_wms_stock_snapshot_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_wms_stock_snapshot_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_wms_stock_snapshot_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_wms_stock_snapshot_deleted] DEFAULT (0),
        [warehouse_id] bigint NOT NULL, -- 仓库 id
        [owner_id] bigint NOT NULL, -- 货主 id
        [sku_id] bigint NOT NULL, -- SKU id
        [batch_no] nvarchar(64) NOT NULL, -- 批次
        [location_id] bigint NOT NULL, -- 库位 id
        [on_hand] decimal(18,4) NOT NULL, -- 实物在库
        [allocated] decimal(18,4) NOT NULL, -- 已分配未发货
        [locked] decimal(18,4) NOT NULL, -- 质检/冻结锁定
        [in_transit] decimal(18,4) NOT NULL, -- 在途
        CONSTRAINT [PK_wms_stock_snapshot] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_wms_stock_snapshot_1' AND object_id = OBJECT_ID(N'[dbo].[wms_stock_snapshot]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_wms_stock_snapshot_1] ON [dbo].[wms_stock_snapshot] ([warehouse_id] ASC, [owner_id] ASC, [sku_id] ASC, [batch_no] ASC, [location_id] ASC) WHERE [is_deleted] = 0;
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_wms_stock_snapshot_1' AND object_id = OBJECT_ID(N'[dbo].[wms_stock_snapshot]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_wms_stock_snapshot_1] ON [dbo].[wms_stock_snapshot] ([warehouse_id] ASC, [owner_id] ASC, [sku_id] ASC);
END
GO

-- 库存占用（分配不动物理库存）
IF OBJECT_ID(N'[dbo].[wms_stock_allocation]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[wms_stock_allocation] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_wms_stock_allocation_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_wms_stock_allocation_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_wms_stock_allocation_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_wms_stock_allocation_deleted] DEFAULT (0),
        [outbound_line_id] bigint NOT NULL, -- 出库行 id
        [warehouse_id] bigint NOT NULL, -- 仓库 id
        [owner_id] bigint NOT NULL, -- 货主 id
        [sku_id] bigint NOT NULL, -- SKU id
        [batch_no] nvarchar(64) NOT NULL, -- 批次
        [location_id] bigint NOT NULL, -- 库位 id
        [qty] decimal(18,4) NOT NULL, -- 占用数量
        [status] nvarchar(32) NOT NULL, -- Active/Released/Consumed
        CONSTRAINT [PK_wms_stock_allocation] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_wms_stock_allocation_1' AND object_id = OBJECT_ID(N'[dbo].[wms_stock_allocation]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_wms_stock_allocation_1] ON [dbo].[wms_stock_allocation] ([outbound_line_id] ASC);
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_wms_stock_allocation_2' AND object_id = OBJECT_ID(N'[dbo].[wms_stock_allocation]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_wms_stock_allocation_2] ON [dbo].[wms_stock_allocation] ([warehouse_id] ASC, [owner_id] ASC, [sku_id] ASC);
END
GO

-- 批次主档
IF OBJECT_ID(N'[dbo].[wms_batch]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[wms_batch] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_wms_batch_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_wms_batch_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_wms_batch_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_wms_batch_deleted] DEFAULT (0),
        [owner_id] bigint NOT NULL, -- 货主 id
        [sku_id] bigint NOT NULL, -- SKU id
        [batch_no] nvarchar(64) NOT NULL, -- 批次号
        [production_date] datetime2(3) NULL, -- 生产日期
        [expiry_date] datetime2(3) NULL, -- 效期
        [status] nvarchar(32) NOT NULL, -- Active/Expired/Closed
        CONSTRAINT [PK_wms_batch] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_wms_batch_1' AND object_id = OBJECT_ID(N'[dbo].[wms_batch]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_wms_batch_1] ON [dbo].[wms_batch] ([owner_id] ASC, [sku_id] ASC, [batch_no] ASC) WHERE [is_deleted] = 0;
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_wms_batch_1' AND object_id = OBJECT_ID(N'[dbo].[wms_batch]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_wms_batch_1] ON [dbo].[wms_batch] ([expiry_date] ASC);
END
GO

-- 序列号
IF OBJECT_ID(N'[dbo].[wms_serial]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[wms_serial] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_wms_serial_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_wms_serial_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_wms_serial_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_wms_serial_deleted] DEFAULT (0),
        [owner_id] bigint NOT NULL, -- 货主 id
        [sku_id] bigint NOT NULL, -- SKU id
        [serial_no] nvarchar(128) NOT NULL, -- 序列号
        [batch_no] nvarchar(64) NOT NULL, -- 批次
        [location_id] bigint NULL, -- 库位 id
        [status] nvarchar(32) NOT NULL, -- InStock/Shipped/Scrapped
        CONSTRAINT [PK_wms_serial] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_wms_serial_1' AND object_id = OBJECT_ID(N'[dbo].[wms_serial]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_wms_serial_1] ON [dbo].[wms_serial] ([owner_id] ASC, [sku_id] ASC, [serial_no] ASC) WHERE [is_deleted] = 0;
END
GO

-- 库存调整单（必须审批后才能写 Adjustment 流水）
IF OBJECT_ID(N'[dbo].[wms_stock_adjustment]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[wms_stock_adjustment] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_wms_stock_adjustment_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_wms_stock_adjustment_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_wms_stock_adjustment_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_wms_stock_adjustment_deleted] DEFAULT (0),
        [adjustment_no] nvarchar(32) NOT NULL, -- 调整单号
        [warehouse_id] bigint NOT NULL, -- 仓库 id
        [owner_id] bigint NOT NULL, -- 货主 id
        [sku_id] bigint NOT NULL, -- SKU id
        [location_id] bigint NOT NULL, -- 库位 id
        [qty_delta] decimal(18,4) NOT NULL, -- 调整量
        [reason] nvarchar(255) NOT NULL, -- 原因
        [approval_status] nvarchar(32) NOT NULL, -- Pending/Approved/Rejected
        [approved_by] nvarchar(64) NULL, -- 审批人
        [approved_at] datetime2(3) NULL, -- 审批时间（UTC）
        [status] nvarchar(32) NOT NULL, -- Draft/Applied/Cancelled
        CONSTRAINT [PK_wms_stock_adjustment] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_wms_stock_adjustment_1' AND object_id = OBJECT_ID(N'[dbo].[wms_stock_adjustment]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_wms_stock_adjustment_1] ON [dbo].[wms_stock_adjustment] ([adjustment_no] ASC) WHERE [is_deleted] = 0;
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_wms_stock_adjustment_1' AND object_id = OBJECT_ID(N'[dbo].[wms_stock_adjustment]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_wms_stock_adjustment_1] ON [dbo].[wms_stock_adjustment] ([approval_status] ASC);
END
GO
