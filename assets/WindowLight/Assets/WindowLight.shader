Shader "TLDVR/WindowLight" {
 Properties {
  _MainTex ("Game surface",2D)="white" {}
  _Emissive ("Stove openings",2D)="black" {}
  _DetailOverlay ("Wood detail",2D)="gray" {}
  _WindowA ("Window A cookie",2D)="black" {}
  _WindowB ("Window B cookie",2D)="black" {}
  _Axis ("Room axes",Vector)=(1,0,0,1)
  _Src ("Source blend",Float)=1
  _Dst ("Target blend",Float)=0
  _Write ("Write Depth",Float)=1
  _Faces ("Culling",Float)=2
  _Surface ("Parameters",Vector)=(0,0,0,0)
  _Test ("Depth test",Float)=4
  _Kind ("Surface",Float)=0
  _Origin ("Cabin origin",Vector)=(0,-501.58,1.05,0)
 }
 SubShader {
 Tags { "RenderType"="Opaque" }
 Pass {
 Blend [_Src] [_Dst]
 ZWrite [_Write]
 ZTest [_Test]
 Cull [_Faces]
 CGPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #pragma target 3.0
 #pragma multi_compile_instancing
 #include "UnityCG.cginc"
 struct app { float4 v:POSITION; float3 n:NORMAL; fixed4 tint:COLOR; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
 struct vary {float4 v:SV_POSITION; float2 uv:TEXCOORD0; float3 p:TEXCOORD1; half3 n:TEXCOORD2; fixed4 tint:COLOR; UNITY_VERTEX_OUTPUT_STEREO };
 sampler2D _MainTex, _Emissive, _DetailOverlay, _WindowA, _WindowB;
 float4 _Axis, _Surface;
 float3 localFrame(float3 q){
   return float3(dot(q.xz,_Axis.xy),q.y,dot(q.xz,_Axis.zw));
 }
 float4 _MainTex_ST, _Origin;
 float _Kind;
 float _TldHubClock;
 float outsideMouth(float3 p){
    float side=dot(p.xz,float2(.819152,-.573576));
    float range=dot(p.xz,float2(.573576,.819152));
    float boundary=7.21+.53*abs(side-.25)+.38*max(0,side-.46);
    return smoothstep(boundary,boundary+.79,range)*smoothstep(-2.01,-1.62,p.y);
 }
 vary vert(app v){
   vary o;
   UNITY_SETUP_INSTANCE_ID(v);
   UNITY_INITIALIZE_OUTPUT(vary,o);
   UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
   if(_Kind==17){
     // Bedroll underside follows the measured ground in its own local frame.
     float x=v.v.x,z=v.v.z;
     v.v.y+=x*(.0496+x*(.0376-.0076*x)+.0549*z-.0095*x*z-.0237*z*z);
   }
   o.tint=v.tint;
   o.v=UnityObjectToClipPos(v.v);
   if(_Kind==24) o.v=float4(v.v.xy*2,0.5,1);
   o.uv=TRANSFORM_TEX(v.uv,_MainTex);
   o.p=localFrame(mul(unity_ObjectToWorld,v.v).xyz-_Origin.xyz);
   o.n=localFrame(UnityObjectToWorldNormal(v.n));
   return o;
 }
 float pool(float3 d,half3 n,float r){
   float s=dot(d,d);
   return (.21+.79*saturate(dot(n,d)*rsqrt(s+.003)))/(1+s*r);
 }
 float shade(float2 p,float2 size){
   float2 x=p/size;
   return saturate(1-dot(x,x));
 }
 // Project the same spot masks as LakeCabinA. Keep them on the receiving
 // surface, with one constant winter daylight direction in the menu.
 float projection(sampler2D cookie,float3 d,float width){
    float2 uv=float2(d.z,d.y-.52*d.x)/width+.5;
    float2 e=abs(uv-.5);
    float2 s=float2(.012,0);
    float4 tap=(tex2D(cookie,uv-s)+tex2D(cookie,uv+s)+
                tex2D(cookie,uv-s.yx)+tex2D(cookie,uv+s.yx))*.25;
    return tap.a*(1-smoothstep(.43,.5,max(e.x,e.y)))*smoothstep(.1,.45,d.x);
 }
 // Advect individual windblown grains in metres on two local weather planes.
 // Fixed cell centres in the moving frame keep both eyes and all frames coherent.
 float snowLane(float2 xy,float clock,float rate,float slope,float pitch,float seed){
   float2 lane=float2(xy.x,xy.y-slope*xy.x);
   lane.x+=rate*clock;
   lane.y+=.038*sin(.97*lane.x+clock*2.35+seed);
   float2 g=lane/float2(pitch,pitch*.45);
   float2 cell=floor(g);
   float3 h=frac(float3(cell.xyx+seed)*float3(.1031,.1030,.0973));
   h+=dot(h,h.yzx+33.33);
   float3 r=frac((h.xxy+h.yzz)*h.zyx);
   float2 d=frac(g)-.5-(r.xy-.5)*float2(.37,.70);
   float2 rad=float2(.156+.154*r.z,.097+.05*r.x);
   return (1-smoothstep(.22,1,length(d/rad)))*(.4+.6*r.z);
 }
 half4 frag(vary i):SV_Target {
   UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
   float3 p=i.p;
   if(_Kind==20){
     // The room behind the screen can change. The display is self-lit, opaque,
     // two-dimensional and independent of gaze, lights and atmospheric fog.
     return half4(tex2D(_MainTex,i.uv).rgb,1);
   }
   if(_Kind==21){
     float2 q=abs((i.uv-.5)*(_Surface.xy+.78));
     float2 corner=q-_Surface.xy*.5+.041;
     float d=length(max(corner,0))+min(max(corner.x,corner.y),0)-.041;
     clip(d+.001);
     float2 spill=max(q-_Surface.xy*.51,0);
     float back=.17*exp(-dot(spill,spill)*22);
     float halo=.22*exp(-max(d,0)*max(d,0)*165);
     float rim=.58*(1-smoothstep(.002,.016,abs(d)));
     float coverage=1-(1-back)*(1-halo)*(1-rim);
     float3 color=lerp(lerp(float3(.475,.717,.929),float3(.549,.773,.945),halo*3),float3(.659,.838,.974),rim);
     return half4(color,coverage);
   }
   if(_Kind==22){
     float along=i.uv.x*_Surface.x;
     // Match the in-world TS3 controller beam. Physical diameter and
     // opacity are independent of depth. Integrate thin subpixel edges.
     float across=(i.uv.y-.5)*.064;
     float aa=max(.00001,fwidth(across)*.5);
     float radius=.0009;
     float cover=saturate((min(across+aa,radius)-max(across-aa,-radius))/(2*aa));
     float fade=smoothstep(.033,.122,along);
     if(_Surface.y>.5)fade*=1-smoothstep(.70,1,i.uv.x);
     return half4(1,1,1,.5*cover*fade);
   }
   if(_Kind==23){
     float3 albedo=tex2D(_MainTex,i.uv).rgb;
     float k=.61+.34*saturate(dot(normalize(i.n),normalize(float3(-.25,.84,-.56))));
     return half4(albedo*k*float3(.96,.975,1),1);
   }
   if(_Kind==24){
     // Leave the optical tracking alone. The room disappears at its boundary.
     return half4(.056,.087,.119,_Surface.x);
   }
   if(_Kind==25){
     float2 xy=float2(dot(p.xz,float2(.819152,-.573576)),p.y);
     float t=_TldHubClock;
     float clock=t+.065*sin(2.07*t)+.024*sin(3.43*t+.9);
     float front=step(.5,_Surface.x);
     float gust=.65+.35*sin(t*2.07+xy.y*1.52+.5*sin(.87*t+xy.x));
     float grains=snowLane(xy,clock,2.38+front*1.41,.21+front*.09,.284+front*.133,front+4.62);
     grains+=.9*snowLane(xy,clock,3.8+front*.6,.264,.51+front*.116,front+9.34);
     float2 drift=float2((xy.x+3.46*clock)*.29,xy.y*.92-.16*xy.x+sin(t)*.18);
     float curl=tex2D(_MainTex,frac(drift*.47)).a;
     float veil=(.11+.31*gust)*curl*(1-front);
     return half4(.972,.99,1,outsideMouth(p)*saturate(veil+grains*(.71+.62*gust)));
   }
   if(_Kind==18 || _Kind==19){
     // Transparent particle pass with depth testing against the actual rock wall.
     // Only permit particles on the exterior side of the entrance.
     float behind=outsideMouth(p);
     half4 snow=tex2D(_MainTex,i.uv);
     float flakes=_Kind==19;
     float squall=.80+.20*sin(_TldHubClock*3.2+p.y*.85)+.16*sin(_TldHubClock*5.7+p.x*.32);
     float a=behind*saturate(squall)*saturate(snow.a*(flakes?2.1:1.16))*saturate(i.tint.a*(flakes?3.5:1.25));
     return half4(.977,.99,1,a);
   }
   float3 n=normalize(i.n);
   float t=_TldHubClock;
   half3 c=tex2D(_MainTex,i.uv).rgb;
   #ifndef UNITY_COLORSPACE_GAMMA
     c=LinearToGammaSpace(c);
   #endif
   float3 col;
   if(_Kind==1){
     // Diffuse daylight over the game's glass. Opaque blinds and muntins occlude this.
     float2 d=float2(abs(p.z)-1.745,p.y-1.81);
     float center=shade(d,float2(.61,.86));
     float sill=shade(d+float2(0,.49),float2(.45,.18));
     float white=shade(d-float2(.04,.31),float2(.36,.25));
     col=float3(.157,.165,.161)*(.39+.61*center)
        +float3(.072,.086,.093)*(white*.89+sill);
     float flakes=snowLane(p.zy,t,3.8,.17,.37,2.1)+snowLane(p.zy,t,5.1,.22,.33,6.1);
     col+=float3(.50,.56,.63)*saturate(flakes)*(.62+.38*center);
   } else if(_Kind>=10){
     float3 v=p,N=n;
     float3 opening=float3(3.47,.56,4.76)-v;
     float3 fire=float3(-.56,-.92,1.51)-v;
     float3 lantern=float3(2.45,-1.448,.92)-v;
     float pulse=1+.09*sin(t*4.73)+.08*sin(t*7.9)+.065*sin(t*2.7);
     float cold=pool(opening,N,.073);
     float outside=smoothstep(3.6,7.2,dot(v.xz,float2(.56,.83)));
     float distance=length(v);
     float3 mist=float3(.465,.59,.68);
     float3 ambient=lerp(float3(.22,.278,.358),float3(1.04,1.08,1.11),outside);
     float3 light=ambient+float3(.656,1.04,1.33)*cold;
     light+=float3(4.0,1.94,.76)*pool(fire,N,1.25)*pulse;
     light+=float3(3.08,1.65,.53)*pool(lantern,N,5.1);
     if(_Kind==10 || _Kind==13){
       half grain=tex2D(_DetailOverlay,i.uv*3).r;
       c*=.96+grain*.08;
       c=saturate(c*1.055-.014);
       float2 bed=v.xz-float2(1.62,1.51);
       float2 uv=mul(float2x2(.208,-.978,.978,.208),bed);
       float2 bedEdge=max(abs(uv)-float2(1.28,.40),0);
       float contact=shade(v.xz-float2(-.56,1.51),float2(.84,.84))+
          .74*(1-smoothstep(.025,.27,length(bedEdge)))+
          .72*shade(v.xz-float2(2.45,.92),float2(.19,.18));
       light*=1-.69*saturate(contact)*step(v.y,-1.08);
     }
     if(_Kind==13) c=lerp(c,float3(.68,.77,.84),.66);
     if(_Kind==14) c=lerp(c,float3(.12,.20,.21),.6);
     col=c*light;
     col+=float3(1,.38,.085)*.22*pulse/(1+dot(fire,fire)*4);
     if(_Kind==11) col+=float3(.46,.13,.01)*pulse*saturate(1-length(fire.xz)*3.0);
     if(_Kind==12) col+=float3(1,.54,.12)*.18*pulse;
     col=lerp(col,mist,smoothstep(5.9,18,distance)*.86);
     if(_Kind==13){
       // Continuous snow tint across adjacent drifts, independent of the seam normals.
       float grain=tex2D(_MainTex,v.xz*.19).r;
       float rise=smoothstep(5.1,10.6,dot(v.xz,float2(.574,.819)));
       col=lerp(float3(.435,.573,.667),float3(.635,.748,.815),rise)
          +.155*(grain-.55)+.05*clamp(v.y+1.88,-1,1);
       // Light and shadow from wind running low over the actual snow surface.
       // This does not project flakes onto the cave interior.
       float lateral=dot(v.xz,float2(.819152,-.573576));
       float range=dot(v.xz,float2(.573576,.819152));
       float wind=t+.065*sin(2.07*t)+.024*sin(3.43*t+.9);
       float u=lateral+wind*3.25;
       float w=range+.076*sin(.96*u+.63*range+t);
       float cloud=tex2D(_DetailOverlay,frac(float2(u*.18,w*.53))).a;
       float soft=tex2D(_DetailOverlay,frac(float2((lateral+wind*2.08)*.12,w*.34))).a;
       float streak=tex2D(_MainTex,float2(.14*u,2.1*w)).r;
       float flurry=saturate(.88*cloud+.46*soft+.72*(streak-.5));
       col=lerp(col,float3(.90,.945,.98),outsideMouth(v+float3(0,.37,0))*flurry*.53);
     }
     if(_Kind==10) col=lerp(col,min(col,float3(.69,.792,.868)),outside);
     if(_Kind==16) col=lerp(float3(.82,.89,.92),float3(.36,.52,.65),saturate(.39+v.y*.061));
     // Snow and spindrift are exterior particle systems, never a texture
     // painted onto the cave shell. The terrain occludes both layers.
   } else if(_Kind==5){
     col=c*float3(.80,.86,.873)*(.85+.15*n.y);
   } else if(_Kind==6){
     col=c*float3(.668,.741,.693)+float3(.056,.076,.085);
     col+=float3(.1,.14,.18)*(.6+.4*sin(2.2*t+3*p.y+5*p.z));
   } else {
     float flicker=1+.048*sin(t*4.73)+.038*sin(t*7.9)+.025*sin(t*2.7);
     if(_Kind==4){
       half grain=tex2D(_DetailOverlay,i.uv*2.52).r;
       c=saturate(c*(.94+.12*grain)*1.13-.054);
     }
     float3 lamp=float3(1.98,1.032,-.69)-p;
     float3 fire=float3(1.46,.53,2.68)-p;
     float3 win=float3(2.27,1.86,sign(p.z)*1.74)-p;
     float3 door=float3(-2.39,1.84,-1.77)-p;
     float3 light=float3(.089,.12,.128)*(.88+.12*n.y);
     light+=float3(.53,.71,.735)*(pool(win,n,.72)+pool(door,n,.79));
     light+=float3(1.43,.93,.47)*pool(lamp,n,5.6)*(.5+.5*flicker);
     light+=float3(1.86,.89,.38)*pool(fire,n,4.15)*flicker;
     float floor=1-smoothstep(.03,.12,p.y);
     float2 edge=float2(2.54,3.54)-abs(p.xz);
     // Do not darken an entire wall because that wall is on the room perimeter.
     float across=lerp(edge.x,edge.y,abs(n.x));
     float occlusion=lerp(.46,1,saturate(smoothstep(.03,.61,across)*smoothstep(.02,.53,p.y)+floor));
     // Floor contact under the stove, chair, trunk, table and bunk.
     float shadow=shade(p.xz-float2(.53,-2.88),float2(1.6,.99))+
        shade(p.xz-float2(2.04,0),float2(1.11,1.28))+
        shade(p.xz-float2(.91,-1.27),float2(.55,.54))+
        shade(p.xz-float2(2.12,1.71),float2(.73,.86))+
        shade(p.xz-float2(1.46,2.68),float2(.66,.68))+
        shade(p.xz-float2(-.76,2.97),float2(1.63,.93));
     occlusion*=1-floor*(.68*saturate(shadow)+.22*(1-saturate(min(edge.x,edge.y)*2.7)));
     float daylight=projection(_WindowA,float3(2.54,1.835,1.685)-p,1.66)
          +projection(_WindowB,float3(2.54,1.835,-1.768)-p,1.61)
          +.25*projection(_WindowA,float3(p.x+2.5,1.835-p.y,-1.781-p.z),1.66);
     light+=daylight*saturate(n.y+.12)*float3(.22,.224,.24);
     // A winter beam meets the lid and the floor between the bunks. Attenuate
     // at the slatted window and preserve dark board seams under the light.
     float u=abs(p.z)-1.715;
     float beam=(1-smoothstep(.33,.51,abs(u)))*saturate(n.y);
     float reach=2.54-p.x;
     float lid=shade(float2(reach-.52,p.y-.675),float2(.50,.18));
     float lane=shade(float2(reach-2.24,u),float2(2.12,.66))*floor;
     float pane=p.z>0?1:.58;
     float sun=beam*pane*(.706*lid+.202*lane);
     light+=float3(1,.735,.57)*sun;
     light+=float3(1.05,.44,.17)*pool(fire,n,2.1)*flicker;
     // Keep the frame brighter than the timber, with a soft transition.
     float3 nearWin=min(abs(win),abs(door));
     float halo=exp(-6*length(max(nearWin-float3(.24,.57,.45),0)));
     light+=float3(.159,.216,.247)*halo;
     light+=float3(.11,.172,.194)*pool(win,n,.63);
     float ceiling=1-.63*smoothstep(2.20,3.68,p.y);
     // Preserve dark painted lines and local colours away from the lamps.
     // Retain the painted seams in the light from the stove.
     float seams=(_Kind==4)?lerp(.58,1,smoothstep(.04,.31,dot(c,float3(.3,.55,.15)))):1;
     col=max(0,c*light*occlusion*ceiling*seams-.009);
     col*=1-.14*smoothstep(.35,2.1,length(lamp))*smoothstep(.35,2.3,length(fire));
     // Small lighting accents confined to the actual fixture meshes.
     col+=float3(1,.51,.17)*(.132/(1+dot(lamp,lamp)*32)+.064*flicker/(1+dot(fire,fire)*12));
     col+=float3(.056,.05,.058)*halo;
     float3 sill=float3(2.39,1.235,sign(p.z)*1.715)-p;
     float bloom=shade(sill.yz,float2(.28,.50))*saturate(1-abs(sill.x)*2.65);
     col+=float3(.146,.136,.14)*bloom;
     col+=float3(.064,.037,.026)*sun;
     // Pot contact and a short soft shadow away from the glass.
     float baseShade=shade(p.xz-float2(2.13,1.64),float2(.226,.193));
     float cast=shade(p.xz-float2(1.984,1.626),float2(.303,.151));
     col*=1-.84*saturate(baseShade+.72*cast)*saturate(n.y)*(1-smoothstep(.024,.068,abs(p.y-.672)));
     if(_Kind==2) col+=float3(1,.54,.12)*.18*flicker;
     if(_Kind==3){
        half4 ember=tex2D(_Emissive,i.uv);
        float heat=max(ember.r,max(ember.g,ember.b));
        float dance=.69+.22*sin(t*9.24+p.x*44-p.y*18)+.09*sin(t*14.77+p.z*32);
        // Light the vents of the closed cast-iron door. The original emissive
        // texture alone only catches the top slit on the unlit prefab.
        float2 door=p.xz-float2(1.46,2.68);
        float across=dot(door,float2(.84805,-.52992));
        float depth=dot(door,float2(-.52992,-.84805));
        float border=(1-smoothstep(.115,.155,abs(across)))*(1-smoothstep(.085,.12,abs(p.y-.525)));
        float panel=border*smoothstep(.155,.218,depth);
        float shadow=1-smoothstep(.098,.26,dot(c,float3(.3,.55,.15)));
        float vents=panel*shadow;
        float flick=.5+.5*sin(p.y*44-t*11+1.9*sin(across*36+t*4));
        col+=heat*float3(8,3.64,1.09)*dance;
        col+=vents*float3(1.42,.39,.066)*(.62+.52*dance+.5*flick);
        col+=panel*float3(.24,.062,.015)*dance;
     }
   }
   #ifndef UNITY_COLORSPACE_GAMMA
     col=GammaToLinearSpace(saturate(col));
   #endif
   return half4(col,(_Kind==12 || _Kind==2)?.34:1);
 }
 ENDCG
 }
 }
 Fallback Off
}
