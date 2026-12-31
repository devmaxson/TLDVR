using Il2Cpp;
using UnityEngine;
using Object=UnityEngine.Object;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // Presentation only. Inventory consumption, fire creation and burn time
    // remain entirely with the native match.
    private sealed class MatchEmber
    {
        internal PhysicalHandGrabState Hand;
        internal Transform Anchor,Root,Wood,Char,Checked;
        internal Material Bare,Black;
        internal Vector3 Start,End,Offset;
        internal Quaternion Orientation;
        internal void Place(Transform model)
        {
            // The controller helper is a scaled marker, while the actual
            // weapon frame has unit scale. Keep shaft dimensions in metres.
            if(model && !Out){
                var tip=model.TransformPoint(Start);
                var heel=model.TransformPoint(End);
                var inverse=Quaternion.Inverse(Anchor.rotation);
                Offset=inverse*((tip+heel)*.5f-Anchor.position);
                Orientation=inverse*Quaternion.FromToRotation(Vector3.up,(tip-heel).normalized);
            }
            Root.SetPositionAndRotation(Anchor.position+Anchor.rotation*Offset,Anchor.rotation*Orientation);
        }
        internal float Amount,Released,Floor;
        internal bool Out,Dropped;
        internal MeshRenderer Hidden;
        internal Vector3 Tip=>Root.position+Root.up*((.5f-Amount)*(Start-End).magnitude);
        internal void Restore()
        {
            if(Hidden)Hidden.forceRenderingOff=false;
            Hidden=null;
        }
        internal void Dispose()
        {
            Restore();
            if(Root)Object.Destroy(Root.gameObject);
            if(Bare)Object.Destroy(Bare);
            if(Black)Object.Destroy(Black);
        }
    }

    private MatchEmber ember;
    private void ClearEmber()
    {
        var old=ember;
        ember=null;
        old?.Dispose();
    }

    private void StartEmber(WoodMatchSession session)
    {
        if(!session.HasHead)return;
        var hand=session.Picker;
        var anchor=hand.Right?_rightControllerAnchor:_leftControllerAnchor;
        var visual=hand.NativeWeaponTransform;
        var shader=Shader.Find("UI/Default");
        if(!anchor || !visual || !shader)return;
        var start=session.LastHead;
        var end=session.HasHeel ? session.LastHeel : Vector3.zero;
        float length=(start-end).magnitude;
        if(!float.IsFinite(length) || length<.015f || length>.14f){
            end=Vector3.zero;
            length=start.magnitude;
        }
        LoggerInstance.Msg($"P5-WOOD-MATCH timber length={length:F4} measured={session.HasHeel} controllerScale={anchor.lossyScale}");
        if(!float.IsFinite(length) || length<.015f || length>.14f)return;
        ClearEmber();
        var e=ember=new MatchEmber{Hand=hand,Anchor=anchor,Start=start,End=end};
        try{
            e.Root=new GameObject("TLDVR-Match-Timber").transform;
            e.Place(visual);
            e.Bare=new Material(shader){mainTexture=Texture2D.whiteTexture,color=new Color(.73f,.55f,.34f)};
            e.Black=new Material(shader){mainTexture=Texture2D.whiteTexture,color=new Color(.105f,.068f,.047f)};
            Transform Part(Material mat){
                var obj=GameObject.CreatePrimitive(PrimitiveType.Cube);
                obj.layer=MotionHandsLayer;
                var hit=obj.GetComponent<Collider>();
                if(hit){hit.enabled=false;Object.Destroy(hit);}
                obj.transform.SetParent(e.Root,false);
                var draw=obj.GetComponent<MeshRenderer>();
                draw.sharedMaterial=mat;
                draw.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                return obj.transform;
            }
            e.Wood=Part(e.Bare);
            e.Char=Part(e.Black);
            SetEmberLength(e,.04f);
        }catch{ClearEmber();throw;}
    }

    private static void SetEmberLength(MatchEmber e,float amount)
    {
        float length=(e.Start-e.End).magnitude;
        e.Amount=amount;
        float black=length*amount;
        float wood=length-black;
        e.Wood.localPosition=Vector3.down*(black*.5f);
        e.Char.localPosition=Vector3.up*(wood*.5f);
        e.Wood.localScale=new Vector3(.00255f,wood,.00255f);
        e.Char.localScale=new Vector3(.00235f,black,.00235f);
    }

    private void UpdateEmber()
    {
        var e=ember;
        if(e==null)return;
        if(!e.Root || !_sessionFocused || _titleActive || !e.Anchor ||
           !(e.Hand.Right?_rightControllerTracked:_leftControllerTracked)){
            ClearEmber();return;
        }
        if(e.Dropped){
            float age=Time.unscaledTime-e.Released;
            if(age>2.2f){ClearEmber();return;}
            var pos=e.Root.position;
            if(pos.y>e.Floor){
                float dt=Mathf.Min(age,Time.unscaledDeltaTime);
                pos.y=Mathf.Max(e.Floor,pos.y-9.81f*dt*(age-.5f*dt));
                e.Root.position=pos;
                e.Root.Rotate(Vector3.right,dt*365f);
            }
            if(pos.y<=e.Floor)e.Root.rotation=Quaternion.FromToRotation(e.Root.up,Vector3.right)*e.Root.rotation;
            return;
        }
        e.Place(null);
        var carrier=e.Hand.NativeWoodMatchCarrier;
        if(!e.Out && carrier && carrier.m_MatchesItem && carrier.m_MatchesItem.IsBurning()){
            SetEmberLength(e,Mathf.Lerp(.04f,.78f,Mathf.Clamp01(carrier.m_MatchesItem.GetBurnProgress())));
            e.Hand.NativeWoodMatchFx?.AtTip(e.Tip,_xrWorldCamera?.transform);
            return;
        }
        if(!e.Out){
            e.Out=true;
            e.Hand.NativeWoodMatchFx?.Extinguish();
        }
        if(e.Hand.HeldItem || (e.Hand.NativeEquippedItem && e.Hand.NativeEquippedItem!=carrier)){
            ClearEmber();return;
        }
        if(e.Hand.Right?_rightTriggerHeld:_leftTriggerHeld)return;
        e.Dropped=true;
        e.Released=Time.unscaledTime;
        var from=e.Root.position;
        e.Floor=from.y-4;
        foreach(var hit in Physics.RaycastAll(from,Vector3.down,4f,~0,QueryTriggerInteraction.Ignore)){
            if(!hit.collider || hit.normal.y<.55f || hit.transform.IsChildOf(e.Anchor) ||
               hit.transform.IsChildOf(GameManager.GetPlayerTransform()))continue;
            e.Floor=Mathf.Max(e.Floor,hit.point.y+.0015f);
        }
    }

    private void AlignMatchFlame(PhysicalHandGrabState hand, Transform visual)
    {
        if(ember is { } e && e.Hand==hand && !e.Dropped){
            if(e.Out || !e.Root || !e.Anchor)return;
            e.Place(visual);
            if(e.Checked!=visual){
                e.Restore();
                e.Checked=visual;
                foreach(var draw in visual.GetComponentsInChildren<MeshRenderer>(true)){
                    if(!draw || draw.forceRenderingOff || !draw.name.EndsWith("WoodenMatchMesh",StringComparison.Ordinal))continue;
                    draw.forceRenderingOff=true;
                    e.Hidden=draw;
                    LoggerInstance.Msg($"P5-WOOD-MATCH replaced {draw.name}");
                    break;
                }
            }
            hand.NativeWoodMatchFx?.AtTip(e.Tip,_xrWorldCamera?.transform);
        }else if(_woodMatch is { HasHead:true } lit && lit.Picker==hand &&
            lit.Sequence.Phase==TLDVR.MatchboxLab.MatchPhase.Burning)
            hand.NativeWoodMatchFx?.AtTip(visual.TransformPoint(lit.LastHead),_xrWorldCamera?.transform);
    }
}
