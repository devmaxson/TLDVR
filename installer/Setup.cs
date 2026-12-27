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
   bool previous=PreviousPackage(root,Sha(At(root,Core)),Sha(At(root,Diagnostic)));
   var versions=new List<string>{Version};
   bool moveLoader;
   if(previous){
    // Uninstall straight from an update offer. Fold old delta installers
    // into the initial receipt, so no previous mod version is reactivated.
    HashSet<string> created;
    Dictionary<string,string[]> rows;
    Dictionary<string,string> originals;
    versions=ReadHistory(root,out created,out rows,out originals);
    vault=Vault(root,versions[0]);
    bool ownsLoader=rows.ContainsKey("winhttp.dll")&&rows["winhttp.dll"][1]=="-";
    moveLoader=ownsLoader&&!ForeignMods(root);
    RestoreFiles(root,rows.Values,created,name=>originals[name],ownsLoader&&!moveLoader);
   }else{
    Need(File.Exists(receipt)&&!File.Exists(end),L("Für diese Version liegt keine Installation vor.","This version has no installation record."));
    bool ownsLoader=InstalledLoader(receipt);
    moveLoader=ownsLoader&&!ForeignMods(root);
    RestoreReceipt(root,vault,receipt,ownsLoader&&!moveLoader);
   }
   ArchiveGenerated(root,vault,moveLoader,action!="remove-clear");
   foreach(string version in versions){
    string folder=Vault(root,version);
#if !PRIVATE_QA
    if(version==Version)ClearGeneration(root);
    else ClearSupersededCache(root,version);
#endif
    UnregisterVersion(root,version);
    File.WriteAllText(At(folder,"removed"),DateTime.UtcNow.ToString("o"),Utf);
    RetireReceipt(folder);
   }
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
   using(var zip=new ZipArchive(fs,ZipArchiveMode.Read)){
    if(PreviousPackage(root,Sha(At(root,Core)),Sha(At(root,Diagnostic))))
     return UpgradeInstalled(action,root,zip);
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
     Need(before=="-"||((name==Core||name==Diagnostic)&&previous)||(update&&(name==Core||name==Diagnostic||name=="TLDVR/build.txt"||
      (name=="TLDVR/SessionLog.exe"&&before=="1bd9e9940f269827b1f6e0905146b65fe0f2faa87587e3ae4a75272181f5fca1"))),L("Abweichende Datei bleibt erhalten. ","Preserving unknown file. ")+path);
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
 }
 // A verified update owns the complete original install, not just its delta.
 // Keep old bytes only for transactional failure. A normal uninstall must
 // return to the state before TLDVR was first installed.
 static List<string> ReadHistory(string root,out HashSet<string> created,
  out Dictionary<string,string[]> rows,out Dictionary<string,string> originals){
  string build=Sha(At(root,"TLDVR/build.txt"));
  var chain=new List<string[]>();
  var priorFolders=new List<string>();
  while(build!="-"){
   var row=PriorFiles(build);
   Need(row!=null && !priorFolders.Contains(row[1]),"Missing or circular TLDVR installation history");
   string folder=Vault(root,row[1]);
   Need(File.Exists(At(folder,"files.tsv"))&&!File.Exists(At(folder,"removed"))&&
        File.ReadAllText(At(folder,"installed"),Utf).Trim()==row[4],"Unverified TLDVR installation history");
   priorFolders.Add(row[1]);chain.Add(row);
   build=Sha(At(folder,"original/TLDVR/build.txt"));
  }
  created=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  rows=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase);
  originals=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
  chain.Reverse();
  foreach(var row in chain){
   string folder=Vault(root,row[1]);
   var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   foreach(string line in File.ReadAllLines(At(folder,"files.tsv"),Utf)){
    var x=line.Split('\t');
    Need(x.Length==3 && Permitted(x[0]) && seen.Add(x[0]),"Invalid TLDVR receipt");
    string[] older;
    if(rows.TryGetValue(x[0],out older)){
     Need(older[2]==x[1] && Sha(At(folder,"original/"+x[0]))==x[1],"Broken installation history: "+x[0]);
     older[2]=x[2];
    }else{
     if(x[1]!="-"){
      Need(x[0]==Boot && Sha(At(folder,"original/"+x[0]))==x[1],"Unknown original: "+x[0]);
      originals.Add(x[0],At(folder,"original/"+x[0]));
     }
     rows.Add(x[0],x);
    }
   }
   Need(rows[Core][2]==row[2] && rows[Diagnostic][2]==row[3] && rows["TLDVR/build.txt"][2]==row[0],"Unverified TLDVR files");
   foreach(string name in File.ReadAllLines(At(folder,"created.txt"),Utf))created.Add(name);
  }
  Need(priorFolders.Count>0,"Missing installation history");
  return priorFolders;
 }
 static string UpgradeInstalled(string action,string root,ZipArchive zip){
  HashSet<string> created;
  Dictionary<string,string[]> rows;
  Dictionary<string,string> originals;
  var priorFolders=ReadHistory(root,out created,out rows,out originals);
  foreach(var x in rows.Values)
   Need(Sha(At(root,x[0]))==x[2],L("Veränderte Datei bleibt erhalten. ","Preserving changed file. ")+x[0]);
  Need(rows.Keys.Any(k=>k.StartsWith("Mods/TLDVR.FullBody/")) &&
       Sha(At(root,"MelonLoader/net6/MelonLoader.dll"))==Loader &&
       (Sha(At(root,"winhttp.dll"))==Proxy || Sha(At(root,"version.dll"))==Proxy) &&
       File.Exists(At(root,"tld_Data/Plugins/x86_64/UnityOpenXR.dll")) &&
       File.Exists(At(root,"tld_Data/Plugins/x86_64/openxr_loader.dll")) &&
       File.ReadAllLines(At(root,Boot)).Count(line=>line.Trim()==XR)==1,"Incomplete VR installation");
  var changes=new List<string[]>();
  foreach(var item in zip.Entries){
   string name=item.FullName;
   Need(Permitted(name),"Invalid archive entry");
   string desired;
   using(var stream=item.Open())desired=Digest(stream);
   string current=Sha(At(root,name));
   if(current==desired)continue;
   Need(rows.ContainsKey(name) && rows[name][2]==current &&
     (name==Core || name==Diagnostic || name=="TLDVR/build.txt" ||
      (name=="TLDVR/SessionLog.exe" && current=="1bd9e9940f269827b1f6e0905146b65fe0f2faa87587e3ae4a75272181f5fca1")),"Preserving changed file: "+name);
   changes.Add(new[]{name,current,desired});
   rows[name][2]=desired;
  }
  if(action=="check")return "Verified. Files to update: "+changes.Count;
  Need(action=="install","Unknown action");
  string vault=Vault(root,Version);
  Need(!Directory.Exists(vault)||priorFolders.Contains(Version)||File.Exists(At(vault,"removed")),"Check incomplete setup in "+vault);
  string txn=vault+"-updating-"+Guid.NewGuid().ToString("N").Substring(0,8);
  string next=At(txn,"next"),old=At(txn,"old");
  Directory.CreateDirectory(next);
  foreach(var pair in originals){
   string dest=At(next,"original/"+pair.Key);
   Directory.CreateDirectory(Path.GetDirectoryName(dest));File.Copy(pair.Value,dest);
   Need(Sha(dest)==rows[pair.Key][1],"Backup failed");
  }
  File.WriteAllLines(At(next,"created.txt"),created,Utf);
  File.WriteAllLines(At(next,"files.tsv"),rows.Values.Select(x=>string.Join("\t",x)),Utf);
  File.WriteAllText(At(next,"installed"),Hash,Utf);
  string incoming=At(txn,"incoming"),previous=At(txn,"previous");
  Directory.CreateDirectory(incoming);Directory.CreateDirectory(previous);
  foreach(var x in changes){
   File.Copy(At(root,x[0]),Pending(previous,x[0]));
   using(var f=File.Create(Pending(incoming,x[0])))using(var stream=zip.GetEntry(x[0]).Open())stream.CopyTo(f);
   Need(Sha(Pending(previous,x[0]))==x[1] && Sha(Pending(incoming,x[0]))==x[2],"Damaged update");
  }
  Closed();
  bool moved=false,activated=false;
  var applied=new List<string[]>();
  try{
   foreach(var x in changes){
    Set(At(root,x[0]),x[1],Pending(incoming,x[0]),x[2]);
    applied.Add(x);
   }
   if(Directory.Exists(vault)){Directory.Move(vault,old);moved=true;}
   Directory.Move(next,vault);activated=true;
   Register(root,vault);
  }catch{
   if(activated){
    if(!priorFolders.Contains(Version))Unregister(root,vault);
    Directory.Move(vault,next);
   }
   if(moved)Directory.Move(old,vault);
   foreach(var x in applied.AsEnumerable().Reverse())Set(At(root,x[0]),x[2],Pending(previous,x[0]),x[1]);
   throw;
  }
  foreach(string prior in priorFolders){
   if(prior==Version)continue;
#if !PRIVATE_QA
   ClearSupersededCache(root,prior);
#endif
   string folder=Vault(root,prior);
   try{
    File.WriteAllText(At(folder,"removed"),"Updated",Utf);
    UnregisterVersion(root,prior);
    RetireReceipt(folder);
   }catch(IOException){}catch(UnauthorizedAccessException){}
  }
  if(moved)RetireReceipt(old);
  foreach(var x in changes){
   try{File.Delete(Pending(incoming,x[0]));File.Delete(Pending(previous,x[0]));}catch(IOException){}catch(UnauthorizedAccessException){}
  }
  try{PruneEmpty(Path.GetDirectoryName(txn),Path.GetFileName(txn));}catch(IOException){}catch(UnauthorizedAccessException){}
  return L("Installation abgeschlossen. Starte jetzt dein OpenXR-Headset und öffne The Long Dark in Steam.","Installation complete. Start your OpenXR headset and open The Long Dark in Steam.");
 }
 static bool Permitted(string name){
  return name=="TLDVR/SessionLog.exe" || name=="TLDVR/build.txt" || name=="TLDVR/LICENSE" || name=="TLDVR/THIRD_PARTY_NOTICES.md" || name==Boot || name==Core || name==Diagnostic || name=="winhttp.dll" || name.StartsWith("MelonLoader/") ||
    name.StartsWith("Mods/TLDVR.FullBody/") || name.StartsWith("UserLibs/Unity") ||
    name=="tld_Data/Plugins/x86_64/openxr_loader.dll" || name=="tld_Data/Plugins/x86_64/UnityOpenXR.dll" ||
    name=="tld_Data/UnitySubsystems/UnityOpenXR/UnitySubsystemsManifest.json";
 }
 // A rollback is only needed until commit. Keep logs and unknown files,
 // but do not accumulate installers, old mod binaries or original copies.
 static void RetireReceipt(string folder){
  try{
   string receipt=At(folder,"files.tsv");
   if(!File.Exists(receipt))return;
   var rows=File.ReadAllLines(receipt,Utf).Select(s=>s.Split('\t')).ToArray();
   foreach(var row in rows){
    if(row.Length!=3||row[1]=="-"||!Permitted(row[0]))continue;
    string backup=At(folder,"original/"+row[0]);
    if(Sha(backup)==row[1])File.Delete(backup);
   }
   foreach(string area in new[]{"original","pending"})PruneEmpty(folder,area);
   string uninstall=At(folder,"TLDVR-Uninstall.exe");
   if(!string.Equals(uninstall,typeof(Setup).Assembly.Location,StringComparison.OrdinalIgnoreCase))DeleteIfPresent(uninstall);
   foreach(string name in new[]{"files.tsv","created.txt","installed"})DeleteIfPresent(At(folder,name));
   // Leave a tombstone only when there is data to preserve.
   if(!Directory.EnumerateFileSystemEntries(folder).Any(f=>Path.GetFileName(f)!="removed")){
    DeleteIfPresent(At(folder,"removed"));
    Directory.Delete(folder,false);
   }
  }catch(IOException){}catch(UnauthorizedAccessException){}
 }
 static void Restore(string root,string vault,string receipt){
  RestoreReceipt(root,vault,receipt,false);
  File.WriteAllText(At(vault,"removed"),DateTime.UtcNow.ToString("o"),Utf);
 }
 static void RestoreReceipt(string root,string vault,string receipt,bool keepLoader){
  RestoreFiles(root,File.ReadAllLines(receipt,Utf).Select(s=>s.Split('\t')),
   File.ReadAllLines(At(vault,"created.txt"),Utf),name=>At(vault,"original/"+name),keepLoader);
 }
 static void RestoreFiles(string root,IEnumerable<string[]> rows,IEnumerable<string> created,Func<string,string> original,bool keepLoader){
  var files=rows.Reverse().Where(x=>!keepLoader || !LoaderFile(x[0])).ToArray();
  foreach(var x in files){
   Need(x.Length==3 && Permitted(x[0]),"Invalid record");
   string current=Sha(At(root,x[0]));
   Need(current==x[1]||current==x[2],L("Veränderte Datei bleibt erhalten. ","Preserving changed file. ")+x[0]);
   if(x[1]!="-")Need(Sha(original(x[0]))==x[1],"Changed original backup");
  }
  Closed();
  foreach(var x in files){
   var p=At(root,x[0]);
   Set(p,x[2],x[1]=="-"?null:original(x[0]),x[1]);
   Need(Sha(p)==x[1],"Restore failed: "+p);
  }
  foreach(var n in created.OrderByDescending(k=>k.Length)){
   if(!files.Any(x=>x[0].StartsWith(n+"/",StringComparison.Ordinal)))continue;
   string d=At(root,n);
   if(Directory.Exists(d)&&!Directory.EnumerateFileSystemEntries(d).Any())Directory.Delete(d,false);
  }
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
