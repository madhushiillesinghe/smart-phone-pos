-- =====================================================================
--  PhonePOS (mobile phone shop) - SQLite database schema (offline, single file)
--  Safe to run many times: tables are created only if missing and the
--  views are rebuilt. The app runs this script automatically on start-up.
--  Money = REAL (2 decimals), dates = TEXT 'yyyy-MM-dd HH:mm:ss'.
-- =====================================================================

-- ---------- Users ----------
CREATE TABLE IF NOT EXISTS Users (
    UserId        TEXT    NOT NULL PRIMARY KEY,               -- U0001
    FullName      TEXT    NOT NULL,
    Username      TEXT    NOT NULL UNIQUE COLLATE NOCASE,
    PasswordHash  TEXT    NOT NULL,
    Role          TEXT    NOT NULL CHECK (Role IN ('Admin', 'Cashier')),
    Phone         TEXT,
    IsActive      INTEGER NOT NULL DEFAULT 1,
    LastLogin     TEXT,
    CreatedAt     TEXT    NOT NULL DEFAULT (datetime('now', 'localtime'))
);

-- ---------- Lookups ----------
CREATE TABLE IF NOT EXISTS Brands (
    BrandId    INTEGER PRIMARY KEY AUTOINCREMENT,
    BrandName  TEXT NOT NULL UNIQUE COLLATE NOCASE
);
CREATE TABLE IF NOT EXISTS Categories (
    CategoryId    INTEGER PRIMARY KEY AUTOINCREMENT,
    CategoryName  TEXT NOT NULL UNIQUE COLLATE NOCASE
);

-- ---------- Products (phones + accessories) ----------
CREATE TABLE IF NOT EXISTS Products (
    ProductId       TEXT    NOT NULL PRIMARY KEY,             -- P00001
    SKU             TEXT    NOT NULL UNIQUE COLLATE NOCASE,   -- product code / barcode
    ProductName     TEXT    NOT NULL,
    BrandId         INTEGER NOT NULL REFERENCES Brands(BrandId),
    CategoryId      INTEGER NOT NULL REFERENCES Categories(CategoryId),
    Model           TEXT,                                     -- e.g. Galaxy A15, iPhone 13
    Storage         TEXT,                                     -- e.g. 128GB
    Ram             TEXT,                                     -- e.g. 6GB
    Color           TEXT,
    CostPrice       REAL    NOT NULL DEFAULT 0,
    SellingPrice    REAL    NOT NULL DEFAULT 0,
    WholesalePrice  REAL    NOT NULL DEFAULT 0,
    WarrantyMonths  INTEGER NOT NULL DEFAULT 0,
    MinimumStock    INTEGER NOT NULL DEFAULT 0,               -- reorder level
    Location        TEXT,                                     -- shelf / showcase
    TrackImei       INTEGER NOT NULL DEFAULT 0,               -- 1 = each unit has an IMEI / serial
    CurrentStock    INTEGER NOT NULL DEFAULT 0,
    Description     TEXT,
    IsActive        INTEGER NOT NULL DEFAULT 1,
    CreatedAt       TEXT    NOT NULL DEFAULT (datetime('now', 'localtime')),
    UpdatedAt       TEXT
);
CREATE INDEX IF NOT EXISTS IX_Products_Name ON Products(ProductName);
CREATE INDEX IF NOT EXISTS IX_Products_Model ON Products(Model);

-- One row per phone (IMEI / serial). Stock of an IMEI product = its 'In Stock' units.
CREATE TABLE IF NOT EXISTS ProductUnits (
    UnitId         INTEGER PRIMARY KEY AUTOINCREMENT,
    ProductId      TEXT    NOT NULL REFERENCES Products(ProductId) ON DELETE CASCADE,
    Imei           TEXT    NOT NULL UNIQUE COLLATE NOCASE,
    Imei2          TEXT,
    Status         TEXT    NOT NULL DEFAULT 'In Stock' CHECK (Status IN ('In Stock', 'Sold', 'Returned')),
    CostPrice      REAL    NOT NULL DEFAULT 0,
    GRNNumber      TEXT,
    InvoiceNumber  TEXT,
    AddedAt        TEXT    NOT NULL DEFAULT (datetime('now', 'localtime')),
    SoldAt         TEXT
);
CREATE INDEX IF NOT EXISTS IX_ProductUnits_Product ON ProductUnits(ProductId, Status);

-- ---------- Suppliers ----------
CREATE TABLE IF NOT EXISTS Suppliers (
    SupplierId      TEXT    NOT NULL PRIMARY KEY,             -- S0001
    SupplierName    TEXT    NOT NULL,
    ContactPerson   TEXT,
    PhoneNumber     TEXT    NOT NULL,
    WhatsAppNumber  TEXT,
    Address         TEXT,
    Email           TEXT,
    IsActive        INTEGER NOT NULL DEFAULT 1,
    CreatedAt       TEXT    NOT NULL DEFAULT (datetime('now', 'localtime'))
);

-- ---------- Customers ----------
CREATE TABLE IF NOT EXISTS Customers (
    CustomerId          TEXT    NOT NULL PRIMARY KEY,         -- C0001 (C0000 = Walk-in)
    CustomerName        TEXT    NOT NULL,
    PhoneNumber         TEXT    NOT NULL,
    WhatsAppNumber      TEXT,
    Address             TEXT,
    CreditLimit         REAL    NOT NULL DEFAULT 0,
    OutstandingBalance  REAL    NOT NULL DEFAULT 0,
    LoyaltyPoints       INTEGER NOT NULL DEFAULT 0,
    IsActive            INTEGER NOT NULL DEFAULT 1,
    CreatedAt           TEXT    NOT NULL DEFAULT (datetime('now', 'localtime'))
);

-- ---------- GRN (Goods Received Notes) ----------
CREATE TABLE IF NOT EXISTS GRN (
    GRNNumber          TEXT NOT NULL PRIMARY KEY,             -- GRN-000001
    GRNDate            TEXT NOT NULL DEFAULT (datetime('now', 'localtime')),
    SupplierId         TEXT NOT NULL REFERENCES Suppliers(SupplierId),
    SupplierInvoiceNo  TEXT,
    TotalAmount        REAL NOT NULL DEFAULT 0,
    PaidAmount         REAL NOT NULL DEFAULT 0,
    Remarks            TEXT,
    UserId             TEXT NOT NULL REFERENCES Users(UserId),
    CreatedAt          TEXT NOT NULL DEFAULT (datetime('now', 'localtime'))
);
CREATE INDEX IF NOT EXISTS IX_GRN_Date ON GRN(GRNDate);
CREATE TABLE IF NOT EXISTS GRNItems (
    Id              INTEGER PRIMARY KEY AUTOINCREMENT,
    GRNNumber       TEXT    NOT NULL REFERENCES GRN(GRNNumber) ON DELETE CASCADE,
    ProductId       TEXT    NOT NULL REFERENCES Products(ProductId),
    StockBefore     INTEGER NOT NULL,
    Quantity        INTEGER NOT NULL CHECK (Quantity > 0),
    CostPrice       REAL    NOT NULL,
    SellingPrice    REAL    NOT NULL,
    WholesalePrice  REAL    NOT NULL,
    LineTotal       REAL    NOT NULL,
    Imeis           TEXT                                      -- IMEIs received (one per line)
);

-- ---------- Purchase returns (to supplier) ----------
CREATE TABLE IF NOT EXISTS PurchaseReturns (
    ReturnNumber  TEXT NOT NULL PRIMARY KEY,                  -- PR-000001
    ReturnDate    TEXT NOT NULL DEFAULT (datetime('now', 'localtime')),
    SupplierId    TEXT NOT NULL REFERENCES Suppliers(SupplierId),
    GRNNumber     TEXT,
    TotalAmount   REAL NOT NULL DEFAULT 0,
    Reason        TEXT,
    UserId        TEXT NOT NULL REFERENCES Users(UserId)
);
CREATE TABLE IF NOT EXISTS PurchaseReturnItems (
    Id            INTEGER PRIMARY KEY AUTOINCREMENT,
    ReturnNumber  TEXT    NOT NULL REFERENCES PurchaseReturns(ReturnNumber) ON DELETE CASCADE,
    ProductId     TEXT    NOT NULL REFERENCES Products(ProductId),
    Quantity      INTEGER NOT NULL CHECK (Quantity > 0),
    CostPrice     REAL    NOT NULL,
    LineTotal     REAL    NOT NULL,
    Imeis         TEXT
);

-- ---------- Supplier payments ----------
CREATE TABLE IF NOT EXISTS SupplierPayments (
    PaymentId    INTEGER PRIMARY KEY AUTOINCREMENT,
    SupplierId   TEXT NOT NULL REFERENCES Suppliers(SupplierId),
    PaymentDate  TEXT NOT NULL DEFAULT (datetime('now', 'localtime')),
    Amount       REAL NOT NULL CHECK (Amount > 0),
    Method       TEXT NOT NULL,
    Remarks      TEXT,
    UserId       TEXT NOT NULL REFERENCES Users(UserId)
);

-- ---------- Sales ----------
CREATE TABLE IF NOT EXISTS Sales (
    InvoiceNumber     TEXT NOT NULL PRIMARY KEY,              -- INV-000001
    SaleDate          TEXT NOT NULL DEFAULT (datetime('now', 'localtime')),
    UserId            TEXT NOT NULL REFERENCES Users(UserId),
    CustomerId        TEXT NOT NULL REFERENCES Customers(CustomerId),
    Note              TEXT,
    PriceType         TEXT NOT NULL DEFAULT 'Retail',
    SubTotal          REAL NOT NULL,                          -- sum(qty * unit price)
    ItemDiscount      REAL NOT NULL DEFAULT 0,
    BillDiscount      REAL NOT NULL DEFAULT 0,
    NetTotal          REAL NOT NULL,
    TenderedAmount    REAL NOT NULL DEFAULT 0,                -- money given by customer
    ChangeAmount      REAL NOT NULL DEFAULT 0,
    CreditAmount      REAL NOT NULL DEFAULT 0,                -- added to customer balance
    PaymentMethod     TEXT NOT NULL,                          -- Cash/Card/Bank Transfer/Credit/Split
    PaymentReference  TEXT,
    CreditApprovedBy  TEXT,
    PointsEarned      INTEGER NOT NULL DEFAULT 0,
    Status            TEXT NOT NULL DEFAULT 'Completed'
);
CREATE INDEX IF NOT EXISTS IX_Sales_SaleDate ON Sales(SaleDate);
CREATE TABLE IF NOT EXISTS SaleItems (
    Id              INTEGER PRIMARY KEY AUTOINCREMENT,
    InvoiceNumber   TEXT    NOT NULL REFERENCES Sales(InvoiceNumber) ON DELETE CASCADE,
    ProductId       TEXT    NOT NULL REFERENCES Products(ProductId),
    Quantity        INTEGER NOT NULL CHECK (Quantity > 0),
    UnitPrice       REAL    NOT NULL,
    CostPrice       REAL    NOT NULL,                         -- cost at the time of sale
    DiscountAmount  REAL    NOT NULL DEFAULT 0,
    LineTotal       REAL    NOT NULL,                         -- qty*price - discount
    UnitId          INTEGER REFERENCES ProductUnits(UnitId),  -- the phone sold (IMEI products)
    Imei            TEXT,
    WarrantyMonths  INTEGER NOT NULL DEFAULT 0
);
CREATE INDEX IF NOT EXISTS IX_SaleItems_Invoice ON SaleItems(InvoiceNumber);
CREATE INDEX IF NOT EXISTS IX_SaleItems_Product ON SaleItems(ProductId);
CREATE TABLE IF NOT EXISTS SalePayments (
    Id             INTEGER PRIMARY KEY AUTOINCREMENT,
    InvoiceNumber  TEXT NOT NULL REFERENCES Sales(InvoiceNumber) ON DELETE CASCADE,
    Method         TEXT NOT NULL,                             -- Cash/Card/Bank Transfer/Credit
    Amount         REAL NOT NULL,                             -- amount applied to the bill
    Reference      TEXT
);

-- ---------- Held bills ----------
CREATE TABLE IF NOT EXISTS HeldBills (
    HoldId        INTEGER PRIMARY KEY AUTOINCREMENT,
    HoldDate      TEXT NOT NULL DEFAULT (datetime('now', 'localtime')),
    UserId        TEXT NOT NULL REFERENCES Users(UserId),
    CustomerId    TEXT NOT NULL REFERENCES Customers(CustomerId),
    PriceType     TEXT NOT NULL DEFAULT 'Retail',
    BillDiscount  REAL NOT NULL DEFAULT 0,
    Note          TEXT
);
CREATE TABLE IF NOT EXISTS HeldBillItems (
    Id              INTEGER PRIMARY KEY AUTOINCREMENT,
    HoldId          INTEGER NOT NULL REFERENCES HeldBills(HoldId) ON DELETE CASCADE,
    ProductId       TEXT    NOT NULL REFERENCES Products(ProductId),
    Quantity        INTEGER NOT NULL,
    UnitPrice       REAL    NOT NULL,
    DiscountAmount  REAL    NOT NULL DEFAULT 0,
    UnitId          INTEGER
);

-- ---------- Customer credit payments ----------
CREATE TABLE IF NOT EXISTS CustomerPayments (
    PaymentId    INTEGER PRIMARY KEY AUTOINCREMENT,
    CustomerId   TEXT NOT NULL REFERENCES Customers(CustomerId),
    PaymentDate  TEXT NOT NULL DEFAULT (datetime('now', 'localtime')),
    Amount       REAL NOT NULL CHECK (Amount > 0),
    Method       TEXT NOT NULL,
    Remarks      TEXT,
    UserId       TEXT NOT NULL REFERENCES Users(UserId)
);

-- ---------- Expenses (used for Net Profit) ----------
CREATE TABLE IF NOT EXISTS Expenses (
    ExpenseId    INTEGER PRIMARY KEY AUTOINCREMENT,
    ExpenseDate  TEXT NOT NULL DEFAULT (datetime('now', 'localtime')),
    Category     TEXT NOT NULL,
    Description  TEXT,
    Amount       REAL NOT NULL CHECK (Amount > 0),
    UserId       TEXT NOT NULL REFERENCES Users(UserId)
);

-- ---------- Stock movement history ----------
CREATE TABLE IF NOT EXISTS StockMovements (
    Id            INTEGER PRIMARY KEY AUTOINCREMENT,
    MovementDate  TEXT    NOT NULL DEFAULT (datetime('now', 'localtime')),
    ProductId     TEXT    NOT NULL REFERENCES Products(ProductId) ON DELETE CASCADE,
    MovementType  TEXT    NOT NULL,      -- OPENING / GRN / SALE / PURCHASE_RETURN / ADJUSTMENT
    Quantity      INTEGER NOT NULL,      -- + in, - out
    BalanceAfter  INTEGER NOT NULL,
    Reference     TEXT,
    UserId        TEXT
);
CREATE INDEX IF NOT EXISTS IX_StockMovements_Product ON StockMovements(ProductId);

-- ---------- Phone repairs ----------
CREATE TABLE IF NOT EXISTS Repairs (
    RepairId        TEXT NOT NULL PRIMARY KEY,                -- REP-000001
    CreatedAt       TEXT NOT NULL DEFAULT (datetime('now', 'localtime')),
    CustomerId      TEXT NOT NULL REFERENCES Customers(CustomerId),
    Device          TEXT NOT NULL,                            -- brand + model
    Imei            TEXT,
    Accessories     TEXT,                                     -- received with the phone (charger, case, SIM...)
    Condition       TEXT,
    Problem         TEXT NOT NULL,
    TechnicianId    TEXT REFERENCES Users(UserId),
    CostEstimate    REAL NOT NULL DEFAULT 0,
    ActualCost      REAL NOT NULL DEFAULT 0,
    AdvancePayment  REAL NOT NULL DEFAULT 0,
    BalancePaid     REAL NOT NULL DEFAULT 0,
    ExpectedDate    TEXT,
    Status          TEXT NOT NULL DEFAULT 'Pending'
                    CHECK (Status IN ('Pending', 'In Progress', 'Completed', 'Delivered', 'Cancelled')),
    CompletedAt     TEXT,
    DeliveredAt     TEXT,
    Notes           TEXT,
    UserId          TEXT NOT NULL REFERENCES Users(UserId)
);
CREATE INDEX IF NOT EXISTS IX_Repairs_Status ON Repairs(Status);
CREATE INDEX IF NOT EXISTS IX_Repairs_Imei ON Repairs(Imei);
CREATE TABLE IF NOT EXISTS RepairPayments (
    PaymentId    INTEGER PRIMARY KEY AUTOINCREMENT,
    RepairId     TEXT NOT NULL REFERENCES Repairs(RepairId) ON DELETE CASCADE,
    PaymentDate  TEXT NOT NULL DEFAULT (datetime('now', 'localtime')),
    PaymentType  TEXT NOT NULL,                               -- Advance / Final
    Amount       REAL NOT NULL CHECK (Amount > 0),
    Method       TEXT NOT NULL,
    UserId       TEXT NOT NULL REFERENCES Users(UserId)
);

-- ---------- Installment sales ----------
CREATE TABLE IF NOT EXISTS InstallmentContracts (
    ContractId     TEXT NOT NULL PRIMARY KEY,                 -- INS-000001
    CreatedAt      TEXT NOT NULL DEFAULT (datetime('now', 'localtime')),
    InvoiceNumber  TEXT NOT NULL REFERENCES Sales(InvoiceNumber),
    CustomerId     TEXT NOT NULL REFERENCES Customers(CustomerId),
    BillTotal      REAL NOT NULL,                             -- invoice net total
    DownPayment    REAL NOT NULL DEFAULT 0,
    LoanAmount     REAL NOT NULL,                             -- bill total - down payment
    InterestRate   REAL NOT NULL DEFAULT 0,                   -- % for the whole plan
    TotalPayable   REAL NOT NULL,                             -- loan + interest
    Months         INTEGER NOT NULL CHECK (Months > 0),
    MonthlyAmount  REAL NOT NULL,
    PaidAmount     REAL NOT NULL DEFAULT 0,
    Status         TEXT NOT NULL DEFAULT 'Active' CHECK (Status IN ('Active', 'Completed', 'Defaulted')),
    UserId         TEXT NOT NULL REFERENCES Users(UserId)
);
CREATE TABLE IF NOT EXISTS InstallmentSchedule (
    Id             INTEGER PRIMARY KEY AUTOINCREMENT,
    ContractId     TEXT    NOT NULL REFERENCES InstallmentContracts(ContractId) ON DELETE CASCADE,
    InstallmentNo  INTEGER NOT NULL,
    DueDate        TEXT    NOT NULL,
    Amount         REAL    NOT NULL,
    PaidAmount     REAL    NOT NULL DEFAULT 0,
    PaidDate       TEXT
);
CREATE INDEX IF NOT EXISTS IX_InstallmentSchedule_Due ON InstallmentSchedule(DueDate);
CREATE TABLE IF NOT EXISTS InstallmentPayments (
    PaymentId    INTEGER PRIMARY KEY AUTOINCREMENT,
    ContractId   TEXT NOT NULL REFERENCES InstallmentContracts(ContractId) ON DELETE CASCADE,
    PaymentDate  TEXT NOT NULL DEFAULT (datetime('now', 'localtime')),
    Amount       REAL NOT NULL CHECK (Amount > 0),
    Method       TEXT NOT NULL,
    Reference    TEXT,
    UserId       TEXT NOT NULL REFERENCES Users(UserId)
);

-- ---------- Views used by dashboard and reports ----------
DROP VIEW IF EXISTS vw_SalesWithCost;
CREATE VIEW vw_SalesWithCost AS
SELECT  s.InvoiceNumber, s.SaleDate, s.UserId, s.CustomerId, s.Note, s.PaymentMethod,
        s.SubTotal, s.ItemDiscount, s.BillDiscount, s.NetTotal, s.CreditAmount,
        IFNULL(c.Cogs, 0)                AS Cogs,
        s.NetTotal - IFNULL(c.Cogs, 0)   AS GrossProfit
FROM Sales s
LEFT JOIN (SELECT InvoiceNumber, SUM(CostPrice * Quantity) AS Cogs
           FROM SaleItems GROUP BY InvoiceNumber) c ON c.InvoiceNumber = s.InvoiceNumber
WHERE s.Status = 'Completed';

-- One row per sold line; the bill discount is shared across lines
-- so product / category totals add up to the invoice net totals.
DROP VIEW IF EXISTS vw_SaleLines;
CREATE VIEW vw_SaleLines AS
SELECT  si.InvoiceNumber, s.SaleDate, si.ProductId, si.Quantity, si.UnitPrice, si.DiscountAmount,
        ROUND(si.LineTotal * CASE WHEN (s.SubTotal - s.ItemDiscount) > 0
                                  THEN s.NetTotal / (s.SubTotal - s.ItemDiscount) ELSE 0 END, 2) AS NetRevenue,
        ROUND(si.CostPrice * si.Quantity, 2) AS LineCost
FROM SaleItems si
JOIN Sales s ON s.InvoiceNumber = si.InvoiceNumber
WHERE s.Status = 'Completed';

-- Supplier payable = GRN totals - paid on GRN - later payments - purchase returns
DROP VIEW IF EXISTS vw_SupplierBalance;
CREATE VIEW vw_SupplierBalance AS
SELECT  sp.SupplierId, sp.SupplierName,
        IFNULL(g.Purchases, 0)  AS TotalPurchases,
        IFNULL(g.PaidOnGrn, 0) + IFNULL(p.Paid, 0) AS TotalPaid,
        IFNULL(r.Returns, 0)    AS TotalReturns,
        IFNULL(g.Purchases, 0) - IFNULL(g.PaidOnGrn, 0) - IFNULL(p.Paid, 0) - IFNULL(r.Returns, 0) AS Payable
FROM Suppliers sp
LEFT JOIN (SELECT SupplierId, SUM(TotalAmount) AS Purchases, SUM(PaidAmount) AS PaidOnGrn
           FROM GRN GROUP BY SupplierId) g ON g.SupplierId = sp.SupplierId
LEFT JOIN (SELECT SupplierId, SUM(Amount) AS Paid FROM SupplierPayments GROUP BY SupplierId) p ON p.SupplierId = sp.SupplierId
LEFT JOIN (SELECT SupplierId, SUM(TotalAmount) AS Returns FROM PurchaseReturns GROUP BY SupplierId) r ON r.SupplierId = sp.SupplierId;

-- ---------- Default data ----------
INSERT OR IGNORE INTO Customers (CustomerId, CustomerName, PhoneNumber, CreditLimit)
VALUES ('C0000', 'Walk-in Customer', '0000000000', 0);

INSERT INTO Categories (CategoryName)
SELECT v FROM (SELECT 'Mobile Phones' AS v UNION ALL SELECT 'Tablets' UNION ALL SELECT 'Smart Watches'
     UNION ALL SELECT 'Chargers' UNION ALL SELECT 'Cables' UNION ALL SELECT 'Earphones & Headsets'
     UNION ALL SELECT 'Back Covers & Cases' UNION ALL SELECT 'Screen Protectors' UNION ALL SELECT 'Power Banks'
     UNION ALL SELECT 'Memory Cards' UNION ALL SELECT 'Speakers' UNION ALL SELECT 'Spare Parts' UNION ALL SELECT 'Other Accessories')
WHERE NOT EXISTS (SELECT 1 FROM Categories);

INSERT INTO Brands (BrandName)
SELECT v FROM (SELECT 'Apple' AS v UNION ALL SELECT 'Samsung' UNION ALL SELECT 'Xiaomi' UNION ALL SELECT 'Redmi'
     UNION ALL SELECT 'Oppo' UNION ALL SELECT 'Vivo' UNION ALL SELECT 'Realme' UNION ALL SELECT 'Huawei'
     UNION ALL SELECT 'Honor' UNION ALL SELECT 'Nokia' UNION ALL SELECT 'Tecno' UNION ALL SELECT 'Infinix'
     UNION ALL SELECT 'Anker' UNION ALL SELECT 'JBL' UNION ALL SELECT 'Baseus' UNION ALL SELECT 'Generic')
WHERE NOT EXISTS (SELECT 1 FROM Brands);
