# Compact Menu — Prelude Local Model Runner

The compact view of **Prelude Local Model Runner** provides a streamlined control bar for choosing a local model, toggling quick-access features, launching the model, opening the chat interface, and expanding the full settings panel.

## Main Control Bar

- **Model Selector Dropdown** (`No models found - see Advanced Settings`): Lists the `.gguf` models detected in your configured models folder. If no models are found yet, expand **Advanced Settings**, open **llama.cpp & Folders**, and select your GGUF models folder so they appear here.
- **Web Access (Globe Icon)**: Toggles **Web Access** on or off. When enabled, the model is allowed to search the web while generating replies.
- **Broadcast (Broadcast Tower Icon)**: Toggles **Broadcast** on or off, allowing you to share your running local model over your local Wi-Fi network with other devices on the same network.
- **Open Chat (Chat Bubble Icon)**: Becomes available after you click **Run** and the selected model finishes loading into memory. Clicking it opens `llama-server.exe`'s web chat interface.
  - By default, the chat opens in a dedicated, self-contained window (similar to a Progressive Web App, with no browser toolbars or controls visible). You can change this in settings if you prefer opening the chat in your full web browser instead.
- **Run (`▷ Run`)**: Loads the selected model into memory using your active configuration.

## Expanding Settings

- **Advanced Settings (`⌄ Advanced Settings`)**: Expands the window to reveal all configuration pages, including **llama.cpp & Folders** and **Model Presets**.

## Recommended Workflow

1. Expand **Advanced Settings** and open **llama.cpp & Folders** to choose the folder containing your `.gguf` models.
2. Select a model from the main dropdown menu.
3. Configure your settings or pick a preset under **Model Presets** *before* loading the model.
4. Click **Run** to load the model into memory, then click the **Chat Bubble** icon to open the chat window.

## Using a Local Model as an Agent (OpenAI-Compatible Endpoint)

Once a model is running, `llama-server` exposes an **OpenAI-compatible REST API** (`/v1`), allowing external coding agents and AI clients (such as **opencode**, **Pi**, or any OpenAI-compatible client) to connect directly to your loaded model.

### 1. Prepare Settings Before Clicking Run

1. **Choose a tool-capable model:** Select a `.gguf` model that supports tool calling (for example, Qwen 3 / 3.5, Gemma 4, GLM, gpt-oss, or Ornith) and pick its matching preset under **Model Presets** if available.
2. **Configure chat template and reasoning:** Under **Output & Chat Template**, leave **Use the model's chat template** enabled (Jinja templates are required for structured tool calls). If your model supports reasoning, adjust **Thinking / reasoning** (and optionally **Thinking budget (tokens)**) to control whether and how much the model thinks before acting.
3. **Ensure enough context:** Agent workflows send tool schemas and multi-step history, so check **Context size (tokens)** under **Hardware & Performance** and increase it if needed (enabling **Flash attention** and `q8_0` K/V cache helps reduce memory use at larger context sizes).
4. **Optional — share over LAN:** If the agent runs on another device on your network, enable **Broadcast on this network** (and configure a password and Windows Firewall rule) on the **Broadcast** page.
5. Click **Run** to load the model into memory.

### 2. Connect Your Agent / Client

Enter the following connection details in your OpenAI-compatible client:

| Field | Local PC (`Broadcast` off) | Another Device on Your Network (`Broadcast` on) |
| :--- | :--- | :--- |
| **Base URL / Endpoint** | `http://127.0.0.1:8080/v1` *(adjust if you changed Address or Port in **llama.cpp & Folders**)* | `http://<your-pc-ip>:8080/v1` *(shown in **Broadcast** → **Connect from another device**, with a **Copy API address** button)* |
| **API Key** | Not required locally *(enter any placeholder string if your client requires a non-empty value)* | The **Password** set on the **Broadcast** page *(required when **Require password** is enabled)* |
| **Model Name** | Any name *(for example, `local` — `llama-server` always answers with whichever model is currently loaded)* | Any name *(`llama-server` answers with whichever model is currently loaded)* |

