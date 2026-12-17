using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace INenuPortable
{
    public class OnlineInfo
    {
        public bool GatewayReachable { get; set; }
        public bool IsOnline { get; set; }
        public string UserName { get; set; }
        public string OnlineIp { get; set; }
        public string UserMac { get; set; }
        public string Error { get; set; }
    }

    public class LoginResult
    {
        public bool Success { get; set; }
        public bool AlreadyOnline { get; set; }
        public bool RequiresManualAction { get; set; }
        public string Code { get; set; }
        public string Message { get; set; }
        public string OnlineIp { get; set; }
    }

    public class PortalDetection
    {
        public string AcId { get; set; }
        public string NasIp { get; set; }
        public string DetectedIp { get; set; }
    }

    public class SrunClient
    {
        private readonly string _gateway;
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer();

        private static readonly Dictionary<string, string> ErrorMessages = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "E2531", "学号不存在，请检查是不是填错了" },
            { "E2532", "登录太频繁了，稍后会自动重试" },
            { "E2533", "密码输错次数太多，请 5 分钟后核对密码再试" },
            { "E2534", "账号被校园网暂时限制，请稍后或去网页端查看" },
            { "E2535", "校园网认证系统暂时不可用" },
            { "E2536", "校园网授权已过期" },
            { "E2553", "账号或密码不对，请右键右下角图标修改密码" },
            { "E2606", "校园网账号已被禁用" },
            { "E2607", "校园网套餐已被禁用" },
            { "E2611", "当前电脑不是账号绑定的设备" },
            { "E2614", "设备绑定信息异常，请到登录网页查看" },
            { "E2616", "校园网欠费啦，充值后就能正常自动登录" },
            { "E2620", "这个账号同时在线的设备数量满了，请先下线一台其他设备" },
            { "E2621", "在线人数已满" },
            { "E2833", "还没拿到有效内网地址，稍后会自动重试" },
            { "vcode_error", "校园网要求输入图片验证码，请打开登录网页手动登一次" },
            { "account_locked", "账号被暂时锁定，请稍后到登录网页查看" },
            { "user_must_modify_password", "校园网提示需要修改密码，请打开登录网页处理" }
        };

        private static readonly HashSet<string> FatalErrorCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "E2531", "E2533", "E2553", "E2606", "E2607", "E2611", "E2614", "E2616",
            "vcode_error", "account_locked", "user_must_modify_password"
        };

        public SrunClient(string gateway)
        {
            _gateway = (gateway ?? "10.100.100.152").Trim().TrimEnd('/');
            if (_gateway.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            {
                _gateway = _gateway.Substring(7);
            }
            else if (_gateway.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                _gateway = _gateway.Substring(8);
            }
        }

        public string BaseUrl
        {
            get { return "http://" + _gateway; }
        }

        public OnlineInfo CheckOnline()
        {
            var info = new OnlineInfo();
            try
            {
                string cb = BuildCallbackName();
                long ts = GetUnixMs();
                string url = string.Format("{0}/cgi-bin/rad_user_info?callback={1}&_={2}", BaseUrl, cb, ts);
                string body = HttpGetString(url, 4000, true);
                info.GatewayReachable = true;

                var dict = ParseJsonpObject(body);
                if (dict != null)
                {
                    string err = GetStr(dict, "error");
                    info.Error = err;
                    info.UserName = GetStr(dict, "user_name");
                    info.OnlineIp = GetStr(dict, "online_ip");
                    info.UserMac = GetStr(dict, "user_mac");
                    info.IsOnline = string.Equals(err, "ok", StringComparison.OrdinalIgnoreCase);
                }
            }
            catch (Exception ex)
            {
                info.GatewayReachable = false;
                info.IsOnline = false;
                info.Error = ex.Message;
            }
            return info;
        }

        /// <summary>
        /// Safety guard used ONLY before self-heal: verifies whether real internet works
        /// so we NEVER disconnect a working connection (e.g. wired/different subnet).
        /// </summary>
        public bool IsInternetWorking()
        {
            try
            {
                var req = CreateDirectRequest("http://www.msftconnecttest.com/connecttest.txt", 2500);
                req.AllowAutoRedirect = false;
                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    if (resp.StatusCode == HttpStatusCode.OK)
                    {
                        string body = ReadResponseBody(resp);
                        if (body.IndexOf("Microsoft Connect Test", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            return true;
                        }
                    }
                }
            }
            catch { }

            try
            {
                var req = CreateDirectRequest("http://connect.rom.miui.com/generate_204", 2500);
                req.AllowAutoRedirect = false;
                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    if (resp.StatusCode == HttpStatusCode.NoContent)
                    {
                        return true;
                    }
                }
            }
            catch { }

            return false;
        }

        public PortalDetection DetectPortalParams()
        {
            var det = new PortalDetection { AcId = "4", NasIp = "", DetectedIp = "" };

            try
            {
                var req = CreateDirectRequest("http://www.msftconnecttest.com/connecttest.txt", 2500);
                req.AllowAutoRedirect = false;
                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    string loc = resp.Headers["Location"] ?? "";
                    if (TryExtractPortalParams(loc, det)) return det;
                    string probeBody = ReadResponseBody(resp);
                    if (TryExtractPortalParams(probeBody, det)) return det;
                }
            }
            catch (WebException wex)
            {
                var errResp = wex.Response as HttpWebResponse;
                if (errResp != null)
                {
                    try
                    {
                        string loc = errResp.Headers["Location"] ?? "";
                        if (TryExtractPortalParams(loc, det)) return det;
                    }
                    finally
                    {
                        errResp.Dispose();
                    }
                }
            }
            catch { }

            try
            {
                string rootHtml = HttpGetString(BaseUrl + "/", 4000, true);
                if (TryExtractPortalParams(rootHtml, det)) return det;

                Match metaMatch = Regex.Match(rootHtml, @"url=([^""'>\s]+)", RegexOptions.IgnoreCase);
                if (metaMatch.Success)
                {
                    string nextPath = WebUtility.HtmlDecode(metaMatch.Groups[1].Value);
                    TryExtractPortalParams(nextPath, det);
                    string nextUrl = nextPath.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                        ? nextPath
                        : BaseUrl + (nextPath.StartsWith("/") ? nextPath : "/" + nextPath);
                    string portalHtml = HttpGetString(nextUrl, 4000, true);
                    TryExtractPortalParams(portalHtml, det);
                }
            }
            catch { }

            return det;
        }

        private static bool TryExtractPortalParams(string text, PortalDetection det)
        {
            if (string.IsNullOrEmpty(text)) return false;

            bool foundAcId = false;
            Match acMatch = Regex.Match(text, @"(?:ac_id=|acid\s*:\s*[""'])(\d+)", RegexOptions.IgnoreCase);
            if (acMatch.Success)
            {
                det.AcId = acMatch.Groups[1].Value;
                foundAcId = true;
            }

            Match nasMatch = Regex.Match(text, @"nas_ip=([0-9\.]+)", RegexOptions.IgnoreCase);
            if (nasMatch.Success) det.NasIp = nasMatch.Groups[1].Value;

            Match ipMatch = Regex.Match(text, @"(?:wlanuserip=|user_ip=|ip\s*:\s*[""'])([0-9]+\.[0-9]+\.[0-9]+\.[0-9]+)", RegexOptions.IgnoreCase);
            if (ipMatch.Success) det.DetectedIp = ipMatch.Groups[1].Value;

            return foundAcId;
        }

        public bool CheckCaptchaRequired(string username, string ip)
        {
            try
            {
                string url = string.Format(
                    "{0}/v2/srun_portal_captcha_image_info?user_name={1}&ip={2}",
                    BaseUrl,
                    Uri.EscapeDataString(username ?? ""),
                    Uri.EscapeDataString(ip ?? ""));
                string body = HttpGetString(url, 4000, true);
                var dict = _json.Deserialize<Dictionary<string, object>>(body);
                if (dict != null)
                {
                    return GetStr(dict, "code") == "0" && GetStr(dict, "data") == "1";
                }
            }
            catch { }
            return false;
        }

        public LoginResult Login(string username, string password, bool enableMacAuth)
        {
            OnlineInfo preCheck = CheckOnline();
            if (!preCheck.GatewayReachable)
            {
                return new LoginResult
                {
                    Success = false,
                    Code = "gateway_unreachable",
                    Message = "暂时连不上校园网登录页"
                };
            }

            if (preCheck.IsOnline)
            {
                return new LoginResult
                {
                    Success = true,
                    AlreadyOnline = true,
                    Code = "already_online",
                    Message = "当前已经联网",
                    OnlineIp = preCheck.OnlineIp
                };
            }

            PortalDetection det = DetectPortalParams();
            string acId = string.IsNullOrEmpty(det.AcId) ? "4" : det.AcId;

            string token;
            string clientIp;
            try
            {
                string cb = BuildCallbackName();
                long ts = GetUnixMs();
                string challengeUrl = string.Format(
                    "{0}/cgi-bin/get_challenge?callback={1}&username={2}&ip={3}&_={4}",
                    BaseUrl,
                    cb,
                    Uri.EscapeDataString(username),
                    Uri.EscapeDataString(det.DetectedIp ?? ""),
                    ts);

                string challengeBody = HttpGetString(challengeUrl, 5000, true);
                var chDict = ParseJsonpObject(challengeBody);
                if (chDict == null)
                {
                    return new LoginResult { Success = false, Code = "challenge_parse_error", Message = "登录页返回异常，稍后重试" };
                }

                token = GetStr(chDict, "challenge");
                clientIp = GetStr(chDict, "client_ip");
                if (string.IsNullOrEmpty(clientIp)) clientIp = GetStr(chDict, "online_ip");
                if (string.IsNullOrEmpty(clientIp)) clientIp = det.DetectedIp ?? "";

                if (string.IsNullOrEmpty(token))
                {
                    return new LoginResult { Success = false, Code = "challenge_failed", Message = "校园网暂时未响应登录请求，稍后重试" };
                }
            }
            catch
            {
                return new LoginResult { Success = false, Code = "challenge_network_error", Message = "连接校园网登录页超时，稍后重试" };
            }

            if (CheckCaptchaRequired(username, clientIp))
            {
                return new LoginResult
                {
                    Success = false,
                    RequiresManualAction = true,
                    Code = "captcha_required",
                    Message = "校园网要求输入图片验证码，请点击右键菜单「打开校园网登录页」手动登录一次。"
                };
            }

            string hmd5 = SrunCrypto.HmacMd5Hex(password, token);
            string info = SrunCrypto.EncodeUserInfo(username, password, clientIp, acId, token);
            string chksum = SrunCrypto.BuildChecksum(token, username, hmd5, acId, clientIp, info);

            try
            {
                string cb = BuildCallbackName();
                long ts = GetUnixMs();
                var sb = new StringBuilder();
                sb.Append(BaseUrl).Append("/cgi-bin/srun_portal?");
                sb.Append("callback=").Append(Uri.EscapeDataString(cb));
                sb.Append("&action=login");
                sb.Append("&username=").Append(Uri.EscapeDataString(username));
                sb.Append("&password=").Append(Uri.EscapeDataString("{MD5}" + hmd5));
                sb.Append("&os=").Append(Uri.EscapeDataString("Windows 10"));
                sb.Append("&name=").Append(Uri.EscapeDataString("Windows"));
                if (!string.IsNullOrEmpty(det.NasIp))
                {
                    sb.Append("&nas_ip=").Append(Uri.EscapeDataString(det.NasIp));
                }
                sb.Append("&double_stack=1");
                sb.Append("&chksum=").Append(Uri.EscapeDataString(chksum));
                sb.Append("&info=").Append(Uri.EscapeDataString(info));
                sb.Append("&ac_id=").Append(Uri.EscapeDataString(acId));
                sb.Append("&ip=").Append(Uri.EscapeDataString(clientIp));
                sb.Append("&n=").Append(SrunCrypto.N);
                sb.Append("&type=").Append(SrunCrypto.Type);
                sb.Append("&_=").Append(ts);

                string loginBody = HttpGetString(sb.ToString(), 6000, true);
                var respDict = ParseJsonpObject(loginBody);
                if (respDict == null)
                {
                    return new LoginResult { Success = false, Code = "login_parse_error", Message = "登录结果解析失败，稍后重试" };
                }

                if (!string.IsNullOrEmpty(GetStr(respDict, "mfa_token")))
                {
                    return new LoginResult
                    {
                        Success = false,
                        RequiresManualAction = true,
                        Code = "mfa_required",
                        Message = "校园网要求短信或邮箱二次验证，请打开登录网页手动完成。"
                    };
                }

                string err = GetStr(respDict, "error");
                string res = GetStr(respDict, "res");
                string ecode = GetStr(respDict, "ecode");
                string errMsg = GetStr(respDict, "error_msg");
                string ployMsg = GetStr(respDict, "ploy_msg");
                string sucMsg = GetStr(respDict, "suc_msg");

                bool ok = string.Equals(err, "ok", StringComparison.OrdinalIgnoreCase)
                       || string.Equals(res, "ok", StringComparison.OrdinalIgnoreCase)
                       || string.Equals(sucMsg, "login_ok", StringComparison.OrdinalIgnoreCase);

                if (ok)
                {
                    Thread.Sleep(500);
                    OnlineInfo postCheck = CheckOnline();
                    string finalIp = !string.IsNullOrEmpty(postCheck.OnlineIp) ? postCheck.OnlineIp : clientIp;

                    if (enableMacAuth)
                    {
                        TryBindMacAuth(finalIp, postCheck.UserMac);
                    }

                    return new LoginResult
                    {
                        Success = true,
                        AlreadyOnline = false,
                        Code = "ok",
                        Message = "校园网自动登录成功",
                        OnlineIp = finalIp
                    };
                }

                string codeKey = ExtractErrorCode(ecode, errMsg, ployMsg, err);
                string humanMsg;
                if (!ErrorMessages.TryGetValue(codeKey, out humanMsg))
                {
                    humanMsg = "登录未成功，请打开登录网页检查一下（" + codeKey + "）";
                }

                return new LoginResult
                {
                    Success = false,
                    RequiresManualAction = FatalErrorCodes.Contains(codeKey),
                    Code = codeKey,
                    Message = humanMsg
                };
            }
            catch
            {
                return new LoginResult { Success = false, Code = "login_network_error", Message = "提交登录超时，稍后会自动重试" };
            }
        }

        private void TryBindMacAuth(string ip, string mac)
        {
            try
            {
                string cb = BuildCallbackName();
                long ts = GetUnixMs();
                string url = string.Format(
                    "{0}/cgi-bin/bind_mac_auth?callback={1}&ip={2}&enable_macauth={3}&_={4}",
                    BaseUrl, cb, Uri.EscapeDataString(ip ?? ""), Uri.EscapeDataString(mac ?? ""), ts);
                HttpGetString(url, 3000, true);
            }
            catch { }
        }

        private static string ExtractErrorCode(string ecode, string errMsg, string ployMsg, string err)
        {
            if (!string.IsNullOrEmpty(ecode) && ecode != "0") return ecode;
            foreach (string candidate in new[] { ployMsg, errMsg, err })
            {
                if (string.IsNullOrEmpty(candidate)) continue;
                Match m = Regex.Match(candidate, @"E\d{4}");
                if (m.Success) return m.Value;
            }
            return !string.IsNullOrEmpty(err) ? err : "unknown";
        }

        private HttpWebRequest CreateDirectRequest(string url, int timeoutMs)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.Proxy = null; // Direct connection: works even if user runs Clash/proxy
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36";
            req.KeepAlive = false;
            return req;
        }

        private string HttpGetString(string url, int timeoutMs, bool allowRedirect)
        {
            var req = CreateDirectRequest(url, timeoutMs);
            req.AllowAutoRedirect = allowRedirect;
            using (var resp = (HttpWebResponse)req.GetResponse())
            {
                return ReadResponseBody(resp);
            }
        }

        private static string ReadResponseBody(HttpWebResponse resp)
        {
            using (var stream = resp.GetResponseStream())
            {
                if (stream == null) return "";
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    return reader.ReadToEnd();
                }
            }
        }

        private Dictionary<string, object> ParseJsonpObject(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            string s = raw.Trim();
            int start = s.IndexOf('{');
            int end = s.LastIndexOf('}');
            if (start < 0 || end <= start) return null;
            return _json.Deserialize<Dictionary<string, object>>(s.Substring(start, end - start + 1));
        }

        private static string GetStr(Dictionary<string, object> dict, string key)
        {
            object val;
            if (dict != null && dict.TryGetValue(key, out val) && val != null)
            {
                return Convert.ToString(val);
            }
            return "";
        }

        private static string BuildCallbackName()
        {
            long ts = GetUnixMs();
            return "jQuery11240" + (ts % 100000000000L).ToString("D11") + "_" + ts;
        }

        private static long GetUnixMs()
        {
            return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
        }
    }
}
