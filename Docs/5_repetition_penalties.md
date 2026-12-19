# Repetition & Penalties

The **Repetition & Penalties** page discourages a model from repeating words, phrases, or looping passages. Many modern models work best with these left off, and built-in presets configure them according to the model maker's recommendations.

## Token-Level Penalties

- **Repeat penalty** (`Default: 1`): Applies a multiplicative penalty to recently used tokens (`1.0` = off; usual range `1.05 - 1.2` when used).
  - **When to change it:** Keep at `1` unless a model gets stuck repeating phrases; avoid high values (and avoid combining with DRY) as aggressive repeat penalties can hurt grammar, code syntax, or formatting.
- **Repeat look-back** (`Default: 64`): Number of recent tokens checked by the repeat penalty (`0` = off, `-1` = whole context).
- **Presence penalty** (`Default: 0`): Applies a flat penalty to any token that has already appeared at least once in the look-back window, regardless of how many times (`0` = off; usual range `0 - 1.5`). Encourages introducing new topics and vocabulary.
  - **When to change it:** Useful in creative writing or brainstorming when the model circles back to the same ideas; leave at `0` for code or structured formats where reusing keywords is necessary.
- **Frequency penalty** (`Default: 0`): Applies a penalty that scales with how many times a token has already appeared (`0` = off).
  - **When to change it:** Increase gently if the model overuses specific filler words; keep at `0` for technical or structured output.

## DRY ("Don't Repeat Yourself") Sampler

- **DRY strength** (`Default: 0`): Master strength multiplier for `llama.cpp`'s **DRY ("Don't Repeat Yourself")** sampler (`0` = off; usual range `0 - 0.8`). Unlike token-level penalties that penalize individual words, DRY detects repeating *multi-token sequences* and scales the penalty exponentially as a repeated passage gets longer—breaking repetition loops without degrading normal vocabulary or short recurring phrases.
  - **When to change it:** Leave at `0` unless a model falls into verbatim sentence or paragraph loops during long conversations or creative writing; if enabled (e.g., `0.5–0.8`), it is usually best to leave **Repeat penalty** at `1`.

### More DRY Options

Expandable section (`^ More DRY options`) for tuning how DRY scores repeated sequences:

- **DRY base** (`Default: 1.75`): Controls how sharply the DRY penalty grows exponentially with the length of a repeated sequence. Higher values cut off long repeats more aggressively.
- **DRY allowed length** (`Default: 2`): Repeats shorter than this many tokens are never penalized, preventing DRY from interfering with common short phrases.
- **DRY look-back** (`Default: -1`): How many recent tokens DRY inspects for repeated passages (`0` = off, `-1` = whole context).
  - **When to change it:** Keep at `-1` to prevent repeating earlier passages across the full conversation, or set a smaller window if you only want to guard against immediate local loops.
