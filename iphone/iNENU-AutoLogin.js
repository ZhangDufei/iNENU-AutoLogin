// iNENU 校园网自动登录脚本（iPhone Scriptable + 快捷指令后台自动化）
// 100% 本机加密计算，账号密码加密保存在 iPhone Keychain 中，不上传任何第三方服务器。
//
// 提示：正常使用无需修改任何代码。
// 如果以后改了校园网密码，只需把下面这行的 false 改成 true 运行一次，改完会自动恢复提示。
var OPEN_SETTINGS_ONCE = false;

"use strict";

var CUSTOM_ALPHA = "LVoJPiCN2R8G90yg+hmFHuacZ1OWMnrsSTXkYpUq/3dlbfKwv6xztjI7DeBE45QA";
var KEY_USER = "inenu_autologin_user";
var KEY_PASS = "inenu_autologin_pass";
var KEY_GATEWAY = "inenu_autologin_gateway";
var DEFAULT_GATEWAY = "10.100.100.152";

// ==================== 深澜 srun_bx1 本机加密核心 ====================

function toUtf8Bytes(str) {
    var bytes = [];
    for (var i = 0; i < str.length; i++) {
        var c = str.charCodeAt(i);
        if (c < 0x80) {
            bytes.push(c);
        } else if (c < 0x800) {
            bytes.push(0xC0 | (c >> 6), 0x80 | (c & 0x3F));
        } else if (c >= 0xD800 && c <= 0xDBFF && i + 1 < str.length) {
            var c2 = str.charCodeAt(++i);
            var cp = 0x10000 + (((c & 0x3FF) << 10) | (c2 & 0x3FF));
            bytes.push(
                0xF0 | (cp >> 18),
                0x80 | ((cp >> 12) & 0x3F),
                0x80 | ((cp >> 6) & 0x3F),
                0x80 | (cp & 0x3F)
            );
        } else {
            bytes.push(0xE0 | (c >> 12), 0x80 | ((c >> 6) & 0x3F), 0x80 | (c & 0x3F));
        }
    }
    return bytes;
}

function bytesToHex(bytes) {
    var hex = "0123456789abcdef";
    var out = "";
    for (var i = 0; i < bytes.length; i++) {
        var b = bytes[i] & 0xFF;
        out += hex.charAt(b >> 4) + hex.charAt(b & 15);
    }
    return out;
}

function add32(x, y) { return (x + y) | 0; }
function rol32(x, n) { return (x << n) | (x >>> (32 - n)); }
function md5cmn(q, a, b, x, s, t) { return add32(rol32(add32(add32(a, q), add32(x, t)), s), b); }
function md5ff(a, b, c, d, x, s, t) { return md5cmn((b & c) | ((~b) & d), a, b, x, s, t); }
function md5gg(a, b, c, d, x, s, t) { return md5cmn((b & d) | (c & (~d)), a, b, x, s, t); }
function md5hh(a, b, c, d, x, s, t) { return md5cmn(b ^ c ^ d, a, b, x, s, t); }
function md5ii(a, b, c, d, x, s, t) { return md5cmn(c ^ (b | (~d)), a, b, x, s, t); }

function md5Bytes(inputBytes) {
    var len = inputBytes.length;
    var bitLen = len * 8;
    var nWords = (((len + 8) >>> 6) + 1) * 16;
    var x = [];
    for (var i = 0; i < nWords; i++) x[i] = 0;
    for (var j = 0; j < len; j++) {
        x[j >>> 2] |= (inputBytes[j] & 0xFF) << ((j & 3) * 8);
    }
    x[len >>> 2] |= 0x80 << ((len & 3) * 8);
    x[nWords - 2] = bitLen & 0xFFFFFFFF;
    x[nWords - 1] = Math.floor(bitLen / 0x100000000);

    var a = 1732584193, b = -271733879, c = -1732584194, d = 271733878;
    for (var k = 0; k < nWords; k += 16) {
        var oa = a, ob = b, oc = c, od = d;
        a = md5ff(a, b, c, d, x[k + 0], 7, -680876936);
        d = md5ff(d, a, b, c, x[k + 1], 12, -389564586);
        c = md5ff(c, d, a, b, x[k + 2], 17, 606105819);
        b = md5ff(b, c, d, a, x[k + 3], 22, -1044525330);
        a = md5ff(a, b, c, d, x[k + 4], 7, -176418897);
        d = md5ff(d, a, b, c, x[k + 5], 12, 1200080426);
        c = md5ff(c, d, a, b, x[k + 6], 17, -1473231341);
        b = md5ff(b, c, d, a, x[k + 7], 22, -45705983);
        a = md5ff(a, b, c, d, x[k + 8], 7, 1770035416);
        d = md5ff(d, a, b, c, x[k + 9], 12, -1958414417);
        c = md5ff(c, d, a, b, x[k + 10], 17, -42063);
        b = md5ff(b, c, d, a, x[k + 11], 22, -1990404162);
        a = md5ff(a, b, c, d, x[k + 12], 7, 1804603682);
        d = md5ff(d, a, b, c, x[k + 13], 12, -40341101);
        c = md5ff(c, d, a, b, x[k + 14], 17, -1502002290);
        b = md5ff(b, c, d, a, x[k + 15], 22, 1236535329);

        a = md5gg(a, b, c, d, x[k + 1], 5, -165796510);
        d = md5gg(d, a, b, c, x[k + 6], 9, -1069501632);
        c = md5gg(c, d, a, b, x[k + 11], 14, 643717713);
        b = md5gg(b, c, d, a, x[k + 0], 20, -373897302);
        a = md5gg(a, b, c, d, x[k + 5], 5, -701558691);
        d = md5gg(d, a, b, c, x[k + 10], 9, 38016083);
        c = md5gg(c, d, a, b, x[k + 15], 14, -660478335);
        b = md5gg(b, c, d, a, x[k + 4], 20, -405537848);
        a = md5gg(a, b, c, d, x[k + 9], 5, 568446438);
        d = md5gg(d, a, b, c, x[k + 14], 9, -1019803690);
        c = md5gg(c, d, a, b, x[k + 3], 14, -187363961);
        b = md5gg(b, c, d, a, x[k + 8], 20, 1163531501);
        a = md5gg(a, b, c, d, x[k + 13], 5, -1444681467);
        d = md5gg(d, a, b, c, x[k + 2], 9, -51403784);
        c = md5gg(c, d, a, b, x[k + 7], 14, 1735328473);
        b = md5gg(b, c, d, a, x[k + 12], 20, -1926607734);

        a = md5hh(a, b, c, d, x[k + 5], 4, -378558);
        d = md5hh(d, a, b, c, x[k + 8], 11, -2022574463);
        c = md5hh(c, d, a, b, x[k + 11], 16, 1839030562);
        b = md5hh(b, c, d, a, x[k + 14], 23, -35309556);
        a = md5hh(a, b, c, d, x[k + 1], 4, -1530992060);
        d = md5hh(d, a, b, c, x[k + 4], 11, 1272893353);
        c = md5hh(c, d, a, b, x[k + 7], 16, -155497632);
        b = md5hh(b, c, d, a, x[k + 10], 23, -1094730640);
        a = md5hh(a, b, c, d, x[k + 13], 4, 681279174);
        d = md5hh(d, a, b, c, x[k + 0], 11, -358537222);
        c = md5hh(c, d, a, b, x[k + 3], 16, -722521979);
        b = md5hh(b, c, d, a, x[k + 6], 23, 76029189);
        a = md5hh(a, b, c, d, x[k + 9], 4, -640364487);
        d = md5hh(d, a, b, c, x[k + 12], 11, -421815835);
        c = md5hh(c, d, a, b, x[k + 15], 16, 530742520);
        b = md5hh(b, c, d, a, x[k + 2], 23, -995338651);

        a = md5ii(a, b, c, d, x[k + 0], 6, -198630844);
        d = md5ii(d, a, b, c, x[k + 7], 10, 1126891415);
        c = md5ii(c, d, a, b, x[k + 14], 15, -1416354905);
        b = md5ii(b, c, d, a, x[k + 5], 21, -57434055);
        a = md5ii(a, b, c, d, x[k + 12], 6, 1700485571);
        d = md5ii(d, a, b, c, x[k + 3], 10, -1894986606);
        c = md5ii(c, d, a, b, x[k + 10], 15, -1051523);
        b = md5ii(b, c, d, a, x[k + 1], 21, -2054922799);
        a = md5ii(a, b, c, d, x[k + 8], 6, 1873313359);
        d = md5ii(d, a, b, c, x[k + 15], 10, -30611744);
        c = md5ii(c, d, a, b, x[k + 6], 15, -1560198380);
        b = md5ii(b, c, d, a, x[k + 13], 21, 1309151649);
        a = md5ii(a, b, c, d, x[k + 4], 6, -145523070);
        d = md5ii(d, a, b, c, x[k + 11], 10, -1120210379);
        c = md5ii(c, d, a, b, x[k + 2], 15, 718787259);
        b = md5ii(b, c, d, a, x[k + 9], 21, -343485551);

        a = add32(a, oa); b = add32(b, ob); c = add32(c, oc); d = add32(d, od);
    }

    var words = [a, b, c, d];
    var out = [];
    for (var m = 0; m < 4; m++) {
        out.push(words[m] & 0xFF, (words[m] >>> 8) & 0xFF, (words[m] >>> 16) & 0xFF, (words[m] >>> 24) & 0xFF);
    }
    return out;
}

function hmacMd5Hex(password, token) {
    var key = toUtf8Bytes(token);
    var msg = toUtf8Bytes(password);
    if (key.length > 64) key = md5Bytes(key);
    var ipad = [], opad = [];
    for (var i = 0; i < 64; i++) {
        var kb = i < key.length ? key[i] : 0;
        ipad.push(kb ^ 0x36);
        opad.push(kb ^ 0x5C);
    }
    return bytesToHex(md5Bytes(opad.concat(md5Bytes(ipad.concat(msg)))));
}

function sha1Hex(str) {
    var bytes = toUtf8Bytes(str);
    var bitLen = bytes.length * 8;
    bytes.push(0x80);
    while ((bytes.length % 64) !== 56) bytes.push(0);
    var hi = Math.floor(bitLen / 0x100000000);
    var lo = bitLen >>> 0;
    bytes.push(
        (hi >>> 24) & 0xFF, (hi >>> 16) & 0xFF, (hi >>> 8) & 0xFF, hi & 0xFF,
        (lo >>> 24) & 0xFF, (lo >>> 16) & 0xFF, (lo >>> 8) & 0xFF, lo & 0xFF
    );

    var h0 = 0x67452301, h1 = 0xEFCDAB89, h2 = 0x98BADCFE, h3 = 0x10325476, h4 = 0xC3D2E1F0;
    var w = new Array(80);
    for (var i = 0; i < bytes.length; i += 64) {
        for (var t = 0; t < 16; t++) {
            w[t] = (bytes[i + t * 4] << 24) | (bytes[i + t * 4 + 1] << 16) |
                   (bytes[i + t * 4 + 2] << 8) | bytes[i + t * 4 + 3];
        }
        for (var t2 = 16; t2 < 80; t2++) {
            w[t2] = rol32(w[t2 - 3] ^ w[t2 - 8] ^ w[t2 - 14] ^ w[t2 - 16], 1);
        }
        var a = h0, b = h1, c = h2, d = h3, e = h4;
        for (var r = 0; r < 80; r++) {
            var f, k;
            if (r < 20)      { f = (b & c) | ((~b) & d); k = 0x5A827999; }
            else if (r < 40) { f = b ^ c ^ d;            k = 0x6ED9EBA1; }
            else if (r < 60) { f = (b & c) | (b & d) | (c & d); k = 0x8F1BBCDC; }
            else             { f = b ^ c ^ d;            k = 0xCA62C1D6; }
            var temp = (rol32(a, 5) + f + e + k + w[r]) | 0;
            e = d; d = c; c = rol32(b, 30); b = a; a = temp;
        }
        h0 = (h0 + a) | 0; h1 = (h1 + b) | 0; h2 = (h2 + c) | 0; h3 = (h3 + d) | 0; h4 = (h4 + e) | 0;
    }
    var hs = [h0, h1, h2, h3, h4];
    var out = [];
    for (var q = 0; q < 5; q++) {
        out.push((hs[q] >>> 24) & 0xFF, (hs[q] >>> 16) & 0xFF, (hs[q] >>> 8) & 0xFF, hs[q] & 0xFF);
    }
    return bytesToHex(out);
}

function s(a, b) {
    var c = a.length, v = [];
    for (var i = 0; i < c; i += 4) {
        v[i >> 2] = a.charCodeAt(i) |
            (a.charCodeAt(i + 1) << 8) |
            (a.charCodeAt(i + 2) << 16) |
            (a.charCodeAt(i + 3) << 24);
    }
    if (b) v[v.length] = c;
    return v;
}

function xencodeBytes(str, key) {
    if (str === "") return [];
    var v = s(str, true), k = s(key, false);
    while (k.length < 4) k.push(0);
    var n = v.length - 1, z = v[n], y = v[0];
    var c = 0x86014019 | 0x183639A0;
    var q = Math.floor(6 + 52 / (n + 1)), d = 0, e, p, m;
    while (0 < q--) {
        d = (d + c) & 0xFFFFFFFF;
        e = (d >>> 2) & 3;
        for (p = 0; p < n; p++) {
            y = v[p + 1];
            m = (z >>> 5) ^ (y << 2);
            m += ((y >>> 3) ^ (z << 4)) ^ (d ^ y);
            m += (k[(p & 3) ^ e] ^ z);
            z = v[p] = (v[p] + m) & 0xFFFFFFFF;
        }
        y = v[0];
        m = (z >>> 5) ^ (y << 2);
        m += ((y >>> 3) ^ (z << 4)) ^ (d ^ y);
        m += (k[(p & 3) ^ e] ^ z);
        z = v[n] = (v[n] + m) & 0xFFFFFFFF;
    }
    var out = [];
    for (var i = 0; i < v.length; i++) {
        out.push(v[i] & 0xFF, (v[i] >>> 8) & 0xFF, (v[i] >>> 16) & 0xFF, (v[i] >>> 24) & 0xFF);
    }
    return out;
}

function customBase64(bytes) {
    var len = bytes.length;
    if (len === 0) return "";
    var imax = len - (len % 3), out = [], b10, i;
    for (i = 0; i < imax; i += 3) {
        b10 = (bytes[i] << 16) | (bytes[i + 1] << 8) | bytes[i + 2];
        out.push(
            CUSTOM_ALPHA.charAt((b10 >>> 18) & 63),
            CUSTOM_ALPHA.charAt((b10 >>> 12) & 63),
            CUSTOM_ALPHA.charAt((b10 >>> 6) & 63),
            CUSTOM_ALPHA.charAt(b10 & 63)
        );
    }
    var rem = len - imax;
    if (rem === 1) {
        b10 = bytes[imax] << 16;
        out.push(CUSTOM_ALPHA.charAt((b10 >>> 18) & 63), CUSTOM_ALPHA.charAt((b10 >>> 12) & 63), "=", "=");
    } else if (rem === 2) {
        b10 = (bytes[imax] << 16) | (bytes[imax + 1] << 8);
        out.push(
            CUSTOM_ALPHA.charAt((b10 >>> 18) & 63),
            CUSTOM_ALPHA.charAt((b10 >>> 12) & 63),
            CUSTOM_ALPHA.charAt((b10 >>> 6) & 63),
            "="
        );
    }
    return out.join("");
}

function jsonEscape(str) {
    var out = '"';
    for (var i = 0; i < str.length; i++) {
        var ch = str.charAt(i);
        var code = str.charCodeAt(i);
        if (ch === '"') out += '\\"';
        else if (ch === '\\') out += '\\\\';
        else if (ch === '\b') out += '\\b';
        else if (ch === '\f') out += '\\f';
        else if (ch === '\n') out += '\\n';
        else if (ch === '\r') out += '\\r';
        else if (ch === '\t') out += '\\t';
        else if (code < 0x20) out += '\\u' + ('0000' + code.toString(16)).slice(-4);
        else out += ch;
    }
    return out + '"';
}

function computeSrun(username, password, ip, acid, token) {
    var json = '{"username":' + jsonEscape(username) +
        ',"password":' + jsonEscape(password) +
        ',"ip":' + jsonEscape(ip) +
        ',"acid":' + jsonEscape(acid) +
        ',"enc_ver":"srun_bx1"}';
    var hmd5 = hmacMd5Hex(password, token);
    var info = "{SRBX1}" + customBase64(xencodeBytes(json, token));
    var chkstr = token + username + token + hmd5 + token + acid + token + ip + token + "200" + token + "1" + token + info;
    var chksum = sha1Hex(chkstr);
    return { json: json, hmd5: hmd5, info: info, chksum: chksum };
}

// ==================== Scriptable 运行入口 ====================

function canShowUi() {
    return typeof config !== "undefined" && config.runsInApp && !config.runsWithSiri;
}

function parseJsonp(raw) {
    if (!raw) return null;
    var s0 = raw.indexOf("{");
    var s1 = raw.lastIndexOf("}");
    if (s0 < 0 || s1 <= s0) return null;
    return JSON.parse(raw.substring(s0, s1 + 1));
}

function translateError(code) {
    var map = {
        E2531: "学号不存在，请检查是不是填错了",
        E2532: "登录太频繁，请 10 秒后再试",
        E2533: "密码输错次数太多，请 5 分钟后再试",
        E2553: "账号或密码不对，请修改密码后重试",
        E2606: "校园网账号已被禁用",
        E2616: "校园网欠费啦，充值后即可登录",
        E2620: "同时在线的设备数量满了，请先下线一台其他设备",
        vcode_error: "校园网要求输入图片验证码，请打开登录页手动登一次",
        account_locked: "账号被暂时锁定，请稍后去网页查看"
    };
    return map[code] || ("登录未成功（" + code + "），请打开登录页查看");
}

async function httpGet(url, timeoutSec) {
    var req = new Request(url);
    req.timeoutInterval = timeoutSec || 4;
    req.headers = { "User-Agent": "Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X)" };
    return await req.loadString();
}

async function detectAcId(baseUrl) {
    try {
        var html = await httpGet(baseUrl + "/", 3);
        var m = html.match(/ac_id=(\d+)/i) || html.match(/acid\s*:\s*["'](\d+)["']/i);
        if (m) return m[1];
    } catch (e) {}
    return "4";
}

async function sendNotification(title, body) {
    try {
        var n = new Notification();
        n.title = title;
        n.body = body;
        await n.schedule();
    } catch (e) {}
}

async function showAlert(title, message) {
    if (!canShowUi()) {
        await sendNotification(title, message);
        return;
    }
    var a = new Alert();
    a.title = title;
    a.message = message;
    a.addAction("好");
    await a.presentAlert();
}

async function promptCredentials() {
    if (!canShowUi()) {
        await sendNotification("还没设置校园网账号", "请先打开 Scriptable 点一次 iNENU-AutoLogin 填入学号和密码。");
        return false;
    }
    var a = new Alert();
    a.title = "设置校园网账号";
    a.message = "账号和密码仅加密保存在你自己的 iPhone 钥匙串中，不会上传。保存后以后运行将直接自动登录，不再弹框。";
    a.addTextField("学号 / 账号", Keychain.contains(KEY_USER) ? Keychain.get(KEY_USER) : "");
    a.addSecureTextField("密码", "");
    a.addTextField("登录网址（一般不用改）", Keychain.contains(KEY_GATEWAY) ? Keychain.get(KEY_GATEWAY) : DEFAULT_GATEWAY);
    a.addAction("保存并立即登录");
    a.addCancelAction("取消");
    var idx = await a.presentAlert();
    if (idx === -1) return false;

    var user = a.textFieldValue(0).trim();
    var pass = a.textFieldValue(1);
    var gw = a.textFieldValue(2).trim() || DEFAULT_GATEWAY;
    if (!user || !pass) {
        await showAlert("提示", "学号和密码都不能为空。");
        return false;
    }
    Keychain.set(KEY_USER, user);
    Keychain.set(KEY_PASS, pass);
    Keychain.set(KEY_GATEWAY, gw);
    return true;
}

async function doLoginSilent() {
    if (!Keychain.contains(KEY_USER) || !Keychain.contains(KEY_PASS)) {
        var saved = await promptCredentials();
        if (!saved) return "未配置账号";
    }

    var username = Keychain.get(KEY_USER);
    var password = Keychain.get(KEY_PASS);
    var gateway = (Keychain.contains(KEY_GATEWAY) ? Keychain.get(KEY_GATEWAY) : DEFAULT_GATEWAY).replace(/^https?:\/\//i, "").replace(/\/+$/, "");
    var baseUrl = "http://" + gateway;
    var ts = Date.now();

    // 1. 检查是否在线（非校园网环境静默退出，不弹窗不打扰）
    var infoObj;
    try {
        var rawInfo = await httpGet(baseUrl + "/cgi-bin/rad_user_info?callback=cb&_=" + ts, 4);
        infoObj = parseJsonp(rawInfo);
    } catch (e) {
        return "当前不在校园网或网关未响应";
    }

    if (infoObj && infoObj.error === "ok") {
        // 已在线：完全静默退出，不弹任何框也不发通知
        return "校园网已在线";
    }

    // 2. 获取 ac_id 和登录 challenge
    var acid = await detectAcId(baseUrl);
    var chRaw = await httpGet(baseUrl + "/cgi-bin/get_challenge?callback=cb&username=" + encodeURIComponent(username) + "&ip=&_=" + ts, 5);
    var chObj = parseJsonp(chRaw);
    if (!chObj || !chObj.challenge) {
        await sendNotification("校园网自动登录未成功", "暂时连不上认证接口，请稍后再试。");
        return "获取令牌失败";
    }

    var token = chObj.challenge;
    var ip = chObj.client_ip || chObj.online_ip || "";

    // 3. 检查是否要求图片验证码（不绕过，发通知提醒）
    try {
        var capRaw = await httpGet(baseUrl + "/v2/srun_portal_captcha_image_info?user_name=" + encodeURIComponent(username) + "&ip=" + encodeURIComponent(ip), 3);
        var capObj = JSON.parse(capRaw);
        if (capObj && String(capObj.code) === "0" && String(capObj.data) === "1") {
            await sendNotification("校园网需要手动验证", "网关要求输入图片验证码，请打开 Safari 访问 http://" + gateway + " 手动登录一次。");
            return "需要验证码";
        }
    } catch (e) {}

    // 4. 本机计算加密参数并登录
    var cryptoRes = computeSrun(username, password, ip, acid, token);
    var loginUrl = baseUrl + "/cgi-bin/srun_portal?callback=cb&action=login" +
        "&username=" + encodeURIComponent(username) +
        "&password=" + encodeURIComponent("{MD5}" + cryptoRes.hmd5) +
        "&os=iOS&name=Smartphones%2FPDAs%2FTablets&double_stack=1" +
        "&chksum=" + cryptoRes.chksum +
        "&info=" + encodeURIComponent(cryptoRes.info) +
        "&ac_id=" + encodeURIComponent(acid) +
        "&ip=" + encodeURIComponent(ip) +
        "&n=200&type=1&_=" + Date.now();

    var loginRaw = await httpGet(loginUrl, 6);
    var loginObj = parseJsonp(loginRaw) || {};

    if (loginObj.mfa_token) {
        await sendNotification("校园网需要二次验证", "请打开 http://" + gateway + " 手动完成登录。");
        return "需要二次验证";
    }

    if (loginObj.error === "ok" || loginObj.res === "ok" || loginObj.suc_msg === "login_ok") {
        // 顺手开启无感知自动登录
        try {
            var postRaw = await httpGet(baseUrl + "/cgi-bin/rad_user_info?callback=cb&_=" + Date.now(), 3);
            var postObj = parseJsonp(postRaw) || {};
            await httpGet(baseUrl + "/cgi-bin/bind_mac_auth?callback=cb&ip=" + encodeURIComponent(ip) + "&enable_macauth=" + encodeURIComponent(postObj.user_mac || "") + "&_=" + Date.now(), 3);
        } catch (e) {}

        await sendNotification("校园网已自动连上", "已完成校园网登录，可以正常上网了。");
        return "登录成功";
    }

    var ecode = (loginObj.ecode && String(loginObj.ecode) !== "0") ? String(loginObj.ecode) : "";
    if (!ecode) {
        var em = String(loginObj.ploy_msg || loginObj.error_msg || loginObj.error || "");
        var mCode = em.match(/E\d{4}/);
        ecode = mCode ? mCode[0] : (em || "unknown");
    }
    var errText = translateError(ecode);

    // 如果是在前台运行且账号密码不对，自动弹框方便直接改密码
    if ((ecode === "E2553" || ecode === "E2531") && canShowUi()) {
        await showAlert("账号或密码不对", errText);
        if (await promptCredentials()) {
            return await doLoginSilent();
        }
    } else {
        await sendNotification("校园网自动登录未成功", errText);
    }
    return errText;
}

async function runScriptableMain() {
    var param = (typeof args !== "undefined" && args.shortcutParameter) ? String(args.shortcutParameter).trim() : "";
    var wantSettings = OPEN_SETTINGS_ONCE || param === "设置" || param.toLowerCase() === "settings";

    var resultText = "";
    if (wantSettings && canShowUi()) {
        var sheet = new Alert();
        sheet.title = "iNENU 校园网设置";
        sheet.message = Keychain.contains(KEY_USER) ? ("当前已保存账号：" + Keychain.get(KEY_USER)) : "当前尚未保存账号";
        sheet.addAction("修改账号和密码");
        sheet.addDestructiveAction("清空已保存密码");
        sheet.addCancelAction("取消");
        var choice = await sheet.presentSheet();
        if (choice === 0) {
            if (await promptCredentials()) {
                resultText = await doLoginSilent();
            }
        } else if (choice === 1) {
            Keychain.remove(KEY_USER);
            Keychain.remove(KEY_PASS);
            Keychain.remove(KEY_GATEWAY);
            await showAlert("已清空", "已从本机钥匙串删除保存的账号和密码。");
            resultText = "已清空密码";
        }
    } else {
        // 默认行为：绝不弹任何选择框，直接静默检测并登录！
        resultText = await doLoginSilent();
    }

    if (typeof Script !== "undefined") {
        if (typeof Script.setShortcutOutput === "function") {
            Script.setShortcutOutput(resultText);
        }
        Script.complete();
    }
}

// Entry point: Scriptable on iOS vs cscript self-test on Windows
if (typeof WScript !== "undefined") {
    var t = computeSrun(
        "2026000001",
        "Test@Pass#123!",
        "10.0.0.1",
        "4",
        "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef"
    );
    WScript.Echo("JSON=" + t.json);
    WScript.Echo("HMD5=" + t.hmd5);
    WScript.Echo("INFO=" + t.info);
    WScript.Echo("CHKSUM=" + t.chksum);
} else {
    runScriptableMain();
}
