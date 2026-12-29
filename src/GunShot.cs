using UnityEngine;

namespace SilkPoint;

// A marker on the pooled root expires when that root is spawned again.
// No edits are made to the prefab, tool asset, or shared damage reference.
internal sealed partial class GunShot : MonoBehaviour
{
    public int Number,Weapon,Group,Power=1;
    public float FiredAt;
    public bool Downward,VerticalDown,Overloaded,Support;
    public string Label;
    public HeroController Owner;
    public DamageEnemies Damager;
    public NailElements Element,NativeElement;
    public bool Pouch;
    // The native Set Fire Flint state substitutes poison when the pouch is equipped.
    // Restore the fire component for guns only, while the timed coating is active.
    public static NailElements ResolveFire(NailElements coating,bool pouch)=>coating switch{
        NailElements.Fire or NailElements.FireSalt=>coating,
        NailElements.Poison when pouch=>NailElements.Fire,
        NailElements.PoisonSalt when pouch=>NailElements.FireSalt,
        _=>NailElements.None
    };
    public NailImbuementConfig Fire;
    public readonly ShotCredit Credit=new();
    public VolleyCredit Volley;
    ElementFx fx;
    public string Trail{get;private set;}
    public bool RibbonVisible=>fx?.Visible??false;
    ForgeDrop drop;
    public void OnDirectHit(){DropLock();if(Weapon!=3)fx?.Hide();}
    void OnDisable(){drop?.Restore();DropLock();fx?.Hide();}
    void LateUpdate(){if(Number!=0)fx?.Draw();}
    void Detach(){if(Damager)Damager.HitResponded-=Responded;}
    void OnDestroy(){drop?.Dispose();Detach();}
    void Responded(DamageEnemies.HitResponse hit){
        if(Number!=0 && Downward && hit.Hit.Source==Damager.gameObject)Plugin.ObjectHit(this,hit);
    }
    void OnEnable(){drop?.Restore();DropLock();Detach();Downward=VerticalDown=Overloaded=Support=false;Number=0;Owner=null;Volley=null;Damager=null;Fire=null;}
    public void Arm(int number,int weapon,string label,HeroController owner,int group,bool down,bool vertical,int power,bool overloaded,bool support,float aimY,bool hunt=false,int[] assigned=null,int pellet=0){
        Detach();
        drop?.Restore();

        Overloaded=overloaded;
        Support=support;
        Volley=null;
        Power=weapon==3?power:1;
        Group=group;FiredAt=Time.time;Downward=down;VerticalDown=down && vertical;
        Number=number;Weapon=weapon;Label=label;Owner=owner;Credit.Reset();
        if(weapon==1){
            try{drop??=new ForgeDrop(transform);drop.Begin(number,support);}
            catch(System.Exception e){drop?.Restore();Plugin.TraceLock("forgeArt fallback "+e.Message);}
        }
        Damager=GetComponentInChildren<DamageEnemies>(true);
        if(Damager && down)Damager.HitResponded+=Responded;
        // Optional assistance must not break straight shots on custom enemies.
        try{Guide(aimY,hunt,assigned,pellet);}catch(System.Exception e){DropLock();Plugin.TraceLock("forgeLock fallback "+e.Message);}
        var imbue=owner.NailImbuement;
        NativeElement=imbue?imbue.GetCurrentElement(false):NailElements.None;
        Pouch=GlobalSettings.Gameplay.PoisonPouchTool.IsEquipped;
        Element=ResolveFire(NativeElement,Pouch);
        Fire=Element!=NailElements.None?imbue.GetConfig(Element):null;
        Trail="none";
        bool toxin=Pouch;
        if(!Fire && !toxin){fx?.Hide();return;}
        try{
            fx??=new ElementFx(transform,weapon);
            fx.Begin(Fire,toxin,Power);
            Trail=toxin?(Fire?"violet+fire":"violet"):"fire";
        }catch(System.Exception e){fx?.Hide();ElementFx.Report(e);Trail="failed";}
    }
    public static GunShot Find(GameObject source){
        if(!source)return null;
        var shot=source.GetComponentInParent<GunShot>(true);
        return shot && shot.Number!=0 && shot.Owner && shot.Damager && shot.Damager.gameObject==source?shot:null;
    }
}
