using System;
using System.IO;
using System.Linq;
using System.Text;
namespace TLDVR.Core;

// No Unity types or savegame dependencies. Numeric steps keep the UI, persistence
// and actual runtime value in agreement, including under non-English locales.
internal sealed class VrTurn
{
    private bool armed;
    private float pending;
    private int previous;
    internal void Reset(){armed=false;pending=0;previous=0;}
    internal float Advance(float x,float y,float dt,int mode,int angle,int speed)
    {
        if(mode==0 || !float.IsFinite(x+y+dt) || dt<=0 || dt>.20f){Reset();return 0;}
        if(MathF.Abs(x)<.35f && MathF.Abs(y)<.45f){armed=true;previous=0;}
        int direction=MathF.Abs(x)>.80f && MathF.Abs(y)<.65f?Math.Sign(x):0;
        if(direction!=0 && (armed || previous==-direction)){
            armed=false;previous=direction;
            if(pending==0)pending=direction*angle;
        }
        float delta=mode==1?pending:Math.Clamp(pending,-dt*speed,dt*speed);
        pending-=delta;
        return delta;
    }
}

internal sealed class VrPreferences
{
    internal static readonly int[][] Steps = {
        new[]{0,1}, new[]{50,75,100,125,150}, new[]{0,25,50,75,100},
        new[]{85,100,115,125}, new[]{140,160,180,200}, new[]{70,100,135},
        new[]{0,1,2},new[]{0,1,2},new[]{30,45,60,90},new[]{180,240,300,360},new[]{0,1},new[]{0,1},new[]{0,10,15,20,25,30,35,40,45,50},new[]{0,25,50,75,100},
        new[]{0,1},new[]{0,1},new[]{0,2,4,7,10,15},new[]{0,1},new[]{0,1},new[]{0,1}
    };
    static readonly string[] Names={"body","turn","haptics","panel","distanceCm","beam","room","rotation","angle","stepSpeed","heading","dot","deadzone","smoothing","menuStick","radialStick","reachCm","tapActions","stamina","distanceGrab"};
    static readonly int[] Defaults={0,100,100,100,160,100,0,0,45,240,0,1,0,50,0,0,0,0,0,0};
    internal float Deadzone(float standard)=>values[12]==0?standard:values[12]/100f;
    internal float StickMagnitude(float length,float standard)
    {
        float zone=Deadzone(standard);
        return !float.IsFinite(length)||length<=zone ? 0f : (MathF.Min(length,1f)-zone)/(1f-zone);
    }
    internal bool MenuAssist=>values[14]!=0 && !ViewOnly;
    internal bool RadialStick=>values[15]!=0 && !ViewOnly;
    internal float ReachExtra=>ViewOnly?0f:values[16]*.01f;
    internal bool TapActions=>values[17]!=0 && !ViewOnly;
    internal bool HandStamina=>values[18]!=0 && !ViewOnly;
    internal bool DistanceGrab=>values[19]!=0 && !ViewOnly;
    // The usual dead zone stays in force. Only discrete menu navigation
    // reaches full strength sooner. Do not apply to movement or scroll.
    internal float MenuGain(float magnitude) => !MenuAssist || !float.IsFinite(magnitude) || magnitude<=0f
        ? 1f : MathF.Min(1f/.65f,1f/magnitude);
    internal bool ShowInteractionDot=>values[11]!=0;
    readonly int[] values;
    internal VrPreferences():this(Defaults){}
    private VrPreferences(int[] seed){values=(int[])seed.Clone();}
    internal int this[int row] => values[row];
    internal bool Seated, ViewOnly;
    internal int StandingMm, SeatedMm;
    internal int ReferenceMm=>Seated?SeatedMm:StandingMm;
    internal void Measure(float y) {
        if(!float.IsFinite(y)||y<.60f||y>2.25f)throw new ArgumentOutOfRangeException(nameof(y));
        int mm=(int)MathF.Round(y*1000);
        if(Seated)SeatedMm=mm;else StandingMm=mm;
    }
    internal VrPreferences Copy()=>new(values){Seated=Seated,ViewOnly=ViewOnly,StandingMm=StandingMm,SeatedMm=SeatedMm};
    internal void ResetClassic()
    {
        foreach(int k in Rows())values[k]=Defaults[k];
        // Preserve the measured sitting and standing heights and current posture.
    }
    internal int Index(int row)=>Array.IndexOf(Steps[row],values[row]);
    internal bool Same(VrPreferences b)=>b!=null && Seated==b.Seated && ViewOnly==b.ViewOnly && StandingMm==b.StandingMm && SeatedMm==b.SeatedMm && values.SequenceEqual(b.values);
    internal void Next(int row,int direction)
    {
        var levels=Steps[row];
        int i=Index(row)+Math.Sign(direction);
        values[row]=levels[(i+levels.Length)%levels.Length];
    }
    internal void SetSwitch(int row,bool on)
    {
        if(Steps[row].Length!=2)throw new ArgumentOutOfRangeException(nameof(row));
        values[row]=on?1:0;
    }
    internal string Encode()=> "TLDVR-OPTIONS 7\n"+(Seated?"1":"0")+" "+StandingMm+" "+SeatedMm+" "+(ViewOnly?"1":"0")+"\n"+string.Join("\n",Names.Select((name,i)=>name+"="+values[i].ToString(System.Globalization.CultureInfo.InvariantCulture)))+"\n";
    internal static VrPreferences Parse(string text)
    {
        var lines=text.Replace("\r","").TrimEnd('\n').Split('\n');
        var p=new VrPreferences();
        bool latest=lines[0]=="TLDVR-OPTIONS 7";
        bool previous=latest || lines[0]=="TLDVR-OPTIONS 6";
        bool extended=previous || lines[0]=="TLDVR-OPTIONS 5";
        bool current=extended || lines[0]=="TLDVR-OPTIONS 4";
        int count=latest?Names.Length:previous?19:extended?14:current?11:10;
        if(current || lines[0]=="TLDVR-OPTIONS 3"){
            if(lines.Length!=count+2)throw new InvalidDataException("options length");
            var height=lines[1].Split(' ');
            if(height.Length!=(current?4:3)||height[0] is not ("0" or "1")|| (current && height[3] is not ("0" or "1")) ||
              !int.TryParse(height[1],out p.StandingMm)||!int.TryParse(height[2],out p.SeatedMm)||
              (p.StandingMm!=0 && p.StandingMm is <600 or >2250)||
              (p.SeatedMm!=0 && p.SeatedMm is <600 or >2250))throw new InvalidDataException("height profile");
            p.Seated=height[0]=="1";
            p.ViewOnly=current && height[3]=="1";
            lines=lines.Skip(1).ToArray();lines[0]="TLDVR-OPTIONS 2";
        }
        bool legacy=lines[0]=="TLDVR-OPTIONS 1";
        var keys=legacy?new[]{"body","turn","haptics","panel","distanceCm","beam","cave","glow","ambience"}:Names.Take(count).ToArray();
        if(lines.Length!=keys.Length+1 || (!legacy && lines[0]!="TLDVR-OPTIONS 2"))throw new InvalidDataException("options version or length");
        int mask=0;
        for(int i=1;i<lines.Length;i++){
            var fields=lines[i].Split('=');
            int k=Array.IndexOf(keys,fields[0]);
            if(k<0 || (mask&(1<<k))!=0 || fields.Length!=2 ||
                !int.TryParse(fields[1],System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out int v)
                || (legacy && k>=6 ? v!=0 && v!=1 : !Steps[k].Contains(v)))throw new InvalidDataException("invalid VR setting");
            mask|=1<<k;
            if(!legacy || k<7)p.values[k]=v;
        }
        return p;
    }
    internal void Write(string path)
    {
        if(string.IsNullOrEmpty(path))throw new IOException("No writable options profile");
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            File.WriteAllText(temp,Encode(),new UTF8Encoding(false));
            if(!Same(Parse(File.ReadAllText(temp))))throw new IOException("options verification");
            if(File.Exists(path))File.Replace(temp,path,path+".bak");
            else File.Move(temp,path);
        }
        finally { if(File.Exists(temp))File.Delete(temp); }
    }

    internal bool IsSlider(int k)=>k is 1 or 2 or 3 or 4 or 5 or 13 or 16;
    internal void Slide(int k,float fraction){
        if(!IsSlider(k) || !float.IsFinite(fraction))return;
        var s=Steps[k];
        values[k]=s[(int)MathF.Round(Math.Clamp(fraction,0,1)*(s.Length-1))];
    }
    internal int[] Rows()
    {
        if(ViewOnly)return new[]{3,4,6,10,11};
        int[] movement=values[7] switch{
            1=>new[]{0,7,8},
            2=>new[]{0,7,8,9},
            _=>new[]{0,7,1}
        };
        return movement.Concat(new[]{2,3,4,5,6,19,16,17,11,12,14,15,13,18}).ToArray();
    }
    internal const int First=153, Pitch=27, Center=627, Span=226;
    internal static int RowY(int index,int count)=>count==5?165+index*53:First+index*Pitch;
    internal const int FooterY=673, FooterHeight=61;
    internal static int FooterWidth(int width)=>width+20;
    internal static int Hit(float x,float y,int[] rows)
    {
        if(x<0 || x>1280 || y<0 || y>720)return 0;
        if(x>=861 && x<=1211){
            if(y>=378 && y<439)return 5;
            if(y>=449 && y<510)return 6;
            if(y>=520 && y<580)return 7;
        }
        // Match the visible edges, including the border of each button.
        if(MathF.Abs(y-FooterY)<=FooterHeight*.5f){
            if(MathF.Abs(x-156)<=FooterWidth(204)*.5f)return 2;
            // Adjacent decorative borders overlap. Split that strip at its midpoint.
            if(x<1113 && MathF.Abs(x-1026)<=FooterWidth(162)*.5f)return 3;
            if(MathF.Abs(x-1185)<=FooterWidth(132)*.5f)return 4;
        }
        if(y>=47 && y<=109 && x>=81 && x<=250)return 4;
        int pitch=RowY(1,rows.Length)-RowY(0,rows.Length);
        int i=(int)MathF.Floor((y-RowY(0,rows.Length)+pitch*.5f)/pitch);
        if(i<0 || i>=rows.Length || x<99 || x>825)return 0;
        return 10+rows[i];
    }

}
