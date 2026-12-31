#if !WINTERMUTE
using Il2Cpp;
using Il2CppTLD.Trader;
using UnityEngine;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // Keep the game's choice of line, language, visibility, fades and size.
    // The original HUD camera does not render these lines to the two XR eyes.
    private P5HudText radioLine;
    private UILabel radioSource;
    private Quaternion radioFacing;
    private Vector3 radioOrigin;
    private string radioText;
    private void ClearRadioLine()
    {
        if(radioLine?.Root!=null) UnityEngine.Object.Destroy(radioLine.Root);
        radioSource=null;
        radioLine=null;
        radioText=null;
    }
    private void RefreshRadioLine()
    {
        if(!_sessionStarted || _titleActive || _xrWorldCamera==null || !TraderRadio.s_IsOnRadio){
            if(radioLine!=null) ClearRadioLine();
            return;
        }
        var subs=InterfaceManager.GetPanel<Panel_Subtitles>();
        bool visible=subs!=null && subs.AreSubtitlesVisible() && !IsGameObjectActive(_menuQuad);
        var large=visible?subs.m_Label_Subtitles_Oversized:null;
        bool useLarge=large!=null && large.isActiveAndEnabled && large.alpha>.001f && !string.IsNullOrWhiteSpace(large.text);
        var source=useLarge?large:(visible?subs.m_Label_Subtitles:null);
        if(source==null || !source.isActiveAndEnabled || source.alpha<=.001f || string.IsNullOrWhiteSpace(source.text)){
            if(radioLine?.Root!=null) radioLine.Root.SetActive(false);
            radioText=null;
            return;
        }
        if(radioSource!=source || radioLine?.Root==null){
            ClearRadioLine();
            radioLine=CreateP5HudText("TLDVR-Radio-Subtitles",740,194,useLarge?53:43,source);
            if(radioLine==null)return;
            radioSource=source;
        }
        var head=_xrWorldCamera.transform;
        var text=source.text;
        var station=talkStation!=null?talkStation:gazeRadio!=null?gazeRadio:handset?.Station;
        if(!station){radioLine.Root.SetActive(false);return;}
        if(station!=null){
            // The speaker stays above the cabinet, below all reply slots.
            const float height=.239f;
            radioOrigin=station.transform.position+Vector3.up*height;
            var dir=radioOrigin-head.position;
            if(dir.sqrMagnitude>.02f){
                radioFacing=Quaternion.LookRotation(dir,Vector3.up);
                radioLine.Root.transform.SetPositionAndRotation(radioOrigin,radioFacing);
                radioLine.Root.transform.localScale=Vector3.one*.00070f;
            }
        }
        if(text!=radioText) radioLine.Label.text=radioText=text;
        radioLine.Label.color=source.color;
        if(!radioLine.Root.activeSelf) radioLine.Root.SetActive(true);
    }
}
#endif
