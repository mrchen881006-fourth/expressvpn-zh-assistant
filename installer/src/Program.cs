using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace HanhuaInstaller
{
    internal sealed class CliOptions
    {
        public string Action = "";
        public bool Sandbox;
        public bool NoService;
        public bool NoCli;
        public bool NoLaunch;
        public bool NoSplit;
        public bool Yes;
        public string InstallDir;
        public string AppDataDir;
        public string BackupRoot;
        public string AppsFile;
        public string ResultFile;
        public string ScreenshotDir = "";
        public int UiHoldMs;
        public bool InstallDirSet;
        public bool AppDataDirSet;
        public bool BackupRootSet;

        public EngineConfig ToConfig()
        {
            EngineConfig cfg = new EngineConfig();
            cfg.InstallDir = InstallDir;
            cfg.AppDataDir = AppDataDir;
            cfg.BackupRoot = BackupRoot;
            cfg.InstallDirSet = InstallDirSet;
            cfg.AppDataDirSet = AppDataDirSet;
            cfg.BackupRootSet = BackupRootSet;
            cfg.Sandbox = Sandbox;
            cfg.NoService = NoService;
            cfg.NoCli = NoCli;
            cfg.NoLaunch = NoLaunch;
            cfg.EnableSplit = !NoSplit;
            cfg.Confirmed = Yes;
            cfg.LaunchAfterApply = !NoLaunch;
            return cfg;
        }

        private static void SetAction(CliOptions opt, string action)
        {
            if (opt.Action.Length > 0 && opt.Action != action)
            {
                throw new InstallerException(ExitCodes.Usage, "一次只能执行一个操作（已指定 " + opt.Action + "，又出现 " + action + "）。");
            }
            opt.Action = action;
        }

        public static CliOptions Parse(string[] args)
        {
            CliOptions opt = new CliOptions();
            for (int i = 0; i < args.Length; i++)
            {
                string raw = args[i] ?? "";
                string arg = raw;
                string inlineValue = null;
                if (raw.StartsWith("--", StringComparison.Ordinal))
                {
                    int eq = raw.IndexOf('=');
                    if (eq > 2)
                    {
                        arg = raw.Substring(0, eq);
                        inlineValue = raw.Substring(eq + 1);
                    }
                }
                switch (arg)
                {
                    case "--apply": SetAction(opt, "apply"); break;
                    case "--restore": SetAction(opt, "restore"); break;
                    case "--status": SetAction(opt, "status"); break;
                    case "--self-check": SetAction(opt, "selfcheck"); break;
                    case "--split-status": SetAction(opt, "split-status"); break;
                    case "--split-enable": SetAction(opt, "split-enable"); break;
                    case "--split-disable": SetAction(opt, "split-disable"); break;
                    case "--split-sync": SetAction(opt, "split-sync"); break;
                    case "--version":
                    case "-v": SetAction(opt, "version"); break;
                    case "--help":
                    case "-h":
                    case "/?": SetAction(opt, "help"); break;
                    case "--sandbox": opt.Sandbox = true; break;
                    case "--no-service": opt.NoService = true; break;
                    case "--no-cli": opt.NoCli = true; break;
                    case "--no-launch": opt.NoLaunch = true; break;
                    case "--no-split": opt.NoSplit = true; break;
                    case "--yes":
                    case "-y": opt.Yes = true; break;
                    case "--install-dir": opt.InstallDir = Value(args, ref i, arg, inlineValue); opt.InstallDirSet = true; break;
                    case "--appdata-dir": opt.AppDataDir = Value(args, ref i, arg, inlineValue); opt.AppDataDirSet = true; break;
                    case "--backup-root": opt.BackupRoot = Value(args, ref i, arg, inlineValue); opt.BackupRootSet = true; break;
                    case "--apps-file": opt.AppsFile = Value(args, ref i, arg, inlineValue); break;
                    case "--result-file": opt.ResultFile = Value(args, ref i, arg, inlineValue); break;
                    case "--screenshot-dir": opt.ScreenshotDir = Value(args, ref i, arg, inlineValue); break;
                    case "--ui-hold-ms":
                        {
                            string v = Value(args, ref i, arg, inlineValue);
                            int ms;
                            if (!int.TryParse(v, out ms) || ms < 0 || ms > 120000) throw new InstallerException(ExitCodes.Usage, "--ui-hold-ms 需要 0–120000 之间的毫秒数。");
                            opt.UiHoldMs = ms;
                            break;
                        }
                    default:
                        throw new InstallerException(ExitCodes.Usage, "未知参数：" + raw + "。使用 --help 查看用法。");
                }
            }
            return opt;
        }

        private static string Value(string[] args, ref int index, string name, string inlineValue)
        {
            if (inlineValue != null)
            {
                if (inlineValue.Length == 0) throw new InstallerException(ExitCodes.Usage, "参数 " + name + " 缺少值。");
                return inlineValue;
            }
            if (index + 1 >= args.Length) throw new InstallerException(ExitCodes.Usage, "参数 " + name + " 缺少值。");
            string next = args[index + 1] ?? "";
            if (next.StartsWith("--", StringComparison.Ordinal)) throw new InstallerException(ExitCodes.Usage, "参数 " + name + " 缺少值。");
            index++;
            return next;
        }
    }

    internal static class Program
    {
        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int dwProcessId);

        [STAThread]
        private static int Main(string[] args)
        {
            if (Console.IsOutputRedirected)
            {
                try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
            }

            // --help wins over everything else, even on the GUI (winexe) build.
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--help" || args[i] == "-h" || args[i] == "/?")
                {
                    TryAttachParentConsole();
                    PrintHelp();
                    return ExitCodes.Ok;
                }
            }

            CliOptions opt;
            try { opt = CliOptions.Parse(args); }
            catch (InstallerException ex)
            {
                TryAttachParentConsole();
                try { Console.Error.WriteLine("[错误] " + ex.Message); } catch { }
                return ex.ExitCode;
            }

            if (opt.Action == "version")
            {
                TryAttachParentConsole();
                try { Console.WriteLine(AppInfo.ProductName + " v" + AppInfo.Version + "（非官方开源工具）"); } catch { }
                return ExitCodes.Ok;
            }

            if (opt.Action == "")
            {
#if CLI_BUILD
                PrintHelp();
                return ExitCodes.Usage;
#else
                if (args.Length == 0) return RunGui(opt);
                TryAttachParentConsole();
                try { Console.Error.WriteLine("缺少操作参数（--apply / --restore / --status / --self-check 等）。使用 --help 查看用法。"); } catch { }
                return ExitCodes.Usage;
#endif
            }

            if (opt.Action == "selfcheck") return RunSelfCheck(opt);

            TryAttachParentConsole();
            return RunCli(opt);
        }

        private static int RunGui(CliOptions opt)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
            {
                try { MessageBox.Show("程序遇到未处理的错误：\n\n" + e.Exception.Message, AppInfo.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error); } catch { }
            };
            using (MainForm form = new MainForm(opt.ToConfig(), false, "", 0))
            {
                Application.Run(form);
            }
            return ExitCodes.Ok;
        }

        private static int RunSelfCheck(CliOptions opt)
        {
            EngineConfig cfg = opt.ToConfig();
            try { InstallerEngine.Prepare(cfg); }
            catch (InstallerException ex)
            {
                try { Console.Error.WriteLine("[错误] " + ex.Message); } catch { }
                return ex.ExitCode;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            int code = ExitCodes.General;
            using (MainForm form = new MainForm(cfg, true, opt.ScreenshotDir, opt.UiHoldMs))
            {
                Application.Run(form);
                code = form.SelfCheckPassed ? ExitCodes.Ok : ExitCodes.General;
            }
            return code;
        }

        private static void LogStatus(StatusInfo s, Action<string> log)
        {
            log("安装目录：" + s.InstallDir + (s.InstallDirExists ? "" : "（不存在）"));
            log("版本：" + (string.IsNullOrEmpty(s.Version) ? "未检测到" : s.Version + (s.VersionSupported ? "（受支持）" : "（不受支持：" + s.VersionError + "）")));
            log("汉化状态：" + s.StateText);
            log("exe 标签：" + (s.ExeState == "original" ? "原版（Suomeksi）" : s.ExeState == "patched" ? "已汉化（简体中文（中国））" : "无法识别 / 缺失"));
            log("中文地名：" + (s.DataReadable
                ? ("fi " + s.FiCoverage + "/377，zh " + s.ZhCoverage + "/377，translations " + s.TranslationsCount + " 条")
                : ("无法读取 data.json（" + s.DataError + "）")));
            log("原始基线：" + (s.Baseline.Valid ? "有效（" + s.Baseline.Version + "，创建于 " + s.Baseline.CreatedAt + "）" : (s.Baseline.Exists ? "异常：" + s.Baseline.Error : "未建立（首次安装时自动创建）")));
            log("客户端语言：" + (s.SettingsReadable ? (string.IsNullOrEmpty(s.SettingsLanguage) ? "未设置" : s.SettingsLanguage) : "无法读取设置文件"));
            log("客户端服务：" + s.ServiceStatus);
            log("智能分流：" + (s.Split.Available
                ? ((s.Split.Enabled == true ? "已启用" : "已停用") + "，" + s.Split.Apps.Count + " 条 bypass 规则")
                : ("不可用：" + s.Split.Error)));
        }

        private static int RunCli(CliOptions opt)
        {
            int exitCode = ExitCodes.Ok;
            string action = opt.Action;
            string message = "";
            object details = null;
            Action<string> log = delegate(string s)
            {
                try { Console.WriteLine(s); } catch { }
            };
            EngineConfig cfg = opt.ToConfig();
            log("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + AppInfo.ProductName + " v" + AppInfo.Version + " · 操作：" + action);
            try
            {
                switch (action)
                {
                    case "apply":
                        {
                            ApplyOutcome o = InstallerEngine.Apply(cfg, log);
                            details = o.ToDictionary();
                            message = o.Message;
                            break;
                        }
                    case "restore":
                        {
                            RestoreOutcome o = InstallerEngine.Restore(cfg, log);
                            details = o.ToDictionary();
                            message = o.Message;
                            break;
                        }
                    case "status":
                        {
                            StatusInfo s = InstallerEngine.ReadStatus(cfg);
                            details = s.ToDictionary();
                            message = "状态：" + s.StateText;
                            LogStatus(s, log);
                            break;
                        }
                    case "split-status":
                        {
                            if (cfg.Sandbox) throw new InstallerException(ExitCodes.Usage, "--split-status 需要真实 ExpressVPN，不能与 --sandbox 同用。");
                            SplitStatusInfo sp = InstallerEngine.ReadSplit(cfg);
                            if (!sp.Available) throw new InstallerException(ExitCodes.ServiceOrCli, "无法读取智能分流状态：" + sp.Error);
                            details = sp.ToDictionary();
                            message = "智能分流：" + (sp.Enabled == true ? "已启用" : "已停用") + "，" + sp.Apps.Count + " 条 bypass 规则。";
                            log(message);
                            foreach (string app in sp.Apps) log("  bypass:" + app);
                            break;
                        }
                    case "split-enable":
                        {
                            List<string> apps = string.IsNullOrEmpty(opt.AppsFile) ? null : InstallerEngine.ReadAppsFile(opt.AppsFile);
                            SplitApplyOutcome o = InstallerEngine.ApplySplitSettings(cfg, true, apps, apps != null, log);
                            details = o.ToDictionary();
                            message = o.Message;
                            break;
                        }
                    case "split-disable":
                        {
                            SplitApplyOutcome o = InstallerEngine.ApplySplitSettings(cfg, false, null, false, log);
                            details = o.ToDictionary();
                            message = o.Message;
                            break;
                        }
                    case "split-sync":
                        {
                            if (string.IsNullOrEmpty(opt.AppsFile)) throw new InstallerException(ExitCodes.Usage, "--split-sync 需要 --apps-file <文件>（每行一个进程名）。");
                            List<string> apps = InstallerEngine.ReadAppsFile(opt.AppsFile);
                            SplitApplyOutcome o = InstallerEngine.ApplySplitSettings(cfg, null, apps, true, log);
                            details = o.ToDictionary();
                            message = o.Message;
                            break;
                        }
                    default:
                        throw new InstallerException(ExitCodes.Usage, "不支持的操作：" + action);
                }
            }
            catch (InstallerException ex)
            {
                exitCode = ex.ExitCode;
                message = ex.Message;
                log("[错误] " + message);
            }
            catch (Exception ex)
            {
                exitCode = ExitCodes.General;
                message = ex.Message;
                log("[错误] " + message);
            }

            Dictionary<string, object> result = new Dictionary<string, object>();
            result["success"] = exitCode == ExitCodes.Ok;
            result["action"] = action;
            result["exitCode"] = exitCode;
            result["message"] = message;
            result["timestamp"] = DateTimeOffset.Now.ToString("yyyy-MM-ddTHH:mm:sszzz");
            result["installerVersion"] = AppInfo.Version;
            try
            {
                EngineConfig prepared = InstallerEngine.Prepare(cfg);
                result["sandbox"] = prepared.Sandbox;
                result["installDir"] = prepared.InstallDir;
                result["appDataDir"] = prepared.AppDataDir;
                result["backupRoot"] = prepared.BackupRoot;
            }
            catch
            {
                result["sandbox"] = cfg.Sandbox;
                result["installDir"] = cfg.InstallDir ?? "";
                result["appDataDir"] = cfg.AppDataDir ?? "";
                result["backupRoot"] = cfg.BackupRoot ?? "";
            }
            result["details"] = details;

            if (!string.IsNullOrEmpty(opt.ResultFile))
            {
                try
                {
                    WriteResultFile(opt.ResultFile, result);
                }
                catch (Exception ex)
                {
                    log("[警告] 无法写入结果文件 " + opt.ResultFile + "：" + ex.Message);
                    if (exitCode == ExitCodes.Ok) exitCode = ExitCodes.General;
                }
            }
            log(exitCode == ExitCodes.Ok ? "[OK] " + message : "[失败] " + message);
            return exitCode;
        }

        private static void WriteResultFile(string path, Dictionary<string, object> result)
        {
            string full = Path.GetFullPath(path);
            string dir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            string tmp = full + ".tmp-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            File.WriteAllText(tmp, Json.Pretty(result), new UTF8Encoding(false));
            if (File.Exists(full)) File.Delete(full);
            File.Move(tmp, full);
        }

        private static void TryAttachParentConsole()
        {
            try
            {
                if (Console.IsOutputRedirected || Console.IsErrorRedirected) return;
                if (AttachConsole(-1))
                {
                    Encoding enc = Console.OutputEncoding;
                    StreamWriter stdout = new StreamWriter(Console.OpenStandardOutput(), enc, 4096, true);
                    stdout.AutoFlush = true;
                    Console.SetOut(stdout);
                    StreamWriter stderr = new StreamWriter(Console.OpenStandardError(), enc, 1024, true);
                    stderr.AutoFlush = true;
                    Console.SetError(stderr);
                }
            }
            catch { }
        }

        private static void PrintHelp()
        {
            string[] lines = new string[]
            {
                AppInfo.ProductName + " v" + AppInfo.Version + "（非官方开源工具）",
                "",
                "图形界面（主程序，清单为 requireAdministrator，会弹出 UAC）：",
                "  " + AppInfo.ExeBaseName + "-v" + AppInfo.Version + ".exe",
                "",
                "命令行 / 自动化（同目录的 cli 构建，清单为 asInvoker，不弹 UAC）：",
                "  " + AppInfo.CliExeBaseName + "-v" + AppInfo.Version + ".exe --apply --sandbox --install-dir <目录> --appdata-dir <目录> --backup-root <目录> --no-service --no-cli --no-launch",
                "  " + AppInfo.CliExeBaseName + "-v" + AppInfo.Version + ".exe --restore --sandbox --install-dir <目录> --appdata-dir <目录> --backup-root <目录> --no-service --no-cli",
                "",
                "操作（一次只能指定一个）：",
                "  --apply              安装 / 修复中文版（真实模式需要管理员）",
                "  --restore            从原始基线还原原版（真实模式需要管理员并加 --yes 确认；沙箱模式无需 --yes）",
                "  --status             只读查看 ExpressVPN 版本、汉化状态、基线、服务与分流",
                "  --split-status       只读查看 Split Tunnel 状态与 bypass 规则",
                "  --split-enable [--apps-file <文件>]   启用分流；给出名单文件时同时把规则同步为该名单",
                "  --split-disable      停用分流（规则保留）",
                "  --split-sync --apps-file <文件>       仅把 bypass 规则同步为名单内容",
                "  --self-check [--screenshot-dir <目录>] [--ui-hold-ms <毫秒>]   只读 UI 自检（不执行安装/还原）",
                "  --version            打印版本",
                "  --help, -h           显示本帮助",
                "",
                "选项：",
                "  --sandbox            沙箱模式：必须同时显式指定 --install-dir、--appdata-dir、--backup-root，",
                "                       且不得为真实目录；不要求管理员，强制跳过服务、expressvpnctl 与自动启动",
                "  --install-dir <目录> 安装目录（默认 C:\\Program Files\\ExpressVPN）",
                "  --appdata-dir <目录> 设置目录（默认 %LOCALAPPDATA%\\ExpressVPN）",
                "  --backup-root <目录> 备份与状态目录（默认 %ProgramData%\\HanhuaEverything）",
                "  --no-service         不重启 ExpressVpnService（真实安装一般不要跳过）",
                "  --no-cli             不调用 expressvpnctl（跳过 / 不修改智能分流）",
                "  --no-split           安装时不启用、不修改智能分流（等同于界面不勾选）",
                "  --no-launch          安装结束后不自动打开 ExpressVPN（沙箱总是如此）",
                "  --yes, -y            确认真实模式的还原操作",
                "  --apps-file <文件>   应用名单：每行一个进程名（如 Weixin.exe），# 开头为注释",
                "  --result-file <文件> 将本次操作结果写入 JSON 文件（UTF-8 无 BOM）",
                "",
                "退出码：",
                "  0 成功；1 一般失败；2 参数错误；3 未安装 / 版本不受支持 / exe 结构不符；",
                "  4 基线缺失、损坏或版本不一致；5 需要管理员权限；6 校验失败；7 服务或 expressvpnctl 失败。",
                "",
                "说明：",
                "  • 主程序（GUI）的 UAC 由清单 requireAdministrator 触发；cli 构建不会自动提权，真实安装/还原/分流写入",
                "    需从“以管理员身份运行”的终端执行，否则返回退出码 5。",
                "  • 沙箱模式禁止使用真实 ExpressVPN 目录，仅用于临时副本测试。",
                "  • 还原不可逆地覆盖回首次备份的原版文件并关闭分流；原始基线保留以便再次安装。",
                "  • 本工具不自动联网、不收集遥测。详见 installer/README.md。"
            };
            try
            {
                foreach (string line in lines) Console.WriteLine(line);
            }
            catch { }
        }
    }

}
