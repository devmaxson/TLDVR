using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // During the quote PlayerManager.Update can still be waiting on
    // SceneManager.IsLoading. Never call AddAllToInventory ahead of the game.
    private bool guideWaiting, fieldGuide;
    private string practiceSlot;
    private bool awaitingWorld;
    private float practiceSeconds,fieldAge,inventoryWait;
    private int fieldIndex;
    private TrailProgress equipment;
    private void PracticeCompleted(int topic){
        if(practiceSlot!=null)equipment.Record(topic);
    }
    private void StartPractice(){
        practiceSlot=SaveGameSystem.GetCurrentSaveName();
        if(string.IsNullOrEmpty(practiceSlot))return;
        equipment=default;
        awaitingWorld=true;
        practiceSeconds=120;
        inventoryWait=0;
        fieldIndex=0;
        guideWaiting=true;
        fieldAge=0;
        BeginFirstFind();
    }

    private void FinishEquipment(){
        if(fieldGuide)RemoveTrailGuide();
        fieldGuide=false;
        guideWaiting=false;
    }

    private void StopPractice(){
        FinishEquipment();
        practiceSlot=null;
        awaitingWorld=false;
        lesson=default;lastLesson=default;
        RemoveLessonNotice();
        EndFind();
        if(satchel is {Visible:true})RefreshPackPage(satchel);
    }

    private void UpdateEquipment(){
        if(practiceSlot==null)return;
        if(packFailed){EndPractice();return;}
        if(!PackAvailable || !Application.isFocused || _handRadialSide!=0){
            if(fieldGuide && guideRoot)guideRoot.SetActive(false);
            return;
        }
        float dt=Mathf.Min(.10f,Time.unscaledDeltaTime);
        if((practiceSeconds-=dt)<=0){EndPractice();return;}
        // Panel_Loading.IsEnabled() can become false well before the native
        // fade is over. Keep the first hint and its timer out of that fade.
        if(awaitingWorld){
            if((_p5LoadingPanel && _p5LoadingPanel.gameObject.activeInHierarchy) ||
               (CameraFade.IsFading && CameraFade.CurrentAlpha>.05f))return;
            if(SaveGameSystem.GetCurrentSaveName()!=practiceSlot){EndPractice();return;}
            awaitingWorld=false;
        }
        if(!guideWaiting && !fieldGuide)return;
        if(guideWaiting){
            // Wait for playable time, independently of input, font binding and
            // the transient flag used by the game to decide to grant gear.
            inventoryWait+=dt;
            if(inventoryWait<1.2f)return;
            var inv=GameManager.GetInventoryComponent();
            if(!inv || inv.m_Items==null || inv.m_Items.Count==0){
                if(inventoryWait>=12)guideWaiting=false;
                return;
            }
            if(SaveGameSystem.GetCurrentSaveName()!=practiceSlot){EndPractice();return;}
            ReadTrailInventory();
            if(guideHasPack)lesson.Begin();
            if(guidePages.Length==0)return;
            fieldGuide=true;
            var hud=InterfaceManager.GetPanel<Panel_HUD>();
            if(hud && hud.m_InspectMode_Title)CreateTrailGuide(null);
            fieldAge=0;
        }
        if(!fieldGuide)return;
        // A successful action can arrive between two Update calls, or while
        // the pack is open. Pause the card, but keep the pack lesson alive.
        if(satchel!=null || lesson.Current is PackLesson.Stage.Return or PackLesson.Stage.Close or PackLesson.Stage.Done){
            if(guideRoot)guideRoot.SetActive(false);
            return;
        }
        var eye=_xrWorldCamera.transform;
        if(guidePages.Index!=0 && equipment.Done(guidePages.Topic)){
            LoggerInstance.Msg("Survival practice completed "+guidePages.Topic);
        }
        if(guidePages.Index==0 || equipment.Done(guidePages.Topic)){
            fieldAge=0;
            if(SaveGameSystem.GetCurrentSaveName()!=practiceSlot){EndPractice();return;}
            if(!equipment.SelectNext(ref guidePages,ref fieldIndex)){FinishEquipment();return;}
            LoggerInstance.Msg("Survival starting equipment hint "+guidePages.Topic+" illustrated="+(guideRoot!=null));
            if(!guideRoot){
                EnqueueP5Notice(new P5HudNotice{Text=TrailText.For(Localization.Language)[12+guidePages.Topic],
                    Born=Time.unscaledTime,Duration=4.5f,StartAlpha=1f,Priority=3,Repeats=1});
            }else{
                SetTrailText();
                var rotation=Quaternion.LookRotation(eye.forward,Vector3.up);
                guideRoot.transform.SetPositionAndRotation(eye.position+rotation*new Vector3(0,.255f,1.42f),rotation);
                guideRoot.transform.localScale=Vector3.one*.00065f;
            }
        }
        // Visibility is time-limited. Only the matching gameplay event can
        // complete this lesson. Stay out of the way while the player explores.
        if(fieldAge>=6.4f){
            if(guideRoot)guideRoot.SetActive(false);
            return;
        }
        if(guideRoot){
            guideRoot.SetActive(true);
            var fade=Mathf.SmoothStep(0,1,fieldAge*4)*Mathf.SmoothStep(0,1,(6.4f-fieldAge)*4);
            guideCurtain.alpha=.69f*fade;
            guideSign.alpha=guideHeading.alpha=guideBody.alpha=fade;
            AnimateGuide(fieldAge);
        }
        if(guidePages.Topic==5 && wrap.Active && !wrap.Completed)return;
        fieldAge+=dt;
    }
}
