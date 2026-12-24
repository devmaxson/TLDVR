using System;

using UnityEngine;

using UObject = UnityEngine.Object;



namespace TLDVR.FullBodyTrial

{



    [Serializable] public class Surface {
        public bool fittedCurrent;

        public float[] v,uv,weights,normals;

        public int[] ids,tri,rimLeft,rimRight,source,handTriangles;

    }

    [Serializable] public class BodyData {

        public float[] bones,eye;

        public int[] parents;

        public string[] names;

        public int textureWidth,textureHeight,skinWidth,skinHeight;

        public Surface body,pants;

        public ActorHand[] hands;

    }

    [Serializable] public class ActorHand {

        public int wrist;

        public int[] digits,markers;

        public float[] freeW,propW,propFrame,freePalm,heldPalm,freeRot,heldRot,nativeFrame,curlAxes;

    }

    public static class MeshValues {

        public static Vector3 At(float[] a,int i=0) => new Vector3(a[3*i],a[3*i+1],a[3*i+2]);

        public static Quaternion Q(float[] a,int k=0) => new Quaternion(a[4*k],a[4*k+1],a[4*k+2],a[4*k+3]);

        public static Vector3[] Vectors(float[] a) {

            var v=new Vector3[a.Length/3];

            for(int i=0;i<v.Length;i++)v[i]=At(a,i);

            return v;

        }

        public static GameObject Child(string name,Transform parent,int layer) {

            var o=new GameObject(name);o.layer=layer;o.transform.SetParent(parent,false);return o;

        }

        public static Vector3 Mean(Vector3[] points) {

            Vector3 sum=Vector3.zero;foreach(var p in points)sum+=p;return sum/points.Length;

        }

    }





    public sealed partial class TrialRig : IDisposable {

        readonly BodyData data;

        readonly Surface body;

        readonly Transform[] bones;

        const int GuideCount=7;

        const float BendStart=-.075f, BendEnd=.055f;

        int Guide(int side,int i) => rest.Length+side*GuideCount+i;

        static float GuideDistance(int i) => Mathf.Lerp(BendStart,BendEnd,i/(float)(GuideCount-1));

        Vector3 RestAxis(int side) => (rest[data.hands[side].wrist]-rest[3+3*side]).normalized;

        readonly Vector3[] rest;

        readonly Vector3 eye;

        readonly Transform root;

        readonly GameObject surfaces;

        readonly Mesh bodyMesh,pantsMesh;

        public bool FullBody {get;private set;}

        public float ReachError {get;private set;}

        public Transform Root => root;

        public SkinnedMeshRenderer SkinRenderer {get;private set;}

        public int HandTriangles => fittedHandTriangles ?? body.handTriangles.Length/3;

        public Transform Joint(int index) => bones[index];
        public Transform WristJoint(int side) => bones[data.hands[side].wrist];



        public TrialRig(BodyData definition,Material skin,Material pants,int layer) {

            data=definition;body=data.body;eye=MeshValues.At(data.eye);

            rest=MeshValues.Vectors(data.bones);bones=new Transform[rest.Length+2*GuideCount];

            root=MeshValues.Child("Mackenzie FB11",null,layer).transform;

            try {

                for(int i=0;i<rest.Length;i++){

                    var parent=i==0 ? root : bones[data.parents[i]];

                    bones[i]=MeshValues.Child(data.names[i],parent,layer).transform;

                    bones[i].position=rest[i];

                }

                for(int side=0;side<2;side++){

                    int wrist=data.hands[side].wrist;

                    for(int j=0;j<GuideCount;j++){

                        var guide=MeshValues.Child("Handwurzel "+side+"/"+j,bones[wrist],layer).transform;

                        guide.position=rest[wrist]+GuideDistance(j)*RestAxis(side);

                        bones[Guide(side,j)]=guide;

                    }

                }

                surfaces=MeshValues.Child("Körper und Kleidung",root,layer);

                bodyMesh=Skin(body,skin,layer);pantsMesh=Skin(data.pants,pants,layer);

                SetMode(false);

            }catch{Dispose();throw;}

        }

        Mesh Skin(Surface s,Material material,int layer, string name = null, bool avatar = false) {

            if(!s.fittedCurrent && name is ("GEAR_DeerSkinGloves" or "GEAR_FleeceMittens" or "GEAR_Gauntlets" or "GEAR_ImprovisedMittens" or "GEAR_MittenBlueStripe" or "GEAR_MittenBrownStripe" or "GEAR_Mittens" or "GEAR_RabbitSkinMittens" or "GEAR_SkiGloves" or "GEAR_TacticalGloves" or "GEAR_WorkGloves")) RefitMitten(s);
            var obj=MeshValues.Child("Originaloberfläche",surfaces.transform,layer);

            var m = new Mesh();
            var vertices = MeshValues.Vectors(s.v);
            var visualTriangles = s.tri;
            int visibleNeck = -1;
            if (avatar && wardrobe != null)
            {
                visibleNeck = Array.IndexOf(data.names, "Neck_jnt");
                if (visibleNeck >= 0)
                {
                    RecessFirstPersonNeck(vertices, rest[visibleNeck]);
                    visualTriangles = FirstPersonNeck.Close(vertices, visualTriangles, rest[visibleNeck]);
                }
            }
            m.vertices = vertices;

            var uv=new Vector2[s.uv.Length/2];

            for(int i=0;i<uv.Length;i++)uv[i]=new Vector2(s.uv[2*i],s.uv[2*i+1]);

            m.uv=uv;m.triangles=visualTriangles;

            var w=new BoneWeight[uv.Length];

            for(int i=0;i<w.Length;i++){int k=i*4;w[i]=new BoneWeight {

                boneIndex0=s.ids[k],boneIndex1=s.ids[k+1],boneIndex2=s.ids[k+2],boneIndex3=s.ids[k+3],

                weight0=s.weights[k],weight1=s.weights[k+1],weight2=s.weights[k+2],weight3=s.weights[k+3]};}

            // Replace only the forearm/palm share in the wrist region. UV splits get the

            // same station on the arm. Other influences, including thumb and fingers, keep their weight.

            var ids=new int[4];var values=new float[4];

            bool tracksForearm = avatar || wardrobe?.Draft?.IsUpperGarment(name ?? "") == true;
            for(int i=0;tracksForearm && i<w.Length;i++){

                for(int side=0;side<2;side++){

                    int fore=3+3*side, wrist=data.hands[side].wrist;

                    float amount=0;int count=0;

                    for(int j=0;j<4;j++){

                        int k=i*4+j;float weight=s.weights[k];if(weight<=0)continue;

                        int id=s.ids[k];

                        if(id==fore||id==wrist)amount+=weight;

                        else{ids[count]=id;values[count]=weight;count++;}

                    }

                    if(amount<=0)continue;

                    float d=Vector3.Dot(MeshValues.At(s.v,i)-rest[wrist],RestAxis(side));

                    if(d<BendStart && Array.IndexOf(s.ids,wrist,i*4,4)<0)break;
                    // The fitted BasicGloves palm already has authored palm and
                    // digit weights. Bend the wrist band, excluding the palm.
                    if(name=="GEAR_BasicGloves" && d > .010f) break;

                    float station=Mathf.InverseLerp(BendStart,BendEnd,d)*(GuideCount-1);

                    int left=Mathf.FloorToInt(station);float t=station-left;

                    if(count==3 || t<.00001f || t>.99999f){

                        ids[count]=Guide(side,Mathf.RoundToInt(station));values[count++]=amount;

                    }else{

                        ids[count]=Guide(side,left);values[count++]=amount*(1-t);

                        ids[count]=Guide(side,left+1);values[count++]=amount*t;

                    }

                    for(int j=count;j<4;j++){ids[j]=0;values[j]=0;}

                    for(int x=0;x<3;x++)for(int y=x+1;y<4;y++)if(values[y]>values[x]){

                        (values[x],values[y])=(values[y],values[x]);(ids[x],ids[y])=(ids[y],ids[x]);

                    }

                    w[i]=new BoneWeight{boneIndex0=ids[0],boneIndex1=ids[1],boneIndex2=ids[2],boneIndex3=ids[3],

                        weight0=values[0],weight1=values[1],weight2=values[2],weight3=values[3]};

                    break;

                }

            }

            if(wardrobe!=null && (name is "GEAR_BasicWinterCoat" or "GEAR_BearSkinCoat" or "GEAR_CottonShirt" or "GEAR_CottonHoodie" or "GEAR_CowichanSweater" or "GEAR_DeerSkinCoat" or "GEAR_DownParka" or "GEAR_DownSkiJacket" or "GEAR_DownVest" or "GEAR_FishermanSweater" or "GEAR_HeavyParka" or "GEAR_HeavyWoolSweater" or "GEAR_InsulatedVest" or "GEAR_JacketLeatherFlightA" or "GEAR_LightParka" or "GEAR_MackinawJacket" or "GEAR_MilitaryParka" or "GEAR_MinersJacket" or "GEAR_MooseHideCloak" or "GEAR_PlaidShirt" or "GEAR_QualityWinterCoat" or "GEAR_SkiJacket" or "GEAR_SweaterChristmasA" or "GEAR_TShirtCM" or "GEAR_TacticalJacket" or "GEAR_TeeShirt" or "GEAR_WolfSkinCape" or "GEAR_WoolSweater"
                || name == "GEAR_WoolShirt"
                || (name == "GEAR_JerseyHockeyA" && wardrobe.Actor.actor == "Mackenzie")
                || (name == "GEAR_PremiumWinterCoat" && wardrobe.Actor.actor == "Mackenzie"))) RefitElbows(s,w,name=="GEAR_WolfSkinCape");
            // Use the elbow guides on the private render copy of the bare
            // avatar as well as on clothing to spread forearm rotation.
            if (avatar && wardrobe != null) RefitElbows(s, w, false);
            m.boneWeights=w;

            var bind=new Matrix4x4[bones.Length];

            for(int i=0;i<rest.Length;i++)bind[i]=Matrix4x4.Translate(-rest[i]);

            for(int side=0;side<2;side++)for(int j=0;j<GuideCount;j++)

                bind[Guide(side,j)]=Matrix4x4.Translate(-(rest[data.hands[side].wrist]+GuideDistance(j)*RestAxis(side)));

            if(wardrobe!=null) SetElbowBindPoses(bind);
            m.bindposes=bind;

            m.RecalculateNormals();m.RecalculateBounds();

            if(s.normals!=null&&s.normals.Length==s.v.Length)m.normals=MeshValues.Vectors(s.normals);

            if (visualTriangles.Length != s.tri.Length)
                visualTriangles = FirstPersonNeck.SetCapUv(m, visualTriangles, s.tri.Length,
                    vertices, uv, w, rest[visibleNeck]);

            // The exterior remains skinned normally. When the first-person
            // view crosses the camera-facing collar, the same cloth can also
            // occlude the open interior instead of showing the map through it.
            if (wardrobe != null && (avatar || name == "GEAR_BasicWinterCoat"))
            {
                int length = visualTriangles.Length;
                var triangles = new int[2 * length];
                Array.Copy(visualTriangles, triangles, length);
                for (int i = 0; i < length; i += 3)
                {
                    triangles[length + i] = visualTriangles[i];
                    triangles[length + i + 1] = visualTriangles[i + 2];
                    triangles[length + i + 2] = visualTriangles[i + 1];
                }
                m.SetTriangles(triangles, 0, false);
            }

            m.name = name ?? (s==body ? "Mackenzie Körper und Hände" : "Arbeitshose");

            var r=obj.AddComponent<SkinnedMeshRenderer>();r.sharedMesh=m;r.bones=bones;r.rootBone=bones[0];

            // Sleeves and hand must consume the same late pose in each eye.
            r.forceMatrixRecalculationPerRender=true;
            r.sharedMaterial=material;r.updateWhenOffscreen=true;r.localBounds=new Bounds(Vector3.up,new Vector3(4,4,4));

            if(s==body || avatar) SkinRenderer=r;

            return m;

        }

        // Keep the visible neck away from the eyes when leaning into a collar.
        private static void RecessFirstPersonNeck(Vector3[] vertices, Vector3 baseOfNeck)
        {
            float bottom = baseOfNeck.y - .039f;
            for (int i = 0; i < vertices.Length; ++i)
            {
                var p = vertices[i];
                if (p.y <= bottom) continue;
                float dx = (p.x - baseOfNeck.x) / .14f;
                float dz = (p.z - baseOfNeck.z) / .13f;
                float centre = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((dx * dx + dz * dz - .27f) / .65f));
                p.y -= Mathf.Min(.070f, (p.y - bottom) * .73f) * centre;
                vertices[i] = p;
            }
        }

        public bool TracksMounts { get; private set; }

        public void SetMode(bool full) => SetMode(full,full);

        public void SetMode(bool full, bool trackMounts) {
            TracksMounts=trackMounts;

            FullBody=full;
            if (full || !trackMounts) HideDetachedTorchHand();
            if (!full) ReleaseConnectedBody();
            if (!full && shadowHead!=null) shadowHead.SetActive(false);
            if (!full && collarLiner != null) collarLiner.SetActive(false);
            if (!trackMounts && wardrobe!=null) { returningHand[0]=returningHand[1]=false; supportReady=false; gaitStep=Vector3.zero; gait=Vector3.zero; }

            if(surfaces.activeSelf!=full)surfaces.SetActive(full);

        }

        public bool StandingHeight(float height) => Mathf.Abs(height-eye.y)<=.30f;

        public void Place(Vector3 head,Vector3 forward,float ground) {

            var yaw=Vector3.ProjectOnPlane(forward,Vector3.up);

            if(yaw.sqrMagnitude<.001f)yaw=root.forward;

            var q=Quaternion.LookRotation(yaw.normalized,Vector3.up);

            var delta=q*new Vector3(eye.x,0,eye.z);

            root.SetPositionAndRotation(new Vector3(head.x,ground,head.z)-delta,q);

            ReachError=0;

        }

        static Vector3 StablePole(Vector3 direction,Vector3 preferred,Vector3 alternative) {

            var v=Vector3.ProjectOnPlane(preferred,direction);

            if(v.sqrMagnitude<.00001f)v=Vector3.ProjectOnPlane(alternative,direction);

            return v.normalized;

        }

        internal Vector3? EncounterReachEye;
        // A high cross-body reach can solve through the eyes when the native
        // fall lowers the chest. Guide the reaching shoulder around the head
        // before solving the elbow. Neither wrist, camera nor mesh is moved.
        float CrossReach(Transform clav,Transform upper,Vector3 target,Vector3 outward,float length)
        {
            if(!EncounterReachEye.HasValue)return 0;
            Vector3 view=EncounterReachEye.Value;
            var hand=target-view;
            var weight=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.01f,.115f,-Vector3.Dot(hand,outward))) *
                Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(-.06f,.15f,hand.y)) *
                Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.11f,.26f,Vector3.Dot(hand,root.forward)));
            if(weight<.001f)return 0;
            // The straight shoulder-to-hand segment can miss the eye and
            // still leave no room for an elbow. Preserve a little bend at
            // full extension so the forearm can pass in front of the face.
            var forward=root.forward;
            var glide=forward*Mathf.Clamp(.085f-Vector3.Dot(upper.position-view,forward),0,.22f);
            var remaining=target-upper.position-glide;
            float shorten=Mathf.Clamp(remaining.magnitude-.87f*length,0,.095f);
            clav.position+=Vector3.ClampMagnitude(glide+remaining.normalized*shorten,.233f)*weight;
            return weight;
        }

        internal readonly bool[] UtilityWrist = new bool[2];
    void PositionArm(int slot,Vector3 target,Vector3 palmAlong,bool trackedWrist,bool fitNativePalm) {

            int i=1+slot*3;var clav=bones[i];var upper=bones[i+1];var fore=bones[i+2];

            clav.localRotation=upper.localRotation=fore.localRotation=Quaternion.identity;

            FitArmSegments(slot,target,palmAlong);
            float a=fore.localPosition.magnitude,b=bones[data.hands[slot].wrist].localPosition.magnitude;

            var span=upper.position-clav.position;var to=target-clav.position;float d=to.magnitude;

            if(d<.0001f)return;

            // Follow normal shoulder elevation before solving the elbow.
            // The clavicle keeps its authored length and the wrist target stays fixed.
            var radial = (slot == 0 ? -root.right : root.right);
            float lift = ArmFitMath.ShoulderLift(Vector3.Dot(to/d, radial), Vector3.Dot(to/d, root.up));
            if (lift > 0f)
            {
                var raised = Vector3.RotateTowards(span, root.up * span.magnitude, lift*Mathf.Deg2Rad, 0f);
                clav.rotation = Quaternion.FromToRotation(span, raised) * clav.rotation;
                span = upper.position - clav.position;
            }

            if(Vector3.Distance(target,upper.position)>a+b-.006f) {

                var dir=to/d;float proj=Mathf.Clamp((span.sqrMagnitude+d*d-(a+b-.006f)*(a+b-.006f))/(2*d),-span.magnitude,span.magnitude);

                var side=StablePole(dir,span,root.right);

                var want=dir*proj+side*Mathf.Sqrt(Mathf.Max(0,span.sqrMagnitude-proj*proj));

                float elevated=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.36f,.91f,Vector3.Dot(dir,root.up)));
                float turn = trackedWrist ? Mathf.Lerp(35f, 70f, StockArm[slot]?1f:Mathf.Max(elevated,forwardReachWeight)) : 35f;
                clav.rotation=Quaternion.RotateTowards(Quaternion.identity,Quaternion.FromToRotation(span,want),turn)*clav.rotation;

            }

            var line=target-upper.position;d=line.magnitude;if(d<.0001f)return;

            if (trackedWrist)
            {
                // A reaching shoulder can glide on the chest. Keep both
                // segments at their fitted length, including at maximum reach.
                float baselineDistance = (line + bendingShoulderDisplacements[slot]).magnitude;
                float torsoOffset = Mathf.Max(0f, d - baselineDistance);
                // Restore the forward reach allowance as the arm rises above
                // the shoulder. The forearm, hand and prop retain their scale.
                float verticalReach=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.36f,.91f,Vector3.Dot(line/d,root.up)));
                float shoulderTravel = (a + b) * Mathf.Lerp(.13f, .37f, StockArm[slot]?1f:Mathf.Max(verticalReach,forwardReachWeight)) + torsoOffset;
                if (StockArm[slot]) shoulderTravel += StockShoulderTravel;
                float shortage = Mathf.Clamp(d + .002f - (a + b), 0f, shoulderTravel);
                if (shortage > 0f)
                {
                    clav.position += line * (shortage / d);
                    line = target - upper.position;
                    d = line.magnitude;
                }
            }
            float cross=CrossReach(clav,upper,target,radial,a+b);
            if(cross>0){line=target-upper.position;d=line.magnitude;if(d<.0001f)return;}
            var along=line/d;var hint=root.TransformDirection(new Vector3(slot==1?1:-1,-1f,-.4f));

            var pole=StablePole(along,hint,root.forward);

            // A tracked palm direction also constrains elbow swivel. Pull the elbow toward

            // the relaxed wrist alignment while keeping the lateral, downward shoulder pole.

            var palmarPole=Vector3.ProjectOnPlane(-palmAlong,along);

            // A bounded vector sum stays continuous even as the tracked palm crosses the
            // opposite pole. The outward/downward default always has the larger influence.
            float strength=.67f*Mathf.Clamp01(palmarPole.magnitude/.35f);
            pole=(pole+strength*palmarPole.normalized).normalized;
            var (_, projA, radius) = ArmFitMath.Triangle(a, b, d);
            var centre=upper.position+along*projA;
            float projection=radius*palmarPole.magnitude;
            if(projection>.0001f){
                // Smallest extra swivel which relieves a sharply folded wrist. On the elbow
                // circle the palm/forearm dot product depends only on cos(swivel).
                float preferredBend=fitNativePalm ? 58f : 50f;
                var towards=palmarPole.normalized;
                float required=(b*Mathf.Cos(preferredBend*Mathf.Deg2Rad)-Vector3.Dot(target-centre,palmAlong))/projection;
                float allowed=Mathf.Acos(Mathf.Clamp(required,-1f,1f))*Mathf.Rad2Deg;
                float dot=Mathf.Clamp(Vector3.Dot(pole,towards),-1f,1f);
                float excess=Mathf.Max(0,Mathf.Acos(dot)*Mathf.Rad2Deg-allowed);
                float certainty=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-1f,-.85f,dot));
                float turn=Mathf.Min(excess,40f)*certainty*Mathf.Clamp01(palmarPole.magnitude/.25f);
                if(fitNativePalm)
                {
                    // Swivel the visual elbow on the existing IK circle.
                    // The solved wrist and both segment lengths stay fixed.
                    var forearm = (target - centre - radius * pole).normalized;
                    float bend = Vector3.Angle(forearm, palmAlong);
                    float influence = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(55f, 76f, bend));
                    float direction = Vector3.Dot(Vector3.Cross(pole, towards), along);
                    turn = Mathf.Min(excess, 77f) * influence * certainty * Mathf.Clamp01(palmarPole.magnitude / .26f);
                    pole = Quaternion.AngleAxis(Mathf.Sign(direction) * turn, along) * pole;
                }
                else pole=Vector3.RotateTowards(pole,towards,turn*Mathf.Deg2Rad,0);
            }
            if(cross>0){
                var outFront=StablePole(along,root.forward-.74f*root.up+.88f*radial,radial);
                pole=Vector3.Slerp(pole,outFront,cross).normalized;
            }
            // A cross-body reach can undo the earlier wrist adjustment. For a
        // suspended lamp or a match keep the tracked wrist and lengths fixed,
        // moving only the elbow along its feasible circle.
        if (UtilityWrist[slot] && fitNativePalm && projection > .0001f)
        {
            var toward = palmarPole.normalized;
            float cosine = Mathf.Clamp(Vector3.Dot(pole, toward), -1f, 1f);
            float needed = (b*Mathf.Cos(42f*Mathf.Deg2Rad)-Vector3.Dot(target-centre,palmAlong))/projection;
            float excess = Mathf.Max(0, Mathf.Acos(cosine)-Mathf.Acos(Mathf.Clamp(needed,-1,1)));
            float weight = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(-1f,-.87f,cosine))
                         * Mathf.Clamp01(projection/.043f);
            pole = Vector3.RotateTowards(pole,toward,Mathf.Min(.89f,excess)*weight,0).normalized;
        }
        var elbow=centre+radius*pole;

            upper.rotation=Quaternion.FromToRotation(fore.position-upper.position,elbow-upper.position)*upper.rotation;

            var end=fore.TransformPoint(bones[data.hands[slot].wrist].localPosition);

            fore.rotation=Quaternion.FromToRotation(end-fore.position,target-fore.position)*fore.rotation;

        }



        // The tracked transform and the detached native prop are read-only inputs.

        public void Pose(int slot,Transform tracker,Transform prop,Quaternion[] freeDelta, Vector3? wristOverride=null,
            Quaternion? palmFrame=null, bool nativeSeam=false, Vector3? nativePalmAlong=null) {

            var hand=data.hands[slot];bool held=prop!=null;

            var frame=held ? prop.rotation*MeshValues.Q(hand.propFrame) : palmFrame ?? tracker.rotation;

            var wrist=held ? prop.position+prop.rotation*MeshValues.At(hand.propW) :

                wristOverride ?? tracker.position+frame*MeshValues.At(hand.freeW);

            var palm=frame*MeshValues.Q(held?hand.heldPalm:hand.freePalm);

            int w=hand.wrist;
            bool fitNativePalm = nativePalmAlong.HasValue;
            var along = fitNativePalm ? nativePalmAlong.Value : palm * (rest[hand.digits[6]] - rest[w]).normalized;
            PositionArm(slot,wrist,along,nativeSeam,fitNativePalm);

            // Pronation/supination occurs along the forearm. Assign that axial rotation

            // upstream of the mixed wrist weights, keeping the solved wrist pivot in place.

            var fore=bones[3+3*slot];

            var longAxis=(rest[w]-rest[3+3*slot]).normalized;

            var relative=Quaternion.Inverse(fore.rotation)*palm;

            var axial=Vector3.Project(new Vector3(relative.x,relative.y,relative.z),longAxis);

            var twist=new Quaternion(axial.x,axial.y,axial.z,relative.w);

            if (Quaternion.Dot(twist, twist) > .000001f)
            {
                var trackedForearm = fore.rotation * twist.normalized;
                if (fitNativePalm)
                {
                    // Roll a small share above the elbow. Revolving around
                    // the upper arm's own axis preserves the solved elbow.
                    var upper = bones[2 + 3 * slot];
                    var elbowAxis = fore.position - upper.position;
                    float roll = 2f * Mathf.Atan2(Vector3.Dot(axial, longAxis), relative.w) * Mathf.Rad2Deg;
                    float upperRoll = Mathf.Sin(roll * Mathf.Deg2Rad) * 12f;
                    upper.rotation = Quaternion.AngleAxis(upperRoll, elbowAxis.normalized) * upper.rotation;
                }
                fore.rotation = trackedForearm;
            }

            bones[w].rotation=palm;
            PoseElbowGuides(slot,true,false);

            // Follow a tangent-continuous bend between the two rigid ends. An unbent

            // wrist gives the original straight line exactly. Finger pivots stay on the tracked hand.

            var from=fore.rotation*longAxis;var to=palm*longAxis;

            const float proximal=-BendStart,distal=BendEnd;

            float angle=Vector3.Angle(from,to);

            for(int j=0;j<GuideCount;j++){

                float d=GuideDistance(j);

                float t=(d+proximal)/(proximal+Mathf.Sqrt(Mathf.Max(0,proximal*proximal+(distal-proximal)*(d+proximal))));

                float u=1-t;

                var centre=bones[w].position-proximal*u*u*from+distal*t*t*to;

                var tangent=proximal*u*from+distal*t*to;

                float blend=angle>.01f?Vector3.Angle(from,tangent)/angle:t;

                bones[Guide(slot,j)].SetPositionAndRotation(centre,Quaternion.Slerp(fore.rotation,palm,blend));

            }

            var rotations=held?hand.heldRot:hand.freeRot;

            for(int k=0;k<hand.digits.Length;k++) {

                var delta=held||freeDelta==null?Quaternion.identity:freeDelta[k];

                bones[hand.digits[k]].rotation=frame*delta*MeshValues.Q(rotations,k);

            }

            ReachError=Mathf.Max(ReachError,Vector3.Distance(wrist,bones[w].position));

        }

        public void Dispose(){
            DisposeHeadShadow();

            if(root!=null) {root.gameObject.SetActive(false);UObject.Destroy(root.gameObject);}

            if(bodyMesh!=null)UObject.Destroy(bodyMesh);

            if(pantsMesh!=null)UObject.Destroy(pantsMesh);
            DisposeFittedLayers();

        }

    }

}

