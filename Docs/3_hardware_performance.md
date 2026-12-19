# Hardware & Performance

The **Hardware & Performance** page controls how much memory a model allocates and how work is distributed across your CPU and GPU(s). Leaving any box empty uses `llama.cpp`'s default (shown in grey).

## Core Hardware Settings

- **Context size (tokens)** (`Default: model's setting`): Controls how much conversation history and prompt text the model can keep in memory at once (`0` = the model's maximum; typical range: `4096 - 32768`). Larger context windows require significantly more RAM/VRAM.
  - **When to change it:** Lower it if you run out of memory on long chats; raise it if you work with long documents or codebases and have spare memory.
- **CPU threads** (`Default: automatic`): Number of CPU threads used while generating tokens. Usually performs best when matched to your number of physical CPU cores.
- **GPU layers** (`Default (auto)` dropdown + `Layers` numeric field): Controls how many model layers are offloaded to your graphics card. Ignored by the CPU-only build.
  - **When to change it:** Leave on `Default (auto)` unless a model barely overflows your GPU VRAM, in which case reducing the layer count lets the remaining layers run in system RAM instead of failing to load.
- **Flash attention** (`Default (auto)`): Enables **FlashAttention**, a memory-efficient attention algorithm that avoids storing large intermediate attention matrices in GPU memory, improving speed and reducing VRAM usage at longer context lengths when supported by your hardware. Required in `llama.cpp` if you use a compressed (non-`f16`) V cache.
  - **When to change it:** Keep on `Default (auto)` or enable it whenever you use long contexts or quantized KV caches; turn it off only if an older GPU/driver encounters compatibility issues.
- **Context memory type (K)** (`Default (f16)`): Sets the numeric precision for the attention **Key (K) cache** (part of the KV cache that stores prior token states so they are not recomputed on every generated token). By default, `llama.cpp` uses 16-bit half-precision floating point (`f16`). Choosing `q8_0` (8-bit block quantization) roughly halves the memory consumed by the K cache at a very small quality cost.
  - **When to change it:** Switch to `q8_0` when using large context windows (e.g., 16K–32K+ tokens) or when VRAM is tight.
- **Context memory type (V)** (`Default (f16)`): Same precision setting for the attention **Value (V) cache**. In `llama.cpp`, any format other than `f16` requires **Flash attention** to be enabled, as standard attention kernels only read uncompressed `f16` values.
  - **When to change it:** Pair with a quantized K cache (and enabled Flash attention) to cut total context memory roughly in half when running long conversations or fitting larger models into VRAM.
- **Batch size** (`Default: 2048`): Logical maximum number of tokens processed at once during prompt ingestion (prefill). Higher values can speed up reading long prompts but increase memory consumption.
  - **When to change it:** Lower it if prompt processing triggers out-of-memory errors; leave at default or increase moderately if you regularly feed long prompts on hardware with plenty of VRAM.

## More Hardware Options (multi-GPU, MoE, memory)

Expandable section (`^ More hardware options (multi-GPU, MoE, memory)`) containing specialized CPU/GPU scheduling controls:

- **Threads for prompt reading** (`Default: same as threads`): Number of CPU threads used specifically during prompt processing (prefill). Leaving it empty matches **CPU threads**.
  - **When to change it:** Prompt reading is more compute-bound than token generation, so on some CPUs setting this higher than generation threads (for instance, using additional threads/hyperthreads) can speed up long-prompt ingestion.
- **Micro-batch size** (`Default: 512`): Physical chunk size (`ubatch`) processed inside each logical batch. `llama.cpp` breaks the logical **Batch size** into physical micro-batches to avoid peak memory spikes while keeping compute hardware saturated.
  - **When to change it:** Reduce if you hit memory spikes during long prompt ingestion; otherwise keep the default (`512`).
- **MoE layers kept on CPU** (`Default: none`): For **Mixture-of-Experts (MoE)** models, keeps the bulky routed expert weights of this many layers in system RAM instead of GPU VRAM. Because MoE models only activate a small subset of experts per token while attention/router layers run on every token, offloading expert weights to system RAM saves substantial VRAM with a much smaller slowdown than offloading dense layers.
  - **When to change it:** Increase this value when running large MoE models that do not fit completely in VRAM so that attention layers and KV cache remain on your GPU.
- **Multi-GPU split mode** (`Default (layer)`): Controls how a model is divided across multiple GPUs:
  - `Layer`: Each GPU holds whole sequential layers (the standard, most stable mode).
  - `Row`: Splits each layer's weight matrices row-wise across GPUs.
  - **When to change it:** Keep `Default (layer)` for most multi-GPU setups; only test `Row` if you have matched GPUs with fast interconnects and want to benchmark whether splitting within layers improves throughput.
- **Tensor split** (text input): Comma-separated proportions specifying how much of the model each GPU receives (for example, `1,1` for two equal GPUs, or `3,1` for a 75% / 25% split).
  - **When to change it:** Set this when using multiple GPUs with different VRAM capacities so larger cards hold proportionally more of the model.
- **Main GPU**: Visible at the bottom of this scrollable section *(its description and input control extend below the captured viewport)*.
