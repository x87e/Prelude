# Prelude Model Runner

Run and manage local AI models on Windows with custom profiles and settings for each model.  Easily connect your models to your preferred agent/harness and broadcast models on your local network for local-only inference or with web access.

<p align="center">
<br><a href="Screenshots/screenshot-ui-base.png"><img src="Screenshots/screenshot-ui-base.png" alt="UI Preview" width="720" align="center"></a>
</p>

<p align="center">Full documentation available at <a href="https://prelude.run">PRELUDE.RUN</a></p>



## About

Run local language models with web access on Windows, on the CPU or GPU (Vulkan / CUDA), through a simple window around
[llama.cpp](https://github.com/ggml-org/llama.cpp).

Prelude is a single program, `PreludeWebRunner.exe`. Copy it to any folder you can write to and run it:
its themes and model presets are compiled into the `.exe`, so nothing else needs to come with it.

## Requirements

- Windows 10 or Windows 11.
- .NET Framework 4.8 (included in **Windows 10 1903** [May 2019 Update] and **Windows 11** OOTB).

## Usage

- Load a local model, choose your settings and click Run. Click the Web button to open a local web chat UI and click the Broadcast button to share your currently selected model across your WiFi network for other devices to use.  

<p align="center">
<a href="Screenshots/screenshot-ui-settings.png"><img src="Screenshots/screenshot-ui-settings.png" alt="Settings Preview" width="600" align="center"></a>
</p>

## Prelude Files

Prelude keeps everything in the folder it runs from, and only creates a file when it needs it:

| File or folder | Created when | What it is |
| --- | --- | --- |
| `app_config.json` | Prelude starts and it isn't there | Application settings: folders, theme, window, Web Access, Broadcast... |
| `app_themes.json` | You choose the **Custom** theme and confirm | Your custom theme(s), with a commented guide to every colour option |
| `models\` | The model list is first shown (default models folder only) | Put your `.gguf` model files here |
| `llama\` | You download llama.cpp from inside Prelude | The llama.cpp program files |
| `model-profiles.json` | You save or import your first model profile | Every model profile you have saved |
| `logs\` | You turn on saving the server log, or Prelude closes because of an error | `llama-server.log` (and the previous run's log); `crash.log` with the error details |
| `webui-config.json`, `mcp-servers.json` | You start a model (Web Access on, for the second) | Handed to llama-server each time |
| `broadcast-api-key.txt` | You share a model with a password | Deleted again once the model has loaded (or stops) |

If Prelude can't create `app_config.json` (for example because it is in Program Files or on read-only
storage), it says so when it opens. Move `PreludeWebRunner.exe` to a folder you can write to, such as one in
your Documents.

## Themes

Six themes are built into the `.exe`: **Prelude** (the default), **Dark**, **Light**, **Cyber Magenta**,
**Electric Cyan** and **Amber**. Choose one under *Advanced Settings > Application > Appearance > Theme*.

You can also create your own themes without rebuilding:

- Choose **Custom** in the Theme menu. If `app_themes.json` does not exist in Prelude's folder yet, Prelude
  asks whether to create a commented template `app_themes.json` for you.
- Edit the `"Custom"` theme in `app_themes.json`, or add extra theme entries (such as `"YellowTheme"`) inside
  its `"themes"` array. Opening the Theme menu or selecting a custom theme reloads `app_themes.json` and
  applies changes immediately.
- On start-up, if `app_themes.json` is present next to `PreludeWebRunner.exe`, Prelude loads any custom
  themes into the Theme menu automatically (and selects one only if it was active on the last run).

## Model presets

The *Model Presets* page offers recommended Chat and Coding settings for common model families
(Qwen, Gemma, GLM, DeepSeek, gpt-oss, Llama and more). They are built into Prelude, and the matching family is
picked automatically from the model's file name.

To add or change presets without rebuilding, put your own `model-defaults.json` next to `PreludeWebRunner.exe`.
It uses the same layout as [`PreludeWebRunner/model-defaults.json`](PreludeWebRunner/model-defaults.json) in
this repository:

- a family with the **same `name`** as a built-in one replaces it;
- a family with a **new name** is added, listed before the built-in ones, so it wins when a model file matches
  both.
- any value left out of a preset means "use llama.cpp's default".

Prelude never creates this file. If it can't be read, the built-in presets are still shown, with a message on
the *Model Presets* page saying why.

## Model profiles

A profile saves every Advanced Setting (system prompt, hardware, sampling, everything) under a name, and can be
set to load automatically for one model. All profiles are kept together in `model-profiles.json`, which is
created when you save your first one. **Show profiles file** opens it in File Explorer, and **Export...** /
**Import...** move single profiles between PCs.

```json
{
  "kind": "prelude-model-profiles",
  "formatVersion": 1,
  "profiles": [
    { "kind": "prelude-model-profile", "formatVersion": 1, "name": "My coding setup", "settings": { } }
  ]
}
```

- **Coming from an older version?** Older versions kept one file per profile in a `profiles` folder. If
  `model-profiles.json` doesn't exist yet, Prelude reads that folder once and copies the profiles into it. The
  old folder isn't changed; delete it once you've checked your profiles are all there.
- **Edited the file by hand and broke it?** Prelude won't overwrite a `model-profiles.json` it can't read. It
  shows no profiles and tells you on the *Model Presets* page. If you then save a profile anyway, the unreadable
  file is first renamed to `model-profiles.broken-<date>_<time>.json`, so nothing in it is lost.

<p align="center">
<br><a href="PreludeWebRunner/Assets/app_logo.png"><img src="PreludeWebRunner/Assets/app_logo.png" alt="Prelude Llama head Logo" width="100" align="center"></a>
</p>

## Building from source

1. Open `PreludeWebRunner.sln` in Visual Studio (VB.NET WPF project for .NET Framework 4.8).
2. Build. The output is a single `PreludeWebRunner.exe` in `PreludeWebRunner\bin\Debug` or `bin\Release`.

The themes (`PreludeWebRunner\Themes\*.json`) and presets (`PreludeWebRunner\model-defaults.json`) are
compiled into the `.exe` as resource files. This was done as creating the files on the fly was causing false-positives with Defender.

### Adding a theme

Theme files are JSON. `Themes\dark.json` lists every colour a theme can set; a new theme only needs the
ones it changes:

```json
{
  "name": "My theme",
  "basedOn": "Dark",
  "mode": "dark",
  "logo": "grey",
  "colors": {
    "PageTitle": "#FFB454",
    "RunButtonBorder": "#FFB454"
  }
}
```

| Field | Meaning |
| --- | --- |
| `name` | Shown in the Theme dropdown |
| `basedOn` | Optional: start from another built-in theme's colours |
| `mode` | `dark` or `light`: the colour of the window border Windows 11 draws |
| `logo` | `grey`, `olive`, `darkgrey`, `magenta` or `cyan` |
| `colors` | Only the colours this theme changes; anything left out comes from `basedOn` (or Dark) |

Colours can be `#RGB`, `#RRGGBB`, `#AARRGGBB` (`AA` = opacity) or a standard colour name such as `white`.
Problems in a theme (bad colours, unknown names) are listed in the Server Log.

To build it in: save the file in `PreludeWebRunner\Themes`, add a
`<Resource Include="themes\your_theme.json" />` line to `PreludeWebRunner.vbproj`, and add its path to
`BuiltInFiles.BuiltInThemeFiles` in `Services\BuiltInFiles.vb`.

If an earlier build left a `model-defaults.json` in your `bin` folder, delete it: Prelude would treat it as
your own override and it would hide changes you make to the built-in presets.

<p align="center">
<a href="Screenshots/screenshot-ui-full-dark.png"><img src="Screenshots/screenshot-ui-full-dark.png" alt="Full UI Preview" width="800" align="center"></a>
</p>

<p align="center"><br><br>Full application documentation available at <a href="https://prelude.run">PRELUDE.RUN</a></p>



