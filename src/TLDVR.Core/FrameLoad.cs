using System.Runtime.InteropServices;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // One delta per existing timing window. Machine-wide totals only, no
    // process enumeration or background application names. CPU time does
    // not attribute GPU work or identify the cause of long presents.
    [DllImport("kernel32.dll")]
    private static extern bool GetSystemTimes(out ulong idle,out ulong kernel,out ulong user);
    private ulong cpuTotal,cpuIdle,cpuGame;
    private bool cpuUnavailable;
    private string CpuLoad()
    {
        if(cpuUnavailable)return "unavailable";
        try {
            if(!GetSystemTimes(out ulong idle,out ulong kernel,out ulong user)){
                cpuUnavailable=true;
                return "unavailable";
            }
            using var self=System.Diagnostics.Process.GetCurrentProcess();
            ulong game=(ulong)self.TotalProcessorTime.Ticks,total=kernel+user;
            ulong previous=cpuTotal,oldIdle=cpuIdle,oldGame=cpuGame;
            cpuTotal=total;cpuIdle=idle;cpuGame=game;
            if(previous==0 || total<=previous || idle<oldIdle || game<oldGame)return "warming";
            double elapsed=total-previous, busy=100-100*(idle-oldIdle)/elapsed;
            double own=100*(game-oldGame)/elapsed;
            return FormattableString.Invariant($"{own:F1}/{Math.Max(0,busy-own):F1}");
        }catch{cpuUnavailable=true;return "unavailable";}
    }
}
