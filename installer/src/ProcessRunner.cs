using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading.Tasks;

namespace HanhuaInstaller
{
    internal sealed class ProcessResult
    {
        public int ExitCode;
        public string StdOut = "";
        public string StdErr = "";
        public bool TimedOut;
    }

    /// <summary>Runs a helper process with redirected UTF-8 output and a hard timeout.</summary>
    internal static class ProcessRunner
    {
        /// <summary>Windows command-line quoting (CommandLineToArgvW rules).</summary>
        public static string QuoteArgument(string arg)
        {
            if (arg == null) arg = "";
            if (arg.Length > 0 && arg.IndexOfAny(new char[] { ' ', '\t', '\n', '\v', '"' }) < 0) return arg;
            StringBuilder sb = new StringBuilder();
            sb.Append('"');
            int backslashes = 0;
            foreach (char c in arg)
            {
                if (c == '\\')
                {
                    backslashes++;
                }
                else if (c == '"')
                {
                    sb.Append('\\', backslashes * 2 + 1);
                    sb.Append('"');
                    backslashes = 0;
                }
                else
                {
                    if (backslashes > 0) sb.Append('\\', backslashes);
                    backslashes = 0;
                    sb.Append(c);
                }
            }
            if (backslashes > 0) sb.Append('\\', backslashes * 2);
            sb.Append('"');
            return sb.ToString();
        }

        public static string JoinArguments(IEnumerable<string> args)
        {
            List<string> parts = new List<string>();
            foreach (string arg in args) parts.Add(QuoteArgument(arg));
            return string.Join(" ", parts.ToArray());
        }

        public static ProcessResult Run(string fileName, IEnumerable<string> args, int timeoutMs)
        {
            ProcessResult result = new ProcessResult();
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = fileName;
            psi.Arguments = JoinArguments(args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = new UTF8Encoding(false);
            psi.StandardErrorEncoding = new UTF8Encoding(false);
            psi.WorkingDirectory = Environment.CurrentDirectory;

            using (Process process = new Process())
            {
                process.StartInfo = psi;
                process.Start();
                Task<string> outTask = process.StandardOutput.ReadToEndAsync();
                Task<string> errTask = process.StandardError.ReadToEndAsync();
                bool exited = process.WaitForExit(timeoutMs);
                if (!exited)
                {
                    result.TimedOut = true;
                    try { process.Kill(); } catch { }
                    try { process.WaitForExit(5000); } catch { }
                }
                else
                {
                    // Flush the async readers completely.
                    try { process.WaitForExit(); } catch { }
                }
                try { result.StdOut = outTask.Wait(5000) ? outTask.Result : ""; } catch { result.StdOut = ""; }
                try { result.StdErr = errTask.Wait(5000) ? errTask.Result : ""; } catch { result.StdErr = ""; }
                try { result.ExitCode = exited ? process.ExitCode : -1; } catch { result.ExitCode = -1; }
            }
            return result;
        }
    }
}
