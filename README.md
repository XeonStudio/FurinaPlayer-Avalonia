# Furina Player · Avalonia 11 Architecture Edition

[![Platform](https://img.shields.io/badge/platform-Windows%20x64%20|%20Avalonia%2011.1-blue.svg)](https://github.com/XeonStudio/FurinaPlayer-Avalonia)
[![Framework](https://img.shields.io/badge/.NET-8.0-purple.svg)](https://dotnet.microsoft.com/)
[![Rendering](https://img.shields.io/badge/Render-SkiaSharp%20Direct%20GPU-00B4D8.svg)](https://github.com/mono/SkiaSharp)
[![DSP Engine](https://img.shields.io/badge/DSP-ECHO%2040--Pass%20Studio%20Pipeline-success.svg)](https://github.com/XeonStudio/FurinaPlayer-Avalonia)
[![License](https://img.shields.io/badge/license-MIT-lightgrey.svg)](LICENSE)

Furina Player（芙宁娜音乐播放器）新一代 **Avalonia 11 原生架构重构版**。彻底剥离旧版 Chromium / WebView2 运行时，以 **C# .NET 8 + Avalonia 11 + SkiaSharp GPU 直接渲染** 为核心底座，无缝融合顶级音频播放器 **ECHO** 的 40-Pass 录音室级 DSP 信号链与全套测量监控仪。

---

## ⚡ 核心架构跃迁与性能突破

| 关键性能指标 | 旧版 (WinUI 3 + WebView2) | 新版 (Avalonia 11 + Skia) | 提升幅度 |
| :--- | :--- | :--- | :--- |
| **私有内存占用 (Private Bytes)** | `400 MB ~ 800 MB` | **`70.75 MB`** | **骤降 ~85%** |
| **冷启动耗时 (Cold Boot)** | `~2.2 秒` | **`< 400 毫秒`** | **加速 5.5 倍** |
| **高刷示波器渲染** | 跨进程 JSON IPC (20ms) | **无锁环形缓冲区 GPU 直绘 (<0.15ms)** | **高帧率零拷贝** |
| **内存堆分配 (Per Frame)** | 每秒数万个托管对象 | **0 Bytes (堆外环形内存复用)** | **消除 GC 停顿** |

---

## 🖼️ 界面渲染效果

| 经典液态玻璃歌词页 | Audition DAW 实时监测页 |
| :---: | :---: |
| ![Classic Lyrics](docs/screenshots/avalonia_playing_classic.png) | ![Audition DAW](docs/screenshots/avalonia_playing_audition.png) |

| PowerPoint 演示主题页 | ECHO 40-Pass DSP 工作台 |
| :---: | :---: |
| ![PowerPoint](docs/screenshots/avalonia_playing_powerpoint.png) | ![DSP](docs/screenshots/avalonia_dsp.png) |

| 实时音频波形与 A-B 编辑器 | 音乐曲库首页 (液态玻璃) |
| :---: | :---: |
| ![Audio Editor](docs/screenshots/avalonia_editor.png) | ![Home Library](docs/screenshots/avalonia_home.png) |

---

## ✨ 三大可切换正在播放视图

通过右上角模式选择器实现 1 键无感热切换：

### 1. 经典液态玻璃歌词页 (Classic Liquid Glass)
- **液态玻璃磨砂质感**：动态渐变背光与透明压克力层次；
- **动态逐词滚动歌词**：双语 LRC 对齐，当前行加粗高亮与平滑跟随；
- **发烧级底部走带控制器**：播放模式切换、进度微调拖拽、1.0x~2.0x 倍速快速切换、EQ 直达按钮。

### 2. Audition DAW 专业工作站监测页 (Adobe Audition Style)
- **Au 菜单栏与多轨时间轴**：双轨波形包络实时展开，时间码微秒级刷新；
- **黑胶唱盘旋转与音频信源面板**：展示解码格式、采样率、Harman 校准激活状态与群延迟；
- **iZotope Insight 2 Pro 全景母带分析仪阵列**：
  - **ITU-R BS.1770-4 响度计量**：INTEGRATED、SHORT-TERM、MOMENTARY LUFS 与 LRA；
  - **相位相关仪 (Phase Correlation Radar)**：同心圆 dB 刻度标尺与动态中心荧光相位点；
  - **极坐标声场像 (Polar Sound Field Vectorscope)**：Mid/Side 声像宽度分布与 Lissajous 测向。

### 3. PowerPoint 演示主题页 (Office PowerPoint Style)
- **演示文档版式**：顶部备忘录横幅、16:9 幻灯片大字歌词排版；
- **PPT 橙色走带控制器**：专属高对比度圆形按键与进度指示；
- **底部状态栏**：幻灯片页码计算、无拼写错误指示、歌词字数实时统计与视图模式控制。

---

## 🎛️ ECHO 40-Pass Hi-Res DSP 闭环工作台

本项目彻底杜绝“假按钮”，所有参数均双向实时绑定至底层 C# 核心处理管线：

1. **10 段高精度参数均衡器 (EchoEqProcessor)**：
   - 覆盖 31Hz ~ 16kHz 发烧频点，逐采样平滑插值消除 Zipper Noise 拉链杂音；
   - 支持一键快速复位（Flat Reset）与 Preamp 前级防削波衰减。
2. **OPRA 独立耳机声学校准库 (OpraDatabaseService)**：
   - 内置 Sennheiser HD 600、HD 650、HD 800S、Sony WH-1000XM4/XM5、Apple AirPods Max、HiFiMAN Sundara、Moondrop Blessing 2 等经典旗舰预设；
   - 独立于风格 EQ 串联运行，直接应用 Harman Target 校准曲线补偿。
3. **多相 Kaiser Sinc FIR 升频 (EchoPcmResampler)**：
   - 31-Tap Kaiser 半带滤波核，支持 88.2kHz / 96kHz / 176.4kHz / 192kHz / 352.8kHz / 384kHz 升频；
   - 跨曲目历史延迟线保留，杜绝切歌爆音。
4. **动态范围压缩器 (EchoCompressorProcessor)**：
   - 阈值 -40dB ~ 0dB、压缩比 1.0:1 ~ 16.0:1，消除大动态破音与毛刺。
5. **Bauer 耳机互馈 (Crossfeed & Stereo Widener)**：
   - 模拟立体声音箱在开阔声学环境中的头影效应（HRTF），消除耳机头中效应与听觉疲劳；
   - Mid/Side 算法支持 0.0x（纯单声道）至 2.0x（超宽立体声）声场调节。
6. **全链路安全防护 (Safety Limiter & Headroom)**：
   - 输出端固定锚定真峰值限幅器与 ITU-R BS.1770-4 EBU R128 扫描。

---

## ✂️ 实时音频示波器与 A-B 片段微调编辑器

- **Skia 硬件加速示波器 (LiveWaveformScope)**：以 256 采样帧窗口实时绘制双声道波形曲线；
- **峰值与响度电平表**：实时反馈 L/R 峰值 dB 与 RMS 响度；
- **A-B 片段循环锁定**：一键将 Marker A / Marker B 定在当前播放时刻，高精度区间循环；
- **音频片段极速导出**：一键无损导出选定循环片段至音乐库。

---

## 🛠️ 构建与运行

### 环境要求
- Windows 10/11 x64
- [.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) 或更高版本

### 编译解决方案
```powershell
dotnet build FurinaPlayer.Avalonia.slnx -c Release
```

### 运行单元测试套件（40 项全部通过）
```powershell
dotnet run --project src/EchoDspTests/EchoDspTests.csproj
```

### 启动播放器
```powershell
dotnet run --project src/FurinaPlayer.Avalonia/FurinaPlayer.Avalonia.csproj -c Release
```

---

## 📄 许可证

本项目基于 [MIT License](LICENSE) 授权开源。
All UI icons adhere strictly to Microsoft Fluent Design vector geometric styling.
