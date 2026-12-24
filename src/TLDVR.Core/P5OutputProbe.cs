using System.Runtime.InteropServices;
using System.Collections.Concurrent;

namespace TLDVR.Core;

// Opt this process alone out of communication ducking. No samples, endpoint changes or mixer writes.
// All COM work stays off the render thread. Only report the current process.
internal static class P5OutputProbe
{
    internal static readonly ConcurrentQueue<string> Results = new();
    private static int started;
    internal static void Begin(bool title)
    {
        if (!OperatingSystem.IsWindows()) return;
        int flag = title ? 1 : 2;
        if ((Interlocked.Or(ref started, flag) & flag) != 0) return;
        string phase = title ? "menu" : "game";
        var worker = new Thread(() =>
        {
            try
            {
                if (!OperatingSystem.IsWindows()) return;
                Thread.Sleep(1800);
                var result = Measure();
                for (int retry = 0; result == null && retry < (title ? 4 : 2); retry++)
                {
                    Thread.Sleep(3000);
                    result = Measure();
                }
                Results.Enqueue(phase + " " + (result ?? "no active process session"));
            }
            catch(Exception e) { Results.Enqueue(phase+" unavailable "+e.GetType().Name+" "+e.HResult); }
        }) { IsBackground = true, Name = "TLDVR output check" };
        worker.SetApartmentState(ApartmentState.MTA);
        worker.Start();
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static string Measure()
    {
        var owned = new List<object>();
        T Keep<T>(T obj) where T:class { if (obj != null) owned.Add(obj); return obj; }
        try
        {
            var devices = (Devices)Keep(Activator.CreateInstance(Type.GetTypeFromCLSID(
                new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"),true)));
            devices.Active(0,1,out var list); Keep(list);
            list.Count(out int count);
            string best = null;
            float peak = -1;
            for (int i=0;i<count;i++)
            {
                try
                {
                    list.Item(i,out var device); Keep(device);
                    var iid = typeof(Manager).GUID;
                    device.Activate(ref iid,23,IntPtr.Zero,out var manager); Keep(manager);
                    manager.Sessions(out var sessions); Keep(sessions);
                    sessions.Count(out int size);
                    for(int j=0;j<size;j++)
                    {
                        sessions.Item(j,out var raw); Keep(raw);
                        var session = (Control)raw;
                        if (session.Pid(out uint id) != 0) continue; // Exclude shared sessions too.
                        if(id != Environment.ProcessId) continue;
                        session.State(out int state);
                        if(state != 1) continue;
                        int preference = session.SetDuckingPreference(true);
                        var volume = (Volume)raw;
                        volume.Level(out float level);
                        volume.Muted(out bool muted);
                        var meter = (Meter)raw;
                        float max=0;
                        for(int sample=0;sample<60;sample++)
                        {
                            meter.Peak(out float value);
                            max=Math.Max(max,value);
                            Thread.Sleep(40);
                        }
                        if(max<=peak) continue;
                        peak=max;
                        best=FormattableString.Invariant($"active=True muted={muted} volume={level:F3} peak={peak:F6} noDuckHR={preference}");
                    }
                }
                catch(COMException) { /* an endpoint can disappear on headset connection */ }
            }
            return best;
        }
        finally
        {
            for(int i=owned.Count-1;i>=0;i--) Marshal.ReleaseComObject(owned[i]);
        }
    }

    [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Devices { void Active(int flow,int state,out DeviceList list); }
    [ComImport,Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface DeviceList { void Count(out int count); void Item(int n,out Device dev); }
    [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Device { void Activate(ref Guid iid,int ctx,IntPtr options,out Manager manager); }
    [ComImport,Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Manager { void Skip1(); void Skip2(); void Sessions(out Sessions sessions); }
    [ComImport,Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Sessions { void Count(out int count); void Item(int n,[MarshalAs(UnmanagedType.IUnknown)]out object session); }
    [ComImport,Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Control
    {
        void State(out int state);
        void Skip2(); void Skip3(); void Skip4(); void Skip5(); void Skip6(); void Skip7();
        void Skip8(); void Skip9(); void Skip10(); void Skip11(); [PreserveSig] int Pid(out uint pid);
        [PreserveSig] int IsSystemSoundsSession();
        [PreserveSig] int SetDuckingPreference([MarshalAs(UnmanagedType.Bool)] bool optOut);
    }
    [ComImport,Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Meter { void Peak(out float peak); }
    [ComImport,Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Volume { void Skip1(); void Level(out float level); void Skip3(); void Muted([MarshalAs(UnmanagedType.Bool)]out bool value); }
}
