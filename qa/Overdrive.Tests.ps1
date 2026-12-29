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
        var rapid=new FireCycle();
        int bursts=0;
        for(int ms=0;ms<6000;ms++){
            float t=ms/1000f;
            if(!rapid.Due(t))continue;
            rapid.Fired(t,3);bursts++;
            Check(!rapid.Due(t+.399f),"laser cooldown bypass");
        }
        Check(bursts==15,"laser cadence");
        var c=new OverdriveCycle();
        Check(!c.Active && c.Remaining==0 && !c.TryAssist(3,1,true),"inactive");
        foreach(int fps in new[]{30,60,90,120,144,165,240}){
            for(int main=1;main<=4;main++){
                var count=new int[5];
                c.Begin();
                for(int frame=0;frame<fps*6;frame++){
                    Check(c.Active && c.Remaining>0,"expired early");
                    for(int i=1;i<=4;i++){
                        if(c.TryAssist(i,main,true))count[i]++;
                        Check(!c.TryAssist(i,main,true),"double emission on same frame");
                    }
                    c.Advance(1f/fps);
                }
                Check(!c.Active && c.Remaining==0,"expired late");
                for(int i=1;i<=4;i++){
                    int expected=i==main?0:new[]{0,20,8,4,60}[i];
                    Check(count[i]==expected,$"{fps}fps main={main} gun={i} fired={count[i]} expected={expected}");
                }
            }
        }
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
        int[] scaled={0,1,1,1,2,2,3,3,8,12};
        for(int i=0;i<panel.Length;i++)Check(OverdriveCycle.Damage(panel[i])==scaled[i],"damage rounding "+panel[i]);
    }
}
'@
$tmp=Join-Path ([IO.Path]::GetTempPath()) (([guid]::NewGuid().ToString())+'.cs')
try{
    Set-Content -LiteralPath $tmp -Value $test -Encoding utf8
    Add-Type -Path @("$src\Ballistics.cs","$src\OverdriveCycle.cs",$tmp)
    [OverdriveTests]::Run()
    'PASS laser cadence, 4 formations, 28 full windows, cadence, trigger release, swap, refresh, pause, cancel, direct damage'
}finally{
    Remove-Item -LiteralPath $tmp -ErrorAction SilentlyContinue
}
