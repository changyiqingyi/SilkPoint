using System;
namespace SilkPoint;

internal static class Ballistics
{
    public static bool Horizontal(float x,float y)=>x!=0 && y==0;
    public static bool NativePose(float x,float y,bool attached,bool firedOnWall)=>
        Horizontal(x,y) && !attached && !firedOnWall;
    public static bool GuardExit(int side,int x,int y,float elapsed,bool holding,bool grounded)=>
        side!=0 && x==side && y==0 && holding && !grounded && elapsed>=0 && elapsed<.08f;
    public static int WallX(int x,int y,int side){

        if(x==0 && y!=0)return 0;
        return -side;
    }
    public static (float x,float y) Aim(int x,int y,bool ground,bool right){
        if(ground && y<0)y=0;
        if(x==0 && y==0)x=right?1:-1;
        float scale=x*y==0?1f:.70710678f;
        return (x*scale,y*scale);
    }
    // Steady Body cancels horizontal attack recoil only, never the player's movement.
    public static float KickX(float x,float y,bool air,bool wall,bool steady)=>
        steady || wall ? 0f : -x*(air?(y<0?18f:8f):4.8f);
    // Dedicated responders already checked their own active and inert states.
    // TinkEffect.TryDoTinkReactionNoDamager dispatches OnBounceableTink on these layers.
    public static bool SpikeTink(int layer,bool hasBlock,bool spikes)=>
        !hasBlock && spikes && (layer==11 || layer==17 || layer==19);
    public static bool AllowObject(bool dedicated,bool blocked,bool generic)=>
        dedicated || (!blocked && generic);
    public static float RecoilTime(float normal,int nativeSteps,int weightedSteps,bool combined){
        if(combined)return 0;
        if(nativeSteps<=0)return normal;
        return normal*Math.Min(1f,Math.Max(0,weightedSteps)/(float)nativeSteps);
    }
    // Mirror HeroController.RecoilDown's anklet branch without cancelling gun control.
    public static float WeightedDown(float vy,float threshold,bool combined)=>
        combined || vy<=threshold ? vy : vy*.5f;
    public static float Vertical(float aimY,float vy,int used,float jump){

        if(aimY>0)return Math.Min(vy,Math.Max(-jump*1.2f,vy-aimY*jump*.52f));
        if(aimY==0)return vy;
        if(used>=2)return Math.Max(vy,-jump*.32f);
        float lift=jump*(used==0?.76f:.48f)*-aimY;
        return Math.Max(vy,Math.Min(jump*1.12f,lift+Math.Max(0,vy)*.58f));
    }
}

// Every trigger resolves in one frame, including all five Architect pellets.
internal sealed class FireCycle
{
    float ready;
    public bool Due(float now)=>now>=ready;
    public const float RapidInterval=.45f;
    public void Fired(float now,int weapon,bool boosted=false)=>
        ready=now+(weapon==2?.75f:weapon==3?(boosted?RapidInterval:.40f):.30f);
    public const int Pellets=5;
    public static float Spread(int pellet,float x,float y,int wall){
        // Centre first. Bias a vertical fan away from a wall to keep the outer shots clear.
        float offset=pellet switch{1=>-8,2=>8,3=>-16,4=>16,_=>0};
        return offset+(x==0?wall*y*16:0);
    }
}

internal static class WeaverTiming
{
    public const float Windup=.30f;
    // Peak column of the native arc in the untrimmed 179px sprite, relative to its pivot.
    public static float ArcOffset(string frame)=>frame switch {
        "web_shot_weaver_antic_effect0000"=>31f,
        "web_shot_weaver_antic_effect0001"=>34f,
        "web_shot_weaver_antic_effect0002"=>37f,
        "web_shot_weaver_antic_effect0003"=>33f,
        "web_shot_weaver_antic_effect0004"=>32f,
        "web_shot_weaver_antic_effect0005"=>34f,
        "web_shot_weaver_antic_effect0007"=>35f,
        _=>33f
    };
}

// The first accepted press commits one bead. Additional shots require a held trigger.
internal sealed class RosaryCycle
{
    public const float Windup=.30f, Interval=.10f;
    public bool Charging {get;private set;}
    public bool Running {get;private set;}
    public float Started {get;private set;}
    float next;
    public bool Due(float now){
        if(!Running && !Charging){
            Charging=true;
            Started=now;
            next=now+Windup;
        }
        return now>=next;
    }
    public void Fired(float now){
        if(!Running)Started=now;
        Running=true;
        Charging=false;
        // Keep the ten-per-second cadence without replaying missed shots after a stall.
        next=now-next>Interval*.5f?now+Interval:next+Interval;
    }
    public void Release(){Running=false;}
    public void Cancel(){Running=Charging=false;}
}

internal sealed class BounceWindow
{
    int floor,latest;
    public void Stop(){floor=latest;}
    public void Begin(int group,bool downward){
        latest=group;
        if(!downward)Stop();
    }
    public bool Claim(int group,float age,bool airborne){
        if(!airborne || group<=floor || group>latest || age<0 || age>.65f)return false;
        floor=group;
        return true;
    }
}

// No load-time references to KnightCrest or Needleforge.
internal static class SteadyLink
{
    public static Func<bool> Bind(System.Reflection.Assembly plugin){
        var tools=plugin?.GetType("KnightCrest.Combat.BlueTools",false);
        var getter=tools?.GetProperty("SteadyEquipped",System.Reflection.BindingFlags.Static |
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)?.GetGetMethod(true);
        if(getter==null || getter.ReturnType!=typeof(bool) || getter.GetParameters().Length!=0)return null;
        return Delegate.CreateDelegate(typeof(Func<bool>),getter,false) as Func<bool>;
    }
}

// Release is latched: a tap commits the first shot even before its windup ends.
// Holding at full charge never restarts the firing cycle.
internal sealed class WeaverCharge
{
    public const int Max=5;
    float began,releasedAt;
    bool released;
    public bool Active{get;private set;}
    public void Begin(float now){
        if(Active)return;
        began=now;released=false;Active=true;
    }
    public void Release(float now){
        if(!Active || released)return;
        releasedAt=now;released=true;
    }
    public void Cancel(){Active=released=false;}
    public float Elapsed(float now)=>Math.Max(0,now-began);
    public float Units(float now)=>!Active?0:Math.Min(Max,(Elapsed(released?releasedAt:now)+.0001f)/WeaverTiming.Windup);
    public bool Ready(float now)=>Active && released && Elapsed(now)+.0001f>=WeaverTiming.Windup;
    public float Fill(float now)=>Active?Math.Min(1f,Elapsed(now)/(Max*WeaverTiming.Windup)):1f;
    public float RingFill(float now)=>Active?(int)Units(now)/(float)Max:1f;
    public int Level(float now)=>Math.Max(1,(int)Units(now));
    public static int Damage(int damage,int power)=>damage*Math.Max(1,Math.Min(Max,power));
}


// Time in seconds. The two native tracks end with three paired extended anticipation frames.
internal static class WeaverMotion
{
    public static bool Flash(float age,int frames,float fps)=>age>=0 && age*fps<frames;
    public static bool ShowRapid(bool pressed,float age)=>age>=0 && age<(pressed?FireCycle.RapidInterval+.08f:.15f);
    // Play the native release on the very first instant shot. During the
    // interval between shots, advance the wind-up independently of charge.
    public static (float frame,float alpha) SupportArc(float age,float remaining){
        if(age>=0 && age<.12f)return RapidArc(age,false);
        if(remaining<=0 || remaining>WeaverTiming.Windup)return (0,0);
        float rise=1f-remaining/WeaverTiming.Windup;
        return (.5f*rise,Math.Min(1,3f*rise));
    }
    public static (float frame,float alpha) RapidArc(float age,bool held){
        if(!ShowRapid(held,age))return (0,0);
        if(age<.12f){
            float decay=age/.12f;
            return (.50f+.40f*decay,1f-decay);
        }
        if(!held || age<=.15f)return (0,0);
        float rise=Math.Min(1,(age-.15f)/(FireCycle.RapidInterval-.15f));
        return (.50f*rise,Math.Min(1,rise*3f));
    }
    const float Step=WeaverTiming.Windup;
    const float Full=WeaverCharge.Max*Step;
    public static float Breath(float seconds){
        float phase=Math.Max(0,Math.Min(seconds,Full)-Step)/(Full-Step)+Math.Max(0,seconds-Full)/1.65f;
        return .5f-.5f*(float)Math.Cos(phase*2*Math.PI);
    }
    public static int Frame(float seconds,int count){
        if(seconds<Step || count<3)return Math.Min(count-1,(int)(Math.Max(0,seconds)*count/Step));
        return count-1-(int)(.5f+2*Breath(seconds));
    }
    // A short squeeze at each new level, then a slower hold at full power.
    // One eased kick and return per base shot. Settle before the muzzle
    // ring peaks so resetting the shot clock cannot snap the pose.
    public static float RapidBrace(float age){
        if(age<=0 || age>=.32f)return 0;
        float t=age<.065f?age/.065f:(.32f-age)/.255f;
        return .78f*t*t*(3f-2f*t);
    }
    public static float Brace(float seconds){
        if(seconds<Step)return 0;
        float age=seconds-Math.Min(WeaverCharge.Max,(int)(seconds/Step))*Step;
        float beat=(float)Math.Sin(Math.PI*Math.Min(1,age/.23f));
        return .46f*(Math.Min(seconds,Full)-Step)/(Full-Step)+.54f*Breath(seconds)+.44f*beat*beat;
    }
    public static float ArtScale(int level)=>1f+(level-1)*3.5f;
}

internal static class WeaponKeys
{
    public const int Toggle=-1;
    // Zero is the needle. Never overwrite the remembered weapon when holstering.
    public static int Choose(int key,bool selected,int last){
        if(last<1 || last>4)last=1;
        if(key==Toggle)return selected?0:last;
        if(key<1 || key>4)return selected?last:0;
        return selected && key==last?0:key;
    }
}

// Owned by the plugin, independent of the current room and the transient gun model.
internal sealed class RosaryMagazine
{
    public const int Capacity=40;
    public int Count{get;private set;}=Capacity;
    public float Fill=>Count/(float)Capacity;
    double idle;
    public bool Spend(){
        if(Count==0)return false;
        Count--;
        idle=0;
        return true;
    }
    public void Tick(float delta,bool firing){
        if(firing || Count==Capacity){idle=0;return;}
        if(delta<=0)return;
        idle+=delta;
        int add=Math.Min(Capacity-Count,(int)((idle+.000001)/RosaryCycle.Interval));
        Count+=add;
        idle=Count==Capacity?0:Math.Max(0,idle-add*(double)RosaryCycle.Interval);
    }
}
