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
    static float KitDelta(int weapon,float kit)=>weapon switch{
        1 or 3=>.06f*kit,
        2=>.47f*kit, // Smaller integer base for each of five pellets.
        4=>-kit,
        _=>throw new ArgumentOutOfRangeException(nameof(weapon))
    };
    public static int Panel(int weapon,int level,float bonus)=>
        (int)Math.Round(Base(weapon,level)*(1f+bonus+KitDelta(weapon,bonus)));
    public static float Adjustment(int weapon,float nativeBonus,float fireMultiplier)=>
        (fireMultiplier-1f)+KitDelta(weapon,nativeBonus);

    // Units are sixths. Each non-piercing projectile pays at most once.
    public static int SilkSixths(int weapon,int uniqueHit)=>uniqueHit switch {
        1=>weapon switch{1=>4,2=>2,3=>6,4=>1,_=>0},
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
    int left=6;
    public int Limit(int amount){
        int paid=Math.Min(left,amount);
        left-=paid;
        return paid;
    }
}
