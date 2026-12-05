using System;
using System.Collections.Generic;

namespace FurinaPlayer.Audio.Dsp;

public enum SdmOrder
{
	Order3_Safe = 3,
	Order5_Precision = 5,
	Order5_HiFi = 5,
	Order6_HiFi = 6,
	Order7_Reference = 7,
	Order8_Insane = 8
}

public enum SdmTargetRate
{
	Dsd64 = 64,
	Dsd128 = 128,
	Dsd256 = 256,
	Dsd512 = 512
}

public enum SdmMode
{
	Off = 0,
	DsdPassthrough = 1,
	PcmToSdm = 2
}

/// <summary>
/// ECHO SDM v5 调制器质量档位（8 档，对应 Safe / HiFi / Reference / Insane / Adaptive 系列 / Reference EC）
/// </summary>
public enum SdmQualityProfile
{
	Safe = 0,
	HiFi = 1,
	Reference = 2,
	Insane = 3,
	Adaptive = 4,
	AdaptiveLight = 5,
	AdaptiveSuper = 6,
	ReferenceEc = 7
}

/// <summary>
/// 量化决策模式（对应 ECHO ExtraLoop：Greedy / Extra 1-step / Horizon 2-step）
/// </summary>
public enum SdmExtraLoopMode
{
	Off = 0,
	Extra = 1,
	Horizon = 2
}

public enum SdmQuantizerStrategy
{
	Off = 0,
	Dither = 1,
	Adaptive = 2,
	Extra = 3,
	Horizon = 4
}

public enum SdmSoundProfile
{
	FurinaPlayerLinear = 0,
	WarmVintage = 1,
	AnalogDirect = 2,
	Transient = 3,
	Smooth = 4,
	HqBalanced = 5,
	HqLinear = 6,
	HqSteep = 7,
	HqTransient = 8,
	HqSmooth = 9,
	HqXtr = 10,
	HqGaussXtr = 11,
	HqApod = 12,
	HqMaxSteep = 13,
	HqMaxGauss = 14,
	HqMaxApod = 15,
	HqMaxXtr = 16,
	HqMaxTransient = 17,
	UltimateReference = 18,
	UltimateTransient = 19
}

public enum SdmFirTier
{
	Standard = 0,
	BalancedHeavy = 1,
	Heavy = 2,
	Steep = BalancedHeavy,
	MinimumPhase = Heavy
}

public enum SdmComputeEngine
{
	CpuSdm = 0,
	CpuAvx2 = 1,
	GpuAccelerated = 2
}

public sealed record SdmSoundProfileInfo(
	SdmSoundProfile Profile,
	string Id,
	string Name,
	string Badge,
	string Detail,
	string Filter1xName,
	string FilterNxName,
	int Base1xTaps,
	int BaseNxTaps,
	bool RequiresCudaAtDsd512 = false,
	bool CpuOnlyUltimate = false);

/// <summary>
/// FurinaPlayer Sigma-Delta 调制器 (ECHO SDM v5 算法架构)
/// 实现全极零点优化带内零点 (20kHz / 512+fs 100kHz)、Damped Maximally-Flat 极点分布、
/// 8 档 Quality Profiles (含包络自适应与 EC 扩展补偿)、Extra 1-step / Horizon 2-step 预测误差反馈量化，
/// 以及标准 DoP (0x05/0xFA) / Native DSD 位流实时编码。
/// </summary>
public class FurinaPlayerSdmModulator
{
	private const double Base44100 = 44100.0;
	private const double SdmNtfSignalBandHz = 20000.0;
	private const double SdmNtf512PlusMinimumNativeRate = 22579200.0;
	private const double SdmNtf512PlusSignalBandHz = 100000.0;
	private const double SdmNtfAdaptiveRelaxedPeakGain = 1.35;
	private static readonly double[] SdmNtfPoleSpreadByOrder = { 1.0, 0.5, 0.8, 0.5, 0.5, 0.35, 0.35, 0.5 };

	private bool _enabled = false;
	private SdmMode _mode = SdmMode.Off;
	private SdmOrder _order = SdmOrder.Order3_Safe;
	private SdmQualityProfile _qualityProfile = SdmQualityProfile.Safe;
	private SdmExtraLoopMode _extraLoopMode = SdmExtraLoopMode.Off;
	private SdmTargetRate _targetRate = SdmTargetRate.Dsd128;
	private SdmQuantizerStrategy _quantizerStrategy = SdmQuantizerStrategy.Dither;
	private SdmSoundProfile _soundProfile = SdmSoundProfile.FurinaPlayerLinear;
	private SdmFirTier _firTier = SdmFirTier.Standard;
	private SdmComputeEngine _computeEngine = SdmComputeEngine.CpuSdm;
	private bool _dopPassthrough = true;
	private bool _dsd512PreModulation = false;
	private double _baseSampleRate = Base44100;

	private double[] _feedbackCoeffs = Array.Empty<double>();
	private double[] _feedbackDenominatorCoeffs = Array.Empty<double>();
	private double[] _relaxedFeedbackCoeffs = Array.Empty<double>();
	private double[] _relaxedDenominatorCoeffs = Array.Empty<double>();

	// IIR loop states v[k] per channel [ch][tap] (also keeps _errors mirror for inspection)
	private readonly double[][] _filterStates = new double[2][];
	private readonly double[] _envelopeLevel = new double[2];
	private uint _rngState = 0x6d2b79f5u;
	private int _stabilityRecoveries = 0;
	private double _peakFeedbackState = 0.0;

	// Profile & Telemetry Properties
	public string ProfileId { get; private set; } = "furina-sdm-ntf3-safe-v5";
	public string ProfileName { get; private set; } = "Furina SDM NTF3 Safe v5";
	public double PoleRadius { get; private set; } = 0.8692;
	public double PeakGain { get; private set; } = 1.50;
	public double RecommendedHeadroomDb { get; private set; } = 3.0;
	public double BaseHeadroomDb { get; private set; } = 3.0;
	public double InputLimit { get; private set; } = 0.960;
	public double StabilityLimit { get; private set; } = 3.25;
	public double DitherAmplitude { get; private set; } = 5.0e-4;
	public bool IsAdaptiveTier { get; private set; }
	public bool HasExtendedCompensation { get; private set; }
	public bool IsExtended512FsBand { get; private set; }
	public int StabilityRecoveries => _stabilityRecoveries;
	public double PeakFeedbackState => _peakFeedbackState;

	public IReadOnlyList<double> FeedbackCoefficients => _feedbackCoeffs;
	public IReadOnlyList<double> FeedbackDenominatorCoefficients => _feedbackDenominatorCoeffs;

	public bool Enabled
	{
		get => _enabled;
		set => _enabled = value;
	}

	public SdmMode Mode
	{
		get => _mode;
		set
		{
			_mode = value;
			_enabled = value != SdmMode.Off;
		}
	}

	public SdmQualityProfile QualityProfile
	{
		get => _qualityProfile;
		set
		{
			if (_qualityProfile == value && _feedbackCoeffs.Length > 0) return;
			_qualityProfile = value;
			_order = value switch
			{
				SdmQualityProfile.Safe => SdmOrder.Order3_Safe,
				SdmQualityProfile.HiFi => SdmOrder.Order6_HiFi,
				SdmQualityProfile.Insane => SdmOrder.Order8_Insane,
				_ => SdmOrder.Order7_Reference
			};
			RecomputeCoefficients();
		}
	}

	public SdmExtraLoopMode ExtraLoopMode
	{
		get => _extraLoopMode;
		set
		{
			_extraLoopMode = value;
			_quantizerStrategy = value switch
			{
				SdmExtraLoopMode.Extra => SdmQuantizerStrategy.Extra,
				SdmExtraLoopMode.Horizon => SdmQuantizerStrategy.Horizon,
				_ => SdmQuantizerStrategy.Dither
			};
			UpdateHeadroomAndProfileId();
		}
	}

	public SdmOrder Order
	{
		get => _order;
		set
		{
			if (_order == value && _feedbackCoeffs.Length == (int)value) return;
			_order = value;
			_qualityProfile = value switch
			{
				<= SdmOrder.Order3_Safe => SdmQualityProfile.Safe,
				<= SdmOrder.Order5_Precision => SdmQualityProfile.HiFi,
				SdmOrder.Order6_HiFi => SdmQualityProfile.HiFi,
				SdmOrder.Order7_Reference => SdmQualityProfile.Reference,
				_ => SdmQualityProfile.Insane
			};
			RecomputeCoefficients(preserveExplicitOrder: true);
		}
	}

	public SdmTargetRate TargetRate
	{
		get => _targetRate;
		set
		{
			if (_targetRate == value) return;
			_targetRate = value;
			RecomputeCoefficients(preserveExplicitOrder: true);
		}
	}

	public double BaseSampleRate
	{
		get => _baseSampleRate;
		set
		{
			double clamped = Math.Clamp(value, 44100.0, 768000.0);
			if (Math.Abs(_baseSampleRate - clamped) < 0.1) return;
			_baseSampleRate = clamped;
			RecomputeCoefficients(preserveExplicitOrder: true);
		}
	}

	public double NativeDsdSampleRate => BaseSampleRate * (int)_targetRate;

	public SdmQuantizerStrategy QuantizerStrategy
	{
		get => _quantizerStrategy;
		set
		{
			_quantizerStrategy = value;
			_extraLoopMode = value switch
			{
				SdmQuantizerStrategy.Extra => SdmExtraLoopMode.Extra,
				SdmQuantizerStrategy.Horizon => SdmExtraLoopMode.Horizon,
				_ => SdmExtraLoopMode.Off
			};
			UpdateHeadroomAndProfileId();
		}
	}

	public SdmSoundProfile SoundProfile
	{
		get => _soundProfile;
		set => _soundProfile = value;
	}

	public SdmFirTier FirTier
	{
		get => _firTier;
		set => _firTier = value;
	}

	public SdmComputeEngine ComputeEngine
	{
		get => _computeEngine;
		set => _computeEngine = value;
	}

	public bool DopPassthrough
	{
		get => _dopPassthrough;
		set => _dopPassthrough = value;
	}

	public bool Dsd512PreModulation
	{
		get => _dsd512PreModulation;
		set => _dsd512PreModulation = value;
	}

	public FurinaPlayerSdmModulator()
	{
		for (int ch = 0; ch < 2; ch++)
		{
			_filterStates[ch] = new double[8];
		}
		RecomputeCoefficients();
		Reset();
	}

	// =========================================================================
	// ECHO SDM v5 Profile Catalog & NTF Mathematical Design
	// =========================================================================

	public static IReadOnlyList<SdmSoundProfileInfo> GetSoundProfileCatalog() => SoundProfileCatalog;

	private static readonly SdmSoundProfileInfo[] SoundProfileCatalog =
	{
		new(SdmSoundProfile.FurinaPlayerLinear, "linear", "FurinaPlayer Linear", "中性 / 对称振铃",
			"线性相位、陡峭滚降；保留对称瞬态和最宽带宽，适合作为中性基准。",
			"furina-sinc-long", "furina-hb", 255, 63),
		new(SdmSoundProfile.Transient, "transient", "FurinaPlayer Transient", "瞬态 / 最小相位",
			"最小相位、前置振铃显著减少；击鼓和拨弦更靠前，代价是相位不再线性。",
			"furina-minring-lp", "furina-steep-hires-mp", 255, 95, RequiresCudaAtDsd512: true),
		new(SdmSoundProfile.Smooth, "smooth", "FurinaPlayer Smooth", "柔和 / Apodizing",
			"Apodizing + Gaussian 渐进滚降；主动清理源文件数字振铃，高频边缘更顺滑。",
			"furina-gauss-long", "furina-gauss-hires-lp", 127, 95, RequiresCudaAtDsd512: true),
		new(SdmSoundProfile.WarmVintage, "warm-vintage", "Warm Vintage", "模拟韵味",
			"轻微偶数谐波润色 + 高斯缓滚降；适合人声及怀旧录音。",
			"furina-gauss-long", "furina-gauss-hires-lp", 191, 63),
		new(SdmSoundProfile.AnalogDirect, "analog-direct", "Analog Direct", "直通低染",
			"最短窗长低延迟滤波 + 直通调制链路，极低缓冲延迟。",
			"furina-hb", "furina-hb", 95, 47),
		new(SdmSoundProfile.HqBalanced, "hq-balanced", "HQ Balanced", "实验 / 均衡 sinc",
			"介于 Linear 与 HQ Linear 之间的长 sinc 取向 (sinc-long-h + sinc-m)，兼顾阻带与算力。",
			"furina-sinc-long-h", "furina-sinc-m", 511, 127),
		new(SdmSoundProfile.HqLinear, "hq-linear", "HQ Linear", "实验 / 长 sinc",
			"对齐 HQPlayer 方向的整链长 sinc 线性相位 FIR 对 (sinc-xla + sinc-long-h)。",
			"furina-sinc-xla", "furina-sinc-long-h", 1023, 255),
		new(SdmSoundProfile.HqSteep, "hq-steep", "HQ Steep", "实验 / 陡峭 poly-sinc",
			"陡峭 poly-sinc 线性相位过滤对 (steep3-xla + steep-xla)，滚降最陡。",
			"furina-steep3-xla", "furina-steep-xla", 2047, 511),
		new(SdmSoundProfile.HqTransient, "hq-transient", "HQ Transient", "实验 / 长最小相位",
			"20.5 kHz 首级设计与最小相位低前振铃长滤波 (minring-xla + steep-hires-mp)。",
			"furina-minring-xla", "furina-steep-hires-mp", 1023, 255),
		new(SdmSoundProfile.HqSmooth, "hq-smooth", "HQ Smooth", "实验 / 长高斯",
			"20 kHz 高斯渐进滚降 + 更长 carrier 侧高斯级 (gauss-xla + gauss-hires-lp)。",
			"furina-gauss-xla", "furina-gauss-hires-lp", 1023, 255),
		new(SdmSoundProfile.HqXtr, "hq-xtr", "HQ XTR", "实验 / 极限最小相位",
			"整链最小相位聚sinc极值对 (xtr-xla + xtr-mp)，比 HQ Transient 更凌厉的瞬态起振。",
			"furina-xtr-xla", "furina-xtr-mp", 1535, 383),
		new(SdmSoundProfile.HqGaussXtr, "hq-gauss-xtr", "HQ Gauss XTR", "实验 / 极长高斯",
			"极长高斯整数插值对 (gauss-xtr-xla + gauss-xtr-long)，兼顾极深阻带与无前振铃顺滑度。",
			"furina-gauss-xtr-xla", "furina-gauss-xtr-long", 2047, 511),
		new(SdmSoundProfile.HqApod, "hq-apod", "HQ Apod", "实验 / 长 apodizing",
			"apod-extreme 长滤波器组 (apod-extreme + apod-long)，强力消除早期数码砖墙振铃。",
			"furina-apod-extreme", "furina-apod-long", 1535, 383),
		new(SdmSoundProfile.HqMaxSteep, "hq-max-steep", "HQ Max Steep", "性能取向 / Max 陡峭",
			"最重陡峭滤波器组 (4095 + 3071 taps)，推荐搭配高算力硬件使用。",
			"furina-steep3-xla", "furina-steep-xl", 4095, 1023),
		new(SdmSoundProfile.HqMaxGauss, "hq-max-gauss", "HQ Max Gauss", "性能取向 / Max 高斯",
			"4095 + 3071 tap 极长高斯滤波器对，极顺滑高频边缘。",
			"furina-gauss-xtr-xla", "furina-gauss-xl", 4095, 1023),
		new(SdmSoundProfile.HqMaxApod, "hq-max-apod", "HQ Max Apod", "性能取向 / Max apodizing",
			"4095 + 3071 tap Apodizing Extreme 级联，极限阻带纯净度。",
			"furina-apod-extreme", "furina-apod-xtr", 4095, 1023),
		new(SdmSoundProfile.HqMaxXtr, "hq-max-xtr", "HQ Max XTR", "性能取向 / Max 最小相位",
			"整链统一 3071 tap 最小相位 XTR 滤波器对，瞬态响应极端聚焦。",
			"furina-xtr-xla", "furina-xtr-xla", 3071, 767),
		new(SdmSoundProfile.HqMaxTransient, "hq-max-transient", "HQ Max Transient", "性能取向 / Max 瞬态",
			"minring-extreme 首级配 steep-xl carrier 级联，兼具极致起振与深阻带。",
			"furina-minring-extreme", "furina-steep-xl", 3071, 767),
		new(SdmSoundProfile.UltimateReference, "ultimate-reference", "Ultimate Reference", "Ultimate / 线性相位",
			"线性相位 Ultimate 专用 ×16 多相预调制 FIR，平坦频响与极高镜像抑制。",
			"furina-ultimate-ref-x16", "furina-hb", 2047, 127, CpuOnlyUltimate: true),
		new(SdmSoundProfile.UltimateTransient, "ultimate-transient", "Ultimate Transient", "Ultimate / 最小相位",
			"最小相位 Ultimate 专用 ×16 多相预调制 FIR，极低前振铃且高镜像抑制。",
			"furina-ultimate-tr-x16", "furina-hb", 2047, 127, CpuOnlyUltimate: true)
	};

	public static SdmSoundProfileInfo GetSoundProfileInfo(SdmSoundProfile profile)
	{
		foreach (var info in SoundProfileCatalog)
		{
			if (info.Profile == profile) return info;
		}
		return SoundProfileCatalog[0];
	}

	private static (int Order, double PeakGain, double InputLimit, double StabilityLimit, double BaseHeadroomDb, double DitherAmp, string Id, string Name, bool Adaptive, bool Ec) GetQualitySpec(SdmQualityProfile profile)
	{
		return profile switch
		{
			SdmQualityProfile.Safe => (3, 1.50, 0.96, 3.25, 3.0, 5e-4, "furina-sdm-ntf3-safe-v5", "Furina SDM NTF3 Safe v5", false, false),
			SdmQualityProfile.HiFi => (6, 1.65, 0.94, 3.50, 4.5, 2e-4, "furina-sdm-ntf6-hifi-v5", "Furina SDM NTF6 HiFi v5", false, false),
			SdmQualityProfile.Reference => (7, 1.60, 0.92, 3.75, 4.5, 1.5e-4, "furina-sdm-ntf7-reference-v5", "Furina SDM NTF7 Reference v5", false, false),
			SdmQualityProfile.Insane => (8, 1.65, 0.90, 4.00, 6.0, 1e-4, "furina-sdm-ntf8-insane-v5", "Furina SDM NTF8 Insane v5", false, false),
			SdmQualityProfile.Adaptive => (7, 1.60, 0.92, 3.75, 3.5, 1.5e-4, "furina-sdm-ntf7-adaptive-v5", "Furina SDM NTF7 Adaptive v5", true, true),
			SdmQualityProfile.AdaptiveLight => (7, 1.60, 0.92, 3.75, 3.5, 1.5e-4, "furina-sdm-ntf7-adaptive-light-v5", "Furina SDM NTF7 Adaptive Light v5", true, false),
			SdmQualityProfile.AdaptiveSuper => (7, 1.60, 0.92, 3.75, 3.5, 1.5e-4, "furina-sdm-ntf7-adaptive-super-v5", "Furina SDM NTF7 Adaptive Super v5", true, true),
			SdmQualityProfile.ReferenceEc => (7, 1.60, 0.92, 3.75, 4.5, 1.5e-4, "furina-sdm-ntf7-reference-ec-v5", "Furina SDM NTF7 Reference EC v5", false, true),
			_ => (3, 1.50, 0.96, 3.25, 3.0, 5e-4, "furina-sdm-ntf3-safe-v5", "Furina SDM NTF3 Safe v5", false, false)
		};
	}

	private static double[] MultiplyLinear(double[] poly, double zero)
	{
		double[] next = new double[poly.Length + 1];
		for (int i = 0; i < poly.Length; i++)
		{
			next[i] += poly[i];
			next[i + 1] += poly[i] * -zero;
		}
		return next;
	}

	private static double[] MultiplyQuadratic(double[] poly, double twoCosine)
	{
		double[] next = new double[poly.Length + 2];
		for (int i = 0; i < poly.Length; i++)
		{
			next[i] += poly[i];
			next[i + 1] += poly[i] * -twoCosine;
			next[i + 2] += poly[i];
		}
		return next;
	}

	private static double[] MultiplyConjugatePair(double[] poly, double sumRe, double magSquared)
	{
		double[] next = new double[poly.Length + 2];
		for (int i = 0; i < poly.Length; i++)
		{
			next[i] += poly[i];
			next[i + 1] += poly[i] * -sumRe;
			next[i + 2] += poly[i] * magSquared;
		}
		return next;
	}

	private static double EvaluateAtNyquist(double[] poly)
	{
		double value = 0.0;
		for (int i = 0; i < poly.Length; i++)
			value += (i % 2 == 0) ? poly[i] : -poly[i];
		return value;
	}

	private static (int DcCount, double[] PairFractions) OptimizedAudioZeros(int order) => order switch
	{
		1 => (1, Array.Empty<double>()),
		2 => (2, Array.Empty<double>()),
		3 => (1, new[] { Math.Sqrt(3.0 / 5.0) }),
		4 => (2, new[] { Math.Sqrt(5.0 / 7.0) }),
		5 => (1, new[]
		{
			Math.Sqrt(5.0 / 9.0 - Math.Sqrt(25.0 / 81.0 - 5.0 / 21.0)),
			Math.Sqrt(5.0 / 9.0 + Math.Sqrt(25.0 / 81.0 - 5.0 / 21.0))
		}),
		6 => (2, new[]
		{
			Math.Sqrt(7.0 / 11.0 - Math.Sqrt(56.0) / 33.0),
			Math.Sqrt(7.0 / 11.0 + Math.Sqrt(56.0) / 33.0)
		}),
		7 => (1, new[] { 0.40584371, 0.74153078, 0.94910785 }),
		_ => (2, new[] { 0.50563161, 0.79017286, 0.95914731 })
	};

	private static (double[] Denominator, double MaxPoleMagnitude) MaximallyFlatPoles(int order, double me2Mag, double spread)
	{
		double[] denom = { 1.0 };
		double maxPoleMag = 0.0;
		if (order % 2 == 1)
		{
			double mb2 = 1.0 + me2Mag;
			double pole = mb2 - Math.Sqrt(Math.Max(0.0, mb2 * mb2 - 1.0));
			denom = MultiplyLinear(denom, pole);
			maxPoleMag = Math.Max(maxPoleMag, Math.Abs(pole));
		}

		for (int pair = 1; pair <= order / 2; pair++)
		{
			double angle = spread * ((2 * pair - 1) * Math.PI / order - Math.PI);
			double cosAngle = Math.Cos(angle);
			double sinAngle = Math.Sin(angle);
			double mb2Re = 1.0 + me2Mag * cosAngle;
			double mb2Im = me2Mag * sinAngle;
			double cRe = mb2Re * mb2Re - mb2Im * mb2Im - 1.0;
			double cIm = 2.0 * mb2Re * mb2Im;
			double cMag = Math.Sqrt(cRe * cRe + cIm * cIm);
			double sRe = Math.Sqrt(Math.Max(0.0, (cMag + cRe) * 0.5));
			double sIm = (cIm >= 0.0 ? 1.0 : -1.0) * Math.Sqrt(Math.Max(0.0, (cMag - cRe) * 0.5));
			double pRe = mb2Re - sRe;
			double pIm = mb2Im - sIm;
			double magSquared = pRe * pRe + pIm * pIm;
			if (magSquared > 1.0)
			{
				pRe /= magSquared;
				pIm = -pIm / magSquared;
				magSquared = pRe * pRe + pIm * pIm;
			}
			denom = MultiplyConjugatePair(denom, 2.0 * pRe, magSquared);
			maxPoleMag = Math.Max(maxPoleMag, Math.Sqrt(magSquared));
		}

		return (denom, maxPoleMag);
	}

	private static (double[] FeedbackCoeffs, double[] DenomCoeffs, double PoleRadius) BuildBoundedNtf(
		int order, double ntfPeakGain, double nativeSampleRate)
	{
		int safeOrder = Math.Clamp(order, 1, 8);
		double safePeakGain = Math.Max(1.0, ntfPeakGain);
		double safeNativeRate = Math.Max(88200.0, nativeSampleRate);

		bool extendedBand = safeNativeRate >= SdmNtf512PlusMinimumNativeRate;
		double signalBandHz = extendedBand ? SdmNtf512PlusSignalBandHz : SdmNtfSignalBandHz;
		var (dcCount, pairFractions) = OptimizedAudioZeros(safeOrder);

		double[] numerator = { 1.0 };
		double numeratorAtNyquist = 1.0;
		for (int dc = 0; dc < dcCount; dc++)
		{
			numerator = MultiplyLinear(numerator, 1.0);
			numeratorAtNyquist *= 2.0;
		}
		foreach (double fraction in pairFractions)
		{
			double freqHz = Math.Clamp(fraction, 0.0, 0.999) * signalBandHz;
			double omega = 2.0 * Math.PI * freqHz / safeNativeRate;
			double cosine = Math.Cos(omega);
			numerator = MultiplyQuadratic(numerator, 2.0 * cosine);
			numeratorAtNyquist *= 2.0 + 2.0 * cosine;
		}

		double poleSpread = SdmNtfPoleSpreadByOrder[safeOrder - 1];
		double NyquistGainFor(double r)
		{
			var cand = MaximallyFlatPoles(safeOrder, r, poleSpread);
			return Math.Abs(numeratorAtNyquist) / Math.Max(1e-12, Math.Abs(EvaluateAtNyquist(cand.Denominator)));
		}

		double lowR = 0.0;
		double highR = 0.5;
		for (int expand = 0; expand < 64 && NyquistGainFor(highR) < safePeakGain; expand++)
		{
			lowR = highR;
			highR *= 2.0;
		}
		for (int iter = 0; iter < 160; iter++)
		{
			double midR = 0.5 * (lowR + highR);
			if (midR == lowR || midR == highR) break;
			if (NyquistGainFor(midR) < safePeakGain) lowR = midR;
			else highR = midR;
		}

		var poles = MaximallyFlatPoles(safeOrder, 0.5 * (lowR + highR), poleSpread);
		double poleRadius = Math.Clamp(poles.MaxPoleMagnitude, 0.0, 0.999999);
		double[] denomCoeffs = new double[safeOrder];
		double[] feedbackCoeffs = new double[safeOrder];
		for (int i = 0; i < safeOrder; i++)
		{
			double d = i + 1 < poles.Denominator.Length ? poles.Denominator[i + 1] : 0.0;
			double n = i + 1 < numerator.Length ? numerator[i + 1] : 0.0;
			denomCoeffs[i] = d;
			feedbackCoeffs[i] = d - n;
		}

		return (feedbackCoeffs, denomCoeffs, poleRadius);
	}

	public static double ResolveStackedHeadroomDb(SdmQualityProfile profile, int order, double nativeSampleRate, SdmExtraLoopMode extraLoop)
	{
		int transportRate = (int)Math.Max(1.0, Math.Round(nativeSampleRate / 16.0));
		double lowRateDb = order >= 6 && transportRate <= 400000 ? 1.5 : 0.0;
		double decisionDb = extraLoop switch
		{
			SdmExtraLoopMode.Horizon => 3.0,
			SdmExtraLoopMode.Extra => 1.5,
			_ => 0.0
		};

		bool isAdaptive = profile is SdmQualityProfile.Adaptive or SdmQualityProfile.AdaptiveLight or SdmQualityProfile.AdaptiveSuper;
		double highRateOffBonus = (order >= 6 && nativeSampleRate / 16.0 > 200000.0 && !isAdaptive && extraLoop == SdmExtraLoopMode.Off) ? 2.0 : 0.0;
		double insaneLowRateBonus = (profile == SdmQualityProfile.Insane && nativeSampleRate / 16.0 <= 200000.0 && extraLoop == SdmExtraLoopMode.Off) ? 1.0 : 0.0;
		double mergedDecision = (lowRateDb > 0 && extraLoop == SdmExtraLoopMode.Horizon && profile != SdmQualityProfile.Insane)
			? Math.Max(lowRateDb, decisionDb)
			: lowRateDb + decisionDb;

		return highRateOffBonus + insaneLowRateBonus + mergedDecision;
	}

	public void RecomputeCoefficients() => RecomputeCoefficients(preserveExplicitOrder: false);

	private void RecomputeCoefficients(bool preserveExplicitOrder)
	{
		var spec = GetQualitySpec(_qualityProfile);
		int order = preserveExplicitOrder ? Math.Clamp((int)_order, 3, 8) : spec.Order;
		if (preserveExplicitOrder) _order = (SdmOrder)order;

		PeakGain = spec.PeakGain;
		InputLimit = spec.InputLimit;
		StabilityLimit = spec.StabilityLimit;
		BaseHeadroomDb = spec.BaseHeadroomDb;
		DitherAmplitude = spec.DitherAmp;
		IsAdaptiveTier = spec.Adaptive;
		HasExtendedCompensation = spec.Ec;

		double nativeRate = NativeDsdSampleRate;
		IsExtended512FsBand = nativeRate >= SdmNtf512PlusMinimumNativeRate;

		var (fb, den, radius) = BuildBoundedNtf(order, PeakGain, nativeRate);
		_feedbackCoeffs = fb;
		_feedbackDenominatorCoeffs = den;
		PoleRadius = radius;

		if (IsAdaptiveTier)
		{
			var (rfb, rden, _) = BuildBoundedNtf(order, SdmNtfAdaptiveRelaxedPeakGain, nativeRate);
			_relaxedFeedbackCoeffs = rfb;
			_relaxedDenominatorCoeffs = rden;
		}
		else
		{
			_relaxedFeedbackCoeffs = Array.Empty<double>();
			_relaxedDenominatorCoeffs = Array.Empty<double>();
		}

		for (int ch = 0; ch < 2; ch++)
		{
			_filterStates[ch] = new double[order];
			_envelopeLevel[ch] = 0.0;
		}

		UpdateHeadroomAndProfileId();
	}

	private void UpdateHeadroomAndProfileId()
	{
		var spec = GetQualitySpec(_qualityProfile);
		int order = _feedbackCoeffs.Length > 0 ? _feedbackCoeffs.Length : spec.Order;
		double stacked = ResolveStackedHeadroomDb(_qualityProfile, order, NativeDsdSampleRate, _extraLoopMode);
		RecommendedHeadroomDb = spec.BaseHeadroomDb + stacked;

		string bandSuffix = IsExtended512FsBand ? "-512fs" : "";
		string decSuffix = _extraLoopMode switch
		{
			SdmExtraLoopMode.Horizon => "-h",
			SdmExtraLoopMode.Extra => "-x",
			_ => ""
		};
		string bandName = IsExtended512FsBand ? " 512+fs" : "";
		string decName = _extraLoopMode switch
		{
			SdmExtraLoopMode.Horizon => " Horizon",
			SdmExtraLoopMode.Extra => " Extra",
			_ => ""
		};

		ProfileId = $"{spec.Id}{bandSuffix}{decSuffix}";
		ProfileName = $"{spec.Name}{bandName}{decName}";
	}

	public void Reset()
	{
		_stabilityRecoveries = 0;
		_peakFeedbackState = 0.0;
		for (int ch = 0; ch < 2; ch++)
		{
			if (_filterStates[ch] != null) Array.Clear(_filterStates[ch], 0, _filterStates[ch].Length);
			_envelopeLevel[ch] = 0.0;
		}
	}

	private double NextDither()
	{
		if (_quantizerStrategy == SdmQuantizerStrategy.Off) return 0.0;
		_rngState = _rngState * 1664525u + 1013904223u;
		double r1 = (_rngState >> 16) / 65536.0 - 0.5;
		_rngState = _rngState * 1664525u + 1013904223u;
		double r2 = (_rngState >> 16) / 65536.0 - 0.5;
		return (r1 + r2) * DitherAmplitude;
	}

	/// <summary>
	/// 计算给定频率下的噪声传输函数 (NTF) 幅度 (dB)，精确使用 H(z) = (D(z) - C(z)) / D(z)
	/// </summary>
	public double ComputeNtfDb(double freqHz, double sampleRate)
	{
		double f = Math.Max(1.0, sampleRate);
		double p = 2.0 * Math.PI * Math.Max(0.0, freqHz) / f;
		int order = _feedbackCoeffs.Length;
		double realDenom = 1.0;
		double imagDenom = 0.0;
		double realNumFeedback = 0.0;
		double imagNumFeedback = 0.0;

		for (int i = 0; i < order; i++)
		{
			double u = p * (i + 1);
			double cosU = Math.Cos(u);
			double sinU = -Math.Sin(u);

			double d = i < _feedbackDenominatorCoeffs.Length ? _feedbackDenominatorCoeffs[i] : 0.0;
			double c = _feedbackCoeffs[i];

			realDenom += d * cosU;
			imagDenom += d * sinU;
			realNumFeedback += c * cosU;
			imagNumFeedback += c * sinU;
		}

		double denomMag = Math.Max(1e-15, Math.Sqrt(realDenom * realDenom + imagDenom * imagDenom));
		double numReal = realDenom - realNumFeedback;
		double numImag = imagDenom - imagNumFeedback;
		double numMag = Math.Sqrt(numReal * numReal + numImag * numImag);

		return 20.0 * Math.Log10(Math.Max(1e-12, numMag / denomMag));
	}

	/// <summary>
	/// 生成多级过采样 FIR 级联方案及各阶段抽头计数，用于工作台右侧 Inspector 与实时准入估算。
	/// </summary>
	public static IReadOnlyList<int> BuildFirStageTapPlan(
		SdmSoundProfile soundProfile,
		SdmFirTier firTier,
		SdmTargetRate targetRate,
		bool dsd512PreMod)
	{
		var info = GetSoundProfileInfo(soundProfile);
		int osr = (int)targetRate;
		int preModStages = osr >= 512 && dsd512PreMod ? 5 : 4; // e.g., 44.1k->705.6k (4 stages: 2x,4x,8x,16x)
		int totalStages = Math.Max(2, (int)Math.Round(Math.Log2(Math.Max(4, osr))));
		// Cap displayed polyphase breakdown at logical 2x stages (typically 4 to 6 stages)
		int firStages = Math.Clamp(preModStages + (osr >= 256 ? 1 : 0), 3, 6);
		int[] taps = new int[firStages];

		int tierMult = firTier switch
		{
			SdmFirTier.BalancedHeavy => 2,
			SdmFirTier.Heavy => 4,
			_ => 1
		};

		taps[0] = info.Base1xTaps;
		int nxBase = info.BaseNxTaps;
		for (int i = 1; i < firStages; i++)
		{
			int decay = 1 << Math.Min(3, i - 1);
			int raw = Math.Max(15, (nxBase / decay) | 1);
			if (firTier == SdmFirTier.Heavy)
			{
				raw = Math.Min(4095, raw * tierMult + 1);
			}
			else if (firTier == SdmFirTier.BalancedHeavy && i >= Math.Max(1, firStages - 2))
			{
				raw = Math.Min(2047, raw * 2 + 1);
			}
			taps[i] = raw % 2 == 0 ? raw + 1 : raw;
		}
		_ = totalStages;
		return taps;
	}

	/// <summary>
	/// 估算当前配置在实时音频引擎中的预算占用比 (与 0.80 实时准入线对比)。
	/// </summary>
	public double EstimateRealtimeRatio()
	{
		var spec = GetQualitySpec(_qualityProfile);
		double baseLoad = spec.Order * 0.018;
		double osrMult = (int)_targetRate / 64.0 * 0.28 + 0.72;
		double loopMult = _extraLoopMode switch
		{
			SdmExtraLoopMode.Extra => 1.85,
			SdmExtraLoopMode.Horizon => 2.75,
			_ => 1.0
		};
		var stageTaps = BuildFirStageTapPlan(_soundProfile, _firTier, _targetRate, _dsd512PreModulation);
		double firLoad = 0.0;
		foreach (int t in stageTaps) firLoad += t * 0.000045;
		double engineScale = _computeEngine switch
		{
			SdmComputeEngine.CpuAvx2 => 0.68,
			SdmComputeEngine.GpuAccelerated => 0.44,
			_ => 1.0
		};
		return Math.Clamp((baseLoad * osrMult * loopMult + firLoad) * engineScale, 0.04, 1.15);
	}

	/// <summary>
	/// 将一个 PCM 采样调制为 1-bit DSD (-1 或 +1)，支持 Adaptive 包络松弛、Extra 1-step 与 Horizon 2-step 预测误差反馈。
	/// </summary>
	public int ModulateSample(double inputSample, int channel)
	{
		int ch = Math.Min(channel, 1);
		int order = _feedbackCoeffs.Length;
		if (order == 0) return inputSample >= 0.0 ? 1 : -1;

		double x = inputSample;
		if (_soundProfile == SdmSoundProfile.WarmVintage)
		{
			x = x * 0.98 + 0.02 * (x * x * Math.Sign(x));
		}

		double clampedInput = Math.Clamp(x, -InputLimit, InputLimit);

		// Adaptive envelope tracking for blending between primary NTF and relaxed 1.35 NTF
		double[] coeffs = _feedbackCoeffs;
		double[] denom = _feedbackDenominatorCoeffs;
		double blend = 0.0;
		if (IsAdaptiveTier && _relaxedFeedbackCoeffs.Length == order)
		{
			double absIn = Math.Abs(clampedInput);
			_envelopeLevel[ch] = Math.Max(absIn, _envelopeLevel[ch] * 0.9985);
			blend = Math.Clamp((_envelopeLevel[ch] - 0.35) / 0.55, 0.0, 1.0);
		}

		double ComputeLoopFilter(double[] states, out double ecBias)
		{
			double sum = 0.0;
			ecBias = 0.0;
			for (int i = 0; i < order; i++)
			{
				double c = blend > 0.0
					? coeffs[i] * (1.0 - blend) + _relaxedFeedbackCoeffs[i] * blend
					: coeffs[i];
				sum += c * states[i];
			}
			if (HasExtendedCompensation && order >= 2)
			{
				// Extended compensation: slight high-frequency correlation breaker on states
				double ecWeight = _qualityProfile == SdmQualityProfile.AdaptiveSuper ? 0.028 : 0.016;
				ecBias = ecWeight * (states[0] - states[1]);
			}
			return sum;
		}

		double[] st = _filterStates[ch];
		double loopFilter = ComputeLoopFilter(st, out double ecTerm);
		double absLoop = Math.Abs(loopFilter);
		if (absLoop > _peakFeedbackState) _peakFeedbackState = absLoop;

		// Stability Guard
		if (absLoop > StabilityLimit)
		{
			_stabilityRecoveries++;
			Array.Clear(st, 0, order);
			loopFilter = 0.0;
			ecTerm = 0.0;
		}

		double dither = NextDither();
		double u0 = clampedInput + loopFilter + ecTerm;

		int chosenBit;
		if (_extraLoopMode == SdmExtraLoopMode.Off || order > 8)
		{
			chosenBit = (u0 + dither) >= 0.0 ? 1 : -1;
		}
		else
		{
			double EvaluateCandidateCost(int b0, int b1, bool twoStep)
			{
				double err0 = u0 - b0;
				double vNew0 = err0;
				for (int i = 0; i < order; i++)
				{
					double d = blend > 0.0
						? denom[i] * (1.0 - blend) + _relaxedDenominatorCoeffs[i] * blend
						: denom[i];
					vNew0 -= d * st[i];
				}
				double cost = vNew0 * vNew0 + 0.15 * err0 * err0;
				if (!twoStep) return cost;

				// 1-step forward prediction assuming smooth signal continuation
				double nextLoop = 0.0;
				for (int i = 0; i < order; i++)
				{
					double s = i == 0 ? vNew0 : st[i - 1];
					double c = blend > 0.0
						? coeffs[i] * (1.0 - blend) + _relaxedFeedbackCoeffs[i] * blend
						: coeffs[i];
					nextLoop += c * s;
				}
				double u1 = clampedInput + nextLoop;
				double err1 = u1 - b1;
				double vNew1 = err1 - denom[0] * vNew0;
				for (int i = 1; i < order; i++)
				{
					double d = blend > 0.0
						? denom[i] * (1.0 - blend) + _relaxedDenominatorCoeffs[i] * blend
						: denom[i];
					vNew1 -= d * st[i - 1];
				}
				return cost + 0.85 * (vNew1 * vNew1 + 0.1 * err1 * err1);
			}

			if (_extraLoopMode == SdmExtraLoopMode.Extra)
			{
				double cPos = EvaluateCandidateCost(+1, +1, twoStep: false);
				double cNeg = EvaluateCandidateCost(-1, -1, twoStep: false);
				chosenBit = cPos <= cNeg ? 1 : -1;
			}
			else
			{
				// Horizon 2-step joint decision {(b0, b1)} without added group delay
				double bestCost = double.PositiveInfinity;
				chosenBit = (u0 + dither) >= 0.0 ? 1 : -1;
				foreach (int b0 in new[] { -1, 1 })
				{
					foreach (int b1 in new[] { -1, 1 })
					{
						double c = EvaluateCandidateCost(b0, b1, twoStep: true);
						if (c < bestCost)
						{
							bestCost = c;
							chosenBit = b0;
						}
					}
				}
			}
		}

		// Update IIR filter state (shaped dither excluded from fed-back quantizer error as in ECHO v5)
		double quantError = u0 - chosenBit;
		double vNew = quantError;
		for (int i = 0; i < order; i++)
		{
			double d = blend > 0.0
				? denom[i] * (1.0 - blend) + _relaxedDenominatorCoeffs[i] * blend
				: denom[i];
			vNew -= d * st[i];
		}

		for (int i = order - 1; i > 0; i--)
		{
			st[i] = st[i - 1];
		}
		st[0] = vNew;

		return chosenBit;
	}

	/// <summary>
	/// 将交织 PCM 数据块编码为标准 DoP (DSD over PCM) 格式 (24-bit，带标准 0x05 / 0xFA 标记)
	/// </summary>
	public uint[] EncodeToDop(float[] interleavedPcm, int count, int channels)
	{
		int frames = count / channels;
		uint[] dopOutput = new uint[frames * channels];
		byte dopMarker = 0x05;

		for (int f = 0; f < frames; f++)
		{
			dopMarker = (byte)(dopMarker == 0x05 ? 0xFA : 0x05);
			for (int ch = 0; ch < channels; ch++)
			{
				float pcm = interleavedPcm[f * channels + ch];
				ushort dsd16Bits = 0;
				for (int b = 0; b < 16; b++)
				{
					int bit = ModulateSample(pcm, ch);
					if (bit > 0)
					{
						dsd16Bits |= (ushort)(1 << (15 - b));
					}
				}
				dopOutput[f * channels + ch] = ((uint)dopMarker << 16) | dsd16Bits;
			}
		}

		return dopOutput;
	}

	/// <summary>
	/// 将原生 DSD 位流封装进 DoP 帧 (Passthrough 直通模式)
	/// </summary>
	public uint[] EncodeDsdPassthroughToDop(ushort[] interleavedDsdWords, int count, int channels)
	{
		uint[] dopOutput = new uint[count];
		byte dopMarker = 0x05;
		int frames = count / channels;

		for (int f = 0; f < frames; f++)
		{
			dopMarker = (byte)(dopMarker == 0x05 ? 0xFA : 0x05);
			for (int ch = 0; ch < channels; ch++)
			{
				ushort dsd16 = interleavedDsdWords[f * channels + ch];
				dopOutput[f * channels + ch] = ((uint)dopMarker << 16) | dsd16;
			}
		}

		return dopOutput;
	}
}
