#if !PRIVATE_QA
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Web.Script.Serialization;

partial class Setup {
    static Action<string> GenerationProgress;
    const string GeneratorHash="@GENERATORHASH@";
    const string DependenciesHash="@DEPENDENCIESHASH@";
    const string NativeXRHash="c6a8b7656e27987b6941c5e403e5c791b3ffbf14c79ba838d917f9702b61dd33";

    sealed class DownloadInfo {
        public string file {get;set;}
        public string url {get;set;}
        public string mirror {get;set;}
        public string sha256 {get;set;}
        public long size {get;set;}
        public string name {get;set;}
        public string version {get;set;}
    }
    sealed class DependencySet {
        public DownloadInfo blender {get;set;}
        public DownloadInfo python {get;set;}
        public DownloadInfo melonLoader {get;set;}
        public DownloadInfo openXR {get;set;}
        public DownloadInfo dotnet {get;set;}
        public DownloadInfo[] wheels {get;set;}
    }

    static DependencySet DependencySpec(){
        using(var stream=Resource("TLDVR.Dependencies")){
            Need(Digest(stream)==DependenciesHash,"Invalid dependency manifest");
            stream.Position=0;
            using(var reader=new StreamReader(stream,Utf))
                return new JavaScriptSerializer().Deserialize<DependencySet>(reader.ReadToEnd());
        }
    }
    static bool SupportedContent(string root){
        return File.Exists(At(root,"tld_dlc/TFTFT/cbce70205992ec14ac91c11d0095f75b.bundle")) &&
            File.Exists(At(root,"tld_dlc/episode5/tld_Data/StreamingAssets/aa_ep5/StandaloneWindows64/0fdef26068bbfb5471e1d85601e34df1.bundle"));
    }
    static string GenerationRoot(string root){return At(StateRoot(root),"Generation-"+Version);}
    static void Progress(string message){var callback=GenerationProgress;if(callback!=null)callback(message);}

    static void DeleteGeneratedDirectory(string folder){
        if(!Directory.Exists(folder))return;
        Need((File.GetAttributes(folder)&FileAttributes.ReparsePoint)==0,"Linked generation directory");
        foreach(string file in Directory.EnumerateFiles(folder)){
            Need((File.GetAttributes(file)&FileAttributes.ReparsePoint)==0,"Linked generation file");
            File.Delete(file);
        }
        foreach(string child in Directory.EnumerateDirectories(folder))DeleteGeneratedDirectory(child);
        Directory.Delete(folder,false);
    }
    static void ClearGeneration(string root){DeleteGeneratedDirectory(GenerationRoot(root));}

    // Only after a verified upgrade. Leave unrecognized files in place.
    static void ClearSupersededCache(string root,string prior){
        if(prior==Version)return;
        try{
            var folder=At(StateRoot(root),"Generation-"+prior);
            if(!Directory.Exists(folder))return;
            var spec=DependencySpec();
            var downloads=At(folder,"downloads");
            var known=new[]{spec.python,spec.blender,spec.melonLoader,spec.dotnet,spec.openXR}.Concat(spec.wheels);
            foreach(var item in known)RemoveVerifiedCacheFile(downloads,item.file,item.sha256);
            RemoveVerifiedCacheFile(folder,"assets.zip",AssetsHash);
            RemoveVerifiedCacheFile(folder,"native-xr.zip",NativeXRHash);
            foreach(var dir in new[]{downloads,folder})
                if(Directory.Exists(dir)&&!Directory.EnumerateFileSystemEntries(dir).Any())Directory.Delete(dir,false);
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(InvalidOperationException){}
    }
    static void RemoveVerifiedCacheFile(string folder,string name,string expected){
        var path=At(folder,name);
        if(File.Exists(path) && string.Equals(Sha(path),expected,StringComparison.OrdinalIgnoreCase))
            File.Delete(path);
    }

    static HttpWebResponse FetchArchive(string url){
        var uri=new Uri(url);
        Need(uri.Scheme==Uri.UriSchemeHttps,"Invalid upstream download URL");
        var request=(HttpWebRequest)WebRequest.Create(uri);
        request.UserAgent="TLDVR-Setup/"+Version;
        request.Timeout=120000;
        request.ReadWriteTimeout=120000;
        return (HttpWebResponse)request.GetResponse();
    }

    static HttpWebResponse OpenDownload(DownloadInfo item){
        try{
            return FetchArchive(item.url);
        }catch(WebException ex){
            using(var response=ex.Response as HttpWebResponse){
                if(response==null || response.StatusCode!=HttpStatusCode.Forbidden || String.IsNullOrEmpty(item.mirror))throw;
            }
            return FetchArchive(item.mirror);
        }
    }

    static string Download(string folder,DownloadInfo item,string progressLabel=null){
        Need(item!=null&&item.size>0&&item.sha256.Length==64&&Path.GetFileName(item.file)==item.file,"Invalid upstream dependency identity");
        Directory.CreateDirectory(folder);
        string destination=At(folder,item.file);
        if(File.Exists(destination)&&new FileInfo(destination).Length==item.size&&Sha(destination)==item.sha256)return destination;
        if(File.Exists(destination))File.Delete(destination);
        string pending=At(folder,item.file+".download-"+Guid.NewGuid().ToString("N"));
        try{
            Progress(progressLabel??L("Lade ","Downloading ")+item.file);
            ServicePointManager.SecurityProtocol=(SecurityProtocolType)3072;
            using(var response=OpenDownload(item)){
                Need(response.ResponseUri.Scheme==Uri.UriSchemeHttps,"Insecure download redirect");
                using(var input=response.GetResponseStream())using(var output=File.Create(pending)){
                    byte[] buffer=new byte[1024*1024];long total=0;int count;long last=0;
                    while((count=input.Read(buffer,0,buffer.Length))>0){
                        total+=count;Need(total<=item.size,"Unexpected upstream archive size");output.Write(buffer,0,count);
                        if(total-last>=10L*1024*1024){Progress((progressLabel??item.file)+" ("+(total*100/item.size)+" %)");last=total;}
                    }
                    Need(total==item.size,"Incomplete upstream download");
                }
            }
            Need(Sha(pending)==item.sha256,"Upstream archive identity mismatch: "+item.file);
            File.Move(pending,destination);return destination;
        }catch(WebException ex){
            throw new InvalidOperationException(item.file+": "+ex.Message,ex);
        }finally{if(File.Exists(pending))File.Delete(pending);}
    }
    static string LoaderArchive(string root){
        Need(SupportedContent(root),L("WINTERMUTE (Episode 5) und TALES müssen installiert sein.","WINTERMUTE (Episode 5) and TALES must be installed."));
        return Download(At(GenerationRoot(root),"downloads"),DependencySpec().melonLoader);
    }
    static bool DesktopRuntimeInstalled(){
        string fallback=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"dotnet");
        var roots=new HashSet<string>(StringComparer.OrdinalIgnoreCase){fallback};
        using(var registry=Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine,Microsoft.Win32.RegistryView.Registry64))
        using(var key=registry.OpenSubKey(@"SOFTWARE\dotnet\Setup\InstalledVersions\x64")){
            if(key!=null){var value=key.GetValue("InstallLocation") as string;if(!String.IsNullOrEmpty(value))roots.Add(value);}
        }
        foreach(string root in roots){
            string desktop=Path.Combine(root,@"shared\Microsoft.WindowsDesktop.App"),core=Path.Combine(root,@"shared\Microsoft.NETCore.App");
            if(Directory.Exists(desktop)&&Directory.Exists(core)&&Directory.EnumerateDirectories(desktop,"6.0.*").Any()&&Directory.EnumerateDirectories(core,"6.0.*").Any())return true;
        }
        return false;
    }
    static void EnsureDotNet(string root){
        if(DesktopRuntimeInstalled())return;
        string installer=Download(At(GenerationRoot(root),"downloads"),DependencySpec().dotnet);
        Progress(L("Microsoft .NET 6 wird installiert …","Installing Microsoft .NET 6 …"));
        using(var process=Process.Start(new ProcessStartInfo(installer,"/install /passive /norestart"){UseShellExecute=true})){
            Need(process!=null&&process.WaitForExit(10*60*1000),"Microsoft .NET installation is still running");
            Need(process.ExitCode==0||process.ExitCode==3010,L("Microsoft .NET 6 konnte nicht installiert werden.","Microsoft .NET 6 installation did not complete."));
            Need(process.ExitCode!=3010,L("Bitte Windows neu starten und das Setup erneut öffnen.","Please restart Windows and open setup again."));
        }
        Need(DesktopRuntimeInstalled(),"Microsoft .NET 6 x64 Desktop Runtime is required");
    }
    static void ExtractArchive(Stream source,string target){
        Directory.CreateDirectory(target);
        using(var archive=new ZipArchive(source,ZipArchiveMode.Read,true)){
            foreach(var entry in archive.Entries){
                if(String.IsNullOrEmpty(entry.Name))continue;
                string path=At(target,entry.FullName);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using(var input=entry.Open())using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write))input.CopyTo(output);
            }
        }
    }
    static void ExtractFile(string archive,string target){using(var input=File.OpenRead(archive))ExtractArchive(input,target);}
    static string Quote(string value){Need(!value.Contains("\""),"Invalid tool argument");return "\""+value.TrimEnd('\\')+"\"";}

    static string GenerateLocalAssets(string root){
        string folder=GenerationRoot(root),result=At(folder,"assets.zip"),cache=At(folder,"downloads"),native=At(folder,"native-xr.zip");
        if(File.Exists(result)&&Sha(result)==AssetsHash&&File.Exists(native)&&Sha(native)==NativeXRHash)return result;
        if(File.Exists(result))File.Delete(result);
        if(File.Exists(native))File.Delete(native);
        var spec=DependencySpec();
        string toolsProgress=L("Werkzeuge für die lokale Ressourcenerstellung werden geladen …","Downloading tools for local resource generation …");
        string pythonArchive=Download(cache,spec.python,toolsProgress),blenderArchive=Download(cache,spec.blender,toolsProgress),openXRPackage=Download(cache,spec.openXR);
        var wheels=spec.wheels.Select(x=>Download(cache,x,toolsProgress)).ToArray();
        // Keep the portable Blender tree short enough for older Windows APIs.
        string stage=At(Path.GetTempPath(),"TLDVR-"+Guid.NewGuid().ToString("N").Substring(0,12));
        Need(!Directory.Exists(stage)&&!File.Exists(stage),"Temporary generation directory already exists");
        Directory.CreateDirectory(stage);
        try{
            Progress(L("Installationswerkzeuge werden lokal vorbereitet …","Preparing local installation tools …"));
            string python=At(stage,"python"),blender=At(stage,"blender"),recipes=At(stage,"recipes"),work=At(stage,"assets");
            ExtractFile(pythonArchive,python);
            string packages=At(python,"Lib/site-packages");
            foreach(string wheel in wheels)ExtractFile(wheel,packages);
            File.WriteAllText(At(python,"python310._pth"),"python310.zip\r\n.\r\nLib\\site-packages\r\n..\\recipes\r\n",Utf);
            ExtractFile(blenderArchive,blender);
            using(var stream=Resource("TLDVR.Generator")){
                Need(Digest(stream)==GeneratorHash,"Invalid generator recipes");stream.Position=0;ExtractArchive(stream,recipes);
            }
            Directory.CreateDirectory(work);
            string output=At(stage,"assets.zip"),nativeOutput=At(stage,"native-xr.zip");
            string blenderExe=At(blender,"blender-5.1.1-windows-x64/blender.exe");
            var start=new ProcessStartInfo(At(python,"python.exe"),"-B "+Quote(At(recipes,"generate_assets.py"))+" --game "+Quote(root)+" --blender "+Quote(blenderExe)+" --work "+Quote(work)+" --out "+Quote(output)+" --openxr-package "+Quote(openXRPackage)+" --native-out "+Quote(nativeOutput));
            start.UseShellExecute=false;start.CreateNoWindow=true;start.WorkingDirectory=recipes;
            start.RedirectStandardOutput=true;start.RedirectStandardError=true;
            string lastError="";
            using(var process=new Process{StartInfo=start}){
                process.OutputDataReceived+=delegate(object sender,DataReceivedEventArgs e){if(e.Data!=null&&e.Data.StartsWith("TLDVR-ASSETS "))Progress(L("Spielressourcen werden vorbereitet …","Preparing game resources …"));};
                process.ErrorDataReceived+=delegate(object sender,DataReceivedEventArgs e){if(e.Data!=null)lastError=e.Data;};
                Need(process.Start(),"Could not start the local asset generator");process.BeginOutputReadLine();process.BeginErrorReadLine();
                if(!process.WaitForExit(20*60*1000)){process.Kill();throw new InvalidOperationException("Local asset generation timed out");}
                process.WaitForExit();
                if(process.ExitCode!=0 && lastError.StartsWith("PermissionError:",StringComparison.Ordinal))
                    throw new UnauthorizedAccessException(lastError);
                Need(process.ExitCode==0,"TLDVR "+Version+" - Local asset generation failed: "+lastError);
            }
            Need(Sha(output)==AssetsHash,"Generated asset archive identity mismatch");
            Need(Sha(nativeOutput)==NativeXRHash,"Native OpenXR archive identity mismatch");
            string pending=At(folder,"assets-pending-"+Guid.NewGuid().ToString("N")+".zip");
            try{
                File.Copy(output,pending,false);Need(Sha(pending)==AssetsHash,"Copied asset archive identity mismatch");
                File.Copy(nativeOutput,native,false);Need(Sha(native)==NativeXRHash,"Copied native OpenXR archive identity mismatch");
                File.Move(pending,result);return result;
            }finally{if(File.Exists(pending))File.Delete(pending);}
        }finally{DeleteGeneratedDirectory(stage);}
    }
}
#endif
