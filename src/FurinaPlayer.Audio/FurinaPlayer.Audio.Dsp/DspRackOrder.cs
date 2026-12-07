using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace FurinaPlayer.Audio.Dsp;

public enum DspRackModuleId
{
	Equalizer = 0,
	Convolution = 1,
	ReplayGain = 2,
	Compressor = 3,
	Crossfeed = 4,
	StereoField = 5,
	ChannelMatrix = 6,
	Headroom = 7,
	Resampler = 8,
	SdmModulator = 9,
	MultibandCompressor = 10,
	DeEsser = 11,
	Limiter = 12,
	VirtualStage = 13
}

public sealed class DspRackOrder
{
	public static readonly DspRackModuleId[] DefaultOrder =
	{
		DspRackModuleId.ReplayGain,
		DspRackModuleId.Equalizer,
		DspRackModuleId.Convolution,
		DspRackModuleId.Compressor,
		DspRackModuleId.MultibandCompressor,
		DspRackModuleId.Crossfeed,
		DspRackModuleId.StereoField,
		DspRackModuleId.ChannelMatrix,
		DspRackModuleId.Headroom,
		DspRackModuleId.Resampler,
		DspRackModuleId.SdmModulator,
		DspRackModuleId.DeEsser,
		DspRackModuleId.Limiter,
		DspRackModuleId.VirtualStage
	};

	private readonly List<DspRackModuleId> _order = new();
	private readonly bool[] _bypassedFlags = new bool[16];
	private volatile DspRackModuleId[] _orderSnapshot = Array.Empty<DspRackModuleId>();
	private readonly object _lock = new();

	/// <summary>
	/// Lock-free immutable snapshot of the current rack order.
	/// </summary>
	public IReadOnlyList<DspRackModuleId> Order => _orderSnapshot;

	/// <summary>
	/// Returns the lock-free array snapshot for zero-allocation audio thread iteration.
	/// </summary>
	public DspRackModuleId[] GetOrderSnapshot() => _orderSnapshot;

	public DspRackOrder()
	{
		ResetToDefault();
	}

	public void ResetToDefault()
	{
		lock (_lock)
		{
			_order.Clear();
			_order.AddRange(DefaultOrder);
			_orderSnapshot = _order.ToArray();
			for (int i = 0; i < _bypassedFlags.Length; i++)
			{
				Volatile.Write(ref _bypassedFlags[i], false);
			}
		}
	}

	public void SetOrder(IEnumerable<DspRackModuleId> order)
	{
		if (order == null) return;
		lock (_lock)
		{
			var list = order.Distinct().ToList();
			// Add any missing modules at the end
			foreach (var mod in DefaultOrder)
			{
				if (!list.Contains(mod))
				{
					list.Add(mod);
				}
			}
			_order.Clear();
			_order.AddRange(list);
			_orderSnapshot = _order.ToArray();
		}
	}

	public void SetBypassed(DspRackModuleId module, bool bypassed)
	{
		int idx = (int)module;
		if ((uint)idx < (uint)_bypassedFlags.Length)
		{
			Volatile.Write(ref _bypassedFlags[idx], bypassed);
		}
	}

	public bool IsBypassed(DspRackModuleId module)
	{
		int idx = (int)module;
		return (uint)idx < (uint)_bypassedFlags.Length && Volatile.Read(ref _bypassedFlags[idx]);
	}

	public static string GetModuleName(DspRackModuleId module) => module switch
	{
		DspRackModuleId.Equalizer => "EQ 均衡器 (10段/双二阶)",
		DspRackModuleId.Convolution => "房间校正 / 耳机 FIR 卷积",
		DspRackModuleId.ReplayGain => "ReplayGain 回放增益",
		DspRackModuleId.Compressor => "动态压缩器 (Soft-Knee)",
		DspRackModuleId.Crossfeed => "Crossfeed 双耳互馈 (Bauer)",
		DspRackModuleId.StereoField => "声场扩展 / M/S 平衡",
		DspRackModuleId.ChannelMatrix => "声道矩阵 (2x2 路由)",
		DspRackModuleId.Headroom => "Headroom 余量衰减",
		DspRackModuleId.Resampler => "升频采样转换 (最高 384kHz)",
		DspRackModuleId.SdmModulator => "PCM 转 DSD 调制器 (SDM)",
		DspRackModuleId.MultibandCompressor => "三频段动态压缩器 (FurinaPlayer Multiband)",
		DspRackModuleId.DeEsser => "动态去齿音 (FurinaPlayer De-Esser)",
		DspRackModuleId.Limiter => "安全真峰值限幅 (FurinaPlayer Limiter)",
		DspRackModuleId.VirtualStage => "虚拟声场与模拟音箱 (FurinaPlayer Virtual Stage)",
		_ => module.ToString()
	};
}
