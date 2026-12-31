using Il2Cpp;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Object=UnityEngine.Object;

namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private VrPreferences vrPrefs=new(),vrDraft;
    private readonly VrTurn vrTurn=new();
    private int vrLookFrame=-1;
    private bool vrHooked,vrOpen,vrRelabel,vrSaveError,vrDrawDirty;
    private string vrFile;
    private int vrHover,vrDrag=-1,vrCancelFrame=-1,vrLastAction=-1;
    private int[] vrRows;
    private float vrX;
    private Transform vrOwner;
    private GameObject vrSurface;
    private Il2CppSystem.Action vrMenuAction;
    private void StepVrLook(Vector2 stick)
    {
        if(vrLookFrame==Time.frameCount)return;
        if(Time.frameCount-vrLookFrame>2)vrTurn.Reset();
        vrLookFrame=Time.frameCount;
        try{
            if(!_sessionFocused || !_trackingOriginCaptured || _titleActive || (_menuWasOpen && !CanWalkAtBox && !WorkingInWorld && !PhysicalTorchLighting) || _inspectModeActive ||
               _encounterMenuAnchored || HasEncounterControl || !_p5LookStickReadable || Time.timeScale<=0){
                vrTurn.Reset();return;
            }
            var camera=GameManager.GetVpFPSCamera();
            bool localTurn=(AtVrRadio || MealInWorld || WorkingInWorld || PhysicalTorchLighting) && !GameManager.m_IsPaused &&
                !vrOpen && !_p5WristCalibrationActive && _calibrationHand==null &&
                GameManager.GetPlayerManagerComponent()?.GetControlMode()==PlayerControlMode.Normal;
            if(!localTurn && (!camera || !camera.isActiveAndEnabled || camera.IsRotationLimitLocked())){vrTurn.Reset();return;}
            float amount=vrPrefs[7]==0?Mathf.Sign(stick.x)*Mathf.InverseLerp(.21f,1,Mathf.Abs(stick.x))*vrPrefs[1]*1.15f*Time.unscaledDeltaTime:
            vrTurn.Advance(stick.x,stick.y,Time.unscaledDeltaTime,vrPrefs[7],vrPrefs[8],vrPrefs[9]);
            if(amount==0)return;
            // During a conversation TLD clamps the camera against its radio
            // reference. Apply each stick delta once to the existing XR
            // tracking basis, preserving room-scale pivot and physical look.
            if(localTurn) _gameYawOffset=Mathf.DeltaAngle(0f,_gameYawOffset+amount);
            else camera.AddToYaw(amount);
            trialStickLookFrame=Time.frameCount;
        }catch(Exception e){vrTurn.Reset();if(!vrLookWarning){vrLookWarning=true;LoggerInstance.Warning("VR turn: "+e.Message);}}
    }
    private bool vrLookWarning;
    private int vrLoggedMenus;

    private void ReadVrPreferences()
    {
        vrPrefs.SetSwitch(0,trialFull);
        try {
            // Harness writes only to the per-test profile chosen by its launcher.
            bool isolated=Environment.GetEnvironmentVariable("TLDVR_SIM_ISOLATED_DESKTOP")=="1"
                || Environment.GetEnvironmentVariable("TLDVR_EVIDENCE_CLASS")=="SIMULATOR";
            var testFolder=Environment.GetEnvironmentVariable("TLDVR_OPTIONS_TEST_FOLDER");
            bool hmdCopy=Environment.GetEnvironmentVariable("TLDVR_EVIDENCE_CLASS")=="HUMAN-HMD"
                && !string.IsNullOrEmpty(testFolder);
            var folder=isolated || hmdCopy ? testFolder
                : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if(!string.IsNullOrWhiteSpace(folder) && Path.IsPathFullyQualified(folder)){
                vrFile=Path.Combine(folder,"TLDVR","VR-Optionen.ini");
                if(File.Exists(vrFile)){
                    try {vrPrefs=VrPreferences.Parse(File.ReadAllText(vrFile));}
                    catch(Exception){
                        vrPrefs=VrPreferences.Parse(File.ReadAllText(vrFile+".bak"));
                        LoggerInstance.Warning("VR-OPTIONS recovered previous preferences");
                    }
                    if(trialEnabled && Environment.GetEnvironmentVariable("TLDVR_FULLBODY_MODE")!="hands")
                        trialFull=vrPrefs[0]!=0;
                }
            }
        }
        catch(Exception e){LoggerInstance.Warning("VR-OPTIONS defaults retained: "+e.Message);}
        if(!viewOnly && !vrPrefs.ViewOnly)vrPrefs.SetSwitch(0,trialFull);
        LoggerInstance.Msg("VR-OPTIONS profile="+(vrFile==null?"volatile":File.Exists(vrFile)?"loaded":"initial")+" "+VrSummary());
    }

    private string VrSummary()=>string.Join(",",Enumerable.Range(0,VrPreferences.Steps.Length).Select(i=>vrPrefs[i]))+$" seated={vrPrefs.Seated} referenceMm={vrPrefs.ReferenceMm}";
    private int VrRoom()
    {
        var forced=Environment.GetEnvironmentVariable("TLDVR_TITLE_ROOM");
        if(string.Equals(forced,"cave",StringComparison.OrdinalIgnoreCase))return 1;
        if(string.Equals(forced,"cabin",StringComparison.OrdinalIgnoreCase))return 0;
        if(forced=="black")return 2;
        return vrPrefs[6];
    }

    private void ConfigureVrBeam()
    {
        if(_rightControllerRay && TitleRoom.PresentationShader)
            _rightControllerRay.startWidth=_rightControllerRay.endWidth=.064f*(vrPrefs[5]*.01f);
    }

    // Only at an ordinary menu opening. Preserve special-purpose radial and
    // encounter geometry, and keep the active panel still while editing it.
    private float ConfigureVrOverlay()
    {
        bool ordinary=!_encounterMenuAnchored && !HasEncounterControl && _handRadialSide==0;
        float width=1.6f*(ordinary?vrPrefs[3]*.01f:1f);
        float height=width*_menuTexture.height/_menuTexture.width;
        _menuQuad.transform.localScale=new Vector3(width,height,1);
        RoundOverlay(width,height);
        if(_menuCursor)_menuCursor.transform.localScale=new Vector3(.0068f/width,.0068f/height,1);
        return ordinary?vrPrefs[4]*.01f:1.6f;
    }

    private void HookVrLists()
    {
        if(vrHooked || _harmony==null)return;
        vrHooked=true;
        if(!viewOnly){HookTitleContinue();HookPhysicalPanelWalk();}
        void Hook(Type type,string handler){
            try{
                var method=AccessTools.Method(type,"ConfigureMenu",Type.EmptyTypes);
                if(method!=null)_harmony.Patch(method,postfix:new HarmonyMethod(typeof(CoreMod),handler));
            }catch(Exception e){LoggerInstance.Warning("VR-OPTIONS list "+type.Name+" "+e.Message);}
        }
        try{
            var method=AccessTools.Method(typeof(Localization),"SelectLanguage",new[]{typeof(string)});
            if(method!=null)_harmony.Patch(method,postfix:new HarmonyMethod(typeof(CoreMod),nameof(VrLanguageChanged)));
        }catch(Exception e){LoggerInstance.Warning("VR-OPTIONS language: "+e.Message);}
        try {
            var any=AccessTools.Method(typeof(InputManager),"AnyInput",Type.EmptyTypes);
            if(any!=null)_harmony.Patch(any,postfix:new HarmonyMethod(typeof(CoreMod),nameof(VrMenuActivity)));
        }catch(Exception e){LoggerInstance.Warning("VR menu activity: "+e.Message);}
        Hook(typeof(Panel_OptionsMenu),nameof(OptionsList));
        if(viewOnly)try{
            var update=AccessTools.Method(typeof(Panel_OptionsMenu),"Update",Type.EmptyTypes);
            if(update!=null)_harmony.Patch(update,prefix:new HarmonyMethod(typeof(CoreMod),nameof(ClassicOptionsUpdate)));
        }catch(Exception e){LoggerInstance.Warning("VR classic options: "+e.Message);}
    }

    private static void VrMenuActivity(ref bool __result)
    {
        // Only the Survival list polls AnyInput for its fade. A beam over
        // the display must not count as a key press on the disclaimer.
        if(__result || Instance is not { _titleActive:true, _titleHit:true, _sessionFocused:true })return;
        try{
            var sandbox=InterfaceManager.GetPanel<Panel_Sandbox>();
            if(sandbox && sandbox.isActiveAndEnabled && sandbox.m_BasicMenuRoot!=null &&
                sandbox.m_BasicMenuRoot.activeInHierarchy)__result=true;
        }catch(Exception){ /* Let native input continue during scene changes. */ }
    }
    private static void OptionsList(Panel_OptionsMenu __instance)
    {
        if(Instance==null)return;
        Instance.optionHintOwner=__instance;
        Instance.nextOptionHint=0;
        Instance.AddVrItem(__instance,__instance.m_BasicMenu);
    }
    private VrLocale vrWords;
    private BasicMenu vrMenu;
    private static void VrLanguageChanged()
    {
        if(Instance==null)return;
        Instance.vrHudWords=null;
        Instance.vrHudNative.Clear();
        
        Instance.vrRelabel=true;
    }
    private VrLocale vrHudWords;
    private readonly Dictionary<string,string> vrHudNative=new();
    private VrLocale HudWords=>vrHudWords??=VrLocale.For(Localization.Language);
    private string HudNative(string key,string fallback)
    {
        if(vrHudNative.TryGetValue(key,out var text))return text;
        try{
            text=Localization.Get(key);
            if(!string.IsNullOrWhiteSpace(text)&&text!=key)return vrHudNative[key]=text;
        }catch{}
        return fallback;
    }
    private string HudSide(bool right)=>HudWords.Upper(right?HudNative("GAMEPLAY_Right","Right"):HudNative("GAMEPLAY_Left","Left"));
    private string HolsterHint(bool stow,bool take,bool occupied,bool pull=false)
    {
        if(_p5WristCalibrationActive)return "F8 · "+HudWords[VrLocale.Text.Move];
        if(stow)return HudWords[VrLocale.Text.Stow];
        if(take)return HudWords[pull?VrLocale.Text.Pull:VrLocale.Text.Take];
        return occupied?HudWords[VrLocale.Text.Occupied]:HudNative("GAMEPLAY_Empty","Empty");
    }
    private void RefreshVrLanguage()
    {
        vrRelabel=false;
        var language=VrLocale.For(Localization.Language);
        var menu=vrMenu;
        if(menu && menu.m_ItemModelList!=null){
            var items=menu.m_ItemModelList;
            for(int i=0;i<items.Count;i++){
                var item=items[i];
                if(item.m_Id!="TLDVR_Settings")continue;
                item.m_LabelText="VR";
                item.m_DescriptionText=language.Description;
                if(menu.isActiveAndEnabled)menu.Refresh();
                break;
            }
        }
        if(!vrOpen || !vrOwner || vrWords==language)return;
        vrWords=language;
        vrDrag=-1;vrHover=0;_p5MenuRequiresNeutral=true;
        try{optionsKey.Clear();}catch(Exception){}
        if(vrSurface){vrSurface.SetActive(false);Object.Destroy(vrSurface);}
        vrWidgets.Clear();CreateVrBoard();
    }
    private void AddVrItem(Component panel,BasicMenu menu)
    {
        try {
            if(!menu || !panel || _flatModeRequested || menu.m_ItemModelList==null || menu.m_ItemModelList.Count==0)return;
            vrMenu=menu;
            var items=menu.m_ItemModelList;
            for(int i=0;i<items.Count;i++)if(items[i].m_Id=="TLDVR_Settings")return;
            vrMenuAction=(Il2CppSystem.Action)(Action)(()=>{
                OpenVrPage(panel);
            });
            var lang=VrLocale.For(Localization.Language);
            int insert=items.Count;
            for(int i=0;i<items.Count;i++){
                if(items[i].m_Id=="Visuals"){ insert=i+1; break; }
#if STORY
                // 2.25's PC list has Display and Quality, no Visuals. Its
                // ninth model has no button until scrolled into view.
                if(items[i].m_Id=="Quality")insert=i+1;
#endif
            }
#if STORY
            if(!PrepareStoryOptions(menu))return;
#endif
            var model=items[Math.Max(0,insert-1)];
            var added=menu.AddItem("TLDVR_Settings",7263,insert,"VR",
                lang.Description,"",
                vrMenuAction,model.m_NormalTint,model.m_HighlightTint);
#if STORY
            if(added==null)return;
#endif
            added.m_Selectable=true;
            int at=items.IndexOf(added);
            if(at>=0 && at!=insert){ items.RemoveAt(at);items.Insert(insert,added); }
            for(int i=0;i<items.Count;i++)if(items[i].m_ItemIndex!=i)items[i].m_ItemIndex=i;
            if(vrLoggedMenus==0)LoggerInstance.Msg("VR-OPTIONS order="+string.Join(",",Enumerable.Range(0,items.Count).Select(i=>items[i].m_Id)));
            if(menu.isActiveAndEnabled)menu.Refresh();
            if(vrLoggedMenus==0){
                vrLoggedMenus=1;
                LoggerInstance.Msg("VR-OPTIONS list="+panel.name+" index="+added.m_ItemIndex);
            }
        }catch(Exception e){LoggerInstance.Warning("VR-OPTIONS entry: "+e);}
    }

    private void OpenVrPage(Component panel)
    {
        if(vrOpen || !_sessionStarted || !panel)return;
        try{
            vrHeightError=false;vrOwner=panel.transform;
            optionHintOwner=panel as Panel_OptionsMenu;
            RefreshOptionHints(true);
            vrImperial=ReadVrImperial();
            vrWords=VrLocale.For(Localization.Language);vrHover=0;vrDrag=-1;vrSaveError=false;
            vrDraft=vrPrefs.Copy();
            if(!viewOnly)vrDraft.SetSwitch(0,trialFull);
            if(viewOnly)OpenClassicOptions(panel);
            vrOpen=true;vrLastAction=Time.frameCount;
            _p5MenuRequiresNeutral=true;
            vrTurn.Reset();
            CreateVrBoard();
            LoggerInstance.Msg("VR-OPTIONS opened "+vrOwner.name+" "+vrWords.Tag+" imperial="+vrImperial);
        }catch(Exception e){VrFailure(e);}
    }
    private void TickVrOptions(bool visible)
    {
        if(visible && !viewOnly)RefreshOptionHints();
        if(!vrOpen && !vrRelabel)return;
        try {
            if(vrRelabel)RefreshVrLanguage();
            if(!vrOpen)return;
            if(!visible || !_menuQuad || _handRadialSide!=0 || _encounterMenuAnchored ||
               !vrOwner || !vrOwner.gameObject.activeInHierarchy){DestroyVrOptions();return;}
            if(!P5MenuHasFocus() || _titleOutside || (_titleActive && !_titleTracked)){
                vrDrawDirty|=vrHover!=0 || vrDrag>=0;
                vrDrag=-1;vrHover=0;_p5MenuRequiresNeutral=true;
            }
            StepOptionStick();
            if(vrDrawDirty)PaintVrOptions();
        }catch(Exception e){VrFailure(e);}
    }
    private bool vrStepArmed;
    private float vrNextStep;
    private int vrStepDirection;
    private bool OptionUnderPointer => vrOpen && _p5MenuPointerValid && (!_titleActive || _titleHit)
        && (vrHover>=10 || vrHover==5 || vrHover==7 || vrDrag>=0);

    private void StepOptionStick()
    {
        if(!OptionUnderPointer || vrDrag>=0 || !P5MenuHasFocus() ||
           !TryGetNativeXrVector2(_rightControllerDeviceId,"Primary2DAxis",out var stick)){
            vrStepArmed=false;
            return;
        }
        if(Mathf.Abs(stick.x)<vrPrefs.Deadzone(.35f)){vrStepArmed=true;vrStepDirection=0;return;}
        if(!vrStepArmed || Mathf.Abs(stick.x)<vrPrefs.Deadzone(.32f)*.5f+.5f || Mathf.Abs(stick.y)>.67f)return;
        int direction=stick.x<0?-1:1;
        float now=Time.unscaledTime;
        if(vrStepDirection!=0 && (direction!=vrStepDirection || now<vrNextStep))return;
        vrNextStep=now+(vrStepDirection==0?.48f:.19f);
        vrStepDirection=direction;
        if(vrHover==5){
            if(vrDraft.Seated==(direction>0))return;
            ToggleStance();
        }else if(vrHover==7){
            if(vrDraft.ViewOnly==(direction>0))return;
            vrDraft.ViewOnly=direction>0;
            LayoutVrRows();
            vrStepArmed=false;
        }else{
            int k=vrHover-10;
            if(k==0 && !trialEnabled)return;
            if(vrDraft.IsSlider(k)){
                int next=vrDraft.Index(k)+direction;
                if(next<0 || next>=VrPreferences.Steps[k].Length)return;
            }else vrStepArmed=false;
            vrDraft.Next(k,direction);
            if(k==7)LayoutVrRows();
        }
        vrDrawDirty=true;
        GameAudioManager.PlayGUIButtonClick();
    }
    private void ToggleStance(){
        vrDraft.Seated=!vrDraft.Seated;
        if(vrDraft.Seated && vrDraft.ReferenceMm==0){
            float height=UnityEngine.XR.InputTracking.GetLocalPosition(UnityEngine.XR.XRNode.CenterEye).y;
            if(float.IsFinite(height) && height>=.60f && height<=2.25f)vrDraft.Measure(height);
        }
    }
    private void VrFailure(Exception e)
    {
        DestroyVrOptions();
        LoggerInstance.Warning("VR-OPTIONS isolated: "+e);
    }
    private void DestroyVrOptions()
    {
        vrStepArmed=false;vrStepDirection=0;
        RestoreClassicOptions();
        RestoreOptionsList();
        vrOpen=false;vrDraft=null;vrHover=0;vrDrag=-1;vrOwner=null;
        try{optionsKey.Clear();}catch(Exception){}
        if(vrSurface){vrSurface.SetActive(false);Object.Destroy(vrSurface);}
        vrSurface=null;vrWidgets.Clear();
    }
    private void VrPoint(float u,float v)
    {
        if(!vrOpen)return;
        bool prevLeft=vrX<551;
        vrX=u*1280;
        if(prevLeft!=(vrX<551))vrDrawDirty=true;
        float y=(1-v)*720;
        int hover=VrPreferences.Hit(vrX,y,vrRows);
        if(hover!=vrHover){vrHover=hover;vrDrawDirty=true;}
    }
    private int vrPointFrame=-1;

    // Consume a tracked ray and its button sample together. NGUI can skip ProcessMouse
    // or run before the new aim point, especially when switching control schemes.
    private void DispatchVrPoint()
    {
        if (vrPointFrame==Time.frameCount || !P5MenuHasFocus()) return;
        vrPointFrame=Time.frameCount;
        if (!_titleActive) SampleMotionControllerInput();
        bool held=_titleActive ? _titleHeld : (_rightTriggerHeld || _rightPrimaryButton.Held);
        bool edge=_titleActive ? _titlePressed : (_rightTriggerPressedThisFrame || _rightPrimaryButton.PressedThisFrame);
        if (!held) _p5MenuRequiresNeutral=false;
        if (_p5MenuRequiresNeutral || MenuPointerBusy(UICamera.GetMouse(0))){
            if(edge)SupportNote(_p5MenuRequiresNeutral?"options blocked: awaiting neutral":"options blocked: other pointer");
            return;
        }
        if(edge)SupportNote(vrHover==0?"options press: no target":"options press dispatched");
        VrAction(true,edge && held,held);
    }

    private bool VrBack(bool edge)
    {
        if(vrOpen && edge){vrCancelFrame=Time.frameCount;CloseVrOptions(false);}
        return vrOpen || vrCancelFrame==Time.frameCount;
    }
    private static void VrClickSound()
    {
        try{GameAudioManager.PlayGUIButtonClick();}catch{}
    }

    private void CloseVrOptions(bool applied)
    {
        DestroyVrOptions();
        _p5MenuRequiresNeutral=true;vrLastAction=Time.frameCount;
        LoggerInstance.Msg("VR-OPTIONS "+(applied?"applied ":"cancel ")+VrSummary());
    }

    private bool VrAction(bool valid,bool edge,bool held)
    {
        if(!vrOpen)return false;
        try{
            if(!held || !valid)vrDrag=-1;
            if(vrDrag>=0){
                SetVrSlider(vrDrag);
                return true;
            }
            if(!valid || !edge || vrLastAction==Time.frameCount || vrHover==0)return true;
            vrLastAction=Time.frameCount;
            int id=vrHover;
            vrSaveError=false;vrDrawDirty=true;
            vrHeightError=false;
            if(id==5 || id==6 || id==7){
                _p5MenuRequiresNeutral=true;
                if(id==5)ToggleStance();
                else if(id==7){vrDraft.ViewOnly=!vrDraft.ViewOnly;LayoutVrRows();}
                else {
                    float y=UnityEngine.XR.InputTracking.GetLocalPosition(UnityEngine.XR.XRNode.CenterEye).y;
                    if(!float.IsFinite(y)||y<.60f||y>2.25f||(!_titleActive && GameManager.GetPlayerManagerComponent()?.PlayerIsCrouched()==true))vrHeightError=true;
                    else vrDraft.Measure(y);
                }
                GameAudioManager.PlayGUIButtonClick();
                return true;
            }
            if(id>=10 && vrDraft.IsSlider(id-10)){
                if(vrX>=466){vrDrag=id-10;SetVrSlider(vrDrag);}
                return true;
            }
            _p5MenuRequiresNeutral=true;
            if(id>=10){
                int k=id-10;
                if((k!=0 || trialEnabled) && vrX>=455){
                    vrDraft.Next(k,vrX<551?-1:1);
                    if(k==7)LayoutVrRows();
                    GameAudioManager.PlayGUIButtonClick();
                }
            }
            else if(id==2){
                // Reset only the settings on offer in original-input VR.
                if(viewOnly && vrDraft.ViewOnly)vrDraft.ResetClassic();
                else vrDraft=new VrPreferences();
                LayoutVrRows();VrClickSound();
            }
            else if(id==4){CloseVrOptions(false);VrClickSound();}
            else if(id==3){
                try{vrDraft.Write(vrFile);}
                catch(Exception e){SupportNote("options save failed",SupportHistory.Reason.Error);vrSaveError=true;LoggerInstance.Warning("VR-OPTIONS write failed: "+e.Message);return true;}
                SupportNote("options saved");
                bool sample=vrPrefs[2]!=vrDraft[2];
                bool newHeight=vrPrefs.Seated!=vrDraft.Seated || vrPrefs.ReferenceMm!=vrDraft.ReferenceMm;
                int previousRoom=VrRoom();
                vrPrefs=vrDraft;
                classicFollow=vrPrefs[10]==1;
                CloseVrOptions(true);VrClickSound();
                if(newHeight)ApplyEyeReference();
                if(_titleActive && previousRoom!=VrRoom())_swapTitleRoom=true;
                if(!viewOnly && trialEnabled && trialFull!=(vrPrefs[0]==1))ChangeTrialMode();
                vrTurn.Reset();
                ConfigureVrBeam();
                if(sample)PulseControllerHaptics(!_titleActive||!_pointLeft,.32f,.065f);
            }
        }catch(Exception e){VrFailure(e);}
        return true;
    }
    private void SetVrSlider(int k)
    {
        int prior=vrDraft[k];
        vrDraft.Slide(k,(vrX-VrPreferences.Center)/VrPreferences.Span+.5f);
        vrDrawDirty|=prior!=vrDraft[k];
    }
}
