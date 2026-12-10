-- ---------------------------------------------------------------------------
-- 租户业务库：仓库/库区/库位/月台/货主/项目/SKU/条码/承运商
-- Target: EACH tenant business database
-- Executed by Shark.MigrationRunner (DbUp-style versioned scripts).
-- Naming: numbers are the version; never edit an applied script.
-- ---------------------------------------------------------------------------

-- 仓库
IF OBJECT_ID(N'[dbo].[plt_warehouse]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[plt_warehouse] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_plt_warehouse_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_plt_warehouse_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_plt_warehouse_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_plt_warehouse_deleted] DEFAULT (0),
        [warehouse_code] nvarchar(32) NOT NULL, -- 仓库编码
        [warehouse_name] nvarchar(128) NOT NULL, -- 仓库名称
        [timezone] nvarchar(64) NOT NULL, -- IANA 时区，如 Asia/Shanghai
        [cut_off_time] nvarchar(16) NOT NULL, -- 截单时间 HH:mm
        [address] nvarchar(255) NULL, -- 地址
        [status] nvarchar(32) NOT NULL, -- Active/Disabled
        CONSTRAINT [PK_plt_warehouse] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_plt_warehouse_1' AND object_id = OBJECT_ID(N'[dbo].[plt_warehouse]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_plt_warehouse_1] ON [dbo].[plt_warehouse] ([warehouse_code] ASC) WHERE [is_deleted] = 0;
END
GO

-- 库区
IF OBJECT_ID(N'[dbo].[plt_zone]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[plt_zone] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_plt_zone_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_plt_zone_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_plt_zone_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_plt_zone_deleted] DEFAULT (0),
        [warehouse_id] bigint NOT NULL, -- 仓库 id
        [zone_code] nvarchar(32) NOT NULL, -- 库区编码
        [zone_name] nvarchar(128) NOT NULL, -- 库区名称
        [zone_type] nvarchar(32) NOT NULL, -- Storage/Staging/Returns/Damage
        [status] nvarchar(32) NOT NULL, -- Active/Disabled
        CONSTRAINT [PK_plt_zone] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_plt_zone_1' AND object_id = OBJECT_ID(N'[dbo].[plt_zone]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_plt_zone_1] ON [dbo].[plt_zone] ([warehouse_id] ASC, [zone_code] ASC) WHERE [is_deleted] = 0;
END
GO

-- 库位
IF OBJECT_ID(N'[dbo].[plt_location]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[plt_location] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_plt_location_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_plt_location_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_plt_location_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_plt_location_deleted] DEFAULT (0),
        [warehouse_id] bigint NOT NULL, -- 仓库 id
        [zone_id] bigint NOT NULL, -- 库区 id
        [location_code] nvarchar(64) NOT NULL, -- 库位编码
        [location_type] nvarchar(32) NOT NULL, -- Shelf/Pallet/Staging/Dock
        [capacity] decimal(18,4) NULL, -- 容量
        [is_locked] bit NOT NULL, -- 是否锁定
        [status] nvarchar(32) NOT NULL, -- Active/Disabled
        CONSTRAINT [PK_plt_location] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_plt_location_1' AND object_id = OBJECT_ID(N'[dbo].[plt_location]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_plt_location_1] ON [dbo].[plt_location] ([warehouse_id] ASC, [location_code] ASC) WHERE [is_deleted] = 0;
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_plt_location_1' AND object_id = OBJECT_ID(N'[dbo].[plt_location]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_plt_location_1] ON [dbo].[plt_location] ([zone_id] ASC);
END
GO

-- 月台
IF OBJECT_ID(N'[dbo].[plt_dock]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[plt_dock] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_plt_dock_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_plt_dock_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_plt_dock_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_plt_dock_deleted] DEFAULT (0),
        [warehouse_id] bigint NOT NULL, -- 仓库 id
        [dock_code] nvarchar(32) NOT NULL, -- 月台编码
        [dock_type] nvarchar(32) NOT NULL, -- Inbound/Outbound/Both
        [status] nvarchar(32) NOT NULL, -- Active/Disabled
        CONSTRAINT [PK_plt_dock] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_plt_dock_1' AND object_id = OBJECT_ID(N'[dbo].[plt_dock]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_plt_dock_1] ON [dbo].[plt_dock] ([warehouse_id] ASC, [dock_code] ASC) WHERE [is_deleted] = 0;
END
GO

-- 货主（库存所有权与计费主体）
IF OBJECT_ID(N'[dbo].[plt_owner]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[plt_owner] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_plt_owner_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_plt_owner_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_plt_owner_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_plt_owner_deleted] DEFAULT (0),
        [owner_code] nvarchar(32) NOT NULL, -- 货主编码
        [owner_name] nvarchar(128) NOT NULL, -- 货主名称
        [contact] nvarchar(255) NULL, -- 联系方式
        [status] nvarchar(32) NOT NULL, -- Active/Disabled
        CONSTRAINT [PK_plt_owner] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_plt_owner_1' AND object_id = OBJECT_ID(N'[dbo].[plt_owner]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_plt_owner_1] ON [dbo].[plt_owner] ([owner_code] ASC) WHERE [is_deleted] = 0;
END
GO

-- 货主下的运营/计费项目（电商项目）
IF OBJECT_ID(N'[dbo].[plt_project]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[plt_project] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_plt_project_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_plt_project_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_plt_project_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_plt_project_deleted] DEFAULT (0),
        [owner_id] bigint NOT NULL, -- 货主 id
        [project_code] nvarchar(64) NOT NULL, -- 项目编码
        [project_name] nvarchar(128) NOT NULL, -- 项目名称
        [channel] nvarchar(32) NOT NULL, -- TMALL/JD/DOUYIN/ERP/API
        [status] nvarchar(32) NOT NULL, -- Active/Disabled
        CONSTRAINT [PK_plt_project] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_plt_project_1' AND object_id = OBJECT_ID(N'[dbo].[plt_project]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_plt_project_1] ON [dbo].[plt_project] ([owner_id] ASC, [project_code] ASC) WHERE [is_deleted] = 0;
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_plt_project_1' AND object_id = OBJECT_ID(N'[dbo].[plt_project]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_plt_project_1] ON [dbo].[plt_project] ([channel] ASC);
END
GO

-- SKU（按货主隔离）
IF OBJECT_ID(N'[dbo].[plt_sku]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[plt_sku] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_plt_sku_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_plt_sku_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_plt_sku_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_plt_sku_deleted] DEFAULT (0),
        [owner_id] bigint NOT NULL, -- 货主 id
        [sku_code] nvarchar(64) NOT NULL, -- SKU 编码
        [sku_name] nvarchar(128) NOT NULL, -- 品名
        [uom] nvarchar(16) NOT NULL, -- 基本单位
        [shelf_life_days] int NULL, -- 保质期天数
        [batch_rule] nvarchar(32) NOT NULL, -- NONE/FIFO/FEFO
        [serial_rule] nvarchar(32) NOT NULL, -- NONE/OPTIONAL/REQUIRED
        [status] nvarchar(32) NOT NULL, -- Active/Disabled
        CONSTRAINT [PK_plt_sku] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_plt_sku_1' AND object_id = OBJECT_ID(N'[dbo].[plt_sku]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_plt_sku_1] ON [dbo].[plt_sku] ([owner_id] ASC, [sku_code] ASC) WHERE [is_deleted] = 0;
END
GO

-- SKU 条码（多对一）
IF OBJECT_ID(N'[dbo].[plt_sku_barcode]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[plt_sku_barcode] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_plt_sku_barcode_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_plt_sku_barcode_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_plt_sku_barcode_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_plt_sku_barcode_deleted] DEFAULT (0),
        [sku_id] bigint NOT NULL, -- SKU id
        [barcode] nvarchar(128) NOT NULL, -- 条码
        [barcode_type] nvarchar(32) NOT NULL, -- EAN13/CODE128/CUSTOM
        [is_default] bit NOT NULL, -- 是否默认条码
        CONSTRAINT [PK_plt_sku_barcode] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_plt_sku_barcode_1' AND object_id = OBJECT_ID(N'[dbo].[plt_sku_barcode]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_plt_sku_barcode_1] ON [dbo].[plt_sku_barcode] ([barcode] ASC) WHERE [is_deleted] = 0;
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_plt_sku_barcode_1' AND object_id = OBJECT_ID(N'[dbo].[plt_sku_barcode]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_plt_sku_barcode_1] ON [dbo].[plt_sku_barcode] ([sku_id] ASC);
END
GO

-- 货主-仓库绑定（同仓多货主）
IF OBJECT_ID(N'[dbo].[plt_owner_warehouse]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[plt_owner_warehouse] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_plt_owner_warehouse_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_plt_owner_warehouse_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_plt_owner_warehouse_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_plt_owner_warehouse_deleted] DEFAULT (0),
        [owner_id] bigint NOT NULL, -- 货主 id
        [warehouse_id] bigint NOT NULL, -- 仓库 id
        [status] nvarchar(32) NOT NULL, -- Active/Disabled
        CONSTRAINT [PK_plt_owner_warehouse] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_plt_owner_warehouse_1' AND object_id = OBJECT_ID(N'[dbo].[plt_owner_warehouse]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_plt_owner_warehouse_1] ON [dbo].[plt_owner_warehouse] ([owner_id] ASC, [warehouse_id] ASC) WHERE [is_deleted] = 0;
END
GO

-- 承运商
IF OBJECT_ID(N'[dbo].[plt_carrier]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[plt_carrier] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_plt_carrier_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_plt_carrier_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_plt_carrier_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_plt_carrier_deleted] DEFAULT (0),
        [carrier_code] nvarchar(32) NOT NULL, -- 承运商编码
        [carrier_name] nvarchar(128) NOT NULL, -- 承运商名称
        [interface_type] nvarchar(32) NOT NULL, -- NONE/API/MANUAL
        [status] nvarchar(32) NOT NULL, -- Active/Disabled
        CONSTRAINT [PK_plt_carrier] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ux_plt_carrier_1' AND object_id = OBJECT_ID(N'[dbo].[plt_carrier]'))
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX [ux_plt_carrier_1] ON [dbo].[plt_carrier] ([carrier_code] ASC) WHERE [is_deleted] = 0;
END
GO

-- 计费事件（阶段 3 出账单，先占位）
IF OBJECT_ID(N'[dbo].[plt_billable_event]', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[plt_billable_event] (
        [id] bigint NOT NULL,
        [create_time] datetime2(3) NOT NULL CONSTRAINT [DF_plt_billable_event_create_time] DEFAULT (SYSUTCDATETIME()),
        [create_by] nvarchar(64) NOT NULL CONSTRAINT [DF_plt_billable_event_create_by] DEFAULT (''),
        [modify_time] datetime2(3) NULL,
        [modify_by] nvarchar(64) NULL,
        [version] bigint NOT NULL CONSTRAINT [DF_plt_billable_event_version] DEFAULT (0),
        [is_deleted] bit NOT NULL CONSTRAINT [DF_plt_billable_event_deleted] DEFAULT (0),
        [owner_id] bigint NOT NULL, -- 货主 id
        [project_id] bigint NULL, -- 项目 id
        [event_type] nvarchar(64) NOT NULL, -- Storage/Inbound/Outbound/VAS
        [ref_doc_type] nvarchar(32) NOT NULL, -- 来源单据类型
        [ref_doc_no] nvarchar(64) NOT NULL, -- 来源单号
        [quantity] decimal(18,4) NULL, -- 数量
        [occurred_at] datetime2(3) NOT NULL, -- 发生时间（UTC）
        CONSTRAINT [PK_plt_billable_event] PRIMARY KEY CLUSTERED ([id] ASC)
    );
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_plt_billable_event_1' AND object_id = OBJECT_ID(N'[dbo].[plt_billable_event]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_plt_billable_event_1] ON [dbo].[plt_billable_event] ([owner_id] ASC, [occurred_at] ASC);
END
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_plt_billable_event_2' AND object_id = OBJECT_ID(N'[dbo].[plt_billable_event]'))
BEGIN
    CREATE NONCLUSTERED INDEX [ix_plt_billable_event_2] ON [dbo].[plt_billable_event] ([ref_doc_type] ASC, [ref_doc_no] ASC);
END
GO
