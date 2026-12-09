#if NET
using System.Text.Json;
#endif

namespace PhonePOS.Core;

/// <summary>Application settings stored in appsettings.json next to the .exe.</summary>
public class AppSettings
{
    /// <summary>Full path of the SQLite database file. Empty = Documents\PhonePOS\PhonePOS.db</summary>
    public string DatabasePath { get; set; } = "";
    /// <summary>Folder for backups. Empty = Documents\PhonePOS\Backups</summary>
    public string BackupFolder { get; set; } = "";
    public bool AutoBackupDaily { get; set; } = true;
    public int KeepBackups { get; set; } = 30;

    public string ShopName { get; set; } = "AB MART";
    public string ShopAddress { get; set; } = "New Shopping Complex, Gallinda, Thalgaswala";
    public string ShopPhone { get; set; } = "077 3800 440 / 077 3800 460";
    public string ReceiptFooter { get; set; } = "Thank you! Come again.";
    /// <summary>Small last line on receipts (software provider). Empty = not printed.</summary>
    public string SoftwareBy { get; set; } = "Cloudnex Soft Solution : 071 3343 902 / 071 4343 902";
    public bool ReceiptShowLogo { get; set; } = true;
    public bool ReceiptShowBarcode { get; set; } = true;
    public string ReceiptPrinterName { get; set; } = "";
    public int ReceiptPaperWidthMm { get; set; } = 80;
    public bool AutoPrintInvoice { get; set; }
    public bool CreditRequiresAdminApproval { get; set; }
}

public static class AppConfig
{
    public static AppSettings Settings { get; private set; } = new AppSettings();

    public static string FilePath => Path.Combine(AppContext.BaseDirectory, "appsettings.json");

    public static string DataFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "PhonePOS");

    public static string DatabasePath =>
        string.IsNullOrWhiteSpace(Settings.DatabasePath) ? Path.Combine(DataFolder, "PhonePOS.db") : Settings.DatabasePath;

    public static string BackupFolder =>
        string.IsNullOrWhiteSpace(Settings.BackupFolder) ? Path.Combine(DataFolder, "Backups") : Settings.BackupFolder;

    public static void Load()
    {
        try
        {
            if (!File.Exists(FilePath)) { Save(); return; }
#if NET
            var json = File.ReadAllText(FilePath);
            var opts = new JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
            Settings = JsonSerializer.Deserialize<AppSettings>(json, opts) ?? new AppSettings();
#endif
        }
        catch (Exception ex)
        {
            MessageBox.Show("Could not read appsettings.json. Default settings will be used.\n\n" + ex.Message,
                "Settings", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            Settings = new AppSettings();
        }
    }

    public static void Save()
    {
#if NET
        var json = JsonSerializer.Serialize(Settings, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(FilePath, json);
#endif
    }
}
