using Il2Cpp;
using UnityEngine;
namespace TLDVR.Core;
public sealed partial class CoreMod
{
    private PackLesson lesson;
    private PackLesson.Stage lastLesson;
    private bool lessonFailed;
    private float lessonNext;
    private int lessonReminders;
    private bool lessonOpen;
    private P5HudNotice lessonNotice;
    private void RemoveLessonNotice(){
        if(lessonNotice!=null)_p5Notices.Remove(lessonNotice);
        lessonNotice=null;
    }
    private void EndPractice()=>StopPractice();
    private void PracticeFailure(){lessonFailed=true;EndPractice();}
    private void UpdatePractice()
    {
        if(lessonFailed || viewOnly || practiceSlot==null)return;
        UpdateEquipment();
        if(awaitingWorld || !PackAvailable || !Application.isFocused || _handRadialSide!=0)return;
        if(lesson.Current==PackLesson.Stage.Inactive)return;
        var pack=satchel;
        bool open=pack!=null && PackLesson.Ready(pack.Visible,pack.Closing,pack.Open);
        if(open && lesson.Current==PackLesson.Stage.Shoulder)PracticeCompleted(4);
        bool holding=false;
        if(lesson.Current==PackLesson.Stage.Return){
            var a=_leftPhysicalGrab?.HeldItem;
            var b=_rightPhysicalGrab?.HeldItem;
            holding=(a && lesson.Owns(a.GetInstanceID())) || (b && lesson.Owns(b.GetInstanceID()));
        }
        lesson.Tick(Time.unscaledDeltaTime,open,holding);
        if(fieldGuide && lesson.Current==PackLesson.Stage.Shoulder){
            // Opening then closing an empty hand must not stack the shoulder
            // reminder on the resumed equipment lesson.
            lastLesson=PackLesson.Stage.Inactive;
            lessonOpen=false;
            RemoveLessonNotice();
            return;
        }
        bool changed=lastLesson!=lesson.Current || open!=lessonOpen;
        bool repeat=!open && (lesson.Current==PackLesson.Stage.Shoulder || lesson.Current==PackLesson.Stage.Return);
        if(!changed && (!repeat || Time.unscaledTime<lessonNext || lessonReminders>=2))return;
        if(changed)lessonReminders=0;
        else lessonReminders++;
        lessonOpen=open;
        lessonNext=Time.unscaledTime+(lessonReminders==0?11f:24f);
        lastLesson=lesson.Current;
        RemoveLessonNotice();
        var w=TrailText.For(Localization.Language);
        string text=lesson.Current switch {
            PackLesson.Stage.Shoulder when !technicalStrap && _p5WeaponSlots[3].Gear =>
                w[34],
            PackLesson.Stage.Shoulder=>w[16],
            PackLesson.Stage.Return when !open=>w[37],
            PackLesson.Stage.Done=>w[38],
            _=>null
        };
        if(open)RefreshPackPage(pack);
        if(changed && lesson.Current!=PackLesson.Stage.Inactive)LoggerInstance.Msg("Backpack practice "+lesson.Current);
        if(text!=null){
            lessonNotice=new P5HudNotice{Text=text,Born=Time.unscaledTime,Duration=3.4f,StartAlpha=1f,Priority=3,Repeats=1};
            EnqueueP5Notice(lessonNotice);
        }
    }

    private void RefreshPackPage(FieldPack pack)
    {
        var w=TrailText.For(Localization.Language);
        string text=lesson.Current switch {
            PackLesson.Stage.Take when pack.Items.Any(x=>x!=null) || pack.Rails.Any(x=>x!=null)=>w[39],
            PackLesson.Stage.Take=>w[40],
            PackLesson.Stage.Return=>w[41],
            PackLesson.Stage.Close=>w[42],
            _=>w[43]+" "+(pack.Index+1)+" / "+SatchelLayout.Pages(pack.Items.Count)+"\n"+w[44]+" "+pack.Items.Count(x=>x!=null)+" / "+(SatchelLayout.Cells*SatchelLayout.Pages(pack.Items.Count))
        };
        PackText(pack.Page,text);
    }

    private static string CarryLabel()
    {
        try{
            var encumber=GameManager.GetEncumberComponent();
            if(!encumber)return null;
            string label=NGUIText.StripSymbols(encumber.GetPlayerCarryCapacityString());
            return encumber.IsEncumbered() && !string.IsNullOrEmpty(label)?"[FFE1A8]"+label+"[-]":label;
        }catch{return null;}
    }
}
