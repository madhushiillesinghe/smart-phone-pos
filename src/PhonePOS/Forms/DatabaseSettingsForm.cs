namespace PhonePOS.Forms;

/// <summary>Offline database file location + backup / restore.</summary>
public class DatabaseSettingsForm : Form
{
    private readonly TextBox _dbPath = Ui.Txt();
    private readonly TextBox _backupFolder = Ui.Txt();
    private readonly CheckBox _autoBackup = new CheckBox { Text = "Make an automatic backup every day (when the app starts)", AutoSize = true };
    private readonly NumericUpDown _keep = new NumericUpDown { Minimum = 1, Maximum = 365, Width = 70, Anchor = AnchorStyles.Left };
    private readonly Label _info = Ui.Lbl("", Theme.Small, Theme.Muted);

    /// <summary>True when a backup was restored - the app must restart.</summary>
    public bool RestartNeeded { get; private set; }

    public DatabaseSettingsForm()
    {
        Ui.StyleDialog(this, "Database & Backup", 780, 520);
        StartPosition = FormStartPosition.CenterScreen;
        var root = Ui.Root(this, SizeType.AutoSize, SizeType.AutoSize, SizeType.AutoSize, SizeType.Percent);
        root.Controls.Add(Ui.Header("Database & Backup", "All data is saved in one file on this computer - no internet or database server needed."), 0, 0);

        var f = new FieldLayout(1, 130);
        f.Add("Database file", Ui.WithButton(_dbPath, Ui.Btn("Browse", Theme.Neutral, (s, e) => BrowseDb(), 80, 28)), true);
        f.Add("Backup folder", Ui.WithButton(_backupFolder, Ui.Btn("Browse", Theme.Neutral, (s, e) => BrowseFolder(), 80, 28)), true);
        f.Add("", _autoBackup);
        f.Add("Keep backups", Ui.Flow(_keep, Ui.Lbl("newest automatic backups", Theme.Body, Theme.Muted)));
        f.Add("", _info);
        root.Controls.Add(Ui.Card(f), 0, 1);

        root.Controls.Add(Ui.Flow(
            Ui.Btn("Save Settings", Theme.Success, (s, e) => SaveSettings(), 130),
            Ui.Btn("Backup Now", Theme.Primary, (s, e) => BackupNow(), 120),
            Ui.Btn("Restore Backup", Theme.Warning, (s, e) => Restore(), 130),
            Ui.Btn("Open Folder", Theme.Neutral, (s, e) => Ui.OpenFile(Path.GetDirectoryName(Path.GetFullPath(_dbPath.Text))), 110),
            Ui.Btn("Load Demo Data", Theme.Purple, (s, e) => LoadDemo(), 140)), 0, 2);

        _dbPath.Text = AppConfig.DatabasePath;
        _backupFolder.Text = AppConfig.BackupFolder;
        _autoBackup.Checked = AppConfig.Settings.AutoBackupDaily;
        _keep.Value = Math.Max(1, Math.Min(365, AppConfig.Settings.KeepBackups));
        ShowInfo();
    }

    private void ShowInfo()
    {
        try
        {
            var fi = new FileInfo(AppConfig.DatabasePath);
            var size = fi.Exists ? $"{fi.Length / 1024.0:N0} KB, last saved {fi.LastWriteTime:dd/MM/yyyy hh:mm tt}" : "not created yet";
            var last = Directory.Exists(AppConfig.BackupFolder)
                ? Directory.GetFiles(AppConfig.BackupFolder, "*.db").OrderByDescending(File.GetLastWriteTime).FirstOrDefault() : null;
            _info.Text = $"Current database: {size}\nLast backup: {(last == null ? "none yet" : Path.GetFileName(last) + "  (" + File.GetLastWriteTime(last).ToString("dd/MM/yyyy hh:mm tt") + ")")}";
        }
        catch { _info.Text = ""; }
    }

    private void BrowseDb()
    {
        using var d = new SaveFileDialog { Filter = "Database (*.db)|*.db", FileName = Path.GetFileName(_dbPath.Text), OverwritePrompt = false, Title = "Choose or create the database file" };
        try { d.InitialDirectory = Path.GetDirectoryName(Path.GetFullPath(_dbPath.Text)); } catch { }
        if (d.ShowDialog(this) == DialogResult.OK) _dbPath.Text = d.FileName;
    }

    private void BrowseFolder()
    {
        using var d = new FolderBrowserDialog { SelectedPath = _backupFolder.Text };
        if (d.ShowDialog(this) == DialogResult.OK) _backupFolder.Text = d.SelectedPath;
    }

    private void SaveSettings()
    {
        var path = _dbPath.Text.Trim();
        if (path.Length == 0 || _backupFolder.Text.Trim().Length == 0) { Ui.Warn("Database file and backup folder are required."); return; }
        if (!Db.TestDatabase(path, out var err)) { Ui.Error("Cannot open or create the database file:\n\n" + err); return; }
        var st = AppConfig.Settings;
        st.DatabasePath = path == Path.Combine(AppConfig.DataFolder, "PhonePOS.db") ? "" : path;
        st.BackupFolder = _backupFolder.Text.Trim() == Path.Combine(AppConfig.DataFolder, "Backups") ? "" : _backupFolder.Text.Trim();
        st.AutoBackupDaily = _autoBackup.Checked;
        st.KeepBackups = (int)_keep.Value;
        try { AppConfig.Save(); }
        catch (Exception ex) { Ui.Warn("Settings could not be saved to appsettings.json:\n" + ex.Message); return; }
        if (!Ui.Try(DatabaseInitializer.Initialize)) return;
        DialogResult = DialogResult.OK;
    }

    private void LoadDemo()
    {
        if (!Ui.TryGet(() => DatabaseInitializer.IsEmpty))
        {
            Ui.Warn("Demo data can only be loaded into an empty database (no products yet).\n\n" +
                    "To try the demo, choose a NEW database file above (Browse), Save Settings, then press Load Demo Data.");
            return;
        }
        if (!Ui.Confirm("Load dummy data into this database?\n\n34 phones & accessories (phones with IMEIs), 14 customers, 4 suppliers, 2 extra users and\n" +
                        "90 days of sales, GRNs, installments, repairs, payments and expenses.\n\n" +
                        "Use it for testing / training only.")) return;
        if (Ui.Try(() => DatabaseInitializer.LoadDemoData()))
        {
            ShowInfo();
            Ui.Info("Demo data loaded. Open Products, POS or IMEI / Warranty Check to try it.");
        }
    }

    private void BackupNow()
    {
        string file = null;
        if (Ui.Try(() => file = DatabaseInitializer.BackupNow()))
        {
            ShowInfo();
            Ui.Info("Backup saved:\n" + file + "\n\nTip: copy the backup folder to a pen drive or Google Drive regularly.");
        }
    }

    private void Restore()
    {
        using var d = new OpenFileDialog { Filter = "Database backup (*.db)|*.db", InitialDirectory = AppConfig.BackupFolder, Title = "Choose a backup to restore" };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        if (!Ui.Confirm($"Restore this backup?\n\n{Path.GetFileName(d.FileName)}\n\nAll current data will be replaced by the backup. " +
                        "A safety copy of the current data is saved first. The app will close and must be started again.")) return;
        if (!Ui.Try(() => Db.RestoreFrom(d.FileName))) return;
        RestartNeeded = true;
        Ui.Info("Backup restored. The application will now close - please start it again.");
        DialogResult = DialogResult.OK;
    }
}
