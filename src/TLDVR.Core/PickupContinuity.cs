using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // One entry per recent release. Lookup is only on a fresh acquisition.
    private readonly Dictionary<int,float> recentDrop=new();
    private void NoteWorldDrop(GearItem gear)
    {
        if(!gear || gear.m_InPlayerInventory)return;
        float now=Time.unscaledTime;
        if(recentDrop.Count>=24)
            foreach(int id in recentDrop.Where(x=>x.Value<=now).Select(x=>x.Key).ToArray())recentDrop.Remove(id);
        recentDrop[gear.GetInstanceID()]=now+8f;
    }

    private static bool PrecisionRound(GearItem gear) =>
        gear && (UsesP5SmallAmmoGrip(gear) || gear.name=="GEAR_FlareGunAmmoSingle");

    private static Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<RaycastHit> roundSupportHits;
    // The lookout has thin layer-11 structure collision. An interpolated
    // renderer can still be above it after the actual Rigidbody tunneled.
    // Test the physics-space lower edge and the imminent downward segment.
    private static void WatchRound(ReleasedGearGuard g)
    {
        if(!g.CheckRound || !g.Body)return;
        try{
            var body=g.Body;
            var position=body.position;
            var velocity=body.linearVelocity;
            var rotation=body.rotation;
            bool finite=float.IsFinite(position.sqrMagnitude) && float.IsFinite(velocity.sqrMagnitude) &&
                float.IsFinite(Quaternion.Dot(rotation,rotation)) &&
                float.IsFinite(body.angularVelocity.sqrMagnitude);
            if(!finite && g.SafeRoundPose)
            {
                body.isKinematic=true;
                g.Gear.transform.SetPositionAndRotation(g.SafeRoundPosition,g.SafeRoundRotation);
                body.position=g.SafeRoundPosition;
                body.rotation=g.SafeRoundRotation;
                body.isKinematic=false;
                body.linearVelocity=Vector3.zero;
                body.angularVelocity=Vector3.zero;
                body.collisionDetectionMode=CollisionDetectionMode.ContinuousSpeculative;
                g.Sampled=false;
                if(!g.RoundRecovered){
                    g.RoundRecovered=true;
                    Instance?.LoggerInstance.Warning("VR loose round recovered from invalid physics: "+g.Gear.name);
                }
                return;
            }
            if(!finite)return;
            if(body.isKinematic || body.IsSleeping()){
                if(!g.Vessel)ReconcileSettledRound(g);
                return;
            }
            g.SafeRoundPose=true;
            g.SafeRoundPosition=position;
            g.SafeRoundRotation=rotation;
            if(!TryGetGearWorldVisualBounds(g.Gear,out var bounds) ||
                !float.IsFinite(bounds.center.sqrMagnitude+bounds.extents.sqrMagnitude))return;

            var delta=position-g.Gear.transform.position;
            var edge=bounds.center+delta;
            edge.y=bounds.min.y+delta.y;
            bool first=!g.Sampled;
            var previous=g.Sampled?g.RoundBottom:edge;
            // Small cookware can start a release already partly inside a stone.
            // Test only the first few cm above its base, never a ceiling or another item.
            if(g.Vessel && first)previous.y+=Mathf.Min(.075f,bounds.size.y*.61f);
            g.RoundBottom=edge;
            g.Sampled=true;
            if(velocity.y>.06f || (edge-previous).sqrMagnitude>.81f)return;
            float imminent=Mathf.Clamp(-velocity.y*Mathf.Max(Time.fixedDeltaTime,
                Mathf.Min(Time.unscaledDeltaTime,.10f))+.025f,.03f,.45f);
            var origin=edge;
            origin.y=Mathf.Max(edge.y,previous.y)+.025f;
            float reach=Mathf.Min(.96f,origin.y-edge.y+imminent);
            var hits=roundSupportHits??=new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<RaycastHit>(24);
            int count=Physics.RaycastNonAlloc(new Ray(origin,Vector3.down),hits,reach,
                ~((1<<MotionHandsLayer)|(1<<VrUiLayer)),QueryTriggerInteraction.Ignore);
            RaycastHit chosen=default;
            for(int i=0;i<count;i++){
                var hit=hits[i];var col=hit.collider;
                if(!col || hit.normal.y<.82f || col.GetComponentInParent<GearItem>())continue;
                if(col.attachedRigidbody && !col.attachedRigidbody.isKinematic)continue;
                if(hit.point.y>Mathf.Max(edge.y,previous.y)+.01f ||
                    edge.y-hit.point.y>imminent)continue;
                if(!chosen.collider || hit.distance<chosen.distance)chosen=hit;
            }
            if(!chosen.collider)return;
            // Keep the shell on the actual solid surface, with normal lateral
            // motion. A stationary round can sleep at its measured contact;
            // picking it up still goes through the native gear interaction.
            float correction=chosen.point.y-edge.y+.002f;
            if(!float.IsFinite(correction) || Mathf.Abs(correction)>.8f)return;
            if(g.Vessel){
                if(correction<=.004f || g.Gear.IsAttachedToPlacePoint() || velocity.y>0)return;
                body.position=position+Vector3.up*correction;
                body.linearVelocity=Vector3.ProjectOnPlane(velocity,Vector3.up);
                g.RoundBottom.y+=correction;
                return;
            }
            body.position=position+Vector3.up*correction;
            body.linearVelocity=Vector3.ProjectOnPlane(velocity,Vector3.up);
            if(body.linearVelocity.sqrMagnitude<.0225f && body.angularVelocity.sqrMagnitude<.64f)body.Sleep();
            g.RoundSurface=chosen.collider;
            g.RoundContact=chosen.point;
            if(!g.RoundLanded){
                g.RoundLanded=true;
                Instance?.LoggerInstance.Msg("VR loose round support "+chosen.collider.name+
                    " layer="+chosen.collider.gameObject.layer+" y="+chosen.point.y.ToString("F3"));
            }
        }catch(Exception e){
            g.CheckRound=false;
            Instance?.LoggerInstance.Warning("VR loose round support unavailable: "+e.Message);
        }
    }

    // Native GearItem.ManualUpdate parks sleeping bodies. The captured
    // signal shell changed mass/rotation during that transition and ended
    // 141 mm below the very surface just contacted. Reconcile its final
    // visual bounds on that same surface, after the native settle.
    private static void ReconcileSettledRound(ReleasedGearGuard g)
    {
        if(!g.RoundLanded || !g.RoundSurface || !g.RoundSurface.enabled ||
            g.RoundSettleCorrections>=3 || Time.unscaledTime<g.NextRoundSettle)return;
        g.NextRoundSettle=Time.unscaledTime+.15f;
        if(!TryGetGearWorldVisualBounds(g.Gear,out var visual) ||
           !float.IsFinite(visual.center.sqrMagnitude+visual.extents.sqrMagnitude))return;
        var center=visual.center;
        var lateral=center-g.RoundContact;
        lateral.y=0f;
        if(lateral.sqrMagnitude>.12f || visual.min.y>=g.RoundContact.y-.008f ||
            visual.min.y<g.RoundContact.y-.27f)return;
        var origin=new Vector3(center.x,g.RoundContact.y+.25f,center.z);
        if(!g.RoundSurface.Raycast(new Ray(origin,Vector3.down),out var hit,.52f) ||
           hit.normal.y<.82f)return;
        float rise=hit.point.y-visual.min.y+.002f;
        if(rise<=.008f || rise>.27f)return;
        var corrected=g.Gear.transform.position+Vector3.up*rise;
        var body=g.Body;
        if(!body.isKinematic){
            body.linearVelocity=Vector3.zero;
            body.angularVelocity=Vector3.zero;
        }
        body.position=corrected;
        g.Gear.transform.position=corrected;
        if(!body.isKinematic)body.Sleep();
        g.RoundSettleCorrections++;
        Instance?.LoggerInstance.Msg("VR loose round settled correction "+g.Gear.name+
            " rise="+rise.ToString("F3")+" surface="+g.RoundSurface.name);
    }

    private float nextPreviewNotice;
    private void PreviewNotice()
    {
        if(_containerPreview==null || _containerPreviewAwaitingTriggerRelease ||
            (!_rightTriggerPressedThisFrame && !_leftTriggerPressedThisFrame) ||
            Time.unscaledTime<nextPreviewNotice)return;
        nextPreviewNotice=Time.unscaledTime+2.6f;
        try{
            string msg=HudWords.Tag switch{
                "de-DE"=>"Schließe zuerst die Durchsuchung ab.",
                "fr-FR"=>"Terminez d’abord la fouille.",
                "es-ES"=>"Termina de registrar el contenedor primero.",
                "it-IT"=>"Prima termina la ricerca.",
                "pt-PT"=>"Termina a busca primeiro.",
                "pt-BR"=>"Termine a busca primeiro.",
                "ru-RU"=>"Сначала завершите обыск.",
                "uk-UA"=>"Спершу завершіть обшук.",
                "pl-PL"=>"Najpierw zakończ przeszukiwanie.",
                "ja-JP"=>"先に捜索を終えてください。",
                "ko-KR"=>"먼저 수색을 마치세요.",
                "zh-CN"=>"请先完成搜索。",
                "zh-TW"=>"請先完成搜尋。",
                "sv-SE"=>"Avsluta sökningen först.",
                "nb-NO"=>"Avslutt søket først.",
                "tr-TR"=>"Önce aramayı bitir.",
                "nl-NL"=>"Rond eerst het doorzoeken af.",
                "fi-FI"=>"Lopeta ensin etsintä.",
                _=>"Finish searching the container first."
            };
            HUDMessage.AddMessage(msg,2.4f,false,false);
        }catch{}
    }
}
