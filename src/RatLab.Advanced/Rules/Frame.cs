using System.Runtime.InteropServices;

namespace RatLab.Advanced;

// 同一代协议的发送端和接收端共享布局。增删字段须同步更新频道版本和长度测试。
internal enum Phase { Off, Lobby, Match }

[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal partial struct Frame
{
    public ulong Actor;
    public double BoostUntil;
    public Phase Phase;
    public Job Job;
    public int Confirmed;
    public int Players;
    public int Charges;
    public float Wait;
    public float GripLock;
    public float Rewind;
    public int Guards;
    public int CageLocation;
}
