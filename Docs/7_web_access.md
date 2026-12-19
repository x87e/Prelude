# Web Access

The **Web Access** page enables tool-calling models (such as Qwen 3 / 3.5, Gemma 4, GLM, gpt-oss, and Ornith) to search the web and read web pages while answering. You can also toggle Web Access from the globe button beside the model list in the top bar.

## Web Access Settings

- **Web Access** (toggle, off by default): Grants the model web search and page-reading tools. Changes apply when the model starts (if a model is already running, it is restarted automatically).
- **Search provider** (`DuckDuckGo (no key needed)`): Selects the search backend used for web queries:
  - **DuckDuckGo**: Privacy-focused search engine that works out of the box with no account or API key, though heavy automated usage can hit rate limits.
  - **Brave Search API**: Official REST search API backed by Brave's independent web index, offering higher reliability for frequent searches (free tier available at `brave.com/search/api`).
  - **SearXNG**: Open-source, self-hosted metasearch engine that aggregates results from multiple search engines locally or on your own server without third-party rate limits or tracking.
  - **When to change it:** Start with DuckDuckGo for occasional lookups; switch to Brave Search API or a self-hosted SearXNG instance if you perform frequent searches or encounter rate limiting.
- **Brave Search API key** (text input): API key used only when **Brave** is selected as the search provider. Saved encrypted for your Windows account.
- **SearXNG address** (text input): Base URL of your SearXNG instance when **SearXNG** is selected (for example, `http://127.0.0.1:8888`). Your SearXNG instance must have JSON output enabled (in SearXNG's `settings.yml`, include `json` under `search: formats:`).
- **Results per search** (`5`): Number of search results returned to the model per query. More results provide broader coverage but consume more of the model's context window.
  - **When to change it:** Lower to `3` if you use a small context size; raise slightly if research queries need wider source coverage.
- **Page text limit (characters)** (`8000`): Maximum amount of text returned when the model fetches and reads a page (`8000` characters is roughly `2000` tokens).
  - **When to change it:** Reduce on smaller context windows to avoid crowding out conversation history; raise only when reading long documentation pages with a large context window.
- **Allow pages on my network** (toggle, off by default): Permits the model to fetch addresses on this PC (`localhost`/`127.0.0.1`) or your local network (such as a router, NAS, or intranet services).
  - **When to change it:** Keep **off** for safety—allowing an AI model to fetch internal network URLs exposes local services to untrusted web prompts (similar to server-side request forgery / SSRF). Only enable temporarily if you intentionally want the model to read a trusted local page.

## Try It (No Model Needed)

- **Query Input** (`llama.cpp latest release`) + **Test search**: Lets you test your configured search provider and preview the raw search output directly in the box below without loading a model.

## How It Works (MCP Integration)

When a model starts with Web Access enabled, `llama-server` launches `PreludeWebRunner.exe` in a windowless tool mode using `llama.cpp`'s **Model Context Protocol (MCP)** tool-server support (`--mcp-servers-config`). MCP is an open standard that lets LLM runtimes connect to external tool servers and expose structured functions—here, `web_search` and `web_fetch_page`—directly to the model, with tool calls shown in the chat page.

- **Requirement:** Requires a recent `llama.cpp` build that supports `--mcp-servers-config`. If your installed build is too old, Prelude notifies you when starting the model so you can use **Check for updates** to fetch a newer build.
