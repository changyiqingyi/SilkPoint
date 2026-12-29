using UnityEngine;
namespace SilkPoint;

internal sealed class Kick
{
    HeroController pilot;
    Rigidbody2D body;
    int used;
    float remaining, horizontal, duration, launch;
    bool airborne, pending, rebound, steady;
    readonly BounceWindow window=new();
    bool weighted,combined;
    int bounceShot,checkShot,frames;
    float startY,peak;
    readonly ContactPoint2D[] contacts=new ContactPoint2D[12];
    bool ceiling;
    bool objectHit,vertical,shotgun;
    public bool Queued=>rebound;

    // Enter the same jump arc as BouncePod.DoBounceOff before HeroController.Jump
    // runs. This also respects an equipped crest's own DownspikeBounce patch.
    public string BeginBounce(HeroController h,bool active){
        if(h!=pilot || !rebound)return null;
        rebound=false;
        if(!active || !body || h.cState.onGround || h.controlReqlinquished){
            pending=false;
            return $"bounceSkipped #{bounceShot} active={active} ground={h.cState.onGround}";
        }
        pending=false;
        used=0;
        bool spent=h.GetAirdashed();
        startY=body.position.y;
        peak=0;
        ceiling=false;
        frames=0;
        checkShot=bounceShot;
        if(h.cState.doubleJumping)h.CancelHeroJump();
        h.cState.floating=false;
        h.DownspikeBounce(false,null);
        // Another crest may suppress the default bounce while already rising.
        if(h.GetAirdashed())h.ResetAirMoves();
        return $"nativeBounce #{bounceShot} object={objectHit} vertical={vertical} dashSpentBefore={spent} dashSpentAfter={h.GetAirdashed()} native={h.cState.downSpikeBouncing} constant={h.cState.bouncing}";
    }
    public string Sample(HeroController h,bool active){
        if(h!=pilot || !body || checkShot==0)return null;
        var state=h.cState;
        float dy=body.position.y-startY,vy=body.linearVelocity.y;
        peak=Mathf.Max(peak,dy);
        if(!ceiling){
            int n=body.GetContacts(contacts);
            for(int i=0;i<n;i++){
                var contact=contacts[i];
                if(contact.normal.y<-.5f && contact.point.y>body.position.y){ceiling=true;break;}
            }
        }
        int frame=frames++;
        bool end=!active || state.onGround || state.doubleJumping || state.wallSliding || frame>=45 ||
            (frame>=1 && vy<=.05f);
        if(!end && frame!=0 && frame!=1 && frame!=2 && frame!=6)return null;
        int number=checkShot;
        if(end)checkShot=0;
        return $"bounceArc #{number} frame={frame} dy={dy:F3} vy={vy:F2} peak={peak:F3} end={end} dashSpent={h.GetAirdashed()} dash={state.dashing} ground={state.onGround} jumping={state.jumping} double={state.doubleJumping} wall={state.wallSliding} ceiling={ceiling} recoiling={state.recoiling} active={active}";
    }
    public int Used=>used;
    public void Stop(){
        remaining=0; pending=rebound=false;bounceShot=checkShot=0; window.Stop();
    }
    public void Fire(HeroController h, Vector2 dir, int group,bool steadyEquipped,bool heavy){
        shotgun=heavy;
        pilot=h;
        body=h.GetComponent<Rigidbody2D>();
        airborne=!h.cState.onGround;
        steady=steadyEquipped;
        var anklet=GlobalSettings.Gameplay.WeightedAnkletTool;
        weighted=anklet && anklet.IsEquipped;
        combined=weighted && (GlobalSettings.Gameplay.WitchCrest.IsEquipped || GlobalSettings.Gameplay.CursedCrest.IsEquipped);
        horizontal=Ballistics.KickX(dir.x,dir.y,airborne,h.cState.wallSliding || h.cState.wallClinging,steady);
        if(shotgun)horizontal*=1.55f;
        duration=airborne?.105f:.075f;
        if(weighted)duration=Ballistics.RecoilTime(duration,h.RECOIL_HOR_STEPS,GlobalSettings.Gameplay.WeightedAnkletRecoilSteps,combined);
        if(duration<=0)horizontal=0;
        remaining=duration;
        launch=dir.y;
        pending=true;
        bool down=airborne && launch<0;
        if(!down)rebound=false;
        window.Begin(group,down);
    }
    public bool Hit(GunShot shot,bool prop=false){
        if(!pilot || pilot!=shot.Owner || !shot.Downward || pilot.cState.dead ||
            !window.Claim(shot.Group,Time.time-shot.FiredAt,!pilot.cState.onGround))return false;
        objectHit=prop;vertical=shot.VerticalDown;
        bounceShot=shot.Number;rebound=true;
        return true;
    }
    public string Tick(HeroController h,bool active){
        if(h!=pilot)return null;
        if(h.cState.onGround){used=0;window.Stop();}
        if(!active || !body || (airborne && h.cState.onGround)){Stop();return null;}
        if(!pending && remaining<=0)return null;
        var v=body.linearVelocity;
        var before=v;
        bool report=pending;
        if(rebound)return null;
        if(pending && airborne){
            float jump=Mathf.Clamp(Mathf.Abs(h.JUMP_SPEED),18f,38f);
            v.y=weighted && launch>0
                ? Ballistics.WeightedDown(v.y,h.RECOIL_DOWN_VELOCITY,combined)
                : Ballistics.Vertical(launch,v.y,used,shotgun && launch<0?jump*1.35f:jump);
            if(launch<0)used=Mathf.Min(2,used+1);
        }
        pending=false;
        if(remaining>0){
            // The controller writes horizontal velocity each fixed step. Never add
            // this impulse to its own output from an earlier step.
            float t=remaining/duration;
            if(horizontal!=0 && Mathf.Sign(v.x)!=Mathf.Sign(horizontal))
                v.x=Mathf.Lerp(v.x,horizontal,t);
            else if(Mathf.Abs(v.x)<Mathf.Abs(horizontal*t))v.x=horizontal*t;
            remaining-=Time.fixedDeltaTime;
        }
        body.linearVelocity=v;
        return report?$"kick {before}->{v} used={used} jump={h.JUMP_SPEED} steady={steady} shotgun={shotgun} kickX={horizontal:F2} anklet={weighted} steadyAndAnklet={steady && weighted} crestAndAnklet={combined} duration={duration:F3}":null;
    }
}
