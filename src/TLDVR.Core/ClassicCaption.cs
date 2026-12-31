using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // Keep the game in charge of all strings, icon layout, timers and fades.
    // The dot and hold ring remain at native size, on the true sight line.
    private Transform captionRoot;
    private Vector3 captionBefore,captionShown,captionPosition,captionPlaced;
    private Vector3 captionBackgroundPosition;
    private int captionHeight,captionScreenHeight;
    private float captionFactor;
    private UISprite captionShade,captionSource;
    private bool captionUnavailable;

    private void ReleaseCaption(bool dispose=false)
    {
        try {
            if(captionRoot && captionRoot.localScale==captionShown)captionRoot.localScale=captionBefore;
            if(captionRoot && captionRoot.localPosition==captionPlaced)captionRoot.localPosition=captionPosition;
            if(captionShade && captionShade.gameObject.activeSelf)captionShade.gameObject.SetActive(false);
            if(dispose && captionShade)UnityEngine.Object.Destroy(captionShade.gameObject);
        }catch{}
        captionRoot=null;
        if(dispose){captionSource=captionShade=null;captionUnavailable=false;}
    }

    private void ClassicCaption(bool menu)
    {
        if(captionUnavailable)return;
        try {
            var hud=!menu && !vrOpen && _sessionFocused && !_titleActive && !_p5LoadingPresentationActive
                ? InterfaceManager.GetPanel<Panel_HUD>() : null;
            var text=hud ? hud.m_HoverTextObject : null;
            if(!text || !text.activeInHierarchy || !hud.m_PreviousItemUnderCrosshairs){
                if(captionRoot is not null)ReleaseCaption();
                return;
            }
            var root=text.transform;
            var source=hud.m_HoverTextBG;
            if(root!=captionRoot || source!=captionSource){
                ReleaseCaption(source!=captionSource);
                captionRoot=root;
                captionPlaced=captionPosition=root.localPosition;
                captionHeight=0;captionFactor=0;
                captionBefore=root.localScale;
                captionShown=captionBefore;
                captionSource=source;
                if(source && !captionShade && source.atlas && source.atlas.GetSprite("whiteSquare")!=null &&
                   source.transform.IsChildOf(root)){
                    var block=new GameObject("TLDVR-Classic-Caption"){layer=source.gameObject.layer};
                    try{
                        block.SetActive(false);
                        block.transform.SetParent(source.transform.parent,false);
                        var shade=block.AddComponent<UISprite>();
                        shade.atlas=source.atlas;
                        shade.spriteName="whiteSquare";
                        shade.pivot=source.pivot;
                        shade.depth=source.depth-1;
                        shade.color=new Color(.025f,.033f,.042f,.68f);
                        captionShade=shade;
                    }catch{UnityEngine.Object.Destroy(block);throw;}
                }
            }
            // Limit expansion on long, localised names. Never compound scale.
            if(root.localScale!=captionShown)captionBefore=root.localScale;
            float scale=source ? Mathf.Clamp(820f/Mathf.Max(1,source.width),1f,1.7f) : 1.7f;
            captionShown=new Vector3(captionBefore.x*scale,captionBefore.y*scale,captionBefore.z);
            if(root.localScale!=captionShown)root.localScale=captionShown;
            if(!source)return;
            // Keep the entire background below the native hold ring. Measure
            // on a layout change only, never accumulate the offset on a fade.
            var origin=root.localPosition;
            if(origin!=captionPlaced && origin!=captionPosition){
                captionPosition=origin;
                captionHeight=0;
            }
            if(source.isActiveAndEnabled && root.parent && source.transform.IsChildOf(root)){
                if(captionHeight!=source.height || captionFactor!=scale ||
                   captionBackgroundPosition!=source.transform.localPosition || captionScreenHeight!=Screen.height){
                    root.localPosition=captionPosition;
                    captionPlaced=captionPosition;
                    var corners=source.worldCorners;
                    float top=0;
                    for(int i=0;i<4;i++)top=Mathf.Max(top,_desktopUiCamera.WorldToViewportPoint(corners[i]).y);
                    float excess=top-.45f;
                    if(excess>0 && excess<.35f){
                        var at=_desktopUiCamera.WorldToViewportPoint(root.position);
                        at.y-=excess;
                        captionPlaced=root.parent.InverseTransformPoint(_desktopUiCamera.ViewportToWorldPoint(at));
                    }
                    captionHeight=source.height;
                    captionFactor=scale;
                    captionBackgroundPosition=source.transform.localPosition;
                    captionScreenHeight=Screen.height;
                }
                if(root.localPosition!=captionPlaced)root.localPosition=captionPlaced;
            }
            if(!captionShade)return;
            var t=source.transform;
            var ground=captionShade.transform;
            bool show=source.isActiveAndEnabled && source.width>0 && source.height>0;
            if(show){
                if(captionShade.width!=source.width)captionShade.width=source.width;
                if(captionShade.height!=source.height)captionShade.height=source.height;
                if(ground.localPosition!=t.localPosition)ground.localPosition=t.localPosition;
                if(ground.localScale!=t.localScale)ground.localScale=t.localScale;
            }
            if(ground.gameObject.activeSelf!=show)ground.gameObject.SetActive(show);
        }catch{ReleaseCaption(true);captionUnavailable=true;}
    }
}
