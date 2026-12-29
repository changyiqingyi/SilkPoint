using System;

namespace SilkPoint;

// Keep full-circle acquisition, but prefer a clear shot down the bore
// when the alternatives are at comparable distances.
internal static class ForgePath
{
    public const float DegreesPerSecond=1800f, Retry=.08f;
    public static bool Allowed(int weapon,float aimY)=>weapon==1 && aimY>=0;
    public static bool Targetable(bool active,bool dormant,bool rendered,bool simulated,bool hurtbox)=>
        active && !dormant && rendered && simulated && hurtbox;
    public static float Score(float distance,float alignment)=>
        distance<.05f?float.PositiveInfinity:distance+4f*(1-alignment)+(alignment<.94f?2f:0f);

    public static bool Turn(float vx,float vy,float dx,float dy,float dt,
        out float x,out float y,out float angle){
        x=vx;y=vy;angle=0;
        double dot=vx*dx+vy*dy;
        double speed2=vx*vx+vy*vy,range2=dx*dx+dy*dy;
        if(dt<=0 || speed2<1 || range2<.0025f)return false;
        double cross=vx*dy-vy*dx;
        double delta=Math.Atan2(cross,dot);
        // Horizontally reversed shots arc up rather than into the floor.
        if(dot<0 && Math.Abs(cross)<.0001 && vx<0)delta=-Math.PI;
        // Tighten turns near a target so the bullet cannot orbit a small enemy.
        double step=Math.Max(DegreesPerSecond*Math.PI/180,2.4*Math.Sqrt(speed2/range2))*dt;
        delta=Math.Max(-step,Math.Min(step,delta));
        double sin=Math.Sin(delta),cos=Math.Cos(delta);
        x=(float)(vx*cos-vy*sin);
        y=(float)(vy*cos+vx*sin);
        angle=(float)(delta*180/Math.PI);
        return true;
    }
}
