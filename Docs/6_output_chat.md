# Output & Chat Template

The **Output & Chat Template** page controls reply length, determinism, context overflow behavior, conversation formatting templates, and reasoning/thinking options.

## Output Controls

- **Max reply length (tokens)** (`Default: -1`): Caps the maximum number of tokens generated in a single reply (`-1` = no limit).
- **Seed** (`Default: -1`): Random number generator seed (`-1` = random on every run). Using the same seed with the same prompt and settings reproduces the same output.
  - **When to change it:** Set a fixed integer when benchmarking, debugging prompts, or comparing settings side by side.
- **Ignore end-of-text** (toggle, off by default): Forces the model to continue generating past its normal end-of-sequence stop token.
  - **When to change it:** Leave off for normal chat; only enable for specialized text-continuation testing or benchmarking.
- **Context shift** (toggle, off by default): When the conversation reaches the context limit, automatically drops the oldest text from the context window so generation can continue instead of stopping with an overflow error.
  - **When to change it:** Enable for very long continuous chats where you prefer forgetting older messages over hitting a hard context limit; keep off if preserving the entire conversation history verbatim is important.

## Chat Template & Thinking

- **Use the model's chat template** (toggle, on by default): Uses the **Jinja** chat template embedded inside the model file's metadata. Jinja templates define how structured conversation roles (system, user, assistant, tool calls, and thinking blocks) are rendered into the exact prompt syntax the model was trained on.
  - **When to change it:** Keep enabled for nearly all models; only turn it off if a model ships with a broken or missing embedded template.
- **Thinking / reasoning** (`Default (auto)`): Controls whether reasoning-capable models generate a thinking trace before answering.
- **Thinking budget (tokens)** (`Default: -1`): Maximum number of tokens a reasoning model may spend thinking before producing its final answer (`-1` = unlimited, `0` = no thinking).
  - **When to change it:** Set a finite cap (or `0` to disable thinking) if a reasoning model spends too long overthinking simple questions or consumes too much of your context window.
- **Template name override** (text input): Forces one of `llama.cpp`'s built-in hardcoded chat formats—such as `chatml` (OpenAI's Chat Markup Language using `<|im_start|>`/`<|im_end|>` delimiters) or `llama3` (Meta Llama 3's header/turn format)—instead of the template embedded in the model file. Leave empty to use the model's own template.
  - **When to change it:** Only fill this in if a model file lacks an embedded chat template or formats turns incorrectly with its embedded template.
- **Template options (JSON)** (multi-line text box): Passes extra key-value arguments as a single **JSON** (JavaScript Object Notation) object directly into the model's Jinja chat template—for example, `{"enable_thinking":false}` to toggle reasoning blocks in templates that support that parameter. Built-in presets populate this automatically for models that use it.
  - **When to change it:** Edit this only when a model's documentation specifies custom template variables (such as toggling thinking mode) and you want to override the preset.
