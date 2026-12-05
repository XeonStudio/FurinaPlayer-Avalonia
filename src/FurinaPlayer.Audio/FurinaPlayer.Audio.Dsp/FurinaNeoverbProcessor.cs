using System;
using System.Collections.Generic;

namespace FurinaPlayer.Audio.Dsp;

public enum NeoverbTail1Flavor
{
	Plate = 0,
	Room = 1,
	MediumChamber = 2
}

public enum NeoverbHallFlavor
{
	Hall = 0,
	Room = 1,
	Chamber = 2
}

public enum NeoverbModMode
{
	Sine = 0,
	Random = 1
}

public sealed class NeoverbPreset
{
	public string Name { get; init; } = "Neoverb 默认平衡";
	public string Category { get; init; } = "All Purpose";
	public double BlendX { get; init; } = 0.50;
	public double BlendY { get; init; } = 0.45;
	public bool ReflectionsEnabled { get; init; } = true;
	public bool PlateEnabled { get; init; } = true;
	public bool HallEnabled { get; init; } = true;

	// Reflections Engine (Early)
	public double ReflectionsSpace { get; init; } = 31.0;
	public double ReflectionsTimeMs { get; init; } = 31.0;
	public double ReflectionsSize { get; init; } = 5.0;
	public double ReflectionsDiffusionPct { get; init; } = 100.0;
	public double ReflectionsAnglePct { get; init; } = 40.0;
	public double ReflectionsLowpassHz { get; init; } = 4150.0;

	// Tail 1 Engine (Plate / Room / M. Chamber)
	public NeoverbTail1Flavor Tail1Flavor { get; init; } = NeoverbTail1Flavor.Plate;
	public double PlateSpace { get; init; } = 1.10;
	public double Tail1TimeSec { get; init; } = 1.10;
	public double Tail1Size { get; init; } = 7.0;
	public double Tail1DiffusionPct { get; init; } = 40.0;
	public double Tail1AttackMs { get; init; } = 25.0;
	public double Tail1CrossoverHz { get; init; } = 560.0;
	public double Tail1HiLoBalance { get; init; } = 0.40;
	public double Tail1DampingFreqHz { get; init; } = 4020.0;
	public double Tail1DampingFactor { get; init; } = 6.0;

	// Tail 2 Engine (Hall / L. Chamber / Room)
	public NeoverbHallFlavor HallFlavor { get; init; } = NeoverbHallFlavor.Hall;
	public double HallSpace { get; init; } = 2.50;
	public double Tail2TimeSec { get; init; } = 2.50;
	public double Tail2Size { get; init; } = 11.0;
	public double Tail2DiffusionPct { get; init; } = 30.0;
	public double Tail2AttackMs { get; init; } = 43.0;
	public double Tail2CrossoverHz { get; init; } = 560.0;
	public double Tail2HiLoBalance { get; init; } = 0.60;
	public double Tail2DampingFreqHz { get; init; } = 7840.0;
	public double Tail2DampingFactor { get; init; } = 6.0;

	// Mod & Global Mixing
	public NeoverbModMode ModMode { get; init; } = NeoverbModMode.Random;
	public double ModRateHz { get; init; } = 0.48;
	public double ModDepthPct { get; init; } = 25.0;
	public double PreDelayMs { get; init; } = 20.0;
	public bool SmoothEnabled { get; init; } = true;
	public double SmoothPct { get; init; } = 100.0;
	public double DryWetPct { get; init; } = 32.0;
	public double LevelDb { get; init; } = 0.0;
	public bool AutoCutEnabled { get; init; } = true;
}

/// <summary>
/// FurinaPlayer Neoverb Pro — 三引擎混响工作台处理器。
/// 完整复刻 iZotope Neoverb Pro 核心架构与高级参数矩阵：
/// Early Reflections (Time/Size/Diffusion/Angle/Lowpass) +
/// Tail 1 (Plate/Room/M.Chamber Time/Size/Diffusion/Attack/Crossover/Damping) +
/// Tail 2 (Hall/L.Chamber Time/Size/Diffusion/Attack/Crossover/Damping) +
/// 三角混合垫、Mod XY 双模式调制、Pre-Delay、Smooth 瞬态柔化、
/// Pre EQ (Low Shelf/Cut, Bell, High Shelf/Cut + Auto Cut) 与 Reverb EQ (Unmask)。
/// </summary>
public sealed class FurinaNeoverbProcessor
{
	private const int NumFdnLines = 4;
	private static readonly int[] ReflTapsL = { 131, 277, 439, 613, 829, 1061, 1327, 1609 };
	private static readonly int[] ReflTapsR = { 157, 311, 479, 659, 881, 1109, 1381, 1667 };
	private static readonly int[] PlatePrimeSamples = { 1493, 1877, 2269, 2713 };
	private static readonly int[] HallPrimeSamples = { 2111, 2659, 3251, 3917 };

	private double _sampleRate = 44100.0;
	private readonly object _lock = new();

	public bool Enabled { get; set; }
	public double BlendX { get; set; } = 0.50; // 0=Plate(BL), 1=Hall(BR), 0.5&Y=0 => Reflections(Top)
	public double BlendY { get; set; } = 0.45; // 0=Top(Reflections), 1=Bottom(Plate/Hall)

	public bool ReflectionsEnabled { get; set; } = true;
	public bool PlateEnabled { get; set; } = true;
	public bool HallEnabled { get; set; } = true;

	// Reflections Engine (Early)
	public double ReflectionsSpace { get; set; } = 31.0;       // Macro 0..100
	public double ReflectionsTimeMs { get; set; } = 31.0;      // 7..250 ms
	public double ReflectionsSize { get; set; } = 5.0;         // 4..35
	public double ReflectionsDiffusionPct { get; set; } = 100.0; // 0..100 %
	public double ReflectionsAnglePct { get; set; } = 40.0;    // 0..100 %
	public double ReflectionsLowpassHz { get; set; } = 4150.0; // 30..20000 Hz

	// Tail 1 Engine (Plate / Room / M. Chamber)
	public NeoverbTail1Flavor Tail1Flavor { get; set; } = NeoverbTail1Flavor.Plate;
	public double PlateSpace { get; set; } = 1.10;             // Macro 0.2..6.0 s
	public double Tail1TimeSec { get; set; } = 1.10;           // 0.03..14.0 s
	public double Tail1Size { get; set; } = 7.0;               // 4..40
	public double Tail1DiffusionPct { get; set; } = 40.0;      // 0..100 %
	public double Tail1AttackMs { get; set; } = 25.0;          // 0..250 ms
	public double Tail1CrossoverHz { get; set; } = 560.0;      // 20..4000 Hz
	public double Tail1HiLoBalance { get; set; } = 0.40;       // 0..1
	public double Tail1DampingFreqHz { get; set; } = 4020.0;   // 30..20000 Hz
	public double Tail1DampingFactor { get; set; } = 6.0;      // 1..11
	public bool Tail1HostSync { get; set; }

	// Tail 2 Engine (Hall / L. Chamber / Room)
	public NeoverbHallFlavor HallFlavor { get; set; } = NeoverbHallFlavor.Hall;
	public double HallSpace { get; set; } = 2.50;              // Macro 0.4..12.0 s
	public double Tail2TimeSec { get; set; } = 2.50;           // 0.03..24.0 s
	public double Tail2Size { get; set; } = 11.0;              // 4..40
	public double Tail2DiffusionPct { get; set; } = 30.0;      // 0..100 %
	public double Tail2AttackMs { get; set; } = 43.0;          // 0..250 ms
	public double Tail2CrossoverHz { get; set; } = 560.0;      // 20..4000 Hz
	public double Tail2HiLoBalance { get; set; } = 0.60;       // 0..1
	public double Tail2DampingFreqHz { get; set; } = 7840.0;   // 30..20000 Hz
	public double Tail2DampingFactor { get; set; } = 6.0;      // 1..11
	public bool Tail2HostSync { get; set; }

	// Mod, Pre-Delay, Smooth & Output
	public NeoverbModMode ModMode { get; set; } = NeoverbModMode.Random;
	public double ModRateHz { get; set; } = 0.48;              // 0.05..4.00 Hz
	public double ModDepthPct { get; set; } = 25.0;            // 0..125 %
	public double PreDelayMs { get; set; } = 20.0;             // 0..1000 ms
	public bool PreDelayHostSync { get; set; }
	public bool SmoothEnabled { get; set; } = true;
	public double SmoothPct { get; set; } = 100.0;             // 0..100 %
	public double DryWetPct { get; set; } = 32.0;              // 0..100 %
	public double LevelDb { get; set; } = 0.0;                 // -24..+6 dB

	// Pre EQ & Reverb EQ + Auto Cut / Unmask
	public bool PreEqEnabled { get; set; } = true;
	public bool ReverbEqEnabled { get; set; } = true;
	public bool AutoCutEnabled { get; set; } = true;
	public bool UnmaskEnabled { get; set; }
	public double AutoCutAmountPct { get; set; } = 100.0;
	public bool PreEqLowCutShape { get; set; }
	public bool PreEqHighCutShape { get; set; }
	public bool ReverbEqLowCutShape { get; set; }
	public bool ReverbEqHighCutShape { get; set; }

	// 3-band Pre EQ & 3-band Reverb EQ: [Low, Mid, High]
	public double[] PreEqFreqs { get; } = { 100.0, 1500.0, 9500.0 };
	public double[] PreEqGainsDb { get; } = { 0.0, 0.0, 0.0 };
	public double[] PreEqQs { get; } = { 0.7, 0.8, 0.7 };

	public double[] ReverbEqFreqs { get; } = { 140.0, 1800.0, 8200.0 };
	public double[] ReverbEqGainsDb { get; } = { -2.0, 0.0, -1.5 };
	public double[] ReverbEqQs { get; } = { 0.7, 0.8, 0.7 };

	private readonly FurinaPlayerBiquadFilter[] _preEqFilters = new FurinaPlayerBiquadFilter[3];
	private readonly FurinaPlayerBiquadFilter[] _revEqFilters = new FurinaPlayerBiquadFilter[3];
	private readonly FurinaPlayerBiquadFilter _autoCutFilter = new();
	private readonly FurinaPlayerBiquadFilter _unmaskFilter = new();
	private readonly FurinaPlayerBiquadFilter _smoothLpFilter = new();
	private readonly FurinaPlayerBiquadFilter _reflLowpassFilter = new();

	private float[] _preDelayBufL = new float[48000];
	private float[] _preDelayBufR = new float[48000];
	private int _preDelayPos;

	private float[] _reflBufL = new float[16384];
	private float[] _reflBufR = new float[16384];
	private int _reflPos;

	private readonly float[][] _plateBuf = new float[NumFdnLines][];
	private readonly int[] _platePos = new int[NumFdnLines];
	private readonly float[] _plateLpState = new float[NumFdnLines];
	private readonly float[] _plateLoState = new float[NumFdnLines];

	private readonly float[][] _hallBuf = new float[NumFdnLines][];
	private readonly int[] _hallPos = new int[NumFdnLines];
	private readonly float[] _hallLpState = new float[NumFdnLines];
	private readonly float[] _hallLoState = new float[NumFdnLines];

	private double _lfoPhase;
	private double _modRandTarget = 1.0;
	private double _modRandCurr = 1.0;
	private uint _rng = 0x5A17C391u;
	private float _envAttackState;
	private float _tail1EnvFollower;
	private float _tail2EnvFollower;
	private bool _eqDirty = true;

	public static IReadOnlyList<NeoverbPreset> Presets { get; } = new[]
	{
		new NeoverbPreset
		{
			Name = "Neoverb 默认平衡", Category = "All Purpose",
			BlendX = 0.50, BlendY = 0.45, ReflectionsSpace = 31, ReflectionsTimeMs = 31, ReflectionsSize = 5, ReflectionsDiffusionPct = 100, ReflectionsAnglePct = 40, ReflectionsLowpassHz = 4150,
			PlateSpace = 1.10, Tail1TimeSec = 1.10, Tail1Size = 7, Tail1DiffusionPct = 40, Tail1AttackMs = 25, Tail1CrossoverHz = 560, Tail1HiLoBalance = 0.40, Tail1DampingFreqHz = 4020,
			HallSpace = 2.50, Tail2TimeSec = 2.50, Tail2Size = 11, Tail2DiffusionPct = 30, Tail2AttackMs = 43, Tail2CrossoverHz = 560, Tail2HiLoBalance = 0.60, Tail2DampingFreqHz = 7840,
			ModMode = NeoverbModMode.Random, ModRateHz = 0.48, ModDepthPct = 25, PreDelayMs = 20, SmoothPct = 100, DryWetPct = 32, AutoCutEnabled = true
		},
		new NeoverbPreset
		{
			Name = "清澈人声 Plate", Category = "Vocals",
			BlendX = 0.25, BlendY = 0.78, ReflectionsSpace = 24, ReflectionsTimeMs = 24, ReflectionsSize = 6, ReflectionsDiffusionPct = 85, ReflectionsAnglePct = 35, ReflectionsLowpassHz = 6200,
			Tail1Flavor = NeoverbTail1Flavor.Plate, PlateSpace = 1.45, Tail1TimeSec = 1.45, Tail1Size = 14, Tail1DiffusionPct = 88, Tail1AttackMs = 18, Tail1CrossoverHz = 420, Tail1HiLoBalance = 0.58, Tail1DampingFreqHz = 6800,
			HallSpace = 1.80, Tail2TimeSec = 1.80, Tail2Size = 12, Tail2DiffusionPct = 55, Tail2AttackMs = 35, Tail2DampingFreqHz = 5200,
			ModMode = NeoverbModMode.Sine, ModRateHz = 0.65, ModDepthPct = 32, PreDelayMs = 28, SmoothPct = 85, DryWetPct = 26, AutoCutEnabled = true
		},
		new NeoverbPreset
		{
			Name = "温润录音室 Room", Category = "Spaces",
			BlendX = 0.55, BlendY = 0.25, ReflectionsSpace = 45, ReflectionsTimeMs = 45, ReflectionsSize = 12, ReflectionsDiffusionPct = 76, ReflectionsAnglePct = 55, ReflectionsLowpassHz = 3600,
			Tail1Flavor = NeoverbTail1Flavor.Room, PlateSpace = 0.75, Tail1TimeSec = 0.75, Tail1Size = 9, Tail1DiffusionPct = 70, Tail1AttackMs = 12, Tail1DampingFreqHz = 3400,
			HallFlavor = NeoverbHallFlavor.Room, HallSpace = 0.95, Tail2TimeSec = 0.95, Tail2Size = 10, Tail2DiffusionPct = 65, Tail2AttackMs = 20, Tail2DampingFreqHz = 3100,
			ModMode = NeoverbModMode.Random, ModRateHz = 0.30, ModDepthPct = 15, PreDelayMs = 10, SmoothPct = 60, DryWetPct = 22, AutoCutEnabled = true
		},
		new NeoverbPreset
		{
			Name = "金色音乐厅 Hall", Category = "Spaces",
			BlendX = 0.78, BlendY = 0.82, ReflectionsSpace = 52, ReflectionsTimeMs = 52, ReflectionsSize = 16, ReflectionsDiffusionPct = 92, ReflectionsAnglePct = 48, ReflectionsLowpassHz = 5400,
			PlateSpace = 1.60, Tail1TimeSec = 1.60, Tail1Size = 16, Tail1DiffusionPct = 80, Tail1AttackMs = 28, Tail1DampingFreqHz = 5200,
			HallFlavor = NeoverbHallFlavor.Hall, HallSpace = 3.40, Tail2TimeSec = 3.40, Tail2Size = 26, Tail2DiffusionPct = 75, Tail2AttackMs = 55, Tail2DampingFreqHz = 6400,
			ModMode = NeoverbModMode.Random, ModRateHz = 0.42, ModDepthPct = 38, PreDelayMs = 35, SmoothPct = 90, DryWetPct = 36, AutoCutEnabled = true
		},
		new NeoverbPreset
		{
			Name = "枫丹水殿穹顶", Category = "Experimental",
			BlendX = 0.66, BlendY = 0.72, ReflectionsSpace = 68, ReflectionsTimeMs = 88, ReflectionsSize = 22, ReflectionsDiffusionPct = 95, ReflectionsAnglePct = 64, ReflectionsLowpassHz = 8200,
			PlateSpace = 2.20, Tail1TimeSec = 2.20, Tail1Size = 24, Tail1DiffusionPct = 90, Tail1AttackMs = 42, Tail1DampingFreqHz = 8600,
			HallFlavor = NeoverbHallFlavor.Hall, HallSpace = 5.80, Tail2TimeSec = 5.80, Tail2Size = 34, Tail2DiffusionPct = 88, Tail2AttackMs = 78, Tail2DampingFreqHz = 9200,
			ModMode = NeoverbModMode.Random, ModRateHz = 0.55, ModDepthPct = 48, PreDelayMs = 45, SmoothPct = 95, DryWetPct = 42, AutoCutEnabled = true
		},
		new NeoverbPreset
		{
			Name = "复古木质室内乐 Chamber", Category = "Instrumental",
			BlendX = 0.62, BlendY = 0.58, ReflectionsSpace = 38, ReflectionsTimeMs = 38, ReflectionsSize = 11, ReflectionsDiffusionPct = 82, ReflectionsAnglePct = 45, ReflectionsLowpassHz = 3200,
			Tail1Flavor = NeoverbTail1Flavor.MediumChamber, PlateSpace = 1.05, Tail1TimeSec = 1.05, Tail1Size = 12, Tail1DiffusionPct = 75, Tail1AttackMs = 20, Tail1DampingFreqHz = 3800,
			HallFlavor = NeoverbHallFlavor.Chamber, HallSpace = 1.65, Tail2TimeSec = 1.65, Tail2Size = 18, Tail2DiffusionPct = 68, Tail2AttackMs = 34, Tail2DampingFreqHz = 3600,
			ModMode = NeoverbModMode.Sine, ModRateHz = 0.35, ModDepthPct = 22, PreDelayMs = 16, SmoothPct = 70, DryWetPct = 28, AutoCutEnabled = true
		},
		new NeoverbPreset
		{
			Name = "Fresh Air 空气感", Category = "All Purpose",
			BlendX = 0.38, BlendY = 0.74, ReflectionsSpace = 28, ReflectionsTimeMs = 26, ReflectionsSize = 8, ReflectionsDiffusionPct = 92, ReflectionsAnglePct = 36, ReflectionsLowpassHz = 9800,
			Tail1Flavor = NeoverbTail1Flavor.Plate, PlateSpace = 1.55, Tail1TimeSec = 1.55, Tail1Size = 15, Tail1DiffusionPct = 88, Tail1AttackMs = 15, Tail1HiLoBalance = 0.72, Tail1DampingFreqHz = 11200,
			HallFlavor = NeoverbHallFlavor.Hall, HallSpace = 2.35, Tail2TimeSec = 2.35, Tail2Size = 20, Tail2DiffusionPct = 65, Tail2AttackMs = 30, Tail2HiLoBalance = 0.78, Tail2DampingFreqHz = 12500,
			ModMode = NeoverbModMode.Sine, ModRateHz = 0.58, ModDepthPct = 30, PreDelayMs = 22, SmoothPct = 88, DryWetPct = 29, AutoCutEnabled = true
		},
		new NeoverbPreset
		{
			Name = "Dark & Spacious 深邃空间", Category = "All Purpose",
			BlendX = 0.72, BlendY = 0.84, ReflectionsSpace = 58, ReflectionsTimeMs = 64, ReflectionsSize = 19, ReflectionsDiffusionPct = 86, ReflectionsAnglePct = 72, ReflectionsLowpassHz = 1850,
			Tail1Flavor = NeoverbTail1Flavor.MediumChamber, PlateSpace = 2.10, Tail1TimeSec = 2.10, Tail1Size = 22, Tail1DiffusionPct = 82, Tail1AttackMs = 45, Tail1HiLoBalance = 0.25, Tail1DampingFreqHz = 2200,
			HallFlavor = NeoverbHallFlavor.Hall, HallSpace = 4.40, Tail2TimeSec = 4.40, Tail2Size = 31, Tail2DiffusionPct = 78, Tail2AttackMs = 68, Tail2HiLoBalance = 0.28, Tail2DampingFreqHz = 2400,
			ModMode = NeoverbModMode.Random, ModRateHz = 0.34, ModDepthPct = 36, PreDelayMs = 38, SmoothPct = 95, DryWetPct = 38, AutoCutEnabled = true
		},
		new NeoverbPreset
		{
			Name = "氛围云海 Ambient Pad", Category = "Experimental",
			BlendX = 0.50, BlendY = 0.92, ReflectionsSpace = 80, ReflectionsTimeMs = 115, ReflectionsSize = 28, ReflectionsDiffusionPct = 100, ReflectionsAnglePct = 55, ReflectionsLowpassHz = 6400,
			PlateSpace = 3.60, Tail1TimeSec = 3.60, Tail1Size = 30, Tail1DiffusionPct = 96, Tail1AttackMs = 90, Tail1DampingFreqHz = 7200,
			HallSpace = 7.50, Tail2TimeSec = 7.50, Tail2Size = 38, Tail2DiffusionPct = 94, Tail2AttackMs = 120, Tail2DampingFreqHz = 8400,
			ModMode = NeoverbModMode.Random, ModRateHz = 0.75, ModDepthPct = 65, PreDelayMs = 60, SmoothPct = 100, DryWetPct = 55, AutoCutEnabled = true
		},
		new NeoverbPreset
		{
			Name = "近场桌面自然声场", Category = "Guitar",
			BlendX = 0.48, BlendY = 0.18, ReflectionsSpace = 22, ReflectionsTimeMs = 18, ReflectionsSize = 5, ReflectionsDiffusionPct = 68, ReflectionsAnglePct = 30, ReflectionsLowpassHz = 3800,
			Tail1Flavor = NeoverbTail1Flavor.Room, PlateSpace = 0.55, Tail1TimeSec = 0.55, Tail1Size = 6, Tail1DiffusionPct = 58, Tail1AttackMs = 8, Tail1DampingFreqHz = 3200,
			HallFlavor = NeoverbHallFlavor.Room, HallSpace = 0.70, Tail2TimeSec = 0.70, Tail2Size = 8, Tail2DiffusionPct = 52, Tail2AttackMs = 14, Tail2DampingFreqHz = 3000,
			ModMode = NeoverbModMode.Sine, ModRateHz = 0.25, ModDepthPct = 12, PreDelayMs = 6, SmoothPct = 65, DryWetPct = 18, AutoCutEnabled = true
		}
	};

	public FurinaNeoverbProcessor()
	{
		for (int i = 0; i < 3; i++)
		{
			_preEqFilters[i] = new FurinaPlayerBiquadFilter { Enabled = true };
			_revEqFilters[i] = new FurinaPlayerBiquadFilter { Enabled = true };
		}
		for (int i = 0; i < NumFdnLines; i++)
		{
			_plateBuf[i] = new float[32768];
			_hallBuf[i] = new float[65536];
		}
		Prepare(44100.0);
	}

	public void Prepare(double sampleRate)
	{
		lock (_lock)
		{
			_sampleRate = Math.Max(8000.0, sampleRate);
			int maxPre = Math.Max(4096, (int)(_sampleRate * 1.05) + 64);
			if (_preDelayBufL.Length < maxPre)
			{
				_preDelayBufL = new float[maxPre];
				_preDelayBufR = new float[maxPre];
			}
			int maxRefl = Math.Max(8192, (int)(_sampleRate * 0.40) + 512);
			if (_reflBufL.Length < maxRefl)
			{
				_reflBufL = new float[maxRefl];
				_reflBufR = new float[maxRefl];
			}
			_eqDirty = true;
			RefreshFiltersLocked();
		}
	}

	public void Reset()
	{
		lock (_lock)
		{
			Array.Clear(_preDelayBufL, 0, _preDelayBufL.Length);
			Array.Clear(_preDelayBufR, 0, _preDelayBufR.Length);
			Array.Clear(_reflBufL, 0, _reflBufL.Length);
			Array.Clear(_reflBufR, 0, _reflBufR.Length);
			for (int i = 0; i < NumFdnLines; i++)
			{
				Array.Clear(_plateBuf[i], 0, _plateBuf[i].Length);
				Array.Clear(_hallBuf[i], 0, _hallBuf[i].Length);
				_plateLpState[i] = 0f;
				_hallLpState[i] = 0f;
				_plateLoState[i] = 0f;
				_hallLoState[i] = 0f;
			}
			_preDelayPos = 0;
			_reflPos = 0;
			_envAttackState = 0f;
			_tail1EnvFollower = 0f;
			_tail2EnvFollower = 0f;
			for (int i = 0; i < 3; i++)
			{
				_preEqFilters[i].Reset();
				_revEqFilters[i].Reset();
			}
			_autoCutFilter.Reset();
			_unmaskFilter.Reset();
			_smoothLpFilter.Reset();
			_reflLowpassFilter.Reset();
		}
	}

	public void MarkEqDirty() => _eqDirty = true;

	public void ApplyPreset(NeoverbPreset preset)
	{
		if (preset == null) return;
		BlendX = preset.BlendX;
		BlendY = preset.BlendY;
		ReflectionsEnabled = preset.ReflectionsEnabled;
		PlateEnabled = preset.PlateEnabled;
		HallEnabled = preset.HallEnabled;

		ReflectionsSpace = preset.ReflectionsSpace;
		ReflectionsTimeMs = preset.ReflectionsTimeMs;
		ReflectionsSize = preset.ReflectionsSize;
		ReflectionsDiffusionPct = preset.ReflectionsDiffusionPct;
		ReflectionsAnglePct = preset.ReflectionsAnglePct;
		ReflectionsLowpassHz = preset.ReflectionsLowpassHz;

		Tail1Flavor = preset.Tail1Flavor;
		PlateSpace = preset.PlateSpace;
		Tail1TimeSec = preset.Tail1TimeSec;
		Tail1Size = preset.Tail1Size;
		Tail1DiffusionPct = preset.Tail1DiffusionPct;
		Tail1AttackMs = preset.Tail1AttackMs;
		Tail1CrossoverHz = preset.Tail1CrossoverHz;
		Tail1HiLoBalance = preset.Tail1HiLoBalance;
		Tail1DampingFreqHz = preset.Tail1DampingFreqHz;
		Tail1DampingFactor = preset.Tail1DampingFactor;

		HallFlavor = preset.HallFlavor;
		HallSpace = preset.HallSpace;
		Tail2TimeSec = preset.Tail2TimeSec;
		Tail2Size = preset.Tail2Size;
		Tail2DiffusionPct = preset.Tail2DiffusionPct;
		Tail2AttackMs = preset.Tail2AttackMs;
		Tail2CrossoverHz = preset.Tail2CrossoverHz;
		Tail2HiLoBalance = preset.Tail2HiLoBalance;
		Tail2DampingFreqHz = preset.Tail2DampingFreqHz;
		Tail2DampingFactor = preset.Tail2DampingFactor;

		ModMode = preset.ModMode;
		ModRateHz = preset.ModRateHz;
		ModDepthPct = preset.ModDepthPct;
		PreDelayMs = preset.PreDelayMs;
		SmoothEnabled = preset.SmoothEnabled;
		SmoothPct = preset.SmoothPct;
		DryWetPct = preset.DryWetPct;
		LevelDb = preset.LevelDb;
		AutoCutEnabled = preset.AutoCutEnabled;
		_eqDirty = true;
	}

	/// <summary>
	/// Reverb Assistant 智能辅助建议：根据风格（Vocal / Acoustic / Hall / Ambient / Tight）自动计算混合权重、衰减、高级矩阵与 EQ。
	/// </summary>
	public void ApplyReverbAssistant(string styleKey, string sizeKey = "medium", string toneKey = "clean")
	{
		switch ((styleKey ?? "vocal").Trim().ToLowerInvariant())
		{
			case "vocal":
				BlendX = 0.30; BlendY = 0.72;
				ReflectionsSpace = 26; ReflectionsTimeMs = 26; ReflectionsSize = 6; ReflectionsDiffusionPct = 88;
				Tail1Flavor = NeoverbTail1Flavor.Plate; PlateSpace = 1.35; Tail1TimeSec = 1.35; Tail1Size = 14; Tail1AttackMs = 18;
				HallFlavor = NeoverbHallFlavor.Hall; HallSpace = 1.90; Tail2TimeSec = 1.90; Tail2Size = 15; Tail2AttackMs = 34;
				PreDelayMs = 26; SmoothEnabled = true; SmoothPct = 85; AutoCutEnabled = true;
				ReverbEqGainsDb[0] = -3.5; ReverbEqGainsDb[1] = -0.5; ReverbEqGainsDb[2] = -1.5;
				break;
			case "acoustic":
				BlendX = 0.56; BlendY = 0.42;
				ReflectionsSpace = 40; ReflectionsTimeMs = 40; ReflectionsSize = 10; ReflectionsDiffusionPct = 78;
				Tail1Flavor = NeoverbTail1Flavor.MediumChamber; PlateSpace = 0.95; Tail1TimeSec = 0.95; Tail1Size = 10; Tail1AttackMs = 14;
				HallFlavor = NeoverbHallFlavor.Room; HallSpace = 1.45; Tail2TimeSec = 1.45; Tail2Size = 13; Tail2AttackMs = 24;
				PreDelayMs = 14; SmoothEnabled = true; SmoothPct = 70; AutoCutEnabled = true;
				ReverbEqGainsDb[0] = -2.0; ReverbEqGainsDb[1] = 0.0; ReverbEqGainsDb[2] = 0.5;
				break;
			case "ambient":
				BlendX = 0.52; BlendY = 0.90;
				ReflectionsSpace = 75; ReflectionsTimeMs = 95; ReflectionsSize = 24; ReflectionsDiffusionPct = 98;
				Tail1Flavor = NeoverbTail1Flavor.Plate; PlateSpace = 3.20; Tail1TimeSec = 3.20; Tail1Size = 28; Tail1AttackMs = 75;
				HallFlavor = NeoverbHallFlavor.Hall; HallSpace = 6.80; Tail2TimeSec = 6.80; Tail2Size = 36; Tail2AttackMs = 110;
				PreDelayMs = 45; SmoothEnabled = true; SmoothPct = 100; AutoCutEnabled = true;
				ReverbEqGainsDb[0] = -4.0; ReverbEqGainsDb[1] = 0.0; ReverbEqGainsDb[2] = 1.2;
				break;
			case "tight":
				BlendX = 0.48; BlendY = 0.16;
				ReflectionsSpace = 20; ReflectionsTimeMs = 16; ReflectionsSize = 5; ReflectionsDiffusionPct = 70;
				Tail1Flavor = NeoverbTail1Flavor.Room; PlateSpace = 0.50; Tail1TimeSec = 0.50; Tail1Size = 6; Tail1AttackMs = 8;
				HallFlavor = NeoverbHallFlavor.Room; HallSpace = 0.65; Tail2TimeSec = 0.65; Tail2Size = 7; Tail2AttackMs = 12;
				PreDelayMs = 6; SmoothEnabled = true; SmoothPct = 55; AutoCutEnabled = true;
				ReverbEqGainsDb[0] = -2.5; ReverbEqGainsDb[1] = 0.0; ReverbEqGainsDb[2] = -2.0;
				break;
			default: // hall
				BlendX = 0.74; BlendY = 0.80;
				ReflectionsSpace = 50; ReflectionsTimeMs = 52; ReflectionsSize = 15; ReflectionsDiffusionPct = 90;
				Tail1Flavor = NeoverbTail1Flavor.Plate; PlateSpace = 1.55; Tail1TimeSec = 1.55; Tail1Size = 16; Tail1AttackMs = 26;
				HallFlavor = NeoverbHallFlavor.Hall; HallSpace = 3.10; Tail2TimeSec = 3.10; Tail2Size = 24; Tail2AttackMs = 48;
				PreDelayMs = 30; SmoothEnabled = true; SmoothPct = 88; AutoCutEnabled = true;
				ReverbEqGainsDb[0] = -3.0; ReverbEqGainsDb[1] = -0.5; ReverbEqGainsDb[2] = -1.0;
				break;
		}

		double sizeMult = (sizeKey ?? "medium").ToLowerInvariant() switch
		{
			"small" => 0.65,
			"large" => 1.45,
			_ => 1.0
		};
		PlateSpace = Math.Clamp(PlateSpace * sizeMult, 0.25, 6.0);
		HallSpace = Math.Clamp(HallSpace * sizeMult, 0.45, 12.0);
		Tail1TimeSec = Math.Clamp(PlateSpace, 0.05, 14.0);
		Tail2TimeSec = Math.Clamp(HallSpace, 0.05, 24.0);
		DryWetPct = sizeKey == "large" ? 36.0 : (sizeKey == "small" ? 20.0 : 28.0);

		switch ((toneKey ?? "clean").Trim().ToLowerInvariant())
		{
			case "warm":
			case "dark":
				ReverbEqGainsDb[0] += 1.0;
				ReverbEqGainsDb[2] -= 4.5;
				ReflectionsLowpassHz = 2400.0;
				Tail1DampingFreqHz = 2800.0;
				Tail2DampingFreqHz = 2600.0;
				break;
			case "bright":
				ReverbEqGainsDb[0] -= 2.0;
				ReverbEqGainsDb[2] += 2.5;
				ReflectionsLowpassHz = 8500.0;
				Tail1DampingFreqHz = 9500.0;
				Tail2DampingFreqHz = 11000.0;
				break;
			case "airy":
				ReverbEqGainsDb[0] -= 3.0;
				ReverbEqGainsDb[2] += 4.0;
				ReflectionsLowpassHz = 14000.0;
				Tail1DampingFreqHz = 12000.0;
				Tail2DampingFreqHz = 14000.0;
				break;
			default:
				ReflectionsLowpassHz = 4150.0;
				Tail1DampingFreqHz = 4020.0;
				Tail2DampingFreqHz = 7840.0;
				break;
		}

		ReflectionsEnabled = true;
		PlateEnabled = true;
		HallEnabled = true;
		Enabled = true;
		_eqDirty = true;
	}

	/// <summary>
	/// 计算三角混合垫三个顶点（Top: Reflections, BottomLeft: Plate, BottomRight: Hall）的归一化权重。
	/// </summary>
	public (double ReflWeight, double PlateWeight, double HallWeight) GetBlendWeights()
	{
		double y = Math.Clamp(BlendY, 0.0, 1.0);
		double x = Math.Clamp(BlendX, 0.0, 1.0);
		double wRefl = ReflectionsEnabled ? Math.Clamp(1.0 - y, 0.0, 1.0) : 0.0;
		double wHall = HallEnabled ? Math.Clamp(y * x, 0.0, 1.0) : 0.0;
		double wPlate = PlateEnabled ? Math.Clamp(y * (1.0 - x), 0.0, 1.0) : 0.0;
		double sum = Math.Max(1e-6, wRefl + wPlate + wHall);
		return (wRefl / sum, wPlate / sum, wHall / sum);
	}

	private void RefreshFiltersLocked()
	{
		_preEqFilters[0].FilterType = PreEqLowCutShape ? FurinaPlayerFilterType.HighPass : FurinaPlayerFilterType.LowShelf;
		_preEqFilters[1].FilterType = FurinaPlayerFilterType.Peaking;
		_preEqFilters[2].FilterType = PreEqHighCutShape ? FurinaPlayerFilterType.LowPass : FurinaPlayerFilterType.HighShelf;

		_revEqFilters[0].FilterType = ReverbEqLowCutShape ? FurinaPlayerFilterType.HighPass : FurinaPlayerFilterType.LowShelf;
		_revEqFilters[1].FilterType = FurinaPlayerFilterType.Peaking;
		_revEqFilters[2].FilterType = ReverbEqHighCutShape ? FurinaPlayerFilterType.LowPass : FurinaPlayerFilterType.HighShelf;

		for (int i = 0; i < 3; i++)
		{
			_preEqFilters[i].FrequencyHz = Math.Clamp(PreEqFreqs[i], 20.0, _sampleRate * 0.45);
			_preEqFilters[i].GainDb = Math.Clamp(PreEqGainsDb[i], -24.0, 12.0);
			_preEqFilters[i].Q = Math.Clamp(PreEqQs[i], 0.2, 8.0);
			_preEqFilters[i].UpdateCoefficients(_sampleRate);

			_revEqFilters[i].FrequencyHz = Math.Clamp(ReverbEqFreqs[i], 20.0, _sampleRate * 0.45);
			_revEqFilters[i].GainDb = Math.Clamp(ReverbEqGainsDb[i], -24.0, 12.0);
			_revEqFilters[i].Q = Math.Clamp(ReverbEqQs[i], 0.2, 8.0);
			_revEqFilters[i].UpdateCoefficients(_sampleRate);
		}

		double cutAmt = Math.Clamp(AutoCutAmountPct / 100.0, 0.0, 1.0);
		_autoCutFilter.FilterType = FurinaPlayerFilterType.Peaking;
		_autoCutFilter.FrequencyHz = 310.0;
		_autoCutFilter.GainDb = -4.2 * cutAmt;
		_autoCutFilter.Q = 1.15;
		_autoCutFilter.Enabled = true;
		_autoCutFilter.UpdateCoefficients(_sampleRate);

		_unmaskFilter.FilterType = FurinaPlayerFilterType.Peaking;
		_unmaskFilter.FrequencyHz = 1250.0;
		_unmaskFilter.GainDb = -3.4 * cutAmt;
		_unmaskFilter.Q = 0.95;
		_unmaskFilter.Enabled = true;
		_unmaskFilter.UpdateCoefficients(_sampleRate);

		double smoothNorm = SmoothEnabled ? Math.Clamp(SmoothPct / 100.0, 0.0, 1.0) : 0.0;
		_smoothLpFilter.FilterType = FurinaPlayerFilterType.LowPass;
		_smoothLpFilter.FrequencyHz = 15500.0 - smoothNorm * 8500.0;
		_smoothLpFilter.Q = 0.707;
		_smoothLpFilter.Enabled = true;
		_smoothLpFilter.UpdateCoefficients(_sampleRate);

		_reflLowpassFilter.FilterType = FurinaPlayerFilterType.LowPass;
		_reflLowpassFilter.FrequencyHz = Math.Clamp(ReflectionsLowpassHz, 80.0, _sampleRate * 0.45);
		_reflLowpassFilter.Q = 0.707;
		_reflLowpassFilter.Enabled = true;
		_reflLowpassFilter.UpdateCoefficients(_sampleRate);

		_eqDirty = false;
	}

	public void ProcessInterleaved(float[] buffer, int offset, int count, int channels)
	{
		if (!Enabled || count <= 0 || channels <= 0) return;

		lock (_lock)
		{
			if (_eqDirty) RefreshFiltersLocked();

			double wet = Math.Clamp(DryWetPct / 100.0, 0.0, 1.0);
			if (wet <= 0.0005) return;
			double dry = 1.0 - wet * 0.55;
			double levelGain = Math.Pow(10.0, Math.Clamp(LevelDb, -24.0, 6.0) / 20.0);

			var (wRefl, wPlate, wHall) = GetBlendWeights();

			double srRatio = _sampleRate / 44100.0;
			int preDelaySamples = Math.Clamp((int)(PreDelayMs * 0.001 * _sampleRate), 0, _preDelayBufL.Length - 2);

			double reflTimeFactor = Math.Clamp(ReflectionsTimeMs / 31.0, 0.25, 3.5);
			double reflSizeFactor = 0.65 + (Math.Clamp(ReflectionsSize, 4.0, 35.0) - 4.0) / 31.0 * 0.95;
			double reflScale = (0.45 + Math.Clamp(ReflectionsSpace / 100.0, 0.0, 1.0) * 1.15) * (0.5 + 0.5 * Math.Sqrt(reflTimeFactor * reflSizeFactor));
			double reflDiffGain = 0.16 + Math.Clamp(ReflectionsDiffusionPct / 100.0, 0.0, 1.0) * 0.12;
			double angleSpread = Math.Clamp(ReflectionsAnglePct / 100.0, 0.0, 1.0);

			double t1FlavorScale = Tail1Flavor switch
			{
				NeoverbTail1Flavor.Room => 0.72,
				NeoverbTail1Flavor.MediumChamber => 0.88,
				_ => 1.00
			};
			double tail1Decay = Math.Clamp(Tail1TimeSec, 0.05, 14.0);
			double tail1SizeScale = (0.75 + Math.Clamp(Tail1Size / 40.0, 0.1, 1.0) * 0.65) * t1FlavorScale;
			double avgPlateLen = 2088.0 * srRatio * tail1SizeScale;
			float plateFb = (float)Math.Clamp(Math.Pow(0.001, avgPlateLen / (tail1Decay * _sampleRate)), 0.30, 0.972);
			float plateDampCoeff = ComputeDampingCoeff(Tail1DampingFreqHz, Tail1DampingFactor, Tail1HiLoBalance, _sampleRate);
			float plateDiffMix = (float)(0.25 + 0.75 * Math.Clamp(Tail1DiffusionPct / 100.0, 0.0, 1.0));
			float plateAttackCoef = 1.0f / Math.Max(1f, (float)(Tail1AttackMs * 0.001 * _sampleRate));

			double flavorScale = HallFlavor switch
			{
				NeoverbHallFlavor.Room => 0.62,
				NeoverbHallFlavor.Chamber => 0.80,
				_ => 1.05
			};
			double tail2Decay = Math.Clamp(Tail2TimeSec, 0.05, 24.0);
			double tail2SizeScale = (0.70 + Math.Clamp(Tail2Size / 40.0, 0.1, 1.0) * 0.75) * flavorScale;
			double avgHallLen = 2984.0 * srRatio * tail2SizeScale;
			float hallFb = (float)Math.Clamp(Math.Pow(0.001, avgHallLen / (tail2Decay * _sampleRate)), 0.35, 0.982);
			float hallDampCoeff = ComputeDampingCoeff(Tail2DampingFreqHz, Tail2DampingFactor, Tail2HiLoBalance, _sampleRate);
			float hallDiffMix = (float)(0.25 + 0.75 * Math.Clamp(Tail2DiffusionPct / 100.0, 0.0, 1.0));
			float hallAttackCoef = 1.0f / Math.Max(1f, (float)(Tail2AttackMs * 0.001 * _sampleRate));

			double modDepth = Math.Clamp(ModDepthPct / 100.0, 0.0, 1.25) * 14.0 * srRatio;
			double modInc = 2.0 * Math.PI * Math.Clamp(ModRateHz, 0.05, 5.0) / _sampleRate;
			double smoothNorm = SmoothEnabled ? Math.Clamp(SmoothPct / 100.0, 0.0, 1.0) : 0.0;

			int preLen = _preDelayBufL.Length;
			int reflLen = _reflBufL.Length;

			for (int i = offset; i < offset + count; i += channels)
			{
				float inL = buffer[i];
				float inR = channels > 1 && i + 1 < offset + count ? buffer[i + 1] : inL;

				// 1. Pre EQ + Auto Cut on reverb send
				float sendL = inL;
				float sendR = inR;
				if (PreEqEnabled)
				{
					for (int b = 0; b < 3; b++)
					{
						sendL = _preEqFilters[b].ProcessSample(sendL, 0);
						sendR = _preEqFilters[b].ProcessSample(sendR, 1);
					}
				}
				if (AutoCutEnabled && AutoCutAmountPct > 0.5)
				{
					sendL = _autoCutFilter.ProcessSample(sendL, 0);
					sendR = _autoCutFilter.ProcessSample(sendR, 1);
				}

				// 2. Smooth transient ducking/softening on reverb input
				if (smoothNorm > 0.01)
				{
					float peak = Math.Max(Math.Abs(sendL), Math.Abs(sendR));
					_envAttackState = _envAttackState * 0.992f + peak * 0.008f;
					float crest = peak / Math.Max(0.002f, _envAttackState);
					if (crest > 2.2f)
					{
						float soft = 1.0f / (1.0f + (float)smoothNorm * 0.35f * (crest - 2.2f));
						sendL *= soft;
						sendR *= soft;
					}
					sendL = _smoothLpFilter.ProcessSample(sendL, 0);
					sendR = _smoothLpFilter.ProcessSample(sendR, 1);
				}

				// 3. Pre-Delay
				_preDelayBufL[_preDelayPos] = sendL;
				_preDelayBufR[_preDelayPos] = sendR;
				int readPd = _preDelayPos - preDelaySamples;
				if (readPd < 0) readPd += preLen;
				float pdL = _preDelayBufL[readPd];
				float pdR = _preDelayBufR[readPd];
				_preDelayPos = (_preDelayPos + 1) % preLen;

				// Modulation LFO
				_lfoPhase += modInc;
				if (_lfoPhase >= 2.0 * Math.PI)
				{
					_lfoPhase -= 2.0 * Math.PI;
					_rng ^= _rng << 13;
					_rng ^= _rng >> 17;
					_rng ^= _rng << 5;
					_modRandTarget = ((_rng & 0xFFFF) / 32768.0) - 1.0;
				}
				_modRandCurr = _modRandCurr * 0.9992 + _modRandTarget * 0.0008;
				double lfoVal = ModMode == NeoverbModMode.Sine ? Math.Sin(_lfoPhase) : _modRandCurr;

				// 4. Engine A: Early Reflections (multi-tap + Angle + Lowpass)
				float reflOutL = 0f, reflOutR = 0f;
				_reflBufL[_reflPos] = pdL;
				_reflBufR[_reflPos] = pdR;
				if (ReflectionsEnabled && wRefl > 0.0001)
				{
					for (int t = 0; t < ReflTapsL.Length; t++)
					{
						double angMul = 1.0 + (t % 2 == 0 ? angleSpread * 0.14 : -angleSpread * 0.10);
						int offL = (int)(ReflTapsL[t] * srRatio * reflScale * angMul);
						int offR = (int)(ReflTapsR[t] * srRatio * reflScale / angMul);
						int idxL = (_reflPos - offL) % reflLen; if (idxL < 0) idxL += reflLen;
						int idxR = (_reflPos - offR) % reflLen; if (idxR < 0) idxR += reflLen;
						float g = (float)(reflDiffGain / (1.0 + t * 0.28));
						reflOutL += _reflBufL[idxL] * g;
						reflOutR += _reflBufR[idxR] * g;
					}
					reflOutL = _reflLowpassFilter.ProcessSample(reflOutL, 0);
					reflOutR = _reflLowpassFilter.ProcessSample(reflOutR, 1);
				}
				_reflPos = (_reflPos + 1) % reflLen;

				// 5. Engine B: Tail 1 (Plate / Room / M.Chamber 4x4 Hadamard FDN + Attack)
				float plateOutL = 0f, plateOutR = 0f;
				if (PlateEnabled && wPlate > 0.0001)
				{
					float pt0 = ReadFdnLine(_plateBuf[0], _platePos[0], (int)(PlatePrimeSamples[0] * srRatio * tail1SizeScale));
					float pt1 = ReadFdnLine(_plateBuf[1], _platePos[1], (int)(PlatePrimeSamples[1] * srRatio * tail1SizeScale));
					float pt2 = ReadFdnLine(_plateBuf[2], _platePos[2], (int)(PlatePrimeSamples[2] * srRatio * tail1SizeScale + lfoVal * modDepth * 0.6));
					float pt3 = ReadFdnLine(_plateBuf[3], _platePos[3], (int)(PlatePrimeSamples[3] * srRatio * tail1SizeScale - lfoVal * modDepth * 0.6));
					HadamardMix(pdL * 0.35f, pdR * 0.35f, plateFb, plateDampCoeff, plateDiffMix,
						ref pt0, ref pt1, ref pt2, ref pt3,
						_plateBuf, _platePos, _plateLpState);

					float inMag1 = Math.Max(Math.Abs(pdL), Math.Abs(pdR));
					_tail1EnvFollower = _tail1EnvFollower + (inMag1 > _tail1EnvFollower ? plateAttackCoef : 0.002f) * (inMag1 > 0.0001f ? 1f : 0f);
					float att1 = Tail1AttackMs <= 0.5 ? 1f : Math.Clamp(0.25f + Math.Min(1f, _tail1EnvFollower * 12f) * 0.75f, 0.25f, 1f);
					plateOutL = (pt0 + pt2) * 0.52f * att1;
					plateOutR = (pt1 + pt3) * 0.52f * att1;
				}

				// 6. Engine C: Tail 2 (Hall / L.Chamber / Room 4x4 Hadamard FDN + Attack)
				float hallOutL = 0f, hallOutR = 0f;
				if (HallEnabled && wHall > 0.0001)
				{
					float ht0 = ReadFdnLine(_hallBuf[0], _hallPos[0], (int)(HallPrimeSamples[0] * srRatio * tail2SizeScale + lfoVal * modDepth));
					float ht1 = ReadFdnLine(_hallBuf[1], _hallPos[1], (int)(HallPrimeSamples[1] * srRatio * tail2SizeScale - lfoVal * modDepth * 0.8));
					float ht2 = ReadFdnLine(_hallBuf[2], _hallPos[2], (int)(HallPrimeSamples[2] * srRatio * tail2SizeScale));
					float ht3 = ReadFdnLine(_hallBuf[3], _hallPos[3], (int)(HallPrimeSamples[3] * srRatio * tail2SizeScale + lfoVal * modDepth * 0.5));
					HadamardMix(pdL * 0.35f, pdR * 0.35f, hallFb, hallDampCoeff, hallDiffMix,
						ref ht0, ref ht1, ref ht2, ref ht3,
						_hallBuf, _hallPos, _hallLpState);

					float inMag2 = Math.Max(Math.Abs(pdL), Math.Abs(pdR));
					_tail2EnvFollower = _tail2EnvFollower + (inMag2 > _tail2EnvFollower ? hallAttackCoef : 0.002f) * (inMag2 > 0.0001f ? 1f : 0f);
					float att2 = Tail2AttackMs <= 0.5 ? 1f : Math.Clamp(0.25f + Math.Min(1f, _tail2EnvFollower * 12f) * 0.75f, 0.25f, 1f);
					hallOutL = (ht0 - ht3) * 0.52f * att2;
					hallOutR = (ht1 + ht2) * 0.52f * att2;
				}

				// 7. Triangular Blend Pad mix
				float wetL = (float)(reflOutL * wRefl + plateOutL * wPlate + hallOutL * wHall);
				float wetR = (float)(reflOutR * wRefl + plateOutR * wPlate + hallOutR * wHall);

				// 8. Reverb EQ + Unmask shaping on wet signal
				if (ReverbEqEnabled)
				{
					for (int b = 0; b < 3; b++)
					{
						wetL = _revEqFilters[b].ProcessSample(wetL, 0);
						wetR = _revEqFilters[b].ProcessSample(wetR, 1);
					}
				}
				if (UnmaskEnabled)
				{
					wetL = _unmaskFilter.ProcessSample(wetL, 0);
					wetR = _unmaskFilter.ProcessSample(wetR, 1);
				}

				float outL = (float)((inL * dry + wetL * wet) * levelGain);
				float outR = (float)((inR * dry + wetR * wet) * levelGain);
				buffer[i] = Math.Clamp(outL, -1.5f, 1.5f);
				if (channels > 1 && i + 1 < offset + count)
				{
					buffer[i + 1] = Math.Clamp(outR, -1.5f, 1.5f);
				}
			}
		}
	}

	private static float ComputeDampingCoeff(double dampFreqHz, double dampFactor, double hiLoBalance, double sampleRate)
	{
		double normFreq = Math.Clamp(dampFreqHz / Math.Max(8000.0, sampleRate * 0.5), 0.02, 0.96);
		double factorNorm = Math.Clamp((11.5 - dampFactor) / 10.5, 0.1, 1.0);
		double balOffset = (0.5 - Math.Clamp(hiLoBalance, 0.0, 1.0)) * 0.25;
		return (float)Math.Clamp((1.0 - normFreq) * 0.65 * factorNorm + balOffset, 0.05, 0.85);
	}

	private static float ReadFdnLine(float[] line, int writePos, int delaySamples)
	{
		int len = line.Length;
		int d = Math.Clamp(delaySamples, 8, len - 2);
		int r = writePos - d;
		if (r < 0) r += len;
		return line[r];
	}

	private static void HadamardMix(
		float inL, float inR, float fb, float damp, float diffMix,
		ref float t0, ref float t1, ref float t2, ref float t3,
		float[][] bufs, int[] pos, float[] lp)
	{
		lp[0] = lp[0] * damp + t0 * (1f - damp);
		lp[1] = lp[1] * damp + t1 * (1f - damp);
		lp[2] = lp[2] * damp + t2 * (1f - damp);
		lp[3] = lp[3] * damp + t3 * (1f - damp);

		float x0 = lp[0], x1 = lp[1], x2 = lp[2], x3 = lp[3];
		const float inv2 = 0.5f;
		float h0 = (x0 + x1 + x2 + x3) * inv2;
		float h1 = (x0 - x1 + x2 - x3) * inv2;
		float h2 = (x0 + x1 - x2 - x3) * inv2;
		float h3 = (x0 - x1 - x2 + x3) * inv2;

		float m0 = (x0 * (1f - diffMix) + h0 * diffMix) * fb;
		float m1 = (x1 * (1f - diffMix) + h1 * diffMix) * fb;
		float m2 = (x2 * (1f - diffMix) + h2 * diffMix) * fb;
		float m3 = (x3 * (1f - diffMix) + h3 * diffMix) * fb;

		WriteLine(bufs[0], ref pos[0], m0 + inL);
		WriteLine(bufs[1], ref pos[1], m1 + inR);
		WriteLine(bufs[2], ref pos[2], m2 + inL);
		WriteLine(bufs[3], ref pos[3], m3 + inR);
	}

	private static void WriteLine(float[] line, ref int pos, float val)
	{
		line[pos] = Math.Clamp(val, -2f, 2f);
		pos = (pos + 1) % line.Length;
	}
}
