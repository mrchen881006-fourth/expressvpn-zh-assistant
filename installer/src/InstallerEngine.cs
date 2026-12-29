using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace HanhuaInstaller
{
    internal enum ExeState { Missing, Original, Patched, Unknown }

    internal sealed class DataSignals
    {
        public bool Readable;
        public string Error = "";
        public int TranslationsCount;
        public int FiCoverage;
        public int ZhCoverage;
        public int ZhSlotPresent;
        public bool OverrideExists;
        public bool OverrideSynced;
    }

    /// <summary>
    /// All installer logic lives here: backup/baseline handling, the in-place exe
    /// label patch, embedded language pack, PowerShell data step, verification,
    /// Split Tunnel orchestration, service restart, restore and automatic rollback.
    /// The UI only collects options, calls these methods on a worker thread and
    /// renders the log/result.
    /// </summary>
    internal static class InstallerEngine
    {
        private static readonly string[] BaselineFiles = new string[]
        {
            AppInfo.ClientExeFile, AppInfo.RccFile, AppInfo.DataFile, AppInfo.SettingsFile
        };

        // ------------------------------------------------------------------
        // Paths, configuration, small utilities
        // ------------------------------------------------------------------
        public static string DefaultInstallDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "ExpressVPN"); }
        }

        public static string DefaultAppDataDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ExpressVPN"); }
        }

        public static string DefaultBackupRoot
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "HanhuaEverything"); }
        }

        private static string FullPath(string path)
        {
            string full = Path.GetFullPath(path.Trim());
            while (full.Length > 3 && (full.EndsWith("\\", StringComparison.Ordinal) || full.EndsWith("/", StringComparison.Ordinal)))
            {
                full = full.Substring(0, full.Length - 1);
            }
            return full;
        }

        private static bool SamePath(string a, string b)
        {
            try { return string.Equals(FullPath(a), FullPath(b), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        /// <summary>Real ExpressVPN install locations that sandbox mode must never touch (x64, x86, system drive).</summary>
        private static bool IsRealInstallLocation(string path)
        {
            if (SamePath(path, DefaultInstallDir)) return true;
            try
            {
                string x86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
                if (!string.IsNullOrEmpty(x86) && SamePath(path, Path.Combine(x86, "ExpressVPN"))) return true;
            }
            catch { }
            try
            {
                string root = Path.GetPathRoot(Environment.SystemDirectory);
                if (!string.IsNullOrEmpty(root) && SamePath(path, Path.Combine(root, "Program Files", "ExpressVPN"))) return true;
            }
            catch { }
            return false;
        }

        public static bool IsAdministrator()
        {
            try
            {
                using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                {
                    WindowsPrincipal principal = new WindowsPrincipal(identity);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch { return false; }
        }

        /// <summary>Resolve default/override paths and enforce sandbox safety rules.</summary>
        public static EngineConfig Prepare(EngineConfig raw)
        {
            EngineConfig cfg = (raw ?? new EngineConfig()).Clone();
            if (string.IsNullOrWhiteSpace(cfg.InstallDir)) cfg.InstallDir = DefaultInstallDir;
            if (string.IsNullOrWhiteSpace(cfg.AppDataDir)) cfg.AppDataDir = DefaultAppDataDir;
            if (string.IsNullOrWhiteSpace(cfg.BackupRoot)) cfg.BackupRoot = DefaultBackupRoot;
            cfg.InstallDir = FullPath(cfg.InstallDir);
            cfg.AppDataDir = FullPath(cfg.AppDataDir);
            cfg.BackupRoot = FullPath(cfg.BackupRoot);
            if (cfg.Sandbox)
            {
                if (!cfg.InstallDirSet || !cfg.AppDataDirSet || !cfg.BackupRootSet)
                {
                    throw new InstallerException(ExitCodes.Usage,
                        "沙箱模式（--sandbox）必须同时显式指定 --install-dir、--appdata-dir、--backup-root，并指向临时测试副本。");
                }
                if (IsRealInstallLocation(cfg.InstallDir)
                    || SamePath(cfg.AppDataDir, DefaultAppDataDir)
                    || SamePath(cfg.BackupRoot, DefaultBackupRoot))
                {
                    throw new InstallerException(ExitCodes.Usage,
                        "沙箱模式禁止使用真实 ExpressVPN 目录或真实备份目录（Program Files\\ExpressVPN、%LOCALAPPDATA%\\ExpressVPN、ProgramData\\HanhuaEverything）。请改用临时副本。");
                }
                // Sandbox never touches the real GUI/service/CLI and never launches anything.
                cfg.NoService = true;
                cfg.NoCli = true;
                cfg.NoLaunch = true;
            }
            return cfg;
        }

        private static string NowIso()
        {
            return DateTimeOffset.Now.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);
        }

        private static string Shorten(string text, int max)
        {
            if (text == null) return "";
            text = text.Trim();
            if (text.Length <= max) return text;
            return text.Substring(0, max) + "…";
        }

        private static string FirstLine(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            foreach (string line in text.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string trimmed = line.Trim();
                if (trimmed.Length > 0) return trimmed;
            }
            return "";
        }

        private static int ToInt(object value)
        {
            if (value == null) return 0;
            try { return Convert.ToInt32(value, CultureInfo.InvariantCulture); } catch { return 0; }
        }

        private static string Sha256File(string path)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (SHA256 sha = SHA256.Create())
            {
                return ResourceStore.Hex(sha.ComputeHash(fs));
            }
        }

        private static string SourcePath(EngineConfig cfg, string name)
        {
            if (name == AppInfo.ClientExeFile) return Path.Combine(cfg.InstallDir, AppInfo.ClientExeFile);
            if (name == AppInfo.RccFile) return Path.Combine(cfg.InstallDir, AppInfo.RccFile);
            if (name == AppInfo.DataFile) return Path.Combine(cfg.InstallDir, AppInfo.DataSubDir, AppInfo.DataFile);
            if (name == AppInfo.SettingsFile) return Path.Combine(cfg.AppDataDir, AppInfo.SettingsFile);
            if (name == AppInfo.OverrideFile) return Path.Combine(cfg.InstallDir, AppInfo.DataSubDir, AppInfo.OverrideFile);
            throw new ArgumentException("未知文件角色：" + name);
        }

        private static string SettingsPathOf(EngineConfig cfg)
        {
            return Path.Combine(cfg.AppDataDir, AppInfo.SettingsFile);
        }

        private static string OverridePathOf(EngineConfig cfg)
        {
            return Path.Combine(cfg.InstallDir, AppInfo.DataSubDir, AppInfo.OverrideFile);
        }

        private static string DataPathOf(EngineConfig cfg)
        {
            return Path.Combine(cfg.InstallDir, AppInfo.DataSubDir, AppInfo.DataFile);
        }

        // ------------------------------------------------------------------
        // File I/O helpers (atomic, retrying, UTF-8 no BOM)
        // ------------------------------------------------------------------
        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        private static void ClearReadOnly(string path)
        {
            if (!File.Exists(path)) return;
            try
            {
                FileAttributes attrs = File.GetAttributes(path);
                if ((attrs & FileAttributes.ReadOnly) != 0)
                {
                    File.SetAttributes(path, attrs & ~FileAttributes.ReadOnly);
                }
            }
            catch { }
        }

        private static byte[] ReadAllBytesRetry(string path)
        {
            Exception last = null;
            for (int attempt = 0; attempt < 6; attempt++)
            {
                try
                {
                    using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (MemoryStream ms = new MemoryStream())
                    {
                        fs.CopyTo(ms);
                        return ms.ToArray();
                    }
                }
                catch (IOException ex) { last = ex; Thread.Sleep(250); }
                catch (UnauthorizedAccessException ex) { last = ex; Thread.Sleep(250); }
            }
            throw new InstallerException(ExitCodes.General, "无法读取文件：" + path + (last == null ? "" : "（" + last.Message + "）"));
        }

        /// <summary>Write bytes atomically: temp file in the same directory, then replace/move, with retries.</summary>
        private static void WriteBytesAtomic(string path, byte[] bytes, string what)
        {
            Exception last = null;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                string tmp = path + ".hanhua-" + Guid.NewGuid().ToString("N").Substring(0, 10) + ".tmp";
                try
                {
                    ClearReadOnly(path);
                    File.WriteAllBytes(tmp, bytes);
                    if (File.Exists(path))
                    {
                        try
                        {
                            File.Replace(tmp, path, null, true);
                        }
                        catch (IOException)
                        {
                            // Some filesystems do not support Replace; fall back to overwrite.
                            File.Copy(tmp, path, true);
                            TryDelete(tmp);
                        }
                        catch (PlatformNotSupportedException)
                        {
                            File.Copy(tmp, path, true);
                            TryDelete(tmp);
                        }
                    }
                    else
                    {
                        File.Move(tmp, path);
                    }
                    return;
                }
                catch (IOException ex) { last = ex; TryDelete(tmp); Thread.Sleep(350); }
                catch (UnauthorizedAccessException ex) { last = ex; TryDelete(tmp); Thread.Sleep(350); }
            }
            throw new InstallerException(ExitCodes.General, "写入 " + what + " 失败：" + (last == null ? "未知错误" : last.Message) + "。请确认文件未被占用且具有管理员权限。");
        }

        private static void DeleteFileRetry(string path)
        {
            // Never remove directories here; a directory at a file path was not created by us.
            if (Directory.Exists(path)) return;
            Exception last = null;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                try
                {
                    if (!File.Exists(path)) return;
                    ClearReadOnly(path);
                    File.Delete(path);
                    return;
                }
                catch (IOException ex) { last = ex; Thread.Sleep(300); }
                catch (UnauthorizedAccessException ex) { last = ex; Thread.Sleep(300); }
            }
            throw new InstallerException(ExitCodes.General, "无法删除文件：" + path + (last == null ? "" : "（" + last.Message + "）"));
        }

        // ------------------------------------------------------------------
        // Version detection and exe label patch
        // ------------------------------------------------------------------
        public static VersionInfo DetectVersion(string installDir)
        {
            VersionInfo info = new VersionInfo();
            string versionPath = Path.Combine(installDir, AppInfo.VersionFile);
            string exePath = Path.Combine(installDir, AppInfo.ClientExeFile);
            string txt = null;
            if (File.Exists(versionPath))
            {
                try
                {
                    using (FileStream fs = new FileStream(versionPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (StreamReader sr = new StreamReader(fs, Encoding.UTF8, true))
                    {
                        string line;
                        while ((line = sr.ReadLine()) != null)
                        {
                            line = line.Trim().TrimStart('\uFEFF');
                            if (line.Length > 0) { txt = line; break; }
                        }
                    }
                }
                catch { txt = null; }
            }
            string fileVersion = "";
            int fmajor = -1;
            int fminor = -1;
            if (File.Exists(exePath))
            {
                try
                {
                    FileVersionInfo vi = FileVersionInfo.GetVersionInfo(exePath);
                    fileVersion = (vi.FileVersion ?? "").Trim();
                    Match m = Regex.Match(fileVersion, @"^(\d+)\.(\d+)");
                    if (m.Success)
                    {
                        fmajor = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                        fminor = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                    }
                }
                catch { fileVersion = ""; }
            }
            if (txt != null)
            {
                info.Raw = txt;
                info.Source = "version.txt";
                bool shapeOk = Regex.IsMatch(txt, @"^14\.4\.\d+(\+\d+)?$");
                if (!shapeOk)
                {
                    info.Supported = false;
                    info.Error = "检测到 ExpressVPN 版本 " + txt + "，本工具仅支持 14.4.x。";
                    return info;
                }
                if (fmajor >= 0 && !(fmajor == 14 && fminor == 4))
                {
                    info.Supported = false;
                    info.Error = "version.txt 显示 " + txt + "，但 expressvpn-client.exe 的文件版本为 " + fileVersion + "，两者不一致；本工具仅支持 14.4.x。";
                    return info;
                }
                info.Normalized = txt;
                info.Supported = true;
                return info;
            }
            if (fileVersion.Length > 0 && fmajor >= 0)
            {
                info.Raw = fileVersion;
                info.Source = "exe FileVersion";
                if (!(fmajor == 14 && fminor == 4))
                {
                    info.Supported = false;
                    info.Error = "检测到 ExpressVPN 文件版本 " + fileVersion + "，本工具仅支持 14.4.x。";
                    return info;
                }
                info.Normalized = fileVersion;
                info.Supported = true;
                return info;
            }
            info.Supported = false;
            info.Error = "无法识别 ExpressVPN 版本（缺少 version.txt，且 exe 没有可用的文件版本信息）。本工具仅支持 14.4.x。";
            return info;
        }

        private static int FindPattern(byte[] data, byte[] pattern, int start)
        {
            if (pattern.Length == 0 || data.Length < pattern.Length) return -1;
            int limit = data.Length - pattern.Length;
            for (int i = Math.Max(0, start); i <= limit; i++)
            {
                if (data[i] != pattern[0]) continue;
                bool ok = true;
                for (int j = 1; j < pattern.Length; j++)
                {
                    if (data[i + j] != pattern[j]) { ok = false; break; }
                }
                if (ok) return i;
            }
            return -1;
        }

        private static int CountPattern(byte[] data, byte[] pattern)
        {
            int count = 0;
            int index = 0;
            while ((index = FindPattern(data, pattern, index)) >= 0)
            {
                count++;
                index += 1;
            }
            return count;
        }

        private static ExeState AnalyzeExe(byte[] bytes)
        {
            if (bytes == null) return ExeState.Missing;
            byte[] oldPat = Encoding.Unicode.GetBytes(AppInfo.OriginalLabel);
            byte[] newPat = Encoding.Unicode.GetBytes(AppInfo.PatchedLabel);
            int oldCount = CountPattern(bytes, oldPat);
            int newCount = CountPattern(bytes, newPat);
            if (oldCount == 1 && newCount == 0) return ExeState.Original;
            if (oldCount == 0 && newCount == 1) return ExeState.Patched;
            return ExeState.Unknown;
        }

        /// <summary>Replace the single UTF-16LE "Suomeksi" with 简体中文（中国） (same 16-byte length).</summary>
        private static byte[] PatchExeBytes(byte[] original)
        {
            byte[] oldPat = Encoding.Unicode.GetBytes(AppInfo.OriginalLabel);
            byte[] newPat = Encoding.Unicode.GetBytes(AppInfo.PatchedLabel);
            if (oldPat.Length != newPat.Length) throw new InstallerException(ExitCodes.General, "内部错误：语言标签长度不一致。");
            if (CountPattern(original, oldPat) != 1 || CountPattern(original, newPat) != 0)
            {
                throw new InstallerException(ExitCodes.Unsupported, "exe 中未找到唯一的 Suomeksi 标签（或已存在其他修改），无法安全打补丁。");
            }
            byte[] patched = (byte[])original.Clone();
            int index = FindPattern(original, oldPat, 0);
            Buffer.BlockCopy(newPat, 0, patched, index, newPat.Length);
            return patched;
        }

        // ------------------------------------------------------------------
        // JSON data signals / settings helpers
        // ------------------------------------------------------------------
        private static DataSignals ReadDataSignals(string dataPath, string overridePath)
        {
            DataSignals s = new DataSignals();
            s.OverrideExists = File.Exists(overridePath);
            if (s.OverrideExists)
            {
                try
                {
                    Dictionary<string, object> ov = Json.ParseObject(File.ReadAllText(overridePath, Encoding.UTF8));
                    Dictionary<string, object> ovTr = Json.AsObject(Json.Get(ov, "translations"));
                    if (ovTr != null)
                    {
                        int okCount = 0;
                        foreach (KeyValuePair<string, string> pair in PlaceNames.Map)
                        {
                            Dictionary<string, object> e = ovTr.ContainsKey(pair.Key) ? Json.AsObject(ovTr[pair.Key]) : null;
                            if (e != null
                                && string.Equals(Json.GetString(e, "fi", null), pair.Value, StringComparison.Ordinal)
                                && string.Equals(Json.GetString(e, "zh", null), pair.Value, StringComparison.Ordinal))
                            {
                                okCount++;
                            }
                        }
                        s.OverrideSynced = okCount == AppInfo.MappingCount;
                    }
                }
                catch { s.OverrideSynced = false; }
            }
            try
            {
                Dictionary<string, object> root = Json.ParseObject(File.ReadAllText(dataPath, Encoding.UTF8));
                Dictionary<string, object> meta = Json.AsObject(Json.Get(root, "modernRegionMeta"));
                Dictionary<string, object> tr = meta == null ? null : Json.AsObject(Json.Get(meta, "translations"));
                if (tr == null) throw new FormatException("缺少 modernRegionMeta.translations");
                s.TranslationsCount = tr.Count;
                foreach (KeyValuePair<string, string> pair in PlaceNames.Map)
                {
                    Dictionary<string, object> entry = tr.ContainsKey(pair.Key) ? Json.AsObject(tr[pair.Key]) : null;
                    if (entry == null) continue;
                    if (entry.ContainsKey("zh")) s.ZhSlotPresent++;
                    string fi = Json.GetString(entry, "fi", null);
                    string zh = Json.GetString(entry, "zh", null);
                    if (fi != null && string.Equals(fi, pair.Value, StringComparison.Ordinal)) s.FiCoverage++;
                    if (zh != null && string.Equals(zh, pair.Value, StringComparison.Ordinal)) s.ZhCoverage++;
                }
                s.Readable = true;
            }
            catch (Exception ex)
            {
                s.Readable = false;
                s.Error = ex.Message;
            }
            return s;
        }

        private static string ReadSettingsLanguage(string path)
        {
            try
            {
                Dictionary<string, object> obj = Json.ParseObject(File.ReadAllText(path, Encoding.UTF8));
                return Json.GetString(obj, "language", null);
            }
            catch { return null; }
        }

        private static PristineCheck InspectPristine(EngineConfig cfg)
        {
            PristineCheck pc = new PristineCheck();
            List<string> reasons = new List<string>();
            string exePath = Path.Combine(cfg.InstallDir, AppInfo.ClientExeFile);
            string rccPath = Path.Combine(cfg.InstallDir, AppInfo.RccFile);
            string dataPath = DataPathOf(cfg);
            string overridePath = OverridePathOf(cfg);
            if (File.Exists(exePath))
            {
                try
                {
                    ExeState st = AnalyzeExe(ReadAllBytesRetry(exePath));
                    if (st == ExeState.Patched) reasons.Add("expressvpn-client.exe 已是中文标签版本");
                    else if (st == ExeState.Unknown) reasons.Add("expressvpn-client.exe 不符合 14.4.x 原版结构");
                }
                catch (Exception ex) { reasons.Add("无法读取 expressvpn-client.exe：" + ex.Message); }
            }
            else reasons.Add("缺少 expressvpn-client.exe");
            if (File.Exists(rccPath))
            {
                try
                {
                    if (string.Equals(Sha256File(rccPath), ResourceStore.RccSha256(), StringComparison.OrdinalIgnoreCase)) reasons.Add("translations.rcc 是本工具的精简中文语言包");
                }
                catch { reasons.Add("无法读取 translations.rcc"); }
            }
            else reasons.Add("缺少 translations.rcc");
            if (File.Exists(dataPath))
            {
                DataSignals ds = ReadDataSignals(dataPath, overridePath);
                if (ds.Readable && (ds.FiCoverage > 0 || ds.ZhCoverage > 0 || ds.ZhSlotPresent > 0))
                {
                    reasons.Add("data.json 中已包含中文地名槽（zh 槽 " + ds.ZhSlotPresent + " 个，fi 命中 " + ds.FiCoverage + "，zh 命中 " + ds.ZhCoverage + "）");
                }
                else if (!ds.Readable)
                {
                    reasons.Add("无法读取 data.json 判断是否为原版：" + ds.Error);
                }
            }
            else reasons.Add("缺少 data/data.json");
            if (File.Exists(overridePath)) reasons.Add("已存在 modern_region_meta_override.json");
            pc.Pristine = reasons.Count == 0;
            pc.Reason = pc.Pristine ? "文件为 14.4.x 原版结构" : string.Join("；", reasons.ToArray());
            return pc;
        }

        // ------------------------------------------------------------------
        // Baseline and timestamped snapshot
        // ------------------------------------------------------------------
        private static BaselineInfo LoadBaseline(EngineConfig cfg)
        {
            BaselineInfo info = new BaselineInfo();
            info.Dir = Path.Combine(cfg.BackupRoot, "baseline");
            string manifestPath = Path.Combine(info.Dir, "manifest.json");
            bool dirExists = Directory.Exists(info.Dir);
            if (!dirExists && !File.Exists(manifestPath))
            {
                info.Exists = false;
                info.Valid = false;
                info.Error = "";
                return info;
            }
            info.Exists = true;
            if (!File.Exists(manifestPath))
            {
                info.Valid = false;
                info.Error = "基线目录缺少 manifest.json";
                return info;
            }
            try
            {
                Dictionary<string, object> manifest = Json.ParseObject(File.ReadAllText(manifestPath, Encoding.UTF8));
                info.Manifest = manifest;
                info.Version = Json.GetString(manifest, "version", "");
                info.CreatedAt = Json.GetString(manifest, "createdAt", "");
                Dictionary<string, object> files = Json.AsObject(Json.Get(manifest, "files"));
                if (files == null) throw new FormatException("manifest.json 缺少 files");
                foreach (string name in BaselineFiles)
                {
                    Dictionary<string, object> entry = files.ContainsKey(name) ? Json.AsObject(files[name]) : null;
                    if (entry == null) throw new FormatException("manifest.json 缺少文件记录：" + name);
                    string path = Path.Combine(info.Dir, name);
                    if (!File.Exists(path)) throw new FileNotFoundException("基线文件缺失：" + name);
                    string expect = Json.GetString(entry, "sha256", "");
                    long size = 0;
                    try { size = Convert.ToInt64(Json.Get(entry, "size", 0L), CultureInfo.InvariantCulture); } catch { size = -1; }
                    FileInfo fi = new FileInfo(path);
                    if (size >= 0 && fi.Length != size) throw new InvalidDataException("基线文件大小不符：" + name);
                    string actual = Sha256File(path);
                    if (!string.Equals(actual, expect, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("基线文件 SHA256 不符：" + name);
                }
                info.Valid = true;
            }
            catch (Exception ex)
            {
                info.Valid = false;
                info.Error = ex.Message;
            }
            return info;
        }

        private static BaselineInfo CreateBaseline(EngineConfig cfg, VersionInfo ver)
        {
            string baselineDir = Path.Combine(cfg.BackupRoot, "baseline");
            string staging = Path.Combine(cfg.BackupRoot, "baseline.tmp-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(staging);
                Dictionary<string, object> files = new Dictionary<string, object>();
                foreach (string name in BaselineFiles)
                {
                    string src = SourcePath(cfg, name);
                    if (!File.Exists(src)) throw new FileNotFoundException("找不到原始文件：" + src);
                    string dst = Path.Combine(staging, name);
                    File.Copy(src, dst, true);
                    string srcHash = Sha256File(src);
                    string dstHash = Sha256File(dst);
                    if (!string.Equals(srcHash, dstHash, StringComparison.OrdinalIgnoreCase)) throw new IOException("基线复制后哈希不一致：" + name);
                    Dictionary<string, object> entry = new Dictionary<string, object>();
                    entry["sha256"] = dstHash;
                    entry["size"] = new FileInfo(dst).Length;
                    files[name] = entry;
                }
                Dictionary<string, object> manifest = new Dictionary<string, object>();
                manifest["schemaVersion"] = 1;
                manifest["product"] = AppInfo.ProductName;
                manifest["createdAt"] = NowIso();
                manifest["version"] = ver.Normalized;
                manifest["installDir"] = cfg.InstallDir;
                manifest["settingsExisted"] = true;
                manifest["files"] = files;
                File.WriteAllText(Path.Combine(staging, "manifest.json"), Json.Pretty(manifest), new UTF8Encoding(false));
                if (Directory.Exists(baselineDir))
                {
                    if (Directory.GetFileSystemEntries(baselineDir).Length == 0) Directory.Delete(baselineDir);
                    else throw new IOException("baseline 目录已存在且非空");
                }
                Directory.Move(staging, baselineDir);
                BaselineInfo info = LoadBaseline(cfg);
                if (!info.Valid) throw new IOException("基线写入后校验失败：" + info.Error);
                return info;
            }
            catch (Exception ex)
            {
                try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch { }
                if (ex is InstallerException) throw;
                throw new InstallerException(ExitCodes.Baseline, "创建原始基线备份失败：" + ex.Message + "。未修改 ExpressVPN 文件。");
            }
        }

        private static string ArchiveBaseline(EngineConfig cfg, BaselineInfo baseline, Action<string> log)
        {
            string archiveRoot = Path.Combine(cfg.BackupRoot, "baseline-archive");
            Directory.CreateDirectory(archiveRoot);
            string safeVersion = Regex.Replace(baseline.Version ?? "unknown", @"[^0-9A-Za-z._+-]", "_");
            string dest = Path.Combine(archiveRoot, safeVersion + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            if (Directory.Exists(dest)) dest = dest + "-" + Guid.NewGuid().ToString("N").Substring(0, 4);
            Directory.Move(baseline.Dir, dest);
            return dest;
        }

        private static SnapshotInfo CaptureSnapshot(EngineConfig cfg, string kind)
        {
            string backupsRoot = Path.Combine(cfg.BackupRoot, "backups");
            string createdAt = NowIso();
            string name = kind + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 4);
            string dir = Path.Combine(backupsRoot, name);
            try
            {
                Directory.CreateDirectory(dir);
                SnapshotInfo snap = new SnapshotInfo();
                snap.Dir = dir;
                snap.Kind = kind;
                snap.CreatedAt = createdAt;
                Dictionary<string, object> files = new Dictionary<string, object>();
                foreach (string fname in BaselineFiles)
                {
                    string src = SourcePath(cfg, fname);
                    bool exists = File.Exists(src);
                    Dictionary<string, object> entry = new Dictionary<string, object>();
                    entry["existed"] = exists;
                    if (exists)
                    {
                        string dst = Path.Combine(dir, fname);
                        File.Copy(src, dst, true);
                        string h = Sha256File(dst);
                        if (!string.Equals(h, Sha256File(src), StringComparison.OrdinalIgnoreCase)) throw new IOException("备份复制后哈希不一致：" + fname);
                        entry["sha256"] = h;
                        entry["size"] = new FileInfo(dst).Length;
                        snap.Hashes[fname] = h;
                        if (fname == AppInfo.SettingsFile) snap.SettingsExisted = true;
                    }
                    files[fname] = entry;
                }
                string overrideSrc = OverridePathOf(cfg);
                bool ovExists = File.Exists(overrideSrc);
                snap.OverrideExisted = ovExists;
                Dictionary<string, object> ovEntry = new Dictionary<string, object>();
                ovEntry["existed"] = ovExists;
                if (ovExists)
                {
                    string dst = Path.Combine(dir, AppInfo.OverrideFile);
                    File.Copy(overrideSrc, dst, true);
                    string h = Sha256File(dst);
                    if (!string.Equals(h, Sha256File(overrideSrc), StringComparison.OrdinalIgnoreCase)) throw new IOException("备份复制后哈希不一致：override");
                    ovEntry["sha256"] = h;
                    ovEntry["size"] = new FileInfo(dst).Length;
                    snap.Hashes[AppInfo.OverrideFile] = h;
                }
                files[AppInfo.OverrideFile] = ovEntry;
                Dictionary<string, object> manifest = new Dictionary<string, object>();
                manifest["schemaVersion"] = 1;
                manifest["kind"] = kind;
                manifest["createdAt"] = createdAt;
                manifest["installDir"] = cfg.InstallDir;
                manifest["files"] = files;
                snap.Manifest = manifest;
                File.WriteAllText(snap.ManifestPath, Json.Pretty(manifest), new UTF8Encoding(false));
                return snap;
            }
            catch (Exception ex)
            {
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
                if (ex is InstallerException) throw;
                throw new InstallerException(ExitCodes.General, "创建时间戳备份失败：" + ex.Message + "。未修改任何文件。");
            }
        }

        private static void RestoreSnapshotFiles(SnapshotInfo snap, EngineConfig cfg, Action<string> log)
        {
            foreach (string fname in BaselineFiles)
            {
                string target = SourcePath(cfg, fname);
                if (snap.Hashes.ContainsKey(fname))
                {
                    byte[] bytes = ReadAllBytesRetry(Path.Combine(snap.Dir, fname));
                    WriteBytesAtomic(target, bytes, fname);
                }
                else
                {
                    DeleteFileRetry(target);
                }
            }
            string overrideTarget = OverridePathOf(cfg);
            if (snap.OverrideExisted) WriteBytesAtomic(overrideTarget, ReadAllBytesRetry(Path.Combine(snap.Dir, AppInfo.OverrideFile)), AppInfo.OverrideFile);
            else DeleteFileRetry(overrideTarget);
        }

        private static void RestoreBaselineFiles(BaselineInfo baseline, EngineConfig cfg, Action<string> log)
        {
            foreach (string fname in BaselineFiles)
            {
                byte[] bytes = ReadAllBytesRetry(Path.Combine(baseline.Dir, fname));
                WriteBytesAtomic(SourcePath(cfg, fname), bytes, fname);
                log("  已恢复：" + fname);
            }
            string overrideTarget = OverridePathOf(cfg);
            if (Directory.Exists(overrideTarget)) log("  提示：override 路径是已存在的同名目录，已保留（非本工具创建）。");
            else { DeleteFileRetry(overrideTarget); log("  已移除：" + AppInfo.OverrideFile); }
        }

        private static void VerifyRestoredBaseline(EngineConfig cfg, BaselineInfo baseline)
        {
            Dictionary<string, object> files = Json.AsObject(Json.Get(baseline.Manifest, "files"));
            foreach (string fname in BaselineFiles)
            {
                string expect = Json.GetString(files.ContainsKey(fname) ? files[fname] : null, "sha256", "");
                string target = SourcePath(cfg, fname);
                if (!File.Exists(target)) throw new InstallerException(ExitCodes.VerifyFailed, "还原后缺少文件：" + fname);
                if (!string.Equals(Sha256File(target), expect, StringComparison.OrdinalIgnoreCase)) throw new InstallerException(ExitCodes.VerifyFailed, "还原后哈希与基线不一致：" + fname);
            }
            if (File.Exists(OverridePathOf(cfg))) throw new InstallerException(ExitCodes.VerifyFailed, "还原后 modern_region_meta_override.json 仍然存在。");
        }

        private static List<string> VerifySnapshotFiles(SnapshotInfo snap, EngineConfig cfg)
        {
            List<string> mismatches = new List<string>();
            foreach (string fname in BaselineFiles)
            {
                string target = SourcePath(cfg, fname);
                if (snap.Hashes.ContainsKey(fname))
                {
                    if (!File.Exists(target)) mismatches.Add(fname + " 缺失");
                    else
                    {
                        try { if (!string.Equals(Sha256File(target), snap.Hashes[fname], StringComparison.OrdinalIgnoreCase)) mismatches.Add(fname); }
                        catch { mismatches.Add(fname); }
                    }
                }
                else if (File.Exists(target)) mismatches.Add(fname + " 应不存在");
            }
            string ovTarget = OverridePathOf(cfg);
            bool ovNow = File.Exists(ovTarget);
            if (snap.OverrideExisted != ovNow) mismatches.Add(AppInfo.OverrideFile + (snap.OverrideExisted ? " 缺失" : " 应不存在"));
            else if (snap.OverrideExisted)
            {
                try { if (!string.Equals(Sha256File(ovTarget), snap.Hashes[AppInfo.OverrideFile], StringComparison.OrdinalIgnoreCase)) mismatches.Add(AppInfo.OverrideFile); }
                catch { mismatches.Add(AppInfo.OverrideFile); }
            }
            return mismatches;
        }

        private static Dictionary<string, object> ComputeHashes(EngineConfig cfg)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            string[] roles = new string[] { AppInfo.ClientExeFile, AppInfo.RccFile, AppInfo.DataFile, AppInfo.OverrideFile, AppInfo.SettingsFile };
            foreach (string role in roles)
            {
                string target = SourcePath(cfg, role);
                if (File.Exists(target))
                {
                    try { d[role] = Sha256File(target); } catch { d[role] = null; }
                }
                else d[role] = null;
            }
            return d;
        }

        private static bool QuickLocalized(EngineConfig cfg)
        {
            try
            {
                string exe = Path.Combine(cfg.InstallDir, AppInfo.ClientExeFile);
                string rcc = Path.Combine(cfg.InstallDir, AppInfo.RccFile);
                if (!File.Exists(exe) || !File.Exists(rcc)) return false;
                return AnalyzeExe(ReadAllBytesRetry(exe)) == ExeState.Patched
                    && string.Equals(Sha256File(rcc), ResourceStore.RccSha256(), StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        // ------------------------------------------------------------------
        // state.json
        // ------------------------------------------------------------------
        private static Dictionary<string, object> LoadPreviousState(EngineConfig cfg)
        {
            try
            {
                string path = Path.Combine(cfg.BackupRoot, "state.json");
                if (File.Exists(path)) return Json.ParseObject(File.ReadAllText(path, Encoding.UTF8));
            }
            catch { }
            return new Dictionary<string, object>();
        }

        private static void SaveState(EngineConfig cfg, Dictionary<string, object> state)
        {
            Directory.CreateDirectory(cfg.BackupRoot);
            WriteBytesAtomic(Path.Combine(cfg.BackupRoot, "state.json"), new UTF8Encoding(false).GetBytes(Json.Pretty(state)), "state.json");
        }

        private static void FillCommonStateFields(Dictionary<string, object> state, EngineConfig cfg, BaselineInfo baseline, string version, bool localized,
            Dictionary<string, object> hashes, bool splitRequested, bool? splitEnabled, string splitNote, List<string> splitRules, string lastBackupDir, string lastError)
        {
            state["schemaVersion"] = 1;
            state["product"] = AppInfo.ProductName;
            state["installerVersion"] = AppInfo.Version;
            state["localized"] = localized;
            state["version"] = version ?? "";
            state["updatedAt"] = NowIso();
            state["lastError"] = lastError;
            state["installDir"] = cfg.InstallDir;
            state["appDataDir"] = cfg.AppDataDir;
            state["backupRoot"] = cfg.BackupRoot;
            state["sandbox"] = cfg.Sandbox;
            state["splitTunnelRequested"] = splitRequested;
            state["splitTunnelEnabled"] = splitEnabled.HasValue ? (object)splitEnabled.Value : null;
            state["splitTunnelNote"] = splitNote ?? "";
            state["splitRules"] = new List<string>(splitRules ?? new List<string>());
            state["mappingCount"] = AppInfo.MappingCount;
            state["hashes"] = hashes ?? new Dictionary<string, object>();
            Dictionary<string, object> b = new Dictionary<string, object>();
            if (baseline != null)
            {
                b["version"] = baseline.Version ?? "";
                b["createdAt"] = baseline.CreatedAt ?? "";
                b["dir"] = baseline.Dir ?? "";
            }
            state["baseline"] = b;
            state["lastBackupDir"] = lastBackupDir ?? "";
        }

        // ------------------------------------------------------------------
        // Service and GUI helpers
        // ------------------------------------------------------------------
        private static string ServiceStateText(ServiceControllerStatus status)
        {
            switch (status)
            {
                case ServiceControllerStatus.Running: return "运行中";
                case ServiceControllerStatus.Stopped: return "已停止";
                case ServiceControllerStatus.StartPending: return "正在启动";
                case ServiceControllerStatus.StopPending: return "正在停止";
                case ServiceControllerStatus.Paused: return "已暂停";
                case ServiceControllerStatus.PausePending: return "正在暂停";
                case ServiceControllerStatus.ContinuePending: return "正在继续";
                default: return status.ToString();
            }
        }

        private static void EnsureServiceExists()
        {
            try
            {
                using (ServiceController sc = new ServiceController(AppInfo.ServiceName))
                {
                    sc.Refresh();
                    ServiceControllerStatus unused = sc.Status;
                }
            }
            catch (InvalidOperationException)
            {
                throw new InstallerException(ExitCodes.ServiceOrCli, "未找到 " + AppInfo.ServiceName + " 服务。请确认 ExpressVPN 14.4.x 已正确安装；如仅需处理文件，可在还原时追加 --no-service --no-cli。未修改任何文件。");
            }
            catch (Win32Exception ex)
            {
                throw new InstallerException(ExitCodes.ServiceOrCli, "无法访问 " + AppInfo.ServiceName + " 服务：" + ex.Message + "。请确认以管理员身份运行。未修改任何文件。");
            }
        }

        private static void WaitForService(ServiceController sc, ServiceControllerStatus target, int timeoutMs, string label)
        {
            Stopwatch sw = Stopwatch.StartNew();
            while (true)
            {
                sc.Refresh();
                if (sc.Status == target) return;
                if (sw.ElapsedMilliseconds >= timeoutMs)
                {
                    string current;
                    try { current = ServiceStateText(sc.Status); } catch { current = "未知"; }
                    throw new InstallerException(ExitCodes.ServiceOrCli, "等待 " + AppInfo.ServiceName + " " + label + "超时（当前状态：" + current + "）。");
                }
                Thread.Sleep(300);
            }
        }

        private static void RestartServiceAndWait(Action<string> log)
        {
            try
            {
                using (ServiceController sc = new ServiceController(AppInfo.ServiceName))
                {
                    sc.Refresh();
                    if (sc.Status != ServiceControllerStatus.Stopped)
                    {
                        try { sc.Stop(); }
                        catch (InvalidOperationException)
                        {
                            // e.g. still starting: wait until Running, then stop.
                            WaitForService(sc, ServiceControllerStatus.Running, 30000, "启动");
                            sc.Refresh();
                            sc.Stop();
                        }
                        WaitForService(sc, ServiceControllerStatus.Stopped, 30000, "停止");
                    }
                    sc.Refresh();
                    if (sc.Status != ServiceControllerStatus.Running)
                    {
                        try { sc.Start(); }
                        catch (InvalidOperationException)
                        {
                            sc.Refresh();
                            if (sc.Status != ServiceControllerStatus.Running && sc.Status != ServiceControllerStatus.StartPending) throw;
                        }
                    }
                    WaitForService(sc, ServiceControllerStatus.Running, 45000, "启动");
                    log("  " + AppInfo.ServiceName + " 状态：运行中");
                }
            }
            catch (InstallerException) { throw; }
            catch (InvalidOperationException ex)
            {
                throw new InstallerException(ExitCodes.ServiceOrCli, "无法操作 " + AppInfo.ServiceName + " 服务（可能未安装）：" + ex.Message);
            }
            catch (Win32Exception ex)
            {
                throw new InstallerException(ExitCodes.ServiceOrCli, "重启 " + AppInfo.ServiceName + " 服务失败：" + ex.Message + "。请确认以管理员身份运行。");
            }
        }

        private static void StopGuiProcesses(Action<string> log)
        {
            Process[] procs = Process.GetProcessesByName(AppInfo.GuiProcessName);
            if (procs.Length == 0)
            {
                log("ExpressVPN 客户端未在运行。");
                return;
            }
            int count = procs.Length;
            log("正在退出 ExpressVPN 客户端（" + count + " 个进程）...");
            foreach (Process p in procs)
            {
                try { p.Kill(); } catch { }
                finally { p.Dispose(); }
            }
            Stopwatch sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 12000)
            {
                Process[] left = Process.GetProcessesByName(AppInfo.GuiProcessName);
                int n = left.Length;
                foreach (Process p in left) p.Dispose();
                if (n == 0)
                {
                    log("ExpressVPN 客户端已退出。");
                    return;
                }
                Thread.Sleep(400);
            }
            throw new InstallerException(ExitCodes.General, "无法退出 ExpressVPN 客户端（expressvpn-client.exe）。请先手动退出 ExpressVPN 后重试；未修改任何文件。");
        }

        private static bool TryLaunchExpressVpn(EngineConfig cfg, Action<string> log)
        {
            try
            {
                string exe = Path.Combine(cfg.InstallDir, AppInfo.ClientExeFile);
                if (!File.Exists(exe))
                {
                    log("未找到 expressvpn-client.exe，无法启动 ExpressVPN。");
                    return false;
                }
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = exe;
                psi.WorkingDirectory = cfg.InstallDir;
                psi.UseShellExecute = true;
                Process.Start(psi);
                log("已启动 ExpressVPN 客户端。");
                return true;
            }
            catch (Exception ex)
            {
                log("启动 ExpressVPN 失败：" + ex.Message + "（可从开始菜单手动打开）。");
                return false;
            }
        }

        /// <summary>Open ExpressVPN for the UI. Never called in sandbox mode.</summary>
        public static bool LaunchExpressVpn(EngineConfig rawCfg, Action<string> log)
        {
            EngineConfig cfg = Prepare(rawCfg);
            if (cfg.Sandbox) return false;
            return TryLaunchExpressVpn(cfg, log);
        }

        // ------------------------------------------------------------------
        // Split Tunnel (expressvpnctl)
        // ------------------------------------------------------------------
        private static SplitStatusInfo ReadSplitPrepared(EngineConfig cfg)
        {
            SplitStatusInfo info = new SplitStatusInfo();
            string ctl = Path.Combine(cfg.InstallDir, AppInfo.CtlFile);
            if (!File.Exists(ctl))
            {
                info.Error = "未找到 expressvpnctl.exe（仅支持已安装的 ExpressVPN 14.4.x）";
                return info;
            }
            ProcessResult state = ProcessRunner.Run(ctl, new string[] { "get", "splittunnel" }, 15000);
            if (state.TimedOut) { info.Error = "读取分流状态超时"; return info; }
            if (state.ExitCode != 0)
            {
                info.Error = "读取分流状态失败（退出码 " + state.ExitCode + "）：" + Shorten(FirstLine((state.StdErr ?? "") + " " + (state.StdOut ?? "")), 200);
                return info;
            }
            string first = FirstLine(state.StdOut ?? "");
            if (string.Equals(first, "true", StringComparison.OrdinalIgnoreCase)) info.Enabled = true;
            else if (string.Equals(first, "false", StringComparison.OrdinalIgnoreCase)) info.Enabled = false;
            else { info.Error = "无法解析分流状态：" + Shorten(first, 80); return info; }

            ProcessResult rules = ProcessRunner.Run(ctl, new string[] { "get", "split-app" }, 15000);
            if (rules.TimedOut) { info.Error = "读取分流规则超时"; info.Enabled = null; return info; }
            if (rules.ExitCode != 0)
            {
                info.Error = "读取分流规则失败（退出码 " + rules.ExitCode + "）：" + Shorten(FirstLine((rules.StdErr ?? "") + " " + (rules.StdOut ?? "")), 200);
                info.Enabled = null;
                return info;
            }
            foreach (string rawLine in (rules.StdOut ?? "").Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string line = rawLine.Trim();
                if (line.Length == 0) continue;
                info.RawRules.Add(line);
                if (line.StartsWith("bypass:", StringComparison.OrdinalIgnoreCase))
                {
                    string app = line.Substring(7).Trim();
                    if (app.Length > 0) info.Apps.Add(app);
                }
            }
            info.Available = true;
            return info;
        }

        public static SplitStatusInfo ReadSplit(EngineConfig rawCfg)
        {
            EngineConfig cfg;
            try { cfg = Prepare(rawCfg); }
            catch (InstallerException ex)
            {
                return new SplitStatusInfo { Available = false, Error = ex.Message };
            }
            if (cfg.Sandbox) return new SplitStatusInfo { Available = false, Error = "沙箱模式不读取智能分流" };
            return ReadSplitPrepared(cfg);
        }

        private static void CtlSet(EngineConfig cfg, Action<string> log, params string[] args)
        {
            string ctl = Path.Combine(cfg.InstallDir, AppInfo.CtlFile);
            if (!File.Exists(ctl)) throw new InstallerException(ExitCodes.ServiceOrCli, "未找到 expressvpnctl.exe：" + ctl);
            ProcessResult r = ProcessRunner.Run(ctl, args, 25000);
            string output = ((r.StdOut ?? "") + "\n" + (r.StdErr ?? "")).Trim();
            string cmd = "expressvpnctl " + string.Join(" ", args);
            if (r.TimedOut) throw new InstallerException(ExitCodes.ServiceOrCli, cmd + " 执行超时（25 秒）。");
            bool failed = r.ExitCode != 0 || Regex.IsMatch(output, @"(?i)\berror\b|denied|not permitted|must be root|not authorized|unknown command|invalid split-app|request failed|usage:");
            if (failed)
            {
                throw new InstallerException(ExitCodes.ServiceOrCli, cmd + " 失败（退出码 " + r.ExitCode + "）：" + Shorten(output.Replace("\r", " ").Replace("\n", " | "), 500));
            }
            if (output.Length > 0) log("  " + cmd + " → " + Shorten(output.Replace("\r", " ").Replace("\n", " | "), 200));
        }

        /// <summary>Enable Split Tunnel (if needed) and add missing default bypass rules. Existing extra rules are kept.</summary>
        private static SplitStatusInfo EnsureSplitForInstall(EngineConfig cfg, SplitChangeTracker tracker, Action<string> log)
        {
            SplitStatusInfo pre = ReadSplitPrepared(cfg);
            if (!pre.Available)
            {
                throw new InstallerException(ExitCodes.ServiceOrCli,
                    "无法读取智能分流状态：" + pre.Error + "。\n请确认 ExpressVPN 14.4.x 已正常安装并启动过；如需跳过分流设置，请取消勾选“启用国内应用直连”或使用 --no-split 重试。");
            }
            tracker.PreEnabled = pre.Enabled;
            if (pre.Enabled != true)
            {
                CtlSet(cfg, log, "set", "splittunnel", "true");
                tracker.EnabledChanged = true;
                log("  已启用 Split Tunnel。");
            }
            foreach (string app in AppInfo.DefaultBypassApps)
            {
                if (pre.Apps.Any(a => string.Equals(a, app, StringComparison.OrdinalIgnoreCase))) continue;
                CtlSet(cfg, log, "set", "split-app", "bypass:" + app);
                tracker.RulesAdded.Add(app);
                log("  + 直连应用：" + app);
            }
            SplitStatusInfo post = ReadSplitPrepared(cfg);
            if (!post.Available) throw new InstallerException(ExitCodes.ServiceOrCli, "启用后无法读取智能分流状态：" + post.Error);
            if (post.Enabled != true) throw new InstallerException(ExitCodes.ServiceOrCli, "智能分流启用后状态不是“已启用”。");
            List<string> missing = AppInfo.DefaultBypassApps.Where(a => !post.Apps.Any(x => string.Equals(x, a, StringComparison.OrdinalIgnoreCase))).ToList();
            if (missing.Count > 0) throw new InstallerException(ExitCodes.ServiceOrCli, "以下直连规则未生效：" + string.Join("、", missing.ToArray()));
            return post;
        }

        private static List<string> RevertSplitChanges(EngineConfig cfg, SplitChangeTracker tracker, Action<string> log)
        {
            List<string> problems = new List<string>();
            log("正在回滚智能分流改动...");
            for (int i = tracker.RulesAdded.Count - 1; i >= 0; i--)
            {
                string app = tracker.RulesAdded[i];
                try { CtlSet(cfg, log, "set", "split-app", "remove:" + app); }
                catch (Exception ex) { problems.Add("移除规则 " + app + " 失败：" + ex.Message); }
            }
            if (tracker.EnabledChanged)
            {
                bool target = tracker.PreEnabled == true;
                try { CtlSet(cfg, log, "set", "splittunnel", target ? "true" : "false"); }
                catch (Exception ex) { problems.Add("恢复分流开关失败：" + ex.Message); }
            }
            return problems;
        }

        private static bool ValidateAppName(string name, out string why)
        {
            why = "";
            if (string.IsNullOrEmpty(name)) { why = "为空"; return false; }
            if (name.Length > 120) { why = "名称过长"; return false; }
            if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) { why = "必须以 .exe 结尾（请填写进程名，不要填写路径）"; return false; }
            foreach (char c in name)
            {
                if (char.IsWhiteSpace(c) || char.IsControl(c) || ":/\\*?\"<>|".IndexOf(c) >= 0)
                {
                    why = "不能包含空格、路径分隔符或 : / \\ * ? \" < > | 等字符（请只填写进程名，如 Weixin.exe）";
                    return false;
                }
            }
            return true;
        }

        public static List<string> ParseAppList(string text, out string error)
        {
            error = "";
            List<string> bad = new List<string>();
            List<string> valid = new List<string>();
            if (text == null) text = "";
            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                if (line.StartsWith("bypass:", StringComparison.OrdinalIgnoreCase)) line = line.Substring(7).Trim();
                string why;
                if (!ValidateAppName(line, out why))
                {
                    bad.Add("第 " + (i + 1) + " 行（“" + Shorten(line, 30) + "”）" + why);
                    continue;
                }
                if (!valid.Any(x => string.Equals(x, line, StringComparison.OrdinalIgnoreCase))) valid.Add(line);
            }
            if (bad.Count > 0)
            {
                error = string.Join("\n", bad.Take(8).ToArray());
                if (bad.Count > 8) error += "\n……共 " + bad.Count + " 行格式有误";
            }
            return valid;
        }

        private static List<string> NormalizeApps(IList<string> apps, out string error)
        {
            error = "";
            List<string> bad = new List<string>();
            List<string> valid = new List<string>();
            if (apps != null)
            {
                foreach (string raw in apps)
                {
                    string line = (raw ?? "").Trim();
                    if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                    if (line.StartsWith("bypass:", StringComparison.OrdinalIgnoreCase)) line = line.Substring(7).Trim();
                    string why;
                    if (!ValidateAppName(line, out why)) { bad.Add("“" + Shorten(line, 30) + "”" + why); continue; }
                    if (!valid.Any(x => string.Equals(x, line, StringComparison.OrdinalIgnoreCase))) valid.Add(line);
                }
            }
            if (bad.Count > 0) error = string.Join("\n", bad.Take(8).ToArray());
            return valid;
        }

        public static List<string> ReadAppsFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) throw new InstallerException(ExitCodes.Usage, "找不到应用名单文件：" + path);
            string text;
            try { text = File.ReadAllText(path, Encoding.UTF8); }
            catch (Exception ex) { throw new InstallerException(ExitCodes.Usage, "无法读取应用名单文件：" + ex.Message); }
            string error;
            List<string> apps = ParseAppList(text, out error);
            if (error.Length > 0) throw new InstallerException(ExitCodes.Usage, "应用名单文件格式有误：\n" + error);
            return apps;
        }

        /// <summary>
        /// UI / CLI split settings: optionally sync the bypass list, then set the enabled flag,
        /// then re-read and verify. Partial changes on failure are reported; retrying is safe.
        /// </summary>
        public static SplitApplyOutcome ApplySplitSettings(EngineConfig rawCfg, bool? enable, IList<string> apps, bool syncRules, Action<string> log)
        {
            if (log == null) log = delegate(string s) { };
            EngineConfig cfg = Prepare(rawCfg);
            if (cfg.Sandbox) throw new InstallerException(ExitCodes.Usage, "智能分流需要真实的 ExpressVPN 服务与 expressvpnctl，不能在 --sandbox 模式下操作。未修改任何内容。");
            log("=== ExpressVPN 中文助手：智能分流设置 ===");
            if (!IsAdministrator())
            {
                throw new InstallerException(ExitCodes.AdminRequired, "修改智能分流需要管理员权限。请以管理员身份运行主程序，或右键以管理员身份打开终端后重试。未修改任何内容。");
            }
            SplitStatusInfo cur = ReadSplitPrepared(cfg);
            if (!cur.Available)
            {
                throw new InstallerException(ExitCodes.ServiceOrCli, "无法读取智能分流状态：" + cur.Error + "。请确认 ExpressVPN 14.4.x 已安装并至少启动过一次。未修改任何内容。");
            }
            List<string> desired = null;
            if (syncRules)
            {
                if (apps == null) throw new InstallerException(ExitCodes.Usage, "缺少应用名单。未修改任何内容。");
                string err;
                desired = NormalizeApps(apps, out err);
                if (err.Length > 0) throw new InstallerException(ExitCodes.Usage, "应用名单格式有误：\n" + err + "\n未修改任何内容。");
            }
            SplitApplyOutcome outcome = new SplitApplyOutcome();
            try
            {
                if (syncRules)
                {
                    List<string> toRemove = cur.Apps.Where(a => !desired.Any(d => string.Equals(d, a, StringComparison.OrdinalIgnoreCase))).ToList();
                    List<string> toAdd = desired.Where(d => !cur.Apps.Any(a => string.Equals(a, d, StringComparison.OrdinalIgnoreCase))).ToList();
                    foreach (string app in toRemove)
                    {
                        CtlSet(cfg, log, "set", "split-app", "remove:" + app);
                        outcome.Removed.Add(app);
                        log("  - 移除直连规则：" + app);
                    }
                    foreach (string app in toAdd)
                    {
                        CtlSet(cfg, log, "set", "split-app", "bypass:" + app);
                        outcome.Added.Add(app);
                        log("  + 添加直连规则：" + app);
                    }
                }
                if (enable.HasValue && cur.Enabled != enable.Value)
                {
                    CtlSet(cfg, log, "set", "splittunnel", enable.Value ? "true" : "false");
                    outcome.EnabledChanged = true;
                    log(enable.Value ? "  已启用 Split Tunnel。" : "  已停用 Split Tunnel。");
                }
                SplitStatusInfo post = ReadSplitPrepared(cfg);
                if (!post.Available) throw new InstallerException(ExitCodes.ServiceOrCli, "设置后无法读取智能分流状态：" + post.Error);
                if (enable.HasValue && post.Enabled != enable.Value)
                {
                    string actual = post.Enabled == true ? "已启用" : post.Enabled == false ? "已停用" : "未知";
                    throw new InstallerException(ExitCodes.ServiceOrCli, "分流开关校验失败：期望" + (enable.Value ? "已启用" : "已停用") + "，实际为" + actual + "。");
                }
                if (syncRules)
                {
                    List<string> missing = desired.Where(d => !post.Apps.Any(a => string.Equals(a, d, StringComparison.OrdinalIgnoreCase))).ToList();
                    List<string> extra = post.Apps.Where(a => !desired.Any(d => string.Equals(d, a, StringComparison.OrdinalIgnoreCase))).ToList();
                    if (missing.Count > 0 || extra.Count > 0)
                    {
                        string detail = "";
                        if (missing.Count > 0) detail += "缺少 " + string.Join("、", missing.ToArray());
                        if (extra.Count > 0) detail += (detail.Length > 0 ? "；" : "") + "仍多出 " + string.Join("、", extra.ToArray());
                        throw new InstallerException(ExitCodes.ServiceOrCli, "规则名单校验失败：" + detail + "。");
                    }
                }
                outcome.Enabled = post.Enabled;
                outcome.Apps = post.Apps;
                outcome.Message = "智能分流设置已生效：" + (post.Enabled == true ? "已启用" : "已停用") + "，" + post.Apps.Count + " 条规则。";
                log("校验通过：" + outcome.Message);
                return outcome;
            }
            catch (Exception ex)
            {
                if (!(ex is InstallerException)) ex = new InstallerException(ExitCodes.General, ex.Message, ex);
                log("[错误] " + ex.Message);
                SplitStatusInfo now = ReadSplitPrepared(cfg);
                string extra = now.Available
                    ? " 当前实际状态：" + (now.Enabled == true ? "已启用" : "已停用") + "，" + now.Apps.Count + " 条规则（可重试“应用设置”继续同步）。"
                    : "";
                throw new InstallerException(((InstallerException)ex).ExitCode, ex.Message + extra, ex);
            }
        }

        // ------------------------------------------------------------------
        // PowerShell data step (embedded apply-data.ps1)
        // ------------------------------------------------------------------
        private static ApplyDataResult RunDataScript(EngineConfig cfg, string mode, string dataFile, string overrideFile, string settingsFile,
            string originalDataFile, string originalSettingsFile, Action<string> log)
        {
            ApplyDataResult res = new ApplyDataResult();
            res.Mode = mode;
            string workspace = Path.Combine(Path.GetTempPath(), "HanhuaEverything", Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(workspace);
                string scriptPath = Path.Combine(workspace, "apply-data.ps1");
                string namesPath = Path.Combine(workspace, "place_names_zh.json");
                string jobPath = Path.Combine(workspace, "job.json");
                string resultPath = Path.Combine(workspace, "result.json");
                // Windows PowerShell 5.1 needs the BOM to read non-ASCII script text correctly.
                File.WriteAllText(scriptPath, ResourceStore.ScriptText(), new UTF8Encoding(true));
                File.WriteAllText(namesPath, ResourceStore.NamesJson(), new UTF8Encoding(false));
                Dictionary<string, object> job = new Dictionary<string, object>();
                job["mode"] = mode;
                job["dataFile"] = dataFile;
                job["overrideFile"] = overrideFile;
                job["namesFile"] = namesPath;
                job["settingsFile"] = settingsFile;
                job["originalDataFile"] = originalDataFile;
                job["originalSettingsFile"] = originalSettingsFile;
                job["resultFile"] = resultPath;
                File.WriteAllText(jobPath, Json.Pretty(job), new UTF8Encoding(false));
                string ps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");
                if (!File.Exists(ps)) ps = "powershell.exe";
                ProcessResult pr = ProcessRunner.Run(ps, new string[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", scriptPath, "-JobFile", jobPath }, 180000);
                string rawOut = (((pr.StdOut ?? "") + "\n" + (pr.StdErr ?? "")).Trim());
                if (pr.TimedOut) { res.Ok = false; res.Error = "PowerShell 数据处理超时（180 秒）。"; return res; }
                Dictionary<string, object> result = null;
                if (File.Exists(resultPath))
                {
                    try { result = Json.ParseObject(File.ReadAllText(resultPath, Encoding.UTF8)); }
                    catch (Exception pex) { res.Error = "无法解析数据处理结果：" + pex.Message; }
                }
                if (result == null)
                {
                    res.Ok = false;
                    res.Error = "PowerShell 数据处理未返回结果（退出码 " + pr.ExitCode + "）：" + Shorten(rawOut.Replace("\r", " ").Replace("\n", " | "), 500);
                    return res;
                }
                res.Raw = result;
                res.Error = Json.GetString(result, "error", "");
                res.Ok = pr.ExitCode == 0 && Json.GetBool(result, "ok", false);
                res.NamesTotal = ToInt(Json.Get(result, "namesTotal"));
                res.EntriesAdded = ToInt(Json.Get(result, "entriesAdded"));
                res.EntriesUpdated = ToInt(Json.Get(result, "entriesUpdated"));
                res.TranslationsAfter = ToInt(Json.Get(result, "translationsAfter"));
                res.TranslationsCount = ToInt(Json.Get(result, "translationsCount"));
                res.FiCoverage = ToInt(Json.Get(result, "fiCoverage"));
                res.ZhCoverage = ToInt(Json.Get(result, "zhCoverage"));
                res.Missing = ToInt(Json.Get(result, "missing"));
                res.FiMismatch = ToInt(Json.Get(result, "fiMismatch"));
                res.ZhMismatch = ToInt(Json.Get(result, "zhMismatch"));
                res.OverrideSynced = Json.GetBool(result, "overrideSynced", false);
                res.OtherFieldDiffs = ToInt(Json.Get(result, "otherFieldDiffs"));
                res.OtherLanguageDiffs = ToInt(Json.Get(result, "otherLanguageDiffs"));
                res.UnexpectedProps = ToInt(Json.Get(result, "unexpectedProps"));
                res.OriginalMissing = ToInt(Json.Get(result, "originalMissing"));
                res.SettingsOtherDiffs = ToInt(Json.Get(result, "settingsOtherDiffs"));
                res.SettingsLanguage = Json.GetString(result, "settingsLanguage", "");
                res.ErrorCount = ToInt(Json.Get(result, "errorCount"));
                res.DataSha256 = Json.GetString(result, "dataSha256", "");
                res.OverrideSha256 = Json.GetString(result, "overrideSha256", "");
                if (!res.Ok && string.IsNullOrEmpty(res.Error))
                {
                    res.Error = "PowerShell 数据处理失败（退出码 " + pr.ExitCode + "）：" + Shorten(rawOut.Replace("\r", " ").Replace("\n", " | "), 400);
                }
                return res;
            }
            catch (Exception ex)
            {
                res.Ok = false;
                res.Error = ex is InstallerException ? ex.Message : ("调用 PowerShell 数据处理失败：" + ex.Message);
                return res;
            }
            finally
            {
                for (int i = 0; i < 3; i++)
                {
                    try { if (Directory.Exists(workspace)) Directory.Delete(workspace, true); break; }
                    catch { Thread.Sleep(150); }
                }
            }
        }

        // ------------------------------------------------------------------
        // Read-only status
        // ------------------------------------------------------------------
        public static StatusInfo ReadStatus(EngineConfig rawCfg)
        {
            EngineConfig cfg = Prepare(rawCfg);
            StatusInfo s = new StatusInfo();
            s.InstallDir = cfg.InstallDir;
            s.AppDataDir = cfg.AppDataDir;
            s.BackupRoot = cfg.BackupRoot;
            s.Sandbox = cfg.Sandbox;
            string exePath = Path.Combine(cfg.InstallDir, AppInfo.ClientExeFile);
            string rccPath = Path.Combine(cfg.InstallDir, AppInfo.RccFile);
            string dataPath = DataPathOf(cfg);
            string overridePath = OverridePathOf(cfg);
            string settingsPath = SettingsPathOf(cfg);

            s.InstallDirExists = Directory.Exists(cfg.InstallDir);
            s.FilesComplete = File.Exists(exePath) && File.Exists(rccPath) && File.Exists(dataPath);
            VersionInfo ver = DetectVersion(cfg.InstallDir);
            s.Version = ver.Raw;
            s.VersionSource = ver.Source;
            s.VersionSupported = ver.Supported;
            s.VersionError = ver.Error;
            if (File.Exists(exePath))
            {
                try
                {
                    byte[] exeBytes = ReadAllBytesRetry(exePath);
                    ExeState st = AnalyzeExe(exeBytes);
                    s.ExeState = st == ExeState.Original ? "original" : st == ExeState.Patched ? "patched" : "unknown";
                    s.ExeSha256 = ResourceStore.Hex(ResourceStore.Sha256(exeBytes));
                }
                catch { s.ExeState = "unknown"; }
            }
            if (File.Exists(rccPath))
            {
                try
                {
                    s.RccSha256 = Sha256File(rccPath);
                    s.RccIsPack = string.Equals(s.RccSha256, ResourceStore.RccSha256(), StringComparison.OrdinalIgnoreCase);
                }
                catch { }
            }
            DataSignals ds = new DataSignals();
            if (File.Exists(dataPath)) ds = ReadDataSignals(dataPath, overridePath);
            else { ds.Readable = false; ds.Error = "data.json 不存在"; ds.OverrideExists = File.Exists(overridePath); }
            s.DataReadable = ds.Readable;
            s.DataError = ds.Error;
            s.TranslationsCount = ds.TranslationsCount;
            s.FiCoverage = ds.FiCoverage;
            s.ZhCoverage = ds.ZhCoverage;
            s.OverrideExists = ds.OverrideExists;
            s.OverrideSynced = ds.OverrideSynced;

            bool dataSignals = ds.ZhSlotPresent > 0 || ds.FiCoverage > 0 || ds.ZhCoverage > 0;
            bool anyEvidence = s.ExeState == "patched" || s.RccIsPack || dataSignals || ds.OverrideExists;
            s.Localized = s.FilesComplete && s.ExeState == "patched" && s.RccIsPack && ds.Readable
                && ds.FiCoverage == AppInfo.MappingCount && ds.ZhCoverage == AppInfo.MappingCount && ds.OverrideSynced;
            s.PartiallyLocalized = !s.Localized && anyEvidence && s.InstallDirExists;
            if (!s.InstallDirExists) s.StateText = "未安装";
            else if (!s.FilesComplete) s.StateText = "安装不完整";
            else if (s.Localized) s.StateText = "已汉化";
            else if (anyEvidence) s.StateText = ds.Readable ? "部分汉化或状态异常" : "检测到汉化痕迹（data.json 需管理员权限读取）";
            else if (s.ExeState == "original") s.StateText = ds.Readable ? "未汉化（原版）" : "未汉化（data.json 需管理员权限读取）";
            else s.StateText = "状态未知（可能不受支持）";

            if (cfg.Sandbox) s.ServiceStatus = "沙箱（不检测）";
            else
            {
                try
                {
                    using (ServiceController sc = new ServiceController(AppInfo.ServiceName))
                    {
                        sc.Refresh();
                        s.ServiceStatus = ServiceStateText(sc.Status);
                    }
                }
                catch (InvalidOperationException) { s.ServiceStatus = "未安装服务"; }
                catch (Exception) { s.ServiceStatus = "未知（需管理员权限）"; }
            }
            s.Baseline = LoadBaseline(cfg);
            if (File.Exists(settingsPath))
            {
                s.SettingsReadable = true;
                s.SettingsLanguage = ReadSettingsLanguage(settingsPath) ?? "";
            }
            s.Split = cfg.Sandbox ? new SplitStatusInfo { Available = false, Error = "沙箱模式不读取智能分流" } : ReadSplitPrepared(cfg);
            return s;
        }

        // ------------------------------------------------------------------
        // Apply
        // ------------------------------------------------------------------
        public static ApplyOutcome Apply(EngineConfig rawCfg, Action<string> log)
        {
            if (log == null) log = delegate(string s) { };
            EngineConfig cfg = Prepare(rawCfg);
            log("=== ExpressVPN 中文助手：安装简体中文版 ===");
            log("安装目录：" + cfg.InstallDir);
            log("设置目录：" + cfg.AppDataDir);
            log("备份目录：" + cfg.BackupRoot);
            if (cfg.Sandbox) log("模式：沙箱测试（不要求管理员；跳过服务、expressvpnctl 与自动启动）");
            if (!cfg.Sandbox && !IsAdministrator())
            {
                throw new InstallerException(ExitCodes.AdminRequired, "安装需要管理员权限。请右键选择“以管理员身份运行”，或运行主程序 ExpressVPN-中文助手 并在 UAC 提示中选择“是”。未修改任何文件。");
            }

            string installDir = cfg.InstallDir;
            string exePath = Path.Combine(installDir, AppInfo.ClientExeFile);
            string rccPath = Path.Combine(installDir, AppInfo.RccFile);
            string dataPath = DataPathOf(cfg);
            string overridePath = OverridePathOf(cfg);
            string settingsPath = SettingsPathOf(cfg);

            if (!Directory.Exists(installDir)) throw new InstallerException(ExitCodes.Unsupported, "未找到 ExpressVPN 安装目录：" + installDir + "。请先安装官方 ExpressVPN 14.4.x（并启动登录一次）后再运行本助手。未修改任何文件。");
            if (!File.Exists(exePath) || !File.Exists(rccPath) || !File.Exists(dataPath)) throw new InstallerException(ExitCodes.Unsupported, "ExpressVPN 安装不完整：需要 expressvpn-client.exe、translations.rcc 与 data\\data.json。未修改任何文件。");
            if (!File.Exists(settingsPath)) throw new InstallerException(ExitCodes.Unsupported, "未找到客户端设置文件：" + settingsPath + "。请先启动并登录一次 ExpressVPN 14.4.x，然后重试。未修改任何文件。");

            VersionInfo ver = DetectVersion(installDir);
            log("检测到 ExpressVPN 版本：" + (string.IsNullOrEmpty(ver.Raw) ? "未识别" : ver.Raw) + (ver.Source.Length > 0 ? "（来源：" + ver.Source + "）" : ""));
            if (!ver.Supported) throw new InstallerException(ExitCodes.Unsupported, ver.Error + " 未修改任何文件。");
            log("版本检查通过：仅支持 14.4.x（当前 " + ver.Normalized + "）");

            try { Directory.CreateDirectory(cfg.BackupRoot); }
            catch (Exception ex) { throw new InstallerException(ExitCodes.General, "无法创建备份目录 " + cfg.BackupRoot + "：" + ex.Message + "。未修改任何文件。"); }

            BaselineInfo baseline = LoadBaseline(cfg);
            bool needCreateBaseline = false;
            if (baseline.Exists && baseline.Valid)
            {
                if (!string.Equals(baseline.Version, ver.Normalized, StringComparison.OrdinalIgnoreCase))
                {
                    PristineCheck pc0 = InspectPristine(cfg);
                    if (!pc0.Pristine)
                    {
                        throw new InstallerException(ExitCodes.Baseline,
                            "检测到 ExpressVPN 文件已变化（原始基线：" + baseline.Version + "，当前：" + ver.Normalized + "），且当前文件并非原版，无法安全继续。\n" +
                            "为避免把不同版本文件混用，已停止且未修改任何文件。请重新安装官方 ExpressVPN 14.4.x，或先手动恢复原版后再重试。\n当前状态：" + pc0.Reason);
                    }
                    string archiveDir = ArchiveBaseline(cfg, baseline, log);
                    log("版本已从 " + baseline.Version + " 变为 " + ver.Normalized + "；旧基线已归档到：" + archiveDir);
                    needCreateBaseline = true;
                }
            }
            else if (baseline.Exists && !baseline.Valid)
            {
                throw new InstallerException(ExitCodes.Baseline,
                    "原始基线备份不完整或已损坏：" + baseline.Error + "\n" +
                    "为避免覆盖唯一可能可用的原版备份，已停止且未修改任何文件。请检查备份目录：" + Path.Combine(cfg.BackupRoot, "baseline") + "（例如从其他备份恢复它；或在确认当前为官方原版后，手动移除该目录再重试）。");
            }
            else
            {
                PristineCheck pc = InspectPristine(cfg);
                if (!pc.Pristine)
                {
                    throw new InstallerException(ExitCodes.Baseline,
                        "检测到 ExpressVPN 可能已被汉化或经过修改，但找不到可用的原始基线备份，无法安全创建基线或还原原版：\n" + pc.Reason + "\n" +
                        "已停止且未修改任何文件。请先重新安装官方 ExpressVPN 14.4.x（这会恢复原版文件），或手动放回原始文件后再试。");
                }
                needCreateBaseline = true;
            }

            // Quiesce the GUI before snapshotting/backing up (never in sandbox).
            if (!cfg.Sandbox) StopGuiProcesses(log);

            if (needCreateBaseline)
            {
                baseline = CreateBaseline(cfg, ver);
                log("已创建原始基线备份：" + Path.Combine(cfg.BackupRoot, "baseline") + "（版本 " + baseline.Version + "；后续还原只使用这份原版备份）");
            }
            else
            {
                log("使用已有原始基线（版本 " + baseline.Version + "，创建于 " + baseline.CreatedAt + "）；不会覆盖它。");
            }

            byte[] exeBytesBefore = ReadAllBytesRetry(exePath);
            ExeState exeState = AnalyzeExe(exeBytesBefore);
            if (exeState == ExeState.Unknown)
            {
                throw new InstallerException(ExitCodes.Unsupported, "客户端可执行文件不符合 14.4.x 的预期结构（未找到唯一的 Suomeksi 标签，或已含其他修改）。已停止且未修改任何文件；可尝试重新安装官方 ExpressVPN 14.4.x。");
            }
            bool alreadyLocalized = exeState == ExeState.Patched;
            log(alreadyLocalized ? "当前客户端已是中文标签版本，将执行重新应用/修复（原始基线保持不变）。" : "当前客户端为原版标签，将执行原位补丁。");

            SnapshotInfo snapshot = CaptureSnapshot(cfg, "apply");
            log("已创建时间戳备份：" + snapshot.Dir);

            ApplyOutcome outcome = new ApplyOutcome();
            outcome.Version = ver.Normalized;
            outcome.Sandbox = cfg.Sandbox;
            outcome.AlreadyLocalized = alreadyLocalized;
            outcome.BaselineDir = baseline.Dir;
            outcome.BackupDir = snapshot.Dir;
            outcome.StatePath = Path.Combine(cfg.BackupRoot, "state.json");

            SplitChangeTracker splitTracker = null;
            string splitNote = "";
            bool splitRequested = cfg.EnableSplit && !cfg.NoCli && !cfg.Sandbox;
            try
            {
                // --- 1) exe label patch ---
                if (exeState == ExeState.Original)
                {
                    log("正在原位修补 expressvpn-client.exe 的语言标签（UTF-16LE：Suomeksi → 简体中文（中国））...");
                    byte[] patched = PatchExeBytes(exeBytesBefore);
                    WriteBytesAtomic(exePath, patched, "expressvpn-client.exe");
                    ExeState check = AnalyzeExe(ReadAllBytesRetry(exePath));
                    if (check != ExeState.Patched) throw new InstallerException(ExitCodes.VerifyFailed, "exe 补丁写入后校验失败（中文标签未生效）。");
                    if (new FileInfo(exePath).Length != exeBytesBefore.Length) throw new InstallerException(ExitCodes.VerifyFailed, "exe 补丁后文件大小发生变化。");
                    outcome.ExePatchedNow = true;
                    log("exe 标签补丁完成：仅替换 16 个字节（8 个 UTF-16 码元），文件大小不变。");
                }
                else
                {
                    log("exe 已包含唯一的中文标签，跳过补丁。");
                }

                // --- 2) minimal Chinese RCC ---
                byte[] rccPack = ResourceStore.RccBytes();
                string rccPackSha = ResourceStore.RccSha256();
                if (string.Equals(Sha256File(rccPath), rccPackSha, StringComparison.OrdinalIgnoreCase))
                {
                    log("translations.rcc 已是本工具的中文语言包，跳过复制。");
                }
                else
                {
                    log("正在写入精简中文语言包 translations.rcc（" + rccPack.Length + " 字节）...");
                    WriteBytesAtomic(rccPath, rccPack, "translations.rcc");
                    if (!string.Equals(Sha256File(rccPath), rccPackSha, StringComparison.OrdinalIgnoreCase)) throw new InstallerException(ExitCodes.VerifyFailed, "translations.rcc 写入后 SHA256 校验失败。");
                    log("translations.rcc 已写入并通过 SHA256 校验。");
                }

                // --- 3) data.json + override via embedded PowerShell script ---
                log("正在写入中文地名（377 条映射；fi/zh 槽，自动补齐缺键；不会改动其他字段与其他语言）...");
                ApplyDataResult applyRes = RunDataScript(cfg, "Apply", dataPath, overridePath, settingsPath, null, null, log);
                if (!applyRes.Ok) throw new InstallerException(ExitCodes.VerifyFailed, "data.json / modern_region_meta_override.json 更新失败：" + applyRes.Error);
                log("地名写入完成：translations 共 " + applyRes.TranslationsAfter + " 条（新增 " + applyRes.EntriesAdded + " 条，更新 " + applyRes.EntriesUpdated + " 条），fi 覆盖 " + applyRes.FiCoverage + "/377，zh 覆盖 " + applyRes.ZhCoverage + "/377。");

                // --- 4) clientsettings language=fi ---
                log("正在把客户端界面语言槽设为 fi（对应已打补丁的“简体中文（中国）”）...");
                ApplyDataResult langRes = RunDataScript(cfg, "SetLanguage", null, null, settingsPath, null, null, log);
                if (!langRes.Ok) throw new InstallerException(ExitCodes.VerifyFailed, "clientsettings.json 更新失败：" + langRes.Error);
                log("clientsettings.json 已更新：language=fi（其他设置保持不变）。");

                // --- 5) deep verification against the pre-apply snapshot ---
                log("正在校验：377 条映射、fi/zh 槽、override 同步、其他字段与其他语言保留、设置仅 language 变化...");
                ApplyDataResult verifyRes = RunDataScript(cfg, "Verify", dataPath, overridePath, settingsPath, snapshot.DataPath, snapshot.SettingsPath, log);
                if (!verifyRes.Ok) throw new InstallerException(ExitCodes.VerifyFailed, "安装后校验未通过：" + verifyRes.Error);
                log("内容校验通过：fi " + verifyRes.FiCoverage + "/377，zh " + verifyRes.ZhCoverage + "/377，缺键 " + verifyRes.Missing +
                    "，其他字段改动 " + verifyRes.OtherFieldDiffs + "，其他语言改动 " + verifyRes.OtherLanguageDiffs +
                    "，设置其他字段改动 " + verifyRes.SettingsOtherDiffs + "，override 同步=" + (verifyRes.OverrideSynced ? "是" : "否") + "。");

                if (AnalyzeExe(ReadAllBytesRetry(exePath)) != ExeState.Patched) throw new InstallerException(ExitCodes.VerifyFailed, "最终校验失败：exe 缺少中文标签。");
                if (!string.Equals(Sha256File(rccPath), rccPackSha, StringComparison.OrdinalIgnoreCase)) throw new InstallerException(ExitCodes.VerifyFailed, "最终校验失败：translations.rcc 哈希不符。");
                if (!File.Exists(overridePath)) throw new InstallerException(ExitCodes.VerifyFailed, "最终校验失败：未生成 modern_region_meta_override.json。");
                if (!string.Equals(ReadSettingsLanguage(settingsPath), AppInfo.LanguageSlot, StringComparison.Ordinal)) throw new InstallerException(ExitCodes.VerifyFailed, "最终校验失败：clientsettings.json 的 language 不是 fi。");
                log("文件哈希校验通过：exe 标签、translations.rcc、override、clientsettings.json。");

                // --- 6) Split Tunnel ---
                outcome.SplitRequested = splitRequested;
                if (cfg.Sandbox) splitNote = "沙箱模式：跳过（不调用 expressvpnctl / 服务）";
                else if (cfg.NoCli) splitNote = "--no-cli：跳过";
                else if (!cfg.EnableSplit) splitNote = "未勾选“启用国内应用直连”：未修改分流设置";
                if (splitRequested)
                {
                    log("正在启用智能分流并为 14 个常用国内应用补齐直连规则（不删除已有其他规则）...");
                    splitTracker = new SplitChangeTracker();
                    SplitStatusInfo post = EnsureSplitForInstall(cfg, splitTracker, log);
                    outcome.SplitEnabled = true;
                    outcome.SplitRules = post.Apps;
                    splitNote = "已启用（已校验 14 条默认规则）";
                    log("智能分流已启用并通过校验，当前规则 " + post.Apps.Count + " 条：" + string.Join("、", post.Apps.ToArray()));
                }
                else
                {
                    outcome.SplitEnabled = null;
                    SplitStatusInfo cur = ReadSplitPrepared(cfg);
                    if (cur.Available) outcome.SplitRules = cur.Apps;
                    log("跳过智能分流设置（" + splitNote + "）。");
                }
                outcome.SplitNote = splitNote;

                // --- 7) Restart ExpressVpnService ---
                if (cfg.Sandbox)
                {
                    log("沙箱模式：跳过 ExpressVpnService 重启。");
                }
                else if (cfg.NoService)
                {
                    log("--no-service：跳过 ExpressVpnService 重启（真实安装请勿跳过，否则服务可能继续使用旧语言数据）。");
                }
                else
                {
                    log("正在重启 ExpressVpnService 以加载中文界面数据（当前 VPN 连接可能短暂中断）...");
                    RestartServiceAndWait(log);
                    log("ExpressVpnService 已恢复运行。");
                    if (splitRequested)
                    {
                        SplitStatusInfo post = ReadSplitPrepared(cfg);
                        List<string> missing = AppInfo.DefaultBypassApps.Where(a => !post.Available || !post.Apps.Any(x => string.Equals(x, a, StringComparison.OrdinalIgnoreCase))).ToList();
                        if (!post.Available || post.Enabled != true || missing.Count > 0)
                        {
                            string detail = !post.Available ? post.Error : (post.Enabled != true ? "分流未处于启用状态" : "默认规则缺失：" + string.Join("、", missing.ToArray()));
                            throw new InstallerException(ExitCodes.ServiceOrCli, "服务重启后智能分流校验失败：" + detail);
                        }
                        outcome.SplitRules = post.Apps;
                        log("服务重启后复验通过：智能分流已启用，14 条默认规则齐全。");
                    }
                    log("安装后校验通过：标签 ✔ / 哈希 ✔ / 映射 377/377 ✔ / 服务 Running ✔ / 分流 " + (splitRequested ? "已启用 ✔" : "未修改"));
                }

                outcome.Hashes = ComputeHashes(cfg);
                outcome.Message = "ExpressVPN 中文版已安装完成。";
                Dictionary<string, object> state = LoadPreviousState(cfg);
                FillCommonStateFields(state, cfg, baseline, ver.Normalized, true, outcome.Hashes, splitRequested,
                    outcome.SplitEnabled, splitNote, outcome.SplitRules, snapshot.Dir, null);
                state["lastAction"] = "apply";
                state["appliedAt"] = NowIso();
                state["restoredAt"] = null;
                SaveState(cfg, state);
                log("state.json 已更新：" + outcome.StatePath);
                log("=== 安装完成：中文界面标签、最小中文语言包、377 条中文地名已就绪" + (splitRequested ? "；智能分流已启用" : "") + " ===");

                if (!cfg.Sandbox && !cfg.NoLaunch && cfg.LaunchAfterApply)
                {
                    log("正在启动 ExpressVPN...");
                    TryLaunchExpressVpn(cfg, log);
                }
                return outcome;
            }
            catch (Exception ex)
            {
                InstallerException ie = ex as InstallerException;
                if (ie == null) ie = new InstallerException(ExitCodes.General, ex.Message, ex);
                log("[错误] " + ie.Message);
                List<string> problems = new List<string>();
                log("正在自动回滚到本次操作前的状态...");
                try
                {
                    RestoreSnapshotFiles(snapshot, cfg, log);
                    log("已恢复操作前的 exe / translations.rcc / data.json / clientsettings.json" + (snapshot.OverrideExisted ? " / modern_region_meta_override.json" : "，并移除本次生成的 override"));
                }
                catch (Exception rex) { problems.Add("恢复文件失败：" + rex.Message); log("回滚恢复文件失败：" + rex.Message); }
                if (splitTracker != null && splitTracker.HasChanges)
                {
                    problems.AddRange(RevertSplitChanges(cfg, splitTracker, log));
                }
                if (!cfg.Sandbox && !cfg.NoService)
                {
                    try { RestartServiceAndWait(log); log("回滚后已重启 ExpressVpnService。"); }
                    catch (Exception rex) { problems.Add("回滚后重启服务失败：" + rex.Message); log("回滚后重启服务失败：" + rex.Message); }
                }
                try
                {
                    List<string> mism = VerifySnapshotFiles(snapshot, cfg);
                    if (mism.Count > 0) problems.Add("回滚后文件哈希不符：" + string.Join("、", mism.ToArray()));
                }
                catch (Exception rex) { problems.Add("回滚校验失败：" + rex.Message); }
                try
                {
                    bool localizedNow = QuickLocalized(cfg);
                    Dictionary<string, object> state = LoadPreviousState(cfg);
                    FillCommonStateFields(state, cfg, baseline, ver.Normalized, localizedNow, ComputeHashes(cfg), splitRequested, null,
                        "失败后自动回滚", new List<string>(), snapshot.Dir, ie.Message);
                    state["lastAction"] = "apply-failed";
                    SaveState(cfg, state);
                }
                catch (Exception sex) { log("写入失败状态时出错：" + sex.Message); }
                string note = problems.Count == 0
                    ? "\n\n已自动回滚到操作前状态；修正问题后可安全重试。"
                    : "\n\n注意：自动回滚未完全成功（" + string.Join("；", problems.ToArray()) + "）。本次操作前的时间戳备份位于：" + snapshot.Dir + "；原始基线位于：" + baseline.Dir + "。";
                throw new InstallerException(ie.ExitCode, ie.Message + note, ie);
            }
        }

        // ------------------------------------------------------------------
        // Restore
        // ------------------------------------------------------------------
        public static RestoreOutcome Restore(EngineConfig rawCfg, Action<string> log)
        {
            if (log == null) log = delegate(string s) { };
            EngineConfig cfg = Prepare(rawCfg);
            log("=== ExpressVPN 中文助手：还原原版 ===");
            log("安装目录：" + cfg.InstallDir);
            log("备份目录：" + cfg.BackupRoot);
            if (cfg.Sandbox) log("模式：沙箱测试（不要求管理员；跳过服务、expressvpnctl 与自动启动）");
            if (!cfg.Sandbox && !IsAdministrator())
            {
                throw new InstallerException(ExitCodes.AdminRequired, "还原需要管理员权限。请右键选择“以管理员身份运行”，或在主程序中确认还原。未修改任何文件。");
            }
            if (!cfg.Sandbox && !cfg.Confirmed)
            {
                throw new InstallerException(ExitCodes.Usage, "还原会不可逆地撤销当前汉化与修改。请在图形界面中确认，或在命令行追加 --yes 以确认执行。未修改任何文件。");
            }
            string installDir = cfg.InstallDir;
            if (!Directory.Exists(installDir)) throw new InstallerException(ExitCodes.Unsupported, "未找到 ExpressVPN 安装目录：" + installDir + "。无法还原。未修改任何文件。");

            BaselineInfo baseline = LoadBaseline(cfg);
            if (!baseline.Exists)
            {
                throw new InstallerException(ExitCodes.Baseline,
                    "找不到原始基线备份，无法还原原版。\n基线会在首次安装中文版时自动创建于：" + Path.Combine(cfg.BackupRoot, "baseline") + "\n" +
                    "• 如果从未安装过中文版，当前就是原版；\n• 如果曾经汉化但基线丢失，本工具无法安全还原，请重新安装官方 ExpressVPN 14.4.x 以恢复原版文件。\n未修改任何文件。");
            }
            if (!baseline.Valid)
            {
                throw new InstallerException(ExitCodes.Baseline,
                    "原始基线备份不完整或已损坏，无法安全还原：" + baseline.Error + "\n请检查备份目录：" + Path.Combine(cfg.BackupRoot, "baseline") + "（可尝试从其他备份恢复该目录）。未修改任何文件。");
            }
            VersionInfo ver = DetectVersion(installDir);
            bool unsupportedCurrent = !ver.Supported && !string.IsNullOrEmpty(ver.Raw);
            if ((ver.Supported && !string.Equals(ver.Normalized, baseline.Version, StringComparison.OrdinalIgnoreCase)) || unsupportedCurrent)
            {
                throw new InstallerException(ExitCodes.Baseline,
                    "当前 ExpressVPN 版本（" + (string.IsNullOrEmpty(ver.Raw) ? "未知" : ver.Raw) + "）与原始基线版本（" + baseline.Version + "）不一致。\n" +
                    "为避免把旧版本文件恢复到新版本安装目录，已停止且未修改任何文件。请重新安装官方 ExpressVPN 14.4.x，或手动恢复原版文件。");
            }

            // Preflight so that missing service/CLI fails BEFORE any file is touched.
            SplitStatusInfo preSplit = null;
            if (!cfg.Sandbox && !cfg.NoCli)
            {
                preSplit = ReadSplitPrepared(cfg);
                if (!preSplit.Available)
                {
                    throw new InstallerException(ExitCodes.ServiceOrCli,
                        "无法读取智能分流状态：" + preSplit.Error + "\n还原需要关闭 Split Tunnel。如只恢复文件而不改分流，可追加 --no-cli 重试（分流将保持当前状态）。未修改任何文件。");
                }
            }
            if (!cfg.Sandbox && !cfg.NoService) EnsureServiceExists();

            if (!cfg.Sandbox) StopGuiProcesses(log);
            SnapshotInfo snapshot = CaptureSnapshot(cfg, "restore");
            log("已创建还原前时间戳备份：" + snapshot.Dir);

            RestoreOutcome outcome = new RestoreOutcome();
            outcome.Version = baseline.Version;
            outcome.Sandbox = cfg.Sandbox;
            outcome.BackupDir = snapshot.Dir;
            outcome.StatePath = Path.Combine(cfg.BackupRoot, "state.json");
            SplitChangeTracker splitTracker = null;
            bool splitRequested = !cfg.Sandbox && !cfg.NoCli;
            string splitNote = "";
            try
            {
                log("正在从原始基线恢复原版文件...");
                RestoreBaselineFiles(baseline, cfg, log);
                VerifyRestoredBaseline(cfg, baseline);
                log("文件恢复完成并通过校验：exe / translations.rcc / data.json / clientsettings.json 与基线哈希一致，override 已移除。");

                if (cfg.Sandbox)
                {
                    splitNote = "沙箱模式：跳过（不调用 expressvpnctl / 服务）";
                    outcome.SplitEnabled = null;
                    outcome.SplitRules = new List<string>();
                    log("沙箱模式：跳过关闭智能分流与重启服务。");
                }
                else if (cfg.NoCli)
                {
                    splitNote = "--no-cli：跳过关闭智能分流";
                    outcome.SplitEnabled = null;
                    outcome.SplitRules = new List<string>();
                    log("--no-cli：跳过关闭智能分流。");
                }
                else
                {
                    splitTracker = new SplitChangeTracker();
                    splitTracker.PreEnabled = preSplit.Enabled;
                    log("正在关闭智能分流（直连应用规则名单保留）...");
                    CtlSet(cfg, log, "set", "splittunnel", "false");
                    splitTracker.EnabledChanged = preSplit.Enabled == true;
                    SplitStatusInfo off = ReadSplitPrepared(cfg);
                    if (!off.Available || off.Enabled != false)
                    {
                        throw new InstallerException(ExitCodes.ServiceOrCli, "关闭智能分流后校验失败：" + (off.Available ? "当前状态不是“已停用”" : off.Error));
                    }
                    outcome.SplitEnabled = false;
                    outcome.SplitRules = off.Apps;
                    splitNote = "已关闭（规则名单保留）";
                    log("智能分流已关闭并通过校验（保留规则 " + off.Apps.Count + " 条）。");
                }

                if (cfg.Sandbox)
                {
                    // already logged
                }
                else if (cfg.NoService)
                {
                    log("--no-service：跳过 ExpressVpnService 重启。");
                }
                else
                {
                    log("正在重启 ExpressVpnService ...");
                    RestartServiceAndWait(log);
                    log("ExpressVpnService 已恢复运行。");
                    if (splitRequested)
                    {
                        SplitStatusInfo after = ReadSplitPrepared(cfg);
                        if (!after.Available || after.Enabled != false) throw new InstallerException(ExitCodes.ServiceOrCli, "服务重启后复验失败：智能分流未处于停用状态。");
                    }
                    log("还原后校验通过：文件哈希与基线一致、override 已移除、服务 Running" + (splitRequested ? "、智能分流已关闭" : "") + "。");
                }

                outcome.Hashes = ComputeHashes(cfg);
                outcome.Message = "已还原为 ExpressVPN 原版。";
                Dictionary<string, object> state = LoadPreviousState(cfg);
                FillCommonStateFields(state, cfg, baseline, baseline.Version, false, outcome.Hashes, splitRequested, outcome.SplitEnabled, splitNote, outcome.SplitRules, snapshot.Dir, null);
                state["lastAction"] = "restore";
                state["restoredAt"] = NowIso();
                SaveState(cfg, state);
                log("state.json 已更新：" + outcome.StatePath);
                log("=== 还原完成：已恢复原版文件；原始基线备份保留，可再次安装中文版 ===");
                return outcome;
            }
            catch (Exception ex)
            {
                InstallerException ie = ex as InstallerException;
                if (ie == null) ie = new InstallerException(ExitCodes.General, ex.Message, ex);
                log("[错误] " + ie.Message);
                List<string> problems = new List<string>();
                log("正在自动回滚到还原前状态...");
                try { RestoreSnapshotFiles(snapshot, cfg, log); }
                catch (Exception rex) { problems.Add("恢复还原前文件失败：" + rex.Message); }
                if (splitTracker != null && splitTracker.EnabledChanged)
                {
                    try
                    {
                        bool target = splitTracker.PreEnabled == true;
                        CtlSet(cfg, log, "set", "splittunnel", target ? "true" : "false");
                    }
                    catch (Exception rex) { problems.Add("恢复智能分流开关失败：" + rex.Message); }
                }
                if (!cfg.Sandbox && !cfg.NoService)
                {
                    try { RestartServiceAndWait(log); }
                    catch (Exception rex) { problems.Add("回滚后重启服务失败：" + rex.Message); }
                }
                try
                {
                    List<string> mism = VerifySnapshotFiles(snapshot, cfg);
                    if (mism.Count > 0) problems.Add("回滚后文件哈希不符：" + string.Join("、", mism.ToArray()));
                }
                catch (Exception rex) { problems.Add("回滚校验失败：" + rex.Message); }
                try
                {
                    Dictionary<string, object> state = LoadPreviousState(cfg);
                    FillCommonStateFields(state, cfg, baseline, baseline.Version, QuickLocalized(cfg), ComputeHashes(cfg), splitRequested, null,
                        "失败后自动回滚", new List<string>(), snapshot.Dir, ie.Message);
                    state["lastAction"] = "restore-failed";
                    SaveState(cfg, state);
                }
                catch (Exception sex) { log("写入失败状态时出错：" + sex.Message); }
                string note = problems.Count == 0
                    ? "\n\n已自动回滚到还原前状态；修正问题后可安全重试。"
                    : "\n\n注意：自动回滚未完全成功（" + string.Join("；", problems.ToArray()) + "）。还原前备份位于：" + snapshot.Dir + "；原始基线位于：" + baseline.Dir + "。";
                throw new InstallerException(ie.ExitCode, ie.Message + note, ie);
            }
        }
    }
}
