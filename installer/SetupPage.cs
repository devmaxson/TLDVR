using System;
using System.IO;
using System.IO.Compression;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using System.Threading.Tasks;
partial class Setup {

    static string ActualPath(string value){
        string path=Path.GetFullPath(value.Trim().Trim('"'));
        string drive=Path.GetPathRoot(path);
        string current=drive.Length==3?drive.ToUpperInvariant():drive;
        foreach(string part in path.Substring(drive.Length).Split(new[]{'\\'},StringSplitOptions.RemoveEmptyEntries)){
            string next=Path.Combine(current,part);
            if(Directory.Exists(next))next=Directory.EnumerateDirectories(current,part).FirstOrDefault(d=>Path.GetFileName(d).Equals(part,StringComparison.OrdinalIgnoreCase))??next;
            current=next;
        }
        return current;
    }
    // Build hash, public or historical version, Core, Diagnostics, payload.
    // The builder takes all five from each verified predecessor together.
    static readonly string[][] History = new string[][] { @HISTORY@ };
    static string[] PriorFiles(string build){
        return History.FirstOrDefault(row=>row[0]==build);
    }
    static string PriorVersion(string build){
        var row=PriorFiles(build);
        return row==null?null:row[1];
    }
    static bool PreviousPackage(string root,string core,string diag){
        var row=PriorFiles(Sha(At(root,"TLDVR/build.txt")));
        if(row==null || core!=row[2] || diag!=row[3])return false;
        string folder=Vault(root,row[1]);
        string proof=At(folder,"installed");
        return File.Exists(proof)&&File.ReadAllText(proof,Utf).Trim()==row[4] &&
            File.Exists(At(folder,"files.tsv"))&&!File.Exists(At(folder,"removed"));
    }
    partial class Page:Form {
        Label LabelAt(string text,int x,int y,int w,int h,float size,Color color){
            var t=new Caption{Text=text,Left=x,Top=y,Width=w,Height=h,ForeColor=color,Font=Type("Segoe UI",size),UseMnemonic=false};
            Controls.Add(t);return t;
        }
        Button ButtonAt(string text,int x,int y,int w,bool accent){
            var b=new PaperButton(accent){Text=text,Left=x,Top=y,Width=w,Height=accent?53:43};
            Controls.Add(b);return b;
        }
        Button FooterLink(string text,int x,int width){
            var link=new FooterButton{Text=text,Left=x,Top=498,Width=width,Height=41};
            Controls.Add(link);return link;
        }
        TextBox path;
        Label state,vr,loader,xr,note,version;
        Button browse,go,undo,close,notices,support;
        CheckBox removeSettings;
        ProgressStrip bar;
        bool updating,busy,removing,done;
        readonly Timer validatePath=new Timer{Interval=420};
#if PRIVATE_QA
        readonly string first=L("Deine Spielstände und Einstellungen bleiben erhalten. Beim ersten Start über Steam richtet MelonLoader die Mod ein. Das kann einige Minuten dauern.",
            "Your saves and settings are preserved. When you first launch the game through Steam, MelonLoader sets up the mod. This can take a few minutes.");
#else
        readonly string first=L("Einmalig werden ca. 590 MB Werkzeuge geladen und benötigte Ressourcen aus deinem Spiel erzeugt. WINTERMUTE und TALES müssen installiert sein.",
            "Setup downloads about 590 MB of tools once and builds the required assets from your game. WINTERMUTE and TALES must be installed.");
#endif
        readonly string afterInstall=L("Schalte dein Headset ein und starte The Long Dark über Steam. Wähle unter „Überleben“ die VR-Optionen und kalibriere deine Höhe im Sitzen oder Stehen.",
            "Turn on your headset and launch The Long Dark through Steam. Open VR Options under Survival and calibrate your height while seated or standing.")+" "+L("Der erste Start kann einige Minuten dauern.","The first launch may take a few minutes.");
        readonly string folderHint=L("Wähle über „Durchsuchen“ die Datei tld.exe im Spielordner aus.","Choose Browse and select tld.exe in the game folder.");
        internal Page(string initial){
            AutoScaleMode=AutoScaleMode.None;Font=Type("Segoe UI",16);
            ClientSize=new Size(836,558);Text="The Long Dark VR – "+Version;
            StartPosition=FormStartPosition.CenterScreen;FormBorderStyle=FormBorderStyle.None;MaximizeBox=false;
            BackColor=Ink;ForeColor=Ice;Header();
            var title=LabelAt(L("Installationsordner","Installation folder"),39,169,755,31,26,Ice);
            title.Font=Display(28);
            var heading=LabelAt(L("SPIELORDNER","GAME FOLDER"),47,224,132,27,15,Pale);
            heading.Font=Type("Segoe UI",15,FontStyle.Bold);
            heading.BackColor=Color.FromArgb(29,34,35);
            var field=new Panel{Left=187,Top=215,Width=431,Height=39,BackColor=Color.FromArgb(38,45,50)};
            path=new TextBox{Left=10,Top=8,Width=410,BorderStyle=BorderStyle.None,ForeColor=Ice,BackColor=field.BackColor,Font=Type("Segoe UI",15),AccessibleName=heading.Text};
            field.Controls.Add(path);Controls.Add(field);
            path.TextChanged+=delegate{
                help.SetToolTip(path,path.Text);
                bool longName=TextRenderer.MeasureText(path.Text,path.Font).Width>path.Width-3;
                field.Top=longName?207:215;field.Height=longName?54:39;
                path.Multiline=longName;path.WordWrap=true;path.Top=longName?5:8;
                if(longName)path.Height=45;
            };
            browse=ButtonAt(L("Durchsuchen","Browse"),635,213,158,false);
            state=LabelAt("",76,StatusCenterY-19,719,38,23,Ice);state.Font=Display(25);
            state.TextAlign=ContentAlignment.MiddleLeft;
            vr=new Label();loader=new Label();xr=new Label();
            note=LabelAt(first,79,349,706,108,16,Pale);
            note.BackColor=Color.FromArgb(29,34,35);
            note.TextAlign=ContentAlignment.MiddleLeft;
            removeSettings=new CheckBox{Left=79,Top=351,Width=700,Height=32,Text=L("Auch meine VR-Einstellungen löschen","Remove personal VR settings"),Font=Type("Segoe UI",16),ForeColor=Ice,BackColor=PanelColor,Visible=false};
            Controls.Add(removeSettings);
            bar=new ProgressStrip{Left=40,Width=756,Height=4,Top=459,Visible=false};
            Controls.Add(bar);
            version=LabelAt("TLDVR   ·   "+Version,39,504,153,29,14,Pale);
            version.TextAlign=ContentAlignment.MiddleLeft;
            version.BackColor=Color.FromArgb(29,34,35);
            undo=ButtonAt("",39,497,154,false);
            support=FooterLink(L("Fehler melden","Report a bug"),203,129);
            notices=FooterLink(L("Lizenzen","Licenses"),335,111);
            help.SetToolTip(support,"GitHub · TLDVR Issues");
            help.SetToolTip(notices,L("Lizenz und Hinweise","License and notices"));
            close=ButtonAt(L("Abbrechen","Cancel"),464,497,132,false);
            go=ButtonAt("",606,492,190,true);
            notices.Click+=delegate{ShowNotices();};
            support.Click+=delegate{try{System.Diagnostics.Process.Start("https://github.com/devmaxson/TLDVR/issues");}catch{}};
            close.Click+=delegate{if(!busy){if(removing&&!done){removing=false;removeSettings.Checked=false;Inspect();}else Close();}};
            browse.Click+=delegate{using(var b=new OpenFileDialog{Title="The Long Dark",Filter="The Long Dark|tld.exe",FileName="tld.exe"})if(b.ShowDialog()==DialogResult.OK){path.Text=Path.GetDirectoryName(b.FileName);Inspect();}};
            path.TextChanged+=delegate{if(!busy){removing=false;removeSettings.Checked=false;ResetSelection();validatePath.Stop();validatePath.Start();}};
            validatePath.Tick+=delegate{validatePath.Stop();if(!busy)Inspect();};
            FormClosed+=delegate{validatePath.Dispose();};
            path.KeyDown+=delegate(object o,KeyEventArgs e){if(e.KeyCode==Keys.Enter)e.SuppressKeyPress=true;};
            path.KeyUp+=delegate(object o,KeyEventArgs e){if(e.KeyCode==Keys.Enter)Inspect();};
            path.Leave+=delegate{if(!busy)Inspect();};
            path.Text=initial;Inspect();ActiveControl=go.Enabled?(Control)go:browse;path.SelectionStart=0;path.SelectionLength=0;path.ScrollToCaret();
            go.Click+=Submit;undo.Click+=delegate{removing=true;removeSettings.Checked=false;Inspect();};
            FormClosing+=delegate(object sender,FormClosingEventArgs e){if(busy)e.Cancel=true;};
        }
        void ShowNotices(){
            try{
                using(var stream=Resource("TLDVR.Payload"))
                using(var archive=new ZipArchive(stream,ZipArchiveMode.Read))
                using(var form=new Form{Text=L("Lizenz und Hinweise","License and notices"),StartPosition=FormStartPosition.CenterParent,Size=new Size(650,510)}){
                    var box=new TextBox{ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill,Font=Type("Segoe UI",14),WordWrap=true};
                    using(var first=new StreamReader(archive.GetEntry("TLDVR/THIRD_PARTY_NOTICES.md").Open()))box.Text=first.ReadToEnd();
                    using(var second=new StreamReader(archive.GetEntry("TLDVR/LICENSE").Open()))box.AppendText("\r\n\r\n"+second.ReadToEnd());
                    box.SelectionStart=0;form.Controls.Add(box);form.ShowDialog(this);
                }
            }catch(Exception e){MessageBox.Show(this,e.Message,"TLDVR");}
        }
        void ResetSelection(){
            go.Enabled=undo.Enabled=undo.Visible=updating=false;
            support.Visible=version.Visible=true;
            removeSettings.Visible=false;note.Top=349;note.Height=108;
            browse.Enabled=path.Enabled=true;
            close.Text=L("Abbrechen","Cancel");close.Visible=true;
            vr.ForeColor=loader.ForeColor=xr.ForeColor=Pale;
            vr.Text=loader.Text=xr.Text="–";
            go.Text=L("Installieren","Install");undo.Text=L("Mod entfernen","Remove mod");note.Text=folderHint;
            state.Text=L("Spielordner auswählen","Choose the game folder");
        }
        internal void Inspect(){
            if(done)return;
            validatePath.Stop();ResetSelection();
            try{
                if(string.IsNullOrWhiteSpace(path.Text))return;
                string d=ActualPath(path.Text);if(path.Text!=d){int pos=path.SelectionStart;path.Text=d;path.SelectionStart=Math.Min(pos,d.Length);validatePath.Stop();}
                if(!File.Exists(At(d,"tld.exe"))||!File.Exists(At(d,Boot))||!File.Exists(At(d,"GameAssembly.dll")))return;
                note.Text=first;
                string folder=Vault(d,Version);
                bool active=File.Exists(At(folder,"files.tsv"))&&!File.Exists(At(folder,"removed"));
                string marker=At(folder,"installed");
                bool own=active&&File.Exists(marker)&&File.ReadAllText(marker,Utf).Trim()==Hash;
                string core=Sha(At(d,Core)),diag=Sha(At(d,Diagnostic));
                updating=PreviousPackage(d,core,diag);
                if(updating)active=false;
                bool present=core!="-"||diag!="-";
                bool has=Sha(At(d,"MelonLoader/net6/MelonLoader.dll"))==Loader&&(Sha(At(d,"winhttp.dll"))==Proxy||Sha(At(d,"version.dll"))==Proxy);
                bool clash=!has && (File.Exists(At(d,"winhttp.dll"))||File.Exists(At(d,"version.dll"))||Directory.Exists(At(d,"MelonLoader")));
                var plugins=File.ReadAllLines(At(d,Boot)).Where(s=>s.TrimStart().StartsWith("xrsdk-pre-init-library",StringComparison.OrdinalIgnoreCase)).ToArray();
                bool conflict=plugins.Length>1||plugins.Length==1&&plugins[0].Trim()!=XR;
                bool linked=File.Exists(At(d,"tld_Data/Plugins/x86_64/UnityOpenXR.dll"))&&File.Exists(At(d,"tld_Data/Plugins/x86_64/openxr_loader.dll"))&&
                    File.Exists(At(d,"tld_Data/UnitySubsystems/UnityOpenXR/UnitySubsystemsManifest.json"))&&plugins.Length==1&&!conflict;
                bool current=CurrentPair(core,diag)&&Sha(At(d,"TLDVR/build.txt"))==CurrentBuild;
                bool foreign=present&&!active&&!updating&&!current&&!LegacyPair(core,diag);
                bool damaged=active&&(!own||!current||!has||!linked);
                bool blocked=clash||foreign||conflict||damaged;
                string missing=L("Nicht installiert","Not installed");
                string next=blocked?missing:L("Wird installiert","Will be installed");
                string installed=L("Installiert","Installed");
                loader.Text=clash?L("Unbekannte Installation","Unknown installation"):has?installed:next;
                vr.Text=current?installed:active?L("Prüfung erforderlich","Check required"):updating?(blocked?L("Vorversion installiert","Previous version installed"):L("Wird aktualisiert","Will be updated")):present?L("Vorhandene Dateien","Existing files"):next;
                xr.Text=conflict?L("Konflikt","Conflict"):linked?installed:next;
                if(current&&own&&!blocked){
                    state.Text=L("Mod installiert","Mod installed");note.Text=afterInstall;
                }else if(updating&&!blocked){
                    state.Text=L("Update verfügbar","Update available");
                    vr.ForeColor=Gold;go.Text=L("Aktualisieren","Update");
                    note.Text=L("Deine Spielstände und Einstellungen bleiben erhalten.",
                        "Your saves and settings are preserved.");
                }else state.Text=L("Bereit zur Installation","Ready to install");
                if(damaged){
                    state.Text=L("Installation unvollständig","Incomplete installation");
                    note.Text=L("Prüfe die Installation. Das Setup überschreibt keine geänderten Dateien.","Verify your installation. Setup will leave modified files untouched.");
                    vr.ForeColor=Gold;
                }
                if(foreign){
                    state.Text=L("Unbekannte VR-Installation","Unknown VR installation");vr.ForeColor=Gold;
                    note.Text=L("Die vorhandenen Mod-Dateien weichen von dieser Version ab. Das Setup lässt sie unverändert. Stelle zuerst die ursprüngliche Installation wieder her.","The existing mod files differ from this version. Setup will leave them untouched. Restore your original installation first.");
                }
                if(conflict){
                    state.Text=L("Andere XR-Konfiguration","Different XR configuration");xr.ForeColor=Gold;
                    note.Text=L("Die XR-Einstellung in boot.config ist bereits belegt. Deine Konfiguration bleibt unverändert.","An existing XR setting in boot.config conflicts with OpenXR. Your configuration will be left untouched.");
                }
                if(clash){
                    state.Text=L("Unbekannter Mod-Loader","Unknown mod loader");loader.ForeColor=Gold;
                    note.Text=L("Für diese Mod wird MelonLoader 0.7.3 benötigt. Der vorhandene Loader bleibt unverändert.","This mod requires MelonLoader 0.7.3. The existing loader will be left untouched.");
                }
                if(!blocked && has && LoaderDisabled(d)){
                    state.Text=L("Prüfung erforderlich","Check required");
                    loader.ForeColor=Gold;
                    note.Text=L("MelonLoader ist ausgeschaltet. Prüfe in UserData/Loader.cfg unter [loader] den Eintrag disable und in Steam die Startoption --no-mods.",
                        "MelonLoader is disabled. Check disable under [loader] in UserData/Loader.cfg and the --no-mods launch option in Steam.");
                }
                bool canRemove=active||updating;
                if(!canRemove)removing=false;
                undo.Visible=undo.Enabled=canRemove&&!removing;
                version.Visible=!canRemove||removing;
                if(active)go.Text=L("Installation prüfen","Verify installation");
                go.Enabled=!conflict&&!foreign&&(!clash||own)&&(!active||own);
#if PRIVATE_QA
                if(!active&&!File.Exists(LocalAssetsPath())){
                    go.Enabled=false;
                    note.Text=L("Die lokal erzeugten Körperressourcen fehlen.","The locally generated body assets are missing.");
                }
#else
                if(!active && (!SupportedContent(d)||Sha(At(d,"GameAssembly.dll"))!=Build)){
                    go.Enabled=false;
                    state.Text=L("Prüfung erforderlich","Check required");
                    note.Text=L("Benötigt werden Steam 2.61, WINTERMUTE einschließlich Episode 5 und TALES FROM THE FAR TERRITORY.","Requires Steam 2.61, WINTERMUTE including Episode 5 and TALES FROM THE FAR TERRITORY.");
                }
#endif
                if(active&&!own)note.Text=L("Der letzte Vorgang wurde nicht abgeschlossen. Stelle den vorherigen Stand wieder her.","The last operation did not complete. Restore the previous installation.");
                if(own&&!updating)go.Text=L("Reparieren","Repair");
                if(removing&&canRemove){
                    state.Text=L("Mod entfernen?","Uninstall mod?");
                    note.Text=L("Deine Spielstände bleiben erhalten.","Your saves will be preserved.");
                    note.Top=386;note.Height=64;removeSettings.Visible=true;
                    go.Text=L("Mod entfernen","Remove mod");go.Enabled=true;
                    close.Text=L("Zurück","Back");browse.Enabled=path.Enabled=false;
                }
            }catch(Exception ex){ResetSelection();state.Text=L("Ordner nicht verfügbar","Folder unavailable");note.Text=ex.Message;}
            finally{Invalidate();}
        }
#if PREVIEW
        internal void PreviewRemoval(){removing=true;Inspect();}
#endif
        async void Submit(object sender,EventArgs e){
            if(busy)return;
            if(done){Close();return;}
            validatePath.Stop();
            bool keep=!removeSettings.Checked;
            string d=path.Text;bool wasRemoving=removing,verify=!removing&&!updating&&undo.Enabled;
            busy=bar.Visible=true;go.Enabled=undo.Enabled=browse.Enabled=path.Enabled=notices.Enabled=support.Enabled=close.Enabled=removeSettings.Enabled=false;
            Invalidate(new Rectangle(40,281,34,36));
            note.Text=L("Dateien werden auf Vollständigkeit geprüft …","Checking file integrity …");
            state.Text=removing?L("Mod wird entfernt …","Uninstalling …"):verify?L("Installation wird geprüft …","Verifying …"):updating?L("Update läuft …","Updating …"):L("Installation läuft …","Installing …");
            string message;bool succeeded=false;
            try{
#if !PRIVATE_QA
                GenerationProgress=messageText=>{if(!IsDisposed&&IsHandleCreated)BeginInvoke((Action)(()=>{if(busy)note.Text=messageText;}));};
#endif
                message=await Task.Run(()=>Run(removing?(keep?"remove":"remove-clear"):"install",d));
                succeeded=true;
            }
            catch(Exception ex){
                message=ex.Message;
                if(ex is UnauthorizedAccessException || ex is System.ComponentModel.Win32Exception && ((System.ComponentModel.Win32Exception)ex).NativeErrorCode==5)
                    message=L("Windows hat den Zugriff verweigert. Prüfe den Schutzverlauf und die Schreibrechte für den Spielordner.",
                        "Windows denied access. Check Protection history and write permissions for the game folder.")+Environment.NewLine+ex.Message;
                MessageBox.Show(this,message,"TLDVR",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
            finally{
#if !PRIVATE_QA
                GenerationProgress=null;
#endif
                busy=bar.Visible=false;removing=false;browse.Enabled=path.Enabled=notices.Enabled=support.Enabled=close.Enabled=removeSettings.Enabled=true;Inspect();
            }
            if(!wasRemoving && !verify && undo.Enabled && message.StartsWith(L("Installation abgeschlossen","Installation complete"))){
                state.Text=L("Installation abgeschlossen","Installation complete");note.Text=afterInstall;
            }
            else note.Text=message;
            if(succeeded){
                done=true;go.Text=L("Fertig","Done");go.Enabled=true;
                browse.Enabled=path.Enabled=false;undo.Visible=false;version.Visible=true;close.Visible=false;
                if(wasRemoving)state.Text=L("Mod entfernt","Mod removed");
            }
        }
    }
    static int ShowSetup(){string path="";try{path=Find();}catch{}using(var p=new Page(path))Application.Run(p);return 0;}
    #if PREVIEW
    static void Preview(string target,string dest,bool removal){
        using(var page=new Page(target))using(var bmp=new Bitmap(page.Width,page.Height)){
            if(removal)page.PreviewRemoval();
            page.StartPosition=FormStartPosition.Manual;page.Location=new Point(-27000,-27000);page.ShowInTaskbar=false;page.Show();Application.DoEvents();page.DrawToBitmap(bmp,new Rectangle(Point.Empty,page.Size));bmp.Save(dest,System.Drawing.Imaging.ImageFormat.Png);
        }
    }
    #endif
}
