#if !STORY
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using UnityEngine;
using SceneManager=UnityEngine.SceneManagement.SceneManager;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // Exact 2.61 Survival + TFTFT command metadata, including native aliases.
    // Replace only the console's blocking prefab scan. Never touch the asset
    // loader, command registration, ownership, or actual gear instances.
    private sealed class CommandNames
    {
        public System.Collections.Generic.Dictionary<string,string[]> byComponent { get; set; }
        public System.Collections.Generic.Dictionary<string,string> bySearch { get; set; }
    }
    private static CommandNames commandNames;
    private static string commandIndexPath;
    private static bool commandIndexAttempted;
    private static bool commandIndexInstalled;
    private const string ExpectedCommandIndex = "8c6bec0238bd3d130bbf39d7904666df9654c855186d0f797864c77be6c73757";
    private void PrepareCommandIndex()
    {
        try {
            if(commandIndexInstalled)return;
            if(Application.version!="2.61")return;
            string root=Path.GetDirectoryName(Application.dataPath);
            bool Same(string file,string expected){
                using var s=File.OpenRead(Path.Combine(root,file));
                using var hash=SHA256.Create();
                return Convert.ToHexString(hash.ComputeHash(s)).Equals(expected,StringComparison.OrdinalIgnoreCase);
            }
            if(Directory.EnumerateFiles(Path.Combine(root,"Mods"),"*.dll",SearchOption.AllDirectories)
                .Select(Path.GetFileName).Any(n=>n is not ("TLDVR.Core.dll" or "TLDVR.Diagnostics.dll" or "ModSettings.dll" or "DeveloperConsole.dll" or "TLDVR.SimulatorBootstrap.dll")))return;
            if(!Same("tld_Data/StreamingAssets/aa/catalog.json","5590f6be9e0e0bdbc737a0c99745afcdea05f09c34d579e34220274a34723f88")
                || !Same("tld_dlc/TFTFT/DLC01.json","2e4aea7736423c2ae680de89ecd27d38159b139aeb7b695da806e78e4da75063"))return;
            // This table belongs to the installed game. Populate it locally on
            // the first native scan and only reuse hash-matched data.
            commandIndexPath=Path.Combine(MelonLoader.Utils.MelonEnvironment.UserDataDirectory,
                "TLDVR", "CommandIndex.json");
            if(File.Exists(commandIndexPath) && new FileInfo(commandIndexPath).Length==66030){
                var bytes=File.ReadAllBytes(commandIndexPath);
                if(Convert.ToHexString(SHA256.HashData(bytes)).Equals(ExpectedCommandIndex,StringComparison.OrdinalIgnoreCase)){
                    var data=JsonSerializer.Deserialize<CommandNames>(bytes);
                    if(data?.bySearch?.Count==1313 && data.byComponent?.Count==9){
                        commandNames=data;
                        commandIndexAttempted=true;
                    }
                }
            }
            _harmony.Patch(AccessTools.DeclaredMethod(typeof(ConsoleManager),"StoreAutoCompleteGearNames",Type.EmptyTypes),
                prefix:new HarmonyMethod(typeof(CoreMod),nameof(UseCommandIndex)),
                postfix:new HarmonyMethod(typeof(CoreMod),nameof(CacheCommandIndex)));
            commandIndexInstalled=true;
        }catch(Exception e){LoggerInstance.Msg("VR-BOOT native lookup retained: "+e.Message);}
    }
    private static void CacheCommandIndex()
    {
        if(commandIndexAttempted || string.IsNullOrEmpty(commandIndexPath))return;
        if(SceneManager.GetActiveScene().name!="MainMenu_DLC01")return;
        commandIndexAttempted=true;
        string temporary=null;
        try{
            var sourceComponents=ConsoleManager.m_ComponentNameToGearNames;
            var sourceNames=ConsoleManager.m_SearchStringToGearNames;
            if(sourceComponents?.Count!=9 || sourceNames?.Count!=1313)return;
            var data=new CommandNames{
                byComponent=new System.Collections.Generic.Dictionary<string,string[]>(),
                bySearch=new System.Collections.Generic.Dictionary<string,string>()
            };
            foreach(var pair in sourceComponents){
                var names=new System.Collections.Generic.List<string>();
                foreach(var name in pair.Value)names.Add(name);
                data.byComponent.Add(pair.Key,names.ToArray());
            }
            foreach(var pair in sourceNames)data.bySearch.Add(pair.Key,pair.Value);
            byte[] bytes=JsonSerializer.SerializeToUtf8Bytes(data);
            if(!Convert.ToHexString(SHA256.HashData(bytes)).Equals(ExpectedCommandIndex,StringComparison.OrdinalIgnoreCase))return;
            Directory.CreateDirectory(Path.GetDirectoryName(commandIndexPath));
            temporary=commandIndexPath+"."+Guid.NewGuid().ToString("N")+".tmp";
            File.WriteAllBytes(temporary,bytes);
            File.Move(temporary,commandIndexPath,true);
            MelonLogger.Msg("VR-BOOT local native command index cached");
        }catch(Exception e){MelonLogger.Warning("VR-BOOT local index cache unavailable: "+e.Message);}
        finally{if(temporary!=null){try{File.Delete(temporary);}catch{}}}
    }
    private static bool UseCommandIndex()
    {
        var index=commandNames;
        commandNames=null;
        if(index==null)return true;
        try{
            if(SceneManager.GetActiveScene().name!="MainMenu_DLC01")return true;
            var components=ConsoleManager.m_ComponentNameToGearNames;
            var names=ConsoleManager.m_SearchStringToGearNames;
            if(components==null || names==null || components.Count!=0 || names.Count!=0)return true;
            var watch=System.Diagnostics.Stopwatch.StartNew();
            try{
                foreach(var pair in index.byComponent){
                    var list=new Il2CppSystem.Collections.Generic.List<string>();
                    foreach(var name in pair.Value)list.Add(name);
                    components.Add(pair.Key,list);
                }
                foreach(var pair in index.bySearch)names.Add(pair.Key,pair.Value);
                if(components.Count!=9 || names.Count!=1313)throw new InvalidDataException("Incomplete console index");
            }catch{components.Clear();names.Clear();throw;}
            MelonLogger.Msg("VR-BOOT native command index populated in ms="+watch.ElapsedMilliseconds);
            return false;
        }catch(Exception e){MelonLogger.Warning("VR-BOOT native index fallback: "+e.Message);return true;}
    }
}

#endif
