using UnityEngine;
using UnityEngine.SceneManagement;

namespace SilkPoint;

internal sealed partial class GunShot
{
    HealthManager lockOn;
    Rigidbody2D bullet;
    float turn,nextScan;
    int launchRoom;
    public string Tracking{get;private set;}
    public float Turned=>turn;

    void DropLock(){
        lockOn=null;
        bullet=null;
    }
    // A summoned enemy can stay in EnumerateActiveEnemies with positive HP
    // while its FSM has hidden the mesh and disabled its damage collider.
    // Never use Renderer.isVisible: out-of-view enemies remain legitimate.
    static float nextFilterLog;
    static bool Eligible(HealthManager target,bool report=false){
        if(!target || !Plugin.CombatTarget(target))return false;
        bool active=target.isActiveAndEnabled && !target.isDead && target.hp>0 && !target.IsInvincible;
        if(!active)return false;
        bool dormant=target.TryGetComponent<PlayMakerFSM>(out var fsm) && fsm.ActiveStateName=="Dormant";
        bool rendered=!target.TryGetComponent<MeshRenderer>(out var mesh) || (mesh.enabled && !mesh.forceRenderingOff);
        bool simulated=!target.TryGetComponent<Rigidbody2D>(out var body) || body.simulated;
        // Bosses with a separate hit proxy need no collider on their root.
        bool hurtbox=target.TryGetComponent<HitBoxProxy>(out var proxy)?proxy.IsActive:
            !target.TryGetComponent<Collider2D>(out var box) || box.enabled;
        bool ready=ForgePath.Targetable(active,dormant,rendered,simulated,hurtbox);
        if(report && !ready && Time.time>=nextFilterLog){
            nextFilterLog=Time.time+.7f;
            Plugin.TraceLock($"forgeSkip target={target.name} id={target.GetInstanceID()} dormant={dormant} rendered={rendered} physics={simulated} hurtbox={hurtbox} t={Time.time:F3}");
        }
        return ready;
    }

    RaycastHit2D[] blockers;
    HealthManager FirstBody(Vector2 from,HealthManager target){
        Vector2 delta=(Vector2)target.TargetPoint-from;
        blockers??=new RaycastHit2D[8];
        var filter=new ContactFilter2D();
        filter.SetLayerMask(1<<11);
        filter.useTriggers=true;
        int count=Physics2D.Raycast(from,delta.normalized,filter,blockers,delta.magnitude);
        for(int i=0;i<count;i++){
            var hit=blockers[i].collider;
            if(!hit)continue;
            var first=hit.GetComponentInParent<HealthManager>();
            if(first==target)return target;
            if(Eligible(first) && !Physics2D.Linecast(from,first.TargetPoint,1<<8).collider)return first;
        }
        return target;
    }

    void Guide(float aimY){
        DropLock();
        Tracking=null;
        turn=0;
        if(Weapon!=1)return;
        if(!ForgePath.Allowed(Weapon,aimY)){
            Tracking="down";
            Plugin.TraceLock($"forgeStraight #{Number} support={Support} down=True");
            return;
        }
        bullet=GetComponent<Rigidbody2D>();
        if(!bullet || !bullet.simulated){DropLock();return;}
        launchRoom=SceneManager.GetActiveScene().handle;
        Tracking="straight";
        Acquire(bullet.position,bullet.linearVelocity);
        if(!lockOn)Plugin.TraceLock($"forgeStraight #{Number} support={Support} down=False");
    }
    void Acquire(Vector2 from,Vector2 velocity){
        nextScan=Time.time+ForgePath.Retry;
        Vector2 forward=velocity.normalized;
        float best=float.PositiveInfinity;
        HealthManager chosen=null;
        int candidates=0;
        foreach(var enemy in HealthManager.EnumerateActiveEnemies()){
            if(!Eligible(enemy,true))continue;
            Vector2 point=enemy.TargetPoint;
            Vector2 offset=point-from;
            float score=ForgePath.Score(offset.magnitude,Vector2.Dot(forward,offset.normalized));
            if(float.IsInfinity(score) || Physics2D.Linecast(from,point,1<<8).collider)continue;
            candidates++;
            if(score>=best)continue;
            best=score;chosen=enemy;
        }
        // A solid enemy in the way would absorb the shot. Aim for that
        // enemy from the outset rather than tracking a body behind it.
        var requested=chosen;
        if(chosen && candidates>1)chosen=FirstBody(from,chosen);
        lockOn=chosen;
        if(!chosen)return;
        Tracking=chosen.name;
        Vector2 delta=(Vector2)chosen.TargetPoint-from;
        Plugin.TraceLock($"forgeLock #{Number} support={Support} target={Tracking} id={chosen.GetInstanceID()} from={from} to={chosen.TargetPoint} velocity={velocity} angle={Vector2.Angle(velocity,delta):F1} distance={delta.magnitude:F1} age={Time.time-FiredAt:F3} candidates={candidates} front={requested!=chosen} type={(int)chosen.EnemyType}");
    }
    void FixedUpdate(){
        if(!bullet)return;
        try{Steer();}catch(System.Exception e){DropLock();Plugin.TraceLock("forgeLock released "+e.Message);}
    }
    void Steer(){
        if(!bullet.simulated || !Owner || Owner.cState==null || Owner.cState.dead ||
            Owner.cState.transitioning || SceneManager.GetActiveScene().handle!=launchRoom){
            DropLock();return;
        }
        Vector2 from=bullet.position,v=bullet.linearVelocity;
        if(v.sqrMagnitude<1f){DropLock();return;}
        if(!Eligible(lockOn) || Physics2D.Linecast(from,lockOn.TargetPoint,1<<8).collider){
            if(lockOn){
                Plugin.TraceLock($"forgeDrop #{Number} target={Tracking} id={lockOn.GetInstanceID()} inactive={!Eligible(lockOn)} age={Time.time-FiredAt:F3}");
                lockOn=null;
                Tracking="straight";
                nextScan=0;
            }
            if(Time.time<nextScan)return;
            Acquire(from,v);
            if(!lockOn)return;
        }
        Vector2 delta=(Vector2)lockOn.TargetPoint-from;
        if(!ForgePath.Turn(v.x,v.y,delta.x,delta.y,Time.fixedDeltaTime,out var x,out var y,out var change))return;
        Vector2 next=new Vector2(x,y);
        // A clear direct path may still have a wall inside the turn.
        if(Mathf.Abs(change)>.1f && Physics2D.Raycast(from,next.normalized,v.magnitude*Time.fixedDeltaTime+.18f,1<<8).collider){
            next=delta.normalized*v.magnitude;
            change=Vector2.Angle(v,next);
        }
        turn+=Mathf.Abs(change);
        bullet.linearVelocity=next;
        bullet.rotation=Mathf.Atan2(next.y,next.x)*Mathf.Rad2Deg;
    }
}
