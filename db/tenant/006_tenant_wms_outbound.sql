-- ---------------------------------------------------------------------------
-- WMS 出库：出库单、波次、拣货、包装、发货、面单（阶段 2 启用）
-- Target: EACH tenant business database
-- Executed by Shark.MigrationRunner (DbUp-style versioned scripts).
-- Naming: numbers are the version; never edit an applied script.
-- ---------------------------------------------------------------------------

-- 出库单
IF OBJECT_ID(N'[dbo].[wms_outbound_order]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[wms_outbound_order] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_wms_outbound_order_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_wms_outbound_order_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_wms_outbound_order_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_wms_outbound_order_deleted] DEFAULT (0),
        [order_no] nvarchar(32) NOT NULL, -- WMS 单号，如 OB202612090001
        [external_order_no] nvarchar(64) NOT NULL, -- 外部单号
        [warehouse_id] bigint NOT NULL, -- 仓库 id
        [owner_id] bigint NOT NULL, -- 货主 id
        [project_id] bigint NULL, -- 项目 id
        [channel] nvarchar(32) NOT NULL, -- TMALL/JD/DOUYIN/ERP/API
        [order_type] nvarchar(32) NOT NULL, -- B2C/B2B/B2B2C/RETURN/TRANSFER/VAS
        [priority] int NOT NULL, -- 优先级
        [cut_off_time] datetime2(3) NULL, -- 截单时间（UTC）
        [source_system] nvarchar(32) NOT NULL, -- OMS/ERP/MANUAL/API
        [idempotency_key] nvarchar(128) NOT NULL, -- 接入幂等键
        [receiver_name] nvarchar(64) NULL, -- 收货人
        [receiver_phone] nvarchar(32) NULL, -- 电话
        [receiver_address] nvarchar(255) NULL, -- 地址
        [status] nvarchar(32) NOT NULL, -- Accepted/OnHold/Allocated/Picking/Picked/Packed/Shipped/ShortShipped/Cancelled
        CONSTRAINT [PK_wms_outbound_order] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_wms_outbound_order_1' AND object_id = OBJECT_ID(N'[dbo].[wms_outbound_order]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_wms_outbound_order_1] ON [dbo].[wms_outbound_order] ([order_no] ASC) WHERE [is_deleted] = 0;
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_wms_outbound_order_2' AND object_id = OBJECT_ID(N'[dbo].[wms_outbound_order]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_wms_outbound_order_2] ON [dbo].[wms_outbound_order] ([warehouse_id] ASC, [external_order_no] ASC) WHERE [is_deleted] = 0;
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_wms_outbound_order_3' AND object_id = OBJECT_ID(N'[dbo].[wms_outbound_order]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_wms_outbound_order_3] ON [dbo].[wms_outbound_order] ([idempotency_key] ASC) WHERE [is_deleted] = 0;
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_wms_outbound_order_1' AND object_id = OBJECT_ID(N'[dbo].[wms_outbound_order]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_wms_outbound_order_1] ON [dbo].[wms_outbound_order] ([owner_id] ASC, [status] ASC);
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_wms_outbound_order_2' AND object_id = OBJECT_ID(N'[dbo].[wms_outbound_order]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_wms_outbound_order_2] ON [dbo].[wms_outbound_order] ([cut_off_time] ASC);
END
GO

-- 出库单行
IF OBJECT_ID(N'[dbo].[wms_outbound_order_line]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[wms_outbound_order_line] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_wms_outbound_order_line_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_wms_outbound_order_line_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_wms_outbound_order_line_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_wms_outbound_order_line_deleted] DEFAULT (0),
        [order_id] bigint NOT NULL, -- 出库单 id
        [line_no] int NOT NULL, -- 行号
        [sku_id] bigint NOT NULL, -- SKU id
        [qty_ordered] decimal(18,4) NOT NULL, -- 订购数量
        [qty_allocated] decimal(18,4) NOT NULL, -- 已分配数量
        [qty_shipped] decimal(18,4) NOT NULL, -- 已发货数量
        [uom] nvarchar(16) NOT NULL, -- 单位
        [batch_rule] nvarchar(32) NOT NULL, -- FIFO/FEFO/NONE
        [status] nvarchar(32) NOT NULL, -- Open/Partial/Allocated/Shipped/Cancelled
        CONSTRAINT [PK_wms_outbound_order_line] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_wms_outbound_order_line_1' AND object_id = OBJECT_ID(N'[dbo].[wms_outbound_order_line]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_wms_outbound_order_line_1] ON [dbo].[wms_outbound_order_line] ([order_id] ASC, [line_no] ASC) WHERE [is_deleted] = 0;
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_wms_outbound_order_line_1' AND object_id = OBJECT_ID(N'[dbo].[wms_outbound_order_line]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_wms_outbound_order_line_1] ON [dbo].[wms_outbound_order_line] ([sku_id] ASC);
END
GO

-- 波次（阶段 2）
IF OBJECT_ID(N'[dbo].[wms_wave]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[wms_wave] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_wms_wave_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_wms_wave_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_wms_wave_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_wms_wave_deleted] DEFAULT (0),
        [wave_no] nvarchar(32) NOT NULL, -- 波次号
        [warehouse_id] bigint NOT NULL, -- 仓库 id
        [plan_pick_time] datetime2(3) NULL, -- 计划拣货时间（UTC）
        [status] nvarchar(32) NOT NULL, -- Created/Released/Picked/Completed/Cancelled
        CONSTRAINT [PK_wms_wave] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_wms_wave_1' AND object_id = OBJECT_ID(N'[dbo].[wms_wave]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_wms_wave_1] ON [dbo].[wms_wave] ([wave_no] ASC) WHERE [is_deleted] = 0;
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_wms_wave_1' AND object_id = OBJECT_ID(N'[dbo].[wms_wave]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_wms_wave_1] ON [dbo].[wms_wave] ([warehouse_id] ASC, [status] ASC);
END
GO

-- 波次-订单关联
IF OBJECT_ID(N'[dbo].[wms_wave_order]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[wms_wave_order] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_wms_wave_order_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_wms_wave_order_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_wms_wave_order_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_wms_wave_order_deleted] DEFAULT (0),
        [wave_id] bigint NOT NULL, -- 波次 id
        [order_id] bigint NOT NULL, -- 出库单 id
        CONSTRAINT [PK_wms_wave_order] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_wms_wave_order_1' AND object_id = OBJECT_ID(N'[dbo].[wms_wave_order]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_wms_wave_order_1] ON [dbo].[wms_wave_order] ([wave_id] ASC, [order_id] ASC) WHERE [is_deleted] = 0;
END
GO

-- 拣货任务
IF OBJECT_ID(N'[dbo].[wms_pick_task]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[wms_pick_task] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_wms_pick_task_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_wms_pick_task_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_wms_pick_task_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_wms_pick_task_deleted] DEFAULT (0),
        [task_no] nvarchar(32) NOT NULL, -- 任务号
        [wave_id] bigint NULL, -- 波次 id
        [warehouse_id] bigint NOT NULL, -- 仓库 id
        [assignee] nvarchar(64) NULL, -- 作业人
        [status] nvarchar(32) NOT NULL, -- Created/InProgress/Completed/Cancelled
        CONSTRAINT [PK_wms_pick_task] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_wms_pick_task_1' AND object_id = OBJECT_ID(N'[dbo].[wms_pick_task]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_wms_pick_task_1] ON [dbo].[wms_pick_task] ([task_no] ASC) WHERE [is_deleted] = 0;
END
GO

-- 拣货明细
IF OBJECT_ID(N'[dbo].[wms_pick_detail]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[wms_pick_detail] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_wms_pick_detail_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_wms_pick_detail_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_wms_pick_detail_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_wms_pick_detail_deleted] DEFAULT (0),
        [task_id] bigint NOT NULL, -- 任务 id
        [order_line_id] bigint NOT NULL, -- 出库行 id
        [sku_id] bigint NOT NULL, -- SKU id
        [batch_no] nvarchar(64) NOT NULL, -- 批次
        [location_id] bigint NOT NULL, -- 库位 id
        [qty] decimal(18,4) NOT NULL, -- 数量
        [status] nvarchar(32) NOT NULL, -- Pending/Picked/Short
        CONSTRAINT [PK_wms_pick_detail] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_wms_pick_detail_1' AND object_id = OBJECT_ID(N'[dbo].[wms_pick_detail]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_wms_pick_detail_1] ON [dbo].[wms_pick_detail] ([task_id] ASC);
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_wms_pick_detail_2' AND object_id = OBJECT_ID(N'[dbo].[wms_pick_detail]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_wms_pick_detail_2] ON [dbo].[wms_pick_detail] ([order_line_id] ASC);
END
GO

-- 包装单
IF OBJECT_ID(N'[dbo].[wms_pack_order]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[wms_pack_order] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_wms_pack_order_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_wms_pack_order_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_wms_pack_order_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_wms_pack_order_deleted] DEFAULT (0),
        [pack_no] nvarchar(32) NOT NULL, -- 包装单号
        [order_id] bigint NOT NULL, -- 出库单 id
        [status] nvarchar(32) NOT NULL, -- Created/Completed/Cancelled
        CONSTRAINT [PK_wms_pack_order] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_wms_pack_order_1' AND object_id = OBJECT_ID(N'[dbo].[wms_pack_order]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_wms_pack_order_1] ON [dbo].[wms_pack_order] ([pack_no] ASC) WHERE [is_deleted] = 0;
END
GO

-- 包裹
IF OBJECT_ID(N'[dbo].[wms_package]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[wms_package] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_wms_package_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_wms_package_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_wms_package_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_wms_package_deleted] DEFAULT (0),
        [package_no] nvarchar(32) NOT NULL, -- 包裹号
        [pack_id] bigint NOT NULL, -- 包装单 id
        [weight] decimal(18,4) NULL, -- 重量
        [volume] decimal(18,4) NULL, -- 体积
        [carrier_id] bigint NULL, -- 承运商 id
        [tracking_no] nvarchar(64) NULL, -- 运单号
        [status] nvarchar(32) NOT NULL, -- Created/Shipped
        CONSTRAINT [PK_wms_package] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_wms_package_1' AND object_id = OBJECT_ID(N'[dbo].[wms_package]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_wms_package_1] ON [dbo].[wms_package] ([package_no] ASC) WHERE [is_deleted] = 0;
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_wms_package_1' AND object_id = OBJECT_ID(N'[dbo].[wms_package]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_wms_package_1] ON [dbo].[wms_package] ([tracking_no] ASC);
END
GO

-- 包裹明细
IF OBJECT_ID(N'[dbo].[wms_package_line]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[wms_package_line] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_wms_package_line_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_wms_package_line_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_wms_package_line_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_wms_package_line_deleted] DEFAULT (0),
        [package_id] bigint NOT NULL, -- 包裹 id
        [order_line_id] bigint NOT NULL, -- 出库行 id
        [qty] decimal(18,4) NOT NULL, -- 数量
        CONSTRAINT [PK_wms_package_line] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_wms_package_line_1' AND object_id = OBJECT_ID(N'[dbo].[wms_package_line]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_wms_package_line_1] ON [dbo].[wms_package_line] ([package_id] ASC, [order_line_id] ASC) WHERE [is_deleted] = 0;
END
GO

-- 发货单
IF OBJECT_ID(N'[dbo].[wms_shipment]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[wms_shipment] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_wms_shipment_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_wms_shipment_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_wms_shipment_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_wms_shipment_deleted] DEFAULT (0),
        [shipment_no] nvarchar(32) NOT NULL, -- 发货单号
        [warehouse_id] bigint NOT NULL, -- 仓库 id
        [owner_id] bigint NOT NULL, -- 货主 id
        [carrier_id] bigint NULL, -- 承运商 id
        [tracking_no] nvarchar(64) NULL, -- 运单号
        [shipped_at] datetime2(3) NULL, -- 发货时间（UTC）
        [status] nvarchar(32) NOT NULL, -- Created/Shipped/Cancelled
        CONSTRAINT [PK_wms_shipment] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_wms_shipment_1' AND object_id = OBJECT_ID(N'[dbo].[wms_shipment]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_wms_shipment_1] ON [dbo].[wms_shipment] ([shipment_no] ASC) WHERE [is_deleted] = 0;
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_wms_shipment_1' AND object_id = OBJECT_ID(N'[dbo].[wms_shipment]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_wms_shipment_1] ON [dbo].[wms_shipment] ([owner_id] ASC, [shipped_at] ASC);
END
GO

-- 发货明细
IF OBJECT_ID(N'[dbo].[wms_shipment_line]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[wms_shipment_line] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_wms_shipment_line_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_wms_shipment_line_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_wms_shipment_line_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_wms_shipment_line_deleted] DEFAULT (0),
        [shipment_id] bigint NOT NULL, -- 发货单 id
        [order_line_id] bigint NOT NULL, -- 出库行 id
        [qty] decimal(18,4) NOT NULL, -- 数量
        CONSTRAINT [PK_wms_shipment_line] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_wms_shipment_line_1' AND object_id = OBJECT_ID(N'[dbo].[wms_shipment_line]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_wms_shipment_line_1] ON [dbo].[wms_shipment_line] ([shipment_id] ASC, [order_line_id] ASC) WHERE [is_deleted] = 0;
END
GO

-- 承运商面单
IF OBJECT_ID(N'[dbo].[wms_ship_label]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[wms_ship_label] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_wms_ship_label_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_wms_ship_label_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_wms_ship_label_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_wms_ship_label_deleted] DEFAULT (0),
        [shipment_id] bigint NOT NULL, -- 发货单 id
        [package_id] bigint NOT NULL, -- 包裹 id
        [label_type] nvarchar(32) NOT NULL, -- PDF/IMAGE/ZPL
        [label_url] nvarchar(255) NULL, -- 面单地址
        [tracking_no] nvarchar(64) NULL, -- 运单号
        [status] nvarchar(32) NOT NULL, -- Generated/Failed
        CONSTRAINT [PK_wms_ship_label] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_wms_ship_label_1' AND object_id = OBJECT_ID(N'[dbo].[wms_ship_label]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_wms_ship_label_1] ON [dbo].[wms_ship_label] ([shipment_id] ASC);
END
GO
