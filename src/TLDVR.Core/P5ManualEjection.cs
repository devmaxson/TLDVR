using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private bool _p5EjectionReady;
    private int _p5EjectPort;
    private void EnsureP5ManualEjection(P5ManualReload s)
    {
        if(s.Type!=GunType.Revolver||s.ExtractorAttempted)return;
        s.ExtractorAttempted=true;
#if !WINTERMUTE
        _p5EjectionReady=s.Gear.m_GunItem.m_CasingData?.PrefabReference!=null;
#else
        _p5EjectionReady=s.Gear.m_GunItem.m_CasingPrefab!=null;
#endif
        var part=s.Root.GetComponentsInChildren<MeshFilter>(true).SingleOrDefault(f=>RevolverParts.Extractor(f.name,RevolverParts.Variant(s.Gear.name)));
        if(part?.sharedMesh?.isReadable!=true||s.Chambers?.Length!=6)return;
        var vertices=part.sharedMesh.vertices;var indices=part.sharedMesh.triangles;var triangles=new List<P5SupportTriangle>();
        for(int i=0;i+2<indices.Length;i+=3){
            var a=vertices[indices[i]];var b=vertices[indices[i+1]];var c=vertices[indices[i+2]];var bounds=new Bounds(a,Vector3.zero);bounds.Encapsulate(b);bounds.Encapsulate(c);
            triangles.Add(new P5SupportTriangle{A=a,B=b,C=c,Bounds=bounds});
        }
        s.ExtractorPart=part.transform;s.ExtractorStroke=s.Chambers[0].CaseLength;
        if(s.ExtractorStroke<.008f||s.ExtractorStroke>.08f)return;
        s.ExtractorContact=new P5RifleSupport{Primary=s.Primary,Visual=part.transform,ContactTriangles=triangles.ToArray(),ContactIndex=new P5SurfaceIndex(triangles.ToArray())};
    }
    private static Vector3 P5ExtractorAxis(P5ManualReload s)
    {
        var source=s.Primary.NativeSourceProp;var emission=s.Primary.NativeWeapon.m_BulletEmissionPoint.transform;
        P5ManualPartPose(s,s.Amount,out _,out var q);
        return -(q*source.InverseTransformDirection(emission.forward)).normalized;
    }
    private bool TryP5Extractor(P5ManualReload s,PhysicalHandGrabState hand,Transform anchor,MotionButtonState trigger,MotionButtonState grip)
    {
        if(s.ExtractorHand==hand){
            if(!trigger.Held||!grip.Held){s.ExtractorHand=null;s.ExtractorAmount=0;return true;}
            var point=s.Root.InverseTransformPoint(anchor.TransformPoint(s.ExtractorControllerContact));
            s.ExtractorAmount=Mathf.Clamp01(Vector3.Dot(point-s.ExtractorStart,P5ExtractorAxis(s))/s.ExtractorStroke);
            if(s.ExtractorAmount>=.96f&&!s.ExtractionLatched){
                s.ExtractionLatched=true;EjectP5NativeCylinder(s);PulseControllerHaptics(hand.Right,.3f,.04f);
            }
            return true;
        }
        // Deliberate small-part engagement: Grip+Trigger for the extractor.
        // Trigger alone remains cylinder close/open, including overlapping hand reach.
        if(!grip.Held||!_p5EjectionReady||s.Type!=GunType.Revolver||s.Amount<.96f||!trigger.PressedThisFrame||HandOwnsItem(hand)||s.ExtractorContact==null)return false;
        if(!TryP5MechanismContact(hand,s.ExtractorContact,out var contact))return false;
        var visual=_motionHandVisuals.FirstOrDefault(v=>v.Right==hand.Right&&v.HandObject?.activeInHierarchy==true);
        if(visual==null)return false;
        s.ExtractorHand=hand;s.ExtractorHandRoot=visual.HandObject.transform;s.ExtractorStart=s.Root.InverseTransformPoint(contact);
        s.ExtractorControllerContact=anchor.InverseTransformPoint(contact);s.ExtractorPartContact=s.ExtractorPart.InverseTransformPoint(contact);
        s.ExtractorHandContact=s.ExtractorHandRoot.InverseTransformPoint(contact);s.ExtractorHandRotation=Quaternion.Inverse(s.ExtractorPart.rotation)*s.ExtractorHandRoot.rotation;
        s.ExtractorAmount=0;s.ExtractionLatched=false;
        YieldP5SupportForMechanism(s.Primary);
        hand.GripIntentUntil=0;PulseControllerHaptics(hand.Right,.12f,.02f);
        return true;
    }
    private void EjectP5NativeCylinder(P5ManualReload s)
    {
        var player=GameManager.GetPlayerManagerComponent();var inventory=GameManager.GetInventoryComponent();var gun=s.Gear.m_GunItem;
        if(player?.GetControlMode()!=PlayerControlMode.Normal||player.IsActionInProgress||player.m_ItemInHands!=s.Gear||s.Amount<.96f)return;
        int liveBefore=gun.NumRoundsInClip(),spentBefore=gun.NumSpentCasingsInClip(),stockBefore=inventory.GetAmmoAvailableForWeapon(s.Gear);
        var state=P5Mechanism(s.Gear);
        var spentPorts=Enumerable.Range(0,6).Where(i=>state.Chambers[i]==2).ToArray();var livePorts=state.Order.ToArray();
#if !WINTERMUTE
        if(gun.IsSwappingAmmo||!gun.TryGetSelectedAmmo(out var selected))return;
#else
        if(!gun.TryGetSelectedAmmo(out var selected) || !gun.m_CasingPrefab)return;
#endif
        _p5EjectPort=liveBefore;
        // Native26: the vanilla shell-discharge callback produced no observed
        // Revolver world Gear. Stop intercepting that family. Use the exact
        // native casing definition and real spent count, one native world
        // factory call per case; clear that count only after all are created.
        var cases=new List<GearItem>();
        try{
            for(int i=0;i<spentBefore;i++){
#if !WINTERMUTE
                var casing=player.InstantiateItemAtPlayersFeet(gun.m_CasingData.PrefabReference,1);
                if(casing==null||casing.m_InPlayerInventory||casing.GearItemData!=gun.m_CasingData)
#else
            var casing=player.InstantiateItemAtPlayersFeet(gun.m_CasingPrefab,1);
            if(!casing || casing.m_InPlayerInventory || casing.m_AmmoCasingItem?.m_AmmoForGunType!=gun.m_GunType)
#endif
                    throw new InvalidOperationException("Native spent-case world factory did not yield its own real case");
#if !WINTERMUTE
                cases.Add(casing);PlaceP5EjectedGear(s,casing,spentPorts[i]);casing.InitializeInteraction();
#else
                cases.Add(casing);PlaceP5EjectedGear(s,casing,spentPorts[i]);
#endif
            }
        }catch{
            foreach(var created in cases)if(created!=null&&!created.m_InPlayerInventory)UnityEngine.Object.Destroy(created.gameObject);
            throw;
        }
        if(spentBefore>0){gun.ClearSpentCasings();s.EjectedSpent+=spentBefore;gun.PlayCasingAudio(spentBefore);}
        _p5EjectPort=0;
        // Native25 proved RemoveNextFromClip is the shot transaction and adds
        // a spent casing. Match native inventory DoUnload instead: preserve all
        // real conditions, instantiate those payloads, then native EmptyClip.
        var unloaded=new List<GearItem>();
        for(int i=0;i<liveBefore;i++){
            int condition=gun.GetAmmoCondition(i);
#if !WINTERMUTE
            var owned=player.InstantiateItemInPlayerInventory(selected.PrefabReference,1,condition/100f,0);
#else
            var owned=player.InstantiateItemInPlayerInventoryWithCondition(selected,1,condition/100f,false);
#endif
            if(owned==null||inventory.GetAmmoAvailableForWeapon(s.Gear)!=stockBefore+i+1)throw new InvalidOperationException("Native live unload did not return one real payload");
            unloaded.Add(owned);
        }
        gun.EmptyClip();
        for(int i=0;i<unloaded.Count;i++){
            var owned=unloaded[i];s.EjectedLive++;
            var round=DropP5NativeOwnedSingleAmmo(owned);
            if(round==null||round.m_InPlayerInventory||round.m_StackableItem?.m_Units!=1)throw new InvalidOperationException("Native unload Drop failed; remaining real round stays in Backpack");
#if !WINTERMUTE
            round.InitializeInteraction();PlaceP5EjectedGear(s,round,livePorts[i]);
#else
            PlaceP5EjectedGear(s,round,livePorts[i]);
#endif
            if(inventory.GetAmmoAvailableForWeapon(s.Gear)!=stockBefore+unloaded.Count-i-1)throw new InvalidOperationException("Native live ejection changed spare stock");
        }
        if(liveBefore>0)gun.PlayCasingAudio(liveBefore);
        state.Chambers=new byte[6];state.Order.Clear();
        LoggerInstance.Msg($"P5-MANUAL cylinder-eject frame={Time.frameCount} live={liveBefore} spent={spentBefore} clip={gun.NumRoundsInClip()} stockBefore={stockBefore} stockAfter={inventory.GetAmmoAvailableForWeapon(s.Gear)} nativePayloadConditionsPreserved=True");
    }
    private void PlaceP5EjectedGear(P5ManualReload s,GearItem gear,int chamber=-1)
    {
        if(gear==null||gear.m_InPlayerInventory||IsGearOwnedByEitherVrHand(gear))return;
        int index=chamber>=0?chamber:Math.Min(_p5EjectPort++,s.Chambers.Length-1);
        P5ManualPartContactPose(s,s.Amount,out var p,out var q);
        var source=s.Primary.NativeSourceProp;var emission=s.Primary.NativeWeapon.m_BulletEmissionPoint.transform;
        var axis=source.InverseTransformDirection(emission.forward).normalized;
        var barrel=s.Root.TransformDirection(q*axis).normalized;
        var port=s.Root.TransformPoint(p+q*s.Chambers[index].RearBase+P5ExtractorAxis(s)*s.ExtractorStroke);
        var rotation=Quaternion.LookRotation(barrel,s.Root.up);
        if(TryGetGearLocalVisualBounds(gear,out var bounds))port-=barrel*(bounds.max.z*gear.transform.lossyScale.z);
        gear.EnablePhysics();gear.ToggleColliders(true);
        gear.transform.SetPositionAndRotation(port,rotation);
        var body=gear.GetComponent<Rigidbody>();
        if(body!=null){
            // Native InstantiateAtFeet leaves cases kinematic (native27).
            // Use the same real world-release state as qualified P3 Gear Drop;
            // gravity and collision now own movement, no synthetic trajectory.
            body.position=port;body.rotation=rotation;
            body.isKinematic=false;body.useGravity=true;body.detectCollisions=true;
            body.constraints=RigidbodyConstraints.None;
            body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;
            ApplyReleasedPhysicsProfile(gear,body);RegisterReleasedGearGuard(gear,body);body.WakeUp();
        }
        var positionText=port.ToString("F6");
        LoggerInstance.Msg($"P5-MANUAL native-ejected-gear frame={Time.frameCount} id={SafeInstanceId(gear)} casing={gear.m_AmmoCasingItem!=null} units={gear.m_StackableItem?.m_Units??1} port={positionText} nativeQuantityWrites=False");
    }
    private void UpdateP5ExtractorVisual(P5ManualReload s)
    {
        if(s.ExtractorPart==null)return;
        s.ExtractorPart.localPosition+=P5ExtractorAxis(s)*(s.ExtractorStroke*s.ExtractorAmount);
        if(s.ExtractorHandRoot==null||s.ExtractorHand==null||P5RetainTrackedNativeMechanicalHand(s.ExtractorHand))return;
        var rotation=s.ExtractorPart.rotation*s.ExtractorHandRotation;var point=s.ExtractorPart.TransformPoint(s.ExtractorPartContact);
        s.ExtractorHandRoot.SetPositionAndRotation(point-rotation*Vector3.Scale(s.ExtractorHandContact,s.ExtractorHandRoot.lossyScale),rotation);
    }
}
