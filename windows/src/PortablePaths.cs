using System;
using System.IO;
using System.Reflection;
using System.Text;

namespace INenuPortable
{
    public static class PortablePaths
    {
        private static string _dataDir;

        public static string ExePath
        {
            get { return Assembly.GetExecutingAssembly().Location; }
        }

        public static string ExeDir
        {
            get { return Path.GetDirectoryName(ExePath) ?? AppDomain.CurrentDomain.BaseDirectory; }
        }

        public static bool IsRunningFromTempFolder
        {
            get
            {
                try
                {
                    string temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\');
                    string cur = Path.GetFullPath(ExeDir).TrimEnd('\\');
                    return cur.StartsWith(temp, StringComparison.OrdinalIgnoreCase);
                }
                catch
                {
                    return false;
                }
            }
        }

        /// <summary>
        /// True portable storage: use the folder next to the .exe if writable;
        /// otherwise gracefully fall back to LocalAppData so it never crashes.
        /// </summary>
        public static string DataDir
        {
            get
            {
                if (_dataDir != null) return _dataDir;

                string candidate = ExeDir;
                if (!IsRunningFromTempFolder && IsDirectoryWritable(candidate))
                {
                    _dataDir = candidate;
                    return _dataDir;
                }

                string fallback = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "iNENU校园网自动登录");
                if (!Directory.Exists(fallback))
                {
                    Directory.CreateDirectory(fallback);
                }
                _dataDir = fallback;
                return _dataDir;
            }
        }

        private static bool IsDirectoryWritable(string dir)
        {
            try
            {
                string probe = Path.Combine(dir, ".write_test_" + Guid.NewGuid().ToString("N") + ".tmp");
                File.WriteAllText(probe, "ok", Encoding.UTF8);
                File.Delete(probe);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    public static class Logger
    {
        private static readonly object SyncLock = new object();
        private const long MaxLogBytes = 128 * 1024;

        public static string LogFilePath
        {
            get { return Path.Combine(PortablePaths.DataDir, "运行记录.txt"); }
        }

        public static void Info(string message)
        {
            Write("记录", message);
        }

        public static void Warn(string message)
        {
            Write("提醒", message);
        }

        public static void Error(string message)
        {
            Write("异常", message);
        }

        private static void Write(string level, string message)
        {
            try
            {
                lock (SyncLock)
                {
                    string path = LogFilePath;
                    if (File.Exists(path))
                    {
                        var fi = new FileInfo(path);
                        if (fi.Length > MaxLogBytes)
                        {
                            string backup = Path.Combine(PortablePaths.DataDir, "运行记录_旧.txt");
                            if (File.Exists(backup)) File.Delete(backup);
                            File.Move(path, backup);
                        }
                    }

                    string line = string.Format("[{0:yyyy-MM-dd HH:mm:ss}] [{1}] {2}{3}",
                        DateTime.Now, level, message, Environment.NewLine);
                    File.AppendAllText(path, line, new UTF8Encoding(true));
                }
            }
            catch
            {
                // Never crash on log IO failure
            }
        }
    }
}
