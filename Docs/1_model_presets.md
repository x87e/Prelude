# Model Presets

The **Model Presets** page lets you apply recommended settings for a model family or manage your own saved configuration profiles.

> **Built-in presets vs. saved profiles:** Built-in presets only modify sampling, penalty, context, and chat-template values—they never overwrite your hardware settings. Your own saved profiles store everything, including your system prompt, hardware configuration, and all other settings.

## Preset & Profile Selection

- **Model family or profile** (`Custom - your current settings`): Dropdown menu listing your current unsaved configuration (`Custom`), your saved profiles, and built-in model family presets. When the selected model is recognized, a matching preset or profile is picked automatically.
  - **When to change it:** Leave on the auto-selected built-in family preset as a starting point for a new model, or switch to a custom profile when you want a specific tuning (such as creative writing vs. deterministic coding) across sessions.

## Your Current Settings

Displays a summary of any overrides from the underlying engine defaults. When nothing has been customized, it displays:

> *Everything at llama.cpp defaults. Change anything on the following pages, then come back here, give it a name below and press Save profile.*

- **Reset everything to llama.cpp defaults**: Reverts all settings back to the default values of **llama.cpp**.
  - **What is llama.cpp?** `llama.cpp` is an open-source C/C++ inference engine used to run local large language models efficiently on CPUs and GPUs. Its defaults provide a general-purpose baseline for sampling, penalties, context handling, and chat templates (formatting rules that convert structured conversation roles into the prompt format a model expects).
  - **When to use it:** Click this if model outputs become repetitive, garbled, or unstable after experimenting with multiple settings and you want to return to a clean baseline.

## Save Your Settings as a Profile

- **Profile name**: Text field for naming a profile. Entering a new name creates a new profile; entering an existing name updates that profile.
- **Use automatically for this model** (toggle): Automatically loads this profile whenever the currently selected model is chosen. Requires a model to be selected in the top dropdown first (`Pick a model in the dropdown first.`).
- **Save profile**: Saves the current settings under the entered profile name.
- **Delete profile**: Deletes the currently selected saved profile (inactive when no saved profile is selected).
- **Export...**: Exports the currently selected saved profile (inactive when no saved profile is selected).
- **Import...**: Imports a previously exported profile.
- **Show profiles file**: Opens or reveals the file where saved profiles are stored.
