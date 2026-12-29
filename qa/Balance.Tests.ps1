$ErrorActionPreference='Stop'
$src=Join-Path $PSScriptRoot '..\src'
$test=@"
using System;
using SilkPoint;
public static class BalanceTests {
    static void CheckDamage(bool rebalanced){
        int[,] expected={{3,5,7,9,11},{1,3,5,6,8},{11,18,25,32,39},{2,3,4,5,6}};
        int[] weaver={11,16,21,26,31};
        if(rebalanced)for(int i=0;i<5;i++)expected[2,i]=weaver[i];
        for(int weapon=1;weapon<=4;weapon++){
            for(int level=0;level<=4;level++){
                float kit=level*.6f;
                int panel=GunBalance.Panel(weapon,level,kit,rebalanced);
                float adjustment=GunBalance.Adjustment(weapon,kit,1f,rebalanced);
                int raw=(int)Math.Round(GunBalance.Base(weapon,level)*(1f+adjustment+kit));
                if(weapon==2)raw=GunBalance.Pellet(raw);
                if(raw!=panel || panel!=expected[weapon-1,level])
                    throw new Exception(`$"weapon {weapon}, level {level}: {raw} vs {panel}");
                if(Math.Abs(GunBalance.Adjustment(weapon,kit,1.2f,rebalanced)-adjustment-.2f)>.00001f)
                    throw new Exception("fire bonus changed");
                if(weapon==3)for(int power=1;power<=5;power++)
                    if(WeaverCharge.Damage(raw,power)!=expected[2,level]*power)
                        throw new Exception("charge mismatch");
            }
        }
        if(RosaryMagazine.Capacity*expected[3,4]!=240)throw new Exception("magazine");
    }
    public static void Run(){
        CheckDamage(false);
        CheckDamage(true);
        var volley=new VolleyCredit(1f,0f,12);
        if(GunBalance.SilkSixths(4,1)*3!=6 || GunBalance.SilkSixths(4,2)!=0)throw new Exception("rosary silk");
        var arsenal=new ArsenalCycle();
        for(int i=1;i<=9;i++){
            var v=new VolleyCredit(1f,0f,12);
            for(int j=0;j<5;j++)
                if(arsenal.Hit(v,false)!=(j==0 && i%3==0))throw new Exception("normal volley");
        }
        arsenal.Hit(new VolleyCredit(1f,0f,12),false);
        for(int i=0;i<20;i++){
            var v=new VolleyCredit(1f,0f,12);
            if(!arsenal.Hit(v,true)||arsenal.Hit(v,true))throw new Exception("overdrive volley");
        }
        if(arsenal.Progress!=1)throw new Exception("lost progress");
        arsenal.Clear();
        if(arsenal.Progress!=0)throw new Exception("room reset");
        var cycle=new FireCycle();
        cycle.Fired(1,2);
        if(cycle.Due(1.749f)||!cycle.Due(1.75f))throw new Exception("cadence");
        int silk=0;
        for(int i=0;i<5;i++)silk+=volley.Limit(GunBalance.SilkSixths(2,1));
        if(silk!=6)throw new Exception("volley credit");
    }
}
"@
$temp=Join-Path ([IO.Path]::GetTempPath()) (([guid]::NewGuid().ToString())+'.cs')
try{
    Set-Content -LiteralPath $temp -Value $test -Encoding utf8
    Add-Type -Path @("$src\GunBalance.cs","$src\Ballistics.cs",$temp)
    [BalanceTests]::Run()
    'PASS both presets, 40 damage values, additive fire, 50 charge values, magazine, volley credit, rosary silk, fixed cadence, arsenal normal and boosted volleys'
}finally{
    Remove-Item -LiteralPath $temp -ErrorAction SilentlyContinue
}
