# Furina Player (Avalonia 11)

[![Platform](https://img.shields.io/badge/platform-Windows%20x64%20|%20Avalonia%2011.1-blue.svg)](https://github.com/XeonStudio/FurinaPlayer-Avalonia)
[![Framework](https://img.shields.io/badge/.NET-8.0-purple.svg)](https://dotnet.microsoft.com/)
[![Rendering](https://img.shields.io/badge/Render-SkiaSharp%20GPU-00B4D8.svg)](https://github.com/mono/SkiaSharp)
[![License](https://img.shields.io/badge/license-MIT-lightgrey.svg)](LICENSE)

Furina Player 的 Avalonia 11 原生桌面重构版。项目基于 .NET 8、Avalonia 11 与 SkiaSharp 构建，去除了旧版 WinUI 3 与 WebView2 运行时依赖，整合了多阶段浮点 DSP 音频管线、原生 VST3 插件宿主、母带分析仪、音频编辑器与曲库工具箱。

## 架构概览

| 对比项 | 旧版 (WinUI 3 + WebView2) | 当前版 (Avalonia 11 + SkiaSharp) |
| :--- | :--- | :--- |
| 私有内存占用 | 400 MB - 800 MB | 约 70.75 MB（空闲基线） |
| 冷启动耗时 | 约 2.2 秒 | 400 毫秒以内 |
| 示波器与频谱渲染 | 跨进程 JSON IPC | 无锁环形缓冲区 + Skia 直接绘制 |
| 音频线程缓冲策略 | 频繁托管堆分配 | 预分配双缓冲与无锁快照 |

## 正在播放视图

支持在右上角切换三种播放界面布局：

1. 经典液态玻璃歌词页：包含动态渐变背景、双语 LRC 逐行滚动与底部播放控制条。
2. Audition DAW 监测页：包含双轨波形时间轴、黑胶旋转唱盘以及响度计量（ITU-R BS.1770-4 LUFS / LRA）、相位相关仪与极坐标声场矢量图。
3. PowerPoint 演示主题页：以 16:9 幻灯片版式展示大字歌词，配合底部页码与字数统计栏。

## DSP 管线与 VST3 机架

所有界面参数均实时同步至 `FurinaPlayer.Audio` 底层信号链：

- 参数均衡器（10 段，31Hz 至 16kHz）：采用逐采样平滑插值处理，支持 Preamp 衰减与一键复位。
- OPRA 耳机声学校准库：内置 714 个厂商、6230 个型号与 12594 条独立校准曲线，可与风格 EQ 串联使用。
- 多相升频采样（SRC）与 SDM 1-bit 调制：支持多级级联升频（最高 8x / 384kHz）、Dither 噪声整形与 5 阶 SDM / DoP 输出。
- 动态控制与空间效果：包含 Headroom 余量、动态压缩器、三段多段压缩、去齿音、Bauer 耳机交叉馈送、声场扩展、Neoverb 空间混响、声道矩阵以及真峰值安全限幅器。
- 原生 VST3 多插件机架：基于 .NET 8 COM 互操作直接加载 64 位 `.vst3` 插件，支持同时启用多个插件串联处理、在机架内调整处理顺序，并在切换不同插件原生界面时保持音频不断流。

## 音频编辑器与工具箱

- 波形编辑器：提供双声道波形示波、峰值与响度表、A-B 区间循环锁定以及裁剪/淡入淡出/标准化导出。
- 格式转换与工作台：支持常见加密音频容器解密转码（`.ncm` / `.mgg` / `.mflac` / `.kgm` / `.vpr` / `.kwm`）、批量标签清洗以及文件名与标签互转。
- 听力检测与黄金听感：提供 125Hz 至 16kHz 九频点分耳纯音测听与听力图绘制，并生成对应的 10 段 EQ 补偿曲线。

## 构建与测试

环境要求：Windows 10/11 x64 与 .NET 8.0 SDK。

```powershell
# 编译解决方案
dotnet build FurinaPlayer.Avalonia.sln -c Release

# 运行 DSP 与核心单元测试（257 项）
.\src\FurinaPlayerDspTests\bin\Release\net8.0-windows10.0.22621.0\FurinaPlayerDspTests.exe

# 启动主程序
dotnet run --project src/FurinaPlayer.Avalonia/FurinaPlayer.Avalonia.csproj -c Release
```

## 许可证

本项目采用 [MIT License](LICENSE) 开源。
