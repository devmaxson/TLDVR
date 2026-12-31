using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private sealed class P5ChamberDisplay
    {
        public Renderer Live,Spent;
        public GameObject SpentRoot;
        public bool OriginalEnabled,LiveVisible,SpentVisible;
        public Vector3 RearBase;
        public float CaseLength,CaseRadius;
    }
    private static bool IsP5NativeChamberRenderer(PhysicalHandGrabState hand,Renderer renderer)
    {
        var type=hand.NativeEquippedItem?.m_GunItem?.m_GunType;
        if(type==GunType.FlareGun)return renderer.name=="mesh_Shell";
        if(type!=GunType.Revolver||hand.NativeWeapon?.m_BulletsToReload==null)return false;
        foreach(var native in hand.NativeWeapon.m_BulletsToReload)if(native==renderer)return true;
        return false;
    }
    private void ClearP5ChamberPresentation(P5ManualReload s)
    {
        if(s?.RifleRounds!=null){for(int i=0;i<s.RifleRounds.Length;i++)if(s.RifleRounds[i]!=null)s.RifleRounds[i].enabled=s.RifleRoundOriginalEnabled[i];s.RifleRounds=null;}
        if(s?.Chambers==null)return;
        foreach(var chamber in s.Chambers){
            if(chamber.Live!=null)chamber.Live.enabled=chamber.OriginalEnabled;
            if(chamber.SpentRoot!=null){chamber.SpentRoot.SetActive(false);chamber.SpentRoot.transform.SetParent(null,false);UnityEngine.Object.Destroy(chamber.SpentRoot);}
        }
        s.Chambers=null;
    }
    private void BindP5ChamberPresentation(P5ManualReload s)
    {
        var primary=s.Primary;var gun=s.Gear.m_GunItem;
        if(s.Type==GunType.Rifle){
            var names=new[]{"-mesh_bullet_a","-mesh_bullet_b","-mesh_shell","-mesh_stripperClip","-mesh_StripperClipBullets"};
            var renderers=s.Root.GetComponentsInChildren<MeshRenderer>(true);
            var parts=names.Select(name=>renderers.SingleOrDefault(r=>r.name.EndsWith(name,StringComparison.Ordinal))).ToArray();
            if(parts.Any(r=>r==null))return;
            s.RifleRounds=parts;s.RifleRoundOriginalEnabled=parts.Select(r=>r.enabled).ToArray();
            return;
        }
        if(s.Type==GunType.FlareGun){
            var shell=s.Root.GetComponentsInChildren<MeshRenderer>(true).SingleOrDefault(r=>r.name.EndsWith("-mesh_Shell",StringComparison.Ordinal));
            if(shell!=null)s.Chambers=new[]{new P5ChamberDisplay{Live=shell,OriginalEnabled=shell.enabled,LiveVisible=shell.enabled}};
            return;
        }
        if(s.Type!=GunType.Revolver)return;
        var source=primary.NativeSourceProp;
        var emission=primary.NativeWeapon?.m_BulletEmissionPoint?.transform;
        var originals=primary.NativeWeapon?.m_BulletsToReload;
#if !WINTERMUTE
        var prototype=gun.m_CasingData?.PrefabReference?.GetOrLoadTypedAsset();
#else
        var prototype=gun.m_CasingPrefab;
#endif
        if(source==null||emission==null||originals?.Length!=6||prototype==null)return;
        var casing=prototype.GetComponentsInChildren<MeshFilter>(true).SingleOrDefault(f=>f.sharedMesh?.isReadable==true);
        var caseRenderer=casing?.GetComponent<Renderer>();
        if(casing==null||caseRenderer==null)return;
        // Native20 identified the installed268-vertex Revolver casing: localZ
        // is its axis and its authored rim is at minZ. Fit that original mesh
        // to the exact FPH cartridge base/radius; no generated ammunition mesh.
        var caseVertices=casing.sharedMesh.vertices;
        var caseBounds=casing.sharedMesh.bounds;var caseBase=caseBounds.min.z;
        float caseRadius=0;
        foreach(var v in caseVertices)caseRadius=Mathf.Max(caseRadius,new Vector2(v.x-caseBounds.center.x,v.y-caseBounds.center.y).magnitude);
        if(caseRadius<.001f)return;
        var axis=source.InverseTransformDirection(emission.forward).normalized;
        var basis=Quaternion.FromToRotation(Vector3.forward,axis);
        var displays=new List<P5ChamberDisplay>();
        foreach(var original in originals){
            var live=s.Root.GetComponentsInChildren<MeshRenderer>(true).SingleOrDefault(r=>r.name.EndsWith("-"+original.name,StringComparison.Ordinal));
            var mesh=live?.GetComponent<MeshFilter>()?.sharedMesh;
            if(mesh?.isReadable!=true){ClearP5ChamberPresentation(s);return;}
            var vertices=mesh.vertices;var centre=mesh.bounds.center;float minimum=float.PositiveInfinity,radius=0;
            foreach(var v in vertices){minimum=Mathf.Min(minimum,Vector3.Dot(v,axis));radius=Mathf.Max(radius,Vector3.ProjectOnPlane(v-centre,axis).magnitude);}
            var scale=radius/caseRadius;
            var rear=centre+axis*(minimum-Vector3.Dot(centre,axis));
            var root=new GameObject("TLDVR-Native-Chamber-Casing-"+displays.Count);root.hideFlags=HideFlags.HideAndDontSave;root.layer=MotionHandsLayer;
            root.transform.SetParent(live.transform,false);
            root.transform.localPosition=rear-basis*new Vector3(caseBounds.center.x,caseBounds.center.y,caseBase)*scale;
            root.transform.localRotation=basis;root.transform.localScale=Vector3.one*scale;
            root.AddComponent<MeshFilter>().sharedMesh=casing.sharedMesh;
            var renderer=root.AddComponent<MeshRenderer>();renderer.sharedMaterials=caseRenderer.sharedMaterials;renderer.enabled=false;
            displays.Add(new P5ChamberDisplay{Live=live,Spent=renderer,SpentRoot=root,OriginalEnabled=live.enabled,LiveVisible=live.enabled,RearBase=rear,CaseLength=caseBounds.size.z*scale,CaseRadius=radius});
            s.Chambers=displays.ToArray();
        }
        s.Chambers=displays.ToArray();
    }
    private void UpdateP5ChamberPresentation(P5ManualReload s)
    {
        if(!s.ChambersAttempted){s.ChambersAttempted=true;BindP5ChamberPresentation(s);}
        var gun=s.Gear.m_GunItem;int live=gun.NumRoundsInClip(),spent=gun.NumSpentCasingsInClip();
        if(s.Type==GunType.Rifle&&s.RifleRounds!=null){
            bool receiverOpen=s.Amount>.4f;var mechanism=P5Mechanism(s.Gear);
            // Native clip/spent counters remain the only payload authority.
            // A closed chamber shows live OR spent, never both; an open bolt
            // exposes the native internal magazine. No detached-magazine fiction.
            var visibility=new[]{!receiverOpen&&!mechanism.RifleNeedsCycle&&live>0,live>(receiverOpen||mechanism.RifleNeedsCycle?0:1),mechanism.RifleSpent,false,false};
            for(int i=0;i<s.RifleRounds.Length;i++)if(s.RifleRounds[i]!=null&&s.RifleRounds[i].enabled!=visibility[i])s.RifleRounds[i].enabled=visibility[i];
            return;
        }
        if(s.Chambers==null)return;
        // TLD serializes live payloads and spent count, not a separate VR clip.
        // Presentation derives solely from those native owners after every shot,
        // insertion/unload and save rebind; empty chambers cannot look live.
        for(int i=0;i<s.Chambers.Length;i++){
            var chamber=s.Chambers[i];var map=s.Type==GunType.Revolver?P5Mechanism(s.Gear).Chambers:null;
            bool showLive=map!=null?map[i]==1:i<live,showSpent=map!=null?map[i]==2:i>=live&&i<live+spent;
            if(chamber.Live!=null&&chamber.Live.enabled!=showLive){chamber.Live.enabled=showLive;chamber.LiveVisible=showLive;}
            if(chamber.Spent!=null&&chamber.Spent.enabled!=showSpent){chamber.Spent.enabled=showSpent;chamber.SpentVisible=showSpent;}
        }
    }
}
