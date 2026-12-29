namespace SilkPoint;

// Tool asset name and expected projectile root, independent of save progress.
// Zero speed means the native controller supplies its own motion.
internal readonly struct BonusTool
{
    public readonly string Name,Item,Root;
    public readonly float Speed;
    public readonly int Count;
    public BonusTool(string name,string item,string root,float speed,int count=1){
        Name=name;Item=item;Root=root;Speed=speed;Count=count;
    }
    public static readonly BonusTool[] All={
        new("Pin","Straight Pin","Tool Pin",45),
        new("TriPin","Tri Pin","Tool Pin",45,3),
        new("CurveClaw","Curve Claws","Curve Claw",0),
        new("Bomb","Pimpilo","Tool Bomb",23),
        new("Tacks","Tack","Tool Tack",13,5),
        new("CurvePlus","Curve Claws Upgraded","Curve Claw Upgraded",0),
        new("DustBomb","Dustpilo","Tool Dust Bomb New",23),
        new("Saw","Cogwork Saw","Tool Wheel",26),
        new("Ring","Shakra Ring","Hero Shakra Ring",50),
        new("Conch","Conch Drill","Hero Conch Projectile",0),
        new("Bola","Lightning Rod","Tool Lightning Bola",23),
        new("Barb","Sting Shard","Tool Barb",37),
        new("Flier","Cogwork Flier","Clockwork Hatchling",0)
    };
    public static bool Matches(string root,string instance)=>
        root!=null && (instance==root || instance==root+"(Clone)" || instance==root+" (Clone)");
}
