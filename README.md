# Canvas production WPF app

This is the production application project selected by ADR 0001. The WinUI 3 experiment remains isolated under `../spikes/`.

## Run

From the repository root:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\app-wpf\run.ps1
```

The runner uses the development SDK and cache locations under `D:\E\environment`, builds Debug, and launches the WPF executable in the foreground. The PowerShell window remains open until the app exits so startup failures remain visible.

Because the .NET runtime is intentionally installed outside the system default location, launch through `run.ps1` (or set both `DOTNET_ROOT` and `DOTNET_ROOT_X64` first). Opening `bin\Debug\net10.0-windows\CanvasApp.Wpf.exe` directly from Explorer cannot locate that private runtime.

## Current slice

- WPF transparent shell based on the accepted shell spike.
- Session-global ordered Canvas collection.
- Window-local active Canvas and view state.
- Item model types with path-reference support for local files.
- Single-process second-launch activation that creates a new Window and blank Canvas.
- Window click-through is intentionally excluded from the production feature set; every visible control remains interactive.
- The Liquid Glass experiments have been removed from production. The current shell uses one thicker deep-gray WPF border around the dot space, with transparent structural/hit-test layers; icon controls use transparent square outlines with subtle gray hover highlights and pink Delete Area danger states.
- Canvas tabs and the four lower-right first-level controls are individual hit targets without visible group containers. The dot matrix keeps a fixed dot diameter while Settings changes spacing and viewport zoom changes spacing with the Canvas scale.
- Shell controls use the supplied `icon/*.svg` assets through native WPF Path visuals; the separate maximize button is omitted by design, while the outer-ring double-click path still provides maximize/restore.
- Non-TextItems use cropped image/icon bounds for clicking, resizing, and Delete Area overlap without a visible selection border. Path-backed captions scale with media width; resize has a small outward tolerance, while caption color and the active underline communicate hover/selection.
- Right-drag pan moves the dot pattern with the Canvas, and the Settings bubble dismisses on an outside click.
- The centered drag island was removed; the outermost deep-gray boundary ring now moves the Window, while its outer 6px edge routes to native edge/corner resizing.
- The add-tab, Delete Area, Settings, pin states, Restore, Overview, minimize, and close controls use individual square outline frames without an outer control panel.
- The shell art is now the focus of Phase 9. The Phase 3 viewport slice includes content-bounds Overview fitting; Phase 4 adds Item selection, movement, marquee selection, and continuous cursor-adaptive border resize zones; Phase 5 adds native TextBox editing, local Ctrl+Z/Ctrl+Shift+Z text history, fixed TextItem bounds with overflow scrolling, and a native `Markdig` + `WpfMath` preview for Markdown/GFM and `$`/`$$` LaTeX math. Phase 6 adds clipboard text/image/file exchange, pointer-or-center placement, batch paste/drop, path-backed Items, WPF image previews, and native Windows Shell icons with short filename captions. Phase 7 adds the global Tab rail, Canvas switching, Tab tear-out, and shared Canvas refresh across Windows. Phase 8 adds Delete Area operations, Session-global LIFO restore, explicit history clearing, and managed-memory estimates; Item deletion now uses a 20% overlap-area threshold during drag.
