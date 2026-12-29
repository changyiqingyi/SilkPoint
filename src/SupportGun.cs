using UnityEngine;

namespace SilkPoint;

internal sealed partial class SilkGun
{
    Vector3 supportTip;
    public void TickSupport(){beam?.Tick();}
    public void HideSupport(){
        if(renderer)renderer.enabled=false;
    }
    public float SupportSide(){
        // Unfold into the open side when clinging to a wall or backing up against it.
        if(OnWall)return -WallSide;
        float back=hero.cState.facingRight?-1f:1f;
        return Physics2D.Raycast(hero.transform.position,Vector2.right*back,1.4f,1<<8).collider?-back:back;
    }
    public Vector2 PositionSupport(int slot,Vector2 aim,float back,float elapsed){
        var origin=hero.transform.position;
        float phase=elapsed*4.2f+slot*1.94f;
        float pulse=GripFit.ShotPulse(Time.time-firedAt);
        float opening=Mathf.Clamp01(Mathf.Min((elapsed+.025f)/.22f,((float)OverdriveCycle.Duration-elapsed)/.24f));
        float fan=Mathf.SmoothStep(.30f,1f,opening);
        var offset=new Vector2(back*((slot==1?2.47f:1.99f)+.045f*Mathf.Cos(phase)),
            (1-slot)*1.115f+.075f+.062f*Mathf.Sin(phase))*fan;
        // A small convergence angle keeps the volley on the same aiming line at midrange.
        Vector2 dir=(aim*8.5f-offset).normalized;
        offset-=dir*(.095f*pulse);
        var hit=Physics2D.Raycast(origin,offset.normalized,offset.magnitude+.25f,1<<8);
        if(hit.collider)offset=offset.normalized*Mathf.Max(0,hit.distance-.25f);
        var grip=origin+new Vector3(offset.x,offset.y,-.004f);
        var t=visual.transform;
        float sign=hero.transform.lossyScale.x<0?-1:1;
        var local=new Vector2(sign*dir.x,dir.y);
        float flip=local.x>0?-1f:1f;
        float size=scale*(rosary?1.15f:beam!=null?1.19f:1.01f)*Mathf.Lerp(.7f,1f,opening);
        t.localScale=new Vector3(size*flip,size,1);
        var bore=muzzle-socket;
        t.localRotation=Quaternion.Euler(0,0,Vector2.SignedAngle(new Vector2(bore.x*flip,bore.y),local));
        t.position=grip-t.TransformVector(socket);
        supportTip=t.TransformPoint(muzzle);
        supportTip.z=origin.z;
        renderer.enabled=true;
        renderer.color=Color.white;
        if(beam!=null && Time.time-firedAt<.095f)beam.Align(supportTip,dir,t);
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
        }else LaunchRound(origin,ref tip,direction,spread,out shot,out _);
        return shot;
    }
}
