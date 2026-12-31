using Il2Cpp;
using HarmonyLib;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    [ThreadStatic] private static bool assessingSprint;
    private bool triedSprintPatch;
    private void InstallSprintInput()
    {
        if(triedSprintPatch || viewOnly)return;
        triedSprintPatch=true;
        try {
            _harmony.Patch(AccessTools.Method(typeof(PlayerManager),nameof(PlayerManager.PlayerCanSprint),Type.EmptyTypes),
                prefix:new HarmonyMethod(typeof(CoreMod),nameof(BeginSprintQuery)),
                finalizer:new HarmonyMethod(typeof(CoreMod),nameof(FinishSprintQuery)));
        }catch(Exception e){LoggerInstance.Warning("VR sprint direction unavailable: "+e.Message);}
    }
    private static void BeginSprintQuery(out bool __state)
    {
        __state=assessingSprint;
        assessingSprint=true;
    }
    private static Exception FinishSprintQuery(Exception __exception,bool __state)
    {
        assessingSprint=__state;
        return __exception;
    }
}
