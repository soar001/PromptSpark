using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace PromptSpark
{
    public static class LlmClient
    {
        private static readonly HttpClient SharedClient = CreateHttpClient();

        private static HttpClient CreateHttpClient()
        {
            try
            {
                ServicePointManager.SecurityProtocol =
                    SecurityProtocolType.Tls12 | (SecurityProtocolType)3072 | SecurityProtocolType.Tls11;
            }
            catch
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            }

            HttpClient client = new HttpClient();
            client.Timeout = TimeSpan.FromMinutes(3);
            return client;
        }

        public static string BuildEndpoint(string baseUrl)
        {
            string url = (baseUrl ?? "").Trim().TrimEnd('/');
            if (string.IsNullOrEmpty(url))
            {
                throw new InvalidOperationException("请先在设置中填写 API 地址");
            }
            if (url.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
            {
                return url;
            }
            return url + "/chat/completions";
        }

        public static string BuildModelsEndpoint(string baseUrl)
        {
            string url = (baseUrl ?? "").Trim().TrimEnd('/');
            if (string.IsNullOrEmpty(url)) return "";
            if (url.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
            {
                url = url.Substring(0, url.Length - "/chat/completions".Length);
            }
            if (url.EndsWith("/models", StringComparison.OrdinalIgnoreCase))
            {
                return url;
            }
            return url + "/models";
        }

        public static async Task<List<string>> FetchModelsAsync(string baseUrl, string apiKey, CancellationToken token)
        {
            List<string> list = new List<string>();
            string endpoint = BuildModelsEndpoint(baseUrl);
            if (string.IsNullOrEmpty(endpoint)) return list;

            using (CancellationTokenSource timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                timeoutCts.CancelAfter(TimeSpan.FromSeconds(8));
                using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, endpoint))
                {
                    if (!string.IsNullOrWhiteSpace(apiKey))
                    {
                        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());
                    }
                    using (HttpResponseMessage resp = await SharedClient.SendAsync(req, timeoutCts.Token).ConfigureAwait(false))
                    {
                        if (!resp.IsSuccessStatusCode) return list;
                        string body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                        JavaScriptSerializer ser = new JavaScriptSerializer();
                        Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(body);
                        if (root != null && root.ContainsKey("data"))
                        {
                            System.Collections.IList items = root["data"] as System.Collections.IList;
                            if (items != null)
                            {
                                foreach (object item in items)
                                {
                                    System.Collections.IDictionary dict = item as System.Collections.IDictionary;
                                    if (dict != null && dict.Contains("id") && dict["id"] != null)
                                    {
                                        string id = dict["id"].ToString();
                                        if (!string.IsNullOrWhiteSpace(id) && !list.Contains(id))
                                        {
                                            list.Add(id);
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
            return list;
        }

        public static async Task<string> OptimizePromptAsync(AppConfig config, string rawText, CancellationToken externalToken)
        {
            if (config == null) throw new ArgumentNullException("config");
            string endpoint = BuildEndpoint(config.ApiBaseUrl);

            if (string.IsNullOrWhiteSpace(config.Model))
            {
                throw new InvalidOperationException("请先在设置中填写模型名称");
            }

            bool isLocal = endpoint.IndexOf("localhost", StringComparison.OrdinalIgnoreCase) >= 0
                || endpoint.IndexOf("127.0.0.1", StringComparison.OrdinalIgnoreCase) >= 0;
            if (!isLocal && string.IsNullOrWhiteSpace(config.ApiKey))
            {
                throw new InvalidOperationException("请先在设置中填写 API Key");
            }

            bool retryWithoutThinking = false;
            try
            {
                return await SendOptimizeRequestAsync(config, endpoint, rawText, config.DisableThinking, externalToken).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex)
            {
                // If an upstream provider rejects the optional "thinking" parameter with 400, retry cleanly without it
                if (config.DisableThinking
                    && ex.Message != null
                    && ex.Message.IndexOf("(400)", StringComparison.Ordinal) >= 0
                    && ex.Message.IndexOf("thinking", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    retryWithoutThinking = true;
                }
                else
                {
                    throw;
                }
            }

            if (retryWithoutThinking)
            {
                return await SendOptimizeRequestAsync(config, endpoint, rawText, false, externalToken).ConfigureAwait(false);
            }
            return "";
        }

        private static async Task<string> SendOptimizeRequestAsync(
            AppConfig config,
            string endpoint,
            string rawText,
            bool disableThinking,
            CancellationToken externalToken)
        {
            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["model"] = config.Model.Trim();
            payload["temperature"] = config.Temperature;
            payload["stream"] = false;
            if (disableThinking)
            {
                Dictionary<string, object> thinking = new Dictionary<string, object>();
                thinking["type"] = "disabled";
                payload["thinking"] = thinking;
            }

            List<Dictionary<string, string>> messages = new List<Dictionary<string, string>>();
            Dictionary<string, string> sysMsg = new Dictionary<string, string>();
            sysMsg["role"] = "system";
            sysMsg["content"] = string.IsNullOrWhiteSpace(config.SystemPrompt)
                ? AppConfig.GetDefaultPrompt(AppConfig.StyleGeneral)
                : config.SystemPrompt;
            messages.Add(sysMsg);

            Dictionary<string, string> usrMsg = new Dictionary<string, string>();
            usrMsg["role"] = "user";
            usrMsg["content"] = rawText;
            messages.Add(usrMsg);

            payload["messages"] = messages;

            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = int.MaxValue;
            string jsonBody = ser.Serialize(payload);

            using (CancellationTokenSource timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(externalToken))
            {
                int sec = config.TimeoutSeconds > 0 ? config.TimeoutSeconds : 30;
                timeoutCts.CancelAfter(TimeSpan.FromSeconds(sec));

                using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, endpoint))
                {
                    req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
                    if (!string.IsNullOrWhiteSpace(config.ApiKey))
                    {
                        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.ApiKey.Trim());
                    }

                    HttpResponseMessage resp;
                    try
                    {
                        resp = await SharedClient.SendAsync(req, timeoutCts.Token).ConfigureAwait(false);
                    }
                    catch (TaskCanceledException)
                    {
                        if (externalToken.IsCancellationRequested)
                        {
                            throw new OperationCanceledException();
                        }
                        throw new TimeoutException(string.Format("请求超时（超过 {0} 秒）", sec));
                    }

                    using (resp)
                    {
                        string respBody = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                        if (!resp.IsSuccessStatusCode)
                        {
                            string errMsg = TryExtractErrorMessage(ser, respBody);
                            throw new InvalidOperationException(string.Format("API 错误 ({0}): {1}", (int)resp.StatusCode, errMsg));
                        }

                        string result = ExtractAssistantContent(ser, respBody);
                        if (string.IsNullOrWhiteSpace(result))
                        {
                            throw new InvalidOperationException("模型返回内容为空");
                        }
                        return result.Trim();
                    }
                }
            }
        }

        private static string TryExtractErrorMessage(JavaScriptSerializer ser, string body)
        {
            try
            {
                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(body);
                if (root != null && root.ContainsKey("error"))
                {
                    System.Collections.IDictionary errObj = root["error"] as System.Collections.IDictionary;
                    if (errObj != null && errObj.Contains("message") && errObj["message"] != null)
                    {
                        return errObj["message"].ToString();
                    }
                    if (root["error"] != null)
                    {
                        return root["error"].ToString();
                    }
                }
            }
            catch { }

            if (string.IsNullOrWhiteSpace(body)) return "未知响应错误";
            return body.Length > 120 ? body.Substring(0, 120) + "..." : body;
        }

        private static string ExtractAssistantContent(JavaScriptSerializer ser, string body)
        {
            Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(body);
            if (root == null || !root.ContainsKey("choices"))
            {
                throw new InvalidOperationException("响应格式不符合 OpenAI 规范");
            }

            System.Collections.IList choices = root["choices"] as System.Collections.IList;
            if (choices == null || choices.Count == 0)
            {
                throw new InvalidOperationException("模型未返回候选结果");
            }

            System.Collections.IDictionary first = choices[0] as System.Collections.IDictionary;
            if (first == null) return "";

            if (first.Contains("message"))
            {
                System.Collections.IDictionary msg = first["message"] as System.Collections.IDictionary;
                if (msg != null && msg.Contains("content") && msg["content"] != null)
                {
                    return msg["content"].ToString();
                }
            }
            if (first.Contains("text") && first["text"] != null)
            {
                return first["text"].ToString();
            }
            return "";
        }
    }
}
