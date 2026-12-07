# ✨ PromptSpark

[简体中文](README.md) | **English**

> **Hold `Ctrl` and double-tap `A` to polish your prompt in place, right inside any text box on Windows.**
>
> Under **80 KB** · Only **~6.5 MB** of resident memory · No installation · A lightweight take on WorkBuddy's "✨ little star" experience

---

## Why build this?

When you've just written a rough, conversational request and want to hand it to an AI, do you ever get stuck in this awkward loop?

- You only want to turn plain language into a clear prompt, but you have to open a several-hundred-megabyte app like **WorkBuddy** or **Trae**, paste the text in, click the "little star", and copy the result back into the original chat box.
- Or you open a browser, hunt for some prompt-polishing website, and copy-paste back and forth between windows — which breaks your train of thought and ends up being more work than writing the request itself.
- Or you install a global text-selection tool, only to have it pop up a window every time you select text or copy a sentence while reading a web page. It gets so annoying that you uninstall it.

**PromptSpark does exactly one thing**: it takes the handiest "✨ little star" prompt-polishing capability from WorkBuddy and turns it into an **extremely light, extremely restrained Windows native tool that is available on demand in any application.**

Whether you're using WeChat, Feishu, a web-based AI chat, an IDE chat panel, or Notepad, you never have to switch windows or manually copy and paste — **just write your text and press `Ctrl + AA`, click once, and it is replaced in place.**

---

## Highlights

- **🪶 Extremely lightweight, zero-burden background app**
  A single-file Windows native program that is only **~80 KB**, with only **~6.5 MB** of resident memory in the background (less than a fraction of a single browser tab), 0% CPU when idle. Double-click to run, with no runtime or dependencies to install.
- **🤫 Extremely restrained, never in the way**
  It sits quietly in the system tray. Selecting text on a web page, ordinary `Ctrl + C` copying, `Ctrl + X` cutting, and a single `Ctrl + A` select-all-and-edit **never trigger a popup**. The little bubble only appears next to your mouse when you deliberately hold `Ctrl` and double-tap `A` (**`Ctrl + AA`**). If you don't click it, it disappears after a few seconds; pressing any key hides it instantly.
- **✨ Faithfully reproduces WorkBuddy-grade prompt polishing**
  Built-in, repeatedly refined prompt-rewriting strategy:
  - **Focus on "WHAT" rather than "HOW"**: output clean, actionable instructions directly, without padding or filler;
  - **Strictly faithful to the original intent**: preserve all of your context, file names, error messages, and constraints, and **never invent a tech stack you didn't mention**;
  - **Polish questions, don't answer them**: when the input is a question, make it sharper and more specific instead of answering it for you;
  - **Strict language consistency**: Chinese in, natural idiomatic Chinese out; English in, English out, with no translationese.
- **↩️ In-place replacement, with native `Ctrl + Z` undo**
  The floating button never steals focus from the input box. When polishing finishes, the original text in the input box is replaced in place. Prefer your original wording? Press **`Ctrl + Z`** to undo instantly.

---

## Examples

### Scenario 1: Turn a one-line idea into a clear, actionable requirement

| Before (casual phrasing) | After (`Ctrl + AA` replaces it in place) |
| :--- | :--- |
| Make me a website to show off my dog | Design and build a personal website for showcasing my pet dog. The site should include a photo gallery, a dog profile (breed, age, personality), a daily updates page, and a visitor contact form. The overall UI should be visually polished, navigation should be clear, and the layout should be responsive on both desktop and mobile. |

### Scenario 2: Turn a vague debugging request into a precise question (polish, don't answer)

| Before | After |
| :--- | :--- |
| Why does this API sometimes time out? Help me look into it | Please investigate the root cause of the intermittent timeouts on this API. Focus on potential blocking points in the request path, slow queries, external dependency waits, connection-pool or timeout configuration issues. Identify the specific trigger conditions and provide verifiable investigation conclusions along with targeted fix recommendations. |

---

## Feature overview

- **Works globally in any application**: browsers, IDEs, chat apps, and document editors — no app-specific integration required.
- **Three built-in polishing styles, switchable from the tray menu**:
  - **General precise polishing (default)**: WorkBuddy-style, suitable for everyday conversation and AI assistant tasks;
  - **Coding / Agent-oriented**: organized around goal and context, specific requirements, and boundary constraints, while fully preserving code details and error messages;
  - **Ultra-concise**: removes filler, resolves ambiguity, and keeps responses short for the fastest turnaround;
  - You can also freely edit the prompts in Settings to create your own custom style.
- **Compatible with virtually all LLM APIs**: built-in one-click presets for **DeepSeek, Qwen (DashScope), SiliconFlow, Volcano Ark (Doubao), OpenAI, Gemini, and local Ollama**; any OpenAI-compatible endpoint can be connected directly. Supports a **"Fetch models"** button to retrieve the model list for your account.
- **Fast by default**: includes a **"Disable deep-thinking mode"** switch to avoid slow responses from reasoning models. Everyday polishing typically finishes in about 1–3 seconds.
- **Thoughtful details**: optional launch at login, pause/resume listening, automatic hotkey recovery after sleep/wake, and protection against accidental paste when switching windows (if you switch to another window while polishing is in progress, the result is placed on the clipboard as "optimized & copied" instead of being pasted into the wrong app).

---

## Quick start

### Step 1: Get the program

- **Option A (recommended, ready to use)**: go to the **[Releases](../../releases)** page on the right side of this repository, download the latest `PromptSpark.exe`, put it in a convenient folder (for example `D:\Tools\PromptSpark\`), and double-click to run.
- **Option B (build it yourself, no Visual Studio required)**: clone the repository and run one command from the project root to build a single-file `PromptSpark.exe` using tools that ship with Windows:
  ```powershell
  powershell -ExecutionPolicy Bypass -File .\build.ps1
  ```

> Runtime requirements: Windows 10 / Windows 11 (the runtime is already included with the system; no extra downloads needed).

---

### Step 2: Configure your API Key (one-time setup)

The first time you open `PromptSpark.exe`, the settings window appears automatically (later, you can open it at any time by **double-clicking the tray icon in the lower-right corner**):

1. **Choose a provider preset**: select your preferred platform from the "Provider preset" dropdown (we recommend fast, cost-effective options such as **DeepSeek**, **Qwen**, or **SiliconFlow**, or the free local **Ollama**).
   - If you don't have an API key yet, create one in the provider's developer console (for example, the DeepSeek open platform, Alibaba Cloud Model Studio, or SiliconFlow), then copy the key string starting with `sk-`.
2. **Enter the API Key**: paste it into the "API Key" field (the configuration file `config.json` is stored only in the program's directory on your machine; requests go directly to the API endpoint you specify and **never pass through any third-party relay**).
3. **Choose a model**: the default model works out of the box. You can also click **"Fetch models"** on the right to list the models available to your account. We recommend a fast, non-reasoning model (such as `deepseek-chat`, `gpt-4o-mini`, or `qwen-plus`).
4. **Test and save**: click **"Test connection"** in the lower-left corner. After you see the green message `Connection successful (xxx ms)`, click **"Save settings"** to start using it.

---

### Step 3: Daily use

1. In the chat box of **any application**, type your request in plain language as usual.
2. **Hold `Ctrl` and quickly double-tap `A` (`Ctrl + AA`)** — a small dark bubble labeled **"✨ Polish prompt"** appears next to your mouse.
3. Click the bubble → wait 1–3 seconds → the text in the input box is **automatically replaced in place** with the polished, high-quality prompt.
4. Send it as usual. If you prefer your original wording, press **`Ctrl + Z`** to undo instantly.

> **Tips**
> - To temporarily disable popups, switch polishing styles, enable launch at login, or additionally enable "pop up on `Ctrl + C` copy (polish a selected phrase)", **right-click the tray icon in the lower-right corner**.
> - If you change your mind while polishing is running, click the spinning bubble (or right-click it) to cancel the request at any time.

---

## Privacy and security

- **Direct local connection**: text is sent only when you deliberately click **"✨ Polish prompt"**, and only to the model API configured in your settings. No telemetry or usage data is collected.
- **Configuration isolation**: personal configuration is stored locally in `config.json` (already listed in `.gitignore`). The open-source repository contains only the example file [config.example.json](config.example.json).

---

## License

This project is open-sourced under the [MIT License](LICENSE). Stars, issues, and pull requests are welcome — let's make the experience even smoother together.
