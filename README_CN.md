# Pegboard canvas

Canvas 是一个 Windows 上的轻量级临时工作台，用来快速放置和整理当前任务中需要参考的文字、Markdown、图片、截图和本地文件。

它不是笔记软件或知识库，而是一块随开随用、关闭即清空的临时 Canvas。

## 功能

* 多 Canvas、多窗口和标签页切换
* 画布平移、缩放和 Overview
* 文本编辑与 Markdown 预览
* 支持 GFM 和 LaTeX 数学公式
* 粘贴图片、拖入本地文件
* 单选、多选、框选、移动和缩放 Item
* Delete Area 删除与最近一次删除恢复
* 支持将文件和图片拖出到其他 Windows 应用
* 点阵 / 斜线背景，可调整间距和透明度

## 临时 Session

所有 Canvas、Item 和删除历史都保存在当前进程内。关闭最后一个窗口后，Session 内容随之释放。

项目目前不提供自动保存、会话恢复、数据库、云同步、协作、剪贴板历史和后台驻留等功能。

## 技术栈

* C#
* .NET 10
* WPF
* Markdig
* WpfMath
* Windows Shell / P/Invoke

仅支持 Windows x64。

## 运行

还原依赖：

```powershell
dotnet restore .\CanvasApp.Wpf.csproj
```

构建：

```powershell
dotnet build .\CanvasApp.Wpf.csproj -c Debug
```

运行：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\run.ps1
```


