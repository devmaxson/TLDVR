using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Linq;
using System.Diagnostics;
using System.Windows.Forms;
using Microsoft.Win32;
using System.Globalization;
using System.Threading.Tasks;

[assembly:System.Reflection.AssemblyProduct("The Long Dark VR")]
[assembly:System.Reflection.AssemblyTitle("The Long Dark VR")]
[assembly:System.Reflection.AssemblyCompany("devmaxson")]
[assembly:System.Reflection.AssemblyVersion("@VERSION@.0")]
[assembly:System.Reflection.AssemblyFileVersion("@VERSION@.0")]
[assembly:System.Reflection.AssemblyInformationalVersion("@VERSION@")]
partial class Setup {
 const string Version="@VERSION@", Hash="@PAYLOAD@", AssetsHash="@ASSETS@", Build="@NATIVE@", Loader="#MLHASH#", Proxy="@PROXY@";
 const string Boot="tld_Data/boot.config", XR="xrsdk-pre-init-library=UnityOpenXR";
 const string Core="Mods/TLDVR.Core.dll", Diagnostic="Mods/TLDVR.Diagnostics.dll";

 static readonly Encoding Utf=new UTF8Encoding(false,true);
 static bool de=CultureInfo.CurrentUICulture.TwoLetterISOLanguageName=="de";
 static string L(string a,string b){return de?a:Localized(b);}
 static void Need(bool ok,string error){if(!ok)throw new InvalidOperationException(error);}
 static string Digest(Stream s){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(s)).Replace("-","").ToLowerInvariant();}
 static string Sha(string p){if(!File.Exists(p))return "-";using(var s=File.OpenRead(p))return Digest(s);}
 static string RootId(string root){return Digest(new MemoryStream(Utf.GetBytes(root.ToUpperInvariant()))).Substring(0,20);}
 static string StateRoot(string root){
  string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
#if PRIVATE_QA
  var test=Environment.GetEnvironmentVariable("TLDVR_QA_INSTALL_STATE");
  if(!string.IsNullOrEmpty(test))local=Path.GetFullPath(test);
#endif
  Need(!string.IsNullOrEmpty(local),"Local application folder is unavailable");
  return At(Path.GetFullPath(local),"TLDVR/Installations/"+RootId(root));
 }
 static string Vault(string root,string version){return At(StateRoot(root),"Install-"+version);}
 static string LocalAssetsPath(){return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"TLDVR-LocalAssets.zip");}
 static FileStream OpenLocalAssets(string root){
#if PRIVATE_QA
  string path=LocalAssetsPath();
#else
  string path=GenerateLocalAssets(root);
#endif
  Need(File.Exists(path),L("Die lokal erzeugten Körperressourcen fehlen.","The locally generated body assets are missing."));
  var file=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read);
  try{Need(Digest(file)==AssetsHash,"Invalid local asset archive");file.Position=0;return file;}
  catch{file.Dispose();throw;}
 }
 static string Find(){
  var path=Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamPath",null) as string;
  var roots=new List<string>();
  if(!string.IsNullOrEmpty(path)){
   roots.Add(path);
   string vdf=Path.Combine(path,@"steamapps\libraryfolders.vdf");
   if(File.Exists(vdf))foreach(Match m in Regex.Matches(File.ReadAllText(vdf),"\"path\"\\s*\"([^\"]+)\""))roots.Add(m.Groups[1].Value.Replace(@"\\",@"\"));
  }
  foreach(string r in roots){
   string x=Path.Combine(r,@"steamapps\common\TheLongDark");
   if(File.Exists(Path.Combine(x,"tld.exe")))return ActualPath(x);
  }
  return "";
 }
 static string At(string root,string relative){
  root=Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
  for(string parent=root;!string.IsNullOrEmpty(parent);parent=Path.GetDirectoryName(parent))
   if(Directory.Exists(parent))Need((File.GetAttributes(parent)&FileAttributes.ReparsePoint)==0,"Linked directory: "+parent);
  Need(!Path.IsPathRooted(relative) && !relative.Contains(":") && !relative.Contains("..") && !relative.Contains("\\"),"Invalid path");
  string p=root;
  foreach(string part in relative.Split('/')){
   Need(part.Length>0 && part!="." && part==part.TrimEnd('.',' '),"Invalid name");
   p=Path.Combine(p,part);
   if(File.Exists(p)||Directory.Exists(p))Need((File.GetAttributes(p)&FileAttributes.ReparsePoint)==0,"Linked path: "+p);
  }
  p=Path.GetFullPath(p);
  Need(p.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase),"Invalid destination");
  return p;
 }
 static string Pending(string stage,string name){
  // Keep the staging path independent of long wardrobe and loader filenames.
  return At(stage,Digest(new MemoryStream(Utf.GetBytes(name))).Substring(0,32));
 }
 static void Closed(){Need(Process.GetProcessesByName("tld").Length==0,L("Bitte The Long Dark zuerst beenden.","Close The Long Dark first."));}
 static void Set(string file,string expected,string from,string desired){
  if(Sha(file)==desired)return;
  Need(Sha(file)==expected,"File changed: "+file);
  if(desired=="-"){File.Delete(file);return;}
  Directory.CreateDirectory(Path.GetDirectoryName(file));
  string temp=file+".vr-"+Guid.NewGuid().ToString("N").Substring(0,8);
  try{
   File.Copy(from,temp,false);
   Need(Sha(temp)==desired && Sha(file)==expected,"Verification failed: "+file);
   if(expected=="-")File.Move(temp,file);else File.Replace(temp,file,null);
  }finally{if(File.Exists(temp))File.Delete(temp);}
 }
 const string CurrentBuild="@BUILD580@";
 static bool LegacyPair(string core,string diag){return core=="@PREVCORE@" && diag=="@PREVDIAG@";}
 static bool CurrentPair(string core,string diag){return core=="@CORE580@" && diag=="@DIAG580@";}
 static string Run(string action,string target){
  Need(!string.IsNullOrWhiteSpace(target),"Select The Long Dark");
  string root=ActualPath(target);
  using(var gate=new System.Threading.Mutex(false,@"Local\TLDVR.Setup."+RootId(root))){
   bool entered=false;
   try{try{entered=gate.WaitOne(0);}catch(System.Threading.AbandonedMutexException){entered=true;}
    Need(entered,"Another setup is running for this installation");return RunLocked(action,root);
   }finally{if(entered)gate.ReleaseMutex();}
  }
 }
 static string RunLocked(string action,string target){
  Need(!string.IsNullOrWhiteSpace(target),"Select The Long Dark");
  string root=ActualPath(target);
  Need(File.Exists(At(root,"tld.exe")) && File.Exists(At(root,Boot)),L("Bitte den Ordner mit tld.exe auswählen.","Select the folder containing tld.exe."));
  Closed();
  string vault=Vault(root,Version);
  string receipt=Path.Combine(vault,"files.tsv");
  string end=Path.Combine(vault,"removed");
  if(action=="remove" || action=="remove-clear"){
   Need(File.Exists(receipt),L("Für diese Version liegt keine Installation vor.","This version has no installation record."));
   bool moveLoader=InstalledLoader(receipt)&&!ForeignMods(root);
   if(!File.Exists(end))Restore(root,vault,receipt,!moveLoader&&InstalledLoader(receipt));
   ArchiveGenerated(root,vault,moveLoader,action!="remove-clear");
   Unregister(root,vault);
#if !PRIVATE_QA
   ClearGeneration(root);
#endif
   return L("Mod entfernt. Spielstände sind erhalten.","Mod removed. Your saves have been preserved.");
  }
  Need(Sha(At(root,"GameAssembly.dll"))==Build,L("Diese Mod benötigt die Windows-Steam-Version 2.61.","This mod requires Steam for Windows, version 2.61."));
  Need(!File.Exists(At(root,"Mods/TLDVR.SimulatorBootstrap.dll")),"Simulator active");
#if !PRIVATE_QA
  Need(SupportedContent(root),L("WINTERMUTE (Episode 5) und TALES müssen installiert sein.","WINTERMUTE (Episode 5) and TALES must be installed."));
  if(action=="install")EnsureDotNet(root);
#endif
  using(var fs=Resource("TLDVR.Payload")){
   Need(Digest(fs)==Hash,L("Die Installationsdaten sind unvollständig oder verändert.","Invalid installer payload."));
   fs.Position=0;
   using(var zip=new ZipArchive(fs,ZipArchiveMode.Read))
#if !PRIVATE_QA
   using(var loaderStream=File.OpenRead(LoaderArchive(root)))
   using(var upstream=new ZipArchive(loaderStream,ZipArchiveMode.Read))
#endif
   using(var localStream=OpenLocalAssets(root))
#if !PRIVATE_QA
   using(var xrStream=File.OpenRead(At(GenerationRoot(root),"native-xr.zip")))
   using(var nativeXR=new ZipArchive(xrStream,ZipArchiveMode.Read))
#endif
   using(var local=new ZipArchive(localStream,ZipArchiveMode.Read)){
    var records=new List<string>();
    string boot=At(root,Boot);
    string text=Utf.GetString(File.ReadAllBytes(boot));
    Need(text.Contains("build-guid=2f9fd7416baa47b994af7dde5b4868c4"),"Unsupported boot.config");
    var keys=Regex.Split(text.TrimStart('\ufeff'),"\\r\\n|\\n|\\r").Where(v=>v.TrimStart().StartsWith("xrsdk-pre-init-library",StringComparison.OrdinalIgnoreCase)).ToArray();
    Need(keys.Length==0 || (keys.Length==1 && keys[0].Trim()==XR),"Conflicting XR configuration");
    string old=Sha(At(root,Core)),diag=Sha(At(root,Diagnostic));
    bool activeReceipt=File.Exists(receipt)&&!File.Exists(end);
    bool ownCurrent=activeReceipt&&File.Exists(At(vault,"installed"))&&File.ReadAllText(At(vault,"installed"),Utf).Trim()==Hash;
    bool ownLoader=ownCurrent&&InstalledLoader(receipt);
    bool update=PreviousPackage(root,old,diag);
    bool previous=LegacyPair(old,diag);
    bool hasLoader=Sha(At(root,"MelonLoader/net6/MelonLoader.dll"))==Loader &&
     (Sha(At(root,"winhttp.dll"))==Proxy||Sha(At(root,"version.dll"))==Proxy);
    if(!hasLoader && !ownLoader)Need(!File.Exists(At(root,"winhttp.dll"))&&!File.Exists(At(root,"version.dll"))&&!Directory.Exists(At(root,"MelonLoader")),
      L("Vorhandener Loader ist unbekannt. Benötigt wird MelonLoader 0.7.3 x64.","Unknown loader detected. Requires MelonLoader 0.7.3 x64."));
    var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    var contents=new Dictionary<string,ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
    var entries=zip.Entries.Concat(local.Entries);
#if !PRIVATE_QA
    entries=entries.Concat(upstream.Entries.Where(x=>!String.IsNullOrEmpty(x.Name)&&!x.Name.EndsWith(".pdb",StringComparison.OrdinalIgnoreCase))).Concat(nativeXR.Entries);
#endif
    foreach(var item in entries){
     string name=item.FullName;
#if !PRIVATE_QA
     if(name=="version.dll")name="winhttp.dll";
#endif
     Need(Permitted(name),"Invalid archive entry: "+name);
     Need(names.Add(name),"Duplicate payload");
     Need(!name.StartsWith("Mods/TLDVR.FullBody/")||local.GetEntry(name)==item,"Game asset content must come from the local generator");
     if(local.GetEntry(name)==item)Need(name.StartsWith("Mods/TLDVR.FullBody/"),"Unexpected local asset content");
     if(hasLoader&&!ownLoader&&LoaderFile(name))continue;
     contents.Add(name,item);
     string path=At(root,name);
     string before=Sha(path),after;
     using(var s=item.Open())after=Digest(s);
     if(before==after)continue;
     Need(before=="-"||((name==Core||name==Diagnostic)&&previous)||(update&&(name==Core||name==Diagnostic||name=="TLDVR/build.txt")),L("Abweichende Datei bleibt erhalten. ","Preserving unknown file. ")+path);
     records.Add(name+"\t"+before+"\t"+after);
    }
    byte[] config=null;
    if(keys.Length==0){
     string nl=text.Contains("\r\n")?"\r\n":"\n";
     config=Utf.GetBytes(text+(text.EndsWith("\n")?"":nl)+XR+nl);
     records.Add(Boot+"\t"+Sha(boot)+"\t"+Digest(new MemoryStream(config)));
    }
    if(records.Count==0)return L("Alle VR-Dateien sind bereits installiert.","All VR files are already installed.");
    if(ownCurrent){
     var owned=File.ReadAllLines(receipt,Utf).Select(s=>s.Split('\t')).ToDictionary(x=>x[0],x=>x[2],StringComparer.OrdinalIgnoreCase);
     foreach(var line in records){
      var x=line.Split('\t');string expected;
      Need(x[1]=="-"&&owned.TryGetValue(x[0],out expected)&&expected==x[2],"Repair would overwrite or add an unowned file");
     }
     if(action=="check")return L("Fehlende Moddateien können repariert werden.","Missing mod files can be repaired.");
     Need(action=="install","Unknown action");
     var repair=At(vault,"repair-"+Guid.NewGuid().ToString("N"));
     Directory.CreateDirectory(repair);
     var written=new List<string[]>();
     try{
      foreach(var line in records){
       var x=line.Split('\t');string file=Pending(repair,x[0]);
       using(var f=File.Create(file))using(var s=contents[x[0]].Open())s.CopyTo(f);
       Need(Sha(file)==x[2],"Damaged repair payload");
       Set(At(root,x[0]),"-",file,x[2]);written.Add(x);
      }
     }catch{
      foreach(var x in written.AsEnumerable().Reverse())Set(At(root,x[0]),x[2],null,"-");
      throw;
     }finally{
      foreach(string file in Directory.EnumerateFiles(repair))File.Delete(file);
      Directory.Delete(repair,false);
     }
     return L("Installation repariert.","Installation repaired.");
    }
    Need(!activeReceipt,L("Bitte zuerst diese Version wiederherstellen.","Restore this installation first."));
    if(action=="check")return "Verified. Files to install: "+records.Count;
    Need(action=="install","Unknown action");
    Closed();
    if(Directory.Exists(vault)){
     Need(File.Exists(end)||!Directory.EnumerateFileSystemEntries(vault).Any(),"Check incomplete setup in "+vault);
     Directory.Move(vault,vault+"-"+Guid.NewGuid().ToString("N").Substring(0,8));
    }
    Directory.CreateDirectory(vault);
    string stage=Path.Combine(vault,"pending");
    Directory.CreateDirectory(stage);
    var created=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    try{
    foreach(var line in records){
     var x=line.Split('\t');
     string dst=At(root,x[0]);
     for(string d=Path.GetDirectoryName(dst);!Directory.Exists(d);d=Path.GetDirectoryName(d))created.Add(d.Substring(root.Length+1).Replace('\\','/'));
     if(x[1]!="-"){
      string backup=At(vault,"original/"+x[0]);
      Directory.CreateDirectory(Path.GetDirectoryName(backup));File.Copy(dst,backup);
      Need(Sha(backup)==x[1],"Backup failed");
     }
     string prepared=Pending(stage,x[0]);
     Directory.CreateDirectory(Path.GetDirectoryName(prepared));
     if(x[0]==Boot)File.WriteAllBytes(prepared,config);
     else using(var f=File.Create(prepared))using(var s=contents[x[0]].Open())s.CopyTo(f);
     Need(Sha(prepared)==x[2],"Damaged payload");
    }
    Closed();
    File.WriteAllLines(Path.Combine(vault,"created.txt"),created,Utf);
    File.WriteAllLines(receipt,records,Utf);
    }catch{File.WriteAllText(end,"Cancelled before installation",Utf);throw;}
    try{
     foreach(var line in records){
      var x=line.Split('\t');
      Set(At(root,x[0]),x[1],Pending(stage,x[0]),x[2]);
     }
     foreach(var line in records){
      var x=line.Split('\t');
      Need(Sha(At(root,x[0]))==x[2],"Verification failed: "+x[0]);
     }
     Register(root,vault);
     File.WriteAllText(Path.Combine(vault,"installed"),Hash,Utf);
    }catch{Restore(root,vault,receipt);Unregister(root,vault);throw;}
    RestorePreferences(root);
    foreach(var line in records){
     string p=Pending(stage,line.Split('\t')[0]);
     try{if(File.Exists(p))File.Delete(p);}catch(IOException){}
    }
    return L("Installation abgeschlossen. Starte jetzt dein OpenXR-Headset und öffne The Long Dark in Steam.","Installation complete. Start your OpenXR headset and open The Long Dark in Steam.");
   }
  }
 }
 static bool Permitted(string name){
  return name=="TLDVR/SessionLog.exe" || name=="TLDVR/build.txt" || name=="TLDVR/LICENSE" || name=="TLDVR/THIRD_PARTY_NOTICES.md" || name==Boot || name==Core || name==Diagnostic || name=="winhttp.dll" || name.StartsWith("MelonLoader/") ||
    name.StartsWith("Mods/TLDVR.FullBody/") || name.StartsWith("UserLibs/Unity") ||
    name=="tld_Data/Plugins/x86_64/openxr_loader.dll" || name=="tld_Data/Plugins/x86_64/UnityOpenXR.dll" ||
    name=="tld_Data/UnitySubsystems/UnityOpenXR/UnitySubsystemsManifest.json";
 }
 static void Restore(string root,string vault,string receipt,bool keepLoader=false){
  var files=File.ReadAllLines(receipt,Utf).Select(s=>s.Split('\t')).Reverse().Where(x=>!keepLoader || !LoaderFile(x[0])).ToArray();
  foreach(var x in files){
   Need(x.Length==3 && Permitted(x[0]),"Invalid record");
   string current=Sha(At(root,x[0]));
   Need(current==x[1]||current==x[2],L("Veränderte Datei bleibt erhalten. ","Preserving changed file. ")+x[0]);
   if(x[1]!="-")Need(Sha(At(vault,"original/"+x[0]))==x[1],"Changed original backup");
  }
  Closed();
  foreach(var x in files){
   var p=At(root,x[0]);
   Set(p,x[2],At(vault,"original/"+x[0]),x[1]);
   Need(Sha(p)==x[1],"Restore failed: "+p);
  }
  foreach(var n in File.ReadAllLines(Path.Combine(vault,"created.txt"),Utf).OrderByDescending(k=>k.Length)){
   if(!files.Any(x=>x[0].StartsWith(n+"/",StringComparison.Ordinal)))continue;
   string d=At(root,n);
   if(Directory.Exists(d)&&!Directory.EnumerateFileSystemEntries(d).Any())Directory.Delete(d,false);
  }
  File.WriteAllText(Path.Combine(vault,"removed"),DateTime.UtcNow.ToString("o"),Utf);
 }
 [STAThread] static int Main(string[] args){
  AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling",false);
  AppContext.SetSwitch("Switch.System.IO.BlockLongPaths",false);
  #if PREVIEW
  if(args.Length==4 && (args[0]=="preview"||args[0]=="preview-remove")){CultureInfo.CurrentUICulture=CultureInfo.GetCultureInfo(args[3]);de=CultureInfo.CurrentUICulture.TwoLetterISOLanguageName=="de";Application.EnableVisualStyles();Preview(args[1],args[2],args[0]=="preview-remove");return 0;}
  #endif
  if(args.Length==2 && args[0]=="/uninstall")return WindowsRemove(args[1]);
  if(args.Length==2){
   try{Console.WriteLine(Run(args[0],args[1]));return 0;}catch(Exception e){Console.Error.WriteLine(e.Message);return 1;}
  }
  Application.EnableVisualStyles();
        return ShowSetup();
    }
}
