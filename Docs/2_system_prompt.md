# System Prompt

The **System Prompt** page lets you define default instructions that guide the model's behavior in every conversation.

## Controls

- **System Prompt Text Area**: Multi-line input box for entering persistent instructions (for example: `'You are a concise, friendly coding assistant.'`). Leave it empty if you do not want a default system prompt.

## How It Integrates with `llama-server`

- **What is `llama-server`?** `llama-server` is the built-in local HTTP server included with `llama.cpp` that hosts both an API and a browser-based chat web UI.
- **Browser Settings Caching:** The text entered here becomes the default system message for `llama-server`'s chat page. Because that web UI stores its own preferences in your browser (using client-side browser storage such as `localStorage`), editing the system prompt here after you have already opened the chat page will not automatically overwrite the cached setting.
- **Practical Tip:** Whenever you update your system prompt after previously using `llama-server`'s chat page, open the chat page's **Settings** and choose **Reset to default** so it picks up the new default prompt.
