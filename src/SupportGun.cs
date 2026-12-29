using UnityEngine;

namespace SilkPoint;

internal sealed partial class SilkGun
{
    Vector3 supportTip;
    public float SupportScale {get;private set;}=1f;
    public float SupportTipError=>((Vector2)(visual.transform.TransformPoint(muzzle)-supportTip)).magnitude;
    bool aimedBurst;
    HealthManager previewTarget;
    float previewScan;
    Vector2 burstDirection;
    public void TickSupport(){beam?.Tick();}
    public void HideSupport(){
        if(renderer)renderer.enabled=false;
        previewTarget=null;
        beam?.HideGlow();
    }
    public float SupportSide(){
        // Unfold into the open side when clinging to a wall or backing up against it.
        if(OnWall)return -WallSide;
        float back=hero.cState.facingRight?-1f:1f;
        return Physics2D.Raycast(hero.transform.position,Vector2.right*back,1.4f,1<<8).collider?-back:back;
    }
    public Vector2 PositionSupport(int slot,Vector2 aim,float back,float elapsed,bool hunt,bool firing,float storm,float lead,float desiredScale,out int target){
        target=0;
        var origin=hero.transform.position;
        float phase=elapsed*4.2f+slot*1.94f;
        float pulse=GripFit.ShotPulse(Time.time-firedAt);
        float opening=Mathf.Clamp01(Mathf.Min((elapsed+.025f)/.22f,((float)OverdriveCycle.Duration-elapsed)/.24f));
        float fan=Mathf.SmoothStep(.30f,1f,opening);
        var offset=new Vector2(back*((slot==1?2.47f:1.99f)+.045f*Mathf.Cos(phase)),
            (1-slot)*1.115f+.075f+.062f*Mathf.Sin(phase))*fan;
        // A modest widening keeps the order and leaves room for the player.
        offset.x*=1f+.10f*storm;
        offset.y*=1f+.15f*storm;
        // A small convergence angle keeps the volley on the same aiming line at midrange.
        Vector2 dir=(aim*8.5f-offset).normalized;
        offset-=dir*(.095f*pulse);
        var hit=Physics2D.Raycast(origin,offset.normalized,offset.magnitude+.25f,1<<8);
        if(hit.collider)offset=offset.normalized*Mathf.Max(0,hit.distance-.25f);
        var grip=origin+new Vector3(offset.x,offset.y,-.004f);
        // Preview the next straight laser without changing the actual shot
        // time. Recheck line of sight at discharge, then freeze the direction.
        if(firing || (hunt && beam!=null && lead>0)){
            aimedBurst=false;
            if(hunt){
                if(firing || Time.time>=previewScan){
                    previewScan=Time.time+ForgePath.Retry;
                    try{previewTarget=GunShot.SelectEnemy(grip,dir,out _);}
                    catch(System.Exception e){previewTarget=null;Plugin.TraceLock("hunt fallback "+e.Message);}
                }
                var enemy=previewTarget;
                if(enemy){
                    target=enemy.GetInstanceID();
                    dir=((Vector2)(enemy.TargetPoint-grip)).normalized;
                    aimedBurst=true;
                    burstDirection=dir;
                }
            }
        }else if(aimedBurst && Time.time-firedAt<(beam!=null?.16f:.095f)){
            dir=burstDirection;
        }
        var t=visual.transform;
        float sign=hero.transform.lossyScale.x<0?-1:1;
        var local=new Vector2(sign*dir.x,dir.y);
        float flip=local.x>0?-1f:1f;
        float size=scale*(rosary?1.15f:beam!=null?1.19f:1.01f)*Mathf.Lerp(.7f,1f,opening);
        t.localScale=new Vector3(size*flip,size,1);
        var bore=muzzle-socket;
        t.localRotation=Quaternion.Euler(0,0,Vector2.SignedAngle(new Vector2(bore.x*flip,bore.y),local));
        // Solve the original firing point first. Grow only behind it so the
        // same aim, lock and wall tests still produce the same projectile.
        var barrel=t.TransformVector(bore);
        var tip=grip+barrel;
        float length=barrel.magnitude;
        float clearance=float.PositiveInfinity;
        if(desiredScale>1f && length>.0001f){
            float reach=length*(SupportLayout.MaxScale-1f)+SupportLayout.RearMargin;
            var rear=Physics2D.Raycast(grip,-dir,reach,1<<8);
            if(rear.collider)clearance=rear.distance;
        }
        SupportScale=SupportLayout.Scale(desiredScale,opening,offset.magnitude,length,clearance);
        size*=SupportScale;
        t.localScale=new Vector3(size*flip,size,1);
        t.position=tip-t.TransformVector(muzzle);
        supportTip=tip;
        supportTip.z=origin.z;
        renderer.enabled=true;
        renderer.color=Color.white;
        if(beam!=null && !firing){
            float age=Time.time-firedAt;
            if(!aimedBurst && age<.095f)beam.Align(supportTip,dir,t);
            beam.SupportAt(supportTip,dir,main.sortingLayerID,main.sortingOrder+3,age,lead,SupportScale);
        }
        return dir;
    }
    public Transform ShootSupport(Vector2 direction,float spread){
        var origin=hero.transform.position;
        var tip=supportTip;
        Transform shot;
        if(beam!=null){
            // Never call Begin on a floating Weaver. It has no wind-up,
            // charge level or ownership of the player's motion constraints.
            beam.Fire(origin,tip,direction,out shot);
            firedAt=Time.time;
            beam.SupportAt(tip,direction,main.sortingLayerID,main.sortingOrder+3,0,-1,SupportScale);
        }else LaunchRound(origin,ref tip,direction,spread,out shot,out _);
        return shot;
    }
}
