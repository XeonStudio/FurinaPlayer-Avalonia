using System;

namespace FurinaPlayer.Audio.Dsp;

public sealed class FurinaPlayerDspChain
{
	private const float DefaultSafeVolumeCapDb = -0.5f;

	private double _sampleRate = 44100.0;
	private bool _safetyLimiterEnabled = true;

	private bool _dcHighpassEnabled = true;
	private float _dcHighpassCutoffHz = 5.0f;
	private float _dcAlpha = 0.99928f;
	private float[] _dcPrevIn = new float[8];
	private float[] _dcPrevOut = new float[8];

	private float _safeVolumeCapDb = DefaultSafeVolumeCapDb;
	private float _safeCeilingLinear = (float)Math.Pow(10.0, DefaultSafeVolumeCapDb / 20.0);

	private bool _antiPopFadeEnabled = true;
	private float _antiPopFadeMs = 45.0f;
	private int _antiPopFadeTotalFrames;
	private int _antiPopFadeFramesRemaining;

	public FurinaPlayerEqProcessor Eq { get; }
	public FurinaPlayerConvolutionProcessor Convolution { get; }
	public FurinaPlayerReplayGainProcessor ReplayGain { get; }
	public FurinaPlayerCompressorProcessor Compressor { get; }
	public FurinaPlayerMultibandProcessor Multiband { get; }
	public FurinaPlayerDeEsserProcessor DeEsser { get; }
	public FurinaPlayerLimiterProcessor Limiter { get; }
	public FurinaPlayerSpatialProcessor Spatial { get; }
	public FurinaNeoverbProcessor Neoverb { get; }
	public FurinaSoundEffectsProcessor SoundEffects { get; }
	public FurinaPlayerHeadroomProcessor Headroom { get; }
	public FurinaPlayerPcmResampler Resampler { get; }
	public FurinaPlayerSdmModulator SdmModulator { get; }
	public DspRackOrder RackOrder { get; }
	public LockFreeAudioVisualBuffer VisualBuffer => LockFreeAudioVisualBuffer.Instance;

	public bool SafetyLimiterEnabled
	{
		get => _safetyLimiterEnabled;
		set => _safetyLimiterEnabled = value;
	}

	public bool DcHighpassEnabled
	{
		get => _dcHighpassEnabled;
		set => _dcHighpassEnabled = value;
	}

	public float DcHighpassCutoffHz
	{
		get => _dcHighpassCutoffHz;
		set
		{
			_dcHighpassCutoffHz = Math.Clamp(value, 2.0f, 20.0f);
			UpdateDcHighpassCoeff();
		}
	}

	public float SafeVolumeCapDb
	{
		get => _safeVolumeCapDb;
		set
		{
			_safeVolumeCapDb = Math.Clamp(value, -12.0f, -0.1f);
			_safeCeilingLinear = (float)Math.Pow(10.0, _safeVolumeCapDb / 20.0);
		}
	}

	public bool AntiPopFadeEnabled
	{
		get => _antiPopFadeEnabled;
		set => _antiPopFadeEnabled = value;
	}

	public float AntiPopFadeMs
	{
		get => _antiPopFadeMs;
		set => _antiPopFadeMs = Math.Clamp(value, 0.0f, 200.0f);
	}

	public void TriggerAntiPopFade()
	{
		if (!_antiPopFadeEnabled || _antiPopFadeMs <= 0.01f)
		{
			_antiPopFadeFramesRemaining = 0;
			return;
		}
		_antiPopFadeTotalFrames = Math.Max(1, (int)Math.Round(_sampleRate * (_antiPopFadeMs / 1000.0)));
		_antiPopFadeFramesRemaining = _antiPopFadeTotalFrames;
	}

	private void UpdateDcHighpassCoeff()
	{
		double sr = Math.Max(1.0, _sampleRate);
		_dcAlpha = (float)(1.0 / (1.0 + (2.0 * Math.PI * _dcHighpassCutoffHz / sr)));
	}

	public FurinaPlayerDspChain(double sampleRate = 44100.0)
	{
		_sampleRate = sampleRate;
		Eq = new FurinaPlayerEqProcessor(sampleRate);
		Convolution = new FurinaPlayerConvolutionProcessor();
		ReplayGain = new FurinaPlayerReplayGainProcessor();
		Compressor = new FurinaPlayerCompressorProcessor();
		Multiband = new FurinaPlayerMultibandProcessor(sampleRate);
		DeEsser = new FurinaPlayerDeEsserProcessor(sampleRate);
		Limiter = new FurinaPlayerLimiterProcessor(sampleRate);
		Spatial = new FurinaPlayerSpatialProcessor();
		Neoverb = new FurinaNeoverbProcessor();
		SoundEffects = new FurinaSoundEffectsProcessor();
		Headroom = new FurinaPlayerHeadroomProcessor();
		Resampler = new FurinaPlayerPcmResampler();
		SdmModulator = new FurinaPlayerSdmModulator();
		RackOrder = new DspRackOrder();

		Prepare(sampleRate);
	}

	public void Prepare(double sampleRate)
	{
		_sampleRate = Math.Max(1.0, sampleRate);
		Eq.Prepare(_sampleRate);
		Convolution.Prepare(_sampleRate);
		ReplayGain.Prepare(_sampleRate);
		Compressor.Prepare(_sampleRate);
		Multiband.Prepare(_sampleRate);
		DeEsser.Prepare(_sampleRate);
		Limiter.Prepare(_sampleRate);
		Spatial.Prepare(_sampleRate);
		Neoverb.Prepare(_sampleRate);
		SoundEffects.Prepare(_sampleRate);
		Headroom.Prepare(_sampleRate);
		Resampler.Prepare((int)_sampleRate);
		SdmModulator.Reset();
		Array.Clear(_dcPrevIn, 0, _dcPrevIn.Length);
		Array.Clear(_dcPrevOut, 0, _dcPrevOut.Length);
		UpdateDcHighpassCoeff();
	}

	public void Reset()
	{
		Eq.Reset();
		Convolution.Reset();
		ReplayGain.Reset();
		Compressor.Reset();
		Multiband.Reset();
		DeEsser.Reset();
		Limiter.Reset();
		Spatial.Reset();
		Neoverb.Reset();
		SoundEffects.Reset();
		Headroom.Reset();
		Resampler.Reset();
		SdmModulator.Reset();
		Array.Clear(_dcPrevIn, 0, _dcPrevIn.Length);
		Array.Clear(_dcPrevOut, 0, _dcPrevOut.Length);
		TriggerAntiPopFade();
	}

	public void ProcessBlock(float[] buffer, int offset, int count, int channels)
	{
		if (count <= 0 || channels <= 0) return;

		var modules = RackOrder.GetOrderSnapshot();
		for (int i = 0; i < modules.Length; i++)
		{
			var mod = modules[i];
			if (RackOrder.IsBypassed(mod)) continue;

			switch (mod)
			{
				case DspRackModuleId.ReplayGain:
					ReplayGain.ProcessInterleaved(buffer, offset, count, channels);
					break;
				case DspRackModuleId.Equalizer:
					Eq.ProcessInterleaved(buffer, offset, count, channels);
					break;
				case DspRackModuleId.Convolution:
					Convolution.ProcessInterleaved(buffer, offset, count, channels);
					break;
				case DspRackModuleId.Compressor:
					Compressor.ProcessInterleaved(buffer, offset, count, channels);
					break;
				case DspRackModuleId.MultibandCompressor:
					Multiband.ProcessInterleaved(buffer, offset, count, channels);
					break;
				case DspRackModuleId.DeEsser:
					DeEsser.ProcessInterleaved(buffer, offset, count, channels);
					break;
				case DspRackModuleId.Crossfeed:
					Spatial.ProcessCrossfeed(buffer, offset, count, channels);
					Spatial.ProcessVirtualStage(buffer, offset, count, channels);
					Neoverb.ProcessInterleaved(buffer, offset, count, channels);
					break;
				case DspRackModuleId.StereoField:
					Spatial.ProcessStereoField(buffer, offset, count, channels);
					SoundEffects.ProcessInterleaved(buffer, offset, count, channels);
					break;
				case DspRackModuleId.ChannelMatrix:
					Spatial.ProcessChannelMatrix(buffer, offset, count, channels);
					Spatial.ProcessChannelTool(buffer, offset, count, channels);
					break;
				case DspRackModuleId.Headroom:
					Headroom.ProcessInterleaved(buffer, offset, count, channels);
					break;
				case DspRackModuleId.Resampler:
					// Live variable-rate multi-stage resampling executes via FurinaSrcSampleProvider
					break;
				case DspRackModuleId.SdmModulator:
					// SDM engages for DSD streaming mode
					break;
				case DspRackModuleId.Limiter:
					Limiter.ProcessInterleaved(buffer, offset, count, channels);
					break;
			}
		}

		if (_dcHighpassEnabled)
		{
			ApplyDcHighpass(buffer, offset, count, channels);
		}

		if (_safetyLimiterEnabled)
		{
			ApplySafetyLimiter(buffer, offset, count, _safeCeilingLinear);
		}

		if (_antiPopFadeEnabled && _antiPopFadeFramesRemaining > 0)
		{
			ApplyAntiPopFade(buffer, offset, count, channels);
		}

		// Push to real-time 60fps lock-free visual buffer for waveform, spectrum, and loudness metering
		LockFreeAudioVisualBuffer.Instance.PushSamples(buffer, offset, count, channels);
		try
		{
			InsightProAnalyzer.Shared.PushSamples(buffer.AsSpan(offset, count), channels, (int)Math.Round(_sampleRate));
		}
		catch
		{
		}
	}

	private void ApplyDcHighpass(float[] buffer, int offset, int count, int channels)
	{
		if (channels > _dcPrevIn.Length)
		{
			Array.Resize(ref _dcPrevIn, channels);
			Array.Resize(ref _dcPrevOut, channels);
		}

		float alpha = _dcAlpha;
		int chIdx = 0;
		for (int i = offset; i < offset + count; i++)
		{
			float x = buffer[i];
			if (float.IsNaN(x) || float.IsInfinity(x)) x = 0f;
			float y = alpha * (_dcPrevOut[chIdx] + x - _dcPrevIn[chIdx]);
			_dcPrevIn[chIdx] = x;
			_dcPrevOut[chIdx] = y;
			buffer[i] = y;
			if (++chIdx >= channels) chIdx = 0;
		}
	}

	private void ApplyAntiPopFade(float[] buffer, int offset, int count, int channels)
	{
		int total = Math.Max(1, _antiPopFadeTotalFrames);
		int end = offset + count;
		for (int i = offset; i < end && _antiPopFadeFramesRemaining > 0; i += channels)
		{
			float progress = 1.0f - (float)_antiPopFadeFramesRemaining / total;
			float gain = 0.5f * (1.0f - (float)Math.Cos(Math.PI * Math.Clamp(progress, 0.0f, 1.0f)));
			int frameEnd = Math.Min(i + channels, end);
			for (int c = i; c < frameEnd; c++)
			{
				buffer[c] *= gain;
			}
			_antiPopFadeFramesRemaining--;
		}
	}

	private static void ApplySafetyLimiter(float[] buffer, int offset, int count, float ceiling)
	{
		for (int i = offset; i < offset + count; i++)
		{
			float s = buffer[i];
			if (float.IsNaN(s) || float.IsInfinity(s))
			{
				buffer[i] = 0f;
				continue;
			}
			float abs = Math.Abs(s);
			if (abs > ceiling)
			{
				float sign = Math.Sign(s);
				// Smooth soft-knee saturation
				float over = abs - ceiling;
				float saturated = ceiling + (1.0f - (float)Math.Exp(-over)) * (1.0f - ceiling);
				buffer[i] = sign * Math.Min(0.999f, saturated);
			}
		}
	}
}
