-- =====================================================================
--  PhonePOS - OPTIONAL demo data for testing (SQLite).
--  Run it with "DB Browser for SQLite" (Execute SQL tab) on a COPY of the
--  database, or on a fresh database. Do NOT run on your live shop data.
-- =====================================================================

INSERT OR IGNORE INTO Suppliers (SupplierId, SupplierName, ContactPerson, PhoneNumber, WhatsAppNumber, Address, Email) VALUES
 ('S0001', 'Lanka Mobile Distributors (Pvt) Ltd', 'Mr. Perera',   '0112345678', '0771234567', 'Main Street, Colombo 11', 'sales@lankamobile.lk'),
 ('S0002', 'Smart Accessories Wholesale',         'Mr. Fernando', '0812233445', '0712233445', 'Kandy Road, Kurunegala',  NULL);

INSERT OR IGNORE INTO Customers (CustomerId, CustomerName, PhoneNumber, WhatsAppNumber, Address, CreditLimit) VALUES
 ('C0001', 'Kasun Perera', '0779876543', '0779876543', 'Main Street, Gampaha', 100000),
 ('C0002', 'Nimali Silva', '0715556677', NULL,         'Negombo',               0);

WITH x(Id, Sku, Name, Brand, Cat, Model, Storage, Ram, Color, Cost, Sell, Whole, Warranty, MinS, Loc, Track, Stock) AS (VALUES
 ('P00001','PH-00001','Samsung Galaxy A15 6GB/128GB Black',  'Samsung','Mobile Phones',       'Galaxy A15',   '128GB','6GB','Black',      52000, 59900, 57000,12, 2,'Showcase 1',1,3),
 ('P00002','PH-00002','Apple iPhone 13 4GB/128GB Midnight', 'Apple',  'Mobile Phones',       'iPhone 13',    '128GB','4GB','Midnight',  165000,189000,182000,12, 1,'Showcase 1',1,2),
 ('P00003','PH-00003','Redmi Note 13 8GB/256GB Blue',       'Redmi',  'Mobile Phones',       'Note 13',      '256GB','8GB','Blue',       58000, 66500, 63500,12, 2,'Showcase 2',1,3),
 ('P00004','PH-00004','Oppo A18 4GB/64GB Glowing Blue',     'Oppo',   'Mobile Phones',       'A18',          '64GB', '4GB','Glowing Blue',33000, 38900, 37000,12, 2,'Showcase 2',1,2),
 ('P00005','PH-00005','Nokia 105 Dual SIM Charcoal',        'Nokia',  'Mobile Phones',       '105',          NULL,   NULL, 'Charcoal',    4800,  6200,  5800, 6, 3,'Showcase 3',1,0),
 ('P00006','PH-00006','Anker 20W USB-C Fast Charger',       'Anker',  'Chargers',            'A2633',        NULL,   NULL, 'White',       3200,  4500,  4100, 6, 5,'Rack A',    0,15),
 ('P00007','PH-00007','Baseus USB-C to Lightning Cable 1m', 'Baseus', 'Cables',              NULL,           NULL,   NULL, 'Black',       1400,  2200,  1950, 3, 5,'Rack A',    0,25),
 ('P00008','PH-00008','Tempered Glass - Galaxy A15',        'Generic','Screen Protectors',   'Galaxy A15',   NULL,   NULL, NULL,           250,   650,   500, 0,10,'Drawer 1',  0,40),
 ('P00009','PH-00009','Silicone Back Cover - iPhone 13',    'Generic','Back Covers & Cases', 'iPhone 13',    NULL,   NULL, 'Black',        450,  1200,   950, 0, 5,'Rack B',    0, 4),
 ('P00010','PH-00010','JBL Tune 110 Wired Earphones',       'JBL',    'Earphones & Headsets','Tune 110',     NULL,   NULL, 'Black',       2100,  3200,  2900, 6, 3,'Rack B',    0, 8))
INSERT INTO Products (ProductId, SKU, ProductName, BrandId, CategoryId, Model, Storage, Ram, Color, CostPrice, SellingPrice,
                      WholesalePrice, WarrantyMonths, MinimumStock, Location, TrackImei, CurrentStock)
SELECT x.Id, x.Sku, x.Name, b.BrandId, c.CategoryId, x.Model, x.Storage, x.Ram, x.Color, x.Cost, x.Sell, x.Whole,
       x.Warranty, x.MinS, x.Loc, x.Track, x.Stock
FROM x
JOIN Brands b ON b.BrandName = x.Brand
JOIN Categories c ON c.CategoryName = x.Cat
WHERE NOT EXISTS (SELECT 1 FROM Products p WHERE p.ProductId = x.Id OR p.SKU = x.Sku);

-- opening-stock phones with their IMEI numbers (stock of a phone = its 'In Stock' IMEIs)
WITH u(ProductId, Imei, Imei2) AS (VALUES
 ('P00001', '354678125260187', '354678121590835'),
 ('P00001', '354678120166132', '354678121860915'),
 ('P00001', '354678123909967', '354678120308247'),
 ('P00002', '353954116281941', NULL),
 ('P00002', '353954118219931', NULL),
 ('P00003', '862901075181905', '862901079378655'),
 ('P00003', '862901077975437', '862901072319482'),
 ('P00003', '862901077574917', '862901071862524'),
 ('P00004', '864123057601895', '864123055559798'),
 ('P00004', '864123057114717', '864123050497465'))
INSERT INTO ProductUnits (ProductId, Imei, Imei2, CostPrice)
SELECT u.ProductId, u.Imei, u.Imei2, p.CostPrice FROM u JOIN Products p ON p.ProductId = u.ProductId
WHERE NOT EXISTS (SELECT 1 FROM ProductUnits x WHERE x.Imei = u.Imei);

INSERT INTO StockMovements (ProductId, MovementType, Quantity, BalanceAfter, Reference, UserId)
SELECT p.ProductId, 'OPENING', p.CurrentStock, p.CurrentStock, 'Sample data', 'U0001'
FROM Products p
WHERE p.CurrentStock > 0 AND NOT EXISTS (SELECT 1 FROM StockMovements s WHERE s.ProductId = p.ProductId);
