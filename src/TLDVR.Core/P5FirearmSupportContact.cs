using Il2Cpp;
using UnityEngine;

namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private sealed class P5SupportTriangle
    {
        public Vector3 A,B,C;
        public Bounds Bounds;
    }
    private static bool IsP5SupportedGunHand(PhysicalHandGrabState h)
    {
        var gun=h?.NativeEquippedItem?.m_GunItem;
        return gun!=null && (gun.m_GunType==GunType.Rifle || gun.m_GunType==GunType.Revolver
            || gun.m_GunType==GunType.FlareGun) && h.NativeVisualBound
            && !h.NativeReleasePending && GameManager.GetPlayerManagerComponent()?.m_ItemInHands==h.NativeEquippedItem;
    }
    private static bool TryP5FirearmSupportGeometry(PhysicalHandGrabState h,
        out Vector3 centre,out Vector3[] points,out P5SupportTriangle[] triangles)
    {
        centre=default;points=null;triangles=null;
        var visual=h.NativeWeaponTransform;var source=h.NativeSourceProp;
        var emission=h.NativeWeapon?.m_BulletEmissionPoint?.transform;
        if(visual==null || source==null || emission==null) return false;
        var rifle=h.NativeEquippedItem.m_GunItem.m_GunType==GunType.Rifle;
        bool foreEndPrimary=rifle&&Instance?._p5TransferredHold?.Hand==h&&Instance._p5TransferredHold.ForeEnd;
        bool variant=h.NativeEquippedItem.m_GunItem.m_GunType==GunType.Revolver && RevolverParts.Variant(h.NativeEquippedItem.name);
        string bodyName=rifle?"-mesh_rifle":h.NativeEquippedItem.m_GunItem.m_GunType==GunType.FlareGun
            ?"-mesh_Body":variant?"-body":"revolver44mag_body_geo";
        var body=visual.GetComponentsInChildren<MeshFilter>(true)
            .Where(f=>f!=null && f.name.EndsWith(bodyName,StringComparison.Ordinal)
                && f.gameObject.activeInHierarchy && f.GetComponent<Renderer>()?.enabled==true).ToArray();
        var trigger=visual.GetComponentsInChildren<MeshFilter>(true).Where(f=>f!=null
            && (f.name.EndsWith("-mesh_trigger",StringComparison.Ordinal)
                || f.name.EndsWith("-mesh_Trigger",StringComparison.Ordinal)
                || f.name.EndsWith(variant?"-trigger":"revolver44mag_trigger_geo",StringComparison.Ordinal))).ToArray();
        if(body.Length!=1 || trigger.Length!=1) return false;
        var tm=trigger[0].sharedMesh;var bm=body[0].sharedMesh;
        if(tm==null || bm==null || !tm.isReadable || !bm.isReadable
            || bm.vertexCount>20000 || bm.vertexCount<8) return false;
        var tlo=Vector3.positiveInfinity;var thi=Vector3.negativeInfinity;
        foreach(var p in tm.vertices){var q=visual.InverseTransformPoint(trigger[0].transform.TransformPoint(p));tlo=Vector3.Min(tlo,q);thi=Vector3.Max(thi,q);}
        var t=(tlo+thi)*.5f;
        var f=source.InverseTransformDirection(emission.forward).normalized;
        var up=source.InverseTransformDirection(emission.up).normalized;
        var muzzle=source.InverseTransformPoint(emission.position);
        if(rifle&&Instance!=null&&Instance.TryP5RifleVisibleMuzzle(h,out var visibleMuzzle))muzzle=visual.InverseTransformPoint(visibleMuzzle);
        var axial=Vector3.Dot(muzzle-t,f);
        if(axial<=0f) return false;
        var vertices=bm.vertices.Select(p=>visual.InverseTransformPoint(body[0].transform.TransformPoint(p))).ToArray();
        var rearFit=foreEndPrimary&&Instance._p5PrimaryGripGeometry.TryGetValue(h.Right,out var fit)&&fit.Visual==visual?fit:null;
        float receiverFront=0;
        if(rifle&&!foreEndPrimary){
            var bolt=visual.GetComponentsInChildren<MeshFilter>(true).SingleOrDefault(p=>p.name.EndsWith("-mesh_bolt",StringComparison.Ordinal));
            if(bolt?.sharedMesh?.isReadable!=true)return false;
            receiverFront=bolt.sharedMesh.vertices.Max(p=>Vector3.Dot(visual.InverseTransformPoint(bolt.transform.TransformPoint(p))-t,f));
        }
        var lowerGrip=vertices.Where(p=>Vector3.Dot(p-t,f)<=0&&Vector3.Dot(p-t,up)<=0).ToArray();
        float gripCeiling=lowerGrip.Length>0?lowerGrip.Min(p=>Vector3.Dot(p-t,up))*.65f:float.NegativeInfinity;
        bool Allowed(Vector3 p)
        {
            // Native38's former rear half included the buttstock,22cm from
            // the already qualified actual stock-neck grip. Reuse exactly
            // that native geometry fit for a real rear trigger-hand grasp.
            if(rifle&&foreEndPrimary)return rearFit!=null&&rearFit.GripBounds.Contains(p);
            var a=Vector3.Dot(p-t,f);
            // Rifle: actual solid fore-end from trigger to muzzle, below the
            // authored bore/sight plane. No .4-.7 slice or pivot radius.
            // Handguns: real lower frame/grip behind and below actual trigger;
            // not a copied rifle fore-end, barrel, stock or second Gun owner.
            // If the remaining hand currently holds the fore-end, the real
            // rear grip becomes the second contact. This permits a deliberate
            // return to normal rear-hand ownership rather than dropping a gun
            // held with an already valid rear Grip.
            return rifle&&!foreEndPrimary ? a>Mathf.Max(.035f,receiverFront-.018f) && a<axial && Vector3.Dot(p-muzzle,up)<0f
                : a<=0f && Vector3.Dot(p-t,up)<=gripCeiling;
        }
        var accepted=new List<P5SupportTriangle>();var pp=new List<Vector3>();
        var indices=bm.triangles;
        for(var i=0;i+2<indices.Length;i+=3)
        {
            var a=vertices[indices[i]];var b=vertices[indices[i+1]];var c=vertices[indices[i+2]];
            if(!Allowed(a)||!Allowed(b)||!Allowed(c)) continue;
            var bounds=new Bounds(a,Vector3.zero);bounds.Encapsulate(b);bounds.Encapsulate(c);
            accepted.Add(new P5SupportTriangle{A=a,B=b,C=c,Bounds=bounds});pp.Add(a);pp.Add(b);pp.Add(c);
        }
        if(accepted.Count==0) return false;
        points=pp.ToArray();triangles=accepted.ToArray();centre=points.Aggregate(Vector3.zero,(a,b)=>a+b)/points.Length;
        return true;
    }
    private bool TryP5FirearmSupportContact(PhysicalHandGrabState hand,P5RifleSupport s,out Vector3 contact)
    {
        return TryP5IndexedSupportContact(hand,s,out contact);
    }

    private bool TryP5HandgunPalmSupportContact(PhysicalHandGrabState hand,P5RifleSupport support,
        out Vector3 contact)
    {
        return TryP5IndexedPalmContact(hand,support,out contact);
    }
    private static Vector3 P5ClosestTriangle(Vector3 p,Vector3 a,Vector3 b,Vector3 c)
    {
        var ab=b-a;var ac=c-a;var ap=p-a;var d1=Vector3.Dot(ab,ap);var d2=Vector3.Dot(ac,ap);
        if(d1<=0&&d2<=0)return a;
        var bp=p-b;var d3=Vector3.Dot(ab,bp);var d4=Vector3.Dot(ac,bp);if(d3>=0&&d4<=d3)return b;
        var vc=d1*d4-d3*d2;if(vc<=0&&d1>=0&&d3<=0)return a+ab*(d1/(d1-d3));
        var cp=p-c;var d5=Vector3.Dot(ab,cp);var d6=Vector3.Dot(ac,cp);if(d6>=0&&d5<=d6)return c;
        var vb=d5*d2-d1*d6;if(vb<=0&&d2>=0&&d6<=0)return a+ac*(d2/(d2-d6));
        var va=d3*d6-d5*d4;if(va<=0&&(d4-d3)>=0&&(d5-d6)>=0)return b+(c-b)*((d4-d3)/((d4-d3)+(d5-d6)));
        var sum=va+vb+vc;if(Mathf.Abs(sum)<1e-20f)return a;
        return a+ab*(vb/sum)+ac*(vc/sum);
    }
}
