// Private test edition only. One deliberate encounter per exact native load.
// No input simulation, damage, loot, god mode, clock scaling or outcome changes.
using Il2Cpp;
using UnityEngine;
using SceneManager = UnityEngine.SceneManagement.SceneManager;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    private readonly bool vrTrialEnabled = Environment.GetEnvironmentVariable("TLDVR_PRIVATE_LOAD")=="Survival-191146-20261219";
    private int trialScene=-1,trialStage;
    private float trialAt, trialStart=-1;
    private string trialSpecies,trialSlot;
    private HashSet<int> trialExisting;
    private readonly List<BaseAi> trialPack=new();
    private void TrialMsg(string s)
    {
        LoggerInstance.Msg("[VR-Probe] "+s);
        try { HUDMessage.AddMessage(s,4f,false,false); } catch(Exception) {}
    }
    private AuroraManager radioTrialPower;
    private void EndRadioPower(){
        var owner=radioTrialPower;
        radioTrialPower=null;
        if(owner)owner.BoostAurora(false);
    }
    // Private prepared slots only. Never toggle persistent god mode or re-heal on door transitions.
    private readonly System.Collections.Generic.HashSet<string> refreshedTrials=new();
    private void TickPrivateTrial()
    {
        var scene=SceneManager.GetActiveScene();
        float now=Time.unscaledTime;
        if(scene.handle!=trialScene){
            EndRadioPower();
            trialScene=scene.handle;trialStage=0;trialAt=now+1.6f;
            trialPack.Clear();trialExisting=null;trialSlot=null;trialSpecies=null;trialStart=-1;
        }
        if(trialStage<0 || now<trialAt)return;
        try{
            trialAt=now+.10f;
            if(scene.name is not ("MountainTownRegion" or "LakeRegion" or "CampOffice" or "QuonsetGasStation" or "LakeCabinA" or "CoastalRegion")){trialStage=-1;return;}
            var pm=GameManager.GetPlayerManagerComponent();
            if(!_sessionFocused || !pm || !_xrWorldCamera || SaveGameSystem.IsRestoreInProgress()
               || SaveGameSystem.IsSceneRestoreInProgress() || Time.timeScale<=0f || pm.GetControlMode()!=PlayerControlMode.Normal){
                trialStart=-1;return;
            }
            if(trialStage==4){
                trialAt=now+1;
                if(trialSlot!=SaveGameSystem.GetCurrentSaveName() ||
                   Vector3.Distance(GameManager.GetPlayerTransform().position,new Vector3(4.927f,.1f,4.561f))>4f ||
                   GameManager.GetTimeOfDayComponent().GetNormalizedTime()>.16f){
                    trialStage=-1;EndRadioPower();
                }
                return;
            }
            if(trialStage==0){
                trialSlot=SaveGameSystem.GetCurrentSaveName();
                var id=SaveGameSystem.m_CurrentGameId;
                if(trialSlot!="sandbox"+id){trialStage=-1;return;}
                // Exact private template list. Never refresh a newly created slot or a
                // different region reached after the first load.
                string templateScene=id switch{
                    8 or 29 => "MountainTownRegion",
                    9 or 10 or 16 or 17 or 20 or 21 or 22 or 26 or 27 or 31 or 32 => "LakeRegion",
                    11 or 30 => "CampOffice",
                    12 => "QuonsetGasStation",
                    24 => "LakeCabinA",
                    25 or 28 => "CoastalRegion",
                    _=>null
                };
                if(vrTrialEnabled && scene.name==templateScene && refreshedTrials.Add(trialSlot)){
                    try{
                        ConsoleManager.CONSOLE_afflictions_cure();
                        var condition=GameManager.GetConditionComponent();
                        condition.m_CurrentHP=condition.GetAdjustedMaxHP();
                        var hunger=GameManager.GetHungerComponent();
                        hunger.m_CurrentReserveCalories=hunger.GetAdjustedMaxReserveCalories();
                        GameManager.GetThirstComponent().m_CurrentThirst=0;
                        GameManager.GetFatigueComponent().m_CurrentFatigue=0;
                        GameManager.GetFreezingComponent().m_CurrentFreezing=0;
                        LoggerInstance.Msg("[VR-Probe] refreshed "+trialSlot+" once, normal damage");
                    }catch(Exception e){LoggerInstance.Warning("VR refresh "+e.Message);}
                }
                if(id>=26 && id<=32){
                    trialStage=-1;
                    SetPrivateScene((int)id,scene.name,GameManager.GetPlayerTransform().position);
                    return;
                }
                if(scene.name is not ("LakeRegion" or "QuonsetGasStation")){trialStage=-1;return;}
                trialSpecies=id switch{
                    16=>"wolf",17=>"rear",18=>"timber",19=>"pack",20=>"bear",21=>"moose",22=>"cougar",23=>"catpass",_=>null};
                if(scene.name=="QuonsetGasStation"){
                    trialStage=-1;
                    if(id is 12 or 14 && Vector3.Distance(GameManager.GetPlayerTransform().position,new Vector3(4.927f,.1f,4.561f))<.8f){
                        ConsoleManager.CONSOLE_force_aurora_immediate();
                        // Reloaded weather sets can already be fading at midnight.
                        // Use the native night boost while stationed at the radio.
                        // Leave contact checks, quests, availability and trade state alone.
                        var aurora=GameManager.GetAuroraManager();
                        if(aurora && !aurora.IsAuroraBoostEnabled()){
                            radioTrialPower=aurora;
                            aurora.BoostAurora(true);
                            trialStage=4;
                        }
                        LoggerInstance.Msg("[VR-Probe] radio "+trialSlot);
                        // Midnight on the saved workbench. A single scene-owned
                        // task light, limited to these two private radio loads.
                        var taskLight=new GameObject("TLDVR-Private-Quonset");
                        taskLight.transform.position=new Vector3(4.55f,1.77f,4.24f);
                        var lamp=taskLight.AddComponent<Light>();
                        lamp.type=LightType.Point;
                        lamp.color=new Color(1f,.86f,.69f);
                        lamp.range=2.7f;
                        lamp.intensity=2.15f;
                        lamp.shadows=LightShadows.None;
                    }
                    return;
                }
                var pos=GameManager.GetPlayerTransform().position;
                bool ice=id==10 && trialSlot=="sandbox10" &&
                    Vector3.Distance(pos,new Vector3(1527.5f,16.38f,233.35f))<.8f;
                if(!ice && (trialSpecies==null || Vector3.Distance(pos,new Vector3(1472,16.355f,279))>1.8f)){
                    trialStage=-1;return;
                }
                // The ice and encounter trials share the same lake source.
                // Keep the ambient ambush out of the private exercise area.
                int parked=0;
                foreach(var other in Resources.FindObjectsOfTypeAll<BaseAi>())
                    if(other && other.gameObject.scene.IsValid() && other.NormalWolf!=null && other.gameObject.activeInHierarchy &&
                      Vector3.Distance(other.transform.position,GameManager.GetPlayerTransform().position)<85f)
                    {
                        other.gameObject.SetActive(false);
                        parked++;
                    }
                if(ice){
                    trialStage=-1;
                    LoggerInstance.Msg("[VR-Probe] ice "+trialSlot+" ambient wolves parked="+parked);
                    return;
                }
                trialStage=1;
                LoggerInstance.Msg("[VR-Probe] armed "+trialSlot+" "+trialSpecies);
                TrialMsg(viewOnly?"Angriff starten – kurz in die Hocke gehen.":"Angriff starten: Beide Hände vor der Brust zusammenhalten.");
                return;
            }
            if(trialSlot!=SaveGameSystem.GetCurrentSaveName()){trialStage=-1;return;}
            if(trialStage==1){
                // Private attack saves only. Use the same in-game crouch action
                // for both keyboard and controller. Never remap a button.
                if(viewOnly){
                    if(!pm.PlayerIsCrouched() || InterfaceManager.IsOverlayActiveImmediate()){
                        trialStart=-1;return;
                    }
                }else{
                    if(!_leftControllerTracked || !_rightControllerTracked || !_leftControllerAnchor || !_rightControllerAnchor){trialStart=-1;return;}
                    Vector3 l=_leftControllerAnchor.position,r=_rightControllerAnchor.position;
                    var forward=Vector3.ProjectOnPlane(_xrWorldCamera.transform.forward,Vector3.up).normalized;
                    var relative=(l+r)*.5f-_xrWorldCamera.transform.position;
                    if((l-r).sqrMagnitude>.21f*.21f || (l-r).sqrMagnitude<.025f*.025f ||
                       relative.y<-.50f || relative.y>.12f || Vector3.Dot(relative,forward)<.17f || relative.magnitude>.85f){
                        trialStart=-1;return;
                    }
                }
                if(trialStart<0f)trialStart=now;
                if(now-trialStart<1.10f)return;
                if(Vector3.Distance(GameManager.GetPlayerTransform().position,new Vector3(1472,16.355f,279))>1.9f){
                    TrialMsg("Zum Startpunkt zurückgehen.");trialStart=now+2;return;
                }
                TrialMsg("Angriff in 3 Sekunden");
                trialStage=2;trialAt=now+3;return;
            }
            if(trialStage==2){
                if(Vector3.Distance(GameManager.GetPlayerTransform().position,new Vector3(1472,16.355f,279))>2.7f ||
                    !GameManager.GetPlayerStruggleComponent().CanStruggle()){trialStage=1;trialStart=-1;TrialMsg("Zurück zum Startpunkt und erneut auslösen.");return;}
                SpawnTrial();
                trialStage=3;trialStart=now;trialAt=now+.18f;return;
            }
            if(trialStage!=3)return;
            if(now-trialStart>4f)throw new InvalidOperationException("Zeitfenster für Tier verpasst.");
            var player=GameManager.GetPlayerObject();
            var target=player.GetComponent<AiTarget>();
            if(!target)return;
            if(trialSpecies=="pack"){
                if(trialPack.Count!=3 || !trialPack.All(x=>x && x.m_PackAnimal!=null))return;
                StartTrialPack(target);
            }else{
                var a=Resources.FindObjectsOfTypeAll<BaseAi>().SingleOrDefault(a=>a && a.gameObject.scene.IsValid() &&
                    a.gameObject.activeInHierarchy && a.m_CurrentHP>0 && !trialExisting.Contains(a.GetInstanceID()) &&
                    Vector3.Distance(a.transform.position,player.transform.position)<16f && (trialSpecies switch {
                        "wolf" or "rear"=>a.NormalWolf!=null,"timber"=>a.Timberwolf!=null,"bear"=>a.Bear!=null,
                        "moose"=>a.Moose!=null,"cougar" or "catpass"=>a.Cougar!=null,_=>false}));
                if(!a)return;
                a.m_CurrentTarget=target;
                if(trialSpecies is "timber" or "catpass"){
                    var v=Vector3.ProjectOnPlane(a.transform.position-player.transform.position,Vector3.up).normalized;
                    a.GoToPoint(player.transform.position+v*.75f+Vector3.Cross(Vector3.up,v)*.31f,AiMode.PassingAttack,5.5f);
                }else a.SetAiMode(AiMode.Attack);
            }
            LoggerInstance.Msg("[VR-Probe] approach "+trialSlot+" "+trialSpecies);
            trialStage=-1;
        }catch(Exception e){
            trialStage=-1;
            LoggerInstance.Warning("[VR-Probe] "+e);
            TrialMsg("Test bitte neu laden.");
        }
    }

    private void SpawnTrial()
    {
        var player=GameManager.GetPlayerTransform();
        var present=Resources.FindObjectsOfTypeAll<BaseAi>().Where(a=>a && a.gameObject.scene.IsValid()).ToArray();
        trialExisting=present.Select(a=>a.GetInstanceID()).ToHashSet();
        if(trialSpecies is "bear" or "moose" or "catpass" or "cougar"){
            if(trialSpecies is "catpass" or "cougar"){
                var manager=GameManager.GetCougarManager();
                if(string.IsNullOrEmpty(manager.m_ActiveRegionName)){
                    var regionName=GameManager.TryGetCurrentRegionName();
                    manager.m_ActiveRegionName=string.IsNullOrEmpty(regionName)?"LakeRegion":regionName;
                }
            }
            ConsoleManager.spawn_common(trialSpecies=="bear"?"WILDLIFE_Bear":trialSpecies=="moose"?"WILDLIFE_Moose":"WILDLIFE_CougarA",12f);
            return;
        }
        const string grey="b7a0c842a2dbd35448a933a6248871b0";
        const string ordinary="82363e3c6e12c1e43999f7fd089573be";
        var ground=player.position;
        var regions=Resources.FindObjectsOfTypeAll<SpawnRegion>()
            .Where(x=>x && x.gameObject.scene.IsValid() && x.gameObject.activeInHierarchy && x.m_SpawnList!=null)
            .OrderBy(x=>Vector3.Distance(x.transform.position,ground)).ToArray();
        SpawnRegion region=present.FirstOrDefault(a=>a.gameObject.activeInHierarchy && a.NormalWolf!=null)?.GetSpawnRegionParent();
        if(region!=null && !region.gameObject.activeInHierarchy)region=null;
        foreach(var zone in regions)
            foreach(var e in zone.m_SpawnList)
                if(e.m_Normal!=null && (e.m_Normal.AssetGUID==grey || (region==null && e.m_Normal.AssetGUID==ordinary)))
                    region=zone;
        if(region==null)throw new InvalidOperationException("Keine Wolfsregion.");
        bool wolf=trialSpecies is "wolf" or "rear";
        var reference=new AssetReferenceBaseAi(wolf?ordinary:grey);
        foreach(float x in trialSpecies=="pack"?new[]{0f,2.2f,-2.2f}:new[]{0f}){
            var q=ground+new Vector3(x,0f,11f+Mathf.Abs(x)*.5f);
            var ice=Physics.RaycastAll(q+Vector3.up,Vector3.down,2f,~0,QueryTriggerInteraction.Ignore)
                .Where(h=>h.normal.y>.95f && Mathf.Abs(h.point.y-ground.y)<.22f).OrderBy(h=>h.distance).First();
            var actor=region.InstantiateSpawn(reference,ice.point,Quaternion.LookRotation(Vector3.back),AiMode.Wander,WildlifeMode.Normal);
            if(!actor || trialExisting.Contains(actor.GetInstanceID()) || (wolf?actor.NormalWolf==null:actor.Timberwolf==null))
                throw new InvalidOperationException("Tier nicht eindeutig.");
            if(!actor.gameObject.activeSelf)actor.gameObject.SetActive(true);
            trialPack.Add(actor);
        }
    }

    private void StartTrialPack(AiTarget target)
    {
        foreach(var member in trialPack)member.m_CurrentTarget=target;
        var manager=GameManager.GetPackManager();
        var lead=trialPack[0].m_PackAnimal;
        if(trialPack.Any(a=>PackManager.InPack(a.m_PackAnimal)))return;
        if(manager.MaybeAddOrUpdateGroup(lead)!=lead || !manager.m_PackAnimalGroupByLeader.ContainsKey(lead))
            throw new InvalidOperationException("Rudel fehlt.");
        var group=manager.m_PackAnimalGroupByLeader[lead];
        if(group==null || group.m_Members==null || group.m_Members.Count>1)throw new InvalidOperationException("Fremde Rudelmitglieder.");
        foreach(var member in trialPack){
            var p=member.m_PackAnimal;
            if(!group.m_Members.Contains(p))group.m_Members.Add(p);
            p.m_GroupLeader=lead;
        }
        group.m_FormationCount=group.m_Members.Count;
        foreach(var member in trialPack)member.m_PackAnimal.EnablePackBehavior(true);
    }
}
