#!/bin/zsh
# Interactive macOS setup & background auto-login installer (zero dependencies)

set -e
SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
APP_DIR="$HOME/Library/Application Support/iNENUAutoLogin"
PLIST_PATH="$HOME/Library/LaunchAgents/cn.edu.nenu.autologin.plist"
CONFIG_FILE="$APP_DIR/config.env"

clear
echo "================================================"
echo "     iNENU 校园网自动登录（Mac 绿色版）配置"
echo "================================================"
echo ""

# Read existing username if previously configured
OLD_USER=""
if [[ -f "$CONFIG_FILE" ]]; then
    OLD_USER=$(/usr/bin/sed -n 's/^USERNAME="\([^"]*\)"/\1/p' "$CONFIG_FILE" | /usr/bin/head -n 1 || true)
fi

USERNAME=$(/usr/bin/osascript - "$OLD_USER" <<'EOF' 2>/dev/null || true
on run argv
    set defUser to item 1 of argv
    set r to display dialog "请输入你的校园网学号 / 账号：" default answer defUser with title "iNENU 校园网自动登录" buttons {"取消", "下一步"} default button "下一步"
    return text returned of r
end run
EOF
)

USERNAME=$(print -r -- "$USERNAME" | /usr/bin/tr -d '\r\n' | /usr/bin/sed 's/^ *//;s/ *$//')
if [[ -z "$USERNAME" ]]; then
    echo "已取消配置。"
    exit 0
fi

PASSWORD=$(/usr/bin/osascript <<'EOF' 2>/dev/null || true
set r to display dialog "请输入校园网密码（将加密保存在苹果系统「钥匙串」中，不会存明文）：" default answer "" with hidden answer with title "iNENU 校园网自动登录" buttons {"取消", "保存并开启"} default button "保存并开启"
return text returned of r
EOF
)

if [[ -z "$PASSWORD" ]]; then
    echo "未输入密码，已取消。"
    exit 0
fi

SELF_HEAL_CHOICE=$(/usr/bin/osascript <<'EOF' 2>/dev/null || echo "开启"
set r to display dialog "如果遇到「连着 Wi-Fi 但完全上不了网」的假连情况，是否允许软件自动帮你开关一次 Wi-Fi 重连？" with title "iNENU 校园网自动登录" buttons {"不需要", "开启（推荐）"} default button "开启（推荐）"
return button returned of r
EOF
)

ENABLE_SELF_HEAL="1"
if [[ "$SELF_HEAL_CHOICE" == "不需要" ]]; then
    ENABLE_SELF_HEAL="0"
fi

# Install scripts into ~/Library/Application Support (avoids macOS Desktop/Downloads permission blocks)
mkdir -p "$APP_DIR" "$HOME/Library/LaunchAgents"
cp -f "$SCRIPT_DIR/core/srun_crypto.js" "$APP_DIR/srun_crypto.js"
cp -f "$SCRIPT_DIR/core/autologin.sh" "$APP_DIR/autologin.sh"
chmod +x "$APP_DIR/autologin.sh"

# Save password in macOS Keychain
/usr/bin/security add-generic-password -U -a "$USERNAME" -s "iNENU-AutoLogin" -T /usr/bin/security -w "$PASSWORD" >/dev/null

# Save non-secret config
cat > "$CONFIG_FILE" <<EOF
GATEWAY="10.100.100.152"
USERNAME="$USERNAME"
ENABLE_MAC_AUTH="1"
ENABLE_SELF_HEAL="$ENABLE_SELF_HEAL"
NOTIFY_ON_RECONNECT="1"
EOF
rm -f "$APP_DIR/.paused" "$APP_DIR/.heal_count"

# Create user LaunchAgent (starts at login, triggers on network change + every 60s)
cat > "$PLIST_PATH" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>Label</key>
    <string>cn.edu.nenu.autologin</string>
    <key>ProgramArguments</key>
    <array>
        <string>/bin/zsh</string>
        <string>${APP_DIR}/autologin.sh</string>
    </array>
    <key>RunAtLoad</key>
    <true/>
    <key>StartInterval</key>
    <integer>60</integer>
    <key>WatchPaths</key>
    <array>
        <string>/Library/Preferences/SystemConfiguration/com.apple.airport.preferences.plist</string>
        <string>/Library/Preferences/SystemConfiguration/NetworkInterfaces.plist</string>
        <string>/var/run/resolv.conf</string>
    </array>
    <key>StandardOutPath</key>
    <string>/dev/null</string>
    <key>StandardErrorPath</key>
    <string>/dev/null</string>
</dict>
</plist>
EOF

# Load LaunchAgent cleanly
UID_NUM=$(id -u)
/bin/launchctl bootout "gui/${UID_NUM}" "$PLIST_PATH" 2>/dev/null || /bin/launchctl unload "$PLIST_PATH" 2>/dev/null || true
/bin/launchctl bootstrap "gui/${UID_NUM}" "$PLIST_PATH" 2>/dev/null || /bin/launchctl load -w "$PLIST_PATH" 2>/dev/null || true

echo "配置完成！密码已加密存入系统钥匙串，后台自动登录已开启。"
echo "正在执行一次立即检测..."
echo ""
"$APP_DIR/autologin.sh" --force || true
echo ""
echo "全部完成！你可以直接关闭这个窗口了。"
read -k 1 "?按任意键关闭窗口..."
echo ""
