using System;
using System.Collections.Generic;
using Il2Cpp;
using UnityEngine;
using Object=UnityEngine.Object;

namespace TLDVR.Core;

public sealed partial class CoreMod
{
    // One world-space presentation. The stock picker still decides which
    // cells exist, which are selectable, the timeout and all outcomes.
    private sealed class EncounterIcon
    {
        public Transform Root;
        public Transform Model;
        public Bounds Volume;
        public int Parts;
        public P5AuthoredGunPose Gun;
        public FirstPersonWeapon Weapon;
        public Vector3 Forward,Muzzle;
        public readonly List<Mesh> Samples=new();
        public void ClearModel(){
            if(Model)Object.Destroy(Model.gameObject);
            foreach(var mesh in Samples)if(mesh)Object.Destroy(mesh);
            Samples.Clear();Model=null;Gun=null;Gear=null;Weapon=null;
        }
        public float Proximity(Transform hand)
        {
            if(!hand || !Model)return float.PositiveInfinity;
            float Distance(Vector3 p)=>Vector3.Distance(Model.TransformPoint(Volume.ClosestPoint(Model.InverseTransformPoint(p))),p);
            return Mathf.Min(Distance(hand.position),Distance(hand.position+hand.forward*.079f));
        }
        public GearItem Gear;
        public WeaponPickerGridItem Cell;
    }

    private GameObject _choiceRoot;
    private readonly List<EncounterIcon> _choices = new();
    private readonly List<Material> _choiceMaterials = new();
    private Transform _choiceTime;
    private bool _choiceShown, _choiceFault, _restoreAfterChoice;
    private int _choiceTouch, _choiceHover=-1;
    private float gripWindowR, gripWindowL;
    private bool choiceTaken;
    private float _choiceDuration, _entryStarted, _choiceEase;
    private Quaternion _choiceOrientation;

    private Material ChoiceSurface(Transform parent,string label, Texture image, Vector3 size,
        float depth,int order,Color tint,out Transform t)
    {
        var obj=GameObject.CreatePrimitive(PrimitiveType.Quad);
        obj.name=label;
        obj.layer=VrUiLayer;
        t=obj.transform;
        t.SetParent(parent,false);
        t.localPosition=Vector3.forward*depth;
        t.localScale=size;
        var col=obj.GetComponent<Collider>();
        if (col!=null) { col.enabled=false; Object.Destroy(col); }
        var mat=new Material(Shader.Find("UI/Default")) {mainTexture=image,color=tint,hideFlags=HideFlags.HideAndDontSave};
        _choiceMaterials.Add(mat);
        SetMaterialAlwaysOnTop(mat);
        mat.renderQueue=4001+order;
        obj.GetComponent<MeshRenderer>().sharedMaterial=mat;
        return mat;
    }

    private void BuildChoiceIcons(int count)
    {
        _choiceRoot=new GameObject("TLDVR · Encounter choices");
        _choiceRoot.SetActive(false);
        _choiceRoot.transform.SetParent(_menuQuad.transform.parent,false);
        for(int i=0;i<count;i++)
        {
            var icon=new EncounterIcon{Root=new GameObject("Choice "+i).transform};
            icon.Root.SetParent(_choiceRoot.transform,false);
            _choices.Add(icon);
        }
        ChoiceSurface(_choiceRoot.transform,"Time track",Texture2D.whiteTexture,new Vector3(.216f,.012f,1),0,0,
            new Color(.1f,.2f,.23f,.78f),out var track);
        track.localPosition=Vector3.down*.246f;
        ChoiceSurface(_choiceRoot.transform,"Remaining",Texture2D.whiteTexture,Vector3.one,-.002f,1,
            new Color(1,.83f,.49f,1),out _choiceTime);
    }

    private void ClearChoiceIcons()
    {
        HideChoiceIcons();
        foreach(var m in _choiceMaterials) if(m!=null)Object.Destroy(m);
        _choiceMaterials.Clear();
        foreach(var item in _choices)item.ClearModel();
        _choices.Clear();
        if(_choiceRoot!=null)Object.Destroy(_choiceRoot);
        _choiceRoot=null;_choiceTime=null;
    }

    private void HideChoiceIcons(bool closing=false)
    {
        if(_choiceRoot!=null)_choiceRoot.SetActive(false);
        if(_choiceShown)_p5MenuPointerValid=false;
        if(_choiceShown && _rightControllerRay!=null)_rightControllerRay.enabled=false;
        if(_choiceShown && !HandRadialOwnsOverlay)
        {
            // The native panel closes before the next menu-list refresh.
            // Do not display its blank backdrop for that intervening frame.
            _restoreAfterChoice=closing && _encounterMenuAnchored && !_choiceFault;
            if(!_restoreAfterChoice)SetFlatRadialVisibility(true);
        }
        _choiceShown=false;_choiceTouch=0;_choiceHover=-1;
    }

    private void UpdateChoiceIcons()
    {
        if(_restoreAfterChoice && (!_encounterMenuAnchored || _choiceFault))
        {
            _restoreAfterChoice=false;
            if(!HandRadialOwnsOverlay)SetFlatRadialVisibility(true);
        }
        if(!_encounterMenuAnchored || HandRadialOwnsOverlay || _choiceFault)
        {
            if (_choiceShown) HideChoiceIcons();
            return;
        }
        try
        {
            var picker=InterfaceManager.GetPanel<Panel_WeaponPicker>();
            var grid=picker!=null && picker.IsEnabled()?picker.m_GridItemsList:null;
            if(grid==null || grid.Count<1 || grid.Count>9 || !_p5MenuInputInstalled)
            { HideChoiceIcons(picker==null || !picker.IsEnabled());return; }
            int count=grid.Count;
            _visibleChoices=0;
            _choiceHandIndex=-1;
            for(int i=0;i<count;i++)
            {
                var cell=grid[i];
                if(cell==null || cell.m_Button==null) { HideChoiceIcons();return; }
                if(!cell.gameObject.activeInHierarchy || !cell.m_Button.isEnabled)continue;
                if(cell.m_GearItem==null){if(cell.m_EmptyItemEnabled)_choiceHandIndex=i;continue;}
                _visibleChoices++;
            }
            if (_choiceRoot==null || _choices.Count!=count)
            {
                ClearChoiceIcons();
                BuildChoiceIcons(count);
            }
            if(!_choiceShown)
            {
                _restoreAfterChoice=false;
                _selectionRight=true;_choiceRendered=0;choiceTaken=false;gripWindowL=gripWindowR=0;
                _entryStarted=Time.unscaledTime;
                _choiceDuration=Mathf.Max(.01f,picker.m_TimerSeconds);
                _choiceOrientation=_fallWolf && _encounterFacing ? Quaternion.Euler(0,_fallYaw,0) : _menuQuad.transform.rotation;
                _choiceShown=true;
                SetFlatRadialVisibility(false);
                _choiceRoot.SetActive(true);
            }
            _choiceEase=Mathf.SmoothStep(0f,1f,Mathf.Clamp01((Time.unscaledTime-_entryStarted)/.26f));
            var facing=_choiceOrientation;
            _choiceRoot.transform.SetPositionAndRotation(_p0LateWorldBasePosition+facing*Vector3.forward*.369f,facing);
            int rank=0;
            for (int i=0;i<count;i++)
            {
                var node=_choices[i];
                var cell=grid[i];
                node.Cell=cell;
                var gear=cell.m_GearItem;
                if(choiceTaken){node.Root.gameObject.SetActive(false);continue;}
                bool active=gear!=null && cell.gameObject.activeInHierarchy && cell.m_Button.isEnabled;
                node.Root.gameObject.SetActive(active);
                if(!active)continue;
                // The default choice must be reachable by either hand without
                // crossing the eyes with a sleeve. Leave native indices intact.
                int column=_visibleChoices==3 ? (rank==0?1:rank==1?2:0) : rank;
                float theta=(_visibleChoices<=1?0f:(column/(_visibleChoices-1f)-.5f)*Mathf.Min(252f,Mathf.Max(134f,96f*(_visibleChoices-1))))*Mathf.Deg2Rad;
                rank++;
                // Tangential long axes keep the animal visible between the props.
                var point=new Vector3(.302f*Mathf.Sin(theta),-.036f+.272f*Mathf.Cos(theta),0f);
                // Keep the upper row on a short reach arc. Its inner edge
                // must clear the silhouette, not merely the animal's depth.
                if(_visibleChoices==3 && column==1)
                {
                    point=new Vector3(-.219f,.177f,-.023f);
                    theta=.36f;
                }
                if(_visibleChoices==3 && column==0)point=new Vector3(-.318f,-.145f,.016f);
                if(_visibleChoices==3 && column==2)point=new Vector3(.276f,-.098f,.012f);
                if(_visibleChoices<=2 && Mathf.Abs(point.x)<.22f)point.x=-.285f;
                if(_visibleChoices==4)
                {
                    column=rank==1?1:rank==2?2:rank==3?3:0;
                    bool upper=column==1 || column==2;
                    point=new Vector3(column<2 ? (upper?-.226f:-.318f) : (upper?.212f:.273f),
                        upper?.177f:-.148f,upper?-.024f:.016f);
                    theta=column==1?.36f:column==2?-.36f:column==0?-1.57f:1.57f;
                }
                if(gear.m_GunItem!=null && rank==1 && (_visibleChoices==3 || _visibleChoices==4))
                    point=new Vector3(-.219f,.179f,-.019f);
                // The long left model otherwise sits immediately behind the
                // upper preview. Fan its upper end outward, keeping the
                // entire grip volume in the same arm-radius band.
                if(column==0 && (_visibleChoices==3 || _visibleChoices==4) && gear.name=="GEAR_Prybar")
                    theta=-2.072f;
                // Enter from the periphery, preserving true size and a clear
                // centre. Hit-testing uses the same moving transforms.
                float remaining=1f-_choiceEase;
                point+=new Vector3(Mathf.Sign(point.x)*.46f,point.y>0?.23f:-.17f,-.08f)*remaining;
                node.Root.localPosition=point;
                node.Root.localRotation=Quaternion.AngleAxis(90f-theta*Mathf.Rad2Deg,Vector3.forward);
                if(gear.m_GunItem!=null)
                    node.Root.localRotation=Quaternion.AngleAxis(233f,Vector3.forward);
                else if(gear.name=="GEAR_Knife")
                    node.Root.localRotation=Quaternion.AngleAxis(52f,Vector3.forward);
                node.Root.localScale=Vector3.one;
                SetChoiceModel(node,gear);
                if(node.Gun!=null)node.Root.localRotation=Quaternion.identity;
            }
            // With no explicit confirmation the game's MaybeSelectGear
            // resolves the highlighted grid index. Keep it on the empty cell
            // throughout idle time, leaving the full choice window intact.
            if(!choiceTaken && _choiceHandIndex>=0 && !_controllerMenuMouseDown && picker.m_SelectedItem==null)
            {
                var empty=grid[_choiceHandIndex];
                if(_visibleChoices==0){empty.OnClick();return;}
                picker.m_SelectedItemIndex=_choiceHandIndex;
            }
            float fill=Mathf.Clamp01(picker.m_TimerSeconds/_choiceDuration);
            _choiceTime.localScale=new Vector3(.208f*fill,.006f,1f);
            _choiceTime.localPosition=new Vector3(-.104f*(1-fill),-.246f,-.002f);
        }
        catch(Exception ex){ChoiceFallback(ex);}
    }

    private void ChoiceFallback(Exception e)
    {
        _choiceFault=true;
        HideChoiceIcons();
        LoggerInstance.Warning("Encounter icons reverted to native picker. "+e.Message);
    }

    // A full four-tool grid can have no empty cell. The native timeout
    // resolves index zero even when no controller ever touched a weapon.
    // A negative index skips that lookup inside MaybeSelectGear. Do this
    // only at resolution, never while the UI still navigates the list.
    private static void ResolveNoGrip(Panel_WeaponPicker __instance)
    {
        if(Instance is not { _sessionStarted:true, _choiceShown:true, _choiceFault:false, choiceTaken:false } vr)return;
        if(__instance==null || __instance.m_SelectedItem!=null)return;
        __instance.m_SelectedItemIndex=vr._choiceHandIndex;
    }

    private bool AimChoiceIcons()
    {
        if(!_choiceShown)return false;
        try
        {
            int next=-1,side=0;
            var now=Time.unscaledTime;
            if(_leftGripButton.PressedThisFrame)gripWindowL=now+.19f;
            if(_rightGripButton.PressedThisFrame)gripWindowR=now+.19f;
            bool leftWants=_leftGripButton.Held && now<=gripWindowL;
            bool rightWants=_rightGripButton.Held && now<=gripWindowR;
            float best=_choiceEase>.76f?.076f:0f;
            for(int i=0;i<_choices.Count;i++)
            {
                var cell=_choices[i];
                if(!cell.Root.gameObject.activeSelf || !cell.Cell.m_Button.isEnabled)continue;
                float left=leftWants && _leftControllerTracked?cell.Proximity(_leftControllerAnchor):float.PositiveInfinity;
                float right=rightWants && _rightControllerTracked?cell.Proximity(_rightControllerAnchor):float.PositiveInfinity;
                float touch=Mathf.Min(left,right);
                if(touch<best)
                { best=touch; next=i; side=left<right?-1:1; }
            }
            _choiceTouch=side;
            _choiceHover=next;
            if(_rightControllerRay!=null)_rightControllerRay.enabled=false;
            if(_menuCursor!=null)_menuCursor.SetActive(false);
            // A physical Grip edge commits the real cell now. Do not send a
            // delayed mouse release after the hand has already left the cell.
            _p5MenuPointerValid=false;
            if(next<0 || choiceTaken)return true;
            var node=_choices[next];
            var picker=InterfaceManager.GetPanel<Panel_WeaponPicker>();
            if(picker==null || !picker.IsEnabled() || node.Gear==null || node.Gear!=node.Cell.m_GearItem)return true;
            _selectionRight=side>0;
            if(_boundRight==_selectionRight)_armBlend=0;
            _boundRight=!_selectionRight;
            _clearCycle=default;_motionContact=default;
            choiceTaken=true;
            picker.m_SelectedItemIndex=next;
            var key=node.Gear.name;
            BeginPhysicalChoice(node,_selectionRight?_rightControllerAnchor:_leftControllerAnchor);
            node.Cell.OnClick();
            PulseControllerHaptics(_selectionRight,.31f,.05f);
            LoggerInstance.Msg($"VR encounter pickup {key} right={_selectionRight} distance={best:F3} pickerOpen={picker.IsEnabled()}");
            return true;
        }
        catch(Exception ex){ChoiceFallback(ex);return false;}
    }
}
