using System.Runtime.InteropServices;
using Il2Cpp;
using UnityEngine;
using UnityEngine.XR;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // Use the active hand's OpenXR binding, not the headset or runtime brand.
    // These are read-only queries. Never rebind or attach another action set.
    [DllImport("UnityOpenXR", EntryPoint="Internal_StringToPath", CharSet=CharSet.Ansi)]
    [return:MarshalAs(UnmanagedType.U1)]
    private static extern bool HintPath(string name,out ulong path);
    [DllImport("UnityOpenXR", EntryPoint="Internal_GetCurrentInteractionProfile")]
    [return:MarshalAs(UnmanagedType.U1)]
    private static extern bool HintProfile(ulong hand,out ulong profile);
    [DllImport("UnityOpenXR", EntryPoint="Internal_PathToString")]
    [return:MarshalAs(UnmanagedType.U1)]
    private static extern bool HintProfileName(ulong path,out IntPtr text);
    [DllImport("UnityOpenXR", EntryPoint="OpenXRInputProvider_GetActionIdByUsageName", CharSet=CharSet.Ansi)]
    private static extern ulong HintAction(uint device,string usage);
    [DllImport("UnityOpenXR", EntryPoint="OpenXRInputProvider_TryGetInputSourceName")]
    [return:MarshalAs(UnmanagedType.U1)]
    private static extern bool HintSource(uint device,ulong action,uint index,uint flags,out IntPtr name);

    private string BoundKey(bool right,bool primary,bool includeComponent=false)
    {
        if(viewOnly || !_sessionStarted || !_sessionFocused)return "";
        string profile="";
        try{
            if(HintPath(right?"/user/hand/right":"/user/hand/left",out var hand) &&
               HintProfile(hand,out var id) && id!=0 && HintProfileName(id,out var name) && name!=IntPtr.Zero)
                profile=Marshal.PtrToStringAnsi(name)??"";
        }catch(Exception){ /* Optional provider features can be unavailable. */ }
        string component="";
        try{
            ulong endpoint=right?_rightControllerDeviceId:_leftControllerDeviceId;
            if(endpoint!=ulong.MaxValue){
                var device=new InputDevice(endpoint);
                if(device.isValid && !string.IsNullOrEmpty(device.name)){
                    var provider=HapticProviderDevice(device.characteristics,device.name);
                    if(provider!=0 && provider!=uint.MaxValue){
                        var action=HintAction(provider,primary?"PrimaryButton":"SecondaryButton");
                        // Component only. The runtime may supply e.g. "Y Button".
                        if(action!=0 && HintSource(provider,action,0,4,out var name) && name!=IntPtr.Zero)
                            component=Marshal.PtrToStringAnsi(name)??"";
                    }
                }
            }
        }catch(Exception){ /* Fall back to the current interaction profile. */ }
        return includeComponent?ControllerCaption.Display(profile,component,right,primary):
            ControllerCaption.Key(profile,component,right,primary);
    }

    private string StandHint()
    {
        string prompt=HudWords[VrLocale.Text.Stand];
        string first=BoundKey(false,true),second=BoundKey(false,false);
        return first.Length>0 && second.Length>0 && first!=second
            ? prompt.Replace("X + Y",first+" + "+second) : prompt.Replace("X + Y",HudSide(false)+" (1 + 2)");
    }

    private string vrWheelKey="",vrReturnKey="";
    private UILabel nativeOptionsBack;
    private string nativeBackText;
    private readonly BackGlyph stockKey=new(),optionsKey=new();

    // Only the text and a non-interactive texture move. Leave each button's
    // transform, background, ray target and native event handlers unchanged.
    private sealed class BackGlyph
    {
        private UITexture icon;
        private UILabel owner;
        private Texture2D disc;
        private string current,caption;
        private Vector3 origin;
        private int diameter;
        internal void Clear()
        {
            if(owner)owner.transform.localPosition=origin;
            if(icon){icon.gameObject.SetActive(false);UnityEngine.Object.Destroy(icon.gameObject);}
            if(disc)UnityEngine.Object.Destroy(disc);
            owner=null;icon=null;disc=null;current=caption=null;
        }
        internal void Show(UILabel label,string key,int size)
        {
            try{
                if(!label || key is not ("A" or "B" or "X" or "Y")){
                    if(owner || disc)Clear();
                    return;
                }
                if(!icon || owner!=label || current!=key || caption!=label.text || diameter!=size){
                    Clear();
                    owner=label;current=key;caption=label.text;diameter=size;
                    var t=label.transform;
                    origin=t.localPosition;
                    float gap=5f;
                    float halfText=label.printedSize.x*.5f;
                    disc=ActionDisc(key);
                    var go=new GameObject("TLDVR-Back-"+key){layer=label.gameObject.layer,hideFlags=HideFlags.HideAndDontSave};
                    go.transform.SetParent(t,false);
                    icon=go.AddComponent<UITexture>();
                    icon.mainTexture=disc;icon.pivot=UIWidget.Pivot.Center;
                    icon.width=icon.height=size;icon.depth=label.depth+1;
                    // Both widgets use the same local baseline. The printed
                    // width accounts for translated labels and NGUI shrinking.
                    var corners=label.localCorners;
                    var center=(corners[0]+corners[2])*.5f;
                    go.transform.localPosition=center-Vector3.right*Mathf.Round(halfText+gap+size*.5f)
                        +Vector3.up*(size==20?2f:1f);
                    if(label.panel && icon.panel!=label.panel){icon.panel=label.panel;icon.panel.AddWidget(icon);}
                    t.localPosition=origin+t.localRotation*Vector3.right*(Mathf.Round((size+gap)*.5f)*t.localScale.x);
                }
                // NGUI already inherits opacity through the parent label.
                var ink=label.color;ink.a=1f;
                if(icon.color!=ink)icon.color=ink;
            }catch(Exception){Clear();}
        }
    }

    private void PaintOptionsKey()
    {
        try{
            if(!viewOnly && vrWidgets.TryGetValue("button4",out var widget) && widget)
                optionsKey.Show((UILabel)widget,vrReturnKey,20);
        }catch(Exception){ /* Navigation remains available without the hint. */ }
    }
    private Panel_OptionsMenu optionHintOwner;
    private float nextOptionHint;

    private void RefreshOptionHints(bool force=false)
    {
        // Only while options are visible. Recheck for controller swaps or
        // runtime rebinding without polling input names during gameplay.
        try{
            if(!optionHintOwner || !optionHintOwner.isActiveAndEnabled || !optionHintOwner.IsEnabled())return;
            bool poll=force || Time.unscaledTime>=nextOptionHint;
            if(poll){
                nextOptionHint=Time.unscaledTime+1f;
                string back=BoundKey(true,false),wheel=BoundKey(false,false);
                if(vrReturnKey!=back || vrWheelKey!=wheel){
                    vrWheelKey=wheel;vrReturnKey=back;vrDrawDirty=true;
                    if(vrOpen)PaintOptionsKey();
                }
            }
            // Leave all NGUI layout, colliders and event handlers in place.
            var button=optionHintOwner.m_BackButton;
            if(!button || !button.activeInHierarchy)return;
            if(poll && (!nativeOptionsBack || !nativeOptionsBack.transform.IsChildOf(button.transform))){
                nativeOptionsBack=button.GetComponentInChildren<UILabel>(true);
                stockKey.Clear();
                nativeBackText=null;
            }
            if(!nativeOptionsBack || !nativeOptionsBack.isActiveAndEnabled)return;
            var text=nativeOptionsBack.text;
            if(text!=nativeBackText || poll){
                // The native panel starts on CLOSE and then sets BACK.
                string expected=Localization.Get("GAMEPLAY_ButtonBack");
                if(string.IsNullOrWhiteSpace(expected) || expected=="GAMEPLAY_ButtonBack")expected="Back";
                if(string.IsNullOrWhiteSpace(text) || !string.Equals(text.Trim(),expected.Trim(),StringComparison.OrdinalIgnoreCase)){
                    nativeBackText=null;
                    stockKey.Clear();
                    return;
                }
                nativeBackText=text;
            }
            stockKey.Show(nativeOptionsBack,vrReturnKey,18);
        }catch(Exception){ /* A missing hint must never interrupt menu input. */ }
    }
}

internal static class ControllerCaption
{
    // Runtime remaps beat the factory layout. A generic usage is not a
    // hardware label. Keep a reported non-letter control readable verbatim.
    internal static string Display(string profile,string raw,bool right,bool primary){
        string text=raw?.Trim()??"";
        var token=text.Replace(" ","").Replace("_","").ToUpperInvariant();
        if(text.Length==0 || text.Length>48 || text.Any(char.IsControl) ||
           text.Contains('[') || text.Contains(']') ||
           token is "PRIMARYBUTTON" or "SECONDARYBUTTON" or "PRIMARY" or "SECONDARY")
            return Key(profile,"",right,primary);
        string mapped=Key("",text,right,primary);
        return mapped.Length==0?text:mapped;
    }
    internal static string Key(string profile,string component,bool right,bool primary)
    {
        string token=component.Trim().ToUpperInvariant();
        if(token.StartsWith("BUTTON ",StringComparison.Ordinal))token=token.Substring(7).Trim();
        if(token.EndsWith(" BUTTON",StringComparison.Ordinal))token=token.Substring(0,token.Length-7).Trim();
        if(token.EndsWith("/CLICK",StringComparison.Ordinal))token=token[..^6];
        if(token.StartsWith("/USER/HAND/",StringComparison.Ordinal) && token.Contains("/INPUT/"))
            token=token[(token.LastIndexOf('/')+1)..];
        if(token is "A" or "B" or "X" or "Y")return token;
        // An explicitly reported different control must not inherit a face
        // button caption from the default profile.
        if(token.Length>0 && token is not ("PRIMARYBUTTON" or "SECONDARYBUTTON" or "PRIMARY" or "SECONDARY")){
            var letters=token.Split(new[]{' ','-','_','(',')','/'},StringSplitOptions.RemoveEmptyEntries);
            var key=letters.FirstOrDefault(x=>x is "A" or "B" or "X" or "Y");
            if(key!=null)return key;
            if(token.Contains("TRIGGER") || token.Contains("GRIP") || token.Contains("STICK") || token.Contains("MENU"))return "";
        }
        return profile switch {
            "/interaction_profiles/valve/index_controller"=>primary?"A":"B",
            "/interaction_profiles/oculus/touch_controller" or
            "/interaction_profiles/facebook/touch_controller_pro" or
            "/interaction_profiles/meta/touch_controller_plus" or
            "/interaction_profiles/hp/mixed_reality_controller" or
            "/interaction_profiles/hp/reverb_g2_controller" =>
                 right?(primary?"A":"B"):(primary?"X":"Y"),
            _=>""
        };
    }
}