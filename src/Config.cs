using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace PromptSpark
{
    public class ProviderPreset
    {
        public string Name;
        public string BaseUrl;
        public string DefaultModel;

        public ProviderPreset(string name, string baseUrl, string defaultModel)
        {
            Name = name;
            BaseUrl = baseUrl;
            DefaultModel = defaultModel;
        }

        public override string ToString()
        {
            return Name;
        }
    }

    public class AppConfig
    {
        public string ApiBaseUrl { get; set; }
        public string ApiKey { get; set; }
        public string Model { get; set; }
        public double Temperature { get; set; }
        public int TimeoutSeconds { get; set; }
        public int AutoHideMs { get; set; }
        public bool AutoPaste { get; set; }
        public bool DisableThinking { get; set; }
        public bool TriggerOnCtrlA { get; set; }
        public int DoubleTapMs { get; set; }
        public bool CtrlAOnlyInInputBox { get; set; }
        public bool TriggerOnCopy { get; set; }
        public string ActiveStyle { get; set; }
        public string SystemPrompt { get; set; }
        public bool Enabled { get; set; }

        public const string StyleGeneral = "通用精准优化";
        public const string StyleCoding = "编程 / Agent 专用";
        public const string StyleConcise = "极简精炼";

        public static readonly ProviderPreset[] Presets = new ProviderPreset[]
        {
            new ProviderPreset("DeepSeek (推荐 · 国内直连)", "https://api.deepseek.com/v1", "deepseek-chat"),
            new ProviderPreset("通义千问 DashScope", "https://dashscope.aliyuncs.com/compatible-mode/v1", "qwen-plus"),
            new ProviderPreset("硅基流动 SiliconFlow", "https://api.siliconflow.cn/v1", "deepseek-ai/DeepSeek-V3"),
            new ProviderPreset("火山方舟 豆包 (需填接入点 Model ID)", "https://ark.cn-beijing.volces.com/api/v3", "ep-xxxxxxxx"),
            new ProviderPreset("OpenAI / 兼容中转站", "https://api.openai.com/v1", "gpt-4o-mini"),
            new ProviderPreset("Gemini (OpenAI 兼容接口)", "https://generativelanguage.googleapis.com/v1beta/openai", "gemini-2.5-flash"),
            new ProviderPreset("本地 Ollama (免 Key)", "http://localhost:11434/v1", "qwen2.5:7b"),
            new ProviderPreset("自定义 OpenAI 兼容接口", "", "")
        };

        public static string GetDefaultPrompt(string style)
        {
            if (style == StyleCoding)
            {
                return "你是一位资深软件工程与 AI Coding 提示词专家。请将用户输入的一段口语化开发需求，优化为清晰、可执行、低歧义的编程提示词。\n\n"
                    + "优化原则：\n"
                    + "1. 严格忠实于用户原意，不擅自虚构未提及的技术栈或功能需求。\n"
                    + "2. 合理梳理为：目标背景、具体要求、边界与约束、期望输出（如需要），避免空话套话。\n"
                    + "3. 保留用户提到的所有文件名、函数名、报错信息、代码片段和关键细节。\n"
                    + "4. 直接输出优化后的最终提示词正文，不要输出任何开场白、解释、标题说明或包裹整个回复的多余代码块标记。";
            }
            if (style == StyleConcise)
            {
                return "你是提示词优化专家。请将用户输入的草稿改写为更清晰、直接、紧凑的高质量提示词。\n\n"
                    + "要求：\n"
                    + "1. 保留全部核心意图与关键约束，去除口水话和歧义。\n"
                    + "2. 篇幅精炼克制，不堆砌冗长模板。\n"
                    + "3. 仅直接输出优化后的提示词正文，不要包含任何解释、客套话或前后缀说明。";
            }
            return "你是资深提示词优化专家，擅长将用户的简短想法或指令改写为清晰、明确、可直接交给 AI 助手（尤其是编程与开发助手）高效执行的提示词。\n\n"
                + "优化原则：\n"
                + "1. 忠实保留核心目标、全部原始上下文与细节（如文件名、函数名、报错信息、技术栈），补全隐含的必要约束与边界条件，使表达清晰、无歧义。\n"
                + "2. 聚焦于「要达成什么（WHAT）」，不要替 AI 规定具体怎么做（HOW）。\n"
                + "3. 除非用户明确要求，否则不要主动索要教程、步骤指南或示例代码片段；不要擅自添加用户未提及的具体技术栈或框架。\n"
                + "4. 如果用户输入本身是一个问题，不要直接回答它，而是将其改写为更清晰、具体的提问。\n"
                + "5. 删除废话与冗余信息，补充的功能点要务实克制，总长度控制在 800 字以内。\n"
                + "6. 语言严格一致（最高优先级）：中文输入必须输出自然地道的中文（避免翻译腔），英文输入输出英文；保留原文中出现的技术术语与代码标识。\n"
                + "7. 仅直接输出优化后的提示词正文，不要包含任何开场白、解释说明，也不要在首尾包裹引号或代码块标记。\n\n"
                + "示例 1\n"
                + "输入：帮我做一个展示我家狗的网站\n"
                + "输出：设计并实现一个用于展示我家宠物狗的个人网站。网站需包含照片墙、狗狗简介（品种、年龄、性格特点）、日常动态记录页以及访客联系表单。整体界面应视觉美观、导航清晰，并做好桌面端与移动端的响应式适配。\n\n"
                + "示例 2\n"
                + "输入：为什么这个接口偶尔会超时？帮我排查一下\n"
                + "输出：请排查该接口偶发超时的根本原因。重点分析请求链路中可能存在的阻塞点、慢查询、外部依赖等待、连接池或超时配置问题，定位具体触发条件，并给出可验证的排查结论与针对性修复建议。";
        }

        public static AppConfig CreateDefault()
        {
            return new AppConfig
            {
                ApiBaseUrl = "https://api.deepseek.com/v1",
                ApiKey = "",
                Model = "deepseek-chat",
                Temperature = 0.35,
                TimeoutSeconds = 30,
                AutoHideMs = 4500,
                AutoPaste = true,
                DisableThinking = true,
                TriggerOnCtrlA = true,
                DoubleTapMs = 450,
                CtrlAOnlyInInputBox = false,
                TriggerOnCopy = false,
                ActiveStyle = StyleGeneral,
                SystemPrompt = GetDefaultPrompt(StyleGeneral),
                Enabled = true
            };
        }

        public static string ConfigPath
        {
            get
            {
                string dir = AppDomain.CurrentDomain.BaseDirectory;
                return Path.Combine(dir, "config.json");
            }
        }

        public static AppConfig Load()
        {
            AppConfig cfg = CreateDefault();
            try
            {
                if (!File.Exists(ConfigPath))
                {
                    cfg.Save();
                    return cfg;
                }
                string json = File.ReadAllText(ConfigPath, Encoding.UTF8);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                AppConfig loaded = ser.Deserialize<AppConfig>(json);
                Dictionary<string, object> rawMap = null;
                try { rawMap = ser.Deserialize<Dictionary<string, object>>(json); } catch { }
                if (loaded != null)
                {
                    if (!string.IsNullOrWhiteSpace(loaded.ApiBaseUrl)) cfg.ApiBaseUrl = loaded.ApiBaseUrl.Trim();
                    if (loaded.ApiKey != null) cfg.ApiKey = loaded.ApiKey.Trim();
                    if (!string.IsNullOrWhiteSpace(loaded.Model)) cfg.Model = loaded.Model.Trim();
                    if (loaded.Temperature >= 0 && loaded.Temperature <= 2) cfg.Temperature = loaded.Temperature;
                    if (loaded.TimeoutSeconds >= 5 && loaded.TimeoutSeconds <= 180) cfg.TimeoutSeconds = loaded.TimeoutSeconds;
                    if (loaded.AutoHideMs >= 1500 && loaded.AutoHideMs <= 30000) cfg.AutoHideMs = loaded.AutoHideMs;
                    cfg.AutoPaste = loaded.AutoPaste;
                    if (rawMap == null || rawMap.ContainsKey("DisableThinking")) cfg.DisableThinking = loaded.DisableThinking;
                    if (rawMap == null || rawMap.ContainsKey("TriggerOnCtrlA")) cfg.TriggerOnCtrlA = loaded.TriggerOnCtrlA;
                    if (loaded.DoubleTapMs >= 200 && loaded.DoubleTapMs <= 1000) cfg.DoubleTapMs = loaded.DoubleTapMs;
                    if (rawMap == null || rawMap.ContainsKey("CtrlAOnlyInInputBox")) cfg.CtrlAOnlyInInputBox = loaded.CtrlAOnlyInInputBox;
                    if (rawMap == null || rawMap.ContainsKey("TriggerOnCopy")) cfg.TriggerOnCopy = loaded.TriggerOnCopy;
                    if (!string.IsNullOrWhiteSpace(loaded.ActiveStyle)) cfg.ActiveStyle = loaded.ActiveStyle;
                    if (!string.IsNullOrWhiteSpace(loaded.SystemPrompt)) cfg.SystemPrompt = loaded.SystemPrompt;
                    cfg.Enabled = loaded.Enabled;
                }
            }
            catch
            {
                // Fallback to defaults if config is corrupted
            }
            return cfg;
        }

        public void Save()
        {
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                string raw = ser.Serialize(this);
                string pretty = FormatJson(raw);
                File.WriteAllText(ConfigPath, pretty, new UTF8Encoding(false));
            }
            catch
            {
                // Ignore disk errors gracefully
            }
        }

        private static string FormatJson(string json)
        {
            StringBuilder sb = new StringBuilder();
            bool inString = false;
            bool escaped = false;
            int indent = 0;

            for (int i = 0; i < json.Length; i++)
            {
                char ch = json[i];
                if (escaped)
                {
                    sb.Append(ch);
                    escaped = false;
                    continue;
                }
                if (ch == '\\' && inString)
                {
                    sb.Append(ch);
                    escaped = true;
                    continue;
                }
                if (ch == '"')
                {
                    inString = !inString;
                    sb.Append(ch);
                    continue;
                }
                if (!inString)
                {
                    if (ch == '{' || ch == '[')
                    {
                        sb.Append(ch);
                        sb.AppendLine();
                        indent++;
                        sb.Append(new string(' ', indent * 2));
                    }
                    else if (ch == '}' || ch == ']')
                    {
                        sb.AppendLine();
                        indent--;
                        if (indent < 0) indent = 0;
                        sb.Append(new string(' ', indent * 2));
                        sb.Append(ch);
                    }
                    else if (ch == ',')
                    {
                        sb.Append(ch);
                        sb.AppendLine();
                        sb.Append(new string(' ', indent * 2));
                    }
                    else if (ch == ':')
                    {
                        sb.Append(": ");
                    }
                    else if (!char.IsWhiteSpace(ch))
                    {
                        sb.Append(ch);
                    }
                }
                else
                {
                    sb.Append(ch);
                }
            }
            return sb.ToString();
        }
    }

    public static class AutoStartHelper
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string AppName = "PromptSpark";

        public static bool IsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(AppName);
                    return val != null && !string.IsNullOrWhiteSpace(val.ToString());
                }
            }
            catch
            {
                return false;
            }
        }

        public static void SetEnabled(bool enable)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (key == null) return;
                    if (enable)
                    {
                        string exePath = System.Reflection.Assembly.GetExecutingAssembly().Location;
                        key.SetValue(AppName, "\"" + exePath + "\"");
                    }
                    else
                    {
                        if (key.GetValue(AppName) != null)
                        {
                            key.DeleteValue(AppName, false);
                        }
                    }
                }
            }
            catch
            {
                // Ignore registry errors
            }
        }
    }
}
