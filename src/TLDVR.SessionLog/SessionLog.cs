// Read-only observer of a pre-existing Steam tld.exe. No game launch, injection or network.
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Security.Cryptography;
using Microsoft.Win32;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
class SessionLog {
 static readonly JavaScriptSerializer Json=new JavaScriptSerializer();
 static string Digest(string f){
  using(var h=SHA256.Create())using(var s=File.Open(f,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
    return BitConverter.ToString(h.ComputeHash(s)).Replace("-","").ToLowerInvariant();
 }
 static FileStream Open(string path,DateTime start,string match){
  try{
   if(!File.Exists(path)||File.GetLastWriteTimeUtc(path)<start.AddSeconds(-1))return null;
   var stream=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
   if(match!=null){
    using(var reader=new StreamReader(stream,Encoding.UTF8,true,4096,true)){
     string line;
     while((line=reader.ReadLine())!=null)if(line.Contains(match)){stream.Position=0;return stream;}
    }
    stream.Dispose();return null;
   }
   return stream;
  }catch{return null;}
 }
 static bool Transfer(FileStream src,string dst){
  if(src==null)return false;
  try{
   using(var outp=new FileStream(dst,FileMode.Append,FileAccess.Write,FileShare.Read)){
    if(outp.Length!=src.Position || src.Length<src.Position)return false;
    src.CopyTo(outp);
    return outp.Length>0;
   }
  }catch{return false;}
 }
 static void Record(string folder,Dictionary<string,object> data){
  string path=Path.Combine(folder,"manifest.json");
  string tmp=path+".writing";
  File.WriteAllText(tmp,Json.Serialize(data));
  if(!File.Exists(path)){File.Move(tmp,path);return;}
  // A reader may briefly deny replacement of the prior manifest. Only the
  // helper waits. A busy interim manifest must not abort log collection.
  for(int attempt=0;;attempt++){
   try{File.Replace(tmp,path,null);return;}
   catch(IOException ex){
    int code=ex.HResult & 0xffff;
    if(code!=32 && code!=33)throw;
    if(attempt==6)return; // retain the complete .writing copy for recovery
    System.Threading.Thread.Sleep(Math.Min(200,25<<attempt));
   }
  }
 }
 static void Observe(Process proc,string root,DateTime start,string run,string player){
  string dir=Path.Combine(root,@"UserData\TLDVR\runs",run);
  // Unity's filenames repeat the long run ID. Use the extended local path format.
  if(dir.Length>=3 && dir[1]==':')dir=@"\\?\"+dir;
  string state=Path.Combine(dir,run+"-runtime-state.json");
  if(!File.Exists(state)||File.Exists(Path.Combine(dir,"manifest.json")))return;
  var initial=Json.Deserialize<Dictionary<string,object>>(File.ReadAllText(state));
  if((string)initial["RunId"]!=run||(int)initial["ProcessId"]!=proc.Id)return;
  var data=new Dictionary<string,object>{
   {"Status","partial"},{"EvidenceClass",Environment.GetEnvironmentVariable("TLDVR_EVIDENCE_CLASS")=="FLAT"?"FLAT":"HUMAN-HMD"},{"HmdAccepted",false},{"Launcher","Normal tld.exe / Steam"},
   {"RunId",run},{"ProcessId",proc.Id},{"StartedUtc",start.ToString("o")},{"StartedLocal",start.ToLocalTime().ToString("o")},
   {"PlayerSource",player},{"SceneSequence",initial["SceneSequence"]},{"CoreVersion",initial["CoreVersion"]},
   {"DiagnosticsVersion",initial["DiagnosticsVersion"]},{"ProcessPath",proc.MainModule.FileName}
  };
  Record(dir,data);
  try{
   string runtime=Environment.GetEnvironmentVariable("XR_RUNTIME_JSON");
   if(string.IsNullOrEmpty(runtime))runtime=Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Khronos\OpenXR\1","ActiveRuntime","") as string;
   data["OpenXRRuntime"]=runtime;
   data["Source"]=File.ReadAllText(Path.Combine(root,@"TLDVR\build.txt"));
   foreach(var name in new[]{"Core","Diagnostics"}){
    string mod=Path.Combine(root,"Mods","TLDVR."+name+".dll");
    data[name+"Source"]=mod;data[name+"Sha256"]=Digest(mod);
   }
   Record(dir,data);
   string marker="TLDVR diagnostics ready: runId="+run+", process="+proc.Id+",";
   string logs=Path.Combine(root,@"MelonLoader\Logs");
   string a=Path.Combine(dir,run+"-Player.log"),b=Path.Combine(dir,run+"-MelonLoader.log");
   FileStream unity=null,melon=null;
   bool good=false;
   try{
    // Resolve the streams for this launch once. Windows holds the process
    // handle while we sleep, so no periodic archiving is needed during play.
    for(int attempt=0;attempt<8;attempt++){
     if(unity==null)unity=Open(player,start,null);
     if(melon==null&&Directory.Exists(logs)){
      foreach(string p in Directory.EnumerateFiles(logs,"*.log")){
       melon=Open(p,start,marker);
       if(melon!=null){data["MelonLoaderSource"]=p;Record(dir,data);break;}
      }
     }
     if((unity!=null&&melon!=null)||proc.WaitForExit(250))break;
    }
    proc.WaitForExit();
    good=Transfer(unity,a)&Transfer(melon,b);
   }finally{if(unity!=null)unity.Dispose();if(melon!=null)melon.Dispose();}
   var final=Json.Deserialize<Dictionary<string,object>>(File.ReadAllText(state));
   data["SceneSequence"]=final["SceneSequence"];
   data["EndedUtc"]=proc.ExitTime.ToUniversalTime().ToString("o");
   data["ExitCode"]=proc.ExitCode;
   var files=Directory.EnumerateFiles(Path.Combine(dir,"Diagnostics")).Concat(new[]{state,a,b}).Where(File.Exists).ToArray();
   data["Files"]=files.Select(f=>new{Path=f,Sha256=Digest(f)}).ToArray();
   if(good&&proc.ExitCode==0&&files.Length>3&&(string)final["State"]=="deinitialized"&& !string.IsNullOrEmpty(runtime))
     data["Status"]="complete";
  }catch(Exception e){data["Issue"]=e.Message;}
  Record(dir,data);
 }
 static int Main(string[] args){
  try{
   AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling",false);
   AppContext.SetSwitch("Switch.System.IO.BlockLongPaths",false);
   if(args.Length!=4||!Regex.IsMatch(args[2],@"^hmd-[0-9-]+-p[0-9]+-[0-9a-f]{32}$"))return 2;
   string root=Directory.GetParent(AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\')).FullName;
   using(var process=Process.GetProcessById(int.Parse(args[0]))){
    var started=process.StartTime.ToUniversalTime();
    if(started.Ticks!=long.Parse(args[1])||
      !Path.Combine(root,"tld.exe").Equals(process.MainModule.FileName,StringComparison.OrdinalIgnoreCase))return 3;
    // Retain a handle to this exact instance so exit metadata remains available
    // even after Windows removes the PID from the active processes.
    var pinned=process.Handle;
    TLDVR.Core.SupportBuffer tail=null;
    try{tail=new TLDVR.Core.SupportBuffer(Environment.GetEnvironmentVariable("TLDVR_SESSION_KEY"));}catch{}
    try{Observe(process,root,started,args[2],args[3]);}
    finally{
     if(tail!=null){
      try{
       process.WaitForExit();
       tail.Recover(Path.Combine(root,@"UserData\TLDVR\Logs"),process.ExitCode);
      }catch{}finally{tail.Dispose();}
     }
    }
    GC.KeepAlive(pinned);
   }
   return 0;
  }catch{return 1;}
 }
}
