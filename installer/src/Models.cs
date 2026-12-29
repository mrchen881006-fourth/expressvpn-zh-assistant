using System;
using System.Collections.Generic;

namespace HanhuaInstaller
{
    /// <summary>Exception carrying a documented process exit code and a user-facing (Chinese) message.</summary>
    internal sealed class InstallerException : Exception
    {
        public int ExitCode { get; private set; }

        public InstallerException(int exitCode, string message) : base(message)
        {
            ExitCode = exitCode;
        }

        public InstallerException(int exitCode, string message, Exception inner) : base(message, inner)
        {
            ExitCode = exitCode;
        }
    }

    /// <summary>Runtime configuration for one installer operation.</summary>
    internal sealed class EngineConfig
    {
        public string InstallDir;
        public string AppDataDir;
        public string BackupRoot;
        public bool InstallDirSet;
        public bool AppDataDirSet;
        public bool BackupRootSet;
        public bool Sandbox;
        public bool NoService;
        public bool NoCli;
        public bool NoLaunch;
        public bool EnableSplit = true;
        /// <summary>Real-mode restore confirmation (--yes or an explicit GUI confirmation).</summary>
        public bool Confirmed;
        /// <summary>CLI apply: launch ExpressVPN after a successful real install unless --no-launch.</summary>
        public bool LaunchAfterApply;

        public EngineConfig Clone()
        {
            return (EngineConfig)MemberwiseClone();
        }
    }

    internal sealed class VersionInfo
    {
        public string Raw = "";
        public string Normalized = "";
        public string Source = "";
        public bool Supported;
        public string Error = "";
    }

    internal sealed class SplitStatusInfo
    {
        public bool Available;
        public bool? Enabled;
        public List<string> Apps = new List<string>();
        public List<string> RawRules = new List<string>();
        public string Error = "";

        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["available"] = Available;
            d["enabled"] = Enabled.HasValue ? (object)Enabled.Value : null;
            d["apps"] = new List<string>(Apps);
            d["rawRules"] = new List<string>(RawRules);
            d["error"] = Error ?? "";
            return d;
        }
    }

    internal sealed class BaselineInfo
    {
        public bool Exists;
        public bool Valid;
        public string Error = "";
        public string Version = "";
        public string CreatedAt = "";
        public string Dir = "";
        public Dictionary<string, object> Manifest;
    }

    internal sealed class StatusInfo
    {
        public string InstallDir = "";
        public string AppDataDir = "";
        public string BackupRoot = "";
        public bool Sandbox;
        public bool InstallDirExists;
        public bool FilesComplete;
        public string Version = "";
        public string VersionSource = "";
        public bool VersionSupported;
        public string VersionError = "";
        public string ExeState = "missing";      // missing | original | patched | unknown
        public string ExeSha256 = "";
        public string RccSha256 = "";
        public bool RccIsPack;
        public bool DataReadable;
        public string DataError = "";
        public int TranslationsCount;
        public int FiCoverage;
        public int ZhCoverage;
        public bool OverrideExists;
        public bool OverrideSynced;
        public bool Localized;
        public bool PartiallyLocalized;
        public string StateText = "";
        public string ServiceStatus = "未知";
        public bool SettingsReadable;
        public string SettingsLanguage = "";
        public BaselineInfo Baseline = new BaselineInfo();
        public SplitStatusInfo Split = new SplitStatusInfo();

        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["installDir"] = InstallDir;
            d["appDataDir"] = AppDataDir;
            d["backupRoot"] = BackupRoot;
            d["sandbox"] = Sandbox;
            d["installed"] = InstallDirExists;
            d["filesComplete"] = FilesComplete;
            d["version"] = Version;
            d["versionSupported"] = VersionSupported;
            d["versionError"] = VersionError;
            d["versionSource"] = VersionSource;
            d["exeState"] = ExeState;
            d["exeSha256"] = ExeSha256;
            d["rccSha256"] = RccSha256;
            d["rccIsPack"] = RccIsPack;
            d["dataReadable"] = DataReadable;
            d["dataError"] = DataError;
            d["translationsCount"] = TranslationsCount;
            d["fiCoverage"] = FiCoverage;
            d["zhCoverage"] = ZhCoverage;
            d["mappingCount"] = AppInfo.MappingCount;
            d["overrideExists"] = OverrideExists;
            d["overrideSynced"] = OverrideSynced;
            d["localized"] = Localized;
            d["partiallyLocalized"] = PartiallyLocalized;
            d["stateText"] = StateText;
            d["serviceStatus"] = ServiceStatus;
            d["settingsReadable"] = SettingsReadable;
            d["settingsLanguage"] = SettingsLanguage;
            Dictionary<string, object> baseline = new Dictionary<string, object>();
            baseline["exists"] = Baseline.Exists;
            baseline["valid"] = Baseline.Valid;
            baseline["version"] = Baseline.Version;
            baseline["createdAt"] = Baseline.CreatedAt;
            baseline["dir"] = Baseline.Dir;
            baseline["error"] = Baseline.Error;
            d["baseline"] = baseline;
            d["split"] = Split.ToDictionary();
            return d;
        }
    }

    internal sealed class ApplyOutcome
    {
        public string Version = "";
        public bool Sandbox;
        public bool AlreadyLocalized;
        public bool ExePatchedNow;
        public bool SplitRequested;
        public bool? SplitEnabled;
        public string SplitNote = "";
        public List<string> SplitRules = new List<string>();
        public string BackupDir = "";
        public string BaselineDir = "";
        public string StatePath = "";
        public Dictionary<string, object> Hashes = new Dictionary<string, object>();
        public string Message = "";

        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["version"] = Version;
            d["sandbox"] = Sandbox;
            d["alreadyLocalized"] = AlreadyLocalized;
            d["exePatchedNow"] = ExePatchedNow;
            d["splitRequested"] = SplitRequested;
            d["splitEnabled"] = SplitEnabled.HasValue ? (object)SplitEnabled.Value : null;
            d["splitNote"] = SplitNote;
            d["splitRules"] = new List<string>(SplitRules);
            d["backupDir"] = BackupDir;
            d["baselineDir"] = BaselineDir;
            d["statePath"] = StatePath;
            d["hashes"] = Hashes;
            d["message"] = Message;
            return d;
        }
    }

    internal sealed class RestoreOutcome
    {
        public string Version = "";
        public bool Sandbox;
        public string BackupDir = "";
        public string StatePath = "";
        public bool? SplitEnabled;
        public string SplitNote = "";
        public List<string> SplitRules = new List<string>();
        public Dictionary<string, object> Hashes = new Dictionary<string, object>();
        public string Message = "";

        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["version"] = Version;
            d["sandbox"] = Sandbox;
            d["splitEnabled"] = SplitEnabled.HasValue ? (object)SplitEnabled.Value : null;
            d["splitNote"] = SplitNote;
            d["splitRules"] = new List<string>(SplitRules);
            d["backupDir"] = BackupDir;
            d["statePath"] = StatePath;
            d["hashes"] = Hashes;
            d["message"] = Message;
            return d;
        }
    }

    internal sealed class SplitApplyOutcome
    {
        public bool? Enabled;
        public List<string> Apps = new List<string>();
        public List<string> Added = new List<string>();
        public List<string> Removed = new List<string>();
        public bool EnabledChanged;
        public string Message = "";

        public Dictionary<string, object> ToDictionary()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["enabled"] = Enabled.HasValue ? (object)Enabled.Value : null;
            d["apps"] = new List<string>(Apps);
            d["added"] = new List<string>(Added);
            d["removed"] = new List<string>(Removed);
            d["enabledChanged"] = EnabledChanged;
            d["message"] = Message;
            return d;
        }
    }

    internal sealed class ApplyDataResult
    {
        public bool Ok;
        public string Mode = "";
        public string Error = "";
        public int NamesTotal;
        public int EntriesAdded;
        public int EntriesUpdated;
        public int TranslationsAfter;
        public int TranslationsCount;
        public int FiCoverage;
        public int ZhCoverage;
        public int Missing;
        public int FiMismatch;
        public int ZhMismatch;
        public bool OverrideSynced;
        public int OtherFieldDiffs;
        public int OtherLanguageDiffs;
        public int UnexpectedProps;
        public int OriginalMissing;
        public int SettingsOtherDiffs;
        public string SettingsLanguage = "";
        public int ErrorCount;
        public string DataSha256 = "";
        public string OverrideSha256 = "";
        public Dictionary<string, object> Raw = new Dictionary<string, object>();
    }

    internal sealed class SplitChangeTracker
    {
        public bool? PreEnabled;
        public bool EnabledChanged;
        public List<string> RulesAdded = new List<string>();

        public bool HasChanges
        {
            get { return EnabledChanged || RulesAdded.Count > 0; }
        }
    }

    internal sealed class SnapshotInfo
    {
        public string Dir = "";
        public string Kind = "";
        public string CreatedAt = "";
        public bool OverrideExisted;
        public bool SettingsExisted;
        public Dictionary<string, string> Hashes = new Dictionary<string, string>();
        public Dictionary<string, object> Manifest;

        public string ExePath { get { return System.IO.Path.Combine(Dir, AppInfo.ClientExeFile); } }
        public string RccPath { get { return System.IO.Path.Combine(Dir, AppInfo.RccFile); } }
        public string DataPath { get { return System.IO.Path.Combine(Dir, AppInfo.DataFile); } }
        public string SettingsPath { get { return System.IO.Path.Combine(Dir, AppInfo.SettingsFile); } }
        public string OverridePath { get { return System.IO.Path.Combine(Dir, AppInfo.OverrideFile); } }
        public string ManifestPath { get { return System.IO.Path.Combine(Dir, "snapshot.json"); } }
    }

    internal sealed class PristineCheck
    {
        public bool Pristine;
        public string Reason = "";
    }
}
