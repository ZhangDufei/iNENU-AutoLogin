#!/bin/zsh
# Cleanly uninstall macOS LaunchAgent, scripts, and Keychain password

APP_DIR="$HOME/Library/Application Support/iNENUAutoLogin"
PLIST_PATH="$HOME/Library/LaunchAgents/cn.edu.nenu.autologin.plist"
UID_NUM=$(id -u)

clear
echo "正在停止后台自动登录并清理密码..."
/bin/launchctl bootout "gui/${UID_NUM}" "$PLIST_PATH" 2>/dev/null || /bin/launchctl unload "$PLIST_PATH" 2>/dev/null || true
rm -f "$PLIST_PATH"
/usr/bin/security delete-generic-password -s "iNENU-AutoLogin" >/dev/null 2>&1 || true
rm -rf "$APP_DIR"

echo ""
echo "已彻底卸载！后台任务与钥匙串密码均已清除，现在可以直接删掉本文件夹。"
echo ""
read -k 1 "?按任意键关闭窗口..."
echo ""
