#!/bin/zsh
# iNENU Campus Auto-Login Daemon Core for macOS (Zero external dependencies)
# - Stores password in macOS Keychain (never plaintext)
# - Direct connection to campus gateway (bypasses system proxy)
# - Safe conservative Wi-Fi reconnect on confirmed blackhole
# - Anti-lockout pause on wrong password / arrears / captcha

set -u

APP_DIR="$HOME/Library/Application Support/iNENUAutoLogin"
CONFIG_FILE="$APP_DIR/config.env"
LOG_FILE="$APP_DIR/运行记录.txt"
PAUSE_FILE="$APP_DIR/.paused"
LOCK_DIR="$APP_DIR/.lock"
HEAL_TIME_FILE="$APP_DIR/.last_heal"
HEAL_COUNT_FILE="$APP_DIR/.heal_count"
LAST_LOGIN_FILE="$APP_DIR/.last_login"
SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
CRYPTO_JS="$SCRIPT_DIR/srun_crypto.js"

FORCE=0
if [[ "${1:-}" == "--force" ]]; then
    FORCE=1
    rm -f "$PAUSE_FILE" "$HEAL_COUNT_FILE"
fi

mkdir -p "$APP_DIR"

log_msg() {
    local level="$1"
    local msg="$2"
    # Trim log if > 128 KB
    if [[ -f "$LOG_FILE" ]]; then
        local sz
        sz=$(stat -f%z "$LOG_FILE" 2>/dev/null || echo 0)
        if (( sz > 131072 )); then
            mv -f "$LOG_FILE" "$APP_DIR/运行记录_旧.txt" 2>/dev/null || true
        fi
    fi
    print -r -- "[$(date '+%Y-%m-%d %H:%M:%S')] [$level] $msg" >> "$LOG_FILE"
}

notify_user() {
    local title="$1"
    local body="$2"
    if [[ "${NOTIFY_ON_RECONNECT:-1}" == "1" ]]; then
        /usr/bin/osascript - "$title" "$body" <<'EOF' >/dev/null 2>&1 || true
on run argv
    display notification (item 2 of argv) with title (item 1 of argv)
end run
EOF
    fi
}

# Atomic single-instance lock with 90s stale protection
if ! mkdir "$LOCK_DIR" 2>/dev/null; then
    local_mtime=$(stat -f%m "$LOCK_DIR" 2>/dev/null || echo 0)
    now_ts=$(date +%s)
    if (( now_ts - local_mtime > 90 )); then
        rmdir "$LOCK_DIR" 2>/dev/null || rm -rf "$LOCK_DIR" 2>/dev/null || true
        mkdir "$LOCK_DIR" 2>/dev/null || exit 0
    else
        exit 0
    fi
fi
trap 'rmdir "$LOCK_DIR" 2>/dev/null || true' EXIT

if [[ ! -f "$CONFIG_FILE" ]]; then
    exit 0
fi

# Load non-secret config safely
GATEWAY="10.100.100.152"
USERNAME=""
ENABLE_MAC_AUTH="1"
ENABLE_SELF_HEAL="1"
NOTIFY_ON_RECONNECT="1"
source "$CONFIG_FILE"

if [[ -z "$USERNAME" ]]; then
    exit 0
fi

if [[ "$FORCE" -eq 0 && -f "$PAUSE_FILE" ]]; then
    exit 0
fi

PASSWORD=$(/usr/bin/security find-generic-password -a "$USERNAME" -s "iNENU-AutoLogin" -w 2>/dev/null || true)
if [[ -z "$PASSWORD" ]]; then
    exit 0
fi

curl_direct() {
    /usr/bin/curl -sS --noproxy '*' --connect-timeout 2 --max-time 4 "$@" 2>/dev/null
}

json_field() {
    local raw="$1"
    local key="$2"
    print -r -- "$raw" | /usr/bin/sed -n "s/.*\"${key}\"[[:space:]]*:[[:space:]]*\"\([^\"]*\)\".*/\1/p" | /usr/bin/head -n 1
}

check_online() {
    local ts
    ts=$(date +%s)000
    curl_direct "http://${GATEWAY}/cgi-bin/rad_user_info?callback=cb&_=${ts}"
}

is_internet_working() {
    local code body
    body=$(/usr/bin/curl -sS --noproxy '*' --connect-timeout 2 --max-time 3 "http://www.msftconnecttest.com/connecttest.txt" 2>/dev/null || true)
    if [[ "$body" == *"Microsoft Connect Test"* ]]; then
        return 0
    fi
    code=$(/usr/bin/curl -s -o /dev/null -w "%{http_code}" --noproxy '*' --connect-timeout 2 --max-time 3 "http://connect.rom.miui.com/generate_204" 2>/dev/null || echo "000")
    if [[ "$code" == "204" ]]; then
        return 0
    fi
    return 1
}

detect_wifi_dev() {
    /usr/sbin/networksetup -listallhardwareports 2>/dev/null | /usr/bin/awk '/Wi-Fi|AirPort/{getline; print $2; exit}'
}

detect_acid() {
    local loc body acid
    loc=$(/usr/bin/curl -sI --noproxy '*' --connect-timeout 2 --max-time 3 "http://www.msftconnecttest.com/connecttest.txt" 2>/dev/null | /usr/bin/grep -i '^Location:' | /usr/bin/head -n 1 || true)
    acid=$(print -r -- "$loc" | /usr/bin/sed -n 's/.*ac_id=\([0-9][0-9]*\).*/\1/p' | /usr/bin/head -n 1)
    if [[ -n "$acid" ]]; then
        print -r -- "$acid"
        return
    fi
    body=$(curl_direct "http://${GATEWAY}/" || true)
    acid=$(print -r -- "$body" | /usr/bin/sed -n 's/.*ac_id=\([0-9][0-9]*\).*/\1/p' | /usr/bin/head -n 1)
    if [[ -n "$acid" ]]; then
        print -r -- "$acid"
        return
    fi
    print -r -- "4"
}

translate_error() {
    case "$1" in
        E2531) echo "学号不存在，请检查是不是填错了" ;;
        E2532) echo "登录太频繁了，稍后会自动重试" ;;
        E2533) echo "密码输错次数太多，请 5 分钟后核对密码再试" ;;
        E2553) echo "账号或密码不对，请重新运行配置修改密码" ;;
        E2606) echo "校园网账号已被禁用" ;;
        E2616) echo "校园网欠费啦，充值后即可自动登录" ;;
        E2620) echo "同时在线的设备数量满了，请先下线一台设备" ;;
        vcode_error) echo "校园网要求输入验证码，请打开 http://${GATEWAY} 手动登录一次" ;;
        account_locked) echo "账号暂时被锁定，请稍后去网页查看" ;;
        *) echo "登录未成功（${1}），请打开 http://${GATEWAY} 检查一下" ;;
    esac
}

is_fatal_error() {
    case "$1" in
        E2531|E2533|E2553|E2606|E2607|E2611|E2614|E2616|vcode_error|account_locked|user_must_modify_password)
            return 0 ;;
        *)
            return 1 ;;
    esac
}

# Step 1: Check gateway online status directly
INFO_RESP=$(check_online || true)

if [[ -z "$INFO_RESP" || "$INFO_RESP" != *"cb("* ]]; then
    # Gateway unreachable: check if we are on campus subnet (10.x.x.x) and experiencing a blackhole
    if [[ "$ENABLE_SELF_HEAL" != "1" ]]; then
        exit 0
    fi

    WIFI_DEV=$(detect_wifi_dev)
    if [[ -z "$WIFI_DEV" ]]; then
        exit 0
    fi

    WIFI_IP=$(/usr/sbin/ipconfig getifaddr "$WIFI_DEV" 2>/dev/null || true)
    if [[ "$WIFI_IP" != 10.* ]]; then
        # Not on campus IP range (e.g. home Wi-Fi or phone hotspot) -> stay silent
        exit 0
    fi

    # Confirm 3 consecutive gateway failures (~12s extra)
    for _ in 2 3; do
        sleep 6
        RETRY_RESP=$(check_online || true)
        if [[ -n "$RETRY_RESP" && "$RETRY_RESP" == *"cb("* ]]; then
            INFO_RESP="$RETRY_RESP"
            break
        fi
    done

    if [[ -z "$INFO_RESP" || "$INFO_RESP" != *"cb("* ]]; then
        # Double-check real internet before ever touching Wi-Fi
        if is_internet_working; then
            exit 0
        fi

        HEAL_COUNT=$(cat "$HEAL_COUNT_FILE" 2>/dev/null || echo 0)
        LAST_HEAL=$(cat "$HEAL_TIME_FILE" 2>/dev/null || echo 0)
        NOW_TS=$(date +%s)

        if [[ "$FORCE" -eq 0 ]] && (( HEAL_COUNT >= 2 || NOW_TS - LAST_HEAL < 300 )); then
            exit 0
        fi

        echo "$NOW_TS" > "$HEAL_TIME_FILE"
        echo "$((HEAL_COUNT + 1))" > "$HEAL_COUNT_FILE"

        log_msg "提醒" "检测到连着校园网($WIFI_IP)但完全没网，自动关闭并重开 Wi-Fi($WIFI_DEV)"
        notify_user "已自动重连校园网" "检测到连着 Wi-Fi 但上不了网，正在自动帮你断开重连。"

        /usr/sbin/networksetup -setairportpower "$WIFI_DEV" off >/dev/null 2>&1 || true
        sleep 2
        /usr/sbin/networksetup -setairportpower "$WIFI_DEV" on >/dev/null 2>&1 || true
        sleep 5
        INFO_RESP=$(check_online || true)
        if [[ -z "$INFO_RESP" || "$INFO_RESP" != *"cb("* ]]; then
            exit 0
        fi
    fi
fi

# Gateway is reachable -> clear self-heal consecutive counter
rm -f "$HEAL_COUNT_FILE"

CUR_ERR=$(json_field "$INFO_RESP" "error")
if [[ "$CUR_ERR" == "ok" ]]; then
    if [[ "$FORCE" -eq 1 ]]; then
        log_msg "记录" "手动检查：当前已联网"
        echo "当前校园网已在线，无需重复登录。"
    fi
    exit 0
fi

# Respect Srun 10s rate limit with 15s cooldown
NOW_TS=$(date +%s)
LAST_LOGIN=$(cat "$LAST_LOGIN_FILE" 2>/dev/null || echo 0)
if [[ "$FORCE" -eq 0 ]] && (( NOW_TS - LAST_LOGIN < 15 )); then
    exit 0
fi
echo "$NOW_TS" > "$LAST_LOGIN_FILE"

# Step 2: Detect ac_id & request challenge token
AC_ID=$(detect_acid)
TS="${NOW_TS}000"
CHALLENGE_RESP=$(curl_direct "http://${GATEWAY}/cgi-bin/get_challenge?callback=cb&username=${USERNAME}&ip=&_=${TS}" || true)
TOKEN=$(json_field "$CHALLENGE_RESP" "challenge")
CLIENT_IP=$(json_field "$CHALLENGE_RESP" "client_ip")
if [[ -z "$CLIENT_IP" ]]; then
    CLIENT_IP=$(json_field "$CHALLENGE_RESP" "online_ip")
fi

if [[ -z "$TOKEN" ]]; then
    log_msg "提醒" "获取登录令牌失败，稍后重试"
    exit 1
fi

# Step 3: Check CAPTCHA (never bypass CAPTCHA; notify user instead)
CAP_RESP=$(curl_direct "http://${GATEWAY}/v2/srun_portal_captcha_image_info?user_name=${USERNAME}&ip=${CLIENT_IP}" || true)
if [[ "$CAP_RESP" == *'"code":0'* && "$CAP_RESP" == *'"data":"1"'* ]]; then
    MSG="校园网要求输入图片验证码，请打开 http://${GATEWAY} 手动登录一次。"
    echo "captcha" > "$PAUSE_FILE"
    log_msg "提醒" "$MSG"
    notify_user "需要手动处理一下" "$MSG"
    [[ "$FORCE" -eq 1 ]] && echo "$MSG"
    exit 1
fi

# Step 4: Compute Srun srun_bx1 parameters via built-in macOS JXA (env vars stay out of ps aux)
CRYPTO_OUT=$(SRUN_USER="$USERNAME" SRUN_PASS="$PASSWORD" SRUN_IP="$CLIENT_IP" SRUN_ACID="$AC_ID" SRUN_TOKEN="$TOKEN" \
    /usr/bin/osascript -l JavaScript "$CRYPTO_JS" 2>/dev/null || true)

HMD5_ENC=$(print -r -- "$CRYPTO_OUT" | /usr/bin/sed -n 's/^HMD5_ENC=//p' | /usr/bin/head -n 1)
INFO_ENC=$(print -r -- "$CRYPTO_OUT" | /usr/bin/sed -n 's/^INFO_ENC=//p' | /usr/bin/head -n 1)
CHKSUM=$(print -r -- "$CRYPTO_OUT" | /usr/bin/sed -n 's/^CHKSUM=//p' | /usr/bin/head -n 1)
USER_ENC=$(print -r -- "$CRYPTO_OUT" | /usr/bin/sed -n 's/^USER_ENC=//p' | /usr/bin/head -n 1)

if [[ -z "$CHKSUM" || -z "$INFO_ENC" ]]; then
    log_msg "异常" "本机加密计算失败"
    exit 1
fi

# Step 5: Submit login request
LOGIN_URL="http://${GATEWAY}/cgi-bin/srun_portal?callback=cb&action=login&username=${USER_ENC}&password=${HMD5_ENC}&os=Mac+OS&name=Macintosh&double_stack=1&chksum=${CHKSUM}&info=${INFO_ENC}&ac_id=${AC_ID}&ip=${CLIENT_IP}&n=200&type=1&_=${TS}"
LOGIN_RESP=$(curl_direct "$LOGIN_URL" || true)

if [[ "$LOGIN_RESP" == *'"mfa_token"'* ]]; then
    MSG="校园网要求二次验证，请打开 http://${GATEWAY} 手动完成登录。"
    echo "mfa" > "$PAUSE_FILE"
    log_msg "提醒" "$MSG"
    notify_user "需要手动处理一下" "$MSG"
    [[ "$FORCE" -eq 1 ]] && echo "$MSG"
    exit 1
fi

RESP_ERR=$(json_field "$LOGIN_RESP" "error")
RESP_RES=$(json_field "$LOGIN_RESP" "res")
RESP_SUC=$(json_field "$LOGIN_RESP" "suc_msg")

if [[ "$RESP_ERR" == "ok" || "$RESP_RES" == "ok" || "$RESP_SUC" == "login_ok" ]]; then
    sleep 1
    POST_INFO=$(check_online || true)
    USER_MAC=$(json_field "$POST_INFO" "user_mac")
    if [[ "$ENABLE_MAC_AUTH" == "1" ]]; then
        curl_direct "http://${GATEWAY}/cgi-bin/bind_mac_auth?callback=cb&ip=${CLIENT_IP}&enable_macauth=${USER_MAC}&_=${TS}" >/dev/null || true
    fi
    log_msg "记录" "校园网自动登录成功 (IP=${CLIENT_IP})"
    notify_user "校园网已自动连上" "已完成校园网自动登录，可以正常上网了。"
    [[ "$FORCE" -eq 1 ]] && echo "校园网登录成功！"
    exit 0
fi

# Extract error code
ECODE=$(json_field "$LOGIN_RESP" "ecode")
if [[ -z "$ECODE" || "$ECODE" == "0" ]]; then
    ECODE=$(print -r -- "$LOGIN_RESP" | /usr/bin/grep -oE 'E[0-9]{4}' | /usr/bin/head -n 1 || true)
fi
if [[ -z "$ECODE" ]]; then
    ECODE="${RESP_ERR:-unknown}"
fi

HUMAN_MSG=$(translate_error "$ECODE")
log_msg "提醒" "登录未成功 [$ECODE]：$HUMAN_MSG"

if is_fatal_error "$ECODE"; then
    echo "$ECODE" > "$PAUSE_FILE"
    notify_user "校园网自动登录已暂停" "$HUMAN_MSG"
fi

[[ "$FORCE" -eq 1 ]] && echo "$HUMAN_MSG"
exit 1
