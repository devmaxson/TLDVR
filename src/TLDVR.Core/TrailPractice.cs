using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // During the quote PlayerManager.Update can still be waiting on
    // SceneManager.IsLoading. Never call AddAllToInventory ahead of the game.
    private bool guideWaiting, fieldGuide;
    private string practiceSlot;
    private float practiceSeconds,fieldAge,inventoryWait;
    private int fieldIndex;
    private void StartPractice(){
        practiceSlot=SaveGameSystem.GetCurrentSaveName();
        if(string.IsNullOrEmpty(practiceSlot))return;
        practiceSeconds=120;
        inventoryWait=0;
        fieldIndex=0;
        if(!guideWaiting && guideHasPack)lesson.Begin();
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
        lesson=default;lastLesson=default;
        RemoveLessonNotice();
        EndFind();
        if(satchel is {Visible:true})RefreshPackPage(satchel);
    }

    private void UpdateEquipment(){
        if(practiceSlot==null)return;
        if(!PackAvailable || !Application.isFocused){
            if(fieldGuide && guideRoot)guideRoot.SetActive(false);
            return;
        }
        float dt=Mathf.Min(.10f,Time.unscaledDeltaTime);
        if((practiceSeconds-=dt)<=0){EndPractice();return;}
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
            ReadTrailInventory(true);
            if(guideHasPack)lesson.Begin();
            fieldIndex=guideHasPack?4:3;
            if(guidePages.Length<=fieldIndex+1)return;
            fieldGuide=true;
            var hud=InterfaceManager.GetPanel<Panel_HUD>();
            if(hud && hud.m_InspectMode_Title)CreateTrailGuide(null);
            fieldAge=0;
        }
        if(!fieldGuide)return;
        // New actions dismiss the cards. The held loading-screen trigger
        // belongs to the previous input context and must not suppress them.
        if(satchel!=null || _leftGripButton.PressedThisFrame || _rightGripButton.PressedThisFrame ||
           _leftTriggerPressedThisFrame || _rightTriggerPressedThisFrame){
            FinishEquipment();return;
        }
        var eye=_xrWorldCamera.transform;
        if(fieldAge==0){
            if(fieldIndex>=guidePages.Length-1){FinishEquipment();return;}
            if(SaveGameSystem.GetCurrentSaveName()!=practiceSlot){EndPractice();return;}
            guidePages.SelectGear(fieldIndex++);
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
        if(guideRoot){
            guideRoot.SetActive(true);
            var fade=Mathf.SmoothStep(0,1,fieldAge*4)*Mathf.SmoothStep(0,1,(6.4f-fieldAge)*4);
            guideCurtain.alpha=.69f*fade;
            guideSign.alpha=guideHeading.alpha=guideBody.alpha=fade;
            AnimateGuide(fieldAge);
        }
        fieldAge+=dt;
        if(fieldAge>=6.4f)fieldAge=0;
    }
}
