# Pegboard Canvas

Canvas is a lightweight temporary workspace for Windows, designed for quickly placing and organizing text, Markdown, images, screenshots, and local files related to the task at hand.

It is not a note-taking app or knowledge base. Think of it as a disposable canvas you can open when needed and clear simply by closing the app.

## Features

* Multiple canvases, windows, and tab switching
* Canvas pan, zoom, and overview
* Text editing and Markdown preview
* GFM and LaTeX math support
* Paste images and drag in local files
* Single selection, multi-selection, box selection, moving, and resizing items
* Delete Area with restore for the most recent deletion
* Drag files and images out to other Windows applications
* Dot and diagonal-line backgrounds with adjustable spacing and opacity

## Temporary Session

All canvases, items, and deletion history are stored in the current process.

When the last window is closed, the session is discarded.

The project currently does not provide persistent saving, session recovery, databases, cloud sync, collaboration, clipboard history, or background services.

## Tech Stack

* C#
* .NET 10
* WPF
* Markdig
* WpfMath
* Windows Shell / P/Invoke

Windows x64 only.

## Run

Restore dependencies:

```powershell
dotnet restore .\CanvasApp.Wpf.csproj
```

Build:

```powershell
dotnet build .\CanvasApp.Wpf.csproj -c Debug
```

Run:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\run.ps1
```

