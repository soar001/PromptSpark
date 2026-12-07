using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace PromptSpark
{
    public class SettingsForm : Form
    {
        private readonly AppConfig _config;
        private readonly Action _onSaved;

        private ComboBox _cbPreset;
        private TextBox _txtBaseUrl;
        private TextBox _txtApiKey;
        private Button _btnToggleKey;
        private ComboBox _cbModel;
        private Button _btnFetchModels;
        private NumericUpDown _numTemp;
        private NumericUpDown _numTimeout;
        private NumericUpDown _numAutoHide;
        private CheckBox _chkAutoPaste;
        private CheckBox _chkDisableThinking;
        private CheckBox _chkTriggerCtrlA;
        private CheckBox _chkCtrlAOnlyInput;
        private CheckBox _chkTriggerCopy;
        private CheckBox _chkAutoStart;
        private ComboBox _cbStyle;
        private TextBox _txtPrompt;
        private Button _btnResetPrompt;
        private Button _btnTest;
        private Label _lblStatus;
        private Button _btnSave;
        private Button _btnCancel;

        public SettingsForm(AppConfig config, Action onSaved)
        {
            _config = config;
            _onSaved = onSaved;
            InitializeUi();
            LoadFromConfig();
        }

        private void InitializeUi()
        {
            this.Text = "PromptSpark 设置";
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.StartPosition = FormStartPosition.CenterScreen;
            this.Font = new Font("Microsoft YaHei UI", 9f);
            this.BackColor = Color.FromArgb(248, 249, 252);
            this.AutoScaleMode = AutoScaleMode.Dpi;
            this.ClientSize = new Size(560, 673);

            int labelX = 20;
            int inputX = 128;
            int inputW = 408;
            int y = 18;
            int rowH = 34;

            // Preset
            AddLabel("服务商预设", labelX, y + 4);
            _cbPreset = new ComboBox();
            _cbPreset.DropDownStyle = ComboBoxStyle.DropDownList;
            _cbPreset.Location = new Point(inputX, y);
            _cbPreset.Size = new Size(inputW, 26);
            foreach (ProviderPreset p in AppConfig.Presets)
            {
                _cbPreset.Items.Add(p);
            }
            _cbPreset.SelectedIndexChanged += OnPresetChanged;
            this.Controls.Add(_cbPreset);
            y += rowH;

            // Base URL
            AddLabel("API 地址", labelX, y + 4);
            _txtBaseUrl = new TextBox();
            _txtBaseUrl.Location = new Point(inputX, y);
            _txtBaseUrl.Size = new Size(inputW, 25);
            this.Controls.Add(_txtBaseUrl);
            y += rowH;

            // API Key
            AddLabel("API Key", labelX, y + 4);
            _txtApiKey = new TextBox();
            _txtApiKey.Location = new Point(inputX, y);
            _txtApiKey.Size = new Size(inputW - 66, 25);
            _txtApiKey.UseSystemPasswordChar = true;
            this.Controls.Add(_txtApiKey);

            _btnToggleKey = new Button();
            _btnToggleKey.Text = "显示";
            _btnToggleKey.Location = new Point(inputX + inputW - 60, y - 1);
            _btnToggleKey.Size = new Size(60, 27);
            _btnToggleKey.Click += delegate
            {
                _txtApiKey.UseSystemPasswordChar = !_txtApiKey.UseSystemPasswordChar;
                _btnToggleKey.Text = _txtApiKey.UseSystemPasswordChar ? "显示" : "隐藏";
            };
            this.Controls.Add(_btnToggleKey);
            y += rowH;

            // Model (editable ComboBox + Fetch Models button)
            AddLabel("模型名称", labelX, y + 4);
            _cbModel = new ComboBox();
            _cbModel.DropDownStyle = ComboBoxStyle.DropDown;
            _cbModel.Location = new Point(inputX, y);
            _cbModel.Size = new Size(inputW - 86, 25);
            this.Controls.Add(_cbModel);

            _btnFetchModels = new Button();
            _btnFetchModels.Text = "拉取模型";
            _btnFetchModels.Location = new Point(inputX + inputW - 80, y - 1);
            _btnFetchModels.Size = new Size(80, 27);
            _btnFetchModels.Click += OnFetchModelsClicked;
            this.Controls.Add(_btnFetchModels);
            y += rowH + 2;

            // Numeric options row
            AddLabel("温度 / 超时", labelX, y + 4);
            _numTemp = new NumericUpDown();
            _numTemp.DecimalPlaces = 2;
            _numTemp.Increment = 0.05M;
            _numTemp.Minimum = 0;
            _numTemp.Maximum = 2;
            _numTemp.Location = new Point(inputX, y);
            _numTemp.Size = new Size(70, 25);
            this.Controls.Add(_numTemp);

            Label lblSec = new Label();
            lblSec.Text = "超时(秒):";
            lblSec.AutoSize = true;
            lblSec.Location = new Point(inputX + 86, y + 4);
            this.Controls.Add(lblSec);

            _numTimeout = new NumericUpDown();
            _numTimeout.Minimum = 5;
            _numTimeout.Maximum = 120;
            _numTimeout.Location = new Point(inputX + 150, y);
            _numTimeout.Size = new Size(64, 25);
            this.Controls.Add(_numTimeout);

            Label lblHide = new Label();
            lblHide.Text = "气泡停留(秒):";
            lblHide.AutoSize = true;
            lblHide.Location = new Point(inputX + 230, y + 4);
            this.Controls.Add(lblHide);

            _numAutoHide = new NumericUpDown();
            _numAutoHide.DecimalPlaces = 1;
            _numAutoHide.Increment = 0.5M;
            _numAutoHide.Minimum = 1.5M;
            _numAutoHide.Maximum = 20M;
            _numAutoHide.Location = new Point(inputX + 322, y);
            _numAutoHide.Size = new Size(86, 25);
            this.Controls.Add(_numAutoHide);
            y += rowH + 2;

            // Trigger modes
            AddLabel("触发方式", labelX, y + 3);
            _chkTriggerCtrlA = new CheckBox();
            _chkTriggerCtrlA.Text = "Ctrl+AA 连按两次弹出（推荐 · 零误触）";
            _chkTriggerCtrlA.AutoSize = true;
            _chkTriggerCtrlA.Location = new Point(inputX, y);
            _chkTriggerCtrlA.CheckedChanged += delegate
            {
                if (_chkCtrlAOnlyInput != null)
                {
                    _chkCtrlAOnlyInput.Enabled = _chkTriggerCtrlA.Checked;
                }
            };
            this.Controls.Add(_chkTriggerCtrlA);

            _chkTriggerCopy = new CheckBox();
            _chkTriggerCopy.Text = "Ctrl+C 复制弹出";
            _chkTriggerCopy.AutoSize = true;
            _chkTriggerCopy.Location = new Point(inputX + 258, y);
            this.Controls.Add(_chkTriggerCopy);
            y += 28;

            _chkCtrlAOnlyInput = new CheckBox();
            _chkCtrlAOnlyInput.Text = "仅在输入框内触发 Ctrl+AA（可选限制，默认不限以兼容自绘软件）";
            _chkCtrlAOnlyInput.AutoSize = true;
            _chkCtrlAOnlyInput.Location = new Point(inputX + 18, y);
            this.Controls.Add(_chkCtrlAOnlyInput);
            y += 28;

            // Checkboxes
            _chkAutoPaste = new CheckBox();
            _chkAutoPaste.Text = "优化后自动 Ctrl+V 替换当前输入框内容（支持 Ctrl+Z 撤销）";
            _chkAutoPaste.AutoSize = true;
            _chkAutoPaste.Location = new Point(inputX, y);
            this.Controls.Add(_chkAutoPaste);
            y += 28;

            _chkDisableThinking = new CheckBox();
            _chkDisableThinking.Text = "关闭深度思考模式（显著提速，适合提示词优化）";
            _chkDisableThinking.AutoSize = true;
            _chkDisableThinking.Location = new Point(inputX, y);
            this.Controls.Add(_chkDisableThinking);
            y += 28;

            _chkAutoStart = new CheckBox();
            _chkAutoStart.Text = "开机自动启动（常驻系统托盘）";
            _chkAutoStart.AutoSize = true;
            _chkAutoStart.Location = new Point(inputX, y);
            this.Controls.Add(_chkAutoStart);
            y += 32;

            // Style + Prompt
            AddLabel("优化风格", labelX, y + 4);
            _cbStyle = new ComboBox();
            _cbStyle.DropDownStyle = ComboBoxStyle.DropDownList;
            _cbStyle.Location = new Point(inputX, y);
            _cbStyle.Size = new Size(210, 26);
            _cbStyle.Items.Add(AppConfig.StyleGeneral);
            _cbStyle.Items.Add(AppConfig.StyleCoding);
            _cbStyle.Items.Add(AppConfig.StyleConcise);
            _cbStyle.SelectedIndexChanged += delegate
            {
                string style = _cbStyle.SelectedItem as string;
                if (!string.IsNullOrEmpty(style))
                {
                    _txtPrompt.Text = AppConfig.GetDefaultPrompt(style);
                }
            };
            this.Controls.Add(_cbStyle);

            _btnResetPrompt = new Button();
            _btnResetPrompt.Text = "恢复此风格默认提示词";
            _btnResetPrompt.Location = new Point(inputX + 224, y - 1);
            _btnResetPrompt.Size = new Size(184, 27);
            _btnResetPrompt.Click += delegate
            {
                string style = (_cbStyle.SelectedItem as string) ?? AppConfig.StyleGeneral;
                _txtPrompt.Text = AppConfig.GetDefaultPrompt(style);
            };
            this.Controls.Add(_btnResetPrompt);
            y += rowH;

            AddLabel("系统提示词", labelX, y + 4);
            _txtPrompt = new TextBox();
            _txtPrompt.Multiline = true;
            _txtPrompt.ScrollBars = ScrollBars.Vertical;
            _txtPrompt.Location = new Point(inputX, y);
            _txtPrompt.Size = new Size(inputW, 185);
            this.Controls.Add(_txtPrompt);
            y += 198;

            // Status line
            _lblStatus = new Label();
            _lblStatus.AutoSize = false;
            _lblStatus.Location = new Point(labelX, y);
            _lblStatus.Size = new Size(516, 26);
            _lblStatus.ForeColor = Color.FromArgb(80, 90, 110);
            _lblStatus.Text = "提示：在输入框按住 Ctrl 连敲两下 A（Ctrl+AA），鼠标旁即会弹出「优化提示词」按钮。";
            this.Controls.Add(_lblStatus);
            y += 32;

            // Action buttons
            _btnTest = new Button();
            _btnTest.Text = "测试连接";
            _btnTest.Location = new Point(labelX, y);
            _btnTest.Size = new Size(100, 32);
            _btnTest.Click += OnTestClicked;
            this.Controls.Add(_btnTest);

            _btnCancel = new Button();
            _btnCancel.Text = "取消";
            _btnCancel.Location = new Point(350, y);
            _btnCancel.Size = new Size(88, 32);
            _btnCancel.Click += delegate { this.Close(); };
            this.Controls.Add(_btnCancel);

            _btnSave = new Button();
            _btnSave.Text = "保存设置";
            _btnSave.BackColor = Color.FromArgb(46, 108, 246);
            _btnSave.ForeColor = Color.White;
            _btnSave.FlatStyle = FlatStyle.Flat;
            _btnSave.FlatAppearance.BorderSize = 0;
            _btnSave.Location = new Point(448, y);
            _btnSave.Size = new Size(88, 32);
            _btnSave.Click += OnSaveClicked;
            this.Controls.Add(_btnSave);

            this.AcceptButton = _btnSave;
            this.CancelButton = _btnCancel;
        }

        private void AddLabel(string text, int x, int y)
        {
            Label lbl = new Label();
            lbl.Text = text;
            lbl.AutoSize = true;
            lbl.Location = new Point(x, y);
            lbl.ForeColor = Color.FromArgb(40, 44, 56);
            this.Controls.Add(lbl);
        }

        private void LoadFromConfig()
        {
            _txtBaseUrl.Text = _config.ApiBaseUrl ?? "";
            _txtApiKey.Text = _config.ApiKey ?? "";
            _cbModel.Text = _config.Model ?? "";
            _numTemp.Value = (decimal)Math.Max(0, Math.Min(2, _config.Temperature));
            _numTimeout.Value = Math.Max(5, Math.Min(120, _config.TimeoutSeconds));
            _numAutoHide.Value = (decimal)Math.Max(1.5, Math.Min(20.0, _config.AutoHideMs / 1000.0));
            _chkAutoPaste.Checked = _config.AutoPaste;
            _chkDisableThinking.Checked = _config.DisableThinking;
            _chkTriggerCtrlA.Checked = _config.TriggerOnCtrlA;
            _chkCtrlAOnlyInput.Checked = _config.CtrlAOnlyInInputBox;
            _chkCtrlAOnlyInput.Enabled = _config.TriggerOnCtrlA;
            _chkTriggerCopy.Checked = _config.TriggerOnCopy;
            _chkAutoStart.Checked = AutoStartHelper.IsEnabled();

            int presetIdx = AppConfig.Presets.Length - 1;
            for (int i = 0; i < AppConfig.Presets.Length; i++)
            {
                if (!string.IsNullOrEmpty(AppConfig.Presets[i].BaseUrl)
                    && string.Equals(AppConfig.Presets[i].BaseUrl.TrimEnd('/'), (_config.ApiBaseUrl ?? "").TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
                {
                    presetIdx = i;
                    break;
                }
            }
            _cbPreset.SelectedIndexChanged -= OnPresetChanged;
            _cbPreset.SelectedIndex = presetIdx;
            _cbPreset.SelectedIndexChanged += OnPresetChanged;

            int styleIdx = _cbStyle.Items.IndexOf(_config.ActiveStyle);
            if (styleIdx < 0) styleIdx = 0;
            // Preserve custom prompt text when loading
            string savedPrompt = _config.SystemPrompt;
            _cbStyle.SelectedIndex = styleIdx;
            if (!string.IsNullOrWhiteSpace(savedPrompt))
            {
                _txtPrompt.Text = savedPrompt;
            }
        }

        private void OnPresetChanged(object sender, EventArgs e)
        {
            ProviderPreset p = _cbPreset.SelectedItem as ProviderPreset;
            if (p != null && !string.IsNullOrEmpty(p.BaseUrl))
            {
                _txtBaseUrl.Text = p.BaseUrl;
                _cbModel.Text = p.DefaultModel;
            }
        }

        private async void OnFetchModelsClicked(object sender, EventArgs e)
        {
            _btnFetchModels.Enabled = false;
            _lblStatus.ForeColor = Color.FromArgb(46, 108, 246);
            _lblStatus.Text = "正在从 API 拉取可用模型列表...";
            try
            {
                string current = _cbModel.Text;
                System.Collections.Generic.List<string> models = await LlmClient.FetchModelsAsync(
                    _txtBaseUrl.Text.Trim(),
                    _txtApiKey.Text.Trim(),
                    CancellationToken.None);

                if (models.Count == 0)
                {
                    _lblStatus.ForeColor = Color.FromArgb(200, 100, 30);
                    _lblStatus.Text = "未获取到模型列表，请检查服务是否启动或手动输入模型名。";
                }
                else
                {
                    _cbModel.Items.Clear();
                    foreach (string m in models)
                    {
                        _cbModel.Items.Add(m);
                    }
                    _cbModel.Text = string.IsNullOrWhiteSpace(current) ? models[0] : current;
                    _lblStatus.ForeColor = Color.FromArgb(24, 140, 82);
                    _lblStatus.Text = string.Format("成功获取 {0} 个模型，点击下拉框即可选择。", models.Count);
                    _cbModel.DroppedDown = true;
                }
            }
            catch (Exception ex)
            {
                _lblStatus.ForeColor = Color.FromArgb(200, 50, 60);
                _lblStatus.Text = "拉取模型失败：" + ex.Message;
            }
            finally
            {
                _btnFetchModels.Enabled = true;
            }
        }

        private AppConfig CollectTempConfig()
        {
            return new AppConfig
            {
                ApiBaseUrl = _txtBaseUrl.Text.Trim(),
                ApiKey = _txtApiKey.Text.Trim(),
                Model = _cbModel.Text.Trim(),
                Temperature = (double)_numTemp.Value,
                TimeoutSeconds = (int)_numTimeout.Value,
                AutoHideMs = (int)Math.Round((double)_numAutoHide.Value * 1000),
                AutoPaste = _chkAutoPaste.Checked,
                DisableThinking = _chkDisableThinking.Checked,
                TriggerOnCtrlA = _chkTriggerCtrlA.Checked,
                DoubleTapMs = _config.DoubleTapMs,
                CtrlAOnlyInInputBox = _chkCtrlAOnlyInput.Checked,
                TriggerOnCopy = _chkTriggerCopy.Checked,
                ActiveStyle = (_cbStyle.SelectedItem as string) ?? AppConfig.StyleGeneral,
                SystemPrompt = _txtPrompt.Text.Trim(),
                Enabled = _config.Enabled
            };
        }

        private async void OnTestClicked(object sender, EventArgs e)
        {
            AppConfig testCfg = CollectTempConfig();
            _btnTest.Enabled = false;
            _lblStatus.ForeColor = Color.FromArgb(46, 108, 246);
            _lblStatus.Text = "正在测试 API 连接，请稍候...";

            Stopwatch sw = Stopwatch.StartNew();
            try
            {
                string output = await LlmClient.OptimizePromptAsync(testCfg, "帮我写个周报", CancellationToken.None);
                sw.Stop();
                string preview = output.Replace("\r", " ").Replace("\n", " ");
                if (preview.Length > 42) preview = preview.Substring(0, 42) + "...";
                _lblStatus.ForeColor = Color.FromArgb(24, 140, 82);
                _lblStatus.Text = string.Format("连接成功 ({0} ms)：{1}", sw.ElapsedMilliseconds, preview);
            }
            catch (Exception ex)
            {
                sw.Stop();
                _lblStatus.ForeColor = Color.FromArgb(200, 50, 60);
                _lblStatus.Text = "连接失败：" + ex.Message;
            }
            finally
            {
                _btnTest.Enabled = true;
            }
        }

        private void OnSaveClicked(object sender, EventArgs e)
        {
            AppConfig updated = CollectTempConfig();
            _config.ApiBaseUrl = updated.ApiBaseUrl;
            _config.ApiKey = updated.ApiKey;
            _config.Model = updated.Model;
            _config.Temperature = updated.Temperature;
            _config.TimeoutSeconds = updated.TimeoutSeconds;
            _config.AutoHideMs = updated.AutoHideMs;
            _config.AutoPaste = updated.AutoPaste;
            _config.DisableThinking = updated.DisableThinking;
            _config.TriggerOnCtrlA = updated.TriggerOnCtrlA;
            _config.CtrlAOnlyInInputBox = updated.CtrlAOnlyInInputBox;
            _config.TriggerOnCopy = updated.TriggerOnCopy;
            _config.ActiveStyle = updated.ActiveStyle;
            _config.SystemPrompt = string.IsNullOrWhiteSpace(updated.SystemPrompt)
                ? AppConfig.GetDefaultPrompt(updated.ActiveStyle)
                : updated.SystemPrompt;

            _config.Save();
            AutoStartHelper.SetEnabled(_chkAutoStart.Checked);

            if (_onSaved != null) _onSaved();
            this.Close();
        }
    }
}
