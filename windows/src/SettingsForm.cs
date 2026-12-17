using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace INenuPortable
{
    public class SettingsForm : Form
    {
        private readonly TextBox _txtUsername;
        private readonly TextBox _txtPassword;
        private readonly TextBox _txtSsids;
        private readonly TextBox _txtGateway;
        private readonly ComboBox _cmbInterval;
        private readonly CheckBox _chkSelfHeal;
        private readonly CheckBox _chkMacAuth;
        private readonly CheckBox _chkAutoStart;
        private readonly CheckBox _chkNotify;
        private readonly bool _hasExistingPassword;

        public AppConfig ResultConfig { get; private set; }
        public bool AutoStartRequested { get; private set; }

        public SettingsForm(AppConfig currentConfig, string detectedUsername, Icon appIcon)
        {
            _hasExistingPassword = !string.IsNullOrEmpty(ConfigStore.DecryptPassword(currentConfig.EncryptedPassword));

            Text = "iNENU 校园网自动登录";
            if (appIcon != null) Icon = appIcon;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            AutoScaleMode = AutoScaleMode.Font;
            Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular);
            BackColor = Color.White;
            Padding = new Padding(18);
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;

            var root = new TableLayoutPanel
            {
                ColumnCount = 2,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Fill,
                Padding = new Padding(4)
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 300));

            int row = 0;

            var lblTitle = new Label
            {
                Text = "东北师范大学校园网自动登录小工具",
                Font = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold),
                ForeColor = Color.FromArgb(24, 90, 157),
                AutoSize = true,
                Margin = new Padding(0, 0, 0, 4)
            };
            root.Controls.Add(lblTitle, 0, row);
            root.SetColumnSpan(lblTitle, 2);
            row++;

            var lblSub = new Label
            {
                Text = "连上校园网后自动帮你登录，平时藏在桌面右下角小图标里。",
                ForeColor = Color.FromArgb(100, 110, 120),
                Font = new Font("Microsoft YaHei UI", 8.5f),
                AutoSize = true,
                Margin = new Padding(0, 0, 0, 10)
            };
            root.Controls.Add(lblSub, 0, row);
            root.SetColumnSpan(lblSub, 2);
            row++;

            if (PortablePaths.IsRunningFromTempFolder)
            {
                var lblWarn = new Label
                {
                    Text = "提示：检测到你可能是在压缩包里直接打开的，建议先解压到桌面或 D 盘文件夹再使用。",
                    ForeColor = Color.FromArgb(196, 81, 0),
                    Font = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Bold),
                    MaximumSize = new Size(390, 0),
                    AutoSize = true,
                    Margin = new Padding(0, 0, 0, 10)
                };
                root.Controls.Add(lblWarn, 0, row);
                root.SetColumnSpan(lblWarn, 2);
                row++;
            }

            string initialUser = !string.IsNullOrWhiteSpace(currentConfig.Username)
                ? currentConfig.Username
                : (detectedUsername ?? "");
            _txtUsername = new TextBox
            {
                Text = initialUser,
                Dock = DockStyle.Fill,
                Margin = new Padding(6, 5, 0, 5)
            };
            AddLabeledRow(root, ref row, "学号 / 账号：", _txtUsername);

            _txtPassword = new TextBox
            {
                UseSystemPasswordChar = true,
                Dock = DockStyle.Fill,
                Margin = new Padding(6, 5, 0, 2)
            };
            AddLabeledRow(root, ref row, "密码：", _txtPassword);

            var lblPwdHint = new Label
            {
                Text = _hasExistingPassword
                    ? "已加密保存在本机（不改密码的话留空就行）"
                    : "密码只加密保存在你自己的电脑上，不会上传",
                ForeColor = Color.FromArgb(105, 115, 125),
                Font = new Font("Microsoft YaHei UI", 8.2f),
                AutoSize = true,
                Margin = new Padding(6, 0, 0, 8)
            };
            root.Controls.Add(lblPwdHint, 1, row);
            row++;

            _txtSsids = new TextBox
            {
                Text = string.Join(", ", currentConfig.TargetSsids ?? new List<string> { "iNENU-2G", "iNENU-5G", "iNENU" }),
                Dock = DockStyle.Fill,
                Margin = new Padding(6, 5, 0, 5)
            };
            AddLabeledRow(root, ref row, "校园网名称：", _txtSsids);

            _txtGateway = new TextBox
            {
                Text = currentConfig.Gateway ?? "10.100.100.152",
                Dock = DockStyle.Fill,
                Margin = new Padding(6, 5, 0, 2)
            };
            AddLabeledRow(root, ref row, "登录网址：", _txtGateway);

            var lblGwHint = new Label
            {
                Text = "一般不用改（默认 10.100.100.152）",
                ForeColor = Color.FromArgb(105, 115, 125),
                Font = new Font("Microsoft YaHei UI", 8.2f),
                AutoSize = true,
                Margin = new Padding(6, 0, 0, 8)
            };
            root.Controls.Add(lblGwHint, 1, row);
            row++;

            _cmbInterval = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 170,
                Margin = new Padding(6, 5, 0, 6)
            };
            _cmbInterval.Items.AddRange(new object[]
            {
                "每 30 秒检查一次（推荐）",
                "每 1 分钟检查一次",
                "每 2 分钟检查一次"
            });
            if (currentConfig.CheckIntervalSeconds >= 100) _cmbInterval.SelectedIndex = 2;
            else if (currentConfig.CheckIntervalSeconds >= 50) _cmbInterval.SelectedIndex = 1;
            else _cmbInterval.SelectedIndex = 0;
            AddLabeledRow(root, ref row, "断线检查：", _cmbInterval);

            _chkSelfHeal = new CheckBox
            {
                Text = "连着 Wi-Fi 但完全没网时，自动帮我断开重连一次",
                Checked = currentConfig.EnableSelfHeal,
                AutoSize = true,
                Margin = new Padding(2, 8, 0, 4)
            };
            root.Controls.Add(_chkSelfHeal, 0, row);
            root.SetColumnSpan(_chkSelfHeal, 2);
            row++;

            _chkMacAuth = new CheckBox
            {
                Text = "同时开启校园网「无感知自动登录」",
                Checked = currentConfig.EnableMacAuth,
                AutoSize = true,
                Margin = new Padding(2, 4, 0, 4)
            };
            root.Controls.Add(_chkMacAuth, 0, row);
            root.SetColumnSpan(_chkMacAuth, 2);
            row++;

            _chkAutoStart = new CheckBox
            {
                Text = "开机自动运行（藏在右下角图标里，不弹黑窗）",
                Checked = ConfigStore.IsAutoStartEnabled() || !_hasExistingPassword,
                AutoSize = true,
                Margin = new Padding(2, 4, 0, 4)
            };
            root.Controls.Add(_chkAutoStart, 0, row);
            root.SetColumnSpan(_chkAutoStart, 2);
            row++;

            _chkNotify = new CheckBox
            {
                Text = "自动重连成功或出错时，在右下角提醒我",
                Checked = currentConfig.NotifyOnReconnect,
                AutoSize = true,
                Margin = new Padding(2, 4, 0, 12)
            };
            root.Controls.Add(_chkNotify, 0, row);
            root.SetColumnSpan(_chkNotify, 2);
            row++;

            var btnPanel = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                Dock = DockStyle.Fill,
                AutoSize = true,
                Margin = new Padding(0, 6, 0, 0)
            };

            var btnCancel = new Button
            {
                Text = "取消",
                DialogResult = DialogResult.Cancel,
                AutoSize = true,
                Padding = new Padding(12, 4, 12, 4),
                Margin = new Padding(6, 0, 0, 0)
            };

            var btnSave = new Button
            {
                Text = "保存并开始",
                AutoSize = true,
                Padding = new Padding(16, 4, 16, 4),
                BackColor = Color.FromArgb(24, 118, 210),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Margin = new Padding(6, 0, 0, 0)
            };
            btnSave.FlatAppearance.BorderSize = 0;
            btnSave.Click += OnSaveClick;

            var btnOpenPortal = new Button
            {
                Text = "打开登录网页",
                AutoSize = true,
                Padding = new Padding(10, 4, 10, 4),
                Margin = new Padding(0, 0, 6, 0)
            };
            btnOpenPortal.Click += (s, e) =>
            {
                try
                {
                    string gw = string.IsNullOrWhiteSpace(_txtGateway.Text) ? "10.100.100.152" : _txtGateway.Text.Trim();
                    Process.Start("http://" + gw.Replace("http://", "").Replace("https://", ""));
                }
                catch { }
            };

            btnPanel.Controls.Add(btnCancel);
            btnPanel.Controls.Add(btnSave);
            btnPanel.Controls.Add(btnOpenPortal);

            root.Controls.Add(btnPanel, 0, row);
            root.SetColumnSpan(btnPanel, 2);

            Controls.Add(root);
            AcceptButton = btnSave;
            CancelButton = btnCancel;
        }

        private static void AddLabeledRow(TableLayoutPanel table, ref int row, string labelText, Control control)
        {
            var lbl = new Label
            {
                Text = labelText,
                AutoSize = true,
                Anchor = AnchorStyles.Right | AnchorStyles.Top,
                Padding = new Padding(0, 8, 2, 0)
            };
            table.Controls.Add(lbl, 0, row);
            table.Controls.Add(control, 1, row);
            row++;
        }

        private void OnSaveClick(object sender, EventArgs e)
        {
            string username = _txtUsername.Text.Trim();
            string password = _txtPassword.Text;
            string gateway = _txtGateway.Text.Trim();
            if (string.IsNullOrEmpty(gateway)) gateway = "10.100.100.152";

            if (string.IsNullOrEmpty(username))
            {
                MessageBox.Show(this, "请先填写你的学号或校园网账号。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _txtUsername.Focus();
                return;
            }

            if (string.IsNullOrEmpty(password) && !_hasExistingPassword)
            {
                MessageBox.Show(this, "请先填写校园网密码。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _txtPassword.Focus();
                return;
            }

            List<string> ssids = _txtSsids.Text
                .Split(new[] { ',', '，', ';', '；' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Trim())
                .Where(s => !string.IsNullOrEmpty(s))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (ssids.Count == 0)
            {
                ssids = new List<string> { "iNENU-2G", "iNENU-5G", "iNENU" };
            }

            int interval = 30;
            if (_cmbInterval.SelectedIndex == 1) interval = 60;
            else if (_cmbInterval.SelectedIndex == 2) interval = 120;

            AppConfig existing = ConfigStore.Load();
            string encryptedPwd = !string.IsNullOrEmpty(password)
                ? ConfigStore.EncryptPassword(password)
                : existing.EncryptedPassword;

            ResultConfig = new AppConfig
            {
                Gateway = gateway,
                Username = username,
                EncryptedPassword = encryptedPwd,
                TargetSsids = ssids,
                CheckIntervalSeconds = interval,
                EnableMacAuth = _chkMacAuth.Checked,
                EnableSelfHeal = _chkSelfHeal.Checked,
                NotifyOnReconnect = _chkNotify.Checked
            };

            AutoStartRequested = _chkAutoStart.Checked;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
