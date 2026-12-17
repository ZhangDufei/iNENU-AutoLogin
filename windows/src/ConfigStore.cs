using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace INenuPortable
{
    public class AppConfig
    {
        public string Gateway { get; set; }
        public string Username { get; set; }
        public string EncryptedPassword { get; set; }
        public List<string> TargetSsids { get; set; }
        public int CheckIntervalSeconds { get; set; }
        public bool EnableMacAuth { get; set; }
        public bool EnableSelfHeal { get; set; }
        public bool NotifyOnReconnect { get; set; }

        public AppConfig()
        {
            Gateway = "10.100.100.152";
            Username = "";
            EncryptedPassword = "";
            TargetSsids = new List<string> { "iNENU-2G", "iNENU-5G", "iNENU" };
            CheckIntervalSeconds = 30;
            EnableMacAuth = true;
            EnableSelfHeal = true;
            NotifyOnReconnect = true;
        }
    }

    public static class ConfigStore
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "iNENUCampusAutoLogin";
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("iNENU_Portable::v2");

        public static string ConfigFilePath
        {
            get { return Path.Combine(PortablePaths.DataDir, "config.json"); }
        }

        public static AppConfig Load()
        {
            try
            {
                if (!File.Exists(ConfigFilePath))
                {
                    return new AppConfig();
                }

                string json = File.ReadAllText(ConfigFilePath, Encoding.UTF8);
                var serializer = new JavaScriptSerializer();
                var cfg = serializer.Deserialize<AppConfig>(json);
                if (cfg == null)
                {
                    return new AppConfig();
                }

                if (string.IsNullOrWhiteSpace(cfg.Gateway))
                {
                    cfg.Gateway = "10.100.100.152";
                }
                if (cfg.TargetSsids == null || cfg.TargetSsids.Count == 0)
                {
                    cfg.TargetSsids = new List<string> { "iNENU-2G", "iNENU-5G", "iNENU" };
                }
                if (cfg.CheckIntervalSeconds < 30) cfg.CheckIntervalSeconds = 30;
                if (cfg.CheckIntervalSeconds > 300) cfg.CheckIntervalSeconds = 300;
                return cfg;
            }
            catch
            {
                return new AppConfig();
            }
        }

        public static void Save(AppConfig cfg)
        {
            var serializer = new JavaScriptSerializer();
            string json = serializer.Serialize(cfg);
            File.WriteAllText(ConfigFilePath, json, Encoding.UTF8);
        }

        public static string EncryptPassword(string plainPassword)
        {
            if (string.IsNullOrEmpty(plainPassword)) return "";
            byte[] plainBytes = Encoding.UTF8.GetBytes(plainPassword);
            byte[] protectedBytes = ProtectedData.Protect(plainBytes, Entropy, DataProtectionScope.CurrentUser);
            return Convert.ToBase64String(protectedBytes);
        }

        public static string DecryptPassword(string encryptedBase64)
        {
            if (string.IsNullOrEmpty(encryptedBase64)) return "";
            try
            {
                byte[] protectedBytes = Convert.FromBase64String(encryptedBase64);
                byte[] plainBytes = ProtectedData.Unprotect(protectedBytes, Entropy, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(plainBytes);
            }
            catch
            {
                // Safely returns empty if copied from another computer/user
                return "";
            }
        }

        public static bool HasCredentials(AppConfig cfg)
        {
            return cfg != null
                && !string.IsNullOrWhiteSpace(cfg.Username)
                && !string.IsNullOrEmpty(DecryptPassword(cfg.EncryptedPassword));
        }

        public static bool IsAutoStartEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(RunValueName);
                    return val != null && !string.IsNullOrWhiteSpace(val.ToString());
                }
            }
            catch
            {
                return false;
            }
        }

        public static void SetAutoStart(bool enabled, string exePath)
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
            {
                if (key == null) return;
                if (enabled)
                {
                    key.SetValue(RunValueName, "\"" + exePath + "\"");
                }
                else
                {
                    if (key.GetValue(RunValueName) != null)
                    {
                        key.DeleteValue(RunValueName, false);
                    }
                }
            }
        }
    }
}
