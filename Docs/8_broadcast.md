# Broadcast

The **Broadcast** page lets you share the running model with other devices on the same local network—such as another laptop running **opencode**, **Pi**, any other OpenAI-compatible client, or a web browser—without installing Prelude on those devices.

## Network & Authentication Settings

- **Broadcast on this network** (toggle, off by default): Makes `llama-server` listen on all network adapters instead of only this PC (`localhost`). Applies when the model starts (a running model is restarted automatically).
  - **When to change it:** Keep **off** unless you actively need another device on your LAN to connect.
- **Require password** (toggle, on by default): Requires connecting devices to supply the password as an API key (`Authorization: Bearer` header in API clients, or API key in the chat web UI). Strongly recommended—without it, anyone on the same network can use your model.
- **Password** (text input + **Generate** button): Password passed to `llama-server` as its API key (at least 4 characters, no spaces—e.g., `1234` for a quick test). Saved encrypted for your Windows account. Click **Generate** to create a password automatically.

## Windows Firewall

Windows blocks incoming connections by default on networks configured as **Public** (recommended on shared Wi-Fi).

- **Status Indicator**: Displays whether a firewall rule is currently configured (e.g., `No firewall rule yet - on a Public network other devices will be blocked until you add it.`).
- **Allow through firewall**: Creates a single narrow Windows Defender Firewall rule permitting only `llama-server`, only on the configured port, and only from devices on the same local subnet—so your network profile can stay set to **Public**. Requires one administrator prompt, and clears any rules Windows previously created for `llama-server` (since a Windows-generated "block" rule would otherwise override it).
  - **Practical Tip:** Click **Allow through firewall** *before* enabling Broadcast for the first time so Windows does not pop up its own firewall prompt. If Windows does prompt you, click **Allow through firewall** again afterward to clear Windows' default rules and re-apply Prelude's rule. Re-add the rule if you later change the server port or `llama.cpp` folder.
- **Remove firewall rule**: Removes Prelude's firewall rule.
- **Windows Firewall settings**: Opens Windows Firewall settings.

## Connect from Another Device

Displays the current broadcast status (e.g., `Broadcast is off. Turn it on, then run a model.`) along with ready-to-use connection details for your PC's local network address (for example, `192.168.0.172 (Wi-Fi)`):

- **Browser Chat UI**: `http://<local-ip>:<port>` (e.g., `http://192.168.0.172:8080`). Enter the configured password as the API key in the chat page's Settings.
- **OpenAI-Compatible Apps (`opencode`, `Pi`, etc.)**:
  - **What are `opencode`, `Pi`, and OpenAI-compatible APIs?** **OpenCode** and **Pi** are open-source terminal AI coding agents that can connect to local model servers exposing the **OpenAI-compatible REST API** standard (`/v1` endpoints such as `/v1/chat/completions`).
  - **Base URL**: `http://<local-ip>:<port>/v1` (e.g., `http://192.168.0.172:8080/v1`)
  - **API key**: The password configured above
  - **Model**: Any name (`llama-server` responds using whichever model is currently loaded)
- **Copy API address**: Copies the OpenAI-compatible Base URL to the clipboard.
- **Copy password**: Copies the configured password to the clipboard.
- **Refresh addresses**: Refreshes detected local network IP addresses.

## Security & Troubleshooting Notes

- **Plain HTTP (Unencrypted Traffic):** Broadcast traffic runs over unencrypted **HTTP** (not HTTPS/TLS). On a shared Wi-Fi network, someone with packet-capture tools on the same network could potentially view prompts, replies, or the password. Keep **Broadcast on this network** turned off when not in use, and avoid broadcasting sensitive data on untrusted networks.
- **Wi-Fi Client Isolation:** Many public, hotel, campus, or guest Wi-Fi routers enable **client isolation** (also called AP isolation), which blocks devices on the same Wi-Fi network from communicating directly with one another. If another device still cannot connect after adding the firewall rule, client isolation on the Wi-Fi access point is the likely cause.
