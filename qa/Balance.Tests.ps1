$ErrorActionPreference='Stop'
$src=Join-Path $PSScriptRoot '..\src'
$test=@"
using System;
using SilkPoint;
public static class BalanceTests {
    public static void Run(){
        int[,] expected={{3,5,7,9,11},{2,4,6,7,9},{11,18,25,32,39},{2,3,4,5,6}};
        for(int weapon=1;weapon<=4;weapon++){
            for(int level=0;level<=4;level++){
                float kit=level*.6f;
                int panel=GunBalance.Panel(weapon,level,kit);
                float adjustment=GunBalance.Adjustment(weapon,kit,1f);
                int raw=(int)Math.Round(GunBalance.Base(weapon,level)*(1f+adjustment+kit));
                if(raw!=panel || panel!=expected[weapon-1,level])
                    throw new Exception(`$"weapon {weapon}, level {level}: {raw} vs {panel}");
                if(Math.Abs(GunBalance.Adjustment(weapon,kit,1.2f)-adjustment-.2f)>.00001f)
                    throw new Exception("fire bonus changed");
                if(weapon==3)for(int power=1;power<=5;power++)
                    if(WeaverCharge.Damage(raw,power)!=expected[2,level]*power)
                        throw new Exception("charge mismatch");
            }
        }
        if(RosaryMagazine.Capacity*expected[3,4]!=240)throw new Exception("magazine");
        var volley=new VolleyCredit();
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
    'PASS 20 damage values, additive fire, 25 charge values, magazine and volley credit'
}finally{
    Remove-Item -LiteralPath $temp -ErrorAction SilentlyContinue
}
