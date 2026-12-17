using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace INenuPortable
{
    internal static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int dwProcessId);

        private const int ATTACH_PARENT_PROCESS = -1;

        [STAThread]
        private static int Main(string[] args)
        {
            bool cli = args.Length > 0 && (HasArg(args, "--selftest") || HasArg(args, "--status"));
            if (cli)
            {
                AttachConsole(ATTACH_PARENT_PROCESS);
                Console.OutputEncoding = Encoding.UTF8;
                if (HasArg(args, "--selftest")) return RunSelfTest();
                if (HasArg(args, "--status")) return RunStatus();
            }

            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool createdNew;
            using (var mutex = new Mutex(true, @"Local\iNENU_Portable_AutoLogin_Mutex", out createdNew))
            using (var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\iNENU_Portable_ShowSettings"))
            {
                if (!createdNew)
                {
                    showEvent.Set();
                    return 0;
                }

                bool openConfig = HasArg(args, "--config");
                Application.Run(new TrayApp(openConfig, showEvent));
                return 0;
            }
        }

        private static bool HasArg(string[] args, string flag)
        {
            foreach (string a in args)
            {
                if (string.Equals(a, flag, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static int RunSelfTest()
        {
            string user = "2026000001";
            string pass = "Test@Pass#123!";
            string ip = "10.0.0.1";
            string acid = "4";
            string token = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

            string hmd5 = SrunCrypto.HmacMd5Hex(pass, token);
            string json = SrunCrypto.BuildInfoJson(user, pass, ip, acid);
            string info = SrunCrypto.EncodeUserInfo(user, pass, ip, acid, token);
            string chksum = SrunCrypto.BuildChecksum(token, user, hmd5, acid, ip, info);

            Console.WriteLine("JSON=" + json);
            Console.WriteLine("HMD5=" + hmd5);
            Console.WriteLine("INFO=" + info);
            Console.WriteLine("CHKSUM=" + chksum);
            return 0;
        }

        private static int RunStatus()
        {
            AppConfig cfg = ConfigStore.Load();
            WlanStatus wlan = WlanHelper.GetCurrentStatus();
            HashSet<string> saved = WlanHelper.GetSavedProfileNames();
            var client = new SrunClient(cfg.Gateway);
            OnlineInfo online = client.CheckOnline();
            bool internet = client.IsInternetWorking();

            Console.WriteLine("PortableDataDir : " + PortablePaths.DataDir);
            Console.WriteLine("InTempFolder    : " + PortablePaths.IsRunningFromTempFolder);
            Console.WriteLine("Wi-Fi Connected : " + wlan.Connected + " (" + wlan.Ssid + ")");
            Console.WriteLine("Saved Campus    : " + string.Join(", ", cfg.TargetSsids.Where(s => saved.Contains(s))));
            Console.WriteLine("Gateway Online  : " + online.GatewayReachable);
            Console.WriteLine("Auth Online     : " + online.IsOnline + " (" + online.UserName + ")");
            Console.WriteLine("Internet Probe  : " + internet);
            Console.WriteLine("Config Exists   : " + System.IO.File.Exists(ConfigStore.ConfigFilePath));
            return 0;
        }
    }
}
