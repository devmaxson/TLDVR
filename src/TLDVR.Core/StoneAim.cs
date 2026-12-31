using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private bool HoldsSeatedStone(PhysicalHandGrabState hand) =>
        hand!=null && hand.NativeVisualBound && !hand.NativeReleasePending &&
        IsP3StoneGear(hand.NativeEquippedItem) && GetGripCalibrationPose(hand.NativeEquippedItem,hand.Right,false)==null;

    private static void FitStoneFingers(MotionHandVisual v,P5ArticulatedHandSkin skin,float blend){
        if(!v.HasNativePalmFrame || !v.IsBareHand || v.NativeJoinedFingers)return;
        if(skin.StoneThumb==null){
            string side=v.Right?"Right":"Left";
            Transform Link(string name){
                int i=Array.FindIndex(skin.SourceNodes,n=>n.Name==name);
                return i<0?null:skin.Nodes[i];
            }
            skin.StoneThumb=new[]{Link(side+"ThumbCarpal"),Link(side+"_HandThumb2"),Link(v.Right?"Right_HandThumb3":"Lef_tHandThumb3"),Link(side+"_HandThumb4")};
        }
        var c=skin.StoneThumb[0];var mid=skin.StoneThumb[1];var end=skin.StoneThumb[2];
        if(!c || !mid || !end)return;
        var root=v.HandObject.transform;
        var wrist=v.NativePalmWrist;
        var x=v.NativePalmAcross;var y=v.NativePalmAlong;var z=v.NativePalmNormal;
        var target=root.TransformPoint(wrist+x*.045f+y*(v.Right?.043f:.047f)+z*.087f);
        var pivot=c.position;
        var turn=Quaternion.FromToRotation(end.position-pivot,target-pivot);
        c.rotation=Quaternion.RotateTowards(Quaternion.identity,turn,34f)*c.rotation;
        var p=mid.position;
        var adjust=Quaternion.FromToRotation(end.position-p,target-p);
        mid.rotation=Quaternion.RotateTowards(Quaternion.identity,adjust,24f)*mid.rotation;
        var tip=skin.StoneThumb[3];
        if(!tip)return;
        var distal=root.TransformPoint(wrist+x*(.020f-.004f*blend)+y*(v.Right?.060f:.067f)+z*.113f);
        var bend=Quaternion.FromToRotation(tip.position-end.position,distal-end.position);
        end.rotation=Quaternion.RotateTowards(Quaternion.identity,bend,39f)*end.rotation;
    }

    private const string StoneAimClip="FPH_Stone_Aim";
    private PhysicalHandGrabState stoneOwner;
    private StoneGesture stoneGesture;
    private Vector3 sight;
    private int stoneIdentity;
    private float stoneBlend, throwProtectedUntil;
    private bool stoneAiming;

    private bool StoneWindup(PhysicalHandGrabState hand) =>
        stoneIdentity!=0 && hand!=null && hand.NativeEquippedItem && hand.NativeEquippedItem.GetInstanceID()==stoneIdentity &&
        (stoneAiming || Time.realtimeSinceStartup<throwProtectedUntil);


    private bool StonePoseOwner(PhysicalHandGrabState hand) =>
        hand!=null && hand==stoneOwner && hand.NativeVisualBound && !hand.NativeReleasePending &&
        hand.NativeEquippedItem && hand.NativeEquippedItem.GetInstanceID()==stoneIdentity &&
        hand.NativeWeaponTransform && !HandOwnsItem(EncounterHand(!hand.Right));

    private void TrackStoneAim()
    {
        if(stoneIdentity==0 && _rightPhysicalGrab.NativeEquippedItem==null && _leftPhysicalGrab.NativeEquippedItem==null)return;
        stoneOwner=null;
        if(!SharedTrackedGameplay() || !_xrWorldCamera || !_rightControllerTracked || !_leftControllerTracked ||
            !_rightControllerAnchor || !_leftControllerAnchor || HasEncounterControl || _titleActive ||
            _p5LoadingPresentationActive || _handRadialSide!=0){ResetStoneAim();return;}
        var hand=IsP3StoneGear(_rightPhysicalGrab.NativeEquippedItem)?_rightPhysicalGrab:_leftPhysicalGrab;
        var item=hand.NativeEquippedItem;
        if(!IsP3StoneGear(item) || !hand.NativeVisualBound || !hand.NativeWeaponTransform ||
            hand.NativeReleasePending || !hand.NativeGripLatched || HandOwnsItem(EncounterHand(!hand.Right)) ||
            (hand.Right?_leftGripButton:_rightGripButton).Held || GetGripCalibrationPose(item,hand.Right,false)!=null ||
            GameManager.GetPlayerManagerComponent()?.m_ItemInHands!=item){
            ResetStoneAim();return;
        }
        int id=item.GetInstanceID();
        if(id!=stoneIdentity){ResetStoneAim();stoneIdentity=id;}
        var eye=_xrWorldCamera.transform;
        var grip=hand.Right?_leftControllerAnchor:_rightControllerAnchor;
        var offset=grip.position-eye.position;
        var ahead=Vector3.ProjectOnPlane(eye.forward,Vector3.up).normalized;
        stoneAiming=stoneGesture.Advance(hand.Right,Vector3.Dot(offset,ahead),offset.y,
            Vector3.Dot(offset,eye.right),Vector3.Dot(offset.normalized,eye.forward),Time.realtimeSinceStartup);
        stoneBlend=Mathf.MoveTowards(stoneBlend,stoneAiming?1f:0f,Mathf.Min(.04f,Time.unscaledDeltaTime)/.16f);
        if(stoneAiming){
            throwProtectedUntil=Time.realtimeSinceStartup+.27f;
            sight=(offset+Vector3.up*.055f).normalized;
        }
        if(stoneBlend>0 || stoneAiming)stoneOwner=hand;
    }
    private void ResetStoneAim(){stoneOwner=null;stoneIdentity=0;stoneAiming=false;stoneBlend=throwProtectedUntil=0;stoneGesture=default;sight=default;}

    // The FPH model is 70% of the world mesh. Its normalization belongs to
    // the prop alone. Use the actual palm frame for either side, keeping the
    // long axis between wrist and knuckles and the same face outward.
    private bool SeatStone(PhysicalHandGrabState hand,ref Quaternion rotation,ref Vector3 position)
    {
        if(!hand.HasNativeDetachedLocalBounds || !hand.NativeWeaponTransform ||
            GetGripCalibrationPose(hand.NativeEquippedItem,hand.Right,false)!=null)return false;
        var palm=_motionHandVisuals.FirstOrDefault(v=>v.Right==hand.Right && v.HasNativePalmFrame && v.HasNativeWrist && v.HandObject);
        if(palm?.SkinSource==null)return false;
        var solid=hand.NativeDetachedLocalBounds;
        var scale=hand.NativeWeaponTransform.lossyScale;
        var size=Vector3.Scale(solid.size,Abs(scale));
        if(size.x<.108f || size.x>.121f || size.y<.078f || size.y>.089f || size.z<.073f || size.z>.084f)return false;
        var tr=palm.HandObject.transform;
        var along=palm.NativePalmAlong;
        var across=palm.NativePalmAcross;
        var normal=palm.NativePalmNormal;
        // A single rigid placement per palm, fitted jointly to the idle
        // and drawn hand surfaces. Only the fingers change during a draw.
        float length=palm.NativePalmLength;
        var centre=palm.NativePalmWrist +
            (hand.Right ? (along*.786f-across*.025f)*length+normal*.06245f
                        : (along*.908f-across*.051f)*length+normal*.0642f);
        var face=hand.Right ? across*.6358f-along*.7384f+normal*.2248f
                            : across*.148f+along*.9365f-normal*.3178f;
        var up=hand.Right ? across*.5853f+along*.2714f-normal*.7641f
                          : across*.7768f-along*.309f-normal*.5488f;
        // Roll the right thumb edge further toward the index. Keep the approved left seat.
        rotation=tr.rotation*Quaternion.AngleAxis(hand.Right?77f:84f,Vector3.Cross(along,across))*Quaternion.LookRotation(face,up);
        position=tr.TransformPoint(centre)-rotation*Vector3.Scale(solid.center,scale);
        return true;
    }
}
