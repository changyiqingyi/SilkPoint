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
    public float Remaining=>Active?(float)(1-Elapsed/Duration):0f;
    public static double Interval(int weapon)=>weapon switch{
        1=>.30, 2=>.85, 3=>1.50, 4=>.10,
        _=>throw new ArgumentOutOfRangeException(nameof(weapon))
    };
    public static int Damage(int direct)=>direct<=0?direct:Math.Max(1,(int)((direct*3L+5)/10));

    // Rows are indexed by primary. Characters run from top to bottom.
    static readonly string[] Formation={"","234","431","241","231"};
    public static int Slot(int primary,int id)=>Formation[primary].IndexOf((char)('0'+id));

    public void Begin(){
        // A second successful Bind refreshes the timer, never duplicates the rack.
        for(int i=1;i<=4;i++)due[i]=Active?Math.Max(0,due[i]-Elapsed):0;
        Elapsed=0;
        Active=true;
    }
    public void Stop(){Active=false;}
    public void Advance(float delta){
        if(!Active || delta<=0)return;
        Elapsed+=delta;
        if(Elapsed+Epsilon>=Duration){Elapsed=Duration;Stop();}
    }
    public void PrimaryFired(int weapon){
        if(Active)due[weapon]=Elapsed+Interval(weapon);
    }
    public bool TryAssist(int weapon,int primary,bool trigger){
        if(!Active || !trigger || weapon==primary || Elapsed+Epsilon<due[weapon])return false;
        double step=Interval(weapon);
        // Keep cadence across frame boundaries. After a pause in firing, never
        // repay missed shots or immediately squeeze two rounds into one frame.
        due[weapon]=(Elapsed-due[weapon]>.035?Elapsed:due[weapon])+step;
        return true;
    }
}
