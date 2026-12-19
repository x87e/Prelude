# Application Settings

The **Application** page controls how Prelude behaves on Windows. All changes are saved and applied immediately.

- **Go to Server Log**: Scrolls directly to the **Server Log** located at the bottom of this page.

## Startup & Closing

- **Start with Windows** (toggle, off by default): Automatically launches Prelude when you sign in to Windows.
- **Start minimised** (toggle, off by default): Opens Prelude minimized when started with Windows (goes straight to the system tray if **Minimise to the system tray** is also enabled).
- **Load the last model on start-up** (toggle, off by default): Automatically starts the last selected model as soon as Prelude opens.
  - **Practical Tip:** Combine **Start with Windows**, **Load the last model on start-up**, and **Broadcast** to turn your PC into an always-ready local model server on your network.
- **When the window is closed** (`Stop the model and exit`): Controls what happens when you close the window. Exiting always unloads the running model; keeping Prelude in the system tray keeps the model loaded until you choose **Exit** from the tray icon.
- **Ask before exiting while a model runs** (toggle, on by default): Shows a confirmation prompt before closing while a model is active, preventing accidental unloads.
- **Remember window position** (toggle, on by default): Reopens Prelude at its previous screen location, width, and active Advanced Settings section. When off, Prelude opens centered at the smallest width that fits its content.

## System Tray & Notifications

- **Minimise to the system tray** (toggle, off by default): Hides Prelude from the taskbar when minimized. Click the llama icon by the system clock to restore the window, or right-click it for quick actions (**Run / Stop**, **Open chat**, **Web Access**, **Broadcast**, and **Exit**).
- **Notifications** (toggle, on by default): Shows a Windows notification when a model finishes loading, stops unexpectedly, is stopped for being idle, or when a `llama.cpp` update is found—only when Prelude is not the active foreground window.

## While a Model Runs

- **llama-server priority** (`Normal`): Sets the **Windows process scheduling priority class** for `llama-server` and applies immediately. Windows schedules CPU time preemptively when multiple applications compete for cores:
  - **Below normal**: Yields CPU time to foreground apps, keeping the rest of your PC responsive during heavy CPU-bound replies.
  - **Normal**: Standard priority used by regular Windows applications.
  - **Above normal**: Gives `llama-server` preference over standard background apps, which can slightly improve reply speed when the PC is otherwise idle.
  - **When to change it:** Switch to **Below normal** if you run models heavily on the CPU while multitasking; keep **Normal** (or try **Above normal**) on a dedicated machine where you want maximum throughput.
- **Keep this PC awake** (toggle, on by default): Prevents Windows from entering sleep mode while a model is loaded (your display can still turn off). Especially useful while broadcasting to other devices.
- **Unload when idle (minutes)** (`0`): Automatically stops the model and frees its RAM/VRAM after the specified number of inactive minutes (blank or `0` = never unload).
  - **When to change it:** Set a timeout (e.g., `15–30` minutes) if you leave Prelude running in the background and want VRAM/RAM freed automatically for games or other apps when you are not actively chatting.
