# llama.cpp & Folders

The **llama.cpp & Folders** page manages your `llama.cpp` installation, the folder where `.gguf` model files are stored, and the local server address and port.

## llama.cpp

Displays the current installation status (for example, `Not installed - llama-server.exe was not found in this folder.`) and the active `llama.cpp` folder path (defaults to the `llama` subfolder inside Prelude's installation directory).

- **Check for updates**: Checks whether a newer `llama.cpp` release is available.
- **Download latest**: Downloads and installs the latest `llama.cpp` release matching the selected build below.
- **Use my own folder...**: Lets you point Prelude to an existing `llama.cpp` folder containing `llama-server.exe`.
- **Use default folder**: Resets the `llama.cpp` location back to the default folder.
- **Open folder**: Opens the configured `llama.cpp` folder in File Explorer.
- **GitHub releases page**: Opens the official `llama.cpp` releases page on GitHub.

### Build to Download

- **Build to download** (`CPU (x64) - works on every PC`): Selects which hardware acceleration backend is downloaded from `llama.cpp` releases:
  - **CPU (x64)**: Standard 64-bit CPU build; runs on any x64 Windows PC without a dedicated GPU, though inference is slower than GPU-accelerated builds.
  - **Vulkan**: Cross-vendor GPU compute/graphics API that works on most **AMD, Intel, and NVIDIA** graphics cards without requiring vendor-specific CUDA toolkits.
  - **CUDA (12 or 13)**: NVIDIA's proprietary GPU compute platform for **NVIDIA GPUs only**, typically offering the fastest performance on supported NVIDIA cards. Choose **12** or **13** to match the CUDA version supported by your installed NVIDIA driver (you can check your driver's supported CUDA version in NVIDIA Control Panel or `nvidia-smi`).
  - **When to change it:** Pick **CUDA 12** or **CUDA 13** if you have an NVIDIA GPU (matching your driver version); pick **Vulkan** for AMD or Intel GPUs (or as an easy GPU fallback); keep **CPU (x64)** only if you have no supported GPU.

## Models

Displays how many `.gguf` models were detected (for example, `No .gguf models found in this folder (sub-folders are searched too).`) and the active models folder path (defaults to the `models` subfolder inside Prelude's installation directory).

- **What is `.gguf`?** **GGUF** (GPT-Generated Unified Format) is the standard single-file binary format used by `llama.cpp` to package a local model's quantized weights, vocabulary/tokenizer, hyperparameters, and embedded chat template metadata. Any `llama.cpp` backend (CPU, Vulkan, or CUDA) can load the same `.gguf` files.
- **Choose folder...**: Selects a custom directory containing your `.gguf` model files (subfolders are scanned automatically).
- **Use default folder**: Resets the models directory to the default `models` folder.
- **Open folder**: Opens the active models folder in File Explorer.
- **Rescan**: Re-scans the models folder and its subfolders to refresh the model dropdown list.

## Server

- **Address** (`127.0.0.1`): IP address that `llama-server` binds to. `127.0.0.1` is the IPv4 loopback address, restricting access strictly to this PC. Ignored while **Broadcast** is enabled (when Broadcast is on, the server listens on all network adapters).
  - **When to change it:** Keep at `127.0.0.1` for local-only use; use the **Broadcast** page if you want other devices on your network to connect.
- **Port** (`8080`): TCP port used by `llama-server`. The browser chat UI opens at `http://address:port`.
  - **When to change it:** Change to another unused port (such as `8081` or `8090`) if another application on your PC is already using port `8080`.
