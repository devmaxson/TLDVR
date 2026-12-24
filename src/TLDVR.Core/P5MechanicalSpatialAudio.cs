using Il2Cpp;
using System.Diagnostics;
using System.Runtime.InteropServices;
using UnityEngine;

namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private static bool _p5SpatialBankAttempted,_p5SpatialBankReady;
    private static IntPtr _p5SpatialBankInput;

    private void PrepareP5MechanicalSpatialBank()
    {
        if(_p5SpatialBankAttempted)return;
        _p5SpatialBankAttempted=true;
        var timer=Stopwatch.StartNew();
        try{
            // Exact installed2.60 definitions only. A changed source/language
            // keeps the original sounds; optional audio cannot stop gameplay.
            var language=AkSoundEngine.GetCurrentLanguage();
            if(language!="English(US)")throw new InvalidOperationException("Unqualified native bank language "+language);
            var directory=Path.Combine(Application.streamingAssetsPath,"Audio","GeneratedSoundBanks","Windows");
            var structures=File.ReadAllBytes(Path.Combine(directory,language,"_BaseStructures.bnk"));
            var events=File.ReadAllBytes(Path.Combine(directory,"_BaseEvents.bnk"));
            var bytes=P5NativeSpatialBankBytes.Build(structures,events);
            if(bytes.Length!=1666)throw new InvalidDataException("Qualified native wrapper extent differs");
            // The installed SDK MemoryCopy input is16-byte aligned and retained
            // for the whole process. No original bank is unloaded or modified.
            _p5SpatialBankInput=Marshal.AllocHGlobal(bytes.Length+15);
            var aligned=new IntPtr((_p5SpatialBankInput.ToInt64()+15)&~15L);
            Marshal.Copy(bytes,0,aligned,bytes.Length);
            var status=AkSoundEngine.LoadBankMemoryCopy(aligned,(uint)bytes.Length,out var bankId);
            if(status!=AKRESULT.AK_Success||bankId!=P5NativeSpatialBankBytes.Id(P5NativeSpatialBankBytes.BankName))
                throw new InvalidOperationException("Native wrapper registration "+status);
            foreach(var original in P5NativeSpatialBankBytes.OriginalTargets()){
                var info=new AkPositioningInfo();
                try{
                    var result=AkSoundEngine.GetPositioningInfo(P5NativeSpatialBankBytes.NodeId(original),info);
                    if(result!=AKRESULT.AK_Success||(int)info.e3DSpatializationMode!=1)
                        throw new InvalidOperationException("Native wrapper Position mode unavailable "+original);
                }finally{info.Dispose();}
            }
            _p5SpatialBankReady=true;
            LoggerInstance.Msg($"P5-AUDIO spatial-bank-ready bankId={bankId} bytes={bytes.Length} nodes=8 nativeMode=Position originalBanksUnchanged=True prepareMs={timer.Elapsed.TotalMilliseconds:F2}");
        }catch(Exception e){
            LoggerInstance.Warning($"P5-AUDIO original-mechanical-sounds-retained reason={e.GetType().Name}:{e.Message}");
        }
    }

    private static string P5MechanicalAudioEvent(string original)
        =>_p5SpatialBankReady&&P5NativeSpatialBankBytes.TryEvent(original,out var alias)?alias:original;
}
