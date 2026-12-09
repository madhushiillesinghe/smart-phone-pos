namespace PhonePOS.Data;

/// <summary>Shared queries used by several forms.</summary>
public static class Repo
{
    public static DataTable Brands() => Db.Query("SELECT BrandId, BrandName FROM Brands ORDER BY BrandName");
    public static DataTable Categories() => Db.Query("SELECT CategoryId, CategoryName FROM Categories ORDER BY CategoryName");

    public static DataTable Suppliers() => Db.Query(
        "SELECT SupplierId, SupplierName || ' (' || SupplierId || ')' AS Display FROM Suppliers WHERE IsActive = 1 ORDER BY SupplierName");

    public static DataTable Customers() => Db.Query(
        @"SELECT CustomerId, CASE WHEN CustomerId = 'C0000' THEN CustomerName
                 ELSE CustomerName || ' - ' || PhoneNumber END AS Display
          FROM Customers WHERE IsActive = 1
          ORDER BY CASE WHEN CustomerId = 'C0000' THEN 0 ELSE 1 END, CustomerName");

    public const string ProductSelect = @"
        SELECT p.ProductId AS [Product ID], p.SKU, p.ProductName AS [Product Name],
               b.BrandName AS Brand, p.Model, c.CategoryName AS Category,
               p.Storage, p.Ram AS RAM, p.Color,
               CASE WHEN p.TrackImei = 1 THEN 'Yes' ELSE '' END AS IMEI,
               p.CurrentStock AS Stock, p.SellingPrice AS [Selling Price], p.WholesalePrice AS [Wholesale Price],
               p.CostPrice AS [Cost Price], p.WarrantyMonths AS [Warranty (M)], p.MinimumStock AS [Min Stock],
               p.Location
        FROM Products p
        JOIN Brands b ON b.BrandId = p.BrandId
        JOIN Categories c ON c.CategoryId = p.CategoryId";

    /// <summary>
    /// mode: All / Name / Model / SKU / IMEI.  stockFilter: All / Low / Out.
    /// </summary>
    public static DataTable SearchProducts(string text, string mode = "All", int? brandId = null,
        int? categoryId = null, string stockFilter = "All", int top = 200)
    {
        text = (text ?? "").Trim();
        var like = "%" + EscapeLike(text) + "%";
        var sql = ProductSelect + @"
        WHERE p.IsActive = 1
          AND (@q = ''
               OR (@mode IN ('All', 'Name') AND p.ProductName LIKE @like ESCAPE '\')
               OR (@mode IN ('All', 'Model') AND p.Model LIKE @like ESCAPE '\')
               OR (@mode IN ('All', 'SKU') AND p.SKU LIKE @like ESCAPE '\')
               OR (@mode = 'All' AND (b.BrandName LIKE @like ESCAPE '\' OR p.Color LIKE @like ESCAPE '\'
                                      OR (b.BrandName || ' ' || IFNULL(p.Model, '')) LIKE @like ESCAPE '\'))
               OR (@mode IN ('All', 'IMEI') AND EXISTS (SELECT 1 FROM ProductUnits u WHERE u.ProductId = p.ProductId
                        AND u.Status = 'In Stock' AND (u.Imei LIKE @like ESCAPE '\' OR u.Imei2 LIKE @like ESCAPE '\'))))
          AND (@brand IS NULL OR p.BrandId = @brand)
          AND (@cat IS NULL OR p.CategoryId = @cat)
          AND (@stock = 'All'
               OR (@stock = 'Low' AND p.CurrentStock > 0 AND p.CurrentStock <= p.MinimumStock)
               OR (@stock = 'Out' AND p.CurrentStock <= 0))
        ORDER BY p.ProductName
        LIMIT @top";
        return Db.Query(sql, ("@top", top), ("@q", text), ("@mode", mode), ("@like", like),
            ("@brand", brandId.HasValue ? (object)brandId.Value : null),
            ("@cat", categoryId.HasValue ? (object)categoryId.Value : null),
            ("@stock", stockFilter));
    }

    public static DataRow Product(string productId) => Db.Row(
        @"SELECT p.*, b.BrandName, c.CategoryName
          FROM Products p
          JOIN Brands b ON b.BrandId = p.BrandId
          JOIN Categories c ON c.CategoryId = p.CategoryId
          WHERE p.ProductId = @id", ("@id", productId));

    /// <summary>Finds an active product by exact SKU / product ID / model (barcode scan).</summary>
    public static string FindExact(string code)
    {
        code = (code ?? "").Trim();
        if (code.Length == 0) return null;
        return Conv.Str(Db.Scalar(
            @"SELECT ProductId FROM Products WHERE IsActive = 1 AND (SKU = @c OR ProductId = @c COLLATE NOCASE)
              ORDER BY CASE WHEN SKU = @c THEN 0 ELSE 1 END LIMIT 1", ("@c", code)));
    }

    // ------------------------------------------------------------------ IMEI units

    public static bool TracksImei(string productId) =>
        Db.Int("SELECT TrackImei FROM Products WHERE ProductId = @id", ("@id", productId)) == 1;

    /// <summary>An in-stock phone by IMEI 1 or IMEI 2 (exact).</summary>
    public static DataRow FindUnitInStock(string imei)
    {
        imei = (imei ?? "").Trim();
        if (imei.Length == 0) return null;
        return Db.Row(
            @"SELECT u.UnitId, u.ProductId, u.Imei, u.Imei2, u.CostPrice
              FROM ProductUnits u JOIN Products p ON p.ProductId = u.ProductId
              WHERE u.Status = 'In Stock' AND p.IsActive = 1 AND (u.Imei = @i OR u.Imei2 = @i COLLATE NOCASE)
              LIMIT 1", ("@i", imei));
    }

    public static DataTable UnitsInStock(string productId) => Db.Query(
        @"SELECT UnitId, Imei AS [IMEI 1], IFNULL(Imei2, '') AS [IMEI 2], CostPrice AS Cost,
                 IFNULL(GRNNumber, '') AS GRN, AddedAt AS Added
          FROM ProductUnits WHERE ProductId = @p AND Status = 'In Stock' ORDER BY UnitId", ("@p", productId));

    /// <summary>Splits pasted / scanned text into IMEIs (one per line; "imei1/imei2" or "imei1,imei2" pairs allowed).</summary>
    public static List<(string Imei, string Imei2)> ParseImeis(string text)
    {
        var list = new List<(string, string)>();
        foreach (var raw in (text ?? "").Split(new[] { '\r', '\n', ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = raw.Split(new[] { '/', ',', '\t', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) continue;
            list.Add((parts[0].Trim().ToUpperInvariant(), parts.Length > 1 ? parts[1].Trim().ToUpperInvariant() : null));
        }
        return list;
    }

    /// <summary>Checks a list of IMEIs: format, duplicates in the list and in the database. Returns an error or null.</summary>
    public static string CheckNewImeis(List<(string Imei, string Imei2)> imeis)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (i1, i2) in imeis)
        {
            foreach (var i in new[] { i1, i2 })
            {
                if (string.IsNullOrEmpty(i)) continue;
                if (i.Length < 5 || i.Length > 20 || !i.All(char.IsLetterOrDigit))
                    return $"'{i}' is not a valid IMEI / serial number (5-20 letters or digits).";
                if (!seen.Add(i)) return $"IMEI {i} is entered twice.";
                if (Db.Int("SELECT COUNT(*) FROM ProductUnits WHERE Imei = @i OR Imei2 = @i COLLATE NOCASE", ("@i", i)) > 0)
                    return $"IMEI {i} is already in the system.";
            }
        }
        return null;
    }

    /// <summary>True when a 15-digit IMEI passes the Luhn check (used only for a warning).</summary>
    public static bool LooksLikeImei(string imei)
    {
        if (imei == null || imei.Length != 15 || !imei.All(char.IsDigit)) return false;
        int sum = 0;
        for (int i = 0; i < 15; i++)
        {
            int d = imei[14 - i] - '0';
            if (i % 2 == 1) { d *= 2; if (d > 9) d -= 9; }
            sum += d;
        }
        return sum % 10 == 0;
    }

    public static void AddUnits(DbTx tx, string productId, List<(string Imei, string Imei2)> imeis, decimal cost, string grn)
    {
        foreach (var (i1, i2) in imeis)
            tx.Execute(@"INSERT INTO ProductUnits (ProductId, Imei, Imei2, CostPrice, GRNNumber) VALUES (@p, @i, @i2, @c, @g)",
                ("@p", productId), ("@i", i1), ("@i2", Conv.DbNullIfEmpty(i2)), ("@c", cost), ("@g", grn));
    }

    public static string JoinImeis(List<(string Imei, string Imei2)> imeis) =>
        string.Join("\n", imeis.Select(x => string.IsNullOrEmpty(x.Imei2) ? x.Imei : x.Imei + "/" + x.Imei2));

    public static int Stock(string productId) =>
        Db.Int("SELECT CurrentStock FROM Products WHERE ProductId = @id", ("@id", productId));

    public static void LogStock(DbTx tx, string productId, string type, int qty, string reference)
    {
        tx.Execute(@"INSERT INTO StockMovements (ProductId, MovementType, Quantity, BalanceAfter, Reference, UserId)
                     SELECT @p, @t, @q, CurrentStock, @r, @u FROM Products WHERE ProductId = @p",
            ("@p", productId), ("@t", type), ("@q", qty), ("@r", reference), ("@u", Session.User?.UserId));
    }

    /// <summary>Escapes % and _ for LIKE ... ESCAPE '\'.</summary>
    public static string EscapeLike(string s) =>
        (s ?? "").Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
}
