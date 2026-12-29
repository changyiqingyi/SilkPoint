$ErrorActionPreference='Stop'
$src=Join-Path $PSScriptRoot '..\src'
$test=@'
using System;
using SilkPoint;

public static class ForgeTests {
    static void Check(bool ok,string name){
        if(!ok)throw new Exception(name);
    }
    static int count;
    static void Flight(int fps,double bearing,float range,float drift){
        float dt=1f/fps,x=0,z=0,vx=45,vy=0;
        float startX=range*(float)Math.Cos(bearing*Math.PI/180);
        float startY=range*(float)Math.Sin(bearing*Math.PI/180);
        double closest=range;
        for(int i=0;i*dt<range/35f+.45f;i++){
            float time=i*dt,dx=startX-x,dy=startY+drift*time-z;
            if(!ForgePath.Turn(vx,vy,dx,dy,dt,out vx,out vy,out float change))break;
            Check(Math.Abs(Math.Sqrt(vx*vx+vy*vy)-45)<.002,"constant speed");
            float f=Math.Max(0,Math.Min(dt,(dx*vx+dy*(vy-drift))/(vx*vx+(vy-drift)*(vy-drift))));
            var rx=dx-vx*f;var ry=dy-(vy-drift)*f;
            closest=Math.Min(closest,Math.Sqrt(rx*rx+ry*ry));
            if(closest<.35)break;
            x+=vx*dt;z+=vy*dt;
        }
        Check(closest<.35,$"miss {closest} at {fps} steps, angle={bearing}, range={range}, drift={drift}");
        count++;
    }
    public static void Run(){
        for(int mask=0;mask<32;mask++){
            var ok=ForgePath.Targetable((mask&1)!=0,(mask&2)!=0,(mask&4)!=0,(mask&8)!=0,(mask&16)!=0);
            Check(ok==(mask==29),"eligibility mask "+mask);
        }
        Check(ForgePath.Score(7,1)<ForgePath.Score(5,.8f),"prefer a clear forward target");
        Check(!ForgePath.Allowed(1,-1) && !ForgePath.Allowed(1,-.707f),"downward protection");
        for(int i=2;i<=4;i++)Check(!ForgePath.Allowed(i,0),"other gun");
        Check(ForgePath.Allowed(1,0) && ForgePath.Allowed(1,1),"horizontal and up");
        Check(!float.IsInfinity(ForgePath.Score(150,-1)),"room range");
        Check(ForgePath.Score(6,1)<ForgePath.Score(6,-1),"equal range");
        Check(ForgePath.Score(6,1)<ForgePath.Score(8,1),"closest on axis");
        Check(ForgePath.Turn(45,0,-10,0,.02f,out _,out var vy,out _) && vy>0,"right reversal");
        Check(ForgePath.Turn(-45,0,10,0,.02f,out _,out vy,out _) && vy>0,"left reversal");
        var pixels=new byte[32*32*4];
        for(int j=0;j<32;j++)for(int i=0;i<32;i++){
            int k=(j*32+i)*4;
            pixels[k]=pixels[k+1]=pixels[k+2]=213;
            pixels[k+3]=(byte)(i<3 || i>28 || j<2 || j>26 ? 0 : i==3 ? 72 : 255);
        }
        byte[] before=(byte[])pixels.Clone();
        ForgeInk.Recolour(pixels,32,32);
        for(int k=0;k<pixels.Length;k+=4){
            Check(pixels[k+3]==before[k+3],"native alpha");
            if(before[k+3]==0)Check(pixels[k]==before[k],"transparent area");
        }
        int center=(14*32+16)*4,side=(14*32+5)*4;
        Check(pixels[center]>243 && pixels[center+2]>248,"white core");
        Check(pixels[side]<pixels[side+1] && pixels[side+1]<pixels[side+2],"blue shell");
        Console.WriteLine("PASS native alpha, transparent pixels, white center and blue shell");
        Check(!ForgePath.Turn(0,0,10,1,.02f,out _,out _,out _),"stopped bullet");
        foreach(int fps in new[]{30,50,60,100,120,144})
            for(int angle=-180;angle<180;angle+=10)
                foreach(float range in new[]{.75f,1.5f,3f,6f,13f,28f,60f,110f})
                    foreach(float drift in new[]{-10f,0f,10f})Flight(fps,angle,range,drift);
        Console.WriteLine($"PASS {count} trajectories, full circle, speed, downward exclusions");
    }
}
'@
$temp=Join-Path ([IO.Path]::GetTempPath()) (([guid]::NewGuid().ToString())+'.cs')
try{
    Set-Content -LiteralPath $temp -Value $test -Encoding utf8
    Add-Type -Path @("$src\ForgePath.cs","$src\ForgeInk.cs",$temp)
    [ForgeTests]::Run()

}finally{
    Remove-Item -LiteralPath $temp -ErrorAction SilentlyContinue
}
