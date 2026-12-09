using System.Reflection;

namespace PhonePOS.Data;

public static class DatabaseInitializer
{
    /// <summary>Creates the database file (if needed), runs the schema, seeds default users and makes the daily backup.</summary>
    public static void Initialize()
    {
        CreatedNew = !File.Exists(Path.GetFullPath(AppConfig.DatabasePath));
        var dir = Path.GetDirectoryName(Path.GetFullPath(AppConfig.DatabasePath));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        Db.ExecuteScript(LoadSchema());
        Migrate();
        SeedUsers();
        if (AppConfig.Settings.AutoBackupDaily) DailyBackup();
    }

    /// <summary>True when the last Initialize() created a brand-new database file.</summary>
    public static bool CreatedNew { get; private set; }

    private static string LoadSchema() => LoadResource("Schema.sql");

    private static string LoadResource(string name)
    {
        var asm = Assembly.GetExecutingAssembly();
        using var s = asm.GetManifestResourceStream(name);
        if (s == null) throw new InvalidOperationException($"Embedded {name} was not found.");
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }

    /// <summary>True when there are no products yet (demo data may be loaded).</summary>
    public static bool IsEmpty => Db.Int("SELECT COUNT(*) FROM Products") == 0;

    /// <summary>
    /// Loads the demo data into an EMPTY database: 34 products (phones with IMEIs + accessories), 14 customers, 4 suppliers,
    /// 4 users and (withHistory) 90 days of dummy sales, GRNs, installments, repairs, payments and expenses.
    /// A backup is made first.
    /// </summary>
    public static void LoadDemoData(bool withHistory = true)
    {
        if (!IsEmpty)
            throw new BusinessException("Demo data can only be loaded into an empty database (no products yet).\n" +
                                        "To start again with demo data, point Database & Backup to a new database file.");
        try { BackupNow(); } catch { /* an empty database - nothing important to lose */ }
        Db.ExecuteScript(LoadResource("SampleData.sql"));
        if (withHistory) DemoData.AddHistory(90);
    }

    /// <summary>Adds columns introduced in newer versions to an existing database.</summary>
    private static void Migrate()
    {
        AddColumn("Customers", "LoyaltyPoints", "INTEGER NOT NULL DEFAULT 0");
        AddColumn("Sales", "PointsEarned", "INTEGER NOT NULL DEFAULT 0");
    }

    private static void AddColumn(string table, string column, string definition)
    {
        var cols = Db.Query($"PRAGMA table_info({table})").Rows.Cast<DataRow>().Select(r => Conv.Str(r["name"]));
        if (!cols.Any(c => c.Equals(column, StringComparison.OrdinalIgnoreCase)))
            Db.Execute($"ALTER TABLE {table} ADD COLUMN {column} {definition}");
    }

    private static void SeedUsers()
    {
        if (Db.Int("SELECT COUNT(*) FROM Users") > 0) return;
        const string sql = "INSERT INTO Users (UserId, FullName, Username, PasswordHash, Role, Phone) VALUES (@id, @n, @u, @p, @r, @ph)";
        Db.Execute(sql, ("@id", "U0001"), ("@n", "System Administrator"), ("@u", "admin"),
            ("@p", PasswordHasher.Hash("admin123")), ("@r", Roles.Admin), ("@ph", null));
        Db.Execute(sql, ("@id", "U0002"), ("@n", "Default Cashier"), ("@u", "cashier"),
            ("@p", PasswordHasher.Hash("cashier123")), ("@r", Roles.Cashier), ("@ph", null));
    }

    /// <summary>One automatic backup per day; keeps the newest N files.</summary>
    public static void DailyBackup()
    {
        try
        {
            var folder = AppConfig.BackupFolder;
            Directory.CreateDirectory(folder);
            var today = DateTime.Now.ToString("yyyyMMdd");
            if (Directory.GetFiles(folder, $"Auto_{today}_*.db").Length > 0) return;
            Db.BackupTo(Path.Combine(folder, $"Auto_{today}_{DateTime.Now:HHmm}.db"));
            var old = Directory.GetFiles(folder, "Auto_*.db").OrderByDescending(f => f).Skip(Math.Max(1, AppConfig.Settings.KeepBackups));
            foreach (var f in old) { try { File.Delete(f); } catch { } }
        }
        catch
        {
            // a failed automatic backup must never stop the shop from working
        }
    }

    /// <summary>Manual backup to the backup folder. Returns the file path.</summary>
    public static string BackupNow()
    {
        var file = Path.Combine(AppConfig.BackupFolder, $"Manual_{DateTime.Now:yyyyMMdd_HHmmss}.db");
        Db.BackupTo(file);
        return file;
    }
}
