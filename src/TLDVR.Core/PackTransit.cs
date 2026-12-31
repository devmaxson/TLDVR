using Il2Cpp;
using UnityEngine;
#if !WINTERMUTE
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
#endif

namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private sealed class PackSkin
    {
#if !WINTERMUTE
        internal AsyncOperationHandle<GameObject> Model;
#else
        internal GameObject Legacy;
#endif
        internal bool Loaded;
        internal readonly PackCell Body=new();
        internal void Dispose()
        {
#if !WINTERMUTE
            try{if(Model.IsValid())Addressables.Release<GameObject>(Model);}catch{}
#endif
        }
    }

    private static void RequestPackModel(FieldPack p)
    {
        bool technical=false;
        var inv=GameManager.GetInventoryComponent();
        if(inv && inv.m_Items!=null)foreach(var entry in inv.m_Items){
            if(entry.m_GearItem && SafeGearName(entry.m_GearItem,null)=="GEAR_TechnicalBackpack"){
                technical=true;break;
            }
        }
#if !WINTERMUTE
        p.Skin.Model=Addressables.LoadAssetAsync<GameObject>(technical?"GEAR_TechnicalBackpack":"CONTAINER_BackPack");
#else
        // Both models are Resources in 2.25. Only borrow their visible
        // geometry, even in a scene with no loose backpack container.
        if(technical)p.Skin.Legacy=Resources.Load<GameObject>("gear_technicalbackpack");
        if(!p.Skin.Legacy)p.Skin.Legacy=Resources.Load<GameObject>("container_backpack");
#endif
    }

    private void PaintPack(FieldPack p)
    {
        if(p.Skin.Loaded)return;
#if !WINTERMUTE
        if(!p.Skin.Model.IsDone)return;
        var source=p.Skin.Model.Result;
#else
        var source=p.Skin.Legacy;
        if(!source)foreach(var container in UnityEngine.Object.FindObjectsOfType<Container>()){
            if(container && container.name.StartsWith("CONTAINER_BackPack",StringComparison.OrdinalIgnoreCase)){
                source=container.gameObject;break;
            }
        }
#endif
        p.Skin.Loaded=true;
        bool built=source && PackModel(p,p.Skin.Body,Vector3.zero,source.transform,true);
        if(!built)FreePackObject(p.Skin.Body.View);
        if(packModelEvents++<3)LoggerInstance.Msg($"P5-PACK source={source?.name} original={built}");
    }
    private int packModelEvents;

    // The slot display and the hand are two views of a single owner.
    // Move only a graphics sample. Never resize a live collider or an
    // inventory object. Preserve the visibility mask when the hand changes.
    private sealed class PackTransit
    {
        internal Transform Model;
        internal PhysicalHandGrabState Hand;
        internal GearItem Item;
        internal GameObject Cover;
        internal PackCell Receiving;
        internal Vector3 Start,Scale,End,Size;
        internal Quaternion Turn,Final;
        internal float Began;
        private int rail;
        private Vector3 grip;
        private void SetRail(int index,GearItem gear)
        {
            rail=SatchelLayout.Rail(index)?index:-1;
            grip=Vector3.zero;
            if(rail<0 || Model.childCount!=1 || gear.name!="GEAR_Hatchet")return;
            var part=Model.GetChild(0);
            var mesh=part.GetComponent<MeshFilter>()?.sharedMesh;
            if(mesh && Mathf.Abs(mesh.bounds.size.x-.41962f)<.01f)
                grip=Model.InverseTransformPoint(part.TransformPoint(new Vector3(-.145f,0,-.032f)));
        }
        internal readonly List<Renderer> Hidden=new();
        internal void EndFlight()
        {
            foreach(var r in Hidden)if(r)r.forceRenderingOff=false;
            Hidden.Clear();
            if(Cover)Cover.SetActive(true);
            if(Model)FreePackObject(Model.gameObject);
            Cover=null;Receiving=null;Model=null;Hand=null;Item=null;
        }

        internal bool Detach(PackCell c)
        {
            if(!c.View || c.View.transform.childCount==0)return false;
            Model=c.View.transform.GetChild(0);
            Model.SetParent(null,true);
            Start=Model.position;Turn=Model.rotation;Scale=Model.lossyScale;
            Began=Time.unscaledTime;
            return true;
        }

        internal void Take(PackCell c,PhysicalHandGrabState hand,GearItem item,int railIndex)
        {
            EndFlight();
            if(!Detach(c))return;
            Hand=hand;Item=item;SetRail(railIndex,item);
            foreach(var r in item.GetComponentsInChildren<Renderer>(true)){
                if(!r || r.forceRenderingOff)continue;
                Hidden.Add(r);r.forceRenderingOff=true;
            }
            // Drop may split a stack and leave the same native object here.
            FreePackObject(c.View);c.View=null;c.Loaded=false;
        }

        internal void AimAt(FieldPack p,int from,int to)
        {
            if(Model && from!=to)End+=PackCentre(p,to)-PackCentre(p,from);
        }

        internal bool PrepareReturn(FieldPack p,int index,GearItem gear)
        {
            var c=new PackCell{Source=gear};
            try{
                var centre=PackCentre(p,index);
                if(!PackMiniature(p,c,centre))return false;
                var m=c.View.transform.GetChild(0);
                End=centre+m.localPosition;Size=m.localScale;Final=m.localRotation;
                Transform previous=Model;
                Vector3 pos=previous?previous.position:gear.transform.position;
                Quaternion turn=previous?previous.rotation:gear.transform.rotation;
                Vector3 scale=previous?previous.lossyScale:gear.transform.lossyScale;
                EndFlight();
                if(!Detach(c))return false;
                SetRail(index,gear);
                Model.SetPositionAndRotation(Start=pos,Turn=turn);
                Model.localScale=Scale=scale;
                return true;
            }finally{FreePackObject(c.View);}
        }

        internal void HideReceiving(PackCell c)
        {
            if(c!=Receiving || !Model || !c.View || Cover==c.View)return;
            Cover=c.View;
            Cover.SetActive(false);
        }

        internal void Update(FieldPack p)
        {
            if(!Model || (Hand!=null && (!Item || Hand.HeldItem!=Item))){EndFlight();return;}
            float t=Mathf.Clamp01((Time.unscaledTime-Began)/(rail>=0?.324f:.214f));
            if(t>=1){EndFlight();return;}
            var dest=Hand!=null?Item.transform:p.Bag.transform;
            var target=Hand!=null?dest.position:dest.TransformPoint(End);
            var rot=Hand!=null?dest.rotation:dest.rotation*Final;
            var scale=Hand!=null?dest.lossyScale:Vector3.Scale(dest.lossyScale,Size);
            float a=t*t*(3-2*t);
            var up=Vector3.up*.013f-p.Bag.transform.forward*.032f;
            float rotationPhase=a;
            if(rail>=0){
                // First clear the webbing. Rotate around the grip once the head is free.
                up=Vector3.up*.034f+p.Bag.transform.right*(rail==12?-.044f:.044f)-p.Bag.transform.forward*.025f;
                rotationPhase=Mathf.SmoothStep(0,1,Hand!=null?(t-.12f)/.88f:t/.88f);
            }
            var orientation=Quaternion.Slerp(Turn,rot,rotationPhase);
            var current=Vector3.Lerp(Scale,scale,a);
            var contact=Vector3.Lerp(Start+Turn*Vector3.Scale(Scale,grip),target+rot*Vector3.Scale(scale,grip),a);
            Model.SetPositionAndRotation(contact+up*(4*a*(1-a))-orientation*Vector3.Scale(current,grip),orientation);
            Model.localScale=current;
        }
    }

    // Keep occupied pockets stationary when an item leaves. A reload of the
    // pack starts a new layout. No serialized ordering of real saves changes.
    private static void ReconcilePack(FieldPack p,List<GearItem> current,GearItem inserted,int destination)
    {
        for(int i=0;i<p.Items.Count;i++){
            var item=p.Items[i];
            if(!item || !current.Remove(item))p.Items[i]=null;
        }
        foreach(var gear in current){
            int vacant=p.Items.FindIndex(x=>!x);
            if(vacant>=0)p.Items[vacant]=gear;
            else p.Items.Add(gear);
        }
        if(inserted && destination>=0){
            int from=p.Items.IndexOf(inserted);
            if(from>=0 && from!=destination && (destination>=p.Items.Count || !p.Items[destination])){
                while(p.Items.Count<=destination)p.Items.Add(null);
                (p.Items[from],p.Items[destination])=(p.Items[destination],inserted);
            }
        }
        while(p.Items.Count>0 && !p.Items[^1] && p.Items.Count>9*p.Index+1)p.Items.RemoveAt(p.Items.Count-1);
    }
}
