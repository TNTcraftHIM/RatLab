using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using FMOD;

namespace RatLab.Practice;

/// <summary>录下游戏自己混好的声音，不经过扬声器。用法：using var tap = new SoundTap(); 拍完调用 tap.Save("sound.wav")。</summary>
internal sealed class SoundTap : IDisposable
{
    private readonly List<short> _samples = new();
    // 混音线程一直拿着这个委托，要由托管端留住，不能让它被回收。
    private readonly DSP_READ_CALLBACK _read;
    private readonly ChannelGroup _master;
    private readonly DSP _dsp;
    private readonly int _rate;
    private float[] _block = new float[4096];
    private int _channels = 2;

    internal SoundTap()
    {
        var core = FMODUnity.RuntimeManager.CoreSystem;
        Must(core.getOutput(out var output));
        // -noaudio 启动时 FMOD 照常混音，但没有输出设备。换成别的输出，解除静音就会吵到正在用电脑的人。
        if (output != OUTPUTTYPE.NOSOUND)
            throw new InvalidOperationException($"SoundTap needs -noaudio, FMOD output is {output}");
        Must(core.getSoftwareFormat(out _rate, out _, out _));
        Must(core.getMasterChannelGroup(out _master));
        _read = Read;
        var description = new DSP_DESCRIPTION { numinputbuffers = 1, numoutputbuffers = 1, read = _read };
        Must(core.createDSP(ref description, out _dsp));
        Must(_master.addDSP(CHANNELCONTROL_DSP_INDEX.HEAD, _dsp));
        SetMute(false);
    }

    // 练习房静音启动。GameManager 每帧按设置写主音量，两处都要放开。
    private static void SetMute(bool mute)
    {
        GameSettings.Current.MasterVolume = mute ? 0 : 1;
        Must(FMODUnity.RuntimeManager.GetBus("bus:/").setMute(mute));
    }

    // 在混音线程上运行：抄一份，原样交还。
    private RESULT Read(ref DSP_STATE state, IntPtr input, IntPtr output, uint length, int inChannels, ref int outChannels)
    {
        int count = (int)length * inChannels;
        if (_block.Length < count)
            _block = new float[count];
        Marshal.Copy(input, _block, 0, count);
        Marshal.Copy(_block, 0, output, count);
        lock (_samples)
        {
            _channels = inChannels;
            for (int i = 0; i < count; i++)
                _samples.Add((short)(Math.Max(-1, Math.Min(1, _block[i])) * short.MaxValue));
        }
        return RESULT.OK;
    }

    /// <summary>扔掉已经录到的，从现在重新开始。和画面的第一帧对齐时用。</summary>
    internal void Restart()
    {
        lock (_samples)
            _samples.Clear();
    }

    /// <summary>写成 16 位 WAV，返回秒数和最大振幅（0～1）。振幅是 0 就说明什么都没录到。</summary>
    internal (float Seconds, float Peak) Save(string path)
    {
        short[] samples;
        lock (_samples)
            samples = _samples.ToArray();
        using var file = new BinaryWriter(File.Create(path));
        int bytes = samples.Length * 2;
        file.Write("RIFF".ToCharArray());
        file.Write(36 + bytes);
        file.Write("WAVEfmt ".ToCharArray());
        file.Write(16);
        file.Write((short)1);
        file.Write((short)_channels);
        file.Write(_rate);
        file.Write(_rate * _channels * 2);
        file.Write((short)(_channels * 2));
        file.Write((short)16);
        file.Write("data".ToCharArray());
        file.Write(bytes);
        int peak = 0;
        foreach (short sample in samples)
        {
            file.Write(sample);
            peak = Math.Max(peak, Math.Abs((int)sample));
        }
        return ((float)samples.Length / _channels / _rate, (float)peak / short.MaxValue);
    }

    public void Dispose()
    {
        SetMute(true);
        Must(_master.removeDSP(_dsp));
        Must(_dsp.release());
    }

    private static void Must(RESULT result)
    {
        if (result != RESULT.OK)
            throw new InvalidOperationException("FMOD: " + result);
    }
}
