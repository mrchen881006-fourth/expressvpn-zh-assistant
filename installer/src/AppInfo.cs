using System;

namespace HanhuaInstaller
{
    /// <summary>Static product facts shared by the UI, the CLI and the engine.</summary>
    internal static class AppInfo
    {
        public static string Version { get { return BuildInfo.Version; } }

        public const string ProductName = "ExpressVPN 中文助手";
        public const string ExeBaseName = "ExpressVPN-中文助手";
        public const string CliExeBaseName = "ExpressVPN-中文助手-cli";
        public const string Tagline = "一键简体中文 · 中文地名 · 智能分流";

        public const string ServiceName = "ExpressVpnService";
        public const string GuiProcessName = "expressvpn-client";
        public const string ClientExeFile = "expressvpn-client.exe";
        public const string RccFile = "translations.rcc";
        public const string DataSubDir = "data";
        public const string DataFile = "data.json";
        public const string OverrideFile = "modern_region_meta_override.json";
        public const string SettingsFile = "clientsettings.json";
        public const string CtlFile = "expressvpnctl.exe";
        public const string VersionFile = "version.txt";

        /// <summary>Number of name → Chinese entries in the embedded place-name dictionary.</summary>
        public const int MappingCount = 377;
        /// <summary>The UI language slot that gets patched to Chinese.</summary>
        public const string LanguageSlot = "fi";
        /// <summary>Original Finnish label inside expressvpn-client.exe (UTF-16LE, 8 code units).</summary>
        public const string OriginalLabel = "Suomeksi";
        /// <summary>Replacement label, also 8 UTF-16 code units: 简体中文（中国）.</summary>
        public const string PatchedLabel = "\u7B80\u4F53\u4E2D\u6587\uFF08\u4E2D\u56FD\uFF09";

        // ---- Voluntary support (must stay in sync with tools/make-assets.py) ----
        public const string SupportAmount = "10 USDT";
        public const string SupportNetwork = "TRC-20（Tron 网络）";
        public const string SupportAddress = "TVi9di5dPZQySo37uLqEpRuABu13Cia2Ww";

        // ---- Project links (this product's public repository) ----
        public const string RepoUrl = "https://github.com/mrchen881006-fourth/expressvpn-zh-assistant";
        public const string DocsUrl = "https://github.com/mrchen881006-fourth/expressvpn-zh-assistant/blob/main/docs/faq.md";

        /// <summary>Default app-level Split Tunnel bypass list (domestic apps, direct connection).</summary>
        public static readonly string[] DefaultBypassApps = new string[]
        {
            "Weixin.exe", "WeChat.exe", "WeChatAppEx.exe",
            "WXWork.exe",
            "DingtalkLauncher.exe", "DingTalk.exe", "DingtalkScheme.exe",
            "douyin.exe",
            "Doubao.exe",
            "QQScLauncher.exe", "QQ.exe",
            "wps.exe", "wpscloudsvr.exe",
            "360se.exe"
        };

        public static string DefaultBypassAppsText
        {
            get { return string.Join("\r\n", DefaultBypassApps); }
        }
    }

    internal static class ExitCodes
    {
        public const int Ok = 0;
        public const int General = 1;
        public const int Usage = 2;
        public const int Unsupported = 3;      // ExpressVPN missing / unsupported version / unexpected exe
        public const int Baseline = 4;         // baseline missing, corrupt or version mismatch
        public const int AdminRequired = 5;    // needs elevation
        public const int VerifyFailed = 6;     // a file or data verification failed
        public const int ServiceOrCli = 7;     // service restart / expressvpnctl failure
    }
}
