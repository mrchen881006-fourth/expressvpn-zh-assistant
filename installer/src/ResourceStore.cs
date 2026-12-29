using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace HanhuaInstaller
{
    /// <summary>Access to assets embedded into the exe at build time by build.ps1.</summary>
    internal static class ResourceStore
    {
        public const string RccResource = "Hanhua.Translations.rcc";
        public const string NamesResource = "Hanhua.PlaceNames.json";
        public const string ScriptResource = "Hanhua.ApplyData.ps1";
        public const string QrResource = "Hanhua.Qr.png";
        public const string LogoResource = "Hanhua.Logo.png";
        public const string IconResource = "Hanhua.Icon.ico";

        private static readonly object Sync = new object();
        private static byte[] _rcc;
        private static string _rccSha;
        private static string _names;
        private static string _script;

        private static byte[] ReadAll(string name)
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (stream == null)
                {
                    throw new InvalidOperationException("安装器资源缺失：" + name + "（请使用 build.ps1 重新构建）。");
                }
                using (MemoryStream memory = new MemoryStream())
                {
                    stream.CopyTo(memory);
                    return memory.ToArray();
                }
            }
        }

        private static bool Exists(string name)
        {
            return Assembly.GetExecutingAssembly().GetManifestResourceStream(name) != null;
        }

        public static byte[] RccBytes()
        {
            lock (Sync)
            {
                if (_rcc == null)
                {
                    _rcc = ReadAll(RccResource);
                    _rccSha = Hex(Sha256(_rcc));
                }
                return _rcc;
            }
        }

        public static string RccSha256()
        {
            RccBytes();
            return _rccSha;
        }

        public static string NamesJson()
        {
            lock (Sync)
            {
                if (_names == null)
                {
                    byte[] bytes = ReadAll(NamesResource);
                    _names = new UTF8Encoding(false).GetString(bytes).TrimStart('\uFEFF');
                }
                return _names;
            }
        }

        public static string ScriptText()
        {
            lock (Sync)
            {
                if (_script == null)
                {
                    byte[] bytes = ReadAll(ScriptResource);
                    _script = new UTF8Encoding(false).GetString(bytes).TrimStart('\uFEFF');
                }
                return _script;
            }
        }

        public static Image LoadImage(string resourceName)
        {
            using (MemoryStream ms = new MemoryStream(ReadAll(resourceName)))
            using (Image img = Image.FromStream(ms))
            {
                return new Bitmap(img);
            }
        }

        public static Icon LoadIcon(string resourceName)
        {
            using (MemoryStream ms = new MemoryStream(ReadAll(resourceName)))
            using (Icon icon = new Icon(ms))
            {
                return (Icon)icon.Clone();
            }
        }

        public static byte[] Sha256(byte[] data)
        {
            using (SHA256 sha = SHA256.Create()) return sha.ComputeHash(data);
        }

        public static string Hex(byte[] data)
        {
            StringBuilder sb = new StringBuilder(data.Length * 2);
            foreach (byte b in data) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }
    }

    /// <summary>The 377 name → Chinese place-name mappings embedded in the installer.</summary>
    internal static class PlaceNames
    {
        private static readonly object Sync = new object();
        private static Dictionary<string, string> _map;

        public static Dictionary<string, string> Map
        {
            get
            {
                Ensure();
                return _map;
            }
        }

        private static void Ensure()
        {
            if (_map != null) return;
            lock (Sync)
            {
                if (_map != null) return;
                Dictionary<string, object> root = Json.ParseObject(ResourceStore.NamesJson());
                Dictionary<string, object> names = Json.AsObject(Json.Get(root, "names"));
                if (names == null || names.Count != AppInfo.MappingCount)
                {
                    throw new InvalidOperationException("嵌入的中文地名词典异常（应为 " + AppInfo.MappingCount + " 条）。");
                }
                Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (KeyValuePair<string, object> pair in names)
                {
                    map[pair.Key] = Convert.ToString(pair.Value);
                }
                _map = map;
            }
        }
    }
}
