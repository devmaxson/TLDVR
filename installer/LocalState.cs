using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;

partial class Setup {
    static readonly string[] GamePreferences={
        "Mods/TLDVR.GripCalibration.tsv",
        "UserData/TLDVR/FullBody/Holsterpositionen.json",
        "UserData/TLDVR/FullBody/Standhoehe.txt"
    };

    static bool LoaderDisabled(string root){
        try{
            string config=At(root,"UserData/Loader.cfg");
            if(!File.Exists(config)||new FileInfo(config).Length>262144)return false;
            bool loader=false;
            foreach(string line in File.ReadLines(config)){
                string setting=line.Split('#')[0].Trim();
                if(setting.StartsWith("[")){loader=setting=="[loader]";continue;}
                if(!loader)continue;
                var kv=setting.Split('=');
                if(kv.Length==2&&kv[0].Trim()=="disable")return kv[1].Trim()=="true";
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return false;
    }

    static bool LoaderFile(string name){
        return name=="winhttp.dll" || name.StartsWith("MelonLoader/",StringComparison.OrdinalIgnoreCase);
    }

    static bool InstalledLoader(string receipt){
        return File.ReadAllLines(receipt,Utf).Any(line=>line.StartsWith("winhttp.dll\t-\t",StringComparison.Ordinal));
    }

    static bool ForeignMods(string root){
        foreach(string area in new[]{"Mods","Plugins"}){
            string directory=At(root,area);
            if(!Directory.Exists(directory))continue;
            foreach(string file in FilesUnder(root,area)){
                string name=Path.GetFileName(file);
                if(name.EndsWith(".dll",StringComparison.OrdinalIgnoreCase) && name!="TLDVR.Core.dll" && name!="TLDVR.Diagnostics.dll")return true;
            }
        }
        return false;
    }

    // Enumerate only regular files in the exact requested namespace. Reject
    // directory junctions before entering them rather than following links.
    static IEnumerable<string> FilesUnder(string root,string relative){
        string path=At(root,relative);
        if(File.Exists(path)){yield return relative;yield break;}
        if(!Directory.Exists(path))yield break;
        foreach(string file in Directory.EnumerateFiles(path)){
            string name=relative+"/"+Path.GetFileName(file);
            At(root,name);yield return name;
        }
        foreach(string directory in Directory.EnumerateDirectories(path)){
            string name=relative+"/"+Path.GetFileName(directory);
            foreach(string file in FilesUnder(root,name))yield return file;
        }
    }

    static void PruneEmpty(string root,string relative){
        string path=At(root,relative);
        if(!Directory.Exists(path))return;
        foreach(string child in Directory.EnumerateDirectories(path).ToArray())
            PruneEmpty(root,relative+"/"+Path.GetFileName(child));
        if(!Directory.EnumerateFileSystemEntries(path).Any())Directory.Delete(path,false);
    }

    static void CopyVerified(string from,string destination){
        string expected=Sha(from);
        Need(expected!="-","Source file is missing");
        Directory.CreateDirectory(Path.GetDirectoryName(destination));
        if(Sha(destination)==expected)return;
        Need(!File.Exists(destination),"Preservation target already exists");
        File.Copy(from,destination,false);
        Need(Sha(destination)==expected && Sha(from)==expected,"Preserved file verification failed");
    }

    static void ArchiveArea(string root,string relative,string recovery){
        foreach(string file in FilesUnder(root,relative).ToArray()){
            string source=At(root,file);
            // A Steam session repeats its unique run identifier in the folder
            // and filenames. Appending it to the installation vault can exceed
            // legacy Windows path limits even when the source is readable.
            bool shorten=Path.Combine(recovery,file.Replace('/','\\')).Length>=240;
            string stored=shorten?"long/"+Digest(new MemoryStream(Utf.GetBytes(file))):file;
            string backup=At(recovery,stored);
            CopyVerified(source,backup);
            Need(Sha(source)==Sha(backup),"File changed during preservation");
            if(shorten){
                string mapping=stored+"\t"+file+"\t"+Sha(backup)+Environment.NewLine;
                File.AppendAllText(At(recovery,"long-paths.tsv"),mapping,Utf);
            }
            File.Delete(source);
        }
        PruneEmpty(root,relative);
    }

    static void RestorePreferences(string root){
        try{
            string preferences=At(StateRoot(root),"preferences");
            foreach(string name in GamePreferences){
                string from=At(preferences,name),target=At(root,name);
                if(File.Exists(from) && !File.Exists(target))CopyVerified(from,target);
            }
        }catch(Exception e){Console.Error.WriteLine("Local preferences retained: "+e.Message);}
    }

    static void DeleteIfPresent(string file){
        if(File.Exists(file))File.Delete(file);
    }

    static void ArchiveGenerated(string root,string vault,bool ownLoader,bool keepPreferences){
        Closed();
        string recovery=At(vault,"r/"+Guid.NewGuid().ToString("N").Substring(0,10));
        string preferences=At(StateRoot(root),"preferences");
        foreach(string name in GamePreferences){
            string path=At(root,name);
            if(!keepPreferences){
                DeleteIfPresent(path);
                DeleteIfPresent(At(preferences,name));
                continue;
            }
            if(File.Exists(path)){
                var previous=At(preferences,name);
                if(File.Exists(previous) && Sha(previous)!=Sha(path))
                    ArchiveArea(preferences,name,At(recovery,"p"));
                CopyVerified(path,previous);
            }
            DeleteIfPresent(path);
        }
        if(!keepPreferences)PruneEmpty(StateRoot(root),"preferences");
        ArchiveArea(root,"UserData/TLDVR",recovery);
        if(ownLoader){
            // These are regenerated by our private loader on its first run.
            // Preserve unrecognized files and diagnostics outside the game.
            const string generator="MelonLoader/Dependencies/Il2CppAssemblyGenerator/";
            foreach(string area in new[]{"MelonLoader/Il2CppAssemblies",generator+"UnityDependencies",generator+"Cpp2IL"}){
                foreach(string file in FilesUnder(root,area).ToArray()){
                    string dir=file.Substring(0,file.LastIndexOf('/'));
                    if((dir==area || dir==generator+"Cpp2IL/cpp2il_out") && file.EndsWith(".dll",StringComparison.OrdinalIgnoreCase) ||
                        file==generator+"Cpp2IL/Cpp2IL.exe" || file=="MelonLoader/Il2CppAssemblies/MethodAddressToToken.db" ||
                        file=="MelonLoader/Il2CppAssemblies/MethodXrefScanCache.db")File.Delete(At(root,file));
                }
            }
            DeleteIfPresent(At(root,generator+"Config.cfg"));
            foreach(string area in new[]{"MelonLoader","UserData/Loader.cfg","UserData/MelonPreferences.cfg"})
                ArchiveArea(root,area,recovery);
        }
        foreach(string directory in new[]{"Mods","Plugins","UserLibs","UserData","TLDVR","tld_Data/UnitySubsystems"}){
            var path=At(root,directory);
            if(Directory.Exists(path)&&!Directory.EnumerateFileSystemEntries(path).Any())Directory.Delete(path,false);
        }
        if(!keepPreferences){
            string profile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TLDVR");
#if PRIVATE_QA
            var test=Environment.GetEnvironmentVariable("TLDVR_QA_INSTALL_STATE");
            if(!string.IsNullOrEmpty(test))profile=Path.Combine(Path.GetFullPath(test),"TLDVR");
#endif
            foreach(string name in new[]{"VR-Optionen.ini","VR-Optionen.ini.bak"})
                DeleteIfPresent(At(profile,name));
        }
    }
}
