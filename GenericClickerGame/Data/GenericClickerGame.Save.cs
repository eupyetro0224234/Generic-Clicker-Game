using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Runtime.InteropServices;
using GenericClickerGame.Mods;

namespace GenericClickerGame.Data;

public static class Save
{
    private const string FileName = "data.gcg";
    private const string LogFolderName = "log";
    private const string OldErrorFolderName = "error";

    private const int LegacyMagicNumber = 0x474B4331;
    private const int MagicNumber = 0x474B4332;

    private static readonly byte[] XorKey = System.Text.Encoding.ASCII.GetBytes("K4L3B05");

    private const int LegacyHeaderSize = 9;
    private const int HeaderSize = 13;
    private const int SectionLengthFieldSize = 4;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);

    private const uint MB_OK = 0x00000000;
    private const uint MB_ICONWARNING = 0x00000030;

    public static void Hook(IGameContext context)
    {
        if (context == null)
        {
            throw new ArgumentNullException(nameof(context));
        }

        context.OnGameUnloading += (s, e) => SaveScore(context.GetCurrentScore());
    }

    public static string AndroidDirectoryOverride { get; set; }

    private const string AndroidDataRoot = "/storage/emulated/0/Android/data";
    private const string AndroidFallbackPackage = "com.ehopyetro.genericclickergame";

    private static string GetAndroidPackageName()
    {
        try
        {
            string name = File.ReadAllText("/proc/self/cmdline").Split('\0')[0].Trim();

            if (!string.IsNullOrEmpty(name) && name.Contains('.'))
            {
                return name;
            }
        }
        catch
        {
        }

        return AndroidFallbackPackage;
    }

    private static string GetSaveDirectory()
    {
        if (OperatingSystem.IsAndroid())
        {
            if (!string.IsNullOrEmpty(AndroidDirectoryOverride))
            {
                return AndroidDirectoryOverride;
            }

            return Path.Combine(AndroidDataRoot, GetAndroidPackageName());
        }

        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(userProfile, "AppData", "LocalLow", "ehopyetro", "Generic Clicker Game");
    }

    private static string GetSaveFilePath()
    {
        return Path.Combine(GetSaveDirectory(), FileName);
    }

    private static bool _logFolderMigrated;

    public static string LogDirectory
    {
        get
        {
            string logDir = Path.Combine(GetSaveDirectory(), LogFolderName);

            if (!_logFolderMigrated)
            {
                _logFolderMigrated = true;
                MigrateOldErrorFolder(logDir);
            }

            return logDir;
        }
    }

    private static void MigrateOldErrorFolder(string logDir)
    {
        try
        {
            string oldDir = Path.Combine(GetSaveDirectory(), OldErrorFolderName);

            if (!Directory.Exists(oldDir))
            {
                return;
            }

            Directory.CreateDirectory(logDir);

            foreach (string file in Directory.GetFiles(oldDir))
            {
                string name = Path.GetFileName(file);
                string target = Path.Combine(logDir, name);
                int index = 1;

                while (File.Exists(target))
                {
                    target = Path.Combine(logDir, $"{Path.GetFileNameWithoutExtension(name)}_{index}{Path.GetExtension(name)}");
                    index++;
                }

                File.Move(file, target);
            }

            if (Directory.GetFileSystemEntries(oldDir).Length == 0)
            {
                Directory.Delete(oldDir);
            }
        }
        catch
        {
        }
    }

    private static string GetErrorDirectory()
    {
        return LogDirectory;
    }

    private static byte[] XorTransform(byte[] data)
    {
        var result = new byte[data.Length];

        for (int i = 0; i < data.Length; i++)
        {
            result[i] = (byte)(data[i] ^ XorKey[i % XorKey.Length]);
        }

        return result;
    }

    private static byte ComputeLegacyChecksum(int magic, int score)
    {
        byte checksum = 0;

        foreach (byte b in BitConverter.GetBytes(magic))
        {
            checksum ^= b;
        }

        foreach (byte b in BitConverter.GetBytes(score))
        {
            checksum ^= b;
        }

        return checksum;
    }

    private static byte ComputeChecksum(int magic, long score)
    {
        byte checksum = 0;

        foreach (byte b in BitConverter.GetBytes(magic))
        {
            checksum ^= b;
        }

        foreach (byte b in BitConverter.GetBytes(score))
        {
            checksum ^= b;
        }

        return checksum;
    }

    public static long LoadScore()
    {
        string path = GetSaveFilePath();

        if (!File.Exists(path))
        {
            return 0;
        }

        long? score = TryReadScore(path);

        if (score.HasValue)
        {
            return score.Value;
        }

        string errorPath = MoveInvalidSaveToErrorFolder(path);

        lock (WriteLock)
        {
            _cache = null;
        }

        ShowInvalidSaveNotice(errorPath);

        return 0;
    }

    public static string LoadHistory()
    {
        lock (WriteLock)
        {
            try
            {
                return DecryptToString(GetCache().History);
            }
            catch
            {
                return string.Empty;
            }
        }
    }

    public static string LoadUpgrades()
    {
        lock (WriteLock)
        {
            try
            {
                return DecryptToString(GetCache().Upgrades);
            }
            catch
            {
                return string.Empty;
            }
        }
    }

    public static string LoadSection(string name, string legacyFilePath = null)
    {
        lock (WriteLock)
        {
            try
            {
                var cache = GetCache();

                if (cache.Meta.TryGetValue(name, out string stored) && !string.IsNullOrWhiteSpace(stored))
                {
                    TryDeleteLegacy(legacyFilePath);
                    return stored;
                }

                if (!string.IsNullOrEmpty(legacyFilePath) && File.Exists(legacyFilePath))
                {
                    string legacy = File.ReadAllText(legacyFilePath);

                    if (!string.IsNullOrWhiteSpace(legacy))
                    {
                        cache.Meta[name] = legacy;

                        if (WriteCache(cache))
                        {
                            TryDeleteLegacy(legacyFilePath);
                        }

                        return legacy;
                    }
                }
            }
            catch
            {
            }

            return null;
        }
    }

    public static void SaveSection(string name, string json)
    {
        lock (WriteLock)
        {
            try
            {
                var cache = GetCache();

                if (json == null)
                {
                    cache.Meta.Remove(name);
                }
                else
                {
                    cache.Meta[name] = json;
                }

                WriteCache(cache);
            }
            catch
            {
            }
        }
    }

    private static void TryDeleteLegacy(string path)
    {
        try
        {
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
        }
    }

    private static string DecryptToString(byte[] section)
    {
        if (section.Length == 0)
        {
            return string.Empty;
        }

        byte[] decrypted = XorTransform(section);
        return System.Text.Encoding.UTF8.GetString(decrypted);
    }

    private sealed class SaveCache
    {
        public long Score;
        public byte[] History = Array.Empty<byte>();
        public byte[] Upgrades = Array.Empty<byte>();
        public Dictionary<string, string> Meta = new();
    }

    private static SaveCache _cache;

    private static SaveCache GetCache()
    {
        if (_cache != null)
        {
            return _cache;
        }

        var cache = new SaveCache();
        string path = GetSaveFilePath();

        if (File.Exists(path))
        {
            try
            {
                byte[] fileBytes = File.ReadAllBytes(path);
                long? score = TryReadScore(path);
                cache.Score = score ?? 0;

                int offset = GetStoredHeaderSize(fileBytes);
                cache.History = ReadLengthPrefixedSection(fileBytes, ref offset);
                cache.Upgrades = ReadLengthPrefixedSection(fileBytes, ref offset);
                byte[] meta = ReadLengthPrefixedSection(fileBytes, ref offset);

                string metaJson = DecryptToString(meta);

                if (!string.IsNullOrWhiteSpace(metaJson))
                {
                    var parsed = JsonSerializer.Deserialize<Dictionary<string, string>>(metaJson);

                    if (parsed != null)
                    {
                        cache.Meta = parsed;
                    }
                }
            }
            catch
            {
            }
        }

        _cache = cache;
        return cache;
    }

    private static byte[] ReadLengthPrefixedSection(byte[] fileBytes, ref int offset)
    {
        if (fileBytes.Length < offset + SectionLengthFieldSize)
        {
            offset = fileBytes.Length;
            return Array.Empty<byte>();
        }

        int length = BitConverter.ToInt32(fileBytes, offset);
        int dataOffset = offset + SectionLengthFieldSize;

        if (length == 0)
        {
            offset = dataOffset;
            return Array.Empty<byte>();
        }

        if (length < 0 || dataOffset + length > fileBytes.Length)
        {
            offset = fileBytes.Length;
            return Array.Empty<byte>();
        }

        byte[] data = new byte[length];
        Array.Copy(fileBytes, dataOffset, data, 0, length);
        offset = dataOffset + length;
        return data;
    }

    private static int GetStoredHeaderSize(byte[] fileBytes)
    {
        if (fileBytes == null || fileBytes.Length < 4)
        {
            return LegacyHeaderSize;
        }

        byte[] encryptedMagic = new byte[4];
        Array.Copy(fileBytes, encryptedMagic, 4);
        int magic = BitConverter.ToInt32(XorTransform(encryptedMagic), 0);

        return magic == MagicNumber ? HeaderSize : LegacyHeaderSize;
    }

    private static long? TryReadScore(string path)
    {
        try
        {
            byte[] fileBytes = File.ReadAllBytes(path);
            if (fileBytes.Length < LegacyHeaderSize)
            {
                return null;
            }

            byte[] encryptedMagic = new byte[4];
            Array.Copy(fileBytes, encryptedMagic, 4);
            int magic = BitConverter.ToInt32(XorTransform(encryptedMagic), 0);

            if (magic == LegacyMagicNumber)
            {
                if (fileBytes.Length < LegacyHeaderSize)
                {
                    return null;
                }

                byte[] encryptedHeader = new byte[LegacyHeaderSize];
                Array.Copy(fileBytes, encryptedHeader, LegacyHeaderSize);
                byte[] decrypted = XorTransform(encryptedHeader);

                int legacyScore = BitConverter.ToInt32(decrypted, 4);
                if (decrypted[8] != ComputeLegacyChecksum(magic, legacyScore))
                {
                    return null;
                }

                return Math.Max(0, legacyScore);
            }

            if (magic == MagicNumber && fileBytes.Length >= HeaderSize)
            {
                byte[] encryptedHeader = new byte[HeaderSize];
                Array.Copy(fileBytes, encryptedHeader, HeaderSize);
                byte[] decrypted = XorTransform(encryptedHeader);

                long score = BitConverter.ToInt64(decrypted, 4);
                if (decrypted[12] != ComputeChecksum(magic, score))
                {
                    return null;
                }

                return Math.Max(0L, score);
            }

            return null;
        }
        catch
        {
            return null;
        }
    }

    private static string MoveInvalidSaveToErrorFolder(string originalPath)
    {
        try
        {
            string errorDir = GetErrorDirectory();
            Directory.CreateDirectory(errorDir);

            int index = 1;
            string errorPath;

            do
            {
                errorPath = Path.Combine(errorDir, $"data{index}.gcg");
                index++;
            }
            while (File.Exists(errorPath));

            try
            {
                File.Move(originalPath, errorPath, overwrite: false);
            }
            catch
            {
                File.Copy(originalPath, errorPath, overwrite: false);
            }

            return errorPath;
        }
        catch
        {
            return null;
        }
    }

    private static void ShowInvalidSaveNotice(string errorPath)
    {
        try
        {
            string message = errorPath != null
                ? "O arquivo de save estava corrompido ou foi adulterado.\n\n" +
                  $"O arquivo antigo foi guardado em:\n\n{errorPath}\n\n" +
                  "Um novo save foi criado e seu progresso começou do zero."
                : "O arquivo de save estava corrompido ou foi adulterado.\n\n" +
                  "Não foi possível guardar uma cópia do arquivo antigo. " +
                  "Um novo save foi criado e seu progresso começou do zero.";

            MessageBoxW(
                IntPtr.Zero,
                message,
                "Generic Clicker Game",
                MB_OK | MB_ICONWARNING);
        }
        catch
        {
        }
    }

    public static void SaveScore(long score)
    {
        lock (WriteLock)
        {
            var cache = GetCache();
            cache.Score = score;
            WriteCache(cache);
        }
    }

    public static void SaveScoreAndHistory(long score, string historyBlob)
    {
        lock (WriteLock)
        {
            var cache = GetCache();
            cache.Score = score;
            cache.History = EncryptBlob(historyBlob);
            WriteCache(cache);
        }
    }

    public static string GameVersion { get; set; }

    public static string LoadSavedGameVersion()
    {
        return LoadSection(GameVersionSection);
    }

    private const string GameVersionSection = "game_version";
    private const string GameVersionHistorySection = "game_versions";

    private sealed class VersionRecord
    {
        public string Version { get; set; }
        public string FirstSeen { get; set; }
    }

    public static void WarmUpSerialization()
    {
        try
        {
            var list = new List<VersionRecord> { new() { Version = "0.0", FirstSeen = "2026-01-01 00:00:00 -03:00" } };
            JsonSerializer.Deserialize<List<VersionRecord>>(JsonSerializer.Serialize(list));
        }
        catch
        {
        }
    }

    private static int _playedVersionsCount = -1;

    private static List<VersionRecord> ReadVersionHistory(SaveCache cache)
    {
        try
        {
            if (cache.Meta.TryGetValue(GameVersionHistorySection, out var json) && !string.IsNullOrEmpty(json))
            {
                var list = JsonSerializer.Deserialize<List<VersionRecord>>(json) ?? new List<VersionRecord>();
                list.RemoveAll(r => r == null || string.IsNullOrEmpty(r.Version));
                return list;
            }
        }
        catch
        {
        }

        return new List<VersionRecord>();
    }

    private static int[] ParseVersion(string version)
    {
        if (string.IsNullOrWhiteSpace(version))
        {
            return null;
        }

        string[] parts = version.Trim().TrimStart('v', 'V').Split('.');
        var numbers = new int[parts.Length];

        for (int i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], out numbers[i]) || numbers[i] < 0)
            {
                return null;
            }
        }

        return numbers;
    }

    private static int CompareVersions(string a, string b)
    {
        var x = ParseVersion(a);
        var y = ParseVersion(b);

        if (x == null || y == null)
        {
            return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
        }

        int length = Math.Max(x.Length, y.Length);

        for (int i = 0; i < length; i++)
        {
            int left = i < x.Length ? x[i] : 0;
            int right = i < y.Length ? y[i] : 0;

            if (left != right)
            {
                return left.CompareTo(right);
            }
        }

        return 0;
    }

    private static List<VersionRecord> BuildVersionHistory(SaveCache cache, string previousVersion)
    {
        var history = ReadVersionHistory(cache);

        if (history.Count == 0 && !string.IsNullOrEmpty(previousVersion) &&
            (string.IsNullOrEmpty(GameVersion) || CompareVersions(previousVersion, GameVersion) < 0))
        {
            history.Add(new VersionRecord { Version = previousVersion, FirstSeen = null });
        }

        if (string.IsNullOrEmpty(GameVersion))
        {
            return history;
        }

        bool isNewHighest = true;

        foreach (var record in history)
        {
            if (CompareVersions(record.Version, GameVersion) >= 0)
            {
                isNewHighest = false;
                break;
            }
        }

        if (isNewHighest)
        {
            history.Add(new VersionRecord
            {
                Version = GameVersion,
                FirstSeen = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz", System.Globalization.CultureInfo.InvariantCulture)
            });
        }

        return history;
    }

    public static int PlayedVersionsCount()
    {
        if (_playedVersionsCount >= 0)
        {
            return _playedVersionsCount;
        }

        lock (WriteLock)
        {
            try
            {
                var cache = GetCache();
                cache.Meta.TryGetValue(GameVersionSection, out var saved);
                _playedVersionsCount = BuildVersionHistory(cache, saved).Count;
            }
            catch
            {
                _playedVersionsCount = string.IsNullOrEmpty(GameVersion) ? 0 : 1;
            }

            return _playedVersionsCount;
        }
    }

    private static void RecordGameVersion(SaveCache cache)
    {
        if (string.IsNullOrEmpty(GameVersion))
        {
            return;
        }

        cache.Meta.TryGetValue(GameVersionSection, out var previousVersion);
        cache.Meta[GameVersionSection] = GameVersion;

        var history = BuildVersionHistory(cache, previousVersion);
        cache.Meta[GameVersionHistorySection] = JsonSerializer.Serialize(history);
        _playedVersionsCount = history.Count;
    }

    public static void SaveScoreAndUpgrades(long score, string upgradesBlob)
    {
        lock (WriteLock)
        {
            var cache = GetCache();
            cache.Score = score;
            cache.Upgrades = EncryptBlob(upgradesBlob);

            RecordGameVersion(cache);

            WriteCache(cache);
        }
    }

    private static byte[] EncryptBlob(string blob)
    {
        return string.IsNullOrEmpty(blob)
            ? Array.Empty<byte>()
            : XorTransform(System.Text.Encoding.UTF8.GetBytes(blob));
    }

    private static readonly object WriteLock = new();

    private static bool WriteCache(SaveCache cache)
    {
        try
        {
            string dir = GetSaveDirectory();
            Directory.CreateDirectory(dir);

            string path = GetSaveFilePath();
            string tempPath = path + ".tmp";

            long score = cache.Score;
            byte[] magicBytes = BitConverter.GetBytes(MagicNumber);
            byte[] scoreBytes = BitConverter.GetBytes(score);
            byte checksum = ComputeChecksum(MagicNumber, score);

            byte[] header = new byte[HeaderSize];
            Array.Copy(magicBytes, 0, header, 0, 4);
            Array.Copy(scoreBytes, 0, header, 4, 8);
            header[12] = checksum;

            byte[] encryptedHeader = XorTransform(header);

            string metaJson = cache.Meta.Count > 0 ? JsonSerializer.Serialize(cache.Meta) : string.Empty;
            byte[] metaSection = EncryptBlob(metaJson);

            using (var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write))
            {
                stream.Write(encryptedHeader, 0, encryptedHeader.Length);
                WriteSection(stream, cache.History);
                WriteSection(stream, cache.Upgrades);
                WriteSection(stream, metaSection);
            }

            File.Copy(tempPath, path, overwrite: true);
            File.Delete(tempPath);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void WriteSection(Stream stream, byte[] section)
    {
        section ??= Array.Empty<byte>();

        byte[] lengthBytes = BitConverter.GetBytes(section.Length);
        stream.Write(lengthBytes, 0, lengthBytes.Length);

        if (section.Length > 0)
        {
            stream.Write(section, 0, section.Length);
        }
    }
}