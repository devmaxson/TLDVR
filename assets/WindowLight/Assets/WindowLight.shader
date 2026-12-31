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
   if(_Kind==26){
     // Vertices arrive in metres, relative to the cabin. The four corners of
     // a flake share a seed and an origin. Only the final projection uses an eye.
     float3 centre=v.v.xyz;
     float3 seed=v.n*.5+.5;
     float t=_TldHubClock;
     float pulse=t+.135*sin(1.69*t)+.062*sin(3.21*t+seed.z);
     float depth=saturate((abs(centre.x)-3.62)/6.83);
     // A travelling front crosses the three windows. All positions are
     // cabin-relative, including crosswind. Never seed by eye or pixel.
     float gust=t*.94+depth*4.12+seed.x*1.72;
     float wind=(3.84+2.82*seed.y+.42*depth)*pulse+.74*sin(gust);
     float drop=(.72+1.23*seed.x)*t;
     centre.z=24*frac((centre.z-wind)/24+.5)-12;
     float updraft=.17*sin(centre.z*.88+seed.x*29+centre.x*.94+1.57*t);
     centre.y=6*frac((centre.y-drop+updraft+1)/6)-1;
     centre.x+=.44*sin(gust+centre.z*.24)+.19*sin(t*2.7+seed.z*16);
     centre.y+=.13*cos(gust*1.28+seed.z*4);
     float2 corner=2*v.uv-1;
     float radius=(.007+.014*seed.z*seed.z)*(1.14+.16*depth);
     float close=1-smoothstep(3.3,6.35,abs(centre.x));
     float2 streak=float2(1,.135+.16*seed.x+.105*sin(.88*centre.z+seed.x*29+centre.x*.94+1.57*t));
     centre.zy+=radius*(corner.x*streak*(1.46+1.28*seed.y+1.24*close)+corner.y*float2(-streak.y,streak.x));
     v.v.xyz=centre;
     o.tint=half4(seed,1);
   }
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
 float windGrain(float2 uv){
   float2 tile=floor(uv);
   float2 t=frac(uv);
   t=t*t*(3-2*t);
   // Multiples of 1/256 give neighbouring cells the same corner seed
   // even when a shared corner is evaluated in a different order.
   float4 seed=dot(tile,float2(37.7109375,139.4296875))+float4(0,37.7109375,139.4296875,177.140625);
   float4 v=frac(sin(seed)*12546.7);
   return lerp(lerp(v.x,v.y,t.x),lerp(v.z,v.w,t.x),t.y);
 }
 half4 frag(vary i):SV_Target {
   UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
   float3 p=i.p;
   if(_Kind==26){
     float2 w=2*i.uv-1;
     float shape=saturate(1-dot(w,w));
     float edge=saturate((11.98-abs(p.z))*1.6)*saturate(min(p.y+1,5-p.y)*1.85);
     float pulse=.5+.5*sin(p.y*1.35+.65*p.z+_TldHubClock*2.9+.51*p.x);
     float sheet=.78+.62*pulse;
     // Thin, intermittent outer veils leave the silhouettes visible.
     float veil=smoothstep(3,10.5,abs(p.x));
     float opacity=(.63+.37*i.tint.z)*shape*edge*sheet*(1-.42*veil);
     return half4(.86,.928,.985,saturate(opacity));
   }
   if(_Kind==27 || _Kind==28 || _Kind==29){
     // Depth-tested sky, evergreens and veils of spindrift at distinct distances.
     float t=_TldHubClock;
     float breeze=.5+.5*sin(p.z*.49+t*1.79+.52*sin(.82*t+p.y));
     float3 air=lerp(float3(.55,.65,.735),float3(.28,.387,.494),smoothstep(.15,4.2,p.y));
     air+=breeze*.052;
     float alpha=1;
     if(_Kind==28){
       half4 tree=tex2D(_MainTex,i.uv);
       clip(tree.a-.4);
       float mist=saturate(.34+.054*(abs(p.x)-4.5)+breeze*.15);
       float brightness=.24+.36*saturate(i.n.y)+.4*tree.g;
       air=lerp(float3(.11,.20,.25)*brightness,air,mist);
     }else if(_Kind==29){
       float2 q=float2((p.z+3.46*t)*.084,p.y*.31-.086*p.z+sin(t)*.12);
       float mist=tex2D(_MainTex,frac(q+abs(p.x)*.71)).a;
       float swirl=windGrain(q*float2(6.7,2.2)+float2(.19*t,-.26*t));
       float plume=windGrain(q*float2(4,1)+.46*swirl);
       alpha=saturate((.27*mist+.47*plume*plume)*(.51+1.23*breeze));
       air=float3(.83,.885,.92);
     }
     #ifndef UNITY_COLORSPACE_GAMMA
       air=GammaToLinearSpace(saturate(air));
     #endif
     return half4(air,alpha);
   }
   if(_Kind==31){
     float edge=smoothstep(.00,.09,min(i.uv.x,1-i.uv.x));
     float2 weave=i.uv*float2(23,7);
     float2 aa=1-smoothstep(.15,.55,fwidth(weave));
     float grain=dot(sin(weave*6.283),aa)*.028;
     float folded=.66+.24*edge+.055*sin(i.uv.y*.78);
     return half4(float3(.81,.758,.633)*(folded+grain),1);
   }
   if(_Kind==36){
     // Inventory models keep their own texture. Use a soft key for the
     // small previews without changing the lighting of the scene.
     half4 texel=tex2D(_MainTex,i.uv);
     clip(texel.a-.13);
     float3 n=normalize(i.n);
     float3 l=normalize(float3(-.25,.78,-.56));
     float3 base=texel.rgb;
     #ifndef UNITY_COLORSPACE_GAMMA
       base=LinearToGammaSpace(max(0,base));
     #endif
     // Preserve the weave's black point. A weak sky fill keeps dark slots readable.
     float sky=saturate(.5+.5*n.y);
     float diffuse=.57+.17*sky+.20*saturate(dot(n,l));
     float3 cloth=saturate(base*diffuse*lerp(1.0,.78,_Surface.x));
     #ifndef UNITY_COLORSPACE_GAMMA
       cloth=GammaToLinearSpace(saturate(cloth));
     #endif
     return half4(cloth,1);
   }
   if(_Kind==34){
     // Vertex colours identify the cut panels, trim and bindings.
     float2 mm=i.uv*1000;
     float noise=windGrain(mm*.26);
     float stain=windGrain(mm*.021+.13*noise);
     float woven=sin(mm.x*1.95)*sin(mm.y*1.72);
     float visible=saturate(1.3-max(fwidth(mm.x),fwidth(mm.y))*.35);
     float exposure=.82+.17*stain+.115*noise+.038*woven*visible;
     float light=.84+.15*dot(normalize(i.n),normalize(float3(-.25,.78,-.31)));
     return half4(i.tint.rgb*exposure*light,1);
   }
   if(_Kind==35){
     float2 q=abs(i.uv-.5)*_Surface.xy;
     float2 d=q-_Surface.xy*.5+.011;
     float sd=length(max(d,0))+min(max(d.x,d.y),0)-.011;
     float a=max(.0004,fwidth(sd));
     float edge=1-smoothstep(-a,a,sd);
     float inner=1-smoothstep(-.0022-a,-.0022+a,sd);
     float dots=step(.49,frac(155*(q.x+q.y)));
     float hover=_Surface.z;
     float3 border=lerp(float3(.41,.44,.433),float3(1,.714,.314),hover);
     float3 dark=lerp(float3(.069,.09,.109),float3(.209,.171,.124),hover);
     float3 fill=dark+windGrain(i.uv*12)*.032;
     float h=lerp(.45+.5*dots,1.0,hover);
     float arrow=0;
     if(abs(_Surface.w)>.5){
        float2 r=(i.uv-.5)*float2(_Surface.w,1);
        arrow=1-smoothstep(.034,.083,abs(r.x-.118+.87*abs(r.y))+.94*max(0,abs(r.y)-.24));
     }
     return half4(lerp(lerp(fill,border,h*(1-inner)),border*1.34,arrow),edge);
   }
   if(_Kind==33){
     // Each eye intersects one horizontal plane. Looking away from the floor
     // falls to black without a screen-space horizon or a line at the edges.
     float3 eye=_WorldSpaceCameraPos.xyz-_Origin.xyz;
     float3 ray=normalize(p-eye);
     float depth=max(.12,eye.y)/max(.02,-ray.y);
     float2 floorXZ=eye.xz+ray.xz*depth;
     float2 flow=floorXZ+float2(_Surface.x*.055,0);
     float drift=windGrain(flow*float2(.45,1.52));
     float mist=windGrain(flow*float2(1.65,4.35)+drift*.52);
     float detail=windGrain(floorXZ*float2(7,29)+drift*4);
     float distanceFade=1-smoothstep(1.2,5.4+1.5*drift,length(floorXZ));
     // The widest learning surface subtends 19.4 degrees below level.
     // Start the rising veil below its lower corners, including neck sway.
     float soft=smoothstep(.365,.565,-ray.y);
     float snow=(.048+.025*detail+.047*drift+.04*mist)*distanceFade;
     float fog=(.025+.055*drift)*smoothstep(1.28,3.8,depth)*(1-smoothstep(3,9,depth));
     return half4(float3(.64,.80,1)*(snow+fog)*soft*_Surface.y,1);
   }
   if(_Kind==32){
     float2 q=abs(i.uv-.5)*_Surface.xy;
     float2 d=q-_Surface.xy*.5+_Surface.z;
     float sd=length(max(d,0))+min(max(d.x,d.y),0)-_Surface.z;
     float alpha=1-smoothstep(-fwidth(sd),0,sd);
     return half4(.007,.012,.014,_Surface.w*alpha);
   }
   if(_Kind==37){
     // The uncovered area of the bandage. Axial stripes become real cloth
     // at the actual angular position of the roll, in either direction.
     float across = i.uv.x;
     float turns=i.uv.y;
     float seam=smoothstep(.03,.13,min(across,1-across));
     float tip=smoothstep(0,.044,min(turns,3-turns));
     float remain=smoothstep(_Surface.x-.012,_Surface.x+.018,turns);
     float dash=.86+.14*cos(turns*25.13274);
     return half4(lerp(float3(.21,.76,1),float3(.12,.49,.93),seam),
         remain*tip*(.58-.36*seam)*_Surface.y*dash);
   }
   if(_Kind==38){
     // Independent, depth-safe progress indicator at the existing food anchor.
     float2 q=i.uv-.5;
     float d=length(q);
     float a=frac(atan2(q.x,q.y)/6.2831853+1);
     float aa=max(.004,.6*fwidth(d));
     float ring=1-smoothstep(.016-aa,.016+aa,abs(d-.403));
     float disc=1-smoothstep(.43-aa,.43+aa,d);
     float2 p=q;
     p.x-=.09;
     float strip=max(abs(p.x)-.123,abs(p.y+.035)-.093);
     float roll=length(q+float2(.094,0))-.129;
     float edge=min(strip,roll);
     float mark=1-smoothstep(-aa,aa,edge);
     float crossCut=min(max(abs(p.x)-.018,abs(p.y+.034)-.064),max(abs(p.x)-.06,abs(p.y+.034)-.018));
     mark*=smoothstep(-aa,aa,min(crossCut,roll+.08));
     float lit=max(mark,ring*(a<_Surface.x?1:.24));
     return half4(lerp(float3(.013,.025,.038),float3(.97,.98,1),lit),max(disc*.56,lit)*_Surface.y);
   }
   if(_Kind==30){
     // Continuously animated stroke and eight gaps, antialiased at the
     // projected size of this eye. The mask is independent of panel aspect.
     float2 v=i.uv-.5;
     float r=length(v);
     float a=atan2(v.y,v.x+.000001);
     float edge=max(.003,.71*fwidth(r));
     float inner=.39*(1-_Surface.x);
     float stroke=min(.39-r,r-inner);
     float gap=abs(cos(4*a))-_Surface.y;
     if(_Surface.y>0)stroke=min(stroke,gap*r*.25);
     float outline=smoothstep(-.018-edge,-.018+edge,stroke);
     float white=smoothstep(-edge,edge,stroke);
     return half4(lerp(float3(.018,.031,.044),float3(.88,.932,.967),white),outline*_Surface.z);
   }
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
     // Stationary edge frost only. All falling snow is rendered outside.
     col=lerp(float3(.76,.84,.87),float3(.54,.62,.65),center);
     #ifndef UNITY_COLORSPACE_GAMMA
       col=GammaToLinearSpace(col);
     #endif
     return half4(col,.045+.16*(1-center)+.075*sill+.04*white);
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
