namespace PhonePOS.Data;

/// <summary>
/// Dummy shop history for testing / training: more phones and accessories, customers, suppliers and users,
/// then about 90 days of GRNs, sales (all payment methods, phones sold by IMEI), installment plans and payments,
/// repairs, credit repayments, supplier payments, a purchase return, expenses and a held bill.
/// Dates are relative to today, so the dashboard and reports always have data.
/// Everything is written the same way the screens write it (stock movements, payments, IMEI units ...).
/// </summary>
public static class DemoData
{
    private sealed class Prod
    {
        public string Id, Name, Supplier, Tac;
        public decimal Cost, Sell, Whole;
        public bool Track;
        public int Warranty, Min, Target, Weight;
    }

    private sealed class Unit { public int UnitId; public string Imei; public decimal Cost; }

    private sealed class Line { public Prod P; public int Qty; public decimal Price, Discount; public Unit U; public decimal Total => Qty * Price - Discount; }

    public static void AddHistory(int days = 90) => Db.Transaction(tx => new Builder(tx, days).Run());

    private sealed class Builder
    {
        private readonly DbTx _tx;
        private readonly Random _r = new Random(2026);
        private readonly DateTime _start, _now = DateTime.Now;
        private readonly Dictionary<string, Prod> _prods = new Dictionary<string, Prod>();
        private readonly Dictionary<string, int> _stock = new Dictionary<string, int>();
        private readonly Dictionary<string, List<Unit>> _units = new Dictionary<string, List<Unit>>();
        private readonly HashSet<string> _imeis = new HashSet<string>();
        private readonly Dictionary<string, decimal> _limit = new Dictionary<string, decimal>();
        private readonly Dictionary<string, decimal> _owes = new Dictionary<string, decimal>();
        private readonly Dictionary<string, int> _points = new Dictionary<string, int>();
        private readonly List<(string Customer, decimal Amount, DateTime Date)> _credits = new List<(string, decimal, DateTime)>();
        private readonly List<(string Contract, DateTime Created, bool Defaulter)> _contracts = new List<(string, DateTime, bool)>();
        private readonly List<(string Customer, string Device, string Imei)> _soldPhones = new List<(string, string, string)>();
        private readonly List<(string Supplier, decimal Unpaid, DateTime Date)> _grnDebts = new List<(string, decimal, DateTime)>();
        private readonly string[] _cashiers = { "U0001", "U0002", "U0003" };
        private List<string> _customers;

        public Builder(DbTx tx, int days) { _tx = tx; _start = DateTime.Today.AddDays(-days); }

        private int R(int min, int maxInclusive) => _r.Next(min, maxInclusive + 1);
        private bool Chance(double p) => _r.NextDouble() < p;
        private T Pick<T>(IList<T> list) => list[_r.Next(list.Count)];

        public void Run()
        {
            var opening = _start.AddDays(-1).AddHours(9);
            // base demo data (SampleData.sql) was written "now" - move it to the start of the history
            _tx.Execute("UPDATE Products SET CreatedAt = @d", ("@d", opening));
            _tx.Execute("UPDATE ProductUnits SET AddedAt = @d", ("@d", opening));
            _tx.Execute("UPDATE StockMovements SET MovementDate = @d", ("@d", opening));
            _tx.Execute("UPDATE Customers SET CreatedAt = @d", ("@d", opening));
            _tx.Execute("UPDATE Suppliers SET CreatedAt = @d", ("@d", opening));

            AddUsers();
            AddSuppliersAndCustomers(opening);
            LoadBaseProducts();
            AddProducts(opening);

            // opening GRN for the new products
            foreach (var g in _prods.Values.Where(p => _stock[p.Id] == 0 && p.Id.CompareTo("P00010") > 0).GroupBy(p => p.Supplier))
                Grn(_start.AddHours(10), g.Key, g.Select(p => (p, p.Target)).ToList(), "Opening order");

            for (var day = _start; day <= DateTime.Today; day = day.AddDays(1))
            {
                if ((day - _start).Days % 7 == 3) Restock(day.AddHours(9.5));
                Expenses(day);
                SalesFor(day);
                RepairsFor(day);
                if (day == _start.AddDays(40)) PurchaseReturn(day.AddHours(16));
            }
            InstallmentPayments();
            CreditRepayments();
            SupplierPayments();
            HeldBill();

            foreach (var kv in _stock)
                _tx.Execute("UPDATE Products SET CurrentStock = @s WHERE ProductId = @p", ("@s", kv.Value), ("@p", kv.Key));
            foreach (var c in _customers)
                _tx.Execute("UPDATE Customers SET OutstandingBalance = @o, LoyaltyPoints = @l WHERE CustomerId = @c",
                    ("@o", _owes[c]), ("@l", _points[c]), ("@c", c));
        }

        // ------------------------------------------------------------------ master data

        private void AddUsers()
        {
            const string sql = @"INSERT OR IGNORE INTO Users (UserId, FullName, Username, PasswordHash, Role, Phone)
                                 VALUES (@id, @n, @u, @p, 'Cashier', @ph)";
            _tx.Execute(sql, ("@id", "U0003"), ("@n", "Nadeesha Kumari"), ("@u", "nadeesha"), ("@p", PasswordHasher.Hash("nadeesha123")), ("@ph", "0763344556"));
            _tx.Execute(sql, ("@id", "U0004"), ("@n", "Ruwan Technician"), ("@u", "ruwan"), ("@p", PasswordHasher.Hash("ruwan123")), ("@ph", "0779988776"));
        }

        private void AddSuppliersAndCustomers(DateTime when)
        {
            _tx.Execute(@"INSERT OR IGNORE INTO Suppliers (SupplierId, SupplierName, ContactPerson, PhoneNumber, WhatsAppNumber, Address, Email, CreatedAt) VALUES
                ('S0003', 'Apple World Lanka (Pvt) Ltd', 'Ms. Dilrukshi', '0114567890', '0774567890', 'Union Place, Colombo 02', 'orders@appleworld.lk', @d),
                ('S0004', 'Colombo Mobile Spare Parts',  'Mr. Rizwan',    '0112456789', '0752456789', 'Panchikawatta, Colombo 10', NULL, @d)", ("@d", when));
            var people = new (string Id, string Name, string Phone, string Address, decimal Limit)[]
            {
                ("C0003", "Sunil Jayasinghe",   "0771122334", "Thalgaswala",            50000),
                ("C0004", "Chamari Wickramage", "0712233445", "Gallinda, Thalgaswala",  0),
                ("C0005", "Ishara Madushanka",  "0763344551", "Elpitiya",               75000),
                ("C0006", "Dilini Hansika",     "0754455662", "Ambalangoda",            0),
                ("C0007", "Ruwan Pradeep",      "0705566773", "Pitigala",               40000),
                ("C0008", "Tharindu Lakshan",   "0786677884", "Thalgaswala",            0),
                ("C0009", "Nadeeka Priyadarshani","0717788995","Karandeniya",           60000),
                ("C0010", "Kavindu Sandaruwan", "0768899006", "Elpitiya",               0),
                ("C0011", "Samanthi Perera",    "0779900117", "Gallinda",               100000),
                ("C0012", "Mohamed Rizan",      "0750011228", "Ambalangoda",            0),
                ("C0013", "Lahiru Gunasekara",  "0721122339", "Baddegama",              50000),
                ("C0014", "Sanduni Rathnayake", "0742233440", "Thalgaswala",            0)
            };
            foreach (var c in people)
                _tx.Execute(@"INSERT OR IGNORE INTO Customers (CustomerId, CustomerName, PhoneNumber, WhatsAppNumber, Address, CreditLimit, CreatedAt)
                              VALUES (@id, @n, @p, @p, @a, @l, @d)",
                    ("@id", c.Id), ("@n", c.Name), ("@p", c.Phone), ("@a", c.Address), ("@l", c.Limit), ("@d", when.AddDays(R(0, 30))));
            _customers = _tx.Query("SELECT CustomerId, CreditLimit, OutstandingBalance, LoyaltyPoints FROM Customers WHERE CustomerId <> 'C0000'")
                .Rows.Cast<DataRow>().Select(r =>
                {
                    var id = Conv.Str(r["CustomerId"]);
                    _limit[id] = Conv.Dec(r["CreditLimit"]); _owes[id] = Conv.Dec(r["OutstandingBalance"]); _points[id] = Conv.Int(r["LoyaltyPoints"]);
                    return id;
                }).ToList();
        }

        private void LoadBaseProducts()
        {
            foreach (DataRow r in _tx.Query("SELECT * FROM Products").Rows)
            {
                var p = new Prod
                {
                    Id = Conv.Str(r["ProductId"]), Name = Conv.Str(r["ProductName"]), Cost = Conv.Dec(r["CostPrice"]),
                    Sell = Conv.Dec(r["SellingPrice"]), Whole = Conv.Dec(r["WholesalePrice"]), Track = Conv.Int(r["TrackImei"]) == 1,
                    Warranty = Conv.Int(r["WarrantyMonths"]), Min = Conv.Int(r["MinimumStock"])
                };
                p.Supplier = p.Track ? "S0001" : "S0002";
                p.Target = p.Track ? 4 : Math.Max(10, p.Min * 3);
                p.Weight = p.Track ? (p.Sell > 100000 ? 1 : 3) : 6;
                p.Tac = "35" + R(100000, 999999);
                _prods[p.Id] = p;
                _stock[p.Id] = Conv.Int(r["CurrentStock"]);
                _units[p.Id] = _tx.Query("SELECT UnitId, Imei, CostPrice FROM ProductUnits WHERE ProductId = @p AND Status = 'In Stock'", ("@p", p.Id))
                    .Rows.Cast<DataRow>().Select(u => new Unit { UnitId = Conv.Int(u["UnitId"]), Imei = Conv.Str(u["Imei"]), Cost = Conv.Dec(u["CostPrice"]) }).ToList();
            }
            foreach (DataRow r in _tx.Query("SELECT Imei, Imei2 FROM ProductUnits").Rows)
            {
                _imeis.Add(Conv.Str(r["Imei"]));
                if (r["Imei2"] != DBNull.Value) _imeis.Add(Conv.Str(r["Imei2"]));
            }
        }

        private void AddProducts(DateTime when)
        {
            var list = new (string Name, string Brand, string Cat, string Model, string Sto, string Ram, string Color, decimal Cost, decimal Sell, decimal Whole, int W, int Min, string Loc, bool Track, string Sup, int Weight)[]
            {
                ("Samsung Galaxy S24 8GB/256GB Onyx Black", "Samsung", "Mobile Phones", "Galaxy S24", "256GB", "8GB", "Onyx Black", 238000, 269000, 262000, 12, 1, "Showcase 1", true, "S0001", 1),
                ("Samsung Galaxy A05s 4GB/128GB Silver",    "Samsung", "Mobile Phones", "Galaxy A05s", "128GB", "4GB", "Silver",     30500,  35900,  34500, 12, 2, "Showcase 1", true, "S0001", 4),
                ("Apple iPhone 15 6GB/128GB Black",         "Apple",   "Mobile Phones", "iPhone 15",  "128GB", "6GB", "Black",      255000, 289000, 280000, 12, 1, "Showcase 1", true, "S0003", 1),
                ("Apple iPhone 12 (Used) 4GB/64GB White",   "Apple",   "Mobile Phones", "iPhone 12",  "64GB",  "4GB", "White",       98000, 118000, 112000,  3, 1, "Showcase 3", true, "S0003", 2),
                ("Xiaomi Redmi 13C 4GB/128GB Navy Blue",    "Xiaomi",  "Mobile Phones", "Redmi 13C",  "128GB", "4GB", "Navy Blue",   31000,  36500,  35000, 12, 2, "Showcase 2", true, "S0001", 4),
                ("Vivo Y28 8GB/128GB Gleaming Orange",      "Vivo",    "Mobile Phones", "Y28",        "128GB", "8GB", "Gleaming Orange", 46000, 53900, 51500, 12, 2, "Showcase 2", true, "S0001", 3),
                ("Realme C67 8GB/128GB Sunny Oasis",        "Realme",  "Mobile Phones", "C67",        "128GB", "8GB", "Sunny Oasis", 49000,  56900,  54500, 12, 2, "Showcase 2", true, "S0001", 3),
                ("Huawei nova 12i 8GB/128GB Black",         "Huawei",  "Mobile Phones", "nova 12i",   "128GB", "8GB", "Black",       52000,  59900,  57500, 12, 1, "Showcase 3", true, "S0001", 2),
                ("Honor X7b 8GB/256GB Emerald Green",       "Honor",   "Mobile Phones", "X7b",        "256GB", "8GB", "Emerald Green", 50000, 58500, 56000, 12, 1, "Showcase 3", true, "S0001", 2),
                ("Tecno Spark 20 8GB/256GB Gravity Black",  "Tecno",   "Mobile Phones", "Spark 20",   "256GB", "8GB", "Gravity Black", 36000, 42900, 41000, 12, 2, "Showcase 2", true, "S0001", 3),
                ("Infinix Hot 40i 8GB/256GB Starlit Black", "Infinix", "Mobile Phones", "Hot 40i",    "256GB", "8GB", "Starlit Black", 33500, 39900, 38000, 12, 2, "Showcase 2", true, "S0001", 3),
                ("Samsung Galaxy Tab A9 4GB/64GB Graphite", "Samsung", "Tablets",       "Galaxy Tab A9", "64GB", "4GB", "Graphite",   41000,  48500,  46500, 12, 1, "Showcase 3", true, "S0001", 1),
                ("Xiaomi Redmi Watch 4 Obsidian Black",     "Xiaomi",  "Smart Watches", "Redmi Watch 4", null,  null,  "Obsidian Black", 21000, 26500, 25000, 12, 1, "Showcase 3", true, "S0002", 1),
                ("Samsung 25W Super Fast Charger",          "Samsung", "Chargers",      "EP-TA800",   null, null, "White",    3800,  5200,  4800,  6,  5, "Rack A",   false, "S0002", 5),
                ("Anker PowerCore 10000mAh Power Bank",     "Anker",   "Power Banks",   "A1263",      null, null, "Black",    6200,  8500,  7900, 12,  3, "Rack A",   false, "S0002", 3),
                ("SanDisk Ultra 64GB microSD Card",         "Generic", "Memory Cards",  "SDSQUAB-064G", null, null, null,     1900,  2900,  2600, 12,  5, "Drawer 2", false, "S0002", 4),
                ("JBL Go 3 Bluetooth Speaker",              "JBL",     "Speakers",      "Go 3",       null, null, "Blue",     9800, 13500, 12800,  6,  2, "Rack B",   false, "S0002", 2),
                ("Tempered Glass - iPhone 15",              "Generic", "Screen Protectors", "iPhone 15", null, null, null,     300,   900,   700,  0, 10, "Drawer 1", false, "S0002", 6),
                ("Clear Case - Galaxy A15",                 "Generic", "Back Covers & Cases", "Galaxy A15", null, null, "Clear", 350, 990,   800,  0,  8, "Rack B",   false, "S0002", 6),
                ("Baseus USB-C to USB-C Cable 1m 60W",      "Baseus",  "Cables",        "CATKLF",     null, null, "Black",    1100,  1850,  1650,  3, 10, "Rack A",   false, "S0002", 6),
                ("Xiaomi Redmi Buds 5",                     "Xiaomi",  "Earphones & Headsets", "Buds 5", null, null, "Fusion White", 7200, 9900, 9400,  6,  3, "Rack B",   false, "S0002", 3),
                ("Car Phone Holder (Magnetic)",             "Generic", "Other Accessories", null,     null, null, "Black",     900,  1650,  1450,  0,  5, "Rack C",   false, "S0002", 3),
                ("Battery - Samsung A Series",              "Generic", "Spare Parts",   "EB-BA",      null, null, null,       2500,  4500,  4000,  3,  3, "Store",    false, "S0004", 1),
                ("Display - Redmi Note 13 (OLED)",          "Generic", "Spare Parts",   "Note 13",    null, null, null,       8500, 14500, 13500,  1,  2, "Store",    false, "S0004", 1)
            };
            foreach (var x in list)
            {
                var id = IdGenerator.Product(_tx);
                var sku = IdGenerator.Sku(_tx);
                _tx.Execute(@"INSERT INTO Products (ProductId, SKU, ProductName, BrandId, CategoryId, Model, Storage, Ram, Color, CostPrice, SellingPrice,
                                WholesalePrice, WarrantyMonths, MinimumStock, Location, TrackImei, CurrentStock, CreatedAt)
                              VALUES (@id, @sku, @n, (SELECT BrandId FROM Brands WHERE BrandName = @b), (SELECT CategoryId FROM Categories WHERE CategoryName = @c),
                                @m, @s, @ram, @col, @cp, @sp, @wp, @w, @min, @loc, @t, 0, @d)",
                    ("@id", id), ("@sku", sku), ("@n", x.Name), ("@b", x.Brand), ("@c", x.Cat), ("@m", x.Model), ("@s", x.Sto), ("@ram", x.Ram),
                    ("@col", x.Color), ("@cp", x.Cost), ("@sp", x.Sell), ("@wp", x.Whole), ("@w", x.W), ("@min", x.Min), ("@loc", x.Loc),
                    ("@t", x.Track), ("@d", when));
                _prods[id] = new Prod
                {
                    Id = id, Name = x.Name, Cost = x.Cost, Sell = x.Sell, Whole = x.Whole, Track = x.Track, Warranty = x.W, Min = x.Min,
                    Supplier = x.Sup, Weight = x.Weight, Target = x.Track ? (x.Sell > 100000 ? 2 : 4) : Math.Max(10, x.Min * 3), Tac = "35" + R(100000, 999999)
                };
                _stock[id] = 0;
                _units[id] = new List<Unit>();
            }
        }

        // ------------------------------------------------------------------ stock

        private string NewImei(Prod p)
        {
            while (true)
            {
                var b = p.Tac + string.Concat(Enumerable.Range(0, 6).Select(_ => _r.Next(10)));
                int sum = 0;
                for (int i = 0; i < 14; i++) { int d = b[13 - i] - '0'; if (i % 2 == 0) { d *= 2; if (d > 9) d -= 9; } sum += d; }
                var imei = b + ((10 - sum % 10) % 10);
                if (_imeis.Add(imei)) return imei;
            }
        }

        private void Move(string pid, string type, int qty, DateTime when, string reference, string user)
        {
            _stock[pid] += qty;
            _tx.Execute(@"INSERT INTO StockMovements (MovementDate, ProductId, MovementType, Quantity, BalanceAfter, Reference, UserId)
                          VALUES (@d, @p, @t, @q, @b, @r, @u)",
                ("@d", when), ("@p", pid), ("@t", type), ("@q", qty), ("@b", _stock[pid]), ("@r", reference), ("@u", user));
        }

        private void Grn(DateTime when, string supplier, List<(Prod P, int Qty)> items, string remarks)
        {
            items = items.Where(i => i.Qty > 0).ToList();
            if (items.Count == 0) return;
            var no = IdGenerator.Grn(_tx);
            var total = items.Sum(i => i.Qty * i.P.Cost);
            var paid = Chance(0.5) ? total : Math.Round(total * (decimal)(R(0, 6) / 10.0) / 1000m) * 1000m;
            _tx.Execute(@"INSERT INTO GRN (GRNNumber, GRNDate, SupplierId, SupplierInvoiceNo, TotalAmount, PaidAmount, Remarks, UserId, CreatedAt)
                          VALUES (@g, @d, @s, @si, @t, @p, @r, 'U0001', @d)",
                ("@g", no), ("@d", when), ("@s", supplier), ("@si", "SI-" + R(10000, 99999)), ("@t", total), ("@p", paid), ("@r", remarks));
            if (total - paid > 0) _grnDebts.Add((supplier, total - paid, when));
            foreach (var (p, qty) in items)
            {
                string imeiText = null;
                if (p.Track)
                {
                    var lines = new List<string>();
                    for (int i = 0; i < qty; i++)
                    {
                        var imei = NewImei(p);
                        var imei2 = p.Name.Contains("Watch") || p.Name.Contains("Tab") || p.Name.Contains("iPhone") ? null : NewImei(p);
                        var unitId = Conv.Int(_tx.Scalar(@"INSERT INTO ProductUnits (ProductId, Imei, Imei2, CostPrice, GRNNumber, AddedAt)
                                                           VALUES (@p, @i, @i2, @c, @g, @d) RETURNING UnitId",
                            ("@p", p.Id), ("@i", imei), ("@i2", (object)imei2 ?? DBNull.Value), ("@c", p.Cost), ("@g", no), ("@d", when)));
                        _units[p.Id].Add(new Unit { UnitId = unitId, Imei = imei, Cost = p.Cost });
                        lines.Add(imei2 == null ? imei : imei + "/" + imei2);
                    }
                    imeiText = string.Join("\n", lines);
                }
                _tx.Execute(@"INSERT INTO GRNItems (GRNNumber, ProductId, StockBefore, Quantity, CostPrice, SellingPrice, WholesalePrice, LineTotal, Imeis)
                              VALUES (@g, @p, @b, @q, @c, @s, @w, @l, @im)",
                    ("@g", no), ("@p", p.Id), ("@b", _stock[p.Id]), ("@q", qty), ("@c", p.Cost), ("@s", p.Sell), ("@w", p.Whole),
                    ("@l", qty * p.Cost), ("@im", (object)imeiText ?? DBNull.Value));
                Move(p.Id, "GRN", qty, when, no, "U0001");
            }
        }

        private void Restock(DateTime when)
        {
            var need = _prods.Values.Where(p => _stock[p.Id] <= p.Min).ToList();
            foreach (var g in need.GroupBy(p => p.Supplier))
                Grn(when, g.Key, g.Select(p => (p, p.Target - _stock[p.Id])).ToList(), "Weekly order");
        }

        // ------------------------------------------------------------------ sales

        private Prod WeightedPick(IEnumerable<Prod> candidates)
        {
            var list = candidates.ToList();
            if (list.Count == 0) return null;
            int total = list.Sum(p => p.Weight), x = _r.Next(total);
            foreach (var p in list) { x -= p.Weight; if (x < 0) return p; }
            return list[list.Count - 1];
        }

        private void SalesFor(DateTime day)
        {
            int count = day.DayOfWeek == DayOfWeek.Saturday || day.DayOfWeek == DayOfWeek.Sunday ? R(6, 11) : R(3, 8);
            var times = new List<DateTime>();
            for (int i = 0; i < count; i++)
            {
                var t = day.AddMinutes(R(8 * 60 + 30, 19 * 60 + 30));
                if (day == DateTime.Today)
                {
                    if (t > _now.AddMinutes(-5)) t = _now.AddMinutes(-R(5, Math.Max(6, (int)(_now - day).TotalMinutes)));
                    if (t < day) t = day.AddMinutes(R(1, 30));
                }
                times.Add(t);
            }
            foreach (var t in times.OrderBy(x => x)) Sale(t);
        }

        private void Sale(DateTime when)
        {
            var lines = new List<Line>();
            bool phone = Chance(0.35);
            if (phone)
            {
                var p = WeightedPick(_prods.Values.Where(x => x.Track && _units[x.Id].Count > 0));
                if (p != null)
                {
                    var u = _units[p.Id][_r.Next(_units[p.Id].Count)];
                    _units[p.Id].Remove(u);
                    lines.Add(new Line { P = p, Qty = 1, Price = p.Sell, U = u, Discount = Chance(0.3) ? Pick(new[] { 500m, 1000m, 1500m, 2000m }) : 0 });
                }
                else phone = false;
            }
            int accessories = phone ? R(0, 2) : R(1, 3);
            for (int i = 0; i < accessories; i++)
            {
                var p = WeightedPick(_prods.Values.Where(x => !x.Track && _stock[x.Id] - lines.Where(l => l.P == x).Sum(l => l.Qty) > 0 && lines.All(l => l.P != x)));
                if (p == null) break;
                int qty = Math.Min(_stock[p.Id], p.Sell < 2000 && Chance(0.3) ? 2 : 1);
                lines.Add(new Line { P = p, Qty = qty, Price = p.Sell, Discount = Chance(0.1) ? Pick(new[] { 50m, 100m }) : 0 });
            }
            if (lines.Count == 0) return;

            var sub = lines.Sum(l => l.Qty * l.Price);
            var itemDisc = lines.Sum(l => l.Discount);
            var billDisc = sub - itemDisc > 2000 && Chance(0.08) ? Pick(new[] { 100m, 200m }) : 0m;
            var net = sub - itemDisc - billDisc;
            var user = Pick(_cashiers);
            string customer = Chance(phone ? 0.5 : 0.25) ? Pick(_customers) : Constants.WalkInCustomerId;
            bool registered = customer != Constants.WalkInCustomerId;

            var payments = new List<(string M, decimal A, string Ref)>();
            string method; decimal tendered, change = 0, credit = 0; string approved = null;
            (decimal Down, int Months)? plan = null;
            if (registered && phone && net >= 20000 && Chance(0.18))
            {
                method = "Installment";
                var down = Math.Round(net * (decimal)(R(20, 35) / 100.0) / 1000m) * 1000m;
                plan = (down, Pick(new[] { 3, 6, 6, 10 }));
                tendered = down;
                if (down > 0) payments.Add(("Cash", down, "Down payment"));
                payments.Add(("Installment", net - down, null));
            }
            else if (registered && _limit[customer] > 0 && Chance(0.15))
            {
                method = "Credit";
                var paid = Math.Min(net, Math.Round(net * (decimal)(R(0, 5) / 10.0) / 500m) * 500m);
                credit = net - paid;
                tendered = paid;
                if (paid > 0) payments.Add(("Cash", paid, "Advance"));
                if (credit > 0) payments.Add(("Credit", credit, null));
                approved = _owes[customer] + credit > _limit[customer] ? "admin" : "Within limit";
            }
            else
            {
                var x = _r.NextDouble();
                method = x < 0.58 ? "Cash" : x < 0.8 ? "Card" : x < 0.94 ? "QR Pay" : "Bank Transfer";
                if (method == "Cash")
                {
                    var step = net >= 5000 ? 1000m : 100m;
                    tendered = Chance(0.4) ? net : Math.Ceiling(net / step) * step + (Chance(0.3) ? step : 0);
                    change = tendered - net;
                    payments.Add(("Cash", net, null));
                }
                else
                {
                    tendered = net;
                    payments.Add((method, net, method == "Card" ? R(1000, 9999).ToString() : method == "QR Pay" ? "LQR-" + R(10000, 99999) : "BT-" + R(100000, 999999)));
                }
            }
            int points = !registered ? 0 : plan != null ? (int)Math.Floor(plan.Value.Down / Constants.RupeesPerPoint)
                                                        : (int)Math.Floor((net - credit) / Constants.RupeesPerPoint);
            var inv = IdGenerator.Invoice(_tx);
            var payRef = string.Join(", ", payments.Where(p => p.Ref != null && p.Ref != "Advance" && p.Ref != "Down payment").Select(p => p.Ref));
            _tx.Execute(@"INSERT INTO Sales (InvoiceNumber, SaleDate, UserId, CustomerId, PriceType, SubTotal, ItemDiscount, BillDiscount, NetTotal,
                            TenderedAmount, ChangeAmount, CreditAmount, PaymentMethod, PaymentReference, CreditApprovedBy, PointsEarned, Status)
                          VALUES (@i, @d, @u, @c, 'Retail', @st, @id, @bd, @n, @t, @ch, @cr, @pm, @pr, @ap, @pts, 'Completed')",
                ("@i", inv), ("@d", when), ("@u", user), ("@c", customer), ("@st", sub), ("@id", itemDisc), ("@bd", billDisc), ("@n", net),
                ("@t", tendered), ("@ch", change), ("@cr", credit), ("@pm", method), ("@pr", Conv.DbNullIfEmpty(payRef)),
                ("@ap", (object)approved ?? DBNull.Value), ("@pts", points));
            foreach (var l in lines)
            {
                if (l.U != null)
                {
                    _tx.Execute("UPDATE ProductUnits SET Status = 'Sold', InvoiceNumber = @i, SoldAt = @d WHERE UnitId = @u",
                        ("@i", inv), ("@d", when), ("@u", l.U.UnitId));
                    _soldPhones.Add((registered ? customer : null, l.P.Name, l.U.Imei));
                }
                _tx.Execute(@"INSERT INTO SaleItems (InvoiceNumber, ProductId, Quantity, UnitPrice, CostPrice, DiscountAmount, LineTotal, UnitId, Imei, WarrantyMonths)
                              VALUES (@i, @p, @q, @u, @c, @d, @l, @un, @im, @w)",
                    ("@i", inv), ("@p", l.P.Id), ("@q", l.Qty), ("@u", l.Price), ("@c", l.U?.Cost ?? l.P.Cost), ("@d", l.Discount), ("@l", l.Total),
                    ("@un", l.U != null ? (object)l.U.UnitId : DBNull.Value), ("@im", l.U != null ? (object)l.U.Imei : DBNull.Value), ("@w", l.P.Warranty));
                Move(l.P.Id, "SALE", -l.Qty, when, inv, user);
            }
            foreach (var p in payments)
                _tx.Execute("INSERT INTO SalePayments (InvoiceNumber, Method, Amount, Reference) VALUES (@i, @m, @a, @r)",
                    ("@i", inv), ("@m", p.M), ("@a", p.A), ("@r", Conv.DbNullIfEmpty(p.Ref)));
            if (registered) _points[customer] += points;
            if (credit > 0) { _owes[customer] += credit; _credits.Add((customer, credit, when)); }
            if (plan != null) Contract(inv, customer, net, plan.Value.Down, 10m, plan.Value.Months, when, user);
        }

        // ------------------------------------------------------------------ installments

        private void Contract(string inv, string customer, decimal net, decimal down, decimal rate, int months, DateTime when, string user)
        {
            var loan = net - down;
            var payable = Math.Round(loan * (1 + rate / 100m), 2);
            var monthly = Math.Round(payable / months, 2);
            var id = IdGenerator.Contract(_tx);
            _tx.Execute(@"INSERT INTO InstallmentContracts (ContractId, CreatedAt, InvoiceNumber, CustomerId, BillTotal, DownPayment, LoanAmount, InterestRate,
                            TotalPayable, Months, MonthlyAmount, UserId)
                          VALUES (@k, @d, @i, @c, @b, @dp, @l, @r, @p, @m, @mo, @u)",
                ("@k", id), ("@d", when), ("@i", inv), ("@c", customer), ("@b", net), ("@dp", down), ("@l", loan), ("@r", rate),
                ("@p", payable), ("@m", months), ("@mo", monthly), ("@u", user));
            for (int n = 1; n <= months; n++)
                _tx.Execute("INSERT INTO InstallmentSchedule (ContractId, InstallmentNo, DueDate, Amount) VALUES (@k, @n, @d, @a)",
                    ("@k", id), ("@n", n), ("@d", when.Date.AddMonths(n)), ("@a", n < months ? monthly : payable - monthly * (months - 1)));
            _contracts.Add((id, when, _contracts.Count % 4 == 1));   // every 4th plan: customer stops paying (overdue)
        }

        private void InstallmentPayments()
        {
            foreach (var (id, _, defaulter) in _contracts)
            {
                var rows = _tx.Query("SELECT Id, InstallmentNo, DueDate, Amount FROM InstallmentSchedule WHERE ContractId = @k ORDER BY InstallmentNo", ("@k", id));
                foreach (DataRow s in rows.Rows)
                {
                    var due = Conv.Date(s["DueDate"]) ?? DateTime.Today;
                    if (defaulter && Conv.Int(s["InstallmentNo"]) > 1) break;
                    var payDate = due.AddDays(R(-4, 3)).AddHours(R(9, 18));
                    if (payDate.Date > DateTime.Today || (payDate.Date == DateTime.Today && payDate > _now)) break;
                    var amount = Conv.Dec(s["Amount"]);
                    _tx.Execute("INSERT INTO InstallmentPayments (ContractId, PaymentDate, Amount, Method, Reference, UserId) VALUES (@k, @d, @a, @m, NULL, @u)",
                        ("@k", id), ("@d", payDate), ("@a", amount), ("@m", Chance(0.8) ? "Cash" : "Card"), ("@u", Pick(_cashiers)));
                    _tx.Execute("UPDATE InstallmentSchedule SET PaidAmount = Amount, PaidDate = @d WHERE Id = @id", ("@d", payDate), ("@id", s["Id"]));
                    _tx.Execute(@"UPDATE InstallmentContracts SET PaidAmount = ROUND(PaidAmount + @a, 2),
                                    Status = CASE WHEN ROUND(PaidAmount + @a, 2) >= TotalPayable - 0.01 THEN 'Completed' ELSE 'Active' END
                                  WHERE ContractId = @k", ("@a", amount), ("@k", id));
                }
            }
        }

        // ------------------------------------------------------------------ money in / out

        private void CreditRepayments()
        {
            foreach (var (c, amount, date) in _credits)
            {
                if (!Chance(0.65)) continue;
                var payDate = date.AddDays(R(5, 25)).AddHours(R(0, 3));
                if (payDate > _now) continue;
                var pay = Chance(0.6) ? amount : Math.Round(amount / 2m / 100m) * 100m;
                pay = Math.Min(pay, _owes[c]);
                if (pay <= 0) continue;
                _tx.Execute("INSERT INTO CustomerPayments (CustomerId, PaymentDate, Amount, Method, Remarks, UserId) VALUES (@c, @d, @a, 'Cash', 'Credit settlement', 'U0001')",
                    ("@c", c), ("@d", payDate), ("@a", pay));
                _owes[c] -= pay;
            }
        }

        private void SupplierPayments()
        {
            foreach (var (s, unpaid, date) in _grnDebts)
            {
                var payDate = date.AddDays(R(7, 20));
                if (payDate > _now || !Chance(0.75)) continue;
                var pay = Chance(0.6) ? unpaid : Math.Round(unpaid / 2m / 1000m) * 1000m;
                if (pay <= 0) continue;
                _tx.Execute("INSERT INTO SupplierPayments (SupplierId, PaymentDate, Amount, Method, Remarks, UserId) VALUES (@s, @d, @a, @m, 'GRN settlement', 'U0001')",
                    ("@s", s), ("@d", payDate), ("@a", pay), ("@m", Chance(0.5) ? "Bank Transfer" : "Cash"));
            }
        }

        private void Expenses(DateTime day)
        {
            void E(string cat, string desc, decimal amount, int hour) =>
                _tx.Execute("INSERT INTO Expenses (ExpenseDate, Category, Description, Amount, UserId) VALUES (@d, @c, @x, @a, 'U0001')",
                    ("@d", day.AddHours(hour)), ("@c", cat), ("@x", desc), ("@a", amount));
            if (day == DateTime.Today && _now.Hour < 18) return;
            if (day.Day == 1) E("Rent", "Shop rent - " + day.ToString("MMMM"), 45000, 10);
            if (day.Day == 5) E("Electricity", "CEB bill", R(85, 135) * 100, 11);
            if (day.Day == 6) E("Internet / Phone", "Fibre + mobile packages", 3990, 11);
            if (day.Day == 7) E("Water", "Water bill", R(10, 20) * 100, 11);
            if (day.Day == 28) E("Salaries", "Staff salaries - " + day.ToString("MMMM"), 85000, 18);
            if (day.DayOfWeek == DayOfWeek.Monday) E("Tea & Refreshments", "Tea, sugar, snacks", R(8, 15) * 100, 9);
            if (day.DayOfWeek == DayOfWeek.Thursday) E("Transport", "Delivery / bus fare", R(10, 25) * 100, 15);
        }

        // ------------------------------------------------------------------ repairs

        private void RepairsFor(DateTime day)
        {
            if (!Chance(0.55)) return;
            var created = day.AddMinutes(R(9 * 60, 18 * 60));
            if (created > _now) return;
            var faults = new (string Problem, int Min, int Max)[]
            {
                ("Screen broken - display replacement", 6500, 18500), ("Battery drains fast - battery replacement", 3500, 6500),
                ("Charging port not working", 1500, 3500), ("Phone not turning on", 2500, 8000), ("Water damage - cleaning", 2000, 5000),
                ("Speaker / mic not working", 1500, 3000), ("Back glass broken", 3000, 9000), ("Software update / FRP unlock", 1000, 2500),
                ("Camera not focusing", 3000, 7500), ("Network / SIM not detected", 2000, 4500)
            };
            var devices = new[] { "Samsung Galaxy A12", "Samsung Galaxy A32", "iPhone 11", "iPhone XR", "Redmi Note 10", "Redmi 9A", "Oppo A54",
                                  "Vivo Y20", "Huawei Y9 Prime", "Realme C25", "Nokia G20", "Tecno Spark 10" };
            var f = Pick(faults);
            string customer = Pick(_customers), device = Pick(devices), imei = null;
            var ours = _soldPhones.Where(x => x.Customer != null).ToList();
            if (ours.Count > 0 && Chance(0.25))
            {
                var s = Pick(ours);
                customer = s.Customer; device = s.Device; imei = s.Imei;
            }
            var estimate = Math.Round(R(f.Min, f.Max) / 500m) * 500m;
            var advance = Chance(0.5) ? Math.Min(estimate, Pick(new[] { 500m, 1000m, 2000m })) : 0m;
            var age = (DateTime.Today - day).Days;
            string status;
            var x2 = _r.NextDouble();
            if (age > 7) status = x2 < 0.85 ? "Delivered" : x2 < 0.9 ? "Cancelled" : "Completed";
            else if (age >= 3) status = x2 < 0.2 ? "Delivered" : x2 < 0.6 ? "Completed" : "In Progress";
            else status = x2 < 0.5 ? "Pending" : "In Progress";
            var expected = day.AddDays(R(1, 4));
            if (age <= 3 && Chance(0.2)) expected = day.AddDays(1);   // some jobs are late
            DateTime? completed = status == "Completed" || status == "Delivered" ? created.AddDays(R(1, 3)) : (DateTime?)null;
            if (completed > _now) completed = _now.AddMinutes(-30);
            DateTime? delivered = status == "Delivered" ? completed.Value.AddDays(R(0, 3)).AddHours(R(0, 2)) : (DateTime?)null;
            if (delivered > _now) delivered = _now.AddMinutes(-10);
            var actual = completed != null ? estimate + Pick(new[] { 0m, 0m, 500m, -500m, 1000m }) : 0m;
            if (actual < 0) actual = estimate;
            var balance = status == "Delivered" ? Math.Max(0, actual - advance) : 0m;

            var id = IdGenerator.Repair(_tx);
            var accessories = Pick(new[] { "", "Back cover", "SIM tray, back cover", "Charger", "Memory card", "" });
            _tx.Execute(@"INSERT INTO Repairs (RepairId, CreatedAt, CustomerId, Device, Imei, Accessories, Condition, Problem, TechnicianId, CostEstimate,
                            ActualCost, AdvancePayment, BalancePaid, ExpectedDate, Status, CompletedAt, DeliveredAt, Notes, UserId)
                          VALUES (@id, @d, @c, @dev, @im, @acc, @cond, @p, 'U0004', @e, @a, @adv, @bal, @x, @s, @cd, @dd, NULL, @u)",
                ("@id", id), ("@d", created), ("@c", customer), ("@dev", device), ("@im", (object)imei ?? DBNull.Value),
                ("@acc", Conv.DbNullIfEmpty(accessories)), ("@cond", Pick(new[] { "Minor scratches", "Screen cracked", "Good condition", "Back dented", "" })),
                ("@p", f.Problem), ("@e", estimate), ("@a", actual), ("@adv", advance), ("@bal", balance), ("@x", expected.Date), ("@s", status),
                ("@cd", (object)completed ?? DBNull.Value), ("@dd", (object)delivered ?? DBNull.Value), ("@u", Pick(_cashiers)));
            if (advance > 0)
                _tx.Execute("INSERT INTO RepairPayments (RepairId, PaymentDate, PaymentType, Amount, Method, UserId) VALUES (@r, @d, 'Advance', @a, 'Cash', 'U0001')",
                    ("@r", id), ("@d", created), ("@a", advance));
            if (balance > 0)
                _tx.Execute("INSERT INTO RepairPayments (RepairId, PaymentDate, PaymentType, Amount, Method, UserId) VALUES (@r, @d, 'Final', @a, @m, 'U0001')",
                    ("@r", id), ("@d", delivered), ("@a", balance), ("@m", Chance(0.8) ? "Cash" : "Card"));
        }

        // ------------------------------------------------------------------ others

        private void PurchaseReturn(DateTime when)
        {
            var p = _prods.Values.FirstOrDefault(x => x.Track && x.Supplier == "S0001" && _units[x.Id].Count > 1);
            if (p == null) return;
            var row = _tx.Row(@"SELECT UnitId, Imei, CostPrice, GRNNumber FROM ProductUnits
                                WHERE ProductId = @p AND Status = 'In Stock' AND GRNNumber IS NOT NULL AND AddedAt <= @d ORDER BY UnitId LIMIT 1",
                ("@p", p.Id), ("@d", when));
            if (row == null) return;
            var unitId = Conv.Int(row["UnitId"]);
            var cost = Conv.Dec(row["CostPrice"]);
            var no = IdGenerator.PurchaseReturn(_tx);
            _tx.Execute(@"INSERT INTO PurchaseReturns (ReturnNumber, ReturnDate, SupplierId, GRNNumber, TotalAmount, Reason, UserId)
                          VALUES (@n, @d, 'S0001', @g, @t, 'Faulty unit - display flickering (DOA)', 'U0001')",
                ("@n", no), ("@d", when), ("@g", row["GRNNumber"]), ("@t", cost));
            _tx.Execute("INSERT INTO PurchaseReturnItems (ReturnNumber, ProductId, Quantity, CostPrice, LineTotal, Imeis) VALUES (@n, @p, 1, @c, @c, @im)",
                ("@n", no), ("@p", p.Id), ("@c", cost), ("@im", row["Imei"]));
            _tx.Execute("UPDATE ProductUnits SET Status = 'Returned', SoldAt = @d, InvoiceNumber = @n WHERE UnitId = @u", ("@d", when), ("@n", no), ("@u", unitId));
            _units[p.Id].RemoveAll(u => u.UnitId == unitId);
            Move(p.Id, "PURCHASE_RETURN", -1, when, no, "U0001");
        }

        private void HeldBill()
        {
            var p = _prods.Values.Where(x => !x.Track && _stock[x.Id] > 1).OrderBy(x => x.Id).FirstOrDefault();
            if (p == null) return;
            var id = Conv.Int(_tx.Scalar(@"INSERT INTO HeldBills (HoldDate, UserId, CustomerId, PriceType, BillDiscount, Note)
                                          VALUES (@d, 'U0002', @c, 'Retail', 0, 'Customer will come back after lunch') RETURNING HoldId",
                ("@d", _now.AddMinutes(-20)), ("@c", _customers[0])));
            _tx.Execute("INSERT INTO HeldBillItems (HoldId, ProductId, Quantity, UnitPrice, DiscountAmount) VALUES (@h, @p, 1, @u, 0)",
                ("@h", id), ("@p", p.Id), ("@u", p.Sell));
        }
    }
}
