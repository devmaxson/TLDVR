using System.Runtime.InteropServices;
using System.Threading;

namespace TLDVR.Core;

// Optional process-local Unity OpenXR provider dispatch. Only observes the
// existing calls, never issues an XR call of its own. Counters are cumulative.
// A successful xrEndFrame is NOT evidence that a headset displayed the image.
internal static unsafe class JournalSubmission
{
    // x64 prefixes from openxr.h. The layer and its views belong to the
    // caller and are read only for the duration of a successful xrEndFrame.
    [StructLayout(LayoutKind.Sequential)]
    private struct FrameState { public int type; public nint next; public long display,period; public uint render; }
    [StructLayout(LayoutKind.Sequential)]
    private struct FrameEnd { public int type; public nint next; public long display; public int blend; public uint count; public Projection** layers; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Projection { public int type; public nint next; public ulong flags; public nint space; public uint count; public View* views; }
    [StructLayout(LayoutKind.Sequential)]
    private struct View { public int type; public nint next; public float x,y,z,w; }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int Resolver(nint instance,byte* name,nint* address);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int WaitCall(nint session,nint info,FrameState* state);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int SimpleCall(nint handle,nint info);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int EndCall(nint session,FrameEnd* info);

    // Keep callbacks alive until process exit, including through scene changes.
    private static class Callbacks
    {
        internal static readonly Resolver resolver=Resolve;
        internal static readonly WaitCall waiter=Wait;
        internal static readonly SimpleCall starter=Begin, releaser=Release;
        internal static readonly EndCall submitter=End;
    }
    private static nint loader,wait,begin,release,end;
    private static int waits,visible,begun,released,entries,ended,stereo,advanced,turned,errors,lastResult;
    private static long lastDisplay;
    private static float lastX,lastY,lastZ,lastW;

    internal static nint Observe(nint original)
    {
        if (original==0 || IntPtr.Size!=8 || sizeof(FrameEnd)!=40 || sizeof(FrameState)!=40 ||
            sizeof(Projection)!=48 || sizeof(View)!=32) return original;
        nint observer=Marshal.GetFunctionPointerForDelegate(Callbacks.resolver);
        if(original==observer)return original;
        nint previous=Interlocked.CompareExchange(ref loader,original,IntPtr.Zero);
        return previous==0 || previous==original ? observer : original;
    }

    private static bool Is(byte* name,string expected)
    {
        for(int i=0;i<expected.Length;i++)if(name[i]!=expected[i])return false;
        return name[expected.Length]==0;
    }

    private static void Route(nint* address,ref nint target,nint observer)
    {
        if(*address==observer)return;
        nint saved=Interlocked.CompareExchange(ref target,*address,IntPtr.Zero);
        // Do not redirect a different provider on re-initialisation.
        if(saved==0 || saved==*address)*address=observer;
    }

    private static int Resolve(nint instance,byte* name,nint* address)
    {
        int result=((delegate* unmanaged[Stdcall]<nint,byte*,nint*,int>)loader)(instance,name,address);
        if(result!=0 || name==null || address==null || *address==0)return result;
        try {
            if(Is(name,"xrWaitFrame"))Route(address,ref wait,Marshal.GetFunctionPointerForDelegate(Callbacks.waiter));
            else if(Is(name,"xrBeginFrame"))Route(address,ref begin,Marshal.GetFunctionPointerForDelegate(Callbacks.starter));
            else if(Is(name,"xrReleaseSwapchainImage"))Route(address,ref release,Marshal.GetFunctionPointerForDelegate(Callbacks.releaser));
            else if(Is(name,"xrEndFrame"))Route(address,ref end,Marshal.GetFunctionPointerForDelegate(Callbacks.submitter));
        }catch { /* The original resolution remains usable. */ }
        return result;
    }

    private static void Record(int result,ref int success)
    {
        if(result==0)Interlocked.Increment(ref success);
        else {Volatile.Write(ref lastResult,result);Interlocked.Increment(ref errors);}
    }

    private static int Wait(nint session,nint info,FrameState* state)
    {
        int result=((delegate* unmanaged[Stdcall]<nint,nint,FrameState*,int>)wait)(session,info,state);
        Record(result,ref waits);
        if(result==0 && state!=null && state->type==44 && state->render!=0)Interlocked.Increment(ref visible);
        return result;
    }

    private static int Begin(nint session,nint info)
    {
        int result=((delegate* unmanaged[Stdcall]<nint,nint,int>)begin)(session,info);
        Record(result,ref begun);
        return result;
    }

    private static int Release(nint swapchain,nint info)
    {
        int result=((delegate* unmanaged[Stdcall]<nint,nint,int>)release)(swapchain,info);
        Record(result,ref released);
        return result;
    }

    private static int End(nint session,FrameEnd* info)
    {
        Interlocked.Increment(ref entries);
        int result=((delegate* unmanaged[Stdcall]<nint,FrameEnd*,int>)end)(session,info);
        Record(result,ref ended);
        if(result!=0 || info==null || info->type!=12)return result;
        if(info->display>Interlocked.Exchange(ref lastDisplay,info->display))Interlocked.Increment(ref advanced);
        for(uint i=0;info->layers!=null && i<info->count && i<8;i++){
            var layer=info->layers[i];
            if(layer==null || layer->type!=35 || layer->count!=2 || layer->views==null)continue;
            var view=layer->views;
            if(view->type!=48)continue;
            if(view->x!=lastX || view->y!=lastY || view->z!=lastZ || view->w!=lastW)Interlocked.Increment(ref turned);
            lastX=view->x;lastY=view->y;lastZ=view->z;lastW=view->w;
            Interlocked.Increment(ref stereo);
            break;
        }
        return result;
    }

    internal static string Summary => Volatile.Read(ref end)==IntPtr.Zero ? "unobserved" :
        $"wait={Volatile.Read(ref waits)} render={Volatile.Read(ref visible)} begin={Volatile.Read(ref begun)} release={Volatile.Read(ref released)} endIn={Volatile.Read(ref entries)} ok={Volatile.Read(ref ended)} stereo={Volatile.Read(ref stereo)} later={Volatile.Read(ref advanced)} rotationChanges={Volatile.Read(ref turned)} nonzero={Volatile.Read(ref errors)} lastNonzero={Volatile.Read(ref lastResult)}";
}
