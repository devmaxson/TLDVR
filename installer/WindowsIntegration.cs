using System;
using System.IO;
using Microsoft.Win32;
using System.Windows.Forms;

partial class Setup {
 static Stream Resource(string name){
    var s=typeof(Setup).Assembly.GetManifestResourceStream(name);
    Need(s!=null && s.CanSeek,L("Dieses Setup ist unvollständig.","Setup is incomplete."));
    return s;
 }
 static string EntryKey(string root){
    string id=Digest(new MemoryStream(Utf.GetBytes(root.ToUpperInvariant()))).Substring(0,20);
    return @"Software\Microsoft\Windows\CurrentVersion\Uninstall\TLDVR-"+Version+"-"+id;
 }
 static string Command(string root,string vault){
    return "\""+At(vault,"TLDVR-Uninstall.exe")+"\" /uninstall \""+root+"\"";
 }
 static void PriorEntry(string root,string vault,bool hide){
    string former=PriorVersion(Sha(At(vault,"original/TLDVR/build.txt")));
    if(former==null)return;
    string key=EntryKey(root).Replace(Version+"-",former+"-");
    string prior=Vault(root,former);
    using(var k=Registry.CurrentUser.OpenSubKey(key,true)){
        if(k==null||!string.Equals(k.GetValue("UninstallString") as string,Command(root,prior),StringComparison.OrdinalIgnoreCase))return;
        if(hide&&k.GetValue("SystemComponent")==null){
            k.SetValue("TLDVRUpgradeOwner",Hash);k.SetValue("SystemComponent",1,RegistryValueKind.DWord);
        }else if(!hide&&string.Equals(k.GetValue("TLDVRUpgradeOwner") as string,Hash,StringComparison.Ordinal)){
            k.DeleteValue("SystemComponent",false);k.DeleteValue("TLDVRUpgradeOwner",false);
        }
    }
 }
 static void Register(string root,string vault){
    string file=At(vault,"TLDVR-Uninstall.exe");
    using(var s=Resource("TLDVR.Uninstaller")){
       var hash=Digest(s);s.Position=0;
       if(!File.Exists(file)){
          using(var f=new FileStream(file,FileMode.CreateNew,FileAccess.Write))s.CopyTo(f);
       }
       Need(Sha(file)==hash,"Uninstaller verification failed");
    }
    string command=Command(root,vault);
    using(var k=Registry.CurrentUser.CreateSubKey(EntryKey(root))){
       Need((string)k.GetValue("UninstallString",command)==command,"Conflicting uninstall record");
       k.SetValue("UninstallString",command);
       k.SetValue("DisplayName","The Long Dark VR");
       k.SetValue("DisplayVersion",Version);
       k.SetValue("InstallLocation",root);
       k.SetValue("Publisher","devmaxson");
       k.SetValue("DisplayIcon",file);
       k.SetValue("NoModify",1,RegistryValueKind.DWord);
       k.SetValue("NoRepair",1,RegistryValueKind.DWord);
       k.Flush();
       PriorEntry(root,vault,true);
    }
 }
 static void Unregister(string root,string vault){
    PriorEntry(root,vault,false);
    UnregisterVersion(root,Version);
 }
 static void UnregisterVersion(string root,string version){
    string vault=Vault(root,version);
    var path=EntryKey(root).Replace(Version+"-",version+"-");
    using(var k=Registry.CurrentUser.OpenSubKey(path)){
       if(k==null || (string)k.GetValue("UninstallString")!=Command(root,vault))return;
    }
    Registry.CurrentUser.DeleteSubKey(path,false);
 }
 static int WindowsRemove(string target){
    var choice=MessageBox.Show(L("TLDVR entfernen? Persönliche VR-Einstellungen behalten?\n\nJa: behalten   Nein: entfernen   Abbrechen: nichts ändern",
       "Remove TLDVR? Keep your personal VR settings?\n\nYes: keep   No: remove   Cancel: leave unchanged")+"\n\n"+target,
       "TLDVR",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question);
    if(choice==DialogResult.Cancel)return 2;
    try{MessageBox.Show(Run(choice==DialogResult.Yes?"remove":"remove-clear",target),"TLDVR");return 0;}
    catch(Exception e){MessageBox.Show(e.Message,"TLDVR",MessageBoxButtons.OK,MessageBoxIcon.Warning);return 1;}
 }
}
