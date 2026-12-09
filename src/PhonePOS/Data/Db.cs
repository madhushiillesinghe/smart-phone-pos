using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace PhonePOS.Data;

/// <summary>
/// Small ADO.NET helper over a local SQLite database file (works fully offline).
/// All SQL uses parameters: pass them as ("@name", value) tuples.
/// </summary>
public static class Db
{
    public static string DatabasePath => AppConfig.DatabasePath;

    private static string ConnectionString(string path)
    {
#if MONO_TEST
        return $"Data Source={path};Version=3;";
#else
        return new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            DefaultTimeout = 30
        }.ToString();
#endif
    }

    public static SqliteConnection Open() => Open(DatabasePath);

    private static SqliteConnection Open(string path)
    {
        var c = new SqliteConnection(ConnectionString(path));
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "PRAGMA foreign_keys = ON; PRAGMA busy_timeout = 30000;";
        cmd.ExecuteNonQuery();
        return c;
    }

    /// <summary>Converts .NET values to the simple types stored in SQLite.</summary>
    private static object ToDb(object v)
    {
        switch (v)
        {
            case null: return DBNull.Value;
            case DBNull _: return DBNull.Value;
            case DateTime d: return d.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            case decimal m: return (double)Math.Round(m, 2);
            case float f: return (double)f;
            case bool b: return b ? 1L : 0L;
            case int i: return (long)i;
            case short s: return (long)s;
            default: return v;
        }
    }

    internal static SqliteCommand Command(SqliteConnection c, SqliteTransaction tx, string sql, (string Name, object Value)[] p)
    {
        var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        if (tx != null) cmd.Transaction = tx;
        if (p != null)
            foreach (var (name, value) in p)
                cmd.Parameters.AddWithValue(name, ToDb(value));
        return cmd;
    }

    private static readonly Regex DateTimeText = new Regex(@"^\d{4}-\d{2}-\d{2}[ T]\d{2}:\d{2}(:\d{2}(\.\d+)?)?$", RegexOptions.Compiled);

    /// <summary>
    /// Reads all rows into a DataTable with friendly column types:
    /// whole numbers -> int, other numbers -> decimal (money), 'yyyy-MM-dd HH:mm:ss' text -> DateTime.
    /// </summary>
    internal static DataTable Fill(SqliteCommand cmd)
    {
        using var r = cmd.ExecuteReader();
        int n = r.FieldCount;
        var names = new string[n];
        for (int i = 0; i < n; i++) names[i] = r.GetName(i);
        var rows = new List<object[]>();
        while (r.Read())
        {
            var a = new object[n];
            r.GetValues(a);
            rows.Add(a);
        }

        var dt = new DataTable();
        var kinds = new int[n]; // 0 string, 1 int, 2 long, 3 decimal, 4 datetime, 5 bytes
        for (int i = 0; i < n; i++)
        {
            bool any = false, allLong = true, allNum = true, allDate = true, allBytes = true, fitsInt = true;
            foreach (var row in rows)
            {
                var v = row[i];
                if (v == null || v is DBNull) continue;
                any = true;
                if (v is long l) { if (l > int.MaxValue || l < int.MinValue) fitsInt = false; allDate = false; allBytes = false; }
                else if (v is int) { allDate = false; allBytes = false; }
                else if (v is double || v is decimal || v is float) { allLong = false; allDate = false; allBytes = false; }
                else if (v is string s) { allLong = false; allNum = false; allBytes = false; if (!DateTimeText.IsMatch(s)) allDate = false; }
                else if (v is DateTime) { allLong = false; allNum = false; allBytes = false; }
                else if (v is byte[]) { allLong = false; allNum = false; allDate = false; }
                else { allLong = false; allNum = false; allDate = false; allBytes = false; }
            }
            Type type;
            if (!any) { kinds[i] = 0; type = typeof(string); }
            else if (allLong && allNum) { kinds[i] = fitsInt ? 1 : 2; type = fitsInt ? typeof(int) : typeof(long); }
            else if (allNum) { kinds[i] = 3; type = typeof(decimal); }
            else if (allDate) { kinds[i] = 4; type = typeof(DateTime); }
            else if (allBytes) { kinds[i] = 5; type = typeof(byte[]); }
            else { kinds[i] = 0; type = typeof(string); }

            var name = names[i];
            var unique = name; int k = 2;
            while (dt.Columns.Contains(unique)) unique = name + "_" + k++;
            dt.Columns.Add(unique, type);
        }

        dt.BeginLoadData();
        foreach (var row in rows)
        {
            var vals = new object[n];
            for (int i = 0; i < n; i++)
            {
                var v = row[i];
                if (v == null || v is DBNull) { vals[i] = DBNull.Value; continue; }
                switch (kinds[i])
                {
                    case 1: vals[i] = Convert.ToInt32(v); break;
                    case 2: vals[i] = Convert.ToInt64(v); break;
                    case 3: vals[i] = Math.Round(Convert.ToDecimal(v), 2); break;
                    case 4: vals[i] = v is DateTime dtv ? dtv : DateTime.Parse((string)v, CultureInfo.InvariantCulture); break;
                    case 5: vals[i] = v; break;
                    default: vals[i] = v is DateTime d2 ? d2.ToString("yyyy-MM-dd HH:mm:ss") : Convert.ToString(v, CultureInfo.InvariantCulture); break;
                }
            }
            dt.Rows.Add(vals);
        }
        dt.EndLoadData();
        return dt;
    }

    public static DataTable Query(string sql, params (string Name, object Value)[] p)
    {
        using var c = Open();
        using var cmd = Command(c, null, sql, p);
        return Fill(cmd);
    }

    public static DataRow Row(string sql, params (string Name, object Value)[] p)
    {
        var dt = Query(sql, p);
        return dt.Rows.Count > 0 ? dt.Rows[0] : null;
    }

    public static int Execute(string sql, params (string Name, object Value)[] p)
    {
        using var c = Open();
        using var cmd = Command(c, null, sql, p);
        return cmd.ExecuteNonQuery();
    }

    public static object Scalar(string sql, params (string Name, object Value)[] p)
    {
        using var c = Open();
        using var cmd = Command(c, null, sql, p);
        var v = cmd.ExecuteScalar();
        return v == DBNull.Value ? null : v;
    }

    public static decimal Dec(string sql, params (string Name, object Value)[] p) => Conv.Dec(Scalar(sql, p));
    public static int Int(string sql, params (string Name, object Value)[] p) => Conv.Int(Scalar(sql, p));

    /// <summary>Runs work inside one transaction. Any exception rolls everything back.</summary>
    public static void Transaction(Action<DbTx> work)
    {
        using var c = Open();
        using var tx = c.BeginTransaction();
        try
        {
            work(new DbTx(c, tx));
            tx.Commit();
        }
        catch
        {
            try { tx.Rollback(); } catch { /* already rolled back */ }
            throw;
        }
    }

    public static T Transaction<T>(Func<DbTx, T> work)
    {
        T result = default;
        Transaction(tx => { result = work(tx); });
        return result;
    }

    // ---------- setup / backup ----------

    /// <summary>Runs a SQL script (many statements) - used for the schema.</summary>
    public static void ExecuteScript(string script)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = script;
        cmd.ExecuteNonQuery();
    }

    /// <summary>Checks that a database file can be opened (or created) at the path.</summary>
    public static bool TestDatabase(string path, out string error)
    {
        try
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            using var c = Open(path);
            using var cmd = c.CreateCommand();
            cmd.CommandText = "SELECT sqlite_version();";
            cmd.ExecuteScalar();
            error = null;
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>Makes a consistent copy of the live database (safe while the app is running).</summary>
    public static void BackupTo(string backupFile)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(backupFile));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        if (File.Exists(backupFile)) File.Delete(backupFile);
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "VACUUM INTO '" + backupFile.Replace("'", "''") + "';";
        cmd.ExecuteNonQuery();
    }

    /// <summary>Replaces the live database with a backup file. The app must restart afterwards.</summary>
    public static void RestoreFrom(string backupFile)
    {
        if (!File.Exists(backupFile)) throw new BusinessException("Backup file not found.");
        if (!TestDatabase(backupFile, out var err)) throw new BusinessException("This file is not a valid database backup.\n" + err);
        // keep a safety copy of the current data first
        var safety = Path.Combine(AppConfig.BackupFolder, $"BeforeRestore_{DateTime.Now:yyyyMMdd_HHmmss}.db");
        if (File.Exists(DatabasePath)) BackupTo(safety);
#if !MONO_TEST
        SqliteConnection.ClearAllPools();
#endif
        foreach (var ext in new[] { "-wal", "-shm", "-journal" })
            if (File.Exists(DatabasePath + ext)) File.Delete(DatabasePath + ext);
        File.Copy(backupFile, DatabasePath, true);
    }
}

/// <summary>Database access bound to an open transaction.</summary>
public sealed class DbTx
{
    private readonly SqliteConnection _c;
    private readonly SqliteTransaction _tx;

    internal DbTx(SqliteConnection c, SqliteTransaction tx) { _c = c; _tx = tx; }

    public DataTable Query(string sql, params (string Name, object Value)[] p)
    {
        using var cmd = Db.Command(_c, _tx, sql, p);
        return Db.Fill(cmd);
    }

    public int Execute(string sql, params (string Name, object Value)[] p)
    {
        using var cmd = Db.Command(_c, _tx, sql, p);
        return cmd.ExecuteNonQuery();
    }

    public object Scalar(string sql, params (string Name, object Value)[] p)
    {
        using var cmd = Db.Command(_c, _tx, sql, p);
        var v = cmd.ExecuteScalar();
        return v == DBNull.Value ? null : v;
    }

    public decimal Dec(string sql, params (string Name, object Value)[] p) => Conv.Dec(Scalar(sql, p));
    public DataRow Row(string sql, params (string Name, object Value)[] p)
    {
        var t = Query(sql, p);
        return t.Rows.Count > 0 ? t.Rows[0] : null;
    }
    public int Int(string sql, params (string Name, object Value)[] p) => Conv.Int(Scalar(sql, p));
}

/// <summary>Null-safe conversions for values read from DataRows and text boxes.</summary>
public static class Conv
{
    public static decimal Dec(object v)
    {
        if (v == null || v == DBNull.Value) return 0m;
        if (v is string s) return decimal.TryParse(s.Replace(",", "").Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : 0m;
        return Math.Round(Convert.ToDecimal(v), 2);
    }

    public static int Int(object v)
    {
        if (v == null || v == DBNull.Value) return 0;
        if (v is string s) return int.TryParse(s.Replace(",", "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) ? i : 0;
        return Convert.ToInt32(v);
    }

    public static bool Bool(object v)
    {
        if (v == null || v == DBNull.Value) return false;
        if (v is bool b) return b;
        if (v is string s) return s == "1" || s.Equals("true", StringComparison.OrdinalIgnoreCase);
        return Convert.ToInt64(v) != 0;
    }

    public static string Str(object v) => v == null || v == DBNull.Value ? "" : Convert.ToString(v, CultureInfo.InvariantCulture);
    public static DateTime? Date(object v) => v == null || v == DBNull.Value ? (DateTime?)null :
        v is string s ? DateTime.Parse(s, CultureInfo.InvariantCulture) : Convert.ToDateTime(v);
    public static object DbNullIfEmpty(string s) => string.IsNullOrWhiteSpace(s) ? (object)DBNull.Value : s.Trim();
}
