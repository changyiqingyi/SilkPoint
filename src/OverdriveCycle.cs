using System;

namespace SilkPoint;

// The timer advances in playable, scaled seconds. Each satellite owns its
// cooldown even when it is temporarily selected as the hand-held weapon.
internal sealed class OverdriveCycle
{
    public const double Duration=6;
    const double Epsilon=.00001;
    readonly double[] due=new double[5];
    public double Elapsed{get;private set;}
    public bool Active{get;private set;}
    double driveAt;
    public const double SpinUp=1.5,SpinDown=.75;
    public double Storm{get;private set;}
    public double Rate=>1+.5*Storm;

    public void Drive(int primary,bool trigger){
        double dt=Elapsed-driveAt;
        driveAt=Elapsed;
        if(!Active || primary!=4){Storm=0;return;}
        if(dt<=0)return;
        double previous=Storm;
        double ramp=trigger?SpinUp:SpinDown;
        double goal=trigger?1:0;
        double changing=Math.Min(dt,Math.Abs(goal-previous)*ramp);
        Storm=trigger?Math.Min(1,previous+dt/ramp):Math.Max(0,previous-dt/ramp);
        // Integrate the ramp into the cooldown already in progress. The
        // six-second clock and Rosary's own motor always use game time.
        double extra=.5*(changing*(previous+Storm)*.5+(dt-changing)*goal);
        for(int i=1;i<=3;i++)due[i]-=extra;
    }
    public float Remaining=>Active?(float)(1-Elapsed/Duration):0f;
    public static double Interval(int weapon)=>weapon switch{
        1=>.30, 2=>.85, 3=>1.50, 4=>.10,
        _=>throw new ArgumentOutOfRangeException(nameof(weapon))
    };
    // Round each positive direct hit once. Zero and non-damaging events
    // stay untouched. Widen before multiplying to avoid integer overflow.
    public static int Damage(int direct,bool rebalanced){
        if(direct<=0)return direct;
        int tenths=rebalanced?2:3;
        return Math.Max(1,(int)((direct*(long)tenths+5)/10));
    }

    // Rows are indexed by primary. Characters run from top to bottom.
    static readonly string[] Formation={"","234","431","241","231"};
    public static int Slot(int primary,int id)=>Formation[primary].IndexOf((char)('0'+id));

    public void Begin(){
        // A second successful Bind refreshes the timer, never duplicates the rack.
        for(int i=1;i<=4;i++)due[i]=Active?Math.Max(0,due[i]-Elapsed):0;
        if(!Active)Storm=0;
        driveAt=Elapsed=0;
        Active=true;
    }
    public void Stop(){Active=false;Storm=0;}
    public void Advance(float delta){
        if(!Active || delta<=0)return;
        Elapsed+=delta;
        if(Elapsed+Epsilon>=Duration){Elapsed=Duration;Stop();}
    }
    public void PrimaryFired(int weapon){
        if(Active)due[weapon]=Elapsed+Interval(weapon);
    }
    public float BeamLead(bool trigger){
        if(!Active || !trigger)return -1;
        double remaining=(due[3]-Elapsed)/Rate;
        return remaining>0 && remaining<=WeaverTiming.Windup?(float)remaining:-1;
    }
    public bool TryAssist(int weapon,int primary,bool trigger){
        if(!Active || !trigger || weapon==primary || Elapsed+Epsilon<due[weapon])return false;
        double step=Interval(weapon);
        // Keep cadence across frame boundaries. After a pause in firing, never
        // repay missed shots or immediately squeeze two rounds into one frame.
        due[weapon]=(Elapsed-due[weapon]>.035*Rate?Elapsed:due[weapon])+step;
        return true;
    }
}

// Visual growth is anchored at the unscaled muzzle. Leave room to open
// behind the hero, and reduce only the extra length when near terrain.
internal static class SupportLayout
{
    public const float DefaultScale=1.30f,MaxScale=1.50f,RearMargin=.16f;
    public static float Scale(float setting,float opening,float radius,float length,float rearClearance){
        if(!(setting>1) || !(length>.0001f))return 1;
        float t=Math.Clamp(Math.Min(opening,(radius-.75f)/.70f),0f,1f);
        float extra=(Math.Min(setting,MaxScale)-1f)*t*t*(3f-2f*t);
        float room=Math.Max(0f,rearClearance-RearMargin);
        return 1f+Math.Min(extra,room/length);
    }
}

// A completed Weaver Bind grants one activation, not one per frame or swap.
internal sealed class WeaverBell
{
    public bool Pending{get;private set;}
    public void Bind(bool weaver)=>Pending=weaver;
    public bool Claim(bool busy){
        if(!Pending || busy)return false;
        Pending=false;
        return true;
    }
    public void Clear()=>Pending=false;
}
