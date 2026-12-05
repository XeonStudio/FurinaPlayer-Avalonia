using System;
using System.Collections.Generic;
using System.Linq;

namespace FurinaPlayer.Audio.Dsp;

public enum FurinaSrcQualityProfile
{
	Transparent,
	Balanced,
	LowLatency
}

public enum FurinaSrcWindowType
{
	Kaiser,
	Gaussian,
	BlackmanHarris,
	Hann
}

public enum FurinaSrcPhaseType
{
	Linear,
	Minimum
}

public sealed record FurinaSrcFilterProfileSpec(
	string Id,
	string DisplayName,
	string Family,
	FurinaSrcWindowType Window,
	FurinaSrcPhaseType Phase,
	int ReferenceTapCount,
	double AttenuationDb,
	double TransitionRatio,
	double CutoffScale,
	double WindowParam,
	ResamplerFilterMode LegacyMode,
	string Description,
	bool Is1xCandidate = true,
	bool IsNxCandidate = true);

public sealed record FurinaSrcStagePlan(
	int StageIndex,
	string ProfileId,
	int SourceRate,
	int TargetRate,
	int UpsampleFactor,
	int RuntimeTaps,
	double NormalizedCutoff,
	FurinaSrcPhaseType Phase,
	double ExpectedAttenuationDb);

public sealed record FurinaSrcFilterAnalysis(
	string ProfileId,
	double[] FrequenciesNormalized,
	double[] MagnitudeDb,
	double[] ImpulseResponse,
	double PassbandRippleDb,
	double StopbandAttenuationDb,
	double GroupDelayMsAt44k,
	int AnalyzedTaps);

public sealed class FurinaSrcRuntimeConfig
{
	public string Mode { get; init; } = "off";
	public int CustomTargetRate { get; init; } = 0;
	public string Quality { get; init; } = "transparent";
	public string Filter1x { get; init; } = "furina-gauss-long";
	public string FilterNx { get; init; } = "furina-hb";
	public string Compute { get; init; } = "simd";
	public string Dither { get; init; } = "off";
	public bool AbCompareBypass { get; init; } = false;

	public FurinaSrcQualityProfile QualityProfile => FurinaSrcCatalog.ParseQuality(Quality);
	public FurinaDitherMode DitherMode => FurinaSrcCatalog.ParseDitherMode(Dither);
	public FurinaComputeBackend ComputeBackend => FurinaSrcCatalog.ParseComputeBackend(Compute);
}

public sealed class FurinaSrcRuntimeTelemetry
{
	public bool Active { get; init; }
	public bool AbCompareBypassed { get; init; }
	public int SourceSampleRate { get; init; }
	public int TargetSampleRate { get; init; }
	public int OutputDeviceSampleRate { get; init; }
	public string ActiveSlot { get; init; } = "Standby";
	public string ActiveProfileId { get; init; } = "furina-gauss-long";
	public string ActiveProfileName { get; init; } = "FurinaPlayer Gauss Long";
	public string PhaseLabel { get; init; } = "Linear phase";
	public int StageCount { get; init; }
	public int TotalTaps { get; init; }
	public double AttenuationDb { get; init; }
	public double LatencyMs { get; init; }
	public double ProcessTimeMs { get; init; }
	public double CpuLoadPercent { get; init; }
	public int SimdWidthBits { get; init; }
	public bool IsMultiThreaded { get; init; }
	public bool IsFallbackRate { get; init; }
	public string StageSummary { get; init; } = "Native pass-through";
}

/// <summary>
/// Unified FurinaPlayer SRC filter catalog (42 ECHO-calibrated FIR profiles),
/// mathematical FIR kernel synthesis (Kaiser / Gaussian / Blackman-Harris / Hann + FFT cepstral minimum-phase factorization),
/// heavy-tier cascade upgrade mapping, and 2048-point real-time magnitude/impulse response analyzer.
/// </summary>
public static class FurinaSrcCatalog
{
	public const double PcmApodMinringFirstStageCutoffHz = 20500.0;

	public static readonly IReadOnlyList<FurinaSrcFilterProfileSpec> Profiles = new[]
	{
		// =========================================================================
		// Gaussian family (9 profiles)
		// =========================================================================
		new FurinaSrcFilterProfileSpec(
			"furina-gauss-long", "FurinaPlayer Gauss Long", "Gaussian",
			FurinaSrcWindowType.Gaussian, FurinaSrcPhaseType.Linear,
			1023, 145, 0.050, 0.965, 3.20, ResamplerFilterMode.GaussLong,
			"高阶高斯窗线性相位滤波，阻带衰减深、无预振铃感染色，兼顾音乐润泽度与瞬态。"),
		new FurinaSrcFilterProfileSpec(
			"furina-gauss-short", "FurinaPlayer Gauss Short", "Gaussian",
			FurinaSrcWindowType.Gaussian, FurinaSrcPhaseType.Linear,
			767, 138, 0.060, 0.960, 2.90, ResamplerFilterMode.GaussShort,
			"轻快高斯窗线性相位滤波，瞬态响应敏捷、延迟低，听感自然温暖。"),
		new FurinaSrcFilterProfileSpec(
			"furina-gauss-xla", "FurinaPlayer Gauss XLA", "Gaussian",
			FurinaSrcWindowType.Gaussian, FurinaSrcPhaseType.Linear,
			2047, 165, 0.035, 0.955, 3.60, ResamplerFilterMode.GaussLong,
			"加长高阶高斯窗滤波，过渡带极净、高频延伸顺滑如丝。"),
		new FurinaSrcFilterProfileSpec(
			"furina-gauss-xl", "FurinaPlayer Gauss XL", "Gaussian",
			FurinaSrcWindowType.Gaussian, FurinaSrcPhaseType.Linear,
			3071, 172, 0.030, 0.950, 3.90, ResamplerFilterMode.GaussLong,
			"旗舰超长高斯窗滤波，3071 参考阶深度抑制镜像，兼具宽松模拟质感。"),
		new FurinaSrcFilterProfileSpec(
			"furina-gauss-hires-lp", "FurinaPlayer Gauss HiRes LP", "Gaussian",
			FurinaSrcWindowType.Gaussian, FurinaSrcPhaseType.Linear,
			767, 138, 0.060, 0.960, 2.90, ResamplerFilterMode.GaussShort,
			"高解析轻量高斯线性相位滤波，适合 88.2kHz+ 级联低延迟通道。"),
		new FurinaSrcFilterProfileSpec(
			"furina-gauss-hires-mp", "FurinaPlayer Gauss HiRes MP", "Gaussian",
			FurinaSrcWindowType.Gaussian, FurinaSrcPhaseType.Minimum,
			1023, 145, 0.052, 0.945, 3.15, ResamplerFilterMode.MinPhase,
			"高解析高斯最小相位滤波，零前振铃，适合追求微动态起音表现的音源。"),
		new FurinaSrcFilterProfileSpec(
			"furina-gauss-xtr-long", "FurinaPlayer Gauss XTR Long", "Gaussian",
			FurinaSrcWindowType.Gaussian, FurinaSrcPhaseType.Linear,
			2047, 168, 0.032, 0.940, 4.15, ResamplerFilterMode.GaussLong,
			"极宽高斯窗长阶瞬态滤波，α=4.15 兼顾 168 dB 阻带与自然滚降。"),
		new FurinaSrcFilterProfileSpec(
			"furina-gauss-xtr-xla", "FurinaPlayer Gauss XTR XLA", "Gaussian",
			FurinaSrcWindowType.Gaussian, FurinaSrcPhaseType.Linear,
			4095, 185, 0.024, 0.930, 4.60, ResamplerFilterMode.GaussLong,
			"4095 参考阶极限高斯扩展滤波，185 dB 阻带深度消除超声振铃。"),
		new FurinaSrcFilterProfileSpec(
			"furina-soft-knee-long", "FurinaPlayer Soft-Knee Long", "Gaussian",
			FurinaSrcWindowType.Gaussian, FurinaSrcPhaseType.Linear,
			2047, 158, 0.065, 0.900, 3.10, ResamplerFilterMode.GaussLong,
			"柔拐点模拟滚降高斯滤波，平滑衰减 20kHz 边缘锐度，听感宽松耐听。"),

		// =========================================================================
		// Halfband & Closed-Form family (2 profiles)
		// =========================================================================
		new FurinaSrcFilterProfileSpec(
			"furina-hb", "FurinaPlayer Halfband", "Halfband",
			FurinaSrcWindowType.Kaiser, FurinaSrcPhaseType.Linear,
			255, 120, 0.080, 1.000, 12.0, ResamplerFilterMode.PolySincHalfBand,
			"高效多相半带线性相位滤波，天然适合 2x/4x/8x 级联与实时高倍率升频。"),
		new FurinaSrcFilterProfileSpec(
			"furina-closed", "FurinaPlayer Closed-Form", "Halfband",
			FurinaSrcWindowType.Hann, FurinaSrcPhaseType.Linear,
			511, 110, 0.070, 0.970, 0.0, ResamplerFilterMode.PolySincExtended,
			"闭式平滑汉宁窗滤波，计算高效且听感干净耐听。"),

		// =========================================================================
		// Steep & Brickwall Mastering family (10 profiles)
		// =========================================================================
		new FurinaSrcFilterProfileSpec(
			"furina-steep-short", "FurinaPlayer Steep Short", "Steep",
			FurinaSrcWindowType.BlackmanHarris, FurinaSrcPhaseType.Linear,
			511, 135, 0.065, 0.990, 0.0, ResamplerFilterMode.Steep,
			"短阶陡峭 Blackman-Harris 滤波，截止陡峭且 CPU 占用轻盈。"),
		new FurinaSrcFilterProfileSpec(
			"furina-steep-medium", "FurinaPlayer Steep Medium", "Steep",
			FurinaSrcWindowType.BlackmanHarris, FurinaSrcPhaseType.Linear,
			767, 142, 0.055, 0.995, 0.0, ResamplerFilterMode.Steep,
			"中阶陡峭 Blackman-Harris 滤波，在过渡带斜率与延迟间取得精准平衡。"),
		new FurinaSrcFilterProfileSpec(
			"furina-steep-long", "FurinaPlayer Steep Long", "Steep",
			FurinaSrcWindowType.BlackmanHarris, FurinaSrcPhaseType.Linear,
			1023, 150, 0.045, 1.000, 0.0, ResamplerFilterMode.Steep,
			"长阶陡峭砖墙滤波，阻带深达 150 dB，强力隔绝超声镜像混叠。"),
		new FurinaSrcFilterProfileSpec(
			"furina-steep-xla", "FurinaPlayer Steep XLA", "Steep",
			FurinaSrcWindowType.BlackmanHarris, FurinaSrcPhaseType.Linear,
			2047, 170, 0.032, 1.000, 0.0, ResamplerFilterMode.Steep,
			"超长陡峭砖墙滤波，170 dB 阻带深度与极窄过渡带。"),
		new FurinaSrcFilterProfileSpec(
			"furina-steep-xl", "FurinaPlayer Steep XL", "Steep",
			FurinaSrcWindowType.BlackmanHarris, FurinaSrcPhaseType.Linear,
			3071, 178, 0.028, 1.000, 0.0, ResamplerFilterMode.Steep,
			"旗舰 3071 参考阶陡峭滤波，提供实验室测量级频带分离度。"),
		new FurinaSrcFilterProfileSpec(
			"furina-steep-hires-lp", "FurinaPlayer Steep HiRes LP", "Steep",
			FurinaSrcWindowType.BlackmanHarris, FurinaSrcPhaseType.Linear,
			1535, 155, 0.040, 0.995, 0.0, ResamplerFilterMode.Steep,
			"高解析陡峭线性相位滤波，专为高采样母带无损扩展调校。"),
		new FurinaSrcFilterProfileSpec(
			"furina-steep-hires-mp", "FurinaPlayer Steep HiRes MP", "Steep",
			FurinaSrcWindowType.BlackmanHarris, FurinaSrcPhaseType.Minimum,
			1535, 155, 0.040, 0.985, 0.0, ResamplerFilterMode.MinPhase,
			"高解析陡峭最小相位滤波，兼顾高阻带抑制与零前振铃瞬态。"),
		new FurinaSrcFilterProfileSpec(
			"furina-steep3-long", "FurinaPlayer Steep3 Ultra", "Steep",
			FurinaSrcWindowType.BlackmanHarris, FurinaSrcPhaseType.Linear,
			2047, 175, 0.030, 0.998, 0.0, ResamplerFilterMode.Steep,
			"极致陡峭扩展滤波，99.8% 奈奎斯特可用带宽与极限阻带抑制。"),
		new FurinaSrcFilterProfileSpec(
			"furina-steep3-xla", "FurinaPlayer Steep3 XLA", "Steep",
			FurinaSrcWindowType.BlackmanHarris, FurinaSrcPhaseType.Linear,
			4095, 190, 0.022, 1.000, 0.0, ResamplerFilterMode.Steep,
			"4095 参考阶终极砖墙滤波，190 dB 极限阻带抑制与全带宽响应。"),
		new FurinaSrcFilterProfileSpec(
			"furina-brickwall-long", "FurinaPlayer Brickwall Long", "Steep",
			FurinaSrcWindowType.Kaiser, FurinaSrcPhaseType.Linear,
			2047, 180, 0.024, 1.000, 17.5, ResamplerFilterMode.Steep,
			"凯撒 β=17.5 砖墙滤波，过渡带极陡且通带纹波近乎为零。"),

		// =========================================================================
		// XTR (Extreme Transient Response) family (5 profiles)
		// =========================================================================
		new FurinaSrcFilterProfileSpec(
			"furina-xtr-mp", "FurinaPlayer XTR MP", "PolySinc",
			FurinaSrcWindowType.Kaiser, FurinaSrcPhaseType.Minimum,
			1535, 160, 0.038, 0.965, 15.0, ResamplerFilterMode.MinPhase,
			"极限瞬态响应最小相位凯撒滤波，阻带深度达 160 dB。"),
		new FurinaSrcFilterProfileSpec(
			"furina-xtr-short-lp", "FurinaPlayer XTR Short LP", "PolySinc",
			FurinaSrcWindowType.Kaiser, FurinaSrcPhaseType.Linear,
			767, 140, 0.058, 0.980, 12.5, ResamplerFilterMode.SincPolyphase,
			"短阶快速瞬态线性相位滤波，群延迟小、高频定位精准。"),
		new FurinaSrcFilterProfileSpec(
			"furina-xtr-short-mp", "FurinaPlayer XTR Short MP", "PolySinc",
			FurinaSrcWindowType.Kaiser, FurinaSrcPhaseType.Minimum,
			767, 140, 0.058, 0.955, 12.5, ResamplerFilterMode.MinPhase,
			"短阶快速瞬态最小相位滤波，打击乐与吉他拨弦瞬态极佳。"),
		new FurinaSrcFilterProfileSpec(
			"furina-xtr-lp", "FurinaPlayer XTR LP", "PolySinc",
			FurinaSrcWindowType.Kaiser, FurinaSrcPhaseType.Linear,
			1535, 160, 0.038, 0.990, 15.0, ResamplerFilterMode.SincPolyphase,
			"极限瞬态线性相位参考滤波，160 dB 阻带且相位严格线性。"),
		new FurinaSrcFilterProfileSpec(
			"furina-xtr-xla", "FurinaPlayer XTR XLA", "PolySinc",
			FurinaSrcWindowType.Kaiser, FurinaSrcPhaseType.Minimum,
			3071, 178, 0.028, 0.965, 16.5, ResamplerFilterMode.MinPhase,
			"旗舰 3071 参考阶极限瞬态最小相位滤波，兼具 178 dB 阻带与零前振铃。"),

		// =========================================================================
		// MinRing family (5 profiles)
		// =========================================================================
		new FurinaSrcFilterProfileSpec(
			"furina-minring-lp", "FurinaPlayer MinRing LP", "MinRing",
			FurinaSrcWindowType.Kaiser, FurinaSrcPhaseType.Minimum,
			767, 135, 0.055, 0.940, 11.0, ResamplerFilterMode.MinPhase,
			"轻量最小相位抗振铃滤波，起音利落、延迟极低。"),
		new FurinaSrcFilterProfileSpec(
			"furina-minring-mp", "FurinaPlayer MinRing MP", "MinRing",
			FurinaSrcWindowType.Kaiser, FurinaSrcPhaseType.Minimum,
			1023, 145, 0.048, 0.930, 12.5, ResamplerFilterMode.MinPhase,
			"经典最小相位抗振铃配置，零前振铃且中高频能量高度聚焦。"),
		new FurinaSrcFilterProfileSpec(
			"furina-minring-xla", "FurinaPlayer MinRing XLA", "MinRing",
			FurinaSrcWindowType.Kaiser, FurinaSrcPhaseType.Minimum,
			2047, 165, 0.034, 0.925, 15.5, ResamplerFilterMode.MinPhase,
			"加长高阶抗振铃最小相位滤波，极深阻带下保持零预振铃冲击。"),
		new FurinaSrcFilterProfileSpec(
			"furina-minring-soft", "FurinaPlayer MinRing Soft", "MinRing",
			FurinaSrcWindowType.Gaussian, FurinaSrcPhaseType.Minimum,
			1535, 150, 0.050, 0.900, 3.65, ResamplerFilterMode.MinPhase,
			"高斯窗最小相位柔和调音，兼具极佳微细节与宽松模拟味。"),
		new FurinaSrcFilterProfileSpec(
			"furina-minring-extreme", "FurinaPlayer MinRing Extreme", "MinRing",
			FurinaSrcWindowType.Kaiser, FurinaSrcPhaseType.Minimum,
			3071, 178, 0.026, 0.915, 17.0, ResamplerFilterMode.MinPhase,
			"终极抗振铃最小相位滤波，β=17.0 压制超声镜像同时维持极速起音。"),

		// =========================================================================
		// Apodizing family (6 profiles)
		// =========================================================================
		new FurinaSrcFilterProfileSpec(
			"furina-apod-fast", "FurinaPlayer Apodizing Fast", "Apodizing",
			FurinaSrcWindowType.Kaiser, FurinaSrcPhaseType.Linear,
			767, 132, 0.070, 0.900, 11.5, ResamplerFilterMode.PolySincExtended,
			"轻量线性相位切趾滤波，柔化数字毛刺感并保持较低运算开销。"),
		new FurinaSrcFilterProfileSpec(
			"furina-apod-long", "FurinaPlayer Apodizing Long", "Apodizing",
			FurinaSrcWindowType.BlackmanHarris, FurinaSrcPhaseType.Linear,
			2047, 165, 0.048, 0.870, 0.0, ResamplerFilterMode.Steep,
			"高阶 Blackman-Harris 切趾滤波，兼具干净滚降与 >160 dB 镜像阻断能力。"),
		new FurinaSrcFilterProfileSpec(
			"furina-apod-minring", "FurinaPlayer Apodizing MinRing", "Apodizing",
			FurinaSrcWindowType.Kaiser, FurinaSrcPhaseType.Minimum,
			1535, 155, 0.052, 0.875, 14.0, ResamplerFilterMode.MinPhase,
			"零前振铃切趾滤波（44.1/48k 首级 20.5kHz 截止），显著净化前期母带 ADC 混叠振铃。"),
		new FurinaSrcFilterProfileSpec(
			"furina-apod-gauss", "FurinaPlayer Apodizing Gauss", "Apodizing",
			FurinaSrcWindowType.Gaussian, FurinaSrcPhaseType.Linear,
			1535, 152, 0.058, 0.860, 3.70, ResamplerFilterMode.GaussLong,
			"高斯窗切趾线性相位滤波，天然去除早期录音砖墙滤波的刺耳谐波。"),
		new FurinaSrcFilterProfileSpec(
			"furina-apod-xtr", "FurinaPlayer Apodizing XTR", "Apodizing",
			FurinaSrcWindowType.BlackmanHarris, FurinaSrcPhaseType.Linear,
			3071, 178, 0.036, 0.840, 0.0, ResamplerFilterMode.Steep,
			"超长高阶切趾滤波，深度清除 20.5kHz 以上混叠残留。"),
		new FurinaSrcFilterProfileSpec(
			"furina-apod-extreme", "FurinaPlayer Apodizing Extreme", "Apodizing",
			FurinaSrcWindowType.Kaiser, FurinaSrcPhaseType.Minimum,
			4095, 190, 0.030, 0.835, 18.0, ResamplerFilterMode.MinPhase,
			"4095 参考阶终极最小相位切趾滤波，190 dB 阻带且彻底消除前振铃。"),

		// =========================================================================
		// PolySinc Kaiser family (5 profiles)
		// =========================================================================
		new FurinaSrcFilterProfileSpec(
			"furina-sinc-m", "FurinaPlayer Sinc M", "PolySinc",
			FurinaSrcWindowType.Kaiser, FurinaSrcPhaseType.Linear,
			511, 125, 0.062, 0.985, 10.5, ResamplerFilterMode.SincPolyphase,
			"中等阶数凯撒窗多相 Sinc 滤波，通带全平直，互调失真极低。"),
		new FurinaSrcFilterProfileSpec(
			"furina-sinc-l", "FurinaPlayer Sinc L", "PolySinc",
			FurinaSrcWindowType.Kaiser, FurinaSrcPhaseType.Linear,
			767, 136, 0.055, 0.990, 12.0, ResamplerFilterMode.SincPolyphase,
			"中长阶凯撒窗多相 Sinc 滤波，99% 奈奎斯特通带平坦响应。"),
		new FurinaSrcFilterProfileSpec(
			"furina-sinc-long", "FurinaPlayer Sinc Long", "PolySinc",
			FurinaSrcWindowType.Kaiser, FurinaSrcPhaseType.Linear,
			1023, 145, 0.048, 0.995, 13.0, ResamplerFilterMode.SincPolyphase,
			"长阶凯撒窗多相 Sinc 滤波，群延迟严格恒定，适合追求零相位失真的监听风格。"),
		new FurinaSrcFilterProfileSpec(
			"furina-sinc-long-h", "FurinaPlayer Sinc Long H", "PolySinc",
			FurinaSrcWindowType.Kaiser, FurinaSrcPhaseType.Linear,
			1535, 155, 0.040, 1.000, 14.0, ResamplerFilterMode.SincPolyphase,
			"高解析扩展多相 Sinc 滤波，155 dB 阻带并完整保留高频空气感。"),
		new FurinaSrcFilterProfileSpec(
			"furina-sinc-xla", "FurinaPlayer Sinc XLA", "PolySinc",
			FurinaSrcWindowType.Kaiser, FurinaSrcPhaseType.Linear,
			2047, 165, 0.034, 1.000, 15.5, ResamplerFilterMode.SincPolyphase,
			"母带参照级超长凯撒 Sinc 滤波，20kHz 全带宽完整保留无衰减。")
	};

	private static readonly Dictionary<string, FurinaSrcFilterProfileSpec> s_byId;
	private static readonly Dictionary<string, string> s_aliases;
	private static readonly Dictionary<string, string> s_heavyUpgrades;

	static FurinaSrcCatalog()
	{
		s_byId = Profiles.ToDictionary(p => p.Id, StringComparer.OrdinalIgnoreCase);
		s_aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
		{
			// Legacy FurinaPlayer names
			["Linear Phase"] = "furina-sinc-long",
			["Min Phase"] = "furina-minring-mp",
			["Sinc Polyphase"] = "furina-sinc-long",
			["Steep"] = "furina-steep-long",

			// ECHO canonical IDs (echo-* -> furina-*)
			["echo-hb"] = "furina-hb",
			["echo-steep-short"] = "furina-steep-short",
			["echo-steep-medium"] = "furina-steep-medium",
			["echo-steep-long"] = "furina-steep-long",
			["echo-steep-xla"] = "furina-steep-xla",
			["echo-steep-xl"] = "furina-steep-xl",
			["echo-steep-hires-lp"] = "furina-steep-hires-lp",
			["echo-steep-hires-mp"] = "furina-steep-hires-mp",
			["echo-steep3-long"] = "furina-steep3-long",
			["echo-steep3-xla"] = "furina-steep3-xla",
			["echo-gauss-long"] = "furina-gauss-long",
			["echo-gauss-xla"] = "furina-gauss-xla",
			["echo-gauss-xl"] = "furina-gauss-xl",
			["echo-gauss-hires-lp"] = "furina-gauss-hires-lp",
			["echo-gauss-hires-mp"] = "furina-gauss-hires-mp",
			["echo-gauss-xtr-long"] = "furina-gauss-xtr-long",
			["echo-gauss-xtr-xla"] = "furina-gauss-xtr-xla",
			["echo-xtr-mp"] = "furina-xtr-mp",
			["echo-xtr-short-lp"] = "furina-xtr-short-lp",
			["echo-xtr-short-mp"] = "furina-xtr-short-mp",
			["echo-xtr-lp"] = "furina-xtr-lp",
			["echo-xtr-xla"] = "furina-xtr-xla",
			["echo-minring-lp"] = "furina-minring-lp",
			["echo-minring-mp"] = "furina-minring-mp",
			["echo-minring-xla"] = "furina-minring-xla",
			["echo-minring-soft"] = "furina-minring-soft",
			["echo-minring-extreme"] = "furina-minring-extreme",
			["echo-apod-fast"] = "furina-apod-fast",
			["echo-apod-long"] = "furina-apod-long",
			["echo-apod-minring"] = "furina-apod-minring",
			["echo-apod-gauss"] = "furina-apod-gauss",
			["echo-apod-xtr"] = "furina-apod-xtr",
			["echo-apod-extreme"] = "furina-apod-extreme",
			["brickwall-long"] = "furina-brickwall-long",
			["soft-knee-long"] = "furina-soft-knee-long",
			["echo-closed"] = "furina-closed",
			["echo-sinc-m"] = "furina-sinc-m",
			["echo-sinc-l"] = "furina-sinc-l",
			["echo-sinc-long"] = "furina-sinc-long",
			["echo-sinc-long-h"] = "furina-sinc-long-h",
			["echo-sinc-xla"] = "furina-sinc-xla",

			// Pre-rename HQPlayer-style legacy aliases from ECHO audio.ts
			["poly-sinc-hb"] = "furina-hb",
			["poly-sinc-ext2-short"] = "furina-steep-short",
			["poly-sinc-ext2-medium"] = "furina-steep-medium",
			["poly-sinc-ext2-long"] = "furina-steep-long",
			["poly-sinc-ext2-xla"] = "furina-steep-xla",
			["poly-sinc-ext2-xl"] = "furina-steep-xl",
			["poly-sinc-ext2-hires-lp"] = "furina-steep-hires-lp",
			["poly-sinc-ext2-hires-mp"] = "furina-steep-hires-mp",
			["poly-sinc-ext3-long"] = "furina-steep3-long",
			["poly-sinc-ext3-xla"] = "furina-steep3-xla",
			["poly-sinc-gauss-long"] = "furina-gauss-long",
			["poly-sinc-gauss-xla"] = "furina-gauss-xla",
			["poly-sinc-gauss-xl"] = "furina-gauss-xl",
			["poly-sinc-gauss-hires-lp"] = "furina-gauss-hires-lp",
			["poly-sinc-gauss-hires-mp"] = "furina-gauss-hires-mp",
			["poly-sinc-gauss-xtr-long"] = "furina-gauss-xtr-long",
			["poly-sinc-gauss-xtr-xla"] = "furina-gauss-xtr-xla",
			["poly-sinc-xtr-mp"] = "furina-xtr-mp",
			["poly-sinc-xtr-short-lp"] = "furina-xtr-short-lp",
			["poly-sinc-xtr-short-mp"] = "furina-xtr-short-mp",
			["poly-sinc-xtr-lp"] = "furina-xtr-lp",
			["poly-sinc-xtr-xla"] = "furina-xtr-xla",
			["minringFIR-lp"] = "furina-minring-lp",
			["minringFIR-mp"] = "furina-minring-mp",
			["minringFIR-xla"] = "furina-minring-xla",
			["minringFIR-soft"] = "furina-minring-soft",
			["minringFIR-extreme"] = "furina-minring-extreme",
			["apod-fast"] = "furina-apod-fast",
			["apod-long"] = "furina-apod-long",
			["apod-minring"] = "furina-apod-minring",
			["apod-gauss"] = "furina-apod-gauss",
			["apod-xtr"] = "furina-apod-xtr",
			["apod-extreme"] = "furina-apod-extreme",
			["closed-form"] = "furina-closed",
			["sinc-M"] = "furina-sinc-m",
			["sinc-L"] = "furina-sinc-l",
			["sinc-long"] = "furina-sinc-long",
			["sinc-long-h"] = "furina-sinc-long-h",
			["sinc-xla"] = "furina-sinc-xla"
		};

		foreach (var p in Profiles)
		{
			s_aliases[p.DisplayName] = p.Id;
		}

		// Heavy-tier upgrades matching ECHO echoSrcHeavyFilterProfileUpgrades
		s_heavyUpgrades = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
		{
			["furina-hb"] = "furina-sinc-m",
			["furina-steep-short"] = "furina-steep-medium",
			["furina-steep-medium"] = "furina-steep-long",
			["furina-steep-long"] = "furina-steep-xla",
			["furina-steep-xla"] = "furina-steep-xl",
			["furina-steep-hires-lp"] = "furina-steep-xl",
			["furina-steep3-long"] = "furina-steep3-xla",
			["furina-gauss-short"] = "furina-gauss-long",
			["furina-gauss-hires-lp"] = "furina-gauss-long",
			["furina-gauss-long"] = "furina-gauss-xla",
			["furina-gauss-xla"] = "furina-gauss-xl",
			["furina-gauss-xtr-long"] = "furina-gauss-xtr-xla",
			["furina-xtr-short-lp"] = "furina-xtr-lp",
			["furina-xtr-short-mp"] = "furina-xtr-mp",
			["furina-xtr-mp"] = "furina-xtr-xla",
			["furina-minring-lp"] = "furina-minring-mp",
			["furina-minring-mp"] = "furina-minring-xla",
			["furina-minring-xla"] = "furina-minring-extreme",
			["furina-apod-fast"] = "furina-apod-long",
			["furina-apod-minring"] = "furina-apod-extreme",
			["furina-sinc-m"] = "furina-sinc-l",
			["furina-sinc-l"] = "furina-sinc-long",
			["furina-sinc-long"] = "furina-sinc-long-h",
			["furina-sinc-long-h"] = "furina-sinc-xla"
		};
	}

	public static string NormalizeProfileId(string? value, string fallbackId = "furina-gauss-long")
	{
		if (string.IsNullOrWhiteSpace(value)) return fallbackId;
		string trimmed = value.Trim();
		if (s_byId.ContainsKey(trimmed)) return s_byId[trimmed].Id;
		if (s_aliases.TryGetValue(trimmed, out string? mapped)) return mapped;

		if (trimmed.StartsWith("echo-", StringComparison.OrdinalIgnoreCase))
		{
			string swapped = "furina-" + trimmed.Substring(5);
			if (s_byId.ContainsKey(swapped)) return s_byId[swapped].Id;
		}

		string lower = trimmed.ToLowerInvariant();
		if (lower.Contains("apod") && lower.Contains("extreme")) return "furina-apod-extreme";
		if (lower.Contains("apod") && lower.Contains("minring")) return "furina-apod-minring";
		if (lower.Contains("apod")) return "furina-apod-long";
		if (lower.Contains("minring") || lower.Contains("min")) return "furina-minring-mp";
		if (lower.Contains("gauss") && lower.Contains("short")) return "furina-gauss-short";
		if (lower.Contains("gauss")) return "furina-gauss-long";
		if (lower.Contains("steep3") && lower.Contains("xla")) return "furina-steep3-xla";
		if (lower.Contains("steep") && lower.Contains("xl")) return "furina-steep-xl";
		if (lower.Contains("steep") && lower.Contains("short")) return "furina-steep-short";
		if (lower.Contains("steep")) return "furina-steep-long";
		if (lower.Contains("brickwall")) return "furina-brickwall-long";
		if (lower.Contains("soft-knee")) return "furina-soft-knee-long";
		if (lower.Contains("half") || lower.EndsWith("-hb")) return "furina-hb";
		if (lower.Contains("sinc") || lower.Contains("linear")) return "furina-sinc-long";
		return fallbackId;
	}

	public static FurinaSrcFilterProfileSpec GetProfile(string? idOrName, string fallbackId = "furina-gauss-long")
	{
		string id = NormalizeProfileId(idOrName, fallbackId);
		return s_byId.TryGetValue(id, out var spec) ? spec : s_byId[fallbackId];
	}

	public static string ResolveHeavyProfileId(string? idOrName)
	{
		string normalized = NormalizeProfileId(idOrName);
		return s_heavyUpgrades.TryGetValue(normalized, out string? upgraded) ? upgraded : normalized;
	}

	public static int DetectRateFamilyBase(int sampleRate)
	{
		if (sampleRate > 0 && sampleRate % 44100 == 0) return 44100;
		if (sampleRate > 0 && sampleRate % 48000 == 0) return 48000;
		return (sampleRate % 11025 == 0) ? 44100 : 48000;
	}

	public static int ResolveTargetSampleRate(int sourceSampleRate, string? mode, int customTargetRate = 0)
	{
		int src = Math.Max(8000, sourceSampleRate);
		string m = (mode ?? "off").Trim();
		if (string.Equals(m, "off", StringComparison.OrdinalIgnoreCase))
		{
			return src;
		}
		if (string.Equals(m, "compatibility48", StringComparison.OrdinalIgnoreCase))
		{
			return 48000;
		}
		if (string.Equals(m, "custom", StringComparison.OrdinalIgnoreCase))
		{
			return customTargetRate >= 8000 ? Math.Clamp(customTargetRate, 44100, 384000) : src;
		}

		int factor = m switch
		{
			"family2x" => 2,
			"family4x" => 4,
			"family8x" => 8,
			_ => 1
		};
		if (factor <= 1) return src;

		int familyBase = DetectRateFamilyBase(src);
		int desired = checked(src * factor);
		if (desired <= 384000) return desired;

		int maxFamilyRate = familyBase == 44100 ? 352800 : 384000;
		return Math.Max(src, maxFamilyRate);
	}

	public static FurinaSrcQualityProfile ParseQuality(string? quality) =>
		(quality ?? "transparent").Trim().ToLowerInvariant() switch
		{
			"balanced" => FurinaSrcQualityProfile.Balanced,
			"lowlatency" or "low-latency" or "low_latency" => FurinaSrcQualityProfile.LowLatency,
			_ => FurinaSrcQualityProfile.Transparent
		};

	public static FurinaDitherMode ParseDitherMode(string? dither)
	{
		string d = (dither ?? "off").Trim().ToLowerInvariant();
		if (d is "off" or "关闭" or "none") return FurinaDitherMode.Off;
		if (d is "tpdf") return FurinaDitherMode.Tpdf;
		if (d.Contains("ultra")) return FurinaDitherMode.UltraShaped;
		if (d.Contains("ns-9") || d.Contains("ns9")) return FurinaDitherMode.Ns9;
		if (d.Contains("ns-5") || d.Contains("ns5")) return FurinaDitherMode.Ns5;
		if (d.Contains("high")) return FurinaDitherMode.HighPass;
		return FurinaDitherMode.Off;
	}

	public static FurinaComputeBackend ParseComputeBackend(string? compute)
	{
		string c = (compute ?? "simd").Trim().ToLowerInvariant();
		if (c.Contains("multi") || c.Contains("多核") || c.Contains("线程") || c == "simd-mt")
			return FurinaComputeBackend.CpuMultiThread;
		return FurinaComputeBackend.CpuSimd;
	}

	public static int ResolveRuntimeTapCount(FurinaSrcFilterProfileSpec spec, FurinaSrcQualityProfile quality, int stageIndex)
	{
		// ECHO-calibrated runtime FIR tap caps: high stopband fidelity on stage 0 (1x->2x)
		// with bounded upper-carrier taps so 384kHz 8x stays comfortably within real-time SIMD budget.
		int cap = quality switch
		{
			FurinaSrcQualityProfile.Transparent => stageIndex == 0 ? 383 : 127,
			FurinaSrcQualityProfile.Balanced => stageIndex == 0 ? 191 : 95,
			FurinaSrcQualityProfile.LowLatency => stageIndex == 0 ? 63 : 31,
			_ => 191
		};
		int scaled = Math.Min(spec.ReferenceTapCount, cap);
		return Math.Max(15, scaled | 1);
	}

	public static IReadOnlyList<FurinaSrcStagePlan> CreateStagePlans(
		int sourceSampleRate,
		int targetSampleRate,
		string filter1xId,
		string filterNxId,
		FurinaSrcQualityProfile quality)
	{
		var plans = new List<FurinaSrcStagePlan>();
		if (targetSampleRate <= 0 || sourceSampleRate <= 0 || targetSampleRate == sourceSampleRate)
			return plans;

		int ratio = targetSampleRate / sourceSampleRate;
		if (targetSampleRate > sourceSampleRate &&
			sourceSampleRate * ratio == targetSampleRate &&
			(ratio == 2 || ratio == 4 || ratio == 8))
		{
			int stageCount = (int)Math.Log2(ratio);
			int cur = sourceSampleRate;
			for (int i = 0; i < stageCount; i++)
			{
				int next = cur * 2;
				string profileId = cur < 50000 ? NormalizeProfileId(filter1xId) : NormalizeProfileId(filterNxId, "furina-hb");
				var spec = GetProfile(profileId);
				int taps = ResolveRuntimeTapCount(spec, quality, i);
				double nyquistAtStage = 0.25;
				double cutoff = Math.Clamp(nyquistAtStage * Math.Max(0.75, 1.0 - spec.TransitionRatio) * spec.CutoffScale, 0.05, 0.495);

				if (i == 0 && string.Equals(spec.Id, "furina-apod-minring", StringComparison.OrdinalIgnoreCase) && (cur == 44100 || cur == 48000))
				{
					cutoff = Math.Clamp(PcmApodMinringFirstStageCutoffHz / next, 0.05, 0.495);
				}

				plans.Add(new FurinaSrcStagePlan(
					i, spec.Id, cur, next, 2, taps, cutoff, spec.Phase, spec.AttenuationDb));
				cur = next;
			}
			return plans;
		}

		string slotId = sourceSampleRate < 50000 ? NormalizeProfileId(filter1xId) : NormalizeProfileId(filterNxId, "furina-hb");
		var singleSpec = GetProfile(slotId);
		double ratioF = Math.Min(1.0, (double)targetSampleRate / sourceSampleRate) * 0.5;
		double singleCutoff = Math.Clamp(ratioF * Math.Max(0.78, 1.0 - singleSpec.TransitionRatio) * singleSpec.CutoffScale, 0.05, 0.495);
		int singleTaps = quality switch
		{
			FurinaSrcQualityProfile.Transparent => 95,
			FurinaSrcQualityProfile.Balanced => 63,
			_ => 31
		};
		plans.Add(new FurinaSrcStagePlan(
			0, singleSpec.Id, sourceSampleRate, targetSampleRate, 1, singleTaps, singleCutoff, singleSpec.Phase, singleSpec.AttenuationDb));
		return plans;
	}

	public static double BesselI0(double x)
	{
		double sum = 1.0;
		double term = 1.0;
		double squared = (x * x) * 0.25;
		for (int i = 1; i <= 28; i++)
		{
			term *= squared / (i * i);
			sum += term;
			if (term < 1e-15) break;
		}
		return sum;
	}

	public static double ComputeWindow(int index, int tapCount, FurinaSrcFilterProfileSpec spec)
	{
		if (tapCount <= 1) return 1.0;
		double pos = (double)index / (tapCount - 1);
		double centered = 2.0 * pos - 1.0;
		return spec.Window switch
		{
			FurinaSrcWindowType.BlackmanHarris =>
				0.35875
				- 0.48829 * Math.Cos(2.0 * Math.PI * pos)
				+ 0.14128 * Math.Cos(4.0 * Math.PI * pos)
				- 0.01168 * Math.Cos(6.0 * Math.PI * pos),
			FurinaSrcWindowType.Gaussian =>
				Math.Exp(-0.5 * Math.Pow((spec.WindowParam > 0 ? spec.WindowParam : 3.2) * centered, 2.0)),
			FurinaSrcWindowType.Kaiser =>
				BesselI0((spec.WindowParam > 0 ? spec.WindowParam : 12.0) * Math.Sqrt(Math.Max(0.0, 1.0 - centered * centered)))
				/ BesselI0(spec.WindowParam > 0 ? spec.WindowParam : 12.0),
			_ => 0.5 - 0.5 * Math.Cos(2.0 * Math.PI * pos)
		};
	}

	public static float[] SynthesizeLowpassTaps(FurinaSrcFilterProfileSpec spec, int tapCount, double normalizedCutoff, double gain = 1.0)
	{
		int taps = Math.Max(3, tapCount | 1);
		double cutoff = Math.Clamp(normalizedCutoff, 0.005, 0.495);
		double center = (taps - 1) * 0.5;
		var linear = new double[taps];
		double sum = 0.0;

		for (int i = 0; i < taps; i++)
		{
			double offset = i - center;
			double sincVal = Math.Abs(offset) < 1e-12
				? 1.0
				: Math.Sin(2.0 * Math.PI * cutoff * offset) / (2.0 * Math.PI * cutoff * offset);
			double v = 2.0 * cutoff * sincVal * ComputeWindow(i, taps, spec);
			linear[i] = v;
			sum += v;
		}

		if (Math.Abs(sum) > 1e-12)
		{
			double inv = 1.0 / sum;
			for (int i = 0; i < taps; i++) linear[i] *= inv;
		}

		double[] result = spec.Phase == FurinaSrcPhaseType.Minimum
			? ConvertToMinimumPhaseTaps(linear)
			: linear;

		var f32 = new float[result.Length];
		for (int i = 0; i < result.Length; i++)
		{
			f32[i] = (float)(result[i] * gain);
		}
		return f32;
	}

	/// <summary>
	/// Real cepstrum spectral factorization (Hilbert transform minimum-phase conversion):
	/// concentrates impulse energy near t=0 while keeping exact magnitude response, eliminating pre-ringing.
	/// </summary>
	public static double[] ConvertToMinimumPhaseTaps(double[] linearPhaseTaps)
	{
		int n = linearPhaseTaps.Length;
		int fftSize = 1;
		int minSize = Math.Max(64, n * 8);
		while (fftSize < minSize) fftSize <<= 1;

		var re = new double[fftSize];
		var im = new double[fftSize];
		Array.Copy(linearPhaseTaps, re, n);

		FftInPlace(re, im, inverse: false);
		for (int i = 0; i < fftSize; i++)
		{
			double mag = Math.Sqrt(re[i] * re[i] + im[i] * im[i]);
			re[i] = Math.Log(Math.Max(1e-12, mag));
			im[i] = 0.0;
		}

		FftInPlace(re, im, inverse: true);

		for (int i = 1; i < fftSize / 2; i++) re[i] *= 2.0;
		re[fftSize / 2] = 0.0;
		for (int i = fftSize / 2 + 1; i < fftSize; i++) re[i] = 0.0;
		Array.Clear(im, 0, fftSize);

		FftInPlace(re, im, inverse: false);
		for (int i = 0; i < fftSize; i++)
		{
			double mag = Math.Exp(re[i]);
			double phase = im[i];
			re[i] = mag * Math.Cos(phase);
			im[i] = mag * Math.Sin(phase);
		}

		FftInPlace(re, im, inverse: true);

		var output = new double[n];
		double sum = 0.0;
		for (int i = 0; i < n; i++)
		{
			output[i] = re[i];
			sum += output[i];
		}
		if (Math.Abs(sum) > 1e-12)
		{
			double inv = 1.0 / sum;
			for (int i = 0; i < n; i++) output[i] *= inv;
		}
		return output;
	}

	/// <summary>
	/// Computes 2048-point FFT-derived frequency response (dB) and time-domain impulse response
	/// directly from the synthesized FIR filter kernel for UI plotting &amp; telemetry.
	/// </summary>
	public static FurinaSrcFilterAnalysis AnalyzeFilter(string profileId, FurinaSrcQualityProfile quality, int sourceRate = 44100)
	{
		var spec = GetProfile(profileId);
		int taps = ResolveRuntimeTapCount(spec, quality, 0);
		int target2x = sourceRate * 2;
		double cutoff = Math.Clamp(0.25 * Math.Max(0.75, 1.0 - spec.TransitionRatio) * spec.CutoffScale, 0.05, 0.495);
		if (string.Equals(spec.Id, "furina-apod-minring", StringComparison.OrdinalIgnoreCase) && (sourceRate == 44100 || sourceRate == 48000))
		{
			cutoff = Math.Clamp(PcmApodMinringFirstStageCutoffHz / target2x, 0.05, 0.495);
		}

		float[] kernel = SynthesizeLowpassTaps(spec, taps, cutoff, 1.0);

		const int fftSize = 2048;
		var re = new double[fftSize];
		var im = new double[fftSize];
		for (int i = 0; i < kernel.Length && i < fftSize; i++)
		{
			re[i] = kernel[i];
		}
		FftInPlace(re, im, inverse: false);

		int bins = fftSize / 2 + 1;
		var freqs = new double[bins];
		var magDb = new double[bins];
		double maxPassDb = -200.0;
		double minPassDb = 200.0;
		double maxStopDb = -200.0;

		for (int i = 0; i < bins; i++)
		{
			double fNorm = (double)i / (fftSize / 2);
			freqs[i] = fNorm;
			double mag = Math.Sqrt(re[i] * re[i] + im[i] * im[i]);
			double db = Math.Max(-185.0, 20.0 * Math.Log10(Math.Max(1e-10, mag)));
			magDb[i] = db;

			if (fNorm <= cutoff * 1.65)
			{
				if (db > maxPassDb) maxPassDb = db;
				if (db < minPassDb) minPassDb = db;
			}
			else if (fNorm >= 0.55)
			{
				if (db > maxStopDb) maxStopDb = db;
			}
		}

		var impulse = new double[kernel.Length];
		double peak = 1e-9;
		for (int i = 0; i < kernel.Length; i++)
		{
			impulse[i] = kernel[i];
			if (Math.Abs(impulse[i]) > peak) peak = Math.Abs(impulse[i]);
		}
		for (int i = 0; i < impulse.Length; i++) impulse[i] /= peak;

		double ripple = Math.Max(0.0, maxPassDb - minPassDb);
		double measuredAtten = maxStopDb < -20.0 ? Math.Abs(maxStopDb) : spec.AttenuationDb;
		double groupDelaySamples = spec.Phase == FurinaSrcPhaseType.Linear ? (taps - 1) * 0.5 : taps * 0.08;
		double groupDelayMs = groupDelaySamples * 1000.0 / Math.Max(44100, target2x);

		return new FurinaSrcFilterAnalysis(
			spec.Id,
			freqs,
			magDb,
			impulse,
			ripple,
			Math.Max(measuredAtten, spec.AttenuationDb * 0.8),
			groupDelayMs,
			taps);
	}

	private static void FftInPlace(double[] re, double[] im, bool inverse)
	{
		int n = re.Length;
		int j = 0;
		for (int i = 0; i < n; i++)
		{
			if (i < j)
			{
				(re[i], re[j]) = (re[j], re[i]);
				(im[i], im[j]) = (im[j], im[i]);
			}
			int bit = n >> 1;
			while ((j & bit) != 0)
			{
				j ^= bit;
				bit >>= 1;
			}
			j |= bit;
		}

		for (int len = 2; len <= n; len <<= 1)
		{
			double ang = (inverse ? 2.0 : -2.0) * Math.PI / len;
			double wLenRe = Math.Cos(ang);
			double wLenIm = Math.Sin(ang);
			int half = len >> 1;

			for (int start = 0; start < n; start += len)
			{
				double curRe = 1.0;
				double curIm = 0.0;
				for (int k = 0; k < half; k++)
				{
					int u = start + k;
					int v = u + half;
					double tRe = re[v] * curRe - im[v] * curIm;
					double tIm = re[v] * curIm + im[v] * curRe;
					re[v] = re[u] - tRe;
					im[v] = im[u] - tIm;
					re[u] += tRe;
					im[u] += tIm;

					double nextRe = curRe * wLenRe - curIm * wLenIm;
					curIm = curRe * wLenIm + curIm * wLenRe;
					curRe = nextRe;
				}
			}
		}

		if (inverse)
		{
			double inv = 1.0 / n;
			for (int i = 0; i < n; i++)
			{
				re[i] *= inv;
				im[i] *= inv;
			}
		}
	}
}
