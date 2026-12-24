using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // Fixture initialization only. StartFireLit alone produces a world
    // fire for which the game refuses the player's Add Fuel panel.
    private static void LightTrialFire(Fire fire){
        fire.StartFireLit();
        if(fire.IsBurning())fire.m_StartedByPlayer=true;
    }

    // Private launcher only. One setup at the verified starting point.
    private void SetPrivateScene(int id,string scene,Vector3 start){
        if(!vrTrialEnabled || scene!=(id==28?"CoastalRegion":id==29?"MountainTownRegion":id==30?"CampOffice":"LakeRegion"))return;
        Vector3 expected=id switch{
            26=>new(1601.5f,17.88f,60.5f),
            27=>new(1271f,119.4f,648f),
            28=>new(943.3491f,151.0284f,963.5679f),
            29=>new(1154.0f,263.75f,1621.0f),
            30=>new(-1.884f,0.044f,3.875f),
            31=>new(1414f,16.38f,56f),
            32=>new(787f,214.18f,971f),
            _=>new Vector3(0,-100,0)};
        if((start-expected).sqrMagnitude>4f)return;
        if(id==30){
            ConsoleManager.CONSOLE_force_aurora_immediate();
            return;
        }
        var weather=GameManager.GetWeatherTransitionComponent();
        if(weather)weather.ActivateWeatherSetImmediate(id==28?WeatherStage.Blizzard:WeatherStage.Clear);
        foreach(var ai in Resources.FindObjectsOfTypeAll<BaseAi>()){
            if(!ai || !ai.gameObject.scene.IsValid() || !ai.gameObject.activeInHierarchy ||
                Vector3.Distance(ai.transform.position,start)>120f)continue;
            if(ai.name.Contains("Wolf") || ai.name.Contains("Bear") || ai.name.Contains("Cougar") || ai.name.Contains("Moose"))
                ai.gameObject.SetActive(false);
        }
        if(id==32){
            // The original weapon handbook test located this exact floor
            // beside the radio, on the tower's interior level below the desk.
            var floor=Physics.RaycastAll(new Vector3(786.93124f,214.24217f,966.4468f),Vector3.down,2.1f,~0,QueryTriggerInteraction.Ignore)
                .Where(x=>x.collider && x.normal.y>.82f && x.collider.gameObject.layer==11 && x.point.y<213.76217f)
                .OrderBy(x=>x.distance).FirstOrDefault();
            if(floor.collider)GameManager.GetPlayerManagerComponent().TeleportPlayer(floor.point+Vector3.up*.016f,Quaternion.LookRotation(Vector3.left));
            return;
        }
        if(id is not (26 or 27))return;
        var front=Vector3.ProjectOnPlane(GameManager.GetPlayerTransform().forward,Vector3.up).normalized;
        var lateral=Vector3.Cross(Vector3.up,front);
        var desired=id==26?start+front*1.1f-lateral*5f:start+front*1.45f;
        if(!Physics.Raycast(desired+Vector3.up*1.3f,Vector3.down,out var h,2.7f,~0,QueryTriggerInteraction.Ignore) || h.normal.y<.85f){
            if(!Physics.Raycast(start+front*1.10f-lateral*.43f+Vector3.up*.83f,Vector3.down,out h,1.52f,~0,QueryTriggerInteraction.Ignore) || h.normal.y<.85f)return;
        }
        var camp=Resources.FindObjectsOfTypeAll<Campfire>().FirstOrDefault(f=>f && f.gameObject.scene.IsValid() &&
            f.gameObject.activeInHierarchy && Vector3.Distance(f.transform.position,h.point)<1.6f);
        if(!camp){
            var go=GameManager.GetFireManagerComponent().InstantiateCampFire();
            camp=go.GetComponentInParent<Campfire>()??go.GetComponentInChildren<Campfire>(true);
            if(!camp)return;
            camp.transform.SetPositionAndRotation(h.point,Quaternion.LookRotation(Vector3.ProjectOnPlane(front,h.normal),h.normal));
            camp.gameObject.SetActive(true);
            var wood=GearItem.InstantiateGearItem("GEAR_Softwood");
            wood.gameObject.SetActive(false);
            camp.Fire.m_FuelPrefabIfLit=wood.m_FuelSourceItem;
            camp.Fire.m_BurnMinutesIfLit=210;
            LightTrialFire(camp.Fire);
            // The private fire did not exist in this pristine scene. Reopening
            // a saved camp must not duplicate fuel or refill the player's bag.
            var side=Vector3.Cross(Vector3.up,front);
            int placed=0;
            void Supply(string id,float across,float distance) {
                var point=h.point+front*distance+side*across;
                if(!Physics.Raycast(point+Vector3.up*.65f,Vector3.down,out var ground,1.42f,~0,QueryTriggerInteraction.Ignore)
                    || ground.normal.y<.85f)return;
                var item=GearItem.InstantiateGearItem(id);
                if(!item)return;
                item.gameObject.SetActive(true);
                item.transform.SetPositionAndRotation(ground.point+Vector3.up*.12f,Quaternion.LookRotation(front,Vector3.up));
                if(!item.StickToGroundAtPlayerFeet(ground.point+Vector3.up*.035f)){
                    item.transform.position=ground.point+Vector3.up*.13f;
                    item.EnablePhysics();
                }
                item.SetInteractive(true,false);
                placed++;
            }
            if(id==27){
                var spot=h.point-lateral*1.05f-front*.65f;
                if(Physics.Raycast(spot+Vector3.up*.7f,Vector3.down,out var ground,1.6f,~0,QueryTriggerInteraction.Ignore) && ground.normal.y>.84f){
                    var roll=GearItem.InstantiateGearItem("GEAR_BedRoll");
                    if(roll && roll.m_Bed){
                        roll.gameObject.SetActive(true);
                        roll.transform.SetPositionAndRotation(ground.point+Vector3.up*.03f,Quaternion.LookRotation(front,ground.normal));
                        roll.m_Bed.SetState(BedRollState.Placed);
                        roll.SetInteractive(true,false);
                    }
                }
            }
            Supply("GEAR_Softwood",-.94f,.49f);
            Supply("GEAR_Hardwood",-.99f,.73f);
            Supply("GEAR_ReclaimedWoodB",-1.27f,.76f);
            Supply("GEAR_Stick",.69f,.70f);
            Supply("GEAR_Stick",.93f,.74f);
            Supply("GEAR_RecycledCan",.58f,.26f);
            Supply("GEAR_CookingPot",.94f,.20f);
            LoggerInstance.Msg($"VR night supplies={placed}");
        }
        LoggerInstance.Msg("VR night by the lake "+camp.transform.position);
    }
}
