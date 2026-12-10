using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;

namespace RehobothMediaPro.Helpers
{
    /// <summary>
    /// Central SQLite Database Helper for Rehoboth Media Pro.
    /// Manages the local SQLite database (RehobothData.db), handles seed initialization,
    /// and provides asynchronous, transactional methods for Songs, Bible Verses, and Events.
    /// </summary>
    public static class DatabaseHelper
    {
        private static readonly object _lock = new object();
        private static bool _initialized = false;

        public static readonly string[] BibleBooksList = {
            "Genesis", "Exodus", "Leviticus", "Numbers", "Deuteronomy", "Joshua", "Judges", "Ruth",
            "1 Samuel", "2 Samuel", "1 Kings", "2 Kings", "1 Chronicles", "2 Chronicles", "Ezra", "Nehemiah",
            "Esther", "Job", "Psalms", "Proverbs", "Ecclesiastes", "Song of Solomon", "Isaiah", "Jeremiah",
            "Lamentations", "Ezekiel", "Daniel", "Hosea", "Joel", "Amos", "Obadiah", "Jonah",
            "Micah", "Nahum", "Habakkuk", "Zephaniah", "Haggai", "Zechariah", "Malachi", "Matthew",
            "Mark", "Luke", "John", "Acts", "Romans", "1 Corinthians", "2 Corinthians", "Galatians",
            "Ephesians", "Philippians", "Colossians", "1 Thessalonians", "2 Thessalonians", "1 Timothy",
            "2 Timothy", "Titus", "Philemon", "Hebrews", "James", "1 Peter", "2 Peter", "1 John",
            "2 John", "3 John", "Jude", "Revelation"
        };

        public static string DatabaseDirectory =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RehobothMediaPro");

        public static string DatabasePath =>
            Path.Combine(DatabaseDirectory, "RehobothData.db");

        public static string BackupsDirectory =>
            Path.Combine(DatabaseDirectory, "Backups");

        private static string LegacyDatabasePath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RehobothMedia", "RehobothData.db");

        private static string ConnectionString
        {
            get
            {
                var builder = new SqliteConnectionStringBuilder
                {
                    DataSource = DatabasePath,
                    Mode = SqliteOpenMode.ReadWriteCreate,
                    Cache = SqliteCacheMode.Shared
                };
                return builder.ToString();
            }
        }

        public static SqliteConnection CreateConnection()
        {
            InitializeDatabase();
            var conn = new SqliteConnection(ConnectionString);
            conn.Open();
            return conn;
        }

        /// <summary>
        /// Initializes the database on application startup (alias for InitializeDatabase).
        /// </summary>
        public static void Initialize()
        {
            InitializeDatabase(runDailyBackup: true);
        }

        /// <summary>
        /// Initializes the live SQLite database in %LocalAppData%\RehobothMediaPro\RehobothData.db.
        /// Never overwrites an existing live database; copies starter/legacy DB only on first run,
        /// performs non-destructive schema upgrades, and writes a rolling daily backup.
        /// </summary>
        public static void InitializeDatabase(bool runDailyBackup = true)
        {
            if (_initialized) return;

            lock (_lock)
            {
                if (_initialized) return;

                try
                {
                    InitializeDatabaseCore(runDailyBackup);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[DatabaseHelper.InitializeDatabase] Error: {ex.Message}");
                }
            }
        }

        private static void InitializeDatabaseCore(bool runDailyBackup)
        {
            if (!Directory.Exists(DatabaseDirectory))
            {
                Directory.CreateDirectory(DatabaseDirectory);
            }

            // First-time migration ONLY if live DatabasePath does not exist yet.
            // Never overwrite an existing live LocalAppData database!
            if (!File.Exists(DatabasePath))
            {
                string seedPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "RehobothData.db");
                if (File.Exists(LegacyDatabasePath))
                {
                    try
                    {
                        CopyDbViaSqliteBackup(LegacyDatabasePath, DatabasePath);
                    }
                    catch
                    {
                        try { File.Copy(LegacyDatabasePath, DatabasePath, overwrite: false); } catch { }
                    }
                }
                else if (File.Exists(seedPath))
                {
                    try
                    {
                        File.Copy(seedPath, DatabasePath, overwrite: false);
                    }
                    catch { }
                }
            }

            var builder = new SqliteConnectionStringBuilder
            {
                DataSource = DatabasePath,
                Mode = SqliteOpenMode.ReadWriteCreate
            };

            using (var conn = new SqliteConnection(builder.ToString()))
            {
                conn.Open();

                using (var pragmaCmd = conn.CreateCommand())
                {
                    pragmaCmd.CommandText = "PRAGMA journal_mode = WAL; PRAGMA synchronous = NORMAL;";
                    pragmaCmd.ExecuteNonQuery();
                }

                EnsureSchemaTablesAndIndexes(conn);
                EnsureSchemaColumns(conn);

                // Auto-migrate legacy event JSON files into SQLite if Events table is empty
                AutoMigrateEventsIfEmpty(conn);

                // Auto-migrate existing songs into SecondarySongs (preserving scraped database)
                MigrateSongsToSecondaryIfEmpty(conn);
            }

            _initialized = true;

            if (runDailyBackup)
            {
                CreateDailyBackupIfNeeded();
            }
        }

        private static void EnsureSchemaTablesAndIndexes(SqliteConnection conn)
        {
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    CREATE TABLE IF NOT EXISTS PrimarySongs (
                        Id INTEGER PRIMARY KEY AUTOINCREMENT,
                        Title TEXT NOT NULL UNIQUE COLLATE NOCASE,
                        OriginalLyrics TEXT NOT NULL DEFAULT '',
                        TanglishLyrics TEXT NOT NULL DEFAULT ''
                    );

                    CREATE TABLE IF NOT EXISTS SecondarySongs (
                        Id INTEGER PRIMARY KEY AUTOINCREMENT,
                        Title TEXT NOT NULL UNIQUE COLLATE NOCASE,
                        OriginalLyrics TEXT NOT NULL DEFAULT '',
                        TanglishLyrics TEXT NOT NULL DEFAULT ''
                    );

                    CREATE TABLE IF NOT EXISTS BibleVerses (
                        Id INTEGER PRIMARY KEY AUTOINCREMENT,
                        Language TEXT NOT NULL,
                        Book TEXT NOT NULL,
                        Chapter INTEGER NOT NULL,
                        Verse INTEGER NOT NULL,
                        ContentHtml TEXT NOT NULL,
                        UNIQUE(Language, Book, Chapter, Verse)
                    );

                    CREATE TABLE IF NOT EXISTS Events (
                        Id INTEGER PRIMARY KEY AUTOINCREMENT,
                        EventType TEXT NOT NULL,
                        Name1 TEXT NOT NULL,
                        Name2 TEXT NOT NULL DEFAULT '',
                        EventDate TEXT NOT NULL
                    );

                    CREATE TABLE IF NOT EXISTS Birthdays (
                        Id INTEGER PRIMARY KEY AUTOINCREMENT,
                        Name TEXT NOT NULL DEFAULT '',
                        Date TEXT NOT NULL DEFAULT ''
                    );

                    CREATE TABLE IF NOT EXISTS Settings (
                        Key TEXT PRIMARY KEY,
                        Value TEXT NOT NULL DEFAULT ''
                    );

                    CREATE INDEX IF NOT EXISTS idx_primary_songs_title ON PrimarySongs(Title);
                    CREATE INDEX IF NOT EXISTS idx_secondary_songs_title ON SecondarySongs(Title);
                    CREATE INDEX IF NOT EXISTS idx_bible_lookup ON BibleVerses(Language, Book, Chapter, Verse);
                    CREATE INDEX IF NOT EXISTS idx_bible_chapter ON BibleVerses(Language, Book, Chapter);
                    CREATE INDEX IF NOT EXISTS idx_bible_nocase ON BibleVerses(Language COLLATE NOCASE, Book COLLATE NOCASE, Chapter, Verse);
                    CREATE INDEX IF NOT EXISTS idx_events_type ON Events(EventType);
                ";
                cmd.ExecuteNonQuery();
            }
        }

        private static void EnsureSchemaColumns(SqliteConnection conn)
        {
            EnsureColumnExists(conn, "PrimarySongs", "Title", "TEXT NOT NULL DEFAULT ''");
            EnsureColumnExists(conn, "PrimarySongs", "OriginalLyrics", "TEXT NOT NULL DEFAULT ''");
            EnsureColumnExists(conn, "PrimarySongs", "TanglishLyrics", "TEXT NOT NULL DEFAULT ''");

            EnsureColumnExists(conn, "SecondarySongs", "Title", "TEXT NOT NULL DEFAULT ''");
            EnsureColumnExists(conn, "SecondarySongs", "OriginalLyrics", "TEXT NOT NULL DEFAULT ''");
            EnsureColumnExists(conn, "SecondarySongs", "TanglishLyrics", "TEXT NOT NULL DEFAULT ''");

            EnsureColumnExists(conn, "BibleVerses", "Language", "TEXT NOT NULL DEFAULT ''");
            EnsureColumnExists(conn, "BibleVerses", "Book", "TEXT NOT NULL DEFAULT ''");
            EnsureColumnExists(conn, "BibleVerses", "Chapter", "INTEGER NOT NULL DEFAULT 1");
            EnsureColumnExists(conn, "BibleVerses", "Verse", "INTEGER NOT NULL DEFAULT 1");
            EnsureColumnExists(conn, "BibleVerses", "ContentHtml", "TEXT NOT NULL DEFAULT ''");

            EnsureColumnExists(conn, "Events", "EventType", "TEXT NOT NULL DEFAULT ''");
            EnsureColumnExists(conn, "Events", "Name1", "TEXT NOT NULL DEFAULT ''");
            EnsureColumnExists(conn, "Events", "Name2", "TEXT NOT NULL DEFAULT ''");
            EnsureColumnExists(conn, "Events", "EventDate", "TEXT NOT NULL DEFAULT ''");

            EnsureColumnExists(conn, "Birthdays", "Name", "TEXT NOT NULL DEFAULT ''");
            EnsureColumnExists(conn, "Birthdays", "Date", "TEXT NOT NULL DEFAULT ''");

            EnsureColumnExists(conn, "Settings", "Key", "TEXT NOT NULL DEFAULT ''");
            EnsureColumnExists(conn, "Settings", "Value", "TEXT NOT NULL DEFAULT ''");
        }

        private static void EnsureColumnExists(SqliteConnection conn, string tableName, string columnName, string columnDefinition)
        {
            bool exists = false;
            using (var checkCmd = conn.CreateCommand())
            {
                checkCmd.CommandText = $"PRAGMA table_info([{tableName}]);";
                using (var reader = checkCmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        if (string.Equals(reader.GetString(1), columnName, StringComparison.OrdinalIgnoreCase))
                        {
                            exists = true;
                            break;
                        }
                    }
                }
            }

            if (!exists)
            {
                using (var alterCmd = conn.CreateCommand())
                {
                    alterCmd.CommandText = $"ALTER TABLE [{tableName}] ADD COLUMN [{columnName}] {columnDefinition};";
                    alterCmd.ExecuteNonQuery();
                }
            }
        }

        /// <summary>
        /// Safely copies a SQLite database (including committed WAL frames) to a destination file
        /// using SQLite's online backup API and atomic temp-file replacement.
        /// </summary>
        private static void CopyDbViaSqliteBackup(string sourcePath, string destinationPath)
        {
            string destDir = Path.GetDirectoryName(destinationPath);
            if (!string.IsNullOrWhiteSpace(destDir) && !Directory.Exists(destDir))
            {
                Directory.CreateDirectory(destDir);
            }

            string tempPath = destinationPath + ".tmp";
            if (File.Exists(tempPath)) File.Delete(tempPath);

            try
            {
                string srcConnStr = new SqliteConnectionStringBuilder
                {
                    DataSource = sourcePath,
                    Mode = SqliteOpenMode.ReadOnly,
                    Pooling = false
                }.ToString();

                string dstConnStr = new SqliteConnectionStringBuilder
                {
                    DataSource = tempPath,
                    Mode = SqliteOpenMode.ReadWriteCreate,
                    Pooling = false
                }.ToString();

                using (var source = new SqliteConnection(srcConnStr))
                using (var destination = new SqliteConnection(dstConnStr))
                {
                    source.Open();
                    destination.Open();
                    source.BackupDatabase(destination);
                }

                File.Move(tempPath, destinationPath, overwrite: true);
            }
            finally
            {
                try
                {
                    if (File.Exists(tempPath)) File.Delete(tempPath);
                    if (File.Exists(tempPath + "-wal")) File.Delete(tempPath + "-wal");
                    if (File.Exists(tempPath + "-shm")) File.Delete(tempPath + "-shm");
                }
                catch { }
            }
        }

        /// <summary>
        /// Creates a daily rolling backup in %LocalAppData%\RehobothMediaPro\Backups
        /// if today's backup does not yet exist, retaining the 10 most recent backup files.
        /// </summary>
        public static void CreateDailyBackupIfNeeded()
        {
            try
            {
                if (!File.Exists(DatabasePath)) return;

                if (!Directory.Exists(BackupsDirectory))
                {
                    Directory.CreateDirectory(BackupsDirectory);
                }

                string todayBackupPath = Path.Combine(BackupsDirectory, $"RehobothData_{DateTime.Now:yyyy-MM-dd}.db");
                if (!File.Exists(todayBackupPath))
                {
                    CopyDbViaSqliteBackup(DatabasePath, todayBackupPath);
                }

                PruneOldBackups(10);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[DatabaseHelper.CreateDailyBackupIfNeeded] Error: {ex.Message}");
            }
        }

        private static void PruneOldBackups(int keepCount)
        {
            if (!Directory.Exists(BackupsDirectory)) return;

            var backupFiles = new DirectoryInfo(BackupsDirectory)
                .GetFiles("*.db")
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .ToList();

            foreach (var oldFile in backupFiles.Skip(keepCount))
            {
                try { oldFile.Delete(); } catch { }
            }
        }

        /// <summary>
        /// Safely exports a complete snapshot of the live SQLite database to the specified path.
        /// </summary>
        public static void BackupDatabaseToFile(string destinationPath)
        {
            if (string.IsNullOrWhiteSpace(destinationPath))
            {
                throw new ArgumentException("Backup destination path cannot be empty.", nameof(destinationPath));
            }

            InitializeDatabase();
            CopyDbViaSqliteBackup(DatabasePath, destinationPath);
        }

        /// <summary>
        /// Validates and restores a SQLite .db backup over the live database, clearing all SQLite
        /// connection pools first to avoid file lock errors and saving a pre-restore safety backup.
        /// </summary>
        public static void RestoreDatabaseFromFile(string sourceFilePath)
        {
            if (string.IsNullOrWhiteSpace(sourceFilePath) || !File.Exists(sourceFilePath))
            {
                throw new FileNotFoundException("Selected backup database file was not found.", sourceFilePath);
            }

            if (new FileInfo(sourceFilePath).Length == 0)
            {
                throw new InvalidDataException("Selected database file is empty.");
            }

            // Validate SQLite format before disturbing the live database
            string stagedPath = Path.Combine(DatabaseDirectory, $"RehobothData_Restore_{Guid.NewGuid():N}.tmp");
            if (!Directory.Exists(DatabaseDirectory))
            {
                Directory.CreateDirectory(DatabaseDirectory);
            }

            try
            {
                string verifyConnStr = new SqliteConnectionStringBuilder
                {
                    DataSource = sourceFilePath,
                    Mode = SqliteOpenMode.ReadOnly,
                    Pooling = false
                }.ToString();

                using (var testConn = new SqliteConnection(verifyConnStr))
                {
                    testConn.Open();
                    using (var testCmd = testConn.CreateCommand())
                    {
                        testCmd.CommandText = "SELECT count(*) FROM sqlite_master;";
                        testCmd.ExecuteScalar();
                    }
                }

                // Stage source cleanly (uses SQLite online backup when possible to fold any WAL frames)
                try
                {
                    CopyDbViaSqliteBackup(sourceFilePath, stagedPath);
                }
                catch
                {
                    File.Copy(sourceFilePath, stagedPath, overwrite: true);
                }

                lock (_lock)
                {
                    // Emergency pre-restore snapshot of current live database
                    if (File.Exists(DatabasePath))
                    {
                        try
                        {
                            Directory.CreateDirectory(BackupsDirectory);
                            string emergencyBackup = Path.Combine(BackupsDirectory, $"RehobothData_PreRestore_{DateTime.Now:yyyy-MM-dd_HHmmss}.db");
                            CopyDbViaSqliteBackup(DatabasePath, emergencyBackup);
                            PruneOldBackups(10);
                        }
                        catch { }
                    }

                    // Release all active/pooled SQLite handles so Windows never throws "file in use"
                    SqliteConnection.ClearAllPools();
                    GC.Collect();
                    GC.WaitForPendingFinalizers();

                    string walPath = DatabasePath + "-wal";
                    string shmPath = DatabasePath + "-shm";
                    if (File.Exists(walPath)) File.Delete(walPath);
                    if (File.Exists(shmPath)) File.Delete(shmPath);

                    File.Move(stagedPath, DatabasePath, overwrite: true);
                    _initialized = false;

                    InitializeDatabaseCore(runDailyBackup: false);
                }
            }
            finally
            {
                try
                {
                    if (File.Exists(stagedPath)) File.Delete(stagedPath);
                    if (File.Exists(stagedPath + "-wal")) File.Delete(stagedPath + "-wal");
                    if (File.Exists(stagedPath + "-shm")) File.Delete(stagedPath + "-shm");
                }
                catch { }
            }
        }

        private static void AutoMigrateEventsIfEmpty(SqliteConnection conn)
        {
            try
            {
                using (var countCmd = conn.CreateCommand())
                {
                    countCmd.CommandText = "SELECT COUNT(*) FROM Events;";
                    long count = (long)countCmd.ExecuteScalar();
                    if (count > 0) return;
                }

                string baseDir = FileHelper.GetAppFolder();
                string bdayPath = Path.Combine(baseDir, @"WebTemplate\DropDownList\BirthdaysDB.json");
                string annivPath = Path.Combine(baseDir, @"WebTemplate\DropDownList\AnnivsDB.json");

                using (var transaction = conn.BeginTransaction())
                {
                    if (File.Exists(bdayPath))
                    {
                        string json = File.ReadAllText(bdayPath);
                        var bdays = System.Text.Json.JsonSerializer.Deserialize<List<MainWindow.EventItem>>(json);
                        if (bdays != null)
                        {
                            using (var insertCmd = conn.CreateCommand())
                            {
                                insertCmd.Transaction = transaction;
                                insertCmd.CommandText = "INSERT INTO Events (EventType, Name1, Name2, EventDate) VALUES ('Birthday', @n1, '', @dt);";
                                var p1 = insertCmd.Parameters.Add("@n1", SqliteType.Text);
                                var pDt = insertCmd.Parameters.Add("@dt", SqliteType.Text);

                                foreach (var b in bdays)
                                {
                                    if (string.IsNullOrWhiteSpace(b.Name)) continue;
                                    p1.Value = b.Name.Trim();
                                    pDt.Value = b.Date?.Trim() ?? "";
                                    insertCmd.ExecuteNonQuery();
                                }
                            }
                        }
                    }

                    if (File.Exists(annivPath))
                    {
                        string json = File.ReadAllText(annivPath);
                        var annivs = System.Text.Json.JsonSerializer.Deserialize<List<MainWindow.EventItem>>(json);
                        if (annivs != null)
                        {
                            using (var insertCmd = conn.CreateCommand())
                            {
                                insertCmd.Transaction = transaction;
                                insertCmd.CommandText = "INSERT INTO Events (EventType, Name1, Name2, EventDate) VALUES ('Anniversary', @n1, @n2, @dt);";
                                var p1 = insertCmd.Parameters.Add("@n1", SqliteType.Text);
                                var p2 = insertCmd.Parameters.Add("@n2", SqliteType.Text);
                                var pDt = insertCmd.Parameters.Add("@dt", SqliteType.Text);

                                foreach (var a in annivs)
                                {
                                    if (string.IsNullOrWhiteSpace(a.Name)) continue;
                                    string n1 = a.Name.Trim();
                                    string n2 = "";
                                    if (n1.Contains("&"))
                                    {
                                        var parts = n1.Split(new[] { '&' }, 2);
                                        n1 = parts[0].Trim();
                                        n2 = parts[1].Trim();
                                    }
                                    p1.Value = n1;
                                    p2.Value = n2;
                                    pDt.Value = a.Date?.Trim() ?? "";
                                    insertCmd.ExecuteNonQuery();
                                }
                            }
                        }
                    }

                    transaction.Commit();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[DatabaseHelper.AutoMigrateEvents] Error: {ex.Message}");
            }
        }

        private static void MigrateSongsToSecondaryIfEmpty(SqliteConnection conn)
        {
            try
            {
                long secCount = 0;
                using (var countCmd = conn.CreateCommand())
                {
                    countCmd.CommandText = "SELECT COUNT(*) FROM SecondarySongs;";
                    secCount = Convert.ToInt64(countCmd.ExecuteScalar());
                }

                if (secCount > 0) return;

                // 1. If legacy 'Songs' table exists and has data, migrate from it first
                bool songsTableExists = false;
                using (var checkCmd = conn.CreateCommand())
                {
                    checkCmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='Songs';";
                    songsTableExists = Convert.ToInt64(checkCmd.ExecuteScalar()) > 0;
                }

                if (songsTableExists)
                {
                    using (var migrateCmd = conn.CreateCommand())
                    {
                        migrateCmd.CommandText = @"
                            INSERT OR IGNORE INTO SecondarySongs (Title, OriginalLyrics, TanglishLyrics)
                            SELECT Title, OriginalLyrics, TanglishLyrics FROM Songs;
                        ";
                        int migrated = migrateCmd.ExecuteNonQuery();
                        if (migrated > 0) return;
                    }
                }

                // 2. Fallback: migrate from WebTemplate\SongDataBase if loose files exist
                string baseDir = FileHelper.GetAppFolder();
                string songsDir = Path.Combine(baseDir, @"WebTemplate\SongDataBase");
                if (!Directory.Exists(songsDir)) return;

                var files = Directory.GetFiles(songsDir, "*.txt");
                if (files.Length == 0) return;

                using (var transaction = conn.BeginTransaction())
                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = transaction;
                    cmd.CommandText = @"
                        INSERT INTO SecondarySongs (Title, OriginalLyrics, TanglishLyrics)
                        VALUES (@title, @orig, @tang)
                        ON CONFLICT(Title) DO UPDATE SET
                            OriginalLyrics = excluded.OriginalLyrics,
                            TanglishLyrics = excluded.TanglishLyrics;
                    ";
                    var pTitle = cmd.Parameters.Add("@title", SqliteType.Text);
                    var pOrig = cmd.Parameters.Add("@orig", SqliteType.Text);
                    var pTang = cmd.Parameters.Add("@tang", SqliteType.Text);

                    foreach (var file in files)
                    {
                        try
                        {
                            string title = Path.GetFileNameWithoutExtension(file).Trim();
                            if (string.IsNullOrWhiteSpace(title)) continue;

                            string raw = File.ReadAllText(file, Encoding.UTF8).Replace("\r\n", "\n").Replace("\r", "\n");
                            string[] parts = raw.Split(new[] { "\n===TANGLISH===\n" }, StringSplitOptions.None);
                            string orig = parts[0].Trim();
                            string tang = parts.Length > 1 ? parts[1].Trim() : "";

                            pTitle.Value = title;
                            pOrig.Value = orig;
                            pTang.Value = tang;
                            cmd.ExecuteNonQuery();
                        }
                        catch { }
                    }

                    transaction.Commit();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[DatabaseHelper.MigrateSongsToSecondaryIfEmpty] Error: {ex.Message}");
            }
        }

        // ====================================================================
        // SONGS OPERATIONS (PrimarySongs + SecondarySongs with Priority)
        // ====================================================================

        public static List<string> GetAllSongTitles()
        {
            var list = new List<string>(25000);
            try
            {
                using (var conn = CreateConnection())
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
                        SELECT Title FROM (
                            SELECT 1 AS Priority, Title FROM PrimarySongs
                            UNION ALL
                            SELECT 2 AS Priority, Title FROM SecondarySongs 
                            WHERE Title NOT IN (SELECT Title FROM PrimarySongs)
                        )
                        ORDER BY Priority ASC, Title ASC;
                    ";
                    using (var reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            if (!reader.IsDBNull(0))
                            {
                                string title = reader.GetString(0);
                                if (!string.IsNullOrWhiteSpace(title))
                                {
                                    list.Add(title);
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[GetAllSongTitles] Error: {ex.Message}");
            }
            return list;
        }

        public static async Task<List<string>> GetAllSongTitlesAsync()
        {
            return await Task.Run(() => GetAllSongTitles());
        }

        public static List<string> SearchSongTitles(string query)
        {
            var list = new List<string>();
            try
            {
                using (var conn = CreateConnection())
                using (var cmd = conn.CreateCommand())
                {
                    if (string.IsNullOrWhiteSpace(query))
                    {
                        cmd.CommandText = @"
                            SELECT Title FROM (
                                SELECT 1 AS Priority, Title FROM PrimarySongs
                                UNION ALL
                                SELECT 2 AS Priority, Title FROM SecondarySongs 
                                WHERE Title NOT IN (SELECT Title FROM PrimarySongs)
                            )
                            ORDER BY Priority ASC, Title ASC;
                        ";
                    }
                    else
                    {
                        cmd.CommandText = @"
                            SELECT Title FROM (
                                SELECT 1 AS Priority, Title FROM PrimarySongs WHERE Title LIKE @query
                                UNION ALL
                                SELECT 2 AS Priority, Title FROM SecondarySongs 
                                WHERE Title LIKE @query
                                  AND Title NOT IN (SELECT Title FROM PrimarySongs)
                            )
                            ORDER BY Priority ASC, Title ASC;
                        ";
                        cmd.Parameters.AddWithValue("@query", "%" + query.Trim() + "%");
                    }

                    using (var reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            if (!reader.IsDBNull(0))
                            {
                                string title = reader.GetString(0);
                                if (!string.IsNullOrWhiteSpace(title))
                                {
                                    list.Add(title);
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SearchSongTitles] Error: {ex.Message}");
            }
            return list;
        }

        public static async Task<List<string>> SearchSongTitlesAsync(string query)
        {
            return await Task.Run(() => SearchSongTitles(query));
        }

        public static (string OriginalLyrics, string TanglishLyrics) GetSongLyrics(string title)
        {
            try
            {
                using (var conn = CreateConnection())
                {
                    // 1. Query PrimarySongs first (Priority 1)
                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.CommandText = "SELECT OriginalLyrics, TanglishLyrics FROM PrimarySongs WHERE Title = @title COLLATE NOCASE LIMIT 1;";
                        cmd.Parameters.AddWithValue("@title", title.Trim());

                        using (var reader = cmd.ExecuteReader())
                        {
                            if (reader.Read())
                            {
                                string orig = reader.IsDBNull(0) ? "" : reader.GetString(0);
                                string tang = reader.IsDBNull(1) ? "" : reader.GetString(1);
                                return (orig, tang);
                            }
                        }
                    }

                    // 2. Query SecondarySongs if not found in PrimarySongs (Priority 2)
                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.CommandText = "SELECT OriginalLyrics, TanglishLyrics FROM SecondarySongs WHERE Title = @title COLLATE NOCASE LIMIT 1;";
                        cmd.Parameters.AddWithValue("@title", title.Trim());

                        using (var reader = cmd.ExecuteReader())
                        {
                            if (reader.Read())
                            {
                                string orig = reader.IsDBNull(0) ? "" : reader.GetString(0);
                                string tang = reader.IsDBNull(1) ? "" : reader.GetString(1);
                                return (orig, tang);
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[GetSongLyrics] Error: {ex.Message}");
            }
            return ("", "");
        }

        public static async Task<(string OriginalLyrics, string TanglishLyrics)> GetSongLyricsAsync(string title)
        {
            return await Task.Run(() => GetSongLyrics(title));
        }

        public static void UpsertSong(string title, string originalLyrics, string tanglishLyrics)
        {
            try
            {
                using (var conn = CreateConnection())
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
                        INSERT INTO PrimarySongs (Title, OriginalLyrics, TanglishLyrics)
                        VALUES (@title, @orig, @tang)
                        ON CONFLICT(Title) DO UPDATE SET
                            OriginalLyrics = excluded.OriginalLyrics,
                            TanglishLyrics = excluded.TanglishLyrics;
                    ";
                    cmd.Parameters.AddWithValue("@title", title.Trim());
                    cmd.Parameters.AddWithValue("@orig", originalLyrics ?? "");
                    cmd.Parameters.AddWithValue("@tang", tanglishLyrics ?? "");
                    cmd.ExecuteNonQuery();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[UpsertSong] Error: {ex.Message}");
                throw;
            }
        }

        public static async Task UpsertSongAsync(string title, string originalLyrics, string tanglishLyrics)
        {
            await Task.Run(() => UpsertSong(title, originalLyrics, tanglishLyrics));
        }

        public static bool DeleteSong(string title)
        {
            try
            {
                using (var conn = CreateConnection())
                {
                    int affected = 0;
                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.CommandText = "DELETE FROM PrimarySongs WHERE Title = @title COLLATE NOCASE;";
                        cmd.Parameters.AddWithValue("@title", title.Trim());
                        affected += cmd.ExecuteNonQuery();
                    }
                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.CommandText = "DELETE FROM SecondarySongs WHERE Title = @title COLLATE NOCASE;";
                        cmd.Parameters.AddWithValue("@title", title.Trim());
                        affected += cmd.ExecuteNonQuery();
                    }
                    return affected > 0;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[DeleteSong] Error: {ex.Message}");
                return false;
            }
        }

        public static async Task<bool> DeleteSongAsync(string title)
        {
            return await Task.Run(() => DeleteSong(title));
        }

        /// <summary>
        /// Highly optimized, asynchronous bulk-insert for song files (.txt).
        /// Reads loose .txt files from a folder and inserts them exclusively into PrimarySongs (never touching SecondarySongs).
        /// </summary>
        public static async Task<int> BulkImportSongFilesAsync(string folderPath, IProgress<(int current, int total, string currentFile)> progress = null)
        {
            return await Task.Run(() =>
            {
                if (!Directory.Exists(folderPath)) return 0;

                var files = Directory.GetFiles(folderPath, "*.txt", SearchOption.AllDirectories);
                int total = files.Length;
                if (total == 0) return 0;

                int imported = 0;
                using (var conn = CreateConnection())
                {
                    SqliteTransaction transaction = null;
                    SqliteCommand cmd = null;

                    try
                    {
                        transaction = conn.BeginTransaction();
                        cmd = conn.CreateCommand();
                        cmd.Transaction = transaction;
                        cmd.CommandText = @"
                            INSERT INTO PrimarySongs (Title, OriginalLyrics, TanglishLyrics)
                            VALUES (@title, @orig, @tang)
                            ON CONFLICT(Title) DO UPDATE SET
                                OriginalLyrics = excluded.OriginalLyrics,
                                TanglishLyrics = excluded.TanglishLyrics;
                        ";

                        var pTitle = cmd.Parameters.Add("@title", SqliteType.Text);
                        var pOrig = cmd.Parameters.Add("@orig", SqliteType.Text);
                        var pTang = cmd.Parameters.Add("@tang", SqliteType.Text);

                        for (int i = 0; i < files.Length; i++)
                        {
                            string file = files[i];
                            try
                            {
                                string title = Path.GetFileNameWithoutExtension(file).Trim();
                                if (string.IsNullOrWhiteSpace(title)) continue;

                                string raw = File.ReadAllText(file, Encoding.UTF8).Replace("\r\n", "\n").Replace("\r", "\n");
                                string[] parts = raw.Split(new[] { "\n===TANGLISH===\n" }, StringSplitOptions.None);
                                string orig = parts[0].Trim();
                                string tang = parts.Length > 1 ? parts[1].Trim() : "";

                                pTitle.Value = title;
                                pOrig.Value = orig;
                                pTang.Value = tang;
                                cmd.ExecuteNonQuery();
                                imported++;

                                // Commit every 500 rows for memory efficiency
                                if (imported % 500 == 0)
                                {
                                    transaction.Commit();
                                    transaction.Dispose();
                                    transaction = conn.BeginTransaction();
                                    cmd.Transaction = transaction;
                                }

                                progress?.Report((i + 1, total, title));
                            }
                            catch { }
                        }

                        transaction.Commit();
                    }
                    finally
                    {
                        cmd?.Dispose();
                        transaction?.Dispose();
                    }
                }

                return imported;
            });
        }

        // ====================================================================
        // BIBLE VERSE OPERATIONS
        // ====================================================================

        public static string GetVerseText(string language, string book, int chapter, int verse)
        {
            try
            {
                using (var conn = CreateConnection())
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
                        SELECT ContentHtml FROM BibleVerses
                        WHERE Language = @lang COLLATE NOCASE AND Book = @book COLLATE NOCASE AND Chapter = @ch AND Verse = @v
                        LIMIT 1;
                    ";
                    cmd.Parameters.AddWithValue("@lang", language ?? "");
                    cmd.Parameters.AddWithValue("@book", book ?? "");
                    cmd.Parameters.AddWithValue("@ch", chapter);
                    cmd.Parameters.AddWithValue("@v", verse);

                    var result = cmd.ExecuteScalar();
                    if (result != null && result != DBNull.Value)
                    {
                        return result.ToString();
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[GetVerseText] Error: {ex.Message}");
            }
            return "";
        }

        public static async Task<string> GetVerseTextAsync(string language, string book, int chapter, int verse)
        {
            return await Task.Run(() => GetVerseText(language, book, chapter, verse));
        }

        public static Dictionary<int, string> GetChapterVerses(string language, string book, int chapter)
        {
            var dict = new Dictionary<int, string>();
            try
            {
                using (var conn = CreateConnection())
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
                        SELECT Verse, ContentHtml FROM BibleVerses
                        WHERE Language = @lang COLLATE NOCASE AND Book = @book COLLATE NOCASE AND Chapter = @ch
                        ORDER BY Verse ASC;
                    ";
                    cmd.Parameters.AddWithValue("@lang", language ?? "");
                    cmd.Parameters.AddWithValue("@book", book ?? "");
                    cmd.Parameters.AddWithValue("@ch", chapter);

                    using (var reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            int v = reader.GetInt32(0);
                            string text = reader.GetString(1);
                            dict[v] = text;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[GetChapterVerses] Error: {ex.Message}");
            }
            return dict;
        }

        public static async Task<Dictionary<int, string>> GetChapterVersesAsync(string language, string book, int chapter)
        {
            return await Task.Run(() => GetChapterVerses(language, book, chapter));
        }

        public static int GetMaxChapter(string language, string book)
        {
            try
            {
                using (var conn = CreateConnection())
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
                        SELECT MAX(Chapter) FROM BibleVerses
                        WHERE (Language = @lang COLLATE NOCASE OR @lang IS NULL OR @lang = '')
                          AND Book = @book COLLATE NOCASE;
                    ";
                    cmd.Parameters.AddWithValue("@lang", (object)language ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@book", book ?? "");
                    var result = cmd.ExecuteScalar();
                    if (result != null && result != DBNull.Value && int.TryParse(result.ToString(), out int max))
                    {
                        return max;
                    }
                }
            }
            catch { }
            return 0;
        }

        /// <summary>
        /// Highly optimized asynchronous bulk-insert for Bible files (.html/.htm).
        /// Parses BibleDataBase hierarchy and uses SQLite transactions to load all verses.
        /// </summary>
        public static async Task<int> BulkImportBibleFilesAsync(string folderPath, IProgress<(int current, int total, string currentItem)> progress = null)
        {
            return await Task.Run(() =>
            {
                if (!Directory.Exists(folderPath)) return 0;

                var files = Directory.GetFiles(folderPath, "*.htm*", SearchOption.AllDirectories);
                int total = files.Length;
                if (total == 0) return 0;

                int versesInserted = 0;

                using (var conn = CreateConnection())
                {
                    SqliteTransaction transaction = null;
                    SqliteCommand cmd = null;

                    try
                    {
                        transaction = conn.BeginTransaction();
                        cmd = conn.CreateCommand();
                        cmd.Transaction = transaction;
                        cmd.CommandText = @"
                            INSERT OR REPLACE INTO BibleVerses (Language, Book, Chapter, Verse, ContentHtml)
                            VALUES (@lang, @book, @ch, @v, @html);
                        ";

                        var pLang = cmd.Parameters.Add("@lang", SqliteType.Text);
                        var pBook = cmd.Parameters.Add("@book", SqliteType.Text);
                        var pCh = cmd.Parameters.Add("@ch", SqliteType.Integer);
                        var pV = cmd.Parameters.Add("@v", SqliteType.Integer);
                        var pHtml = cmd.Parameters.Add("@html", SqliteType.Text);

                        for (int i = 0; i < files.Length; i++)
                        {
                            string file = files[i];
                            try
                            {
                                string relative = Path.GetRelativePath(folderPath, file);
                                string[] parts = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

                                string language = "tamilBible";
                                string bookFolder = "";
                                string chapterStr = Path.GetFileNameWithoutExtension(file);

                                if (parts.Length >= 3)
                                {
                                    language = parts[0];
                                    bookFolder = parts[1];
                                }
                                else if (parts.Length == 2)
                                {
                                    language = Path.GetFileName(folderPath);
                                    bookFolder = parts[0];
                                }

                                if (!int.TryParse(chapterStr, out int chapter)) continue;

                                string book = "";
                                if (int.TryParse(bookFolder, out int bookIdx) && bookIdx >= 1 && bookIdx <= BibleBooksList.Length)
                                {
                                    book = BibleBooksList[bookIdx - 1];
                                }
                                else
                                {
                                    string matched = BibleBooksList.FirstOrDefault(b => b.Equals(bookFolder, StringComparison.OrdinalIgnoreCase));
                                    book = matched ?? bookFolder;
                                }

                                if (string.IsNullOrWhiteSpace(book)) continue;

                                var doc = new HtmlAgilityPack.HtmlDocument();
                                doc.Load(file, Encoding.UTF8);

                                var nodes = doc.DocumentNode.SelectNodes("//*[@id]");
                                if (nodes != null)
                                {
                                    pLang.Value = language;
                                    pBook.Value = book;
                                    pCh.Value = chapter;

                                    foreach (var node in nodes)
                                    {
                                        if (!int.TryParse(node.Id, out int vNum)) continue;

                                        HtmlAgilityPack.HtmlNode txtNode = node.NextSibling;
                                        string text = "";
                                        while (txtNode != null && !(txtNode.NodeType == HtmlAgilityPack.HtmlNodeType.Element && txtNode.Attributes.Contains("id")))
                                        {
                                            if (txtNode.NodeType == HtmlAgilityPack.HtmlNodeType.Text) text += txtNode.InnerText;
                                            txtNode = txtNode.NextSibling;
                                        }

                                        string cleanText = System.Net.WebUtility.HtmlDecode(text).Trim();
                                        if (!string.IsNullOrEmpty(cleanText))
                                        {
                                            pV.Value = vNum;
                                            pHtml.Value = cleanText;
                                            cmd.ExecuteNonQuery();
                                            versesInserted++;

                                            if (versesInserted % 1000 == 0)
                                            {
                                                transaction.Commit();
                                                transaction.Dispose();
                                                transaction = conn.BeginTransaction();
                                                cmd.Transaction = transaction;
                                            }
                                        }
                                    }
                                }

                                progress?.Report((i + 1, total, $"{language} - {book} {chapter}"));
                            }
                            catch { }
                        }

                        transaction.Commit();
                    }
                    finally
                    {
                        cmd?.Dispose();
                        transaction?.Dispose();
                    }
                }

                return versesInserted;
            });
        }

        // ====================================================================
        // EVENTS (BIRTHDAYS & ANNIVERSARIES) OPERATIONS
        // ====================================================================

        public static List<MainWindow.EventItem> GetEvents(string eventType)
        {
            var list = new List<MainWindow.EventItem>();
            try
            {
                using (var conn = CreateConnection())
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "SELECT Name1, Name2, EventDate FROM Events WHERE EventType = @type ORDER BY Id ASC;";
                    cmd.Parameters.AddWithValue("@type", eventType);

                    using (var reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            string n1 = reader.IsDBNull(0) ? "" : reader.GetString(0);
                            string n2 = reader.IsDBNull(1) ? "" : reader.GetString(1);
                            string dt = reader.IsDBNull(2) ? "" : reader.GetString(2);

                            string fullName = !string.IsNullOrWhiteSpace(n2) && !n1.Contains("&") ? $"{n1} & {n2}" : n1;
                            list.Add(new MainWindow.EventItem
                            {
                                Name = fullName,
                                Date = dt,
                                OriginalName = fullName
                            });
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[GetEvents] Error: {ex.Message}");
            }
            return list;
        }

        public static async Task<List<MainWindow.EventItem>> GetEventsAsync(string eventType)
        {
            return await Task.Run(() => GetEvents(eventType));
        }

        public static void SaveEvents(string eventType, IEnumerable<MainWindow.EventItem> items)
        {
            try
            {
                using (var conn = CreateConnection())
                using (var transaction = conn.BeginTransaction())
                {
                    using (var delCmd = conn.CreateCommand())
                    {
                        delCmd.Transaction = transaction;
                        delCmd.CommandText = "DELETE FROM Events WHERE EventType = @type;";
                        delCmd.Parameters.AddWithValue("@type", eventType);
                        delCmd.ExecuteNonQuery();
                    }

                    using (var insCmd = conn.CreateCommand())
                    {
                        insCmd.Transaction = transaction;
                        insCmd.CommandText = "INSERT INTO Events (EventType, Name1, Name2, EventDate) VALUES (@type, @n1, @n2, @dt);";
                        var pType = insCmd.Parameters.AddWithValue("@type", eventType);
                        var p1 = insCmd.Parameters.Add("@n1", SqliteType.Text);
                        var p2 = insCmd.Parameters.Add("@n2", SqliteType.Text);
                        var pDt = insCmd.Parameters.Add("@dt", SqliteType.Text);

                        foreach (var item in items)
                        {
                            if (string.IsNullOrWhiteSpace(item.Name)) continue;
                            string n1 = item.Name.Trim();
                            string n2 = "";
                            if (eventType == "Anniversary" && n1.Contains("&"))
                            {
                                var parts = n1.Split(new[] { '&' }, 2);
                                n1 = parts[0].Trim();
                                n2 = parts[1].Trim();
                            }

                            p1.Value = n1;
                            p2.Value = n2;
                            pDt.Value = item.Date?.Trim() ?? "";
                            insCmd.ExecuteNonQuery();
                        }
                    }

                    transaction.Commit();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SaveEvents] Error: {ex.Message}");
                throw;
            }
        }

        public static async Task SaveEventsAsync(string eventType, IEnumerable<MainWindow.EventItem> items)
        {
            await Task.Run(() => SaveEvents(eventType, items));
        }

        public static void DeleteEventByName(string eventType, string name)
        {
            try
            {
                using (var conn = CreateConnection())
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
                        DELETE FROM Events
                        WHERE EventType = @type
                          AND (Name1 = @name OR (Name1 || ' & ' || Name2) = @name);
                    ";
                    cmd.Parameters.AddWithValue("@type", eventType);
                    cmd.Parameters.AddWithValue("@name", name.Trim());
                    cmd.ExecuteNonQuery();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[DeleteEventByName] Error: {ex.Message}");
            }
        }

        public static async Task DeleteEventByNameAsync(string eventType, string name)
        {
            await Task.Run(() => DeleteEventByName(eventType, name));
        }

        // ====================================================================
        // SETTINGS OPERATIONS (Persistent Key/Value Store)
        // ====================================================================

        public static string GetSetting(string key, string defaultValue = "")
        {
            try
            {
                using (var conn = CreateConnection())
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "SELECT Value FROM Settings WHERE Key = @key LIMIT 1;";
                    cmd.Parameters.AddWithValue("@key", key);
                    var res = cmd.ExecuteScalar();
                    if (res != null && res != DBNull.Value)
                    {
                        return res.ToString();
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[DatabaseHelper.GetSetting] Error: {ex.Message}");
            }
            return defaultValue;
        }

        public static void SaveSetting(string key, string value)
        {
            try
            {
                using (var conn = CreateConnection())
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
                        INSERT INTO Settings (Key, Value)
                        VALUES (@key, @val)
                        ON CONFLICT(Key) DO UPDATE SET Value = excluded.Value;
                    ";
                    cmd.Parameters.AddWithValue("@key", key);
                    cmd.Parameters.AddWithValue("@val", value ?? "");
                    cmd.ExecuteNonQuery();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[DatabaseHelper.SaveSetting] Error: {ex.Message}");
            }
        }

        public static string GetDisplayLanguage(int displaySlot)
        {
            string key = displaySlot switch
            {
                1 => "Display1Language",
                2 => "Display2Language",
                _ => "Display3Language"
            };
            string val = GetSetting(key, "Both");
            if (string.Equals(val, "TamilOnly", StringComparison.OrdinalIgnoreCase)) return "TamilOnly";
            if (string.Equals(val, "TanglishOnly", StringComparison.OrdinalIgnoreCase)) return "TanglishOnly";
            return "Both";
        }

        public static void SaveDisplayLanguage(int displaySlot, string languageMode)
        {
            string key = displaySlot switch
            {
                1 => "Display1Language",
                2 => "Display2Language",
                _ => "Display3Language"
            };
            string normalized = string.Equals(languageMode, "TamilOnly", StringComparison.OrdinalIgnoreCase)
                ? "TamilOnly"
                : string.Equals(languageMode, "TanglishOnly", StringComparison.OrdinalIgnoreCase)
                    ? "TanglishOnly"
                    : "Both";
            SaveSetting(key, normalized);
        }

        // ====================================================================
        // AI VOICE BIBLE SETTINGS (GROQ + MIC PERSISTENCE)
        // ====================================================================

        public static string GetGroqApiKey() => GetSetting("GroqApiKey", "").Trim();

        public static void SaveGroqApiKey(string apiKey) => SaveSetting("GroqApiKey", (apiKey ?? "").Trim());

        public static int GetVoiceMicDeviceIndex()
        {
            string raw = GetSetting("VoiceMicDeviceIndex", "0");
            return int.TryParse(raw, out int idx) && idx >= 0 ? idx : 0;
        }

        public static void SaveVoiceMicDeviceIndex(int deviceIndex)
            => SaveSetting("VoiceMicDeviceIndex", Math.Max(0, deviceIndex).ToString(System.Globalization.CultureInfo.InvariantCulture));

        public static bool GetVoiceAutoLive()
        {
            string raw = GetSetting("VoiceAutoLive", "false");
            return bool.TryParse(raw, out bool val) && val;
        }

        public static void SaveVoiceAutoLive(bool autoLive)
            => SaveSetting("VoiceAutoLive", autoLive ? "true" : "false");

        public static double GetVoiceSensitivity()
        {
            string raw = GetSetting("VoiceSensitivity", "0.015");
            if (double.TryParse(raw, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double val))
            {
                return Math.Clamp(val, 0.002, 0.25);
            }
            return 0.015;
        }

        public static void SaveVoiceSensitivity(double sensitivity)
        {
            double clamped = Math.Clamp(sensitivity, 0.002, 0.25);
            SaveSetting("VoiceSensitivity", clamped.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture));
        }

        public static string GetVoiceSermonMode()
        {
            string raw = GetSetting("VoiceSermonMode", "Tamil");
            if (string.Equals(raw, "Hindi", StringComparison.OrdinalIgnoreCase)) return "Hindi";
            if (string.Equals(raw, "TamilIgnoreHindi", StringComparison.OrdinalIgnoreCase)) return "TamilIgnoreHindi";
            return "Tamil";
        }

        public static void SaveVoiceSermonMode(string sermonMode)
        {
            string normalized = string.Equals(sermonMode, "Hindi", StringComparison.OrdinalIgnoreCase)
                ? "Hindi"
                : string.Equals(sermonMode, "TamilIgnoreHindi", StringComparison.OrdinalIgnoreCase)
                    ? "TamilIgnoreHindi"
                    : "Tamil";
            SaveSetting("VoiceSermonMode", normalized);
        }

        public static string LookupVerseWithFallback(string preferredLanguage, string book, int chapter, int verse)
        {
            if (string.IsNullOrWhiteSpace(book) || chapter < 1 || verse < 1) return "";

            if (!string.IsNullOrWhiteSpace(preferredLanguage))
            {
                string preferred = GetVerseText(preferredLanguage, book, chapter, verse);
                if (!string.IsNullOrWhiteSpace(preferred)) return preferred;
            }

            string[] fallbacks = { "tamilBible", "englishBible", "hindiBible", "marathiBible" };
            foreach (string lang in fallbacks)
            {
                if (string.Equals(lang, preferredLanguage, StringComparison.OrdinalIgnoreCase)) continue;
                string txt = GetVerseText(lang, book, chapter, verse);
                if (!string.IsNullOrWhiteSpace(txt)) return txt;
            }
            return "";
        }
    }
}

