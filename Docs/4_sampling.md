# Sampling

The **Sampling** page controls how the model chooses each next token: lower values make responses more focused and predictable, while higher values make them more varied and creative.

## Core Sampling Controls

- **Temperature** (`Default: 0.8`): Scales randomness before token selection (`0` = greedy decoding, always choosing the single most likely token; usual range `0.6 - 1.0`).
  - **When to change it:** Lower toward `0.0–0.4` for coding, math, or strict factual extraction; raise toward `0.8–1.0+` for brainstorming or creative writing.
- **Top-K** (`Default: 40`): Restricts candidate selection to the `K` most likely tokens (`0` = off; usual range `20 - 40`).
- **Top-P** (`Default: 0.95`): Nucleus sampling—keeps the smallest set of top tokens whose cumulative probability reaches `P` (`1.0` = off; usual range `0.9 - 0.95`).
- **Min-P** (`Default: 0.05`): Relative probability cutoff that drops tokens less than `P ×` as likely as the top token (`0` = off; usual range `0 - 0.05`). Unlike Top-P, Min-P adapts to how confident the model is on each step, pruning low-probability noise while preserving viable alternatives when multiple words fit.
  - **When to change it:** Keeping `Min-P` around `0.02–0.05` often lets you raise Temperature slightly for richer prose without introducing nonsensical words.

## More Sampling Options (typical-P, XTC, Mirostat, dynamic temperature)

Expandable section (`^ More sampling options (typical-P, XTC, Mirostat, dynamic temperature)`) with advanced sampling algorithms supported by `llama.cpp`:

- **Typical-P** (`Default: 1`): Enables **locally typical sampling** (`1.0` = off), which filters tokens by how close their information content (surprisal) is to the distribution's expected entropy—discarding tokens that are either overly predictable or overly erratic.
  - **When to change it:** Leave at `1` (off) for general use; try `0.9–0.95` if long-form prose feels robotic or repetitive.
- **Top-n-sigma** (`Default: -1`): Statistical logit filter (`-1` = off) that keeps only tokens within `n` standard deviations of the top token's score.
  - **When to change it:** Useful as an alternative dynamic cutoff to Top-K/Top-P when experimenting with higher temperatures; leave at `-1` unless specifically tuning creative sampling.
- **XTC probability** (`Default: 0`): Probability that **XTC (Exclude Top Choices)** triggers on a given step (`0` = off). XTC intentionally removes the most obvious candidate tokens to break cliché phrasing and predictable word patterns.
  - **When to change it:** Keep at `0` for factual, technical, or coding work; try a small value (such as `0.1–0.5`) only for creative writing or roleplay when outputs feel overly formulaic.
- **XTC threshold** (`Default: 0.1`): Minimum token probability required for a word to count as "obvious" and become eligible for exclusion when XTC triggers.
- **Mirostat** (`Default (off)`): Adaptive sampling algorithm that dynamically adjusts the candidate token pool to maintain a target perplexity/"surprise" level. When enabled, it replaces Top-K, Top-P, and Typical-P.
  - **When to change it:** Leave off for most modern models (where Temperature + Min-P perform reliably); enable if you want steady coherence and variety across very long continuous text generation.
- **Mirostat learning rate** (`Default: 0.1`): Controls how quickly Mirostat adjusts its cutoff (`eta`).
- **Mirostat target entropy** (`Default: 5`): Sets Mirostat's target "surprise" / entropy level (`tau`). Lower values produce more focused text; higher values allow more unexpected phrasing.
- **Dynamic temperature range** (`Default: 0`): Enables **dynamic temperature** (`0` = off), varying the effective temperature by `+/-` this amount per token based on the model's certainty (cooler when one token is clearly right, warmer when several options are plausible).
  - **When to change it:** Leave at `0` by default; try a small range (e.g., `0.2–0.3`) when you want factual precision on clear-cut tokens alongside creativity on open-ended phrasing.
- **Dynamic temperature exponent**: Visible at the bottom of this scrollable section *(its description and input control extend below the captured viewport)*.
