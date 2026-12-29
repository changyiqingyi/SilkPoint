$ErrorActionPreference='Stop'
$src=Join-Path $PSScriptRoot '..\src'
$test=@'
using System;
using SilkPoint;

public static class OverdriveTests {
    static void Check(bool expected,string what){
        if(!expected)throw new Exception(what);
    }
    public static void Run(){
        string[] order={"","234","431","241","231"};
        for(int main=1;main<=4;main++){
            int mask=0;
            for(int id=1;id<=4;id++){
                int slot=OverdriveCycle.Slot(main,id);
                if(main==id){Check(slot==-1,"main also a support");continue;}
                Check(slot>=0 && slot<3,"slot outside formation");
                Check(id!=3 || slot==1,"off-center laser");
                Check(order[main][slot]-48==id,"wrong support order");
                mask|=1<<slot;
            }
            Check(mask==7,"overlapping supports");
        }
        var bell=new WeaverBell();
        Check(!bell.Claim(false),"free shield before Bind");
        bell.Bind(false);
        Check(!bell.Claim(false),"other primary got a shield");
        bell.Bind(true);
        Check(!bell.Claim(true) && bell.Pending,"took ownership of native bell");
        Check(bell.Claim(false) && !bell.Claim(false),"shield should activate exactly once");
        bell.Bind(true);
        Check(bell.Claim(false),"no new shield after second successful Bind");
        bell.Bind(true);bell.Clear();
        Check(!bell.Claim(false),"pending shield survived switch or expiry");
        for(int ms=0;ms<450;ms++)Check(WeaverMotion.ShowRapid(true,ms*.001f),"gun blink on hold");
        Check(!WeaverMotion.ShowRapid(false,.16f) && !WeaverMotion.ShowRapid(true,.55f),"gun never lowered");
        Check(WeaverMotion.Frame(WeaverTiming.Windup,7)==6,"wrong hold frame");
        for(int n=0;n<15;n++){
            Check(WeaverMotion.Flash(0,3,12) && WeaverMotion.Flash(.18f,3,12),"flash missing");
            Check(!WeaverMotion.Flash(.30f,3,12) && WeaverMotion.ShowRapid(true,.399f),"hold lost between flashes");
        }
        Check(WeaverMotion.RapidBrace(0)==0 && WeaverMotion.RapidBrace(.065f)>.7f,"missing recoil");
        Check(WeaverMotion.RapidBrace(.32f)==0 && WeaverMotion.RapidBrace(.45f)==0,"pose snaps on reset");
        float previous=0;
        for(int ms=1;ms<=450;ms++){
            float lean=WeaverMotion.RapidBrace(ms/1000f);
            Check(lean>=0 && lean<=.781f && Math.Abs(lean-previous)<.02f,"recoil range");
            Check(ms<=65?lean>=previous:lean<=previous,"recoil oscillation");
            previous=lean;
        }
        var normal=new FireCycle();
        normal.Fired(0,3);
        Check(!normal.Due(.399f) && normal.Due(.40f),"ordinary shot cooldown changed");
        var assist=new OverdriveCycle();
        assist.Begin();
        Check(assist.BeamLead(true)<0 && assist.TryAssist(3,1,true),"delayed initial beam");
        Check(WeaverMotion.SupportArc(0,-1).alpha==1,"missing instant support flash");
        Check(WeaverMotion.SupportArc(.2f,-1).alpha==0,"idle arc did not clear");
        assist.Advance(1.35f);
        float lead=assist.BeamLead(true);
        Check(Math.Abs(lead-.15f)<.001 && assist.BeamLead(false)<0,"support windup gate");
        Check(WeaverMotion.SupportArc(1.35f,lead).alpha>0,"missing normal support windup");
        Check(!assist.TryAssist(3,1,true),"glow fired early");
        assist.Advance(.15f);
        Check(assist.TryAssist(3,1,true),"glow delayed beam");
        assist.Drive(4,true);
        assist.PrimaryFired(3);
        assist.Advance(.8f);assist.Drive(4,true);
        Check(Math.Abs(assist.BeamLead(true)-.2f)<.001,"storm glow out of sync");
        assist.Stop();
        Check(assist.BeamLead(true)<0,"orphan glow");
        var rapid=new FireCycle();
        Check(WeaverMotion.RapidArc(0,false).alpha==1,"no opening flash");
        Check(WeaverMotion.RapidArc(.14f,true).alpha==0,"no release fade");
        Check(WeaverMotion.RapidArc(.32f,false).alpha==0,"ring after release");
        Check(WeaverMotion.RapidArc(.32f,true).alpha>0,"ring missing on hold");
        Check(WeaverMotion.RapidArc(.45f,true).frame==.5f,"ring not ready before next shot");
        for(int ms=0;ms<600;ms++){
            var arc=WeaverMotion.RapidArc(ms/1000f,true);
            Check(arc.alpha>=0 && arc.alpha<=1 && arc.frame>=0 && arc.frame<1,"invalid ring sample");
        }
        int bursts=0;
        for(int ms=0;ms<6000;ms++){
            float t=ms/1000f;
            if(!rapid.Due(t))continue;
            rapid.Fired(t,3,true);bursts++;
            Check(!rapid.Due(t+.449f) && rapid.Due(t+.45f),"laser cooldown bypass");
        }
        Check(bursts==14,"laser cadence");
        var c=new OverdriveCycle();
        Check(!c.Active && c.Remaining==0 && !c.TryAssist(3,1,true),"inactive");
        foreach(int fps in new[]{30,60,90,120,144,165,240}){
            for(int main=1;main<=4;main++){
                var count=new int[5];
                c.Begin();
                for(int frame=0;frame<fps*6;frame++){
                    Check(c.Active && c.Remaining>0,"expired early");
                    c.Drive(main,true);
                    if(main==4 && frame>=fps*2)Check(c.Rate==1.5,"storm not full");
                    if(main!=4)Check(c.Rate==1,"storm on wrong primary");
                    for(int i=1;i<=4;i++){
                        if(c.TryAssist(i,main,true))count[i]++;
                        Check(!c.TryAssist(i,main,true),"double emission on same frame");
                    }
                    c.Advance(1f/fps);
                }
                Check(!c.Active && c.Remaining==0,"expired late");
                for(int i=1;i<=4;i++){
                    int expected=i==main?0:main==4?new[]{0,29,11,6,0}[i]:new[]{0,20,8,4,60}[i];
                    Check(count[i]==expected,$"{fps}fps main={main} gun={i} fired={count[i]} expected={expected}");
                }
            }
        }
        c.Begin();
        c.Advance(.75f);c.Drive(4,true);
        Check(c.Rate==1.25,"storm midpoint");
        c.Advance(.75f);c.Drive(4,true);
        Check(c.Rate==1.5,"storm max");
        c.Begin();c.Drive(4,true);
        Check(c.Rate==1.5 && c.Elapsed==0,"refresh lost storm");
        c.Advance(0);c.Drive(4,false);
        Check(c.Rate==1.5,"pause lost storm");
        c.Advance(.375f);c.Drive(4,false);
        Check(c.Rate==1.25,"coast midpoint");
        c.Advance(.375f);c.Drive(4,false);
        Check(c.Rate==1,"coast end");
        c.Advance(1.5f);c.Drive(4,true);
        c.Drive(1,true);
        Check(c.Rate==1 && c.Elapsed==2.25,"switch leaked storm or reset clock");
        c.Stop();
        c.Begin();
        Check(!c.TryAssist(2,1,false),"idle autofire");
        c.Advance(2.5f);
        Check(c.TryAssist(2,1,true),"restart");
        c.Advance(.05f);
        Check(!c.TryAssist(2,1,true),"backlog after restart");
        c.PrimaryFired(3);
        Check(!c.TryAssist(3,2,true),"free duplicate on swap");
        c.Advance(.5f);
        c.Begin();
        Check(c.Remaining==1 && !c.TryAssist(3,2,true),"refresh lost cooldown");
        c.Advance(0);
        Check(c.Remaining==1,"time moved on pause");
        c.Advance(1);
        Check(c.TryAssist(3,2,true),"refreshed cooldown");
        c.Stop();c.Advance(1);
        Check(!c.Active && !c.TryAssist(4,1,true),"cancel");
        c.Begin();
        Check(c.TryAssist(3,1,true),"new bind blocked by expired cooldown");
        c.Advance(7);
        Check(!c.Active && c.Remaining==0,"large time step");
        int[] panel={0,1,2,3,5,6,9,11,25,39};
        int[] old={0,1,1,1,2,2,3,3,8,12};
        int[] scaled={0,1,1,1,1,1,2,2,5,8};
        for(int i=0;i<panel.Length;i++){
            Check(OverdriveCycle.Damage(panel[i],false)==old[i],"legacy rounding "+panel[i]);
            Check(OverdriveCycle.Damage(panel[i],true)==scaled[i],"damage rounding "+panel[i]);
        }
        Check(OverdriveCycle.Damage(31,true)==6 && OverdriveCycle.Damage(8,true)==2,"kit 4 scaling");
        Check(OverdriveCycle.Damage(-1,true)==-1 && OverdriveCycle.Damage(int.MaxValue,true)==429496729,"damage bounds");
        Check(SupportLayout.Scale(1.3f,1,2,.7f,10)==1.3f,"open rack");
        Check(SupportLayout.Scale(1f,1,2,.7f,10)==1f,"legacy size");
        Check(SupportLayout.Scale(1.3f,0,2,.7f,10)==1f,"folding rack");
        Check(SupportLayout.Scale(1.3f,1,.5f,.7f,10)==1f,"hero clearance");
        Check(SupportLayout.Scale(1.3f,1,2,.7f,.12f)==1f,"wall clearance");
        Check(SupportLayout.Scale(1.8f,1,2,.7f,10)==1.5f,"size limit");
        for(int i=0;i<=150;i++){
            float free=i/100f;
            float size=SupportLayout.Scale(1.3f,1,2,.8f,free);
            Check(size>=1 && size<=1.3f && (size-1)*.8f<=Math.Max(0,free-SupportLayout.RearMargin)+.00001f,"rear overlap");
        }
    }
}
'@
$tmp=Join-Path ([IO.Path]::GetTempPath()) (([guid]::NewGuid().ToString())+'.cs')
try{
    Set-Content -LiteralPath $tmp -Value $test -Encoding utf8
    Add-Type -Path @("$src\Ballistics.cs","$src\OverdriveCycle.cs",$tmp)
    [OverdriveTests]::Run()
    'PASS storm ramp and decay, rapid brace motion, rapid ring cycle, normal/boosted cadence, bell grant, native ownership, rapid pose, laser cadence, 4 formations, 28 full windows, cadence, trigger release, swap, refresh, pause, cancel, both damage presets and rack clearance'
}finally{
    Remove-Item -LiteralPath $tmp -ErrorAction SilentlyContinue
}
