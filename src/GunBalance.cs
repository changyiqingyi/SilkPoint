using System;

namespace SilkPoint;

// Only ToolKitUpgrades affects this table. The native tool multiplier is
// additive in DamageStack, just like elemental and equipment bonuses.
internal static class GunBalance
{
    static readonly int[] Beads={2,3,4,5,6};
    public static int Base(int weapon,int level)=>weapon switch{
        1=>3, 2=>2, 3=>11, 4=>Beads[Math.Min(4,Math.Max(0,level))],
        _=>throw new ArgumentOutOfRangeException(nameof(weapon))
    };

    // DamageStack already adds the native kit term. Adjust only that term,
    // keeping fire and other tool bonuses additive. Beads use their own table.
    static float KitDelta(int weapon,float kit,bool rebalanced)=>weapon switch{
        1=>.06f*kit,
        // Scale only the kit contribution. Weaver keeps 11 at kit 0, its
        // five charge steps, and the full native additive elemental bonuses.
        3=>(rebalanced?-.25f:.06f)*kit,
        2=>.47f*kit, // Smaller integer base for each of five pellets.
        4=>-kit,
        _=>throw new ArgumentOutOfRangeException(nameof(weapon))
    };
    // Subtract once after the native tool multipliers and rounding.
    public static int Pellet(int damage)=>damage>1?damage-1:damage;
    public static int Panel(int weapon,int level,float bonus,bool rebalanced){
        int raw=(int)Math.Round(Base(weapon,level)*(1f+bonus+KitDelta(weapon,bonus,rebalanced)));
        return weapon==2?Pellet(raw):raw;
    }
    public static float Adjustment(int weapon,float nativeBonus,float fireMultiplier,bool rebalanced)=>
        (fireMultiplier-1f)+KitDelta(weapon,nativeBonus,rebalanced);

    // Units are sixths. Each non-piercing projectile pays at most once.
    public static int SilkSixths(int weapon,int uniqueHit)=>uniqueHit switch {
        1=>weapon switch{1=>4,2=>2,3=>6,4=>2,_=>0},
        2 or 3 or 4 when weapon==3=>2,
        _=>0
    };
}

internal sealed class ShotCredit
{
    readonly int[] paid=new int[4];
    int count;
    public void Reset()=>count=0;
    public int Claim(int weapon,int id,bool firstHit){
        if(!firstHit || count>=paid.Length)return 0;
        for(int i=0;i<count;i++)if(paid[i]==id)return 0;
        paid[count++]=id;
        return GunBalance.SilkSixths(weapon,count);
    }
}

// Each valid pellet pays one third until the volley reaches one silk.
internal sealed class VolleyCredit
{
    public readonly float AimX,AimY;
    public readonly int Room;
    public VolleyCredit(float x,float y,int room){AimX=x;AimY=y;Room=room;}
    bool counted;
    public bool FirstContact(){
        if(counted)return false;
        counted=true;
        return true;
    }
    int left=6;
    public int Limit(int amount){
        int paid=Math.Min(left,amount);
        left-=paid;
        return paid;
    }
}

internal sealed class ArsenalCycle
{
    public int Progress{get;private set;}
    public void Clear()=>Progress=0;
    public bool Hit(VolleyCredit volley,bool boosted){
        if(!volley.FirstContact())return false;
        if(boosted)return true;
        if(++Progress<3)return false;
        Progress=0;
        return true;
    }
}
