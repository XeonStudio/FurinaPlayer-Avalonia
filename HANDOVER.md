# FurinaPlayer Avalonia 开发交接文档

更新日期：2026-12-07
当前版本：v2.2.0-avalonia（Branch `main`）
目标框架：`.NET 8.0`（Windows x64，`net8.0-windows10.0.22621.0`，最低支持 Windows 10.0.17763.0）
UI 框架：`Avalonia 11.1.3`、`SkiaSharp`、`CommunityToolkit.Mvvm`

## 1. 项目概览与仓库状态

FurinaPlayer Avalonia 是基于 C# .NET 8、Avalonia 11 与 SkiaSharp 实现的原生桌面音频播放器，整合了多模块浮点 DSP 信号链、原生 VST3 多插件宿主、实时母带分析仪、音频编辑器与曲库工具箱。

- Git 远程仓库：`https://github.com/XeonStudio/FurinaPlayer-Avalonia.git`
- 当前测试基线：`FurinaPlayerDspTests.exe` 共 257 项测试全部通过（`Passed: 257 | Failed: 0`）。
- 视觉自检基线：`--capture-pages` 生成 73 张 `1980x1080` 页面截图，运行期错误为 0。

## 2. 解决方案与工程结构

解决方案同时提供 `FurinaPlayer.Avalonia.sln`（兼容 .NET 8 CLI）与 `FurinaPlayer.Avalonia.slnx`，包含 4 个工程及 `lib/` 本地依赖目录：

| 目录 / 工程 | 目标框架 | 职责定位 |
| :--- | :--- | :--- |
| `src/FurinaPlayer.Core` | `net8.0` (`x64`) | 数据模型、SQLite/EF Core 曲库服务、歌词与元数据、配置持久化、流媒体接口、8 语种本地化字典 |
| `src/FurinaPlayer.Audio` | `net8.0-windows10.0.22621.0` (`x64`) | 播放引擎与会话状态机、WASAPI/ASIO/LibVLC 后端、DSP 处理器链、多插件 VST3 原生宿主、格式转换与测听服务 |
| `src/FurinaPlayer.Avalonia` | `net8.0-windows10.0.22621.0` (`WinExe`, `x64`) | Avalonia 11 主界面、MVVM ViewModel、Skia 自定义绘图控件、主题系统、桌面宠物、系统托盘与页面截图验证服务 |
| `src/FurinaPlayerDspTests` | `net8.0-windows10.0.22621.0` (`Exe`, `x64`) | 独立的 DSP、OPRA 耳机库、流媒体、并发与桌面宠物单元测试套件 |
| `lib/` | Native / Managed DLLs | 本地引用的核心程序集与原生库（`NAudio*.dll`、`SkiaSharp.dll`、`HarfBuzzSharp.dll`、`ATL.dll`、`LibVLCSharp.dll`、`MathNet.Numerics.dll`、`e_sqlite3.dll` 等） |

## 3. 近期重点变更（v2.2.0-avalonia）

1. 音频实时管线零分配与无锁改造：
   - `DspRackOrder` 与 `FurinaPlayerDspChain` 改用 `volatile` 不可变快照与 `Volatile` 旁路标志数组，消除音频线程锁竞争与每块堆分配。
   - `DspSampleProvider` 引入双缓冲复用矢量与频段数组；`InsightProAnalyzer` 将 8192 点 FFT 延迟至 `GetSnapshot()` 按需计算。
   - `Vst3NativeHost.ProcessPlugins` 改用 `Monitor.TryEnter` 并缓存路径校验结果，消除音频回调中的磁盘 I/O。
2. 多 VST3 插件串联同时运行：
   - 解除 `DspViewModel` 与 `EditorViewModel` 的单插件互斥限制，支持同时启用多个 VST3 插件串联处理音频。
   - `Vst3NativeHost.EnsureLoaded` 支持将后台辅助实例原地晋升为前台编辑实例，切换不同插件原生界面时不断流、不丢状态；`Vst3RackWorkbenchControl` 新增串联顺序调整按钮（`↑` / `↓`）与多插件信号链展示。
3. Core 并发与流媒体修复：
   - `LibraryService` 所有只读查询与 `RemoveMissingFilesAsync` 均接入 `_dbGate` 互斥保护，避免单 `DbContext` 并发访问异常。
   - 修复 `StreamingService` 中 QQ 音乐与非网易云分支误返回网易云外链的问题，并将网易云接口请求升级为 HTTPS。
4. 界面精简与布局调整：
   - 移除主导航栏、首页卡片与工具按钮、曲库分段标签、流媒体平台列表、音频编辑器侧栏与 VST3 界面按钮、工具箱侧栏以及设置页卡片头的冗余图标，并重排网格列宽与内边距。

## 4. 构建、测试与打包指南

```powershell
# 1. 编译整个解决方案（Release）
dotnet build FurinaPlayer.Avalonia.sln -c Release

# 2. 运行单元测试套件
.\src\FurinaPlayerDspTests\bin\Release\net8.0-windows10.0.22621.0\FurinaPlayerDspTests.exe

# 3. 运行全页面 UI 截图与零错误自检（不要重定向 stdout）
Start-Process -FilePath ".\src\FurinaPlayer.Avalonia\bin\Release\net8.0-windows10.0.22621.0\FurinaPlayer Avalonia.exe" -ArgumentList "--capture-pages" -Wait -PassThru

# 4. 发布独立运行文件夹
dotnet publish src\FurinaPlayer.Avalonia\FurinaPlayer.Avalonia.csproj -c Release -r win-x64 --self-contained false -o .\output\Publish-win-x64
```

## 5. 开发注意事项

1. Avalonia XAML 花括号转义：在 `Content="..."` 等属性中书写以 `{` 开头的占位模板（如 `{Artist} - {Title}`）时，需添加 `{}` 前缀，避免解析器将其误判为 MarkupExtension。
2. Release 编译文件占用：编译或发布前请关闭正在运行的 `FurinaPlayer Avalonia.exe` 进程，防止文件锁冲突。
3. 跨平台边界：`FurinaPlayer.Audio` 与 `FurinaPlayer.Avalonia` 当前面向 `net8.0-windows10.0.22621.0`，依赖 Windows WASAPI/ASIO、WinRT 与 Win32 VST3 HWND 嵌入。
