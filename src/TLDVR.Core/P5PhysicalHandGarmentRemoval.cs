using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private sealed class P5HandGarmentRemoval
    {
        public GearItem Gear;public MotionHandVisual Target;public P5RifleSupport Surface;
        public Vector3 ControllerContact,TargetContact,Origin;public Quaternion OriginRotation;
        public float Until,NextAttempt,Since,Pull;public int Frame=-1,PlayerId;
        public bool Active,Latched;
        public void Cancel(){Latched|=Gear!=null;Gear=null;Target=null;Surface=null;Active=false;Frame=-1;Pull=0;}
    }
    private readonly P5HandGarmentRemoval _p5HandGarmentRemovalLeft=new(),_p5HandGarmentRemovalRight=new();
    private bool _p5HandGarmentRemovalFaultLogged;
    private static GearItem P5VisibleWornHandGarment()
    {
#if !WINTERMUTE
        var gear=GameManager.GetPlayerAnimationComponent()?.m_ClothingSpawner?.m_WornHands.m_Clothing?.m_GearItem;
#else
        var gear=OutermostClothing(ClothingRegion.Hands);
#endif
        return gear?.m_ClothingItem?.m_Region==ClothingRegion.Hands&&gear.m_InPlayerInventory
            &&gear.m_ClothingItem.IsWearing()?gear:null;
    }
    private void ResetP5HandGarmentRemoval()
    {_p5HandGarmentRemovalLeft.Cancel();_p5HandGarmentRemovalRight.Cancel();}
    private void TickP5HandGarmentRemoval()
    {
        try{
            if(!P5ClothingReady(GameManager.GetPlayerManagerComponent())){ResetP5HandGarmentRemoval();return;}
            for(int side=0;side<2;side++){
                var entry=side==1?_p5HandGarmentRemovalRight:_p5HandGarmentRemovalLeft;
                var grip=side==1?_rightGripButton:_leftGripButton;
                // Native cg: inactive grip during carrier tracking loss is not
                // a physical release. Keep the fresh-input latch until this
                // hand is actually tracked with an open Grip again.
                if(!(side==1?_rightControllerTracked:_leftControllerTracked)){entry.Cancel();continue;}
                if(!grip.Held){entry.Cancel();entry.Latched=false;continue;}
                if(entry.Gear!=null&&entry.Frame<Time.frameCount-1)entry.Cancel();
            }
        }catch(Exception e){P5HandGarmentRemovalFault(e);}
    }
    private bool TryBuildP5HandGarmentRemovalSurface(MotionHandVisual target,out P5RifleSupport surface)
    {
        surface=null;
        if(target?.PoseRenderer==null||target.IsBareHand||!target.HasNativePalmFrame
            ||target.HandObject?.activeInHierarchy!=true)return false;
        var mesh=new Mesh();
        try{
            target.PoseRenderer.BakeMesh(mesh,false);var vertices=mesh.vertices;
            if(vertices.Length<32||vertices.Length>20000)return false;
            var faces=mesh.triangles;var triangles=new List<P5SupportTriangle>();
            int nativeCount=target.WristClosure?.OriginalVertices??vertices.Length;
            float half=target.NativePalmLength*.25f;var along=target.NativePalmAlong;var wrist=target.NativePalmWrist;
            List<Vector3> Clip(List<Vector3> polygon,float boundary,bool above){
                var result=new List<Vector3>();if(polygon.Count==0)return result;
                var previous=polygon[^1];float pd=Vector3.Dot(previous-wrist,along)-boundary;
                foreach(var current in polygon){float cd=Vector3.Dot(current-wrist,along)-boundary;
                    bool pin=above?pd>=0:pd<=0,cin=above?cd>=0:cd<=0;
                    if(pin!=cin)result.Add(previous+(current-previous)*(pd/(pd-cd)));
                    if(cin)result.Add(current);previous=current;pd=cd;
                }return result;
            }
            for(int i=0;i+2<faces.Length;i+=3){
                if(faces[i]>=nativeCount||faces[i+1]>=nativeCount||faces[i+2]>=nativeCount)continue;
                var polygon=Clip(new List<Vector3>{vertices[faces[i]],vertices[faces[i+1]],vertices[faces[i+2]]},-half,true);
                polygon=Clip(polygon,half,false);
                for(int k=1;k+1<polygon.Count;k++){
                    var a=polygon[0];var b=polygon[k];var c=polygon[k+1];
                    if(Vector3.Cross(b-a,c-a).sqrMagnitude<1e-16f)continue;
                    var bounds=new Bounds(a,Vector3.zero);bounds.Encapsulate(b);bounds.Encapsulate(c);
                    triangles.Add(new P5SupportTriangle{A=a,B=b,C=c,Bounds=bounds});
                }
            }
            if(triangles.Count==0)return false;
            var data=triangles.ToArray();surface=new P5RifleSupport{Visual=target.PoseRenderer.transform,
                ContactTriangles=data,ContactIndex=new P5SurfaceIndex(data)};return true;
        }finally{UnityEngine.Object.Destroy(mesh);}
    }
    private bool TryP5PhysicalHandGarmentRemoval(PhysicalHandGrabState hand,PhysicalHandGrabState other,
        Transform anchor,MotionButtonState grip)
    {
        var entry=hand.Right?_p5HandGarmentRemovalRight:_p5HandGarmentRemovalLeft;
        try{
            var player=GameManager.GetPlayerManagerComponent();
            if(!P5ClothingReady(player)||!_leftControllerTracked||!_rightControllerTracked
                ||HandOwnsItem(hand)||HandOwnsItem(other)||anchor==null
                ||(hand.Right?_leftGripButton:_rightGripButton).Held){entry.Cancel();return false;}
            if(!grip.Held){entry.Cancel();entry.Latched=false;return false;}
            if(entry.Latched)return false;
            if(grip.PressedThisFrame){
                // Native mechanisms, ammo and body slots already had priority.
                // A world-Gear contact also retains P3's ordinary pickup intent.
                if(hand.HoveredItem!=null||hand.TouchingItemId!=0)return false;
                var gear=P5VisibleWornHandGarment();
                var target=_motionHandVisuals.FirstOrDefault(v=>v.Right!=hand.Right&&v.HandObject?.activeInHierarchy==true);
                if(gear==null||target==null||!target.HasNativePalmFrame||target.IsBareHand)return false;
                var wrist=target.PoseRenderer.transform.TransformPoint(target.NativePalmWrist);
                if(Vector3.Distance(anchor.position,wrist)>target.NativePalmLength*2f)return false;
                if(!TryBuildP5HandGarmentRemovalSurface(target,out var surface))return false;
                entry.Gear=gear;entry.Target=target;entry.Surface=surface;
                entry.Until=Time.unscaledTime+PhysicalGrabIntentBufferSeconds;entry.NextAttempt=0;
                entry.PlayerId=SafeInstanceId(player);entry.Origin=_trackingOriginPosition;entry.OriginRotation=_trackingOriginRotation;
            }
            if(entry.Gear==null)return false;
            entry.Frame=Time.frameCount;
            if(entry.PlayerId!=SafeInstanceId(player)||entry.Target?.HandObject?.activeInHierarchy!=true
                ||P5VisibleWornHandGarment()!=entry.Gear||Vector3.Distance(entry.Origin,_trackingOriginPosition)>.01f
                ||Quaternion.Angle(entry.OriginRotation,_trackingOriginRotation)>1f){entry.Cancel();return false;}
            if(!entry.Active){
                if(Time.unscaledTime>entry.Until){entry.Cancel();return false;}
                if(Time.unscaledTime<entry.NextAttempt)return false;entry.NextAttempt=Time.unscaledTime+.025f;
                if(!TryP5IndexedContact(hand,entry.Surface,out var point,PhysicalGrabSurfaceTolerance,
                    PhysicalGrabMinimumContactSamples,PhysicalGrabMinimumContactSpan))return false;
                entry.ControllerContact=anchor.InverseTransformPoint(point);
                entry.TargetContact=entry.Surface.Visual.InverseTransformPoint(point);
                entry.Since=Time.unscaledTime;entry.Active=true;hand.GripIntentUntil=0;hand.ContactGripItemId=0;
                PulseControllerHaptics(hand.Right,.12f,.025f);
                LoggerInstance.Msg($"P5-CLOTHING remove-contact gear={SafeInstanceId(entry.Gear)} right={hand.Right} nativeCuff=True");
            }
            var delta=anchor.TransformPoint(entry.ControllerContact)-entry.Surface.Visual.TransformPoint(entry.TargetContact);
            var direction=entry.Surface.Visual.TransformDirection(entry.Target.NativePalmAlong).normalized;
            float length=entry.Surface.Visual.TransformVector(entry.Target.NativePalmAlong*entry.Target.NativePalmLength).magnitude;
            float axial=Vector3.Dot(delta,direction);entry.Pull=axial;
            if(Time.unscaledTime-entry.Since<.12f||axial<length
                ||(delta-direction*axial).sqrMagnitude>length*length*.25f)return true;
            var garment=entry.Gear;entry.Cancel();entry.Latched=true;
            // Inspected2.60 ClothingItem.TakeOff->PlayerManager.TakeOffClothingItem
            // retains this exact native pair in inventory and owns all clothing,
            // sound-switch, protection and native hand-spawner consequences.
            garment.m_ClothingItem.TakeOff();
            bool removed=garment.m_InPlayerInventory&&!garment.m_ClothingItem.IsWearing();
            if(removed)PulseControllerHaptics(hand.Right,.35f,.06f);
            LoggerInstance.Msg($"P5-CLOTHING remove-result gear={SafeInstanceId(garment)} right={hand.Right} removed={removed} nativePair=True quantityWrites=False layerWrites=False");
            return true;
        }catch(Exception e){entry.Cancel();P5HandGarmentRemovalFault(e);return false;}
    }
    private void P5HandGarmentRemovalFault(Exception e)
    {
        ResetP5HandGarmentRemoval();if(_p5HandGarmentRemovalFaultLogged)return;_p5HandGarmentRemovalFaultLogged=true;
        LoggerInstance.Warning($"P5-CLOTHING physical removal unavailable; existing hands/pickup retained: {e.GetType().Name}:{e.Message}");
    }
}
