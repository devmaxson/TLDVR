using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private readonly HashSet<PhysicalHandGrabState> _p5ManualTrackingRelease=new();
    private void ObserveP5ManualHandTracking(PhysicalHandGrabState hand,bool tracked,MotionButtonState grip)
    {
        if(tracked){
            // An inactive action reports released buttons during tracking loss.
            // Only a genuinely tracked neutral hand can rearm mechanical intent.
            if(_p5ManualTrackingRelease.Contains(hand)&&!grip.Held
                &&!(hand.Right?_rightTriggerHeld:_leftTriggerHeld))_p5ManualTrackingRelease.Remove(hand);
            return;
        }
        var s=_p5ManualReload;
        if(s==null)return;
        var part=s.Manipulator==hand;var extractor=s.ExtractorHand==hand;
        if(!part&&!extractor)return;
        _p5ManualTrackingRelease.Add(hand);
        if(part){s.Manipulator=null;s.ManipulatorUsesGrip=false;s.HandRoot=null;}
        // The extractor is a separate, spring-return owner. Losing its hand is
        // the same release as letting go; it must never eject native rounds.
        if(extractor){s.ExtractorHand=null;s.ExtractorHandRoot=null;s.ExtractorAmount=0;}
        // Preserve the actual part position and native ammunition/history. The
        // lost hand relinquishes its constraint, not the gun or its mechanism.
        try{LoggerInstance.Msg($"P5-MANUAL tracking-release hand={(hand.Right?"right":"left")} family={s.Type} amount={s.Amount:F3} partOwner={part} extractorOwner={extractor} trackedNeutralRequired=True");}
        catch{/* Optional event evidence must not stop the physical-hand update. */}
    }
    // Independent mechanical presentation, exact native ammo transactions.
    // Targets are decoded installed clips (HuntingRifle OpenBolt, Revolver
    // ReloadOpen, FlareGun Reload), not imported rigs or assumed magazines.
    private sealed class P5ManualReload
    {
        public PhysicalHandGrabState Primary,Manipulator;
        public bool ManipulatorUsesGrip;
        public bool NativeMechanicalPoseKnown,NativeMechanicalPoseClosing;
        public Transform Root,Part,HandRoot;
        public Transform[] MovingParts;
        public GearItem Gear;
        public P5RifleSupport Contact;
        public Vector3 Pivot,Travel,Socket,ControllerContact,PartContact,HandContact;
        public Quaternion OpenRotation,HandInPart;
        public GunType Type;
        public P5ChamberDisplay[] Chambers;
        public Renderer[] RifleRounds;
        public bool[] RifleRoundOriginalEnabled;
        public bool ChambersAttempted;
        public Transform[] CylinderParts;
        public Vector3 CylinderPivot,CylinderAxis,CylinderTarget;
        public Quaternion CylinderSpin=Quaternion.identity;
        public PhysicalHandGrabState ExtractorHand;
        public Transform ExtractorPart,ExtractorHandRoot;
        public P5RifleSupport ExtractorContact;
        public Vector3 ExtractorStart,ExtractorControllerContact,ExtractorPartContact,ExtractorHandContact;
        public Quaternion ExtractorHandRotation;
        public float ExtractorAmount,ExtractorStroke;
        public bool ExtractionLatched,ExtractorAttempted;
        public int EjectedLive,EjectedSpent;
        public float Amount;
        public bool CasingsExtracted,InsertLatched,OpenSoundPlayed,CloseSoundPlayed;
        public int LastInputFrame=-1,CommittedRounds;
        public GearItem LastInsertionRound;
        public Vector3 LastInsertionPoint;
        public int LastInsertionFrame=-1,InsertionTarget=-1;
        public float InsertionStartAxial;
    }
    private P5ManualReload _p5ManualReload;
    private bool _p5ManualReloadFault;
    private bool IsP5ManualActionOpen()=>P5RifleRequiresCycle()||_p5ManualReload?.Amount>.04f
        &&IsP5SupportedGunHand(_p5ManualReload.Primary)
        &&_p5ManualReload.Root==_p5ManualReload.Primary.NativeWeaponTransform;
    private void ClearP5ManualReload()
    {
        ClearP5ChamberPresentation(_p5ManualReload);
        if(_p5ManualReload?.MovingParts!=null)foreach(var t in _p5ManualReload.MovingParts)
            if(t!=null)t.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
        _p5ManualReload=null;
    }
    private void EnsureP5ManualReload(PhysicalHandGrabState primary)
    {
        if(!IsP5SupportedGunHand(primary))return;
        if(_p5ManualReload?.Primary==primary&&_p5ManualReload.Root==primary.NativeWeaponTransform)return;
        ClearP5ManualReload();
        var root=primary.NativeWeaponTransform;var source=primary.NativeSourceProp;var gun=primary.NativeEquippedItem.m_GunItem;
        var type=gun.m_GunType;
        bool variant = type == GunType.Revolver && RevolverParts.Variant(primary.NativeEquippedItem.name);
        var suffix=type==GunType.Rifle?"-mesh_bolt":"-mesh_Barrel";
        var filters=root.GetComponentsInChildren<MeshFilter>(true);
        var candidates=filters.Where(f=>f!=null && (type==GunType.Revolver
            ? RevolverParts.Cylinder(f.name,variant) : f.name.EndsWith(suffix,StringComparison.Ordinal))).ToArray();
        if(candidates.Length!=1||source==null||primary.NativeWeapon?.m_Renderable==null)return;
        PrepareP5MechanicalSpatialBank();
        var part=candidates[0];var mesh=part.sharedMesh;if(mesh==null||!mesh.isReadable||mesh.vertexCount>20000)return;
        var joints=new Dictionary<string,Transform>(StringComparer.Ordinal);
        foreach(var r in primary.NativeWeapon.m_Renderable.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            foreach(var b in r.bones)if(b!=null)joints[b.name]=b;
        var jointName=type==GunType.Rifle?"bolt":type==GunType.Revolver?"crane_joint":"FPH_FlareGun_Barrel";
        if(!joints.TryGetValue(jointName,out var joint)||joint.parent==null)return;
        var parentRotation=Quaternion.Inverse(source.rotation)*joint.parent.rotation;
        var nativeRotation=type==GunType.Rifle?new Quaternion(0,0,.537299633f,.843391418f)
            :type==GunType.Revolver?new Quaternion(0,0,.7071068287f,.7071068287f):Quaternion.Euler(58.94599914f,0,0);
        var travel=type==GunType.Rifle?new Vector3(0,0,-.120000005f)
            :type==GunType.FlareGun?new Vector3(0,.0008615367f,.000692606f):Vector3.zero;
        var delta=source.InverseTransformVector(joint.parent.TransformVector(travel));
        // The Rifle renderer bakes its native0.65 source scale into vertices.
        // Raw rig references remain unbaked:251 muzzle=(0,.143414,1.182293),
        // actual body cap=(0,.093063,.768612), matching source scale0.65.
        // Map authored translation into that exact Rifle presentation frame.
        if(type==GunType.Rifle){
            var nativeScale=source.lossyScale;
            if(nativeScale.x>0f&&Mathf.Abs(nativeScale.x-nativeScale.y)<.0001f&&Mathf.Abs(nativeScale.x-nativeScale.z)<.0001f)
                delta*=nativeScale.x;
        }
        var pivot=source.InverseTransformPoint(joint.position);
        if(type==GunType.Rifle){
            // HUMAN250/251 measured the rig origin64mm above the visible shaft.
            // The authored angle/travel stay native; use the actual bolt's
            // forward cylindrical section for its longitudinal centreline.
            var axis=(-delta).normalized;
            var right=Vector3.Cross(Vector3.up,axis).normalized;
            if(right.sqrMagnitude<.9f)return;
            var up=Vector3.Cross(axis,right).normalized;
            var vv=mesh.vertices;
            float low=vv.Min(v=>Vector3.Dot(v,axis)),high=vv.Max(v=>Vector3.Dot(v,axis));
            var shaft=vv.Where(v=>Vector3.Dot(v,axis)>(low+high)*.5f).ToArray();
            if(shaft.Length<8)return;
            var centre=right*((shaft.Min(v=>Vector3.Dot(v,right))+shaft.Max(v=>Vector3.Dot(v,right)))*.5f)
                +up*((shaft.Min(v=>Vector3.Dot(v,up))+shaft.Max(v=>Vector3.Dot(v,up)))*.5f)
                +axis*Vector3.Dot(pivot,axis);
            if((centre-pivot).sqrMagnitude>.04f)return;
            LoggerInstance.Msg($"P5-MANUAL Rifle actual-shaft pivot old={pivot.ToString("F7")} centre={centre.ToString("F7")} axis={axis.ToString("F7")} nativeTravel={delta.ToString("F7")}");
            pivot=centre;
        }
        var socket=pivot;
        if(type==GunType.Rifle){
            // The rig bolt origin is NOT the loading port. The actual authored
            // chamber cartridge sits in the exposed receiver when the bolt is
            // rearward. Its mesh centre is the native top-loading contact.
            var chamber=filters.SingleOrDefault(f=>f.name.EndsWith("-mesh_bullet_a",StringComparison.Ordinal));
            if(chamber?.sharedMesh?.isReadable==true)
                socket=root.InverseTransformPoint(chamber.transform.TransformPoint(chamber.sharedMesh.bounds.center));
        }
        var socketName=type==GunType.Revolver?"bullet1_joint":type==GunType.FlareGun?"FPH_FlareGun_ShellOffset":"";
        if(socketName.Length>0&&joints.TryGetValue(socketName,out var socketJoint))socket=source.InverseTransformPoint(socketJoint.position);
        var vertices=mesh.vertices;var indices=mesh.triangles;var triangles=new List<P5SupportTriangle>();
        float minimumHandleRadius=0f;
        var boltAxis=type==GunType.Rifle?(-delta).normalized:Vector3.forward;
        if(type==GunType.Rifle){
            // Actual803-vertex bolt includes the longitudinal shaft. Contact
            // near that axis has almost no rotational gesture lever and permits
            // ambiguous/abrupt closest-path solutions. Grip the real peripheral
            // authored handle, keeping the full shaft visible and attached.
            var radius=vertices.Max(v=>Vector3.ProjectOnPlane(v-pivot,boltAxis).magnitude);
            minimumHandleRadius=radius*.65f;
        }
        for(var i=0;i+2<indices.Length;i+=3){
            var a=vertices[indices[i]];var b=vertices[indices[i+1]];var c=vertices[indices[i+2]];
            if(type==GunType.Rifle&&(Vector3.ProjectOnPlane(a-pivot,boltAxis).magnitude<minimumHandleRadius
                ||Vector3.ProjectOnPlane(b-pivot,boltAxis).magnitude<minimumHandleRadius
                ||Vector3.ProjectOnPlane(c-pivot,boltAxis).magnitude<minimumHandleRadius))continue;
            var bounds=new Bounds(a,Vector3.zero);bounds.Encapsulate(b);bounds.Encapsulate(c);
            triangles.Add(new P5SupportTriangle{A=a,B=b,C=c,Bounds=bounds});
        }
        if(triangles.Count==0)return;
        bool Moves(string name)=>type==GunType.Rifle?name.EndsWith("-mesh_bolt",StringComparison.Ordinal)
            :type==GunType.FlareGun?name.EndsWith("-mesh_Barrel",StringComparison.Ordinal)||name.EndsWith("-mesh_Shell",StringComparison.Ordinal)
            :RevolverParts.Moving(name,variant);
        _p5ManualReload=new P5ManualReload{Primary=primary,Gear=primary.NativeEquippedItem,Root=root,Part=part.transform,Type=type,
            Pivot=pivot,Travel=delta,Socket=socket,OpenRotation=parentRotation*nativeRotation*Quaternion.Inverse(parentRotation),
            MovingParts=filters.Where(f=>f!=null&&Moves(f.name)).Select(f=>f.transform).ToArray(),
            Contact=new P5RifleSupport{Primary=primary,Visual=part.transform,ContactTriangles=triangles.ToArray(),ContactIndex=new P5SurfaceIndex(triangles.ToArray())}};
        if(type==GunType.Rifle){
            var original=_p5ManualReload.OpenRotation;original.ToAngleAxis(out var degrees,out var originalAxis);
            var shaftAxis=(-delta).normalized;
            _p5ManualReload.OpenRotation=Quaternion.AngleAxis(degrees*(Vector3.Dot(originalAxis,shaftAxis)<0?-1:1),shaftAxis);
        }
        P5Mechanism(primary.NativeEquippedItem);
        LoggerInstance.Msg($"P5-MANUAL generation frame={Time.frameCount} gear={SafeInstanceId(primary.NativeEquippedItem)} family={type} parts={_p5ManualReload.MovingParts.Length} nativeAmmoWrites=False");
    }
    private static void P5ManualPartPose(P5ManualReload s,float amount,out Vector3 position,out Quaternion rotation)
    {
        var lift=s.Type==GunType.Rifle?Mathf.Clamp01(amount/.4f):amount;
        var slide=s.Type==GunType.Rifle?Mathf.Clamp01((amount-.4f)/.6f):amount;
        rotation=Quaternion.Slerp(Quaternion.identity,s.OpenRotation,lift);
        position=s.Pivot+s.Travel*slide-rotation*s.Pivot;
    }
    private static float ClosestP5MechanicalAmount(P5ManualReload s,Vector3 requested)
    {
        float best=s.Amount,bestDistance=float.PositiveInfinity;
        float Evaluate(float f){
            P5ManualPartContactPose(s,f,out var p,out var q);
            var d=(p+q*s.PartContact-requested).sqrMagnitude;
            if(d<bestDistance){bestDistance=d;best=f;}return d;
        }
        void Segment(float low,float high){
            Evaluate(low);Evaluate(high);
            const float ratio=.61803398875f;
            float a=high-(high-low)*ratio,b=low+(high-low)*ratio;
            float da=Evaluate(a),db=Evaluate(b);
            for(int i=0;i<20;i++){
                if(da<db){high=b;b=a;db=da;a=high-(high-low)*ratio;da=Evaluate(a);}
                else{low=a;a=b;da=db;b=low+(high-low)*ratio;db=Evaluate(b);}
            }
        }
        // Same native lift/slide path and hard end stops, continuous closest
        // projection instead of visible1/64 notches. No tracking smoothing.
        if(s.Type==GunType.Rifle){
            // Lift must reach its real detent before rear travel. Reverse travel
            // must reach the forward stop before locking. Never jump branches.
            if(s.Amount<.399f)Segment(0,.4f);
            else if(s.Amount>.401f)Segment(.4f,1);
            else{Segment(0,.4f);Segment(.4f,1);}
        }else Segment(0,1);
        return best;
    }
    private void PlayP5MechanicalSound(P5ManualReload s,int action)
    {
        // Exact installed FPH clip OnAudioEvent strings, independently mapped to
        // real manual motion/transaction edges. No imported or generated audio.
        string sound=s.Type==GunType.Rifle
            ?action==0?"Play_FPH_HuntingRifle_Reload_OpenBolt":action==1?"Play_FPH_HuntingRifle_Reload_Single_CloseBolt":"Play_FPH_HuntingRifle_Reload_Single_Loop"
            :s.Type==GunType.Revolver
                ?action==0?"Play_FPH_Revolver_Reload_Open":action==1?"Play_FPH_Revolver_Reload_Close":"Play_RevolverLoadBullet"
                :action==0?"Play_FPH_FlareGun_Reload":action==2?"Play_FPH_FlareGun_Reload_Opened":null;
        if(sound==null||s.Root==null)return;
        var nativeEvent=P5MechanicalAudioEvent(sound);
        var id=GameAudioManager.Play3DSound(nativeEvent,s.Root.gameObject);
        LoggerInstance.Msg($"P5-MANUAL authored-audio family={s.Type} action={action} event={sound} nativeEvent={nativeEvent} playingId={id}");
    }
    private bool TryUpdateP5ManualReload(PhysicalHandGrabState hand,PhysicalHandGrabState other,Transform anchor,MotionButtonState grip)
    {
        try{
            var s=_p5ManualReload;
            if(s==null||hand==s.Primary||other!=s.Primary||s.LastInputFrame==Time.frameCount)return false;
            s.LastInputFrame=Time.frameCount;
            if(!IsP5SupportedGunHand(other)||s.Root!=other.NativeWeaponTransform||_menuWasOpen||_inspectModeActive||_calibrationHand!=null)
            {ClearP5ManualReload();return false;}
            if(_p5ManualTrackingRelease.Contains(hand))return false;
            var mechanism=P5SmallTriggerState(hand.Right);
            if(TryP5Extractor(s,hand,anchor,mechanism,hand.Right?_rightGripButton:_leftGripButton))return true;
            if(s.Manipulator==hand){
                var held=s.ManipulatorUsesGrip?grip.Held:mechanism.Held;
                if(!held){s.Manipulator=null;s.ManipulatorUsesGrip=false;return true;}
                var requested=s.Root.InverseTransformPoint(anchor.TransformPoint(s.ControllerContact));
                var amount=ClosestP5MechanicalAmount(s,requested);
                SetP5ManualAmount(s,amount,hand);
                return true;
            }
            if(hand.HeldItem!=null){
                TryInsertP5ManualRound(s,hand,grip);
                return false;
            }
            // A full-hand Rifle bolt grasp uses the normal Grip closing pose.
            // Latch the initiating input; pressing the other button afterwards
            // must not extend the hold beyond release of the chosen button.
            // Cylinder/barrel/extractor and cartridge input routes stay native
            // to their existing distinct contexts.
            var rifleGrip=s.Type==GunType.Rifle&&grip.PressedThisFrame;
            if((!mechanism.PressedThisFrame&&!rifleGrip)||HandOwnsItem(hand))return false;
            if(!TryP5MechanismContact(hand,s.Contact,out var contact))return false;
            var visual=_motionHandVisuals.FirstOrDefault(v=>v.Right==hand.Right&&v.HandObject?.activeInHierarchy==true);
            if(visual==null)return false;
            s.Manipulator=hand;s.ManipulatorUsesGrip=rifleGrip;s.HandRoot=visual.HandObject.transform;
            // Presentation metadata only. Actual ownership selects a source
            // action; the existing manual completion gates identify endpoints.
            // A retained grasp keeps that branch even when the hand reverses.
            {
                if(s.Amount<=.04f){s.NativeMechanicalPoseClosing=false;s.NativeMechanicalPoseKnown=true;}
                else if(s.Amount>=.96f){s.NativeMechanicalPoseClosing=true;s.NativeMechanicalPoseKnown=true;}
                // Intermediate regrabs retain their last acquired source branch.
            }
            s.ControllerContact=anchor.InverseTransformPoint(contact);
            s.PartContact=s.Part.InverseTransformPoint(contact);
            s.HandContact=s.HandRoot.InverseTransformPoint(contact);
            s.HandInPart=Quaternion.Inverse(s.Part.rotation)*s.HandRoot.rotation;
            YieldP5SupportForMechanism(other);
            hand.GripIntentUntil=0;
            LoggerInstance.Msg($"P5-MANUAL part-grab frame={Time.frameCount} hand={(hand.Right?"right":"left")} family={s.Type} amount={s.Amount:F3} input={(s.ManipulatorUsesGrip?"Grip":"Trigger")}");
            return true;
        }catch(Exception e){P5ManualFault(e);ClearP5ManualReload();return false;}
    }
    private void SetP5ManualAmount(P5ManualReload s,float amount,PhysicalHandGrabState hand)
    {
                if(!s.OpenSoundPlayed&&amount>.04f){s.OpenSoundPlayed=true;s.CloseSoundPlayed=false;PlayP5MechanicalSound(s,0);}
                if(!s.CloseSoundPlayed&&s.Amount>=.96f&&amount<.96f){s.CloseSoundPlayed=true;PlayP5MechanicalSound(s,1);}
                if(s.Amount<.96f&&amount>=.96f)PulseControllerHaptics(hand.Right,.18f,.035f);
                if(s.Amount>.04f&&amount<=.04f){
                    PulseControllerHaptics(hand.Right,.14f,.025f);s.OpenSoundPlayed=false;s.CasingsExtracted=false;
                    if(s.Type==GunType.Rifle){var state=P5Mechanism(s.Gear);if(state.RifleVisitedRear)state.RifleNeedsCycle=false;}
                }
                s.Amount=amount;
                if(amount>=.96f&&!s.CasingsExtracted){
                    var gun=s.Gear.m_GunItem;
                    if(s.Type==GunType.Rifle)CompleteP5RifleRearTravel(s);
                    else if((s.Type!=GunType.Revolver||!_p5EjectionReady||s.ExtractorContact==null)&&gun.NumSpentCasingsInClip()>0){gun.HandleShellDischarge();gun.ClearSpentCasings();}
                    s.CasingsExtracted=true;
                    LoggerInstance.Msg($"P5-MANUAL opened frame={Time.frameCount} family={s.Type} ammo={gun.NumRoundsInClip()}");
                }
    }
    private void TryInsertP5ManualRound(P5ManualReload s,PhysicalHandGrabState hand,MotionButtonState grip)
    {
        var ammo=hand.HeldItem;var gun=s.Gear.m_GunItem;
        if(s.Amount<.96f||!grip.Held||!IsP5SingleLiveAmmo(ammo)||ammo.m_InPlayerInventory
            ||ammo.m_AmmoItem.m_AmmoForGunType!=gun.m_GunType||gun.NumRoundsInClip()+gun.NumSpentCasingsInClip()>=gun.m_ClipSize
            ||!gun.TryGetSelectedAmmo(out var selected))return;
#if !WINTERMUTE
        var compatible=selected==ammo.GearItemData;
#else
        var compatible=selected==ammo.name;
#endif
        var shared=ammo.m_StackableItem?.m_ShareStackWithGear;
        if(!compatible&&shared!=null)foreach(var nativeStack in shared){
            var peer=nativeStack?.GetComponent<GearItem>();
#if !WINTERMUTE
            if(peer?.GearItemData==selected&&peer.m_AmmoItem?.m_AmmoForGunType==gun.m_GunType){compatible=true;break;}
#else
            if(peer && peer.name==selected && peer.m_AmmoItem?.m_AmmoForGunType==gun.m_GunType){compatible=true;break;}
#endif
        }
        if(!compatible)return;
        if(s.Type==GunType.Rifle){
            // The native single-round tip and the installed emission basis are
            // already measured by the cartridge/weapon adapters. Receiver-centre
            // proximity alone admitted an actually backward round into the clip.
            // Keep the existing loading point/path; reject incompatible direction
            // before ownership/quantity commit, so the same round can be turned.
            var source=s.Primary?.NativeSourceProp;
            var emission=s.Primary?.NativeWeapon?.m_BulletEmissionPoint?.transform;
            bool aligned=source!=null&&emission!=null
                &&TryP5PhysicalCartridgeForward(hand,ammo,out var tip)
                &&Vector3.Dot(tip,s.Root.TransformDirection(source.InverseTransformDirection(emission.forward)).normalized)>.5f;
            if(!aligned){s.InsertLatched=false;return;}
        }
        if(!TryGetGearLocalVisualBounds(ammo,out var bounds))return;
        P5ManualPartPose(s,s.Amount,out var p,out var q);
        var socket=s.Type==GunType.Rifle?s.Root.TransformPoint(s.Socket):s.Root.TransformPoint(p+q*s.Socket);
        var point=ammo.transform.TransformPoint(bounds.center);
        bool sameRound=s.LastInsertionRound==ammo&&s.LastInsertionFrame==Time.frameCount-1;
        var step=sameRound?point-s.LastInsertionPoint:Vector3.zero;
        if(!sameRound){s.InsertionTarget=-1;s.InsertLatched=false;}
        s.LastInsertionRound=ammo;s.LastInsertionPoint=point;s.LastInsertionFrame=Time.frameCount;
        int chamberIndex=-1;
        if(s.Type==GunType.Revolver&&s.Chambers?.Length==6){
            var state=P5Mechanism(s.Gear);float nearest=float.PositiveInfinity;
            for(int i=0;i<6;i++){
                var centre=s.Chambers[i].Live?.GetComponent<MeshFilter>()?.sharedMesh?.bounds.center;
                if(!centre.HasValue)continue;
                var candidate=s.Chambers[i].Live.transform.TransformPoint(centre.Value);
                var distance=(candidate-point).sqrMagnitude;
                if(distance<nearest){nearest=distance;socket=candidate;chamberIndex=i;}
            }
            // The nearest ACTUAL chamber decides. Never redirect a cartridge
            // from an occupied approached chamber to a convenient empty one.
            if(chamberIndex<0||state.Chambers[chamberIndex]!=0){s.InsertLatched=false;return;}
            if(!P5RevolverInsertionEntry(s,hand,ammo,chamberIndex,point,socket,step))return;
        }
        else if((point-socket).sqrMagnitude>.035f*.035f){s.InsertLatched=false;return;}
        if(s.InsertLatched)return;s.InsertLatched=true;
        var player=GameManager.GetPlayerManagerComponent();var inventory=GameManager.GetInventoryComponent();
        if(player?.GetControlMode()!=PlayerControlMode.Normal||player.IsActionInProgress||inventory==null)return;
        var before=gun.NumRoundsInClip();
        int condition=CommitP5PhysicalRoundToNativeGun(s,hand,ammo);
        s.CommittedRounds++;
        if(chamberIndex>=0){var state=P5Mechanism(s.Gear,false);state.Chambers[chamberIndex]=1;state.Order.Add(chamberIndex);}
        PlayP5MechanicalSound(s,2);
        LoggerInstance.Msg($"P5-MANUAL round-commit frame={Time.frameCount} family={s.Type} before={before} after={gun.NumRoundsInClip()} nativeCondition={condition} inventoryAmmo={inventory.GetAmmoAvailableForWeapon(s.Gear)} exactHeldRound=True");
    }
    private void UpdateP5ManualReloadVisuals()
    {
        var nativeAnimation=GameManager.GetPlayerAnimationComponent();
        var nativeGear=GameManager.GetPlayerManagerComponent()?.m_ItemInHands;
        if(nativeGear?.m_GunItem?.m_GunType==GunType.Rifle&&nativeAnimation?.IsReloading()==true
            &&_p5FirearmMechanisms.TryGetValue(nativeGear.m_GunItem.Pointer,out var fallback))
            fallback.RifleNativeReloadObserved=true;
        var primary=IsP5SupportedGunHand(_rightPhysicalGrab)?_rightPhysicalGrab:IsP5SupportedGunHand(_leftPhysicalGrab)?_leftPhysicalGrab:null;
        if(primary==null||_menuWasOpen||_inspectModeActive||GameManager.GetPlayerAnimationComponent()?.IsReloading()==true){ClearP5ManualReload();return;}
        EnsureP5ManualReload(primary);var s=_p5ManualReload;if(s==null)return;
        var mechanism=P5Mechanism(s.Gear);
#if STORY
        if(s.Type==GunType.Rifle&&mechanism.RifleNativeReloadObserved&&nativeAnimation?.IsAllowedToFire(true)==true){
#else
        if(s.Type==GunType.Rifle&&mechanism.RifleNativeReloadObserved&&nativeAnimation?.IsAllowedToFire(true,s.Type)==true){
#endif
            // A completed/legitimately cancelled authored native reload owns its
            // own closed-ready mechanism. Keep native Fire eligibility; never
            // leave a stale VR pending-cycle gate after handing control back.
            mechanism.RifleNativeReloadObserved=false;mechanism.RifleNeedsCycle=false;
            mechanism.RifleSpent=false;mechanism.RifleVisitedRear=false;
        }
        UpdateP5RevolverGestures(s);
        P5ManualPartPose(s,s.Amount,out var p,out var q);
        foreach(var t in s.MovingParts)if(t!=null)t.SetLocalPositionAndRotation(p,q);
        UpdateP5ChamberPresentation(s);
        UpdateP5CylinderIndex(s);
        EnsureP5ManualEjection(s);UpdateP5ExtractorVisual(s);
        if(s.Manipulator!=null&&s.HandRoot!=null&&!P5RetainTrackedNativeMechanicalHand(s.Manipulator)){
            var handRotation=s.Part.rotation*s.HandInPart;
            var point=s.Part.TransformPoint(s.PartContact);
            s.HandRoot.SetPositionAndRotation(point-handRotation*Vector3.Scale(s.HandContact,s.HandRoot.lossyScale),handRotation);
        }
    }
    private void P5ManualFault(Exception e)
    {
        if(_p5ManualReloadFault)return;_p5ManualReloadFault=true;
        LoggerInstance.Warning($"P5-MANUAL fail-open {e.GetType().Name}:{e.Message}");
    }
}
