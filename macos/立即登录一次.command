#!/bin/zsh
# Trigger one immediate campus login check on macOS

APP_DIR="$HOME/Library/Application Support/iNENUAutoLogin"
clear
if [[ ! -x "$APP_DIR/autologin.sh" ]]; then
    echo "还没配置账号密码，请先运行「点击配置并开启自动登录.command」。"
else
    echo "正在检查并登录校园网..."
    "$APP_DIR/autologin.sh" --force || true
fi
echo ""
read -k 1 "?按任意键关闭窗口..."
echo ""
