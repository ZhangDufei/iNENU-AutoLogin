// Pure self-contained Srun srun_bx1 crypto module for macOS JXA (JavaScriptCore)
// Zero external dependencies; also self-testable in Windows Script Host (cscript).
(function () {
    "use strict";

    var CUSTOM_ALPHA = "LVoJPiCN2R8G90yg+hmFHuacZ1OWMnrsSTXkYpUq/3dlbfKwv6xztjI7DeBE45QA";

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

    // --- MD5 (RFC 1321) ---
    function add32(x, y) {
        return (x + y) | 0;
    }
    function rol32(x, n) {
        return (x << n) | (x >>> (32 - n));
    }
    function md5cmn(q, a, b, x, s, t) {
        return add32(rol32(add32(add32(a, q), add32(x, t)), s), b);
    }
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
        var inner = md5Bytes(ipad.concat(msg));
        return bytesToHex(md5Bytes(opad.concat(inner)));
    }

    // --- SHA-1 (FIPS 180-4) ---
    function sha1Hex(str) {
        var bytes = toUtf8Bytes(str);
        var len = bytes.length;
        var bitLen = len * 8;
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
            h0 = (h0 + a) | 0;
            h1 = (h1 + b) | 0;
            h2 = (h2 + c) | 0;
            h3 = (h3 + d) | 0;
            h4 = (h4 + e) | 0;
        }

        var hs = [h0, h1, h2, h3, h4];
        var out = [];
        for (var q = 0; q < 5; q++) {
            out.push((hs[q] >>> 24) & 0xFF, (hs[q] >>> 16) & 0xFF, (hs[q] >>> 8) & 0xFF, hs[q] & 0xFF);
        }
        return bytesToHex(out);
    }

    // --- Srun xencode + custom Base64 ---
    function s(a, b) {
        var c = a.length;
        var v = [];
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
        var v = s(str, true);
        var k = s(key, false);
        while (k.length < 4) k.push(0);
        var n = v.length - 1;
        var z = v[n], y = v[0];
        var c = 0x86014019 | 0x183639A0;
        var q = Math.floor(6 + 52 / (n + 1));
        var d = 0, e, p, m;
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
        var imax = len - (len % 3);
        var out = [];
        var b10, i;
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
        return {
            json: json,
            hmd5: hmd5,
            info: info,
            chksum: chksum
        };
    }

    // Entry point for macOS JXA (osascript -l JavaScript)
    if (typeof ObjC !== "undefined") {
        ObjC["import"]("Foundation");
        var env = $.NSProcessInfo.processInfo.environment;
        var getEnv = function (name) {
            var val = env.objectForKey(name);
            return val ? ObjC.unwrap(val) : "";
        };
        var res = computeSrun(
            getEnv("SRUN_USER"),
            getEnv("SRUN_PASS"),
            getEnv("SRUN_IP"),
            getEnv("SRUN_ACID") || "4",
            getEnv("SRUN_TOKEN")
        );
        // Print key=value lines to stdout
        var lines = [
            "HMD5_ENC=" + encodeURIComponent("{MD5}" + res.hmd5),
            "INFO_ENC=" + encodeURIComponent(res.info),
            "CHKSUM=" + res.chksum,
            "USER_ENC=" + encodeURIComponent(getEnv("SRUN_USER"))
        ].join("\n");
        var nsStr = $.NSString.stringWithString(lines + "\n");
        $.NSFileHandle.fileHandleWithStandardOutput.writeData(nsStr.dataUsingEncoding($.NSUTF8StringEncoding));
    } else if (typeof WScript !== "undefined") {
        // Entry point for Windows cscript.exe self-test verification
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
    }
})();
