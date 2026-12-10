# 3PL 物流平台（WMS 起步）落地方案 v1

> 本文是上一轮可行性分析的下一版落地产物，基于三条已确认前提：
> 1. 目标客户是 3PL，需要支持 3PL 承接电商项目；
> 2. 每一家 3PL 使用独立数据库（DB-per-tenant）；
> 3. 暂不支持 PDA 离线模式，PDA 按在线作业设计。
>
> 现有工程 `Shark.Admin` 作为技术底座保留，但物流业务模型全部重建。本文中的表名、接口、事件均为建议标准，编码前需评审确认。

---

## 1. 前提确认与架构影响

### 1.1 三条前提的业务含义

| 前提 | 业务含义 | 架构结论 |
|---|---|---|
| 3PL，且承接电商项目 | 一个 3PL 下有多个货主（品牌方），每个货主可能有多个电商项目；同一仓库多货主共存 | 货主（Owner）和项目（Project）是业务维度，不是租户维度 |
| 每家 3PL 独立数据库 | 客户私有化/独立部署诉求强，数据物理隔离 | 一个 3PL = 一个租户 = 一套业务库；控制库统一管理租户与连接 |
| 不做 PDA 离线 | 现场网络可用，PDA 在线调用 | 不做本地队列/冲突合并，但仍必须做接口幂等、重试和断网提示 |

**关键结论：不要按货主或项目分库。** 租户 = 3PL 公司；货主、项目、仓库、渠道都是租户库内的业务数据。否则一个 3PL 接 20 个品牌就要维护 20 套库，运维和报表都会失控。

### 1.2 对现有代码的处置决定

| 现有资产 | 处置 | 原因 |
|---|---|---|
| 7 个项目分层（WebAPI/Service/IService/Repository/Model/Common/Extension） | 保留，按模块重新组织 | 分层可复用，避免大爆炸重构 |
| SqlSugar + Autofac + AutoMapper + Redis + JWT | 保留 | 技术栈可行，团队已熟悉 |
| `SysTenant` + `MultiTenantAttribute` + `TenantTypeEnum.Db` | 改造为“控制库 + 连接路由” | 现有实现依赖 `App.User`，而 `IUser` 没有实现，实际不生效 |
| `RepositorySetting` 的租户/软删除过滤器 | 重写后再启用 | 当前扫描命名空间写错，且从未调用 |
| `MyCustomSplitTableService` 按中文城市名分表 | 废弃 | 生产不可用；改为按仓库编码路由，且优先不分表 |
| `DbSeed` 运行时 CodeFirst 建表 | 仅保留在开发环境 | 商用必须版本化迁移，否则客户现场无法升级 |
| `TranAOP` 的 `Task.WaitAll` 事务 | 重写为异步事务 | 阻塞 + 单例 `SqlSugarScope`，并发下有事务串扰和死锁风险 |
| MD5 密码、硬编码 JWT 密钥、空 `PermissionHandler` | 替换 | 商用安全基线不达标 |
| `OmsOrderHeader` / `WmsIssueOrderHead` 演示实体 | 删除或重建 | 只有 1~2 个字段，没有业务价值 |
| Blog.Core 残留种子数据 | 清理 | `BlogArticle/Topic/Department/Modules` 等与物流域无关 |

### 1.3 DB-per-tenant 设计

#### 1.3.1 两类数据库

**控制库（每个部署环境 1 个）**

| 表 | 用途 |
|---|---|
| `plt_tenant` | 租户（3PL 公司）注册：编码、名称、状态、版本 |
| `plt_tenant_database` | 租户业务库连接：数据库类型、加密后的连接串、库名、状态 |
| `plt_tenant_feature` | 租户功能开关：WMS/OMS/TMS、计费、EDI 等 |
| `plt_platform_user` | 平台运维账号，不进入租户业务库 |
| `plt_tenant_provision_log` | 租户开通/升级/备份记录 |

**租户业务库（每家 3PL 1 个）**

- 所有 WMS/OMS/TMS 业务表
- 租户内的用户、角色、权限、字典、审计日志
- `schema_migration`：记录本库已执行的迁移脚本

#### 1.3.2 租户解析链

```
请求
  → 认证（用户 JWT / 服务端 API Key）
  → 解析 tenant_code
      1) 用户 JWT 的 tenant_code 声明
      2) 服务端调用凭据绑定的 tenant_code
      3) 子域名 {tenant}.api.example.com（可选）
  → TenantContext（Scoped）
  → ITenantDbProvider 取连接配置
  → 创建本请求的 ISqlSugarClient（Scoped）
  → 业务执行
```

硬规则：

- **禁止**从请求体接收 `tenantId` 后直接切库，防止越权。
- `X-Tenant-Code` 只允许服务端到服务端使用，且必须与 API Key 绑定关系一致。
- 连接串必须加密存储（ASP.NET Data Protection 或 KMS），日志中禁止输出。
- 平台管理员跨租户操作走独立入口和独立审计，不复用租户业务接口。

#### 1.3.3 连接与事务

- `ISqlSugarClient` 改为 **Scoped**，按请求创建，不再使用全局单例 `SqlSugarScope`。
- 事务使用 `UseTranAsync` 或请求级 UnitOfWork，禁止在 AOP 中同步阻塞异步方法。
- 跨租户不存在分布式事务；平台侧统计走异步汇总，不做跨库 Join。

#### 1.3.4 迁移、备份、升级

- 迁移脚本分两套：`db/control`、`db/tenant`。
- `Shark.MigrationRunner` 遍历所有启用租户，逐库执行未应用的脚本，并写入 `schema_migration`。
- 每个租户库独立备份；上线前做“备份→升级→校验→回滚”演练。
- 版本策略：所有租户库结构版本必须可查询；禁止某家客户长期停留在旧结构。

### 1.4 3PL + 电商项目的业务影响

| 维度 | 设计决定 |
|---|---|
| 货主 | `owner` 是库存所有权和计费主体；所有库存、单据必须带 `owner_id` |
| 项目 | `project` 是货主下的运营/计费维度，用于区分不同电商项目；订单和计费事件带 `project_id` |
| 渠道 | `channel` 记录天猫、京东、抖音、ERP、API 等来源，用于履约规则和报表 |
| 订单类型 | `B2C`、`B2B`、`B2B2C`、`RETURN`、`TRANSFER`、`VAS` |
| 库存维度 | 租户库内：仓库 + 货主 + SKU + 批次 + 库位 + 库存状态 |
| 多货主 | 同仓多货主，权限必须支持“用户只能看指定货主” |
| 电商履约 | 截单时间、波次、批量拣货、包装、承运商面单、退货入库 |
| 计费 | 按货主/项目记录仓储、入库、出库、VAS 计费事件，后续出账单 |
| 承运商 | 电商小包直连承运商；TMS 负责干支线/落地配，两者不混为一谈 |

### 1.5 架构决策记录（ADR）

| 编号 | 决策 | 说明 |
|---|---|---|
| ADR-001 | 一个 3PL 一个业务库 | 满足私有化与物理隔离，不按货主/项目分库 |
| ADR-002 | 先模块化单体，后按需拆分 | 同一进程内模块边界清晰，避免早期微服务运维成本 |
| ADR-003 | 保留 SqlSugar，引入 DbUp 迁移 | 不重写 ORM；用版本化 SQL 替代运行时建表 |
| ADR-004 | 集成采用“同步 API + 异步事件 + Outbox” | 保证最终一致，支持失败重试与对账 |
| ADR-005 | PDA 仅在线 | 不做离线队列，但接口必须幂等、可重试 |
| ADR-006 | 货主/项目是业务维度，不是租户 | 避免租户爆炸和跨库报表困难 |

---

## 2. 模块与项目骨架

### 2.1 目标解决方案结构

不重命名现有项目，先并行新增；等模块边界稳定后再统一改名，避免一次性大重构。

```
Shark.Admin.sln
├─ src/
│  ├─ Shark.SharedKernel/                 # 无业务依赖的共享内核
│  ├─ Shark.Platform.Domain/              # 租户、身份、权限、主数据、字典
│  ├─ Shark.Platform.Application/
│  ├─ Shark.Platform.Infrastructure/      # 控制库、连接路由、加密、迁移
│  ├─ Shark.Platform.Api/
│  ├─ Modules/
│  │  ├─ Wms/
│  │  │  ├─ Shark.Wms.Domain/             # 入库、库存、出库、盘点、任务
│  │  │  ├─ Shark.Wms.Application/
│  │  │  ├─ Shark.Wms.Infrastructure/
│  │  │  └─ Shark.Wms.Api/
│  │  ├─ Oms/
│  │  │  ├─ Shark.Oms.Domain/
│  │  │  ├─ Shark.Oms.Application/
│  │  │  ├─ Shark.Oms.Infrastructure/
│  │  │  └─ Shark.Oms.Api/
│  │  └─ Tms/
│  │     ├─ Shark.Tms.Domain/
│  │     ├─ Shark.Tms.Application/
│  │     ├─ Shark.Tms.Infrastructure/
│  │     └─ Shark.Tms.Api/
│  ├─ Hosts/
│  │  └─ Shark.Host/                      # 单体宿主，组合各模块
│  └─ Jobs/
│     ├─ Shark.MigrationRunner/           # 租户库迁移
│     ├─ Shark.OutboxDispatcher/          # 事件投递
│     └─ Shark.ReconciliationJob/         # 日对账、库存重算
├─ tests/
│  ├─ Shark.UnitTests/
│  ├─ Shark.IntegrationTests/
│  └─ Shark.ContractTests/
├─ db/
│  ├─ control/                            # 控制库迁移脚本
│  └─ tenant/                             # 租户库迁移脚本
└─ docs/
```

### 2.2 依赖规则

| 层 | 允许依赖 | 禁止 |
|---|---|---|
| `SharedKernel` | 无 | 任何业务模块、ORM 实体 |
| 模块 `Domain` | `SharedKernel` | 其他模块、Infrastructure、Web |
| 模块 `Application` | 本模块 Domain、SharedKernel | 其他模块 Infrastructure |
| 模块 `Infrastructure` | 本模块 Application/Domain | 其他模块 Infrastructure |
| 模块 `Api` | 本模块 Application | 直接访问其他模块数据库 |
| `Host` | 所有模块的 Api/Application | 写业务逻辑 |

跨模块通信只允许两种方式：

1. Application 层接口（同进程、强一致场景）；
2. 事件（异步、最终一致场景）。

禁止 WMS 直接查询 OMS/TMS 的表。

### 2.3 模块职责

| 模块 | 职责 | 不负责 |
|---|---|---|
| Platform | 租户、控制库、身份认证、权限、主数据（仓/库位/货主/SKU/承运商）、字典、审计、集成端点 | 具体出入库执行 |
| WMS | 入库、库存、出库、盘点、移库、VAS、任务、计费事件 | 销售订单、运输调度 |
| OMS | 订单接入、校验、路由、履约跟踪、取消/售后 | 库存记账、运输执行 |
| TMS | 运输单、调度、承运商、轨迹、POD、运费 | 仓库作业 |

### 2.4 目录与命名规范

- 表名前缀：`plt_`（平台）、`wms_`、`oms_`、`tms_`、`sys_`（租户内系统表）。
- 实体与表一一对应；DTO 与实体分离，禁止直接把实体返回前端。
- 主键统一 `bigint` 雪花 ID；对外单号使用业务编号（如 `OB202612090001`）。
- 时间统一存 UTC，接口使用 ISO 8601，前端按仓库时区展示。
- 数量 `decimal(18,4)`，金额 `decimal(18,4)`，单位必须带 `uom`。
- 公共字段：`id`、`create_time`、`create_by`、`modify_time`、`modify_by`、`version`、`is_deleted`。
- 状态对外使用字符串码（如 `Allocated`），对内映射枚举；禁止接口返回数字状态。
- 所有唯一业务键建唯一索引，例如 `(warehouse_id, external_order_no)`。

### 2.5 从现有工程迁移的步骤

1. 新建 `SharedKernel`、`Platform`、`Wms` 项目，现有 `Shark.Admin.*` 暂不动。
2. 把 `SysTenant`、租户连接配置迁到控制库；实现 `TenantContext` 与连接路由。
3. 删除 `OmsOrderHeader`、`WmsIssueOrderHead`、`OMSService`、`UserRepository` 假数据、测试 Controller。
4. 重写 `BaseRepository` 的租户切换逻辑，改为请求级连接；重写 `TranAOP` 为异步事务。
5. 清理 Blog.Core 种子数据，建立物流域初始化数据（仓库、货主、SKU、角色）。
6. 引入 DbUp 迁移、xUnit/Testcontainers、CI。
7. 阶段 1 完成后，再把旧项目合并/改名。

---

## 3. WMS 领域模型

### 3.1 建模原则

1. **库存只能通过流水变更**：`wms_stock_txn` 只追加，不更新、不删除。
2. **快照可重算**：`wms_stock_snapshot` 是投影，可由流水 + 有效占用重算。
3. **占用与实物分离**：分配写入 `wms_stock_allocation`，增加快照的 `allocated`；发货才产生实物出库流水。
4. **所有写操作带幂等键**：外部单号 + 版本 + 动作构成唯一键。
5. **状态机驱动**：单据状态只能按合法路径流转，禁止直接改状态字段。
6. **货主隔离**：所有库存和单据带 `owner_id`，权限层再做数据范围控制。

### 3.2 主数据 ER

```mermaid
erDiagram
    WAREHOUSE ||--o{ ZONE : contains
    ZONE ||--o{ LOCATION : contains
    WAREHOUSE ||--o{ DOCK : contains
    OWNER ||--o{ PROJECT : owns
    OWNER ||--o{ SKU : owns
    SKU ||--o{ SKU_BARCODE : has
    WAREHOUSE ||--o{ OWNER_WAREHOUSE : binds
    OWNER ||--o{ OWNER_WAREHOUSE : binds

    WAREHOUSE {
        bigint id PK
        string code
        string name
        string timezone
        string cut_off_time
        string status
    }
    ZONE {
        bigint id PK
        bigint warehouse_id FK
        string code
        string name
        string zone_type
        string status
    }
    LOCATION {
        bigint id PK
        bigint warehouse_id FK
        bigint zone_id FK
        string code
        string location_type
        decimal capacity
        string status
        bool is_locked
    }
    DOCK {
        bigint id PK
        bigint warehouse_id FK
        string code
        string dock_type
        string status
    }
    OWNER {
        bigint id PK
        string code
        string name
        string contact
        string status
    }
    PROJECT {
        bigint id PK
        bigint owner_id FK
        string code
        string name
        string channel
        string status
    }
    SKU {
        bigint id PK
        bigint owner_id FK
        string code
        string name
        string uom
        int shelf_life_days
        string batch_rule
        string serial_rule
        string status
    }
    SKU_BARCODE {
        bigint id PK
        bigint sku_id FK
        string barcode
        string barcode_type
        bool is_default
    }
    OWNER_WAREHOUSE {
        bigint id PK
        bigint owner_id FK
        bigint warehouse_id FK
        string status
    }
```

### 3.3 入库 ER

```mermaid
erDiagram
    ASN_HEADER ||--|{ ASN_LINE : contains
    ASN_HEADER ||--o{ RECEIPT_HEADER : receives
    RECEIPT_HEADER ||--|{ RECEIPT_LINE : contains
    PUTAWAY_TASK ||--|{ PUTAWAY_DETAIL : contains
    RECEIPT_LINE ||--o{ PUTAWAY_DETAIL : putaway
    RECEIPT_HEADER ||--o{ INBOUND_DISCREPANCY : has

    ASN_HEADER {
        bigint id PK
        string asn_no
        bigint warehouse_id FK
        bigint owner_id FK
        bigint project_id FK
        string source_type
        datetime expected_arrival
        string status
    }
    ASN_LINE {
        bigint id PK
        bigint asn_id FK
        int line_no
        bigint sku_id FK
        decimal qty
        string uom
        string batch_no
        datetime expiry_date
        string status
    }
    RECEIPT_HEADER {
        bigint id PK
        string receipt_no
        bigint asn_id FK
        bigint warehouse_id FK
        bigint owner_id FK
        datetime received_at
        string status
    }
    RECEIPT_LINE {
        bigint id PK
        bigint receipt_id FK
        bigint asn_line_id FK
        bigint sku_id FK
        decimal qty_received
        decimal qty_accepted
        decimal qty_rejected
        string batch_no
        datetime expiry_date
        string status
    }
    PUTAWAY_TASK {
        bigint id PK
        string task_no
        bigint receipt_id FK
        bigint warehouse_id FK
        string assignee
        string status
    }
    PUTAWAY_DETAIL {
        bigint id PK
        bigint task_id FK
        bigint receipt_line_id FK
        bigint location_id FK
        decimal qty
        string status
    }
    INBOUND_DISCREPANCY {
        bigint id PK
        bigint receipt_id FK
        bigint receipt_line_id FK
        string discrepancy_type
        decimal qty
        string reason
        string status
    }
```

### 3.4 库存 ER

```mermaid
erDiagram
    STOCK_TXN }o--|| WAREHOUSE : at
    STOCK_TXN }o--|| OWNER : belongs
    STOCK_TXN }o--|| SKU : of
    STOCK_TXN }o--|| LOCATION : at
    STOCK_SNAPSHOT }o--|| WAREHOUSE : at
    STOCK_SNAPSHOT }o--|| OWNER : belongs
    STOCK_SNAPSHOT }o--|| SKU : of
    STOCK_SNAPSHOT }o--|| LOCATION : at
    STOCK_ALLOCATION }o--|| STOCK_SNAPSHOT : locks
    BATCH ||--o{ STOCK_SNAPSHOT : groups
    SERIAL ||--o{ STOCK_SNAPSHOT : tracks

    STOCK_TXN {
        bigint id PK
        string txn_no
        string txn_type
        bigint warehouse_id FK
        bigint owner_id FK
        bigint sku_id FK
        string batch_no
        bigint location_id FK
        decimal qty_delta
        string uom
        string ref_doc_type
        string ref_doc_no
        int ref_line_no
        string idempotency_key
        datetime occurred_at
    }
    STOCK_SNAPSHOT {
        bigint id PK
        bigint warehouse_id FK
        bigint owner_id FK
        bigint sku_id FK
        string batch_no
        bigint location_id FK
        decimal on_hand
        decimal allocated
        decimal locked
        decimal in_transit
        bigint version
    }
    STOCK_ALLOCATION {
        bigint id PK
        bigint outbound_line_id FK
        bigint warehouse_id FK
        bigint owner_id FK
        bigint sku_id FK
        string batch_no
        bigint location_id FK
        decimal qty
        string status
    }
    BATCH {
        bigint id PK
        bigint owner_id FK
        bigint sku_id FK
        string batch_no
        datetime production_date
        datetime expiry_date
        string status
    }
    SERIAL {
        bigint id PK
        bigint owner_id FK
        bigint sku_id FK
        string serial_no
        string batch_no
        bigint location_id FK
        string status
    }
```

### 3.5 出库 ER

```mermaid
erDiagram
    OUTBOUND_ORDER ||--|{ OUTBOUND_ORDER_LINE : contains
    OUTBOUND_ORDER_LINE ||--o{ STOCK_ALLOCATION : allocated_by
    WAVE ||--o{ WAVE_ORDER : contains
    OUTBOUND_ORDER ||--o{ WAVE_ORDER : in
    WAVE ||--o{ PICK_TASK : creates
    PICK_TASK ||--|{ PICK_DETAIL : contains
    OUTBOUND_ORDER ||--o{ PACK_ORDER : packs
    PACK_ORDER ||--|{ PACKAGE : contains
    PACKAGE ||--|{ PACKAGE_LINE : contains
    PACKAGE }o--|| SHIPMENT : ships
    SHIPMENT ||--|{ SHIPMENT_LINE : contains
    SHIPMENT ||--o{ SHIP_LABEL : has

    OUTBOUND_ORDER {
        bigint id PK
        string order_no
        string external_order_no
        bigint warehouse_id FK
        bigint owner_id FK
        bigint project_id FK
        string channel
        string order_type
        int priority
        datetime cut_off_time
        string source_system
        string idempotency_key
        string status
    }
    OUTBOUND_ORDER_LINE {
        bigint id PK
        bigint order_id FK
        int line_no
        bigint sku_id FK
        decimal qty_ordered
        decimal qty_allocated
        decimal qty_shipped
        string uom
        string batch_rule
        string status
    }
    WAVE {
        bigint id PK
        string wave_no
        bigint warehouse_id FK
        datetime plan_pick_time
        string status
    }
    WAVE_ORDER {
        bigint id PK
        bigint wave_id FK
        bigint order_id FK
    }
    PICK_TASK {
        bigint id PK
        string task_no
        bigint wave_id FK
        bigint warehouse_id FK
        string assignee
        string status
    }
    PICK_DETAIL {
        bigint id PK
        bigint task_id FK
        bigint order_line_id FK
        bigint sku_id FK
        string batch_no
        bigint location_id FK
        decimal qty
        string status
    }
    PACK_ORDER {
        bigint id PK
        string pack_no
        bigint order_id FK
        string status
    }
    PACKAGE {
        bigint id PK
        string package_no
        bigint pack_id FK
        decimal weight
        decimal volume
        bigint carrier_id FK
        string tracking_no
        string status
    }
    PACKAGE_LINE {
        bigint id PK
        bigint package_id FK
        bigint order_line_id FK
        decimal qty
    }
    SHIPMENT {
        bigint id PK
        string shipment_no
        bigint warehouse_id FK
        bigint owner_id FK
        bigint carrier_id FK
        datetime shipped_at
        string tracking_no
        string status
    }
    SHIPMENT_LINE {
        bigint id PK
        bigint shipment_id FK
        bigint order_line_id FK
        decimal qty
    }
    SHIP_LABEL {
        bigint id PK
        bigint shipment_id FK
        bigint package_id FK
        string label_type
        string label_url
        string tracking_no
        string status
    }
```

### 3.6 平台与集成 ER

```mermaid
erDiagram
    OUTBOX_EVENT }o--|| TENANT : belongs
    INBOX_MESSAGE }o--|| TENANT : belongs
    IDEMPOTENCY_RECORD }o--|| TENANT : belongs
    INTEGRATION_ENDPOINT }o--|| TENANT : belongs

    OUTBOX_EVENT {
        bigint id PK
        string event_id
        string event_type
        string aggregate_type
        string aggregate_id
        string payload
        string status
        int retry_count
        datetime next_retry_at
    }
    INBOX_MESSAGE {
        bigint id PK
        string message_id
        string source
        string event_type
        string payload
        string status
        datetime received_at
    }
    IDEMPOTENCY_RECORD {
        bigint id PK
        string idempotency_key
        string scope
        string request_hash
        string response
        string status
        datetime expire_at
    }
    INTEGRATION_ENDPOINT {
        bigint id PK
        string system_code
        string base_url
        string auth_type
        string secret_ref
        string status
    }
```

### 3.7 核心表字段字典

#### `wms_stock_txn`（库存流水，只追加）

| 字段 | 类型 | 说明 |
|---|---|---|
| `txn_no` | varchar(32) | 流水号，唯一 |
| `txn_type` | varchar(32) | `InboundReceipt` / `Putaway` / `OutboundShip` / `ReturnIn` / `Adjustment` / `TransferIn` / `TransferOut` / `CountGain` / `CountLoss` |
| `warehouse_id` / `owner_id` / `sku_id` / `location_id` | bigint | 库存维度 |
| `batch_no` | varchar(64) | 批次，非批次商品为空 |
| `qty_delta` | decimal(18,4) | 正数入库，负数出库 |
| `uom` | varchar(16) | 单位 |
| `ref_doc_type` / `ref_doc_no` / `ref_line_no` | varchar/int | 来源单据 |
| `idempotency_key` | varchar(128) | 唯一索引，防重复记账 |
| `occurred_at` | datetime2 | 业务发生时间 |

#### `wms_stock_snapshot`（库存快照）

| 字段 | 类型 | 说明 |
|---|---|---|
| `warehouse_id` / `owner_id` / `sku_id` / `batch_no` / `location_id` | - | 维度组合，唯一索引 |
| `on_hand` | decimal(18,4) | 实物在库 |
| `allocated` | decimal(18,4) | 已分配未发货 |
| `locked` | decimal(18,4) | 质检/冻结等锁定 |
| `in_transit` | decimal(18,4) | 在途（可选） |
| `version` | bigint | 乐观锁 |

> `available = on_hand - allocated - locked`。`available` 不落库，避免三份数据不一致。

#### `wms_outbound_order` / `wms_outbound_order_line`

| 字段 | 说明 |
|---|---|
| `external_order_no` | 外部单号，与 `warehouse_id` 组成唯一索引 |
| `source_system` | `OMS` / `ERP` / `MANUAL` / `API` |
| `order_type` | `B2C` / `B2B` / `B2B2C` / `RETURN` / `TRANSFER` / `VAS` |
| `channel` | `TMALL` / `JD` / `DOUYIN` / `ERP` / `API` |
| `cut_off_time` | 截单时间，用于波次和时效 |
| `idempotency_key` | 接入幂等键 |
| `qty_ordered` / `qty_allocated` / `qty_shipped` | 行级数量，三者关系必须可校验 |

#### `wms_receipt_header` / `wms_receipt_line`

| 字段 | 说明 |
|---|---|
| `qty_received` | 实收 |
| `qty_accepted` | 合格 |
| `qty_rejected` | 不合格 |
| `batch_no` / `expiry_date` | 批次与效期，收货时采集 |

### 3.8 状态机

**出库单**

```mermaid
stateDiagram-v2
    [*] --> Accepted
    Accepted --> Allocated
    Accepted --> OnHold
    OnHold --> Accepted
    Allocated --> Picking
    Picking --> Picked
    Picked --> Packed
    Packed --> Shipped
    Picked --> ShortShipped
    Packed --> ShortShipped
    Accepted --> Cancelled
    Allocated --> Cancelled
    OnHold --> Cancelled
    Shipped --> [*]
    ShortShipped --> [*]
    Cancelled --> [*]
```

**入库单**

```mermaid
stateDiagram-v2
    [*] --> Submitted
    Submitted --> InTransit
    InTransit --> Arrived
    Arrived --> Receiving
    Receiving --> Received
    Received --> Putaway
    Putaway --> Completed
    Submitted --> Cancelled
    Arrived --> Cancelled
    Completed --> [*]
    Cancelled --> [*]
```

规则：

- 只有 `Accepted/Allocated/OnHold` 允许取消；已开始拣货后取消走异常流程。
- `ShortShipped` 表示部分履约，必须记录缺货行和数量。
- 所有状态变更写 `wms_document_status_log`（单据类型、单号、原状态、新状态、操作人、时间、原因）。

### 3.9 库存一致性规则

1. 入库上架：写正向 `stock_txn`，同时增加 `on_hand`。
2. 出库分配：只写 `stock_allocation`，增加 `allocated`，不动物理库存。
3. 出库发货：写负向 `stock_txn`，减少 `on_hand` 和 `allocated`。
4. 取消订单：释放 `allocation`，减少 `allocated`。
5. 盘点/调整：必须审批后写 `Adjustment` 流水，禁止直接改快照。
6. 并发控制：更新快照必须带 `version` 条件，失败重试或返回冲突。
7. 幂等：`stock_txn.idempotency_key` 唯一；重复请求返回原结果。
8. 重算：`Shark.ReconciliationJob` 可按流水重算任意时点快照，并与当前快照比对告警。

---

## 4. 接口与事件契约

### 4.1 通用约定

| 项 | 约定 |
|---|---|
| Base URL | `https://{host}/api/v1` |
| 认证 | 用户端 JWT；系统间 OAuth2 Client Credentials 或 API Key + HMAC |
| 租户 | 由凭据解析，禁止业务报文传 `tenantId` |
| 幂等头 | `Idempotency-Key`，写接口必填 |
| 追踪 | `X-Request-Id` 透传，响应返回 `traceId` |
| 契约版本 | `X-Contract-Version: 1.0` |
| 时间 | ISO 8601，带时区 |
| 响应包 | `{ code, message, data, traceId }` |
| 分页 | `page`、`pageSize`、`total` |
| 限流 | 按租户 + 接口维度，返回 `429` 与 `Retry-After` |

### 4.2 OMS → WMS API

| 方法 | 路径 | 用途 | 幂等 |
|---|---|---|---|
| POST | `/wms/outbound-orders` | 创建/下发出库单 | 必填 |
| GET | `/wms/outbound-orders/{externalOrderNo}` | 查询出库单状态 | - |
| POST | `/wms/outbound-orders/{externalOrderNo}/cancel` | 取消出库单 | 必填 |
| POST | `/wms/outbound-orders/{externalOrderNo}/hold` | 挂起 | 必填 |
| POST | `/wms/outbound-orders/{externalOrderNo}/release` | 解除挂起 | 必填 |
| POST | `/wms/asns` | 入库通知 | 必填 |
| POST | `/wms/returns` | 退货入库 | 必填 |
| POST | `/wms/inventory/query` | 按货主/SKU/仓库查库存 | - |
| GET | `/wms/inventory/snapshots` | 库存快照分页 | - |
| POST | `/wms/inventory/reservations` | 预占库存（可选） | 必填 |

### 4.3 TMS API

| 方法 | 路径 | 用途 | 调用方 |
|---|---|---|---|
| POST | `/tms/transport-orders` | 创建运输单 | WMS/OMS |
| GET | `/tms/transport-orders/{transportOrderNo}` | 查询运输单 | WMS/OMS |
| POST | `/tms/transport-orders/{transportOrderNo}/cancel` | 取消运输单 | WMS/OMS |
| GET | `/tms/tracking/{trackingNo}` | 查询轨迹 | OMS/门户 |
| POST | `/tms/pod` | 上传 POD | 承运商/司机端 |

### 4.4 事件清单

| 事件 | 生产方 | 消费方 | 触发时机 |
|---|---|---|---|
| `wms.outbound.accepted` | WMS | OMS | 出库单接单成功 |
| `wms.outbound.allocated` | WMS | OMS | 库存分配完成 |
| `wms.outbound.picked` | WMS | OMS | 拣货完成 |
| `wms.outbound.packed` | WMS | OMS | 包装完成 |
| `wms.outbound.shipped` | WMS | OMS、TMS | 发货确认 |
| `wms.outbound.short_shipped` | WMS | OMS | 缺货/部分发货 |
| `wms.outbound.cancelled` | WMS | OMS | 出库单取消 |
| `wms.inbound.received` | WMS | OMS | 收货完成 |
| `wms.inventory.changed` | WMS | OMS/报表 | 库存变化（可批量/日汇总） |
| `tms.shipment.dispatched` | TMS | OMS/WMS | 运输单已调度 |
| `tms.shipment.in_transit` | TMS | OMS | 在途 |
| `tms.shipment.delivered` | TMS | OMS | 签收 |
| `tms.shipment.exception` | TMS | OMS/WMS | 运输异常 |
| `tms.pod.uploaded` | TMS | OMS | POD 上传 |

投递规则：

- 至少一次投递；消费方按 `eventId` 幂等。
- Webhook 失败按指数退避重试，超过阈值进死信并告警。
- 事件必须可从 `outbox_event` 重放。
- 事件载荷只放消费方需要的最小字段，避免跨系统强耦合。

### 4.5 报文样例

**创建出库单**

```json
{
  "externalOrderNo": "SO202612090001",
  "warehouseCode": "WH01",
  "ownerCode": "OWNER_A",
  "projectCode": "TMALL_2026",
  "orderType": "B2C",
  "channel": "TMALL",
  "priority": 50,
  "cutOffTime": "2026-12-09T16:00:00+08:00",
  "receiver": {
    "name": "张三",
    "phone": "13800000000",
    "province": "浙江省",
    "city": "杭州市",
    "district": "余杭区",
    "address": "文一西路 969 号",
    "postcode": "311121"
  },
  "lines": [
    {
      "lineNo": 1,
      "skuCode": "SKU001",
      "qty": 2,
      "uom": "EA",
      "batchRule": "FEFO"
    }
  ],
  "remark": ""
}
```

**响应**

```json
{
  "code": "0",
  "message": "OK",
  "data": {
    "wmsOrderNo": "OB202612090001",
    "externalOrderNo": "SO202612090001",
    "status": "Accepted",
    "acceptedAt": "2026-12-09T10:15:00Z"
  },
  "traceId": "0b7f6c1e..."
}
```

**发货事件**

```json
{
  "eventId": "f1e2d3c4-...",
  "eventType": "wms.outbound.shipped",
  "eventVersion": "1.0",
  "occurredAt": "2026-12-09T18:00:00Z",
  "tenantCode": "3PL001",
  "source": "WMS",
  "aggregateId": "OB202612090001",
  "traceId": "0b7f6c1e...",
  "data": {
    "externalOrderNo": "SO202612090001",
    "shipmentNo": "SHP202612090001",
    "carrierCode": "SF",
    "trackingNo": "SF123456789",
    "packages": [
      { "packageNo": "PKG001", "weight": 1.2, "volume": 0.003 }
    ],
    "lines": [
      { "lineNo": 1, "skuCode": "SKU001", "qty": 2 }
    ],
    "shippedAt": "2026-12-09T18:00:00Z"
  }
}
```

### 4.6 状态映射

| 业务含义 | OMS | WMS | TMS |
|---|---|---|---|
| 已接单 | Confirmed | Accepted | - |
| 已分配 | Allocated | Allocated | - |
| 拣货中 | Processing | Picking | - |
| 已拣货 | Processing | Picked | - |
| 已包装 | Processing | Packed | - |
| 已发货 | Shipped | Shipped / ShortShipped | Dispatched |
| 运输中 | Shipped | - | InTransit |
| 已签收 | Delivered | - | Delivered |
| 已取消 | Cancelled | Cancelled | Cancelled |
| 异常 | Exception | OnHold / Exception | Exception |

映射规则由集成层维护，禁止各模块各自解释状态。

### 4.7 幂等、重试与对账

**幂等**

- 写接口必须带 `Idempotency-Key`。
- 作用域：租户 + 接口 + Key。
- 同 Key 同报文：返回首次结果（含原 `traceId`）。
- 同 Key 不同报文：返回 `409`。
- 记录保存 7 天，可配置。

**重试**

- 调用方只对 `5xx`、超时、`429` 重试。
- 退避策略：1s、5s、30s、2min、10min。
- `4xx` 业务错误不重试，进入人工处理。

**对账**

- 每日 02:00：
  - OMS 订单状态 vs WMS 出库单状态；
  - WMS 发货 vs TMS 运输单；
  - TMS 签收 vs OMS 订单完成；
  - 库存快照 vs 流水重算结果。
- 差异输出到对账报表并告警，不自动改数。

### 4.8 错误码

| 错误码 | HTTP | 含义 |
|---|---|---|
| `WMS-400-INVALID_REQUEST` | 400 | 报文校验失败 |
| `WMS-401-UNAUTHORIZED` | 401 | 认证失败 |
| `WMS-403-FORBIDDEN` | 403 | 无租户/货主权限 |
| `WMS-404-ORDER_NOT_FOUND` | 404 | 单据不存在 |
| `WMS-409-DUPLICATE_REQUEST` | 409 | 幂等键冲突且报文不同 |
| `WMS-409-INVALID_STATE` | 409 | 当前状态不允许该操作 |
| `WMS-422-INSUFFICIENT_STOCK` | 422 | 库存不足 |
| `WMS-423-ORDER_LOCKED` | 423 | 单据被锁定/挂起 |
| `WMS-429-RATE_LIMITED` | 429 | 触发限流 |
| `WMS-500-INTERNAL` | 500 | 系统异常 |

---

## 5. 阶段 0 / 阶段 1 可执行任务

### 5.0 完成定义（DoD）

每个任务必须满足：

- 有迁移脚本、索引、公共字段；
- 有参数校验、权限校验、统一错误码；
- 写接口有幂等策略；
- 状态变更走状态机；
- 有单元测试 + 至少一个集成测试；
- Swagger 文档同步；
- 关键路径有结构化日志和 `traceId`。

### 5.1 阶段 0：工程地基

| ID | 任务 | 交付物 | 验收标准 |
|---|---|---|---|
| A01 | 新建 `SharedKernel` | 实体基类、审计字段、版本字段、结果/错误码、幂等抽象 | 新模块可直接引用，不依赖 ORM 实体 |
| A02 | 控制库与租户注册 | `plt_tenant`、`plt_tenant_database`、开通接口 | 可创建租户并生成业务库连接记录 |
| A03 | 租户上下文与连接路由 | `ITenantContext`、`ITenantDbProvider`、中间件 | 不同租户请求命中不同库，越权切换被拒绝 |
| A04 | 迁移框架 | DbUp + `schema_migration` + 迁移 Runner | 新库可一键初始化；旧库可增量升级 |
| A05 | 统一响应/异常/校验 | 全局异常中间件、验证过滤器、错误码 | 所有接口返回统一结构，异常不泄露堆栈 |
| A06 | 认证改造 | PBKDF2/BCrypt、刷新令牌、登录锁定 | 密码不可逆；连续失败锁定；刷新令牌可轮换 |
| A07 | 权限模型 | 用户/角色/权限/数据范围（租户、仓库、货主） | 无权限访问返回 403；货主范围隔离可验证 |
| A08 | 事务与 UoW | 异步事务、请求级 UoW | 并发测试无事务串扰；异常自动回滚 |
| A09 | 日志/健康检查/限流 | Serilog、健康检查、限流策略 | 可按 `traceId` 查日志；健康检查覆盖租户库 |
| A10 | 测试与 CI | xUnit、Testcontainers、构建流水线 | 提交触发构建 + 单测 + 集成测试 |

### 5.2 阶段 1：主数据

| ID | 任务 | 交付物 | 验收标准 |
|---|---|---|---|
| B01 | 仓库/库区/库位 | CRUD、状态、库位锁定 | 支持多仓、多库区、库位编码唯一 |
| B02 | 货主与项目 | 货主 CRUD、项目 CRUD、货主-仓库绑定 | 一个货主可绑定多仓；项目归属货主 |
| B03 | SKU/单位/条码 | SKU CRUD、UoM、条码、批次/序列号规则 | 同货主 SKU 编码唯一；条码可多对一 |
| B04 | 承运商/月台 | 承运商 CRUD、月台 CRUD | 承运商可配置接口类型；月台绑定仓库 |
| B05 | 主数据 API | 分页、校验、权限、Swagger | 所有主数据接口符合通用约定 |
| B06 | 导入导出 | Excel 模板导入、导出 | 错误行可定位；导入有幂等/去重 |
| B07 | 字典与缓存 | 业务字典、缓存失效策略 | 字典变更后接口即时生效 |
| B08 | 租户初始化 | 默认角色、仓库、货主、SKU 种子 | 新租户开通后可直接进入 WMS |

### 5.3 阶段 1：入库

| ID | 任务 | 交付物 | 验收标准 |
|---|---|---|---|
| C01 | ASN 单据 | ASN 头/行、状态机 | 可创建、提交、取消；状态不可非法跳转 |
| C02 | 收货 | 收货头/行、批次/效期/序列号采集 | 支持部分收货、超收/短收 |
| C03 | 上架 | 上架任务、上架明细、库位推荐 | 推荐库位可配置；上架后库存增加 |
| C04 | 入库差异 | 差异登记、差异处理 | 差异可追溯；处理结果影响库存 |
| C05 | 入库幂等 | 外部单号 + 动作幂等 | 重复提交不重复收货/上架 |
| C06 | 标签打印 | 收货标签、库位标签、托盘标签 | 打印内容与单据一致 |
| C07 | 入库事件 | `wms.inbound.received` | OMS 可收到事件并幂等消费 |
| C08 | 入库集成测试 | 并发收货、重复收货、短收 | 库存与流水一致，无重复记账 |

### 5.4 阶段 1：库存

| ID | 任务 | 交付物 | 验收标准 |
|---|---|---|---|
| D01 | 库存流水 | `wms_stock_txn`、流水号、类型 | 只追加；唯一幂等键 |
| D02 | 库存快照 | `wms_stock_snapshot`、唯一维度 | 快照与流水汇总一致 |
| D03 | 库存变更服务 | 唯一写入口、乐观锁 | 并发更新不丢数；冲突可重试 |
| D04 | 批次/序列号库存 | 批次库存、序列号状态 | FEFO/FIFO 可查询；序列号可追溯 |
| D05 | 库存查询 API | 按货主/SKU/仓库/库位/批次查询 | 分页、权限、性能达标 |
| D06 | 库存调整 | 调整单、审批、流水 | 无审批不能改库存 |
| D07 | 重算与对账 Job | 快照重算、差异报告 | 重算结果可解释；差异告警 |
| D08 | 库存事件 | `wms.inventory.changed` | 事件可按日汇总，消费方幂等 |
| D09 | 库存并发测试 | 并发入库/调整/查询 | 无超卖、无负库存、无重复流水 |

### 5.5 阶段 1：验收

| ID | 任务 | 交付物 | 验收标准 |
|---|---|---|---|
| E01 | 端到端场景 | 开通租户→主数据→ASN→收货→上架→库存查询 | 全链路可演示，数据一致 |
| E02 | 幂等与并发验证 | 重复提交、并发收货、并发调整 | 无重复单据、无重复流水 |
| E03 | 数据一致性报告 | 流水 vs 快照、单据 vs 库存 | 差异为 0 或有明确原因 |
| E04 | 性能基线 | 收货、上架、库存查询压测 | 达到约定 QPS 与 P95 延迟 |
| E05 | 安全与权限验收 | 租户隔离、货主隔离、越权测试 | 无法跨租户/跨货主访问 |

### 5.6 阶段 1 明确不做

- 波次、拣货、包装、发货（阶段 2）
- 承运商面单、轨迹（阶段 2/3）
- TMS 运输调度（阶段 4）
- 计费账单（阶段 3）
- PDA 离线（明确不支持）
- 微服务拆分、分库分表（保持模块化单体）

---

## 6. 风险与待决事项

| 风险/事项 | 影响 | 建议 |
|---|---|---|
| 多租户库数量增长 | 备份、升级、监控复杂 | 迁移 Runner、租户健康检查、自动化运维先行 |
| 连接串安全 | 泄露即数据泄露 | 加密存储、最小权限账号、审计 |
| 货主数据隔离 | 3PL 最敏感的商业风险 | 权限模型必须支持仓库 + 货主双重范围 |
| 电商峰值 | 大促期间订单积压 | 接入层异步化、限流、队列削峰；先做压测基线 |
| 承运商接口差异 | 面单/轨迹对接成本高 | 定义承运商适配器接口，按承运商实现 |
| 库存一致性 | WMS 生命线 | 流水只追加、快照可重算、幂等 + 乐观锁 |
| 现有代码债务 | 影响进度 | 阶段 0 先修 P0，不带着问题做业务 |

---

## 7. 建议的下一步

1. 评审本文的模块边界、表名、接口契约，确认后冻结 v1 契约。
2. 先执行阶段 0 的 A01~A05，把租户路由、迁移、统一响应跑通。
3. 用阶段 1 的 E01 场景反向验证主数据、入库、库存设计。
4. 契约冻结后再启动 OMS/TMS 的接口开发，避免三套模型各自演化。
