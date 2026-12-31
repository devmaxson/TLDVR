using Il2Cpp;
using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Object=UnityEngine.Object;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // One real roll, one opposite arm, one permission to ask the game to
    // treat. The strip is a visual only. It never has inventory ownership.
    private BandageTurns wrap;
    private PhysicalHandGrabState rollHand;
    private GearItem rollSource;
    private Vector3 rollCentre;
    private float wrapDistance,wrapRadius;
    private int wrapFocus;
    private const int ClothSteps=108,LeadSteps=8,AcrossRoll=5;
    private GameObject stripRoot;
    private Mesh stripMesh;
    private Material stripMaterial;
    private Il2CppStructArray<Vector3> stripVertices;

    private Il2CppStructArray<Vector2> stripUv;
    private bool rollTexture;
    private MeshRenderer stripRenderer;
    private Transform spindle;
    private MeshRenderer wrappedSource;
    private Vector3 spoolRadius,spoolPivot;
    private float feedAngle,feedTurns,outerRadius;
    private Vector3 palmBias;

    private void StopFeed(){
        if(wrappedSource)wrappedSource.forceRenderingOff=false;
        if(spindle)FreePackObject(spindle.gameObject);
        spindle=null;wrappedSource=null;feedAngle=feedTurns=0;
    }
    private void StartFeed(){
        StopFeed();
        if(!rollSource || rollSource.name!="GEAR_HeavyBandage")return;
        foreach(var f in rollSource.GetComponentsInChildren<MeshFilter>(true)){
            if(!f || !f.sharedMesh || f.sharedMesh.name!="OBJ_BandageHeavyB" ||
               !f.gameObject.activeInHierarchy)continue;
            var original=f.GetComponent<MeshRenderer>();
            if(!original || !original.enabled || original.forceRenderingOff)continue;
            // Pure graphics. Keep the original root, collision and stack untouched.
            var proxy=new GameObject("TLDVR-Roll"){layer=f.gameObject.layer};
            spindle=proxy.transform;
            proxy.AddComponent<MeshFilter>().sharedMesh=f.sharedMesh;
            var view=proxy.AddComponent<MeshRenderer>();
            view.sharedMaterials=original.sharedMaterials;
            view.shadowCastingMode=original.shadowCastingMode;
            spoolRadius=f.transform.lossyScale;
            spoolPivot=f.sharedMesh.bounds.center;
            var size=Vector3.Scale(spoolRadius,f.sharedMesh.bounds.extents);
            outerRadius=Mathf.Clamp((Mathf.Abs(size.x)+Mathf.Abs(size.z))*.5f,.014f,.043f);
            var grip=rollHand.UtilityGrip;
            palmBias=Vector3.zero;
            if(grip!=null && grip.Hand!=null){
                // Local direction towards palm, captured before the roll starts turning.
                palmBias=Vector3.ProjectOnPlane(Quaternion.Inverse(grip.HandRotation)*-grip.Hand.NativePalmNormal,Vector3.up).normalized;
            }
            wrappedSource=original;
            original.forceRenderingOff=true;
            return;
        }
    }

    private Vector3 Unwind(Vector3 roll,Vector3 draw,Vector3 axis,float turns){
        if(!spindle || !wrappedSource)return roll-draw.normalized*Mathf.Min(.021f,draw.magnitude*.35f);
        float radiusFactor=Mathf.Sqrt(Mathf.Lerp(1,.25f,wrap.Progress));
        float signed=wrap.Angle/(2*Mathf.PI);
        feedAngle+=(signed-feedTurns)*360f*Mathf.Clamp(wrapRadius/outerRadius,.65f,4f)/radiusFactor;
        feedTurns=signed;
        var source=wrappedSource.transform;
        var up=source.up;
        roll=source.TransformPoint(spoolPivot)+source.TransformDirection(palmBias)*(outerRadius*(1-radiusFactor));
        var pose=Quaternion.AngleAxis(feedAngle,up)*source.rotation;
        var scale=Vector3.Scale(spoolRadius,new Vector3(radiusFactor,1,radiusFactor));
        spindle.localScale=scale;
        spindle.SetPositionAndRotation(roll-pose*Vector3.Scale(scale,spoolPivot),pose);
        // True tangent to the roll in the spool's plane. Choose its side
        // by winding direction, even when both cylinder axes are parallel.
        var radial=Vector3.ProjectOnPlane(-draw,up);
        float radius=outerRadius*radiusFactor;
        float cosine=Mathf.Min(1,radius/Mathf.Max(.001f,radial.magnitude));
        radial.Normalize();
        var tangent=Vector3.Cross(up,radial);
        float side=Mathf.Sign(signed)*Mathf.Sign(Vector3.Dot(up,axis));
        return roll+radius*(cosine*radial+side*Mathf.Sqrt(1-cosine*cosine)*tangent);
    }
    private void BindRollCloth()
    {
        if(!stripMaterial || !rollSource)return;
        rollTexture=false;
        stripRenderer.sharedMaterial=stripMaterial;
        foreach(var source in rollSource.GetComponentsInChildren<MeshRenderer>(true)){
            if(!source)continue;
            foreach(var material in source.sharedMaterials){
                if(!material || !material.HasProperty("_MainTex"))continue;
                var atlas=material.GetTexture("_MainTex");
                if(!atlas || !atlas.name.Equals("GEAR_FirstAidBandages_Dif",StringComparison.OrdinalIgnoreCase))continue;
                // Original OBJ_BandageHeavyB side-wall rows are v=.419 through .773.
                // Keep the circular roll ends, labels and torn edges off the arm.
                // Use the original world lighting, including a dark room.
                // The HUD preview shader would make the strip shine in shade.
                stripRenderer.sharedMaterial=material;
                rollTexture=true;
                return;
            }
        }
    }
    private readonly float[] sleeveProfile=new float[48];
    private bool sleeveMeasured;
    private Il2CppStructArray<Vector3> stripNormals;
    private float ClothRadius(float axial,float turns)
    {
        float bin=Mathf.Clamp(axial*100-.5f,0,22.99f);
        int i=(int)bin;
        float r=sleeveMeasured?Mathf.Lerp(sleeveProfile[i],sleeveProfile[i+1],bin-i):wrapRadius;
        return (r>0?r:wrapRadius)+.00085f*turns;
    }
    private void ClearDressing()
    {
        RemoveWrapCue();
        ResetDressing();
        if(stripRoot)Object.Destroy(stripRoot);
        if(stripMesh)Object.Destroy(stripMesh);
        if(stripMaterial)Object.Destroy(stripMaterial);
        stripRoot=null;stripMesh=null;stripMaterial=null;stripRenderer=null;stripVertices=null;stripUv=null;stripNormals=null;
    }

    private void ResetDressing()
    {
        EndWinding();
        HideWrapCue();
        if(stripRoot && stripRoot.activeSelf)stripRoot.SetActive(false);
        StopFeed();
        rollHand=null;rollSource=null;wrap=default;
    }

    private bool Forearm(bool right,out Vector3 wrist,out Vector3 along,out Vector3 side,out float radius)
    {
        wrist=along=side=default;radius=.053f;
        int n=right?1:0;
        if(trialEnabled && trialRig?.Root && trialRig.Root.gameObject.activeInHierarchy){
            var joint=trialRig.WristJoint(n);
            var elbow=trialRig.Joint(3+n*3);
            if(joint && elbow){
                wrist=joint.position;
                var bone=elbow.position-wrist;
                float length=bone.magnitude;
                if(length>.16f && length<.52f){
                    along=bone/length;
                    // The elbow's rotation follows the arm without counting
                    // wrist pronation as a revolution of the bandage roll.
                    var axis=Mathf.Abs(Vector3.Dot(elbow.right,along))<.86f?elbow.right:elbow.up;
                    side=Vector3.ProjectOnPlane(axis,along).normalized;
                    radius=Mathf.Clamp(length*.221f,.056f,.071f);
                    return true;
                }
            }
        }
        foreach(var visual in _motionHandVisuals){
            if(visual.Right!=right || !visual.HasNativePalmFrame || !visual.PoseRenderer ||
               !visual.PoseRenderer.gameObject.activeInHierarchy)continue;
            var t=visual.PoseRenderer.transform;
            wrist=t.TransformPoint(visual.NativePalmWrist);
            along=-t.TransformDirection(visual.NativePalmAlong).normalized;
            side=Vector3.ProjectOnPlane(t.TransformDirection(visual.NativePalmNormal),along).normalized;
            return side.sqrMagnitude>.9f;
        }
        return false;
    }

    private static bool IsDressing(PhysicalHandGrabState hand)
    {
        var gear=hand?.HeldItem;
        if(!gear || gear.m_InPlayerInventory || !gear.m_FirstAidItem)return false;
        var aid=gear.m_FirstAidItem;
        return aid.m_AppliesBandage && aid.m_UnitsPerUse>0 &&
               (gear.m_StackableItem?.m_Units??1)>=aid.m_UnitsPerUse;
    }

    private void UpdateDressing()
    {
        var hand=IsDressing(_leftPhysicalGrab)?_leftPhysicalGrab:
            IsDressing(_rightPhysicalGrab)?_rightPhysicalGrab:null;
        if(hand==null || !_sessionFocused || !Application.isFocused ||
            !_leftControllerTracked || !_rightControllerTracked ||
            !(hand.Right?_rightGripButton.Held:_leftGripButton.Held) ||
            _titleActive || _p5LoadingPresentationActive || _calibrationHand!=null ||
            _p5MouthHand!=null || Time.timeScale<=0 || IsModalWorldInteractionUiActive() ||
            ReachFor(hand).Item || HandOwnsItem(hand.Right?_leftPhysicalGrab:_rightPhysicalGrab)){
            ResetDressing();return;
        }
        var focus=System.Threading.Volatile.Read(ref _p5InteractionFocusGeneration);
        var gear=hand.HeldItem;
        if(rollHand!=hand || rollSource!=gear || focus!=wrapFocus){
            ResetDressing();
            if(!TryGetGearWorldVisualBounds(gear,out var bounds))return;
            rollHand=hand;rollSource=gear;wrapFocus=focus;
            rollCentre=gear.transform.InverseTransformPoint(bounds.center);
        }
        if(wrap.Completed)return;
        if(!Forearm(!hand.Right,out var wrist,out var axis,out var u,out var radius)){
            ResetDressing();return;
        }
        var roll=gear.transform.TransformPoint(rollCentre);
        var v=Vector3.Cross(axis,u);
        var delta=roll-wrist;
        float z=Vector3.Dot(delta,axis);
        var state=wrap.Step(Vector3.Dot(delta,u),Vector3.Dot(delta,v),z,Time.unscaledTime);
        if(!wrap.Active){
            EndWinding();
            DrawWrapCue(wrist,axis,u,v,radius,roll);
            if(spindle)StopFeed();
            if(stripRoot && stripRoot.activeSelf)stripRoot.SetActive(false);
            return;
        }
        ShowWinding();
        if(state==BandageTurns.Signal.Attach){
            if(_physicalItemInfoGear==gear)HidePhysicalItemInfo();
            if(stripMaterial)BindRollCloth();
            StartFeed();
            wrapDistance=Mathf.Clamp(z-.016f,.048f,.106f);
            wrapRadius=radius;
            sleeveMeasured=false;
            if(trialEnabled && trialRig?.Root && trialRig.Root.gameObject.activeInHierarchy){
                try{wrapRadius=trialRig.SleeveClearance(hand.Right?0:1,wrapDistance,radius,sleeveProfile);sleeveMeasured=sleeveProfile[0]>0;}
                catch{wrapRadius=radius;}
            }
            PulseControllerHaptics(hand.Right,.15f,.038f);
        }
        if(state==BandageTurns.Signal.Pulse)PulseControllerHaptics(hand.Right,.19f,.032f);
        if(state==BandageTurns.Signal.Complete){
            PracticeCompleted(5);
            EndWinding();
            HideWrapCue();
            if(stripRoot)stripRoot.SetActive(false);
            StopFeed();
            var started=DispatchDressing(hand,gear);
            PulseControllerHaptics(hand.Right,started?.49f:.13f,started?.10f:.055f);
            return;
        }
        DrawWrapCue(wrist,axis,u,v,radius,roll);
        RenderDressing(wrist,axis,u,v,roll);
    }

    private bool DispatchDressing(PhysicalHandGrabState hand,GearItem gear)
    {
        if(rollSource!=gear || hand.HeldItem!=gear || !IsDressing(hand) ||
            wrapFocus!=System.Threading.Volatile.Read(ref _p5InteractionFocusGeneration))return false;
        var player=GameManager.GetPlayerManagerComponent();
        var inventory=GameManager.GetInventoryComponent();
        if(!player || !inventory || player.IsActionInProgress || player.GetControlMode()!=PlayerControlMode.Normal ||
#if !WINTERMUTE
            !player.CanUseFirstAidItem(gear))return false;
#else
            !gear.m_FirstAidItem || gear.m_CantDropItem)return false;
#endif
        var injuries=new Il2CppSystem.Collections.Generic.List<Affliction>();
        var aid=gear.m_FirstAidItem;
        // Match PlayerManager.UseFirstAidItem on 2.61. Its selection list
        // excludes benefits and non-treatable conditions before matching the roll.
#if !WINTERMUTE
        Panel_Affliction.GetAllBadAfflictions((Panel_Affliction.AfflictionExclusions)3,injuries);
#else
        Panel_Affliction.GetAllBadAfflictions((Panel_Affliction.AfflictionExclusions)3,ref injuries);
#endif
        int compatible=0;
        Affliction only=default;
        for(int i=0;i<injuries.Count;i++){
            var injury=injuries[i];
            if(!injury.m_IsValid || !Panel_Affliction.CanBeTreatedWith(aid,injury))continue;
            only=injury;
            compatible++;
        }
        if(compatible==0){
            LoggerInstance.Msg("P5-WRAP complete, no compatible injury. Roll retained.");
            return false;
        }
        var name=SafeGearName(gear,null);
        var before=new Dictionary<int,int>();
        foreach(var entry in inventory.m_Items){
            var item=entry.m_GearItem;
            if(item && SafeGearName(item,null)==name)
                before[SafeInstanceId(item)]=item.m_StackableItem?.m_Units??1;
        }
        if(!PickUpP5MouthSource(player,hand,gear))return false;
        var owned=FindP5MouthDose(inventory,gear,name,before,dressing:true);
        // Ambiguous merges, failed dispatch and cancellation leave the
        // physical dose under native inventory control. Never synthesize one.
        bool started=owned && owned.m_InPlayerInventory && player.UseInventoryItem(owned,false);
        var selector=InterfaceManager.GetPanel<Panel_Affliction>();
        var progress=InterfaceManager.GetPanel<Panel_GenericProgressBar>();
        bool selecting=selector && selector.IsEnabled();
        // Use the injury instance from the panel's new list. Rebuilding the
        // list can give an injury a different m_Id. Match the body area and
        // type, and keep the prompt whenever there is any ambiguity.
        int matches=0;
        Affliction target=default;
        if(compatible==1 && !started && selecting && owned && selector.m_FirstAidItem==owned.m_FirstAidItem &&
           selector.m_Afflictions!=null && (!progress || !progress.IsEnabled())){
            foreach(var current in selector.m_Afflictions){
                if(!current.m_IsValid || !Panel_Affliction.CanBeTreatedWith(selector.m_FirstAidItem,current))continue;
                matches++;target=current;
            }
            if(matches==1 && only.m_AfflictionType==target.m_AfflictionType && only.m_Location==target.m_Location){
                // Same native treatment as Panel_Affliction.TreatWound. No
                // direct condition writes, consumption, timer or stat edits.
                bool treated=player.TreatAfflictionWithFirstAid(selector.m_FirstAidItem,target);
                if(treated || (progress && progress.IsEnabled())){
                    if(selector.IsEnabled())selector.Enable(false);
                    selecting=selector.IsEnabled();
                    started=true;
                }
            }
        }
        bool healing=progress && progress.IsEnabled();
        windingTreatment=healing && !selecting && player.m_FirstAidItemUsed
            ? progress.m_handler?.Pointer??IntPtr.Zero : IntPtr.Zero;
        LoggerInstance.Msg($"P5-WRAP complete, matched={owned!=null} native={started} choose={selecting} progress={healing} choices={matches} cover={wrapRadius:F3} atlas={rollTexture}");
        return started || selecting || healing;
    }

    private void RenderDressing(Vector3 wrist,Vector3 axis,Vector3 u,Vector3 v,Vector3 roll)
    {
        if(!stripRoot){
            var shader=TitleRoom.PresentationShader;
            if(!shader || !shader.isSupported)return;
            stripRoot=new GameObject("TLDVR-Dressing"){layer=MotionHandsLayer};
            stripRoot.SetActive(false);
            stripMesh=new Mesh{name="Wound cloth"};
            stripMesh.MarkDynamic();
            stripVertices=new Il2CppStructArray<Vector3>((ClothSteps+LeadSteps+1)*AcrossRoll);
            stripUv=new Il2CppStructArray<Vector2>(stripVertices.Length);
            stripNormals=new Il2CppStructArray<Vector3>(stripVertices.Length);
            int count=(ClothSteps+LeadSteps)*(AcrossRoll-1)*6;
            var triangles=new int[count*2];
            int b=0;
            for(int j=0;j<ClothSteps+LeadSteps;j++)for(int k=0;k<AcrossRoll-1;k++,b+=6){
                int a=AcrossRoll*j+k;
                triangles[b]=a;triangles[b+1]=a+1;triangles[b+2]=a+AcrossRoll;
                triangles[b+3]=a+AcrossRoll;triangles[b+4]=a+1;triangles[b+5]=a+AcrossRoll+1;
                for(int i=0;i<6;i++)triangles[count+b+i]=triangles[b+5-i];
            }
            stripMesh.vertices=stripVertices;
            stripMesh.triangles=triangles;
            stripMesh.bounds=new Bounds(Vector3.zero,Vector3.one);
            stripMaterial=new Material(shader){renderQueue=2015};
            stripMaterial.SetFloat("_Kind",31);
            stripMaterial.SetFloat("_Faces",0);
            stripRoot.AddComponent<MeshFilter>().sharedMesh=stripMesh;
            stripRenderer=stripRoot.AddComponent<MeshRenderer>();
            BindRollCloth();
        }
        stripRoot.transform.position=wrist;
        const float half=.021f;
        Vector3 end=roll-wrist;
        float turns=wrap.Progress*BandageTurns.Revolutions;
        float radius=ClothRadius(wrapDistance+turns*.021f,turns);
        float radialDistance=Vector3.ProjectOnPlane(end,axis).magnitude;
        float wound=BandageTurns.ContactAngle(wrap.Angle,radius,radialDistance);
        // Trace the cuff across the entire band. A straight chord between
        // the edges cuts through a wide seam even if both edges are clear.
        for(int j=0;j<=ClothSteps;j++){
            float s=(float)j/ClothSteps;
            float t=wrap.Phase+wound*s;
            var outward=u*Mathf.Cos(t)+v*Mathf.Sin(t);
            float layer=Mathf.Abs(wound*s)/(2*Mathf.PI);
            float here=wrapDistance+.021f*layer;
            for(int k=0;k<AcrossRoll;k++){
                float edge=k*2f/(AcrossRoll-1)-1;
                float z=here+half*edge;
                float r=ClothRadius(z,layer);
                float bevel=Mathf.Pow(Mathf.Abs(edge),4);
                int ix=AcrossRoll*j+k;
                stripVertices[ix]=axis*z+outward*(r+.00095f*(1-bevel));
                stripNormals[ix]=(outward+axis*(edge*bevel*.32f)).normalized;
            }
        }
        int baseIndex=AcrossRoll*ClothSteps;
        var from=stripVertices[baseIndex+AcrossRoll/2];
        var draw=end-from;
        // The free end feeds from the outside of the actual roll, never its centre.
        end=Unwind(roll,draw,axis,turns)-wrist;
        draw=end-from;
        float sag=Mathf.Min(.008f,(end-from).magnitude*.045f);
        var across=Vector3.ProjectOnPlane(axis,draw);
        if(across.sqrMagnitude<.09f)across=axis;
        across.Normalize();
        if(spindle){
            var rollAxis=spindle.up;
            if(Vector3.Dot(rollAxis,across)<0)rollAxis=-rollAxis;
            across=rollAxis;
        }
        for(int i=1;i<=LeadSteps;i++){
            float s=(float)i/LeadSteps;
            var middle=Vector3.Lerp(from,end,s)-Vector3.up*(sag*4*s*(1-s));
            for(int k=0;k<AcrossRoll;k++){
                var offset=stripVertices[baseIndex+k]-from;
                float edge=k*2f/(AcrossRoll-1)-1;
                int ix=baseIndex+i*AcrossRoll+k;
                stripVertices[ix]=middle+Vector3.Lerp(offset,across*(edge*half*.86f),s);
                var normal=Vector3.ProjectOnPlane(stripNormals[baseIndex+k],draw);
                stripNormals[ix]=Vector3.Lerp(stripNormals[baseIndex+k],normal,s).normalized;
            }
        }
        // Repeat a fixed length of the cloth part of TLD's atlas. Distance
        // along the middle keeps the fibres in phase at the tangent.
        float length=0;
        var last=Vector3.zero;
        for(int i=0;i<=ClothSteps+LeadSteps;i++){
            int a=i*AcrossRoll;
            var middle=stripVertices[a+AcrossRoll/2];
            if(i>0)length+=Vector3.Distance(last,middle);
            last=middle;
            float x=length/.119f;
            for(int k=0;k<AcrossRoll;k++){
                float frac=k/(float)(AcrossRoll-1);
                stripUv[a+k]=rollTexture?new Vector2(x,.424f+.252f*frac):new Vector2(frac,length/.014f);
            }
        }
        stripMesh.vertices=stripVertices;
        stripMesh.uv=stripUv;
        stripMesh.normals=stripNormals;
        if(!stripRoot.activeSelf)stripRoot.SetActive(true);
    }
}
