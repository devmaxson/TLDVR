using System;
using Il2Cpp;
using UnityEngine;
using Object=UnityEngine.Object;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // Render only the selected native Gear. Never instantiate its components,
    // enter native equip, write a slot, or simulate a second inventory owner.
    private PhysicalHandGrabState _defenseHand;
    private Transform _defenseView;
    private bool _encounterGearFault, _selectionRight=true;
    private int _choiceHandIndex=-1, _visibleChoices;
    private string _shownGear;
    private int _shownParts;
    private Vector3 _choiceExtent;
    private int _choiceRendered;

    private static Transform GearDisplay(GearItem gear,Transform parent,out Bounds bounds,out int count,string visibleMesh=null,Transform visibleRoot=null)
    {
        if(!TryGetGearLocalVisualBounds(gear,out bounds))throw new InvalidOperationException("No bounds for native item "+gear.name);
        if(visibleMesh!=null && TryGetActiveGearLocalVisualBounds(gear,out var visible))bounds=visible;
        var root=new GameObject("Encounter "+gear.name){hideFlags=HideFlags.DontSave};
        count=0;
        try
        {
            var t=root.transform;
            t.SetParent(parent,false);
            var original=gear.transform;
            foreach(var filter in gear.GetComponentsInChildren<MeshFilter>(true))
            {
                if(filter==null || filter.sharedMesh==null)continue;
                if(visibleRoot && filter.transform!=visibleRoot && !filter.transform.IsChildOf(visibleRoot))continue;
                var r=filter.GetComponent<MeshRenderer>();
                if(r==null || r.sharedMaterials.Length==0)continue;
                if(visibleMesh!=null && filter.sharedMesh.name!=visibleMesh)continue;
                var n=filter.sharedMesh.name.ToLowerInvariant();
                if(n.Contains("collision") || n.Contains("collider") || n.Contains("lod1") || n.Contains("lod2") || n.Contains("lod3"))continue;
                var piece=new GameObject(n){layer=MotionHandsLayer,hideFlags=HideFlags.DontSave};
                var dest=piece.transform;
                dest.SetParent(t,false);
                var src=filter.transform;
                dest.localPosition=original.InverseTransformPoint(src.position);
                dest.localRotation=Quaternion.Inverse(original.rotation)*src.rotation;
                var scale=src.lossyScale;
                var s=original.lossyScale;
                dest.localScale=new Vector3(scale.x/s.x,scale.y/s.y,scale.z/s.z);
                piece.AddComponent<MeshFilter>().sharedMesh=filter.sharedMesh;
                var draw=piece.AddComponent<MeshRenderer>();
                draw.sharedMaterials=r.sharedMaterials;
                draw.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                var block=new MaterialPropertyBlock();
                r.GetPropertyBlock(block);draw.SetPropertyBlock(block);
                count++;
            }
            if(count==0)throw new InvalidOperationException("No visible mesh for "+gear.name);
            return t;
        }catch{Object.Destroy(root);throw;}
    }

    // Sample the original firearm while it is still on the selection arc.
    // The sample is independent of hand side. Anatomical reflection happens
    // later in AlignP5AuthoredPrimaryGrip, never by scaling the model.
    private EncounterIcon samplingChoice;
    private PhysicalHandGrabState sampleHand;
    private bool StageSidearm(EncounterIcon node,GearItem gear)
    {
        var original=EncounterOriginal(gear);
        if(!original || _motionPlayerAnimation==null || _motionPlayerAnimation.m_ShoulderPropPoint==null)return false;
        var model=new GameObject("Encounter paired pose"){hideFlags=HideFlags.DontSave}.transform;
        node.Model=model;
        node.Gear=gear;node.Weapon=original;node.Parts=0;
        var cached=_p5AuthoredGunPoses.TryGetValue(true,out var previous);
        try{
            samplingChoice=node;
            sampleHand=new PhysicalHandGrabState(true){NativeEquippedItem=gear,NativeWeapon=original,
                NativeSourceProp=_motionPlayerAnimation.m_ShoulderPropPoint.transform,NativeWeaponTransform=model,NativeVisualBound=true};
            node.Gun=GetP5AuthoredGunPose(sampleHand);
            if(node.Gun==null || !TryGetP5PrecisionLocalBounds(model.gameObject,false,out var bounds)){
                node.ClearModel();return false;
            }
            node.Volume=bounds;
            var up=Vector3.Cross(node.Forward,node.Gun.MirrorNormal);
            model.SetParent(node.Root,false);
            node.Root.localRotation=Quaternion.identity;
            model.localRotation=Quaternion.Euler(-9,-68,-9)*Quaternion.Inverse(Quaternion.LookRotation(node.Forward,up));
            model.localPosition=-(model.localRotation*bounds.center);
            _choiceExtent=bounds.size;
            _choiceRendered+=node.Parts;
            return true;
        }finally{
            sampleHand=null;samplingChoice=null;
            if(cached)_p5AuthoredGunPoses[true]=previous;else _p5AuthoredGunPoses.Remove(true);
        }
    }

    private void SetChoiceModel(EncounterIcon node,GearItem gear)
    {
        if(node.Gear==gear && node.Model!=null)return;
        node.ClearModel();
        if(gear.m_GunItem?.m_GunType==GunType.Revolver && StageSidearm(node,gear))return;
        node.Gear=gear;
        node.Model=GearDisplay(gear,node.Root,out var bounds,out int parts);
        var scale=Abs(gear.transform.lossyScale);
        var size=Vector3.Scale(bounds.size,scale);
        var longAxis=size.x>size.z && size.x>size.y?Vector3.right:size.z>size.y?Vector3.forward:Vector3.up;
        var thin=size.x<size.z && size.x<size.y?Vector3.right:size.z<size.y?Vector3.forward:Vector3.up;
        if(Mathf.Abs(Vector3.Dot(longAxis,thin))>.9f)thin=longAxis==Vector3.up?Vector3.forward:Vector3.up;
        // A three-quarter view exposes the shape and keeps the widest face legible.
        var model=node.Model;
        model.localRotation=Quaternion.Euler(-6,12,0)*Quaternion.Inverse(Quaternion.LookRotation(thin,longAxis));
        model.localScale=scale;
        node.Volume=bounds;node.Parts=parts;
        model.localPosition=-(model.localRotation*Vector3.Scale(bounds.center,model.localScale));
        _choiceExtent=size;
        _choiceRendered+=parts;
    }

    // This state exists only while drawing the encounter. It is never
    // inserted into a gameplay slot, inventory, reload or input owner.
    private PhysicalHandGrabState EncounterHand(bool right)
        =>_defenseHand!=null && _defenseHand.Right==right && _defenseView!=null
            ? _defenseHand : right?_rightPhysicalGrab:_leftPhysicalGrab;

    private bool HasVisualGun(PhysicalHandGrabState hand)
        =>hand!=null && (((hand==_defenseHand || hand==sampleHand) && hand.NativeEquippedItem!=null && hand.NativeWeaponTransform!=null)
            || IsP5SupportedGunHand(hand));

    private FirstPersonWeapon EncounterOriginal(GearItem gear)
    {
        var root=GameManager.GetPlayerAnimationComponent()?.m_Animator?.transform;
        if(!root)return null;
        for(int i=0;root.parent!=null && root.name!="CHARACTER_FPSPlayer" && i<8;i++)root=root.parent;
        if(root.name!="CHARACTER_FPSPlayer")return null;
        var expected=gear.name switch {
            "GEAR_Revolver"=>"FPH_Revolver(Clone)",
            "GEAR_RevolverFancy"=>"FPH_RevolverFancy(Clone)",
            "GEAR_RevolverGreen"=>"FPH_RevolverGreen(Clone)",
            "GEAR_RevolverStubNosed"=>"FPH_RevolverStubNosed(Clone)",
            _=>null
        };
        foreach(var owner in root.GetComponentsInChildren<vp_FPSWeapon>(true))
        {
            if(owner.name!="Revolver")continue;
            var fp=owner.m_FirstPersonWeaponShoulder;
            if(fp!=null && fp.name==expected && fp.m_Renderable!=null && fp.m_Animator!=null)return fp;
        }
        return null;
    }

    // One static sample, shared in-memory materials, owned transforms only.
    private readonly System.Collections.Generic.List<Mesh> _encounterSamples=new();
    private void SampleEncounterModel(FirstPersonWeapon source,Transform frame,
        System.Collections.Generic.Dictionary<int,Transform> copies)
    {
        foreach(var skin in source.m_Renderable.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if(!skin.enabled || !skin.sharedMesh)continue;
            var t=copies[skin.transform.GetInstanceID()];
            var instance=t.gameObject.AddComponent<SkinnedMeshRenderer>();
            instance.sharedMesh=skin.sharedMesh;
            var bones=skin.bones;
            for(int i=0;i<bones.Length;i++)if(bones[i])bones[i]=copies[bones[i].GetInstanceID()];
            instance.bones=bones;
            if(skin.rootBone)instance.rootBone=copies[skin.rootBone.GetInstanceID()];
            var mesh=new Mesh {hideFlags=HideFlags.DontSave};
            (samplingChoice?.Samples??_encounterSamples).Add(mesh);
            instance.BakeMesh(mesh,false);
            instance.enabled=false;
            var node=new GameObject(skin.name){hideFlags=HideFlags.DontSave,layer=MotionHandsLayer};
            node.transform.SetParent(samplingChoice?.Model??_defenseView,false);
            node.transform.SetLocalPositionAndRotation(frame.InverseTransformPoint(t.position),Quaternion.Inverse(frame.rotation)*t.rotation);
            node.transform.localScale=t.lossyScale/frame.lossyScale.x;
            node.AddComponent<MeshFilter>().sharedMesh=mesh;
            var draw=node.AddComponent<MeshRenderer>();
            draw.sharedMaterials=skin.sharedMaterials;
            draw.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            if(samplingChoice!=null)samplingChoice.Parts++;else _shownParts++;
        }
        if((samplingChoice?.Parts??_shownParts)==0)throw new InvalidOperationException("No authored encounter model");
    }

    // Wrist, active sleeves and ordinary prop must all use the final hand
    // sample from this frame. Only temporary display meshes are updated.
    private readonly System.Collections.Generic.List<ContactSurface> _joinedParts=new();
    private SkinnedMeshRenderer _joinedSource;
    private MeshRenderer _joinedDraw;
    private bool _joinFault;
    private int _joinedCreated;
    private bool ShowingWolfArms => _sessionFocused && _fallOwner!=null && _fallWolf && _encounterAttached;

    private void LeaveJoinedDraw()
    {
        foreach(var part in _joinedParts)
        {
            part.Restore();
            if(part.Display)Object.Destroy(part.Display);
            if(part.Dynamic)Object.Destroy(part.Dynamic);
        }
        _joinedParts.Clear();_joinedSource=null;_joinedDraw=null;
    }

    private void AddJoinedPart(SkinnedMeshRenderer source)
    {
        if(!source || !source.enabled || source.forceRenderingOff || !source.sharedMesh)return;
        var part=new ContactSurface{Source=source,Skin=source};
        _joinedParts.Add(part);
        var node=part.Display=new GameObject("Encounter final wrist draw"){layer=source.gameObject.layer,hideFlags=HideFlags.DontSave};
        node.transform.SetParent(source.transform,false);
        var draw=part.Draw=node.AddComponent<MeshRenderer>();
        draw.enabled=false;
        draw.sharedMaterials=source.sharedMaterials;
        draw.shadowCastingMode=source.shadowCastingMode;
        draw.receiveShadows=source.receiveShadows;
        var block=new MaterialPropertyBlock();
        source.GetPropertyBlock(block);draw.SetPropertyBlock(block);
        part.Dynamic=new Mesh{name="Encounter display sample",hideFlags=HideFlags.DontSave,indexFormat=source.sharedMesh.indexFormat};
        part.Dynamic.MarkDynamic();
        node.AddComponent<MeshFilter>().sharedMesh=part.Dynamic;
    }

    private void DrawJoinedEncounter()
    {
        if(_joinFault)return;
        try
        {
            var body=trialFull && !trialFault && (ShowingWolfArms ||
                (_defenseHand!=null && _defenseView && _defenseView.gameObject.activeInHierarchy))
                ? trialRig?.EncounterRenderer : null;
            if(!body || body!=_joinedSource || !body.enabled || !body.gameObject.activeInHierarchy)
            {
                LeaveJoinedDraw();
                if(!body || !body.enabled || !body.gameObject.activeInHierarchy || body.forceRenderingOff)return;
                AddJoinedPart(body);
                if(_joinedParts.Count==0)return;
                _joinedDraw=_joinedParts[0].Draw;
                _joinedSource=body;
                _joinedCreated=Time.frameCount;
                foreach(var sleeve in trialRig.EncounterSleeves())AddJoinedPart(sleeve);
            }
            foreach(var part in _joinedParts)
            {
                var src=part.Skin;
                if(!src || !src.enabled || !src.gameObject.activeInHierarchy){part.Restore();continue;}
                src.BakeMesh(part.Dynamic,false);
                if(part.Dynamic.vertexCount!=src.sharedMesh.vertexCount)throw new InvalidOperationException("Incomplete wrist sample");
                // The camera needs the original draw during renderer creation.
                // Prepare at menu entry so the handoff itself is already warm.
                if(Time.frameCount<=_joinedCreated+1)continue;
                part.Draw.enabled=true;
                part.Hidden=true;
                src.forceRenderingOff=true;
            }
        }
        catch(Exception ex)
        {
            _joinFault=true;LeaveJoinedDraw();
            LoggerInstance.Warning("Encounter visual sample unavailable. "+ex.Message);
        }
    }

    private GearItem pickedChoice;
    private float pickedAt,settleChoice;
    private Vector3 pickupPoint;
    private Quaternion pickupDirection;
    private PhysicalHandGrabState ToolDefenseHand(GearItem gear,Transform anchor,bool right,Bounds volume){
        var item=new PhysicalHandGrabState(right){HeldItem=gear};
        if(!BindMeasuredGrip(item,gear,volume)){
            var profile=GripProfiles.Resolve(gear.name,IsDirectVrToolCandidate(gear));
            if(!TryCreateDirectToolGripPose(gear,anchor,right,profile,out var p,out var q))
                throw new InvalidOperationException("Encounter grip unavailable");
            item.PositionOffset=p;item.RotationOffset=q;
        }
        return item;
    }

    private void BeginPhysicalChoice(EncounterIcon node,Transform anchor){
        if(!node.Model || !anchor || (node.Gear.m_GunItem!=null && node.Gun==null))return;
        bool right=_selectionRight;
        var hand=node.Gun!=null ? new PhysicalHandGrabState(right){NativeEquippedItem=node.Gear,NativeWeapon=node.Weapon,
            NativeSourceProp=_motionPlayerAnimation.m_ShoulderPropPoint.transform,NativeWeaponTransform=node.Model,NativeVisualBound=true}
            :ToolDefenseHand(node.Gear,anchor,right,node.Volume);
        ReleaseEncounterGear();
        _defenseView=node.Model;
        _defenseView.SetParent(null,true);
        _defenseHand=hand;
        _contactBounds=node.Volume;
        _shownParts=node.Parts;
        _shownGear=node.Gear.name;
        if(node.Gun!=null){
            _p5AuthoredGunPoses[right]=node.Gun;
            _answerPoint=node.Muzzle;_contextForward=node.Forward;
            _encounterSamples.AddRange(node.Samples);node.Samples.Clear();
        }
        pickedChoice=node.Gear;
        pickedAt=Time.unscaledTime;
        settleChoice=0;
        var inverse=Quaternion.Inverse(anchor.rotation);
        pickupPoint=inverse*(_defenseView.position-anchor.position);
        pickupDirection=inverse*_defenseView.rotation;
        node.Model=null;node.Gear=null;node.Gun=null;node.Weapon=null;
        LoggerInstance.Msg($"VR choice transfer {_defenseView.GetInstanceID()} at={_defenseView.position} hand={anchor.position} tool={hand.UtilityGrip?.ItemCentre.ToString("F3")} volume={node.Volume.size.ToString("F3")}");
    }

    private void SeatDefense(Transform anchor,Vector3 point,Quaternion facing){
        if(pickedChoice && settleChoice<1f){
            settleChoice=Mathf.SmoothStep(0f,1f,(Time.unscaledTime-pickedAt)/.205f);
            var from=anchor.rotation*pickupDirection;
            var joint=Quaternion.Inverse(facing)*(anchor.position-point);
            var q=Quaternion.Slerp(from,facing,settleChoice);
            // Interpolate around the part held in the hand, not an arbitrary mesh origin.
            point=anchor.position+Vector3.Lerp(anchor.rotation*pickupPoint+from*joint,Vector3.zero,settleChoice)-q*joint;
            facing=q;
        }
        _defenseView.SetPositionAndRotation(point,facing);
    }

    private void ReleaseEncounterGear()
    {
        pickedChoice=null;settleChoice=1f;
        if(!ShowingWolfArms)LeaveJoinedDraw();
        if(_defenseView!=null)
        {
            _defenseView.gameObject.SetActive(false);
            Object.Destroy(_defenseView.gameObject);
        }
        foreach(var mesh in _encounterSamples)if(mesh!=null)Object.Destroy(mesh);
        _encounterSamples.Clear();
        if(_answerMask!=null)Object.Destroy(_answerMask);
        if(_answerMaterial!=null)Object.Destroy(_answerMaterial);
        _answerGlow=null;_answerMask=null;_answerMaterial=null;
        _gripSegmentValid=false;
        _shownGear=null;_shownParts=0;_gearUntil=0;_impactTime=-10f;
        _defenseView=null;_defenseHand=null;
    }

    private float _gearUntil, _impactTime=-10f;
    private Transform _answerGlow;
    private Material _answerMaterial;
    private Texture2D _answerMask;
    private Vector3 _answerPoint;
    private void ResponseVisual(float t)
    {
        if(t<0 || t>=.16f || _xrWorldCamera==null)
        {
            if(_answerGlow!=null)_answerGlow.gameObject.SetActive(false);
            return;
        }
        if(_answerGlow==null)
        {
            var obj=GameObject.CreatePrimitive(PrimitiveType.Quad);
            obj.name="Encounter feedback";
            obj.layer=MotionHandsLayer;
            _answerGlow=obj.transform;
            _answerGlow.SetParent(_defenseView,false);
            var col=obj.GetComponent<Collider>();
            if(col!=null){col.enabled=false;Object.Destroy(col);}
            _answerMask=new Texture2D(48,48,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
            var p=new Color[48*48];
            for(int y=0;y<48;y++)for(int x=0;x<48;x++)
            {
                var d=new Vector2(x-23.5f,y-23.5f)/23.5f;
                float r=d.magnitude;
                float shape=r*(1f+.24f*Mathf.Sin(7f*Mathf.Atan2(d.y,d.x)));
                p[48*y+x]=new Color(1f,Mathf.Lerp(1f,.48f,r*2),Mathf.Lerp(.91f,.08f,r*2),Mathf.Pow(1f-Mathf.Clamp01(shape),2));
            }
            _answerMask.SetPixels(p);_answerMask.Apply(false,true);
            // The feedback can be hidden behind the near animated surface.
            // Use the existing stereo UI pass below the native blackout.
            _answerMaterial=new Material(Shader.Find("UI/Default")){mainTexture=_answerMask,hideFlags=HideFlags.DontSave};
            SetMaterialAlwaysOnTop(_answerMaterial);
            _answerMaterial.renderQueue=3990;
            var renderer=obj.GetComponent<MeshRenderer>();
            renderer.sharedMaterial=_answerMaterial;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        _answerGlow.localPosition=_answerPoint;
        _answerGlow.rotation=_xrWorldCamera.transform.rotation;
        _answerGlow.localScale=Vector3.one*Mathf.Lerp(.17f,.065f,t/.16f);
        _answerMaterial.color=new Color(1,1,1,1-Mathf.SmoothStep(0f,1f,t/.16f));
    }
    private int _encounterAnswer;
    private bool _responseFault;
    private static void EncounterResponse()
    {
        var vr=Instance;
        if(vr==null || !vr._sessionStarted || !vr._fallWolf || vr._fallOwner==null)return;
        // The animation event can fall inside an original full fade.
        // Consume a pending cue only once. Never send another game input.
        vr._contextUntil=0;
        vr._encounterAnswer++;
        vr._gearUntil=Time.unscaledTime+.68f;
        vr.AcknowledgeEncounterInput();
    }

    private bool _acknowledged;
    private void AcknowledgeEncounterInput()
    {
        if(_acknowledged || _dazedHere)return;
        _acknowledged=true;
        _impactTime=Time.unscaledTime;
        try { PulseControllerHaptics(_selectionRight,.44f,.075f); }
        catch(Exception) { }
    }
    // A selected preview is never a second item. Keep the same inventory
    // instance across recovery if it survived native loss and wear. Use the normal native equip
    // path or the existing physical pocket transfer, never a cloned GearItem.
    private Vector3 _contextShift;
    private GearItem _returnItem;
    private bool _returnRight,_returnSent,_dazedHere,_observesDaze;
    private float _returnDeadline, _contextUntil;
    private int _returnFrame=-1;

#if !WINTERMUTE
    private static void ScatterAfterDaze(PlayerStruggle __instance,GearItem __state)
    {
        if(!__state || Instance==null || !Instance._dazedHere)return;
        try{
            var pm=GameManager.GetPlayerManagerComponent();
            var inventory=GameManager.GetInventoryComponent();
            var player=GameManager.GetPlayerTransform();
            if(!pm || !player || !inventory || !__instance.m_CanDropItems ||
               !__state.m_InPlayerInventory || !Instance.P5OwnsInventoryGear(__state) ||
               __state.m_CantDropItem || pm.m_ItemInHands==__state || !inventory.CanDropAndScatterItem(__state))return;
            var radius=Mathf.Clamp(1.38f,__instance.m_DazedDropItemsRadiusMin,__instance.m_DazedDropItemsRadiusMax);
            var side=Quaternion.Euler(0,Instance._fallYaw,0)*(Instance._returnRight?Vector3.right:Vector3.left);
            for(int i=0;i<6;i++){
                var spot=player.position+Quaternion.Euler(0,i*60,0)*side*radius;
                if(!Physics.Raycast(spot+Vector3.up*1.35f,Vector3.down,out var hit,2.4f,P5DecalMask,QueryTriggerInteraction.Ignore) ||
                   hit.normal.y<.64f || hit.collider.GetComponentInParent<GearItem>())continue;
                var gear=inventory.DropScatterItem(__state);
                if(gear && !gear.m_InPlayerInventory){
                    inventory.PositionAndRotateScatteredItem(gear,hit.point,hit.normal);
                    Instance.LoggerInstance.Msg($"VR daze released {gear.name} at {hit.point}");
                }
                break;
            }
        }catch(Exception e){Instance.LoggerInstance.Warning($"VR daze scatter {e.GetType().Name}");}
    }
#endif

    private static void NoticeDaze(PlayerStruggle __instance,out GearItem __state)
    {
        __state=null;var vr=Instance;
        if(vr!=null && vr._fallWolf && vr._fallOwner==__instance)
        {
            vr._dazedHere=true;
            // Do not substitute lost gear by name, even if a spare is owned.
            var selected=vr._returnItem;
            if(selected && selected.m_InPlayerInventory && selected==__instance.m_WeaponUsed)__state=selected;
            vr.ClearReturnItem();
        }
    }

    private void ClearReturnItem()
    {
        _returnItem=null;_returnSent=false;_returnDeadline=0;_contextUntil=0;
    }

    private PhysicalHandGrabState ReturnOwner(GearItem equipped)
    {
        if(_returnItem==null || _returnItem!=equipped || !equipped.m_InPlayerInventory)return null;
        var hand=_returnRight?_rightPhysicalGrab:_leftPhysicalGrab;
        return HandOwnsItem(hand)?null:hand;
    }

    private GearItem CarryPastEncounter()
    {
        if(!TryGetLiveGearItem(_returnItem,out var item) || !item.m_InPlayerInventory ||
            !_sessionFocused || _menuWasOpen || _inspectModeActive ||
            !(_returnRight?_rightControllerTracked:_leftControllerTracked))
        { ClearReturnItem();return null; }
        var hand=_returnRight?_rightPhysicalGrab:_leftPhysicalGrab;
        var pm=GameManager.GetPlayerManagerComponent();
        if(pm==null || HandOwnsItem(hand) || _p5SlotPendingHand!=null ||
           (pm.m_ItemInHands!=null && pm.m_ItemInHands!=item))
        { ClearReturnItem();return null; }
        if(_dazedHere && (!P5OwnsInventoryGear(item) || item.IsWornOut()))
        { ClearReturnItem();return null; }
        if(_fallOwner!=null && _fallOwner.IsControllingCamera())return item;
        if(_dazedHere && pm.GetControlMode()==PlayerControlMode.Struggle)return item;
        if(_returnDeadline==0)_returnDeadline=Time.unscaledTime+1.65f;
        if(Time.unscaledTime>_returnDeadline){ClearReturnItem();return null;}
        if(pm.m_ItemInHands==item || _returnSent || _returnFrame==Time.frameCount)return item;
        _returnFrame=Time.frameCount;
        if(pm.GetControlMode()!=PlayerControlMode.Normal || pm.IsActionInProgress || !pm.IsReadyToEquip())return item;
        if(!P5OwnsInventoryGear(item) || IsGearOwnedByEitherVrHand(item) || item.IsWornOut())
        { ClearReturnItem();return null; }
        if(!pm.ItemCanEquipInHands(item))
        {
            // Forearm tools have no native equipped state. The original picker
            // grip has already been released. Arm normal release on re-grip.
            var anchor=hand.Right?_rightControllerAnchor:_leftControllerAnchor;
            ClearReturnItem();
            if(item.m_CantDropItem || anchor==null || !IsDirectVrToolCandidate(item))return null;
            var world=item.Drop(1,playSound:false,stickToFeet:false,force:false);
            if(!TryGetLiveGearItem(world,out var live) || live.m_InPlayerInventory)return null;
            try
            {
#if !WINTERMUTE
                live.InitializeInteraction();
#endif
                live.transform.position=anchor.position;
                BeginPhysicalGrab(hand,anchor,live,suppressItemInfoPresentation:true);
                if(hand.HeldItem==live)
                {
                    hand.WaitForRecoveryGrip=!(hand.Right?_rightGripButton:_leftGripButton).Held;hand.GripIntentUntil=0;
                    LoggerInstance.Msg($"Encounter physical handover item={live.name}, right={hand.Right} tool={hand.UtilityGrip?.ItemCentre.ToString("F3")}");
                }
            }
            finally
            {
                if(hand.HeldItem!=live && live && !live.m_InPlayerInventory && live.gameObject.activeInHierarchy)
                    pm.ProcessPickupItemInteraction(live,forceEquip:false,forceEquipImmediate:true,skipAudio:true);
            }
            return null;
        }
        _returnSent=true;
        pm.EquipItem(item,false);
        LoggerInstance.Msg("Encounter returned selected inventory item via normal equip, right="+_returnRight);
        return item;
    }

    private void UpdateEncounterGear()
    {
        if(_encounterGearFault)return;
        try
        {
            var fight=_fallOwner;
            var gear=_encounterAttached && fight!=null && fight.InStruggleWIthWolf() && !_choiceShown
                && (_p5SpatialNativeHud?.m_StruggleWidget?.activeInHierarchy==true ||
                    (fight.m_PartnerBaseAi?.m_CurrentMode==AiMode.Struggle &&
                        _defenseHand?.NativeEquippedItem!=null && fight.m_WeaponUsed==_defenseHand.NativeEquippedItem))
                ? fight.m_WeaponUsed : null;
            if(_dazedHere && gear!=null && (gear!=_returnItem || !gear.m_InPlayerInventory))gear=null;
            if(gear!=null && !_dazedHere)
            {
                _gearUntil=Time.unscaledTime+.44f;
                if(_observesDaze && _returnItem==null && _sessionFocused && gear.m_InPlayerInventory &&
                    !HandOwnsItem(_selectionRight?_rightPhysicalGrab:_leftPhysicalGrab))
                { _returnItem=gear;_returnRight=_selectionRight; }
            }
            // Do not lose the display between click and the native struggle callback.
            // These provisional frames never create inventory or grant a strike.
            if(gear==null && pickedChoice && !_dazedHere && fight && _fallWolf &&
               Time.unscaledTime-pickedAt<1.6f && (_choiceShown || _encounterAttached))
                gear=pickedChoice;
            if(gear==null && _returnItem!=null)gear=CarryPastEncounter();
            if(gear==null && !_dazedHere && _fallOwner!=null && _fallWolf && Time.unscaledTime<_gearUntil)
                gear=_defenseHand?.NativeEquippedItem;
            if(gear==null || !_sessionFocused)
            {
                if(_defenseHand!=null)ReleaseEncounterGear();
                return;
            }
            bool right=_selectionRight;
            var anchor=right?_rightControllerAnchor:_leftControllerAnchor;
            if(anchor==null || !(right?_rightControllerTracked:_leftControllerTracked))
            {ReleaseEncounterGear();return;}
            var profile=GripProfiles.Resolve(gear.name,IsDirectVrToolCandidate(gear));
            if(gear.m_GunItem?.m_GunType==GunType.Revolver)
            {
                if(_defenseView==null || _defenseHand?.NativeEquippedItem!=gear || _defenseHand.Right!=right)
                {
                    ReleaseEncounterGear();
                    var original=EncounterOriginal(gear);
                    if(original==null)throw new InvalidOperationException("Native encounter pose source unavailable");
                    _defenseView=new GameObject("Encounter paired pose"){hideFlags=HideFlags.DontSave}.transform;
                    _defenseView.gameObject.SetActive(false);
                    _defenseHand=new PhysicalHandGrabState(right){NativeEquippedItem=gear,NativeWeapon=original,
                        NativeSourceProp=_motionPlayerAnimation.m_ShoulderPropPoint.transform,NativeWeaponTransform=_defenseView,NativeVisualBound=true};
                    if(GetP5AuthoredGunPose(_defenseHand)==null)throw new InvalidOperationException("No authored pose sample");
                    if(TryGetGearLocalVisualBounds(gear,out var outer) &&
                        TryGetP5PrecisionLocalBounds(_defenseView.gameObject,false,out var paired))
                        LoggerInstance.Msg($"Encounter presentation world={Vector3.Scale(outer.size,Abs(gear.transform.lossyScale))} animation={paired.size}");
                    _shownGear=gear.name;
                }
                var basis=anchor.rotation*ItemGripRotationOffset*GetNativeWeaponGripCorrection(gear,right,default)
                    *profile.GripCalibrationRotation(right,0f);
                var pose=GetGripCalibrationPose(gear,right,false);
                if(pose!=null)basis*=Quaternion.Euler(pose.Euler);
                // The native panel closes as it accepts the input. Preserve
                // the later callback for ownership, arm release and outcome.
                if(!_acknowledged && Time.unscaledTime<_contextUntil && fight!=null &&
                    fight.InStruggleWIthWolf() && fight.m_WeaponUsed==gear &&
                    _p5SpatialNativeHud?.m_StruggleRevolverWidget?.activeInHierarchy==false &&
                    _p5SpatialNativeHud.m_StruggleWidget?.activeInHierarchy==false)
                    AcknowledgeEncounterInput();
                float elapsed=Time.unscaledTime-_impactTime;
                if(elapsed>=0 && elapsed<.34f)
                    basis=anchor.rotation*Quaternion.Euler(-14f*Mathf.SmoothStep(1,0,elapsed/.34f),0,0)*Quaternion.Inverse(anchor.rotation)*basis;
                var seat=anchor.position;
                if(!AlignP5AuthoredPrimaryGrip(_defenseHand,basis,ref seat))
                {
                    _defenseView.gameObject.SetActive(false);
                    return;
                }
                if(pose!=null)seat+=anchor.rotation*pose.Position;
                SeatDefense(anchor,seat,basis);
                _defenseView.gameObject.SetActive(true);
                if(_impactTime>0 && !_responseFault)
                {
                    try { ResponseVisual(elapsed); }
                    catch(Exception error)
                    {
                        _responseFault=true;
                        if(_answerGlow!=null)_answerGlow.gameObject.SetActive(false);
                        LoggerInstance.Warning("Encounter visual feedback disabled. "+error.Message);
                    }
                }
                return;
            }
            if(_defenseHand?.HeldItem!=gear || _defenseView==null || _defenseHand.Right!=right)
            {
                ReleaseEncounterGear();
                _defenseView=GearDisplay(gear,null,out var bounds,out _shownParts);
                _defenseView.localScale=gear.transform.lossyScale;
                _contactBounds=bounds;
                _shownGear=gear.name;
                _defenseHand=ToolDefenseHand(gear,anchor,right,bounds);
            }
            var hand=_defenseHand;
            var position=anchor.position+anchor.rotation*hand.PositionOffset;
            var rotation=anchor.rotation*hand.RotationOffset;
            AlignUtilityGrip(hand,anchor,ref position,ref rotation);
            if(hand.UtilityGrip?.ExactToolHandle!=true)
            {
                position+=anchor.rotation*profile.GripCalibrationPosition(right,0f);
                rotation*=profile.GripCalibrationRotation(right,0f);
            }
            var cal=GetGripCalibrationPose(gear,right,false);
            if(cal!=null){position+=anchor.rotation*cal.Position;rotation*=Quaternion.Euler(cal.Euler);}
            SeatDefense(anchor,position,rotation);
            CacheContactSegment(anchor);
        }
        catch(Exception ex)
        {
            ClearReturnItem();ReleaseEncounterGear();_encounterGearFault=true;
            LoggerInstance.Warning("Encounter hand visual unavailable. "+ex.Message);
        }
    }
}
