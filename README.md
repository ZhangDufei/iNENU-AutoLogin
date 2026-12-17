# iNENU 校园网自动登录（Windows / macOS / iPhone）

面向东北师范大学校园网（`iNENU-2G` / `iNENU-5G` / `iNENU`，深澜网关 `10.100.100.152`）的轻量级、免安装、全本机加密自动登录工具，支持 **Windows**、**macOS** 与 **iPhone**。

> **隐私与安全原则**
> - 账号密码**只保存在你自己的设备本地**，分别使用系统原生加密存储（Windows DPAPI / macOS 钥匙串 / iOS Keychain），绝不上传到任何第三方服务器。
> - **不修改**电脑的系统网卡设置、代理配置、DNS 或防火墙；不安装系统级后台服务，卸载即删干净。
> - **不绕过验证码**：若校园网触发图片验证码或二次验证，程序会暂停并提醒手动在网页登录一次。
> - **防锁号保护**：遇到密码错误、欠费或设备数超限时自动暂停重试。

---

## 直接下载使用（推荐非技术同学）

在 `releases/` 目录（或 GitHub Releases）按你的设备下载对应压缩包：

| 平台 | 下载包 | 特点 |
| --- | --- | --- |
| **Windows 10 / 11** | `releases/iNENU校园网自动登录-Windows绿色版.zip` | 67 KB 单文件绿色版，无需装 Python，自带托盘图标、断网假连自动重连 |
| **macOS（M 系列 / Intel）** | `releases/iNENU校园网自动登录-Mac绿色版.zip` | 零依赖（无需装 Python / Xcode），使用苹果钥匙串加密 + 后台静默自动登录 |
| **iPhone（iOS）** | `releases/iNENU校园网自动登录-iPhone脚本包.zip` | 配合苹果自带「快捷指令自动化」+ App Store 免费 App「Scriptable」，连上 Wi-Fi 自动后台登录 |

---

## 各平台 3 步快速上手

### 1. Windows（Win10 / Win11）
1. 下载 `iNENU校园网自动登录-Windows绿色版.zip` 并**先解压**到任意文件夹（如桌面或 D 盘，不要直接在压缩包里双击）。
2. 双击 `iNENU校园网自动登录.exe`。
3. 首次打开会弹出设置窗口：填写学号与校园网密码，点击 **保存并开始** 即可。程序平时安静藏在右下角任务栏小图标里（绿=已联网、蓝=登录中、灰=非校园网待机、红=需要查看）。

### 2. macOS（MacBook / iMac / Mac mini）
1. 下载 `iNENU校园网自动登录-Mac绿色版.zip` 并双击解压。
2. **首次打开**：右键点击 `点击配置并开启自动登录.command` → 选择 **打开**（因为没有付费苹果开发者签名，首次需要右键确认一次）。
3. 在弹出的系统输入框里填入学号和密码，完成后自动加密存入「钥匙串」并开启后台静默守护。
   - 想手动触发一次登录：双击 `立即登录一次.command`
   - 不想用了彻底卸载：双击 `卸载并清除密码.command`（会清除后台任务与钥匙串密码）

### 3. iPhone（iOS）
1. 打开 iPhone **设置 → 无线局域网**，点 `iNENU-2G` 和 `iNENU-5G` 右侧的 `ⓘ`，把 **「私有无线局域网地址」改为「固定」或「关闭」**（让校园网自带的无感知登录稳定生效）。
2. 在 App Store 免费下载 **Scriptable**，将 `iphone/iNENU-AutoLogin.js` 的内容新建为名为 `iNENU-AutoLogin` 的脚本；在 Scriptable 里点一次运行，按弹窗输入学号和密码（自动加密存进 iPhone Keychain；之后再运行不会再弹选择框）。
3. 打开 iPhone 自带的 **快捷指令 → 自动化 → 新建个人自动化**：
   - 触发条件：**无线局域网 → 选择 `iNENU-2G`、`iNENU-5G`、`iNENU` → 加入网络时**
   - 执行方式：选 **「立即运行」**（关闭「运行时通知」）
   - 操作：添加 **Scriptable → 运行脚本 → 选择 `iNENU-AutoLogin`**
   - **关键设置**：点开「运行脚本」操作右侧的展开箭头，**务必关闭「在 App 中运行（Run In App）」和「运行时显示」**，这样连上 Wi-Fi 时会在后台静默登录，不会跳转到 Scriptable 界面。

---

## 常见问题

- **开着代理软件（Clash / FlClash / Surge / v2ray 等）能自动登录吗？**
  可以。Windows 和 macOS 版均强制直连 `10.100.100.152`（绕过系统代理）。
- **连着 Wi-Fi 但完全上不了网（假连接）怎么办？**
  Windows 和 macOS 版在连续 3 次确认「校园网登录页不通 + 外网也不通」后，会自动帮你断开重连一次 Wi-Fi（有 5 分钟冷却且最多连试 2 次，不会误断正常网络）。
- **会影响游戏串流（Moonlight / Sunshine / Apollo / Parsec）吗？**
  不会。在线状态下不会触发 Wi-Fi 扫频，也不会频繁刷新图标，且可以调大检查间隔（1 分钟 / 2 分钟）。

---

## 从源码自行构建

- **Windows**：在 Windows PowerShell 运行 `windows/build-windows.ps1`（仅需系统自带 .NET Framework 4.x `csc.exe`）。
- **macOS 打包**：运行 `macos/build-macos.ps1`（自动保持 LF 换行与 Unix `+x` 权限打包）。
- **iPhone 打包**：运行 `iphone/build-iphone.ps1`。

## License

[MIT](LICENSE)
