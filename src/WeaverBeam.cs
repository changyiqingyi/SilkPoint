using System;
using UnityEngine;
using Object=UnityEngine.Object;

namespace SilkPoint;

internal sealed class WeaverBeam : IDisposable
{
    public const float Windup=WeaverTiming.Windup;
    readonly GameObject stage,impact,glint;
    readonly Transform rail,light;
    readonly SpriteRenderer glow;
    Sprite ringFrame;
    float ringPixels,ringShift;
    int alignedFrames;
    readonly Animator chargeAnimator;
    readonly AnimationClip chargeClip;
    bool following;
    readonly WeaverCharge clock=new();
    readonly WeaverBlade blade;
    readonly Rigidbody2D motion;
    RigidbodyConstraints2D added;
    Vector2 anchorPosition;
    public float Fill=>clock.Fill(Time.time);
    public float RingFill=>clock.RingFill(Time.time);
    public float Elapsed=>clock.Elapsed(Time.time);
    float maxDrift;
    int glowSamples,glowChanges;
    Sprite previousGlow;

    public int Power{get;private set;}=1;
    public bool RapidHeld{get;private set;}
    public bool Braced=>Charging || RapidHeld;
    public void Release(){
        if(RapidHeld)Unlock();
        else clock.Release(Time.time);
    }
    public void HideGlow(){if(glint)glint.SetActive(false);}
    void Unlock(){
        bool rapid=RapidHeld;
        RapidHeld=false;
        if(motion && added!=0)motion.constraints &= ~added;
        added=0;
        if(rapid && motion)
            Plugin.TraceLock($"weaverUnlock t={Time.time:F3} maxDrift={maxDrift:F3} constraints={motion.constraints} position={motion.position}");
    }
    public float Progress=>Charging?Mathf.Clamp01(clock.Elapsed(Time.time)/Windup):0f;
    readonly DamageEnemies damage;
    readonly BoxCollider2D box;
    readonly AudioClip antic;
    readonly AudioSource audio;
    // Art and damage are separate siblings. Widen each once across the bore.
    const float WidthScale=3f;
    Vector3 ArtScale(float length)=>new Vector3(length,WeaverMotion.ArtScale(Power),1);
    Vector3 BeamScale(float length,float originalHeight)=>new Vector3(length,originalHeight*WidthScale*Power,1);
    readonly float railHeight;
    readonly RaycastHit2D[] hits=new RaycastHit2D[4];
    readonly ContactFilter2D terrain;
    readonly ParticleSystem strands,poisonTrail;
    Vector3 strandStart,strandEnd;
    float expires,fired;
    public bool Charging=>clock.Active;
    public bool Ready=>clock.Ready(Time.time);
    public bool Valid=>stage && impact && rail && damage && box;
    public bool Owns(GameObject source)=>source && rail && source.transform.IsChildOf(rail);
    public string Details=>$"nativeRail={rail.name} width={box.size.y*railHeight*WidthScale:F3} widthScale={WidthScale} strands={strands!=null} glint={glint!=null} clip={chargeClip?.name} trail={light!=null} charge={Windup:F2}";

    public WeaverBeam(HeroController hero,AudioSource speaker,AudioClip cue){

        motion=hero.GetComponent<Rigidbody2D>();
        audio=speaker;
        antic=cue;
        var source=hero.transform.Find("Tool Effects/WebShot Effects/SnipeShot Impact");
        if(!source)throw new InvalidOperationException("Missing Weaver SnipeShot Impact");
        var filter=new ContactFilter2D();
        filter.SetLayerMask(1<<8);
        filter.useTriggers=false;
        terrain=filter;
        stage=new GameObject("SilkPoint Weaver FX");
        stage.SetActive(false);
        try{
            // Keep the world-space hit independent of subsequent recoil and facing.
            impact=Object.Instantiate(source.gameObject,stage.transform,false);
            impact.SetActive(false);
            var body=impact.GetComponent<Rigidbody2D>() ?? impact.AddComponent<Rigidbody2D>();
            body.bodyType=RigidbodyType2D.Kinematic;
            body.useFullKinematicContacts=true;
            var keeper=impact.GetComponent<KeepWorldPosition>();
            if(keeper)keeper.enabled=false;
            rail=impact.transform.Find("SnipeShot Trail");
            if(!rail)throw new InvalidOperationException("Missing native SnipeShot Trail");
            box=rail.GetComponent<BoxCollider2D>();
            damage=rail.GetComponent<DamageEnemies>();
            if(!box || !damage)throw new InvalidOperationException("Missing Weaver damage components");
            var flip=rail.GetComponent<DeactivateOnParentScaleFlip>();
            if(flip)flip.enabled=false;
            railHeight=Mathf.Abs(rail.localScale.y);
            // The stock trail sprite is offset and longer than its hit box.
            // Move only its renderer to a separate, unscaled visual pivot.
            var sprite=rail.Find("Sprite");
            var ink=sprite?sprite.GetComponent<SpriteRenderer>():null;
            if(ink && ink.sprite && ink.sprite.bounds.size.x>.001f){
                light=new GameObject("SilkPoint beam art").transform;
                light.SetParent(impact.transform,false);
                sprite.SetParent(light,false);
                blade=new WeaverBlade(light,ink,box.size.y*railHeight);
                var bounds=ink.sprite.bounds;
                var s=sprite.localScale;
                s.x=1f/bounds.size.x;
                sprite.localScale=s;
                sprite.localPosition=new Vector3(.5f-bounds.center.x*s.x,-bounds.center.y*s.y,sprite.localPosition.z-.001f);
            }
            var charge=hero.transform.Find("Tool Effects/WebShot_antic_effect");
            if(charge){
                glint=Object.Instantiate(charge.gameObject,stage.transform,false);
                glint.SetActive(false);
                glow=glint.GetComponentInChildren<SpriteRenderer>(true);
                chargeAnimator=glint.GetComponentInChildren<Animator>(true);
                if(chargeAnimator && chargeAnimator.runtimeAnimatorController){
                    foreach(var clip in chargeAnimator.runtimeAnimatorController.animationClips){
                        if(!clip || clip.length<=0)continue;
                        if(!chargeClip || Mathf.Abs(clip.length-7f/16f)<Mathf.Abs(chargeClip.length-7f/16f))chargeClip=clip;
                    }
                    // Drive native frames from the shot clock, then hold the final pose.
                    if(chargeClip)chargeAnimator.enabled=false;
                }
            }
            var fx=source.parent.Find("Pt SnipeStrands");
            if(fx){
                var trail=Object.Instantiate(fx.gameObject,stage.transform,false);
                trail.SetActive(false);
                var poison=trail.transform.Find("Pt Poison Trail");
                if(poison){poison.gameObject.SetActive(false);poisonTrail=poison.GetComponent<ParticleSystem>();}
                strands=trail.GetComponent<ParticleSystem>();
            }

            stage.SetActive(true);
        }catch{Dispose();throw;}
    }
    public void Dispose(){
        Unlock();
        blade?.Dispose();
        if(stage){stage.SetActive(false);Object.Destroy(stage);}
    }
    public void Begin(bool rapid){
        // A rapid volley holds the same position as a normal charge, but
        // never starts the charge clock or increases the level of a shot.
        RapidHeld=rapid;
        if(!rapid)clock.Begin(Time.time);
        maxDrift=0;
        glowSamples=glowChanges=0;
        previousGlow=null;
        if(motion){
            anchorPosition=motion.position;
            added=RigidbodyConstraints2D.FreezePosition & ~motion.constraints;
            motion.linearVelocity=Vector2.zero;
            motion.constraints|=added;
        }
        alignedFrames=0;
        ringShift=0;
        if(!rapid && antic)audio.PlayOneShot(antic,.50f);
    }
    public void Cancel(){
        if(Charging && audio)audio.Stop();
        clock.Cancel();
        Unlock();
        HideGlow();
    }
    public void Tick(){
        if(Braced && motion)maxDrift=Mathf.Max(maxDrift,Vector2.Distance(anchorPosition,motion.position));
        if(strands && strands.gameObject.activeSelf){
            float t=(Time.time-fired)/.08f;
            strands.transform.position=Vector3.Lerp(strandStart,strandEnd,t);
            if(t>=1 && strands.isEmitting)strands.Stop(false,ParticleSystemStopBehavior.StopEmitting);
            if(t>=1 && poisonTrail && poisonTrail.isEmitting)poisonTrail.Stop(true,ParticleSystemStopBehavior.StopEmitting);
            if(t>4)strands.gameObject.SetActive(false);
        }
        if(impact.activeSelf){
            blade?.Frame(Time.time-fired,Power);
            if(Time.time>=expires)impact.SetActive(false);
        }
    }
    public void Align(Vector3 tip,Vector2 dir,Transform gun){
        if(!following || !light || !impact.activeInHierarchy)return;
        Vector2 toEnd=strandEnd-tip;
        float distance=toEnd.magnitude;
        if(distance<.01f || Vector2.Dot(toEnd,dir)<.94f*distance)return;
        // Pivot at the muzzle. Jumping changes the visible line only.
        if(gun)gun.RotateAround(tip,Vector3.forward,Vector2.SignedAngle(dir,toEnd));
        light.rotation=Rotation(toEnd);
        light.localScale=ArtScale(distance);
        strandStart=tip;
    }
    public void AimAt(Vector3 tip,Vector2 dir,int layer,int order){
        if(!Charging)return;
        if(!glint)return;
        float elapsed=clock.Elapsed(Time.time);
        float fill=Fill;
        float pulse=.5f-.5f*Mathf.Cos(elapsed*12f);
        // The last key is the native fade-out. Sustain the bright middle keys.
        float frameTime=elapsed<Windup?.50f*Progress:.50f+.18f*Mathf.Sin((elapsed-Windup)*8);
        DrawArc(tip,dir,layer,order,frameTime,1f+fill*.48f+.08f*pulse,.78f+.22f*pulse);
    }
    public void RapidAt(Vector3 tip,Vector2 dir,int layer,int order,float age,bool held){
        if(!glint)return;
        var arc=WeaverMotion.RapidArc(age,held);
        if(arc.alpha<=0){HideGlow();return;}
        DrawArc(tip,dir,layer,order,arc.frame,1f+.12f*arc.alpha,arc.alpha);
    }
    bool previewSeen;
    public void SupportAt(Vector3 tip,Vector2 dir,int layer,int order,float age,float lead,float modelScale){
        if(!glint)return;
        var arc=WeaverMotion.SupportArc(age,lead);
        if(arc.alpha<=0){HideGlow();return;}
        int before=glowSamples;
        if(age==0)previewSeen=false;
        // A little more glow for the larger sprite, without widening the ray.
        float ringScale=(.90f+.10f*arc.alpha)*Mathf.Lerp(1f,modelScale,.5f);
        DrawArc(tip,dir,layer,order,arc.frame,ringScale,arc.alpha,true);
        if(glowSamples>before && (before==0 || (lead>0 && !previewSeen))){
            if(lead>0)previewSeen=true;
            Plugin.TraceLock($"supportArc visible t={Time.time:F3} age={age:F3} lead={lead:F3} dir={dir}");
        }
    }
    void DrawArc(Vector3 tip,Vector2 dir,int layer,int order,float frameTime,float scale,float alpha,bool support=false){
        glint.transform.localScale=Vector3.one*scale;
        glint.transform.SetPositionAndRotation(tip,Rotation(dir));
        if(!glint.activeSelf)glint.SetActive(true);
        if(chargeClip && chargeAnimator){
            chargeAnimator.gameObject.SetActive(true);
            chargeClip.SampleAnimation(chargeAnimator.gameObject,frameTime*chargeClip.length);
        }
        if(glow){
            glow.enabled=true;
            var tint=glow.color;
            tint.a=alpha;
            glow.color=tint;
            glow.sortingLayerID=layer;
            glow.sortingOrder=order;
            // The stock sprite pivot is behind the arc in texture space.
            // Translate the effect after sampling so scale and rotation are included.
            var frame=glow.sprite;
            if(frame && glow.isVisible && glow.gameObject.activeInHierarchy){
                glowSamples++;
                if(frame!=previousGlow){glowChanges++;previousGlow=frame;}
            }
            if((support || dir.y>0) && frame){
                if(frame!=ringFrame){
                    ringFrame=frame;
                    ringPixels=WeaverTiming.ArcOffset(frame.name);
                }
                var anchor=glow.transform.TransformPoint(new Vector3(ringPixels/frame.pixelsPerUnit,0,0));
                var offset=tip-anchor;
                offset.z=0;
                glint.transform.position+=offset;
                ringShift=Vector2.Dot(offset,dir);
                alignedFrames++;
            }
        }
    }
    static Quaternion Rotation(Vector2 dir)=>Quaternion.Euler(0,0,Mathf.Atan2(dir.y,dir.x)*Mathf.Rad2Deg-180f);
    float Trace(Vector2 start,Vector2 dir,float length){
        int n=Physics2D.Raycast(start,dir,terrain,hits,length);
        for(int i=0;i<n;i++)length=Mathf.Min(length,hits[i].distance);
        return length;
    }
    static float Reach(Vector3 origin,Vector2 dir){
        var gc=GameCameras.instance;
        var cam=gc?gc.mainCamera:null;
        if(!cam)return 25f;
        var p=cam.WorldToViewportPoint(origin);
        var q=cam.WorldToViewportPoint(origin+(Vector3)dir)-p;
        float x=Mathf.Abs(q.x)<.00001f?float.PositiveInfinity:((q.x>0?1f:0f)-p.x)/q.x;
        float y=Mathf.Abs(q.y)<.00001f?float.PositiveInfinity:((q.y>0?1f:0f)-p.y)/q.y;
        float d=Mathf.Min(x,y);
        return float.IsInfinity(d)||float.IsNaN(d)?25f:Mathf.Max(25f,d);
    }
    public string Fire(Vector3 hero,Vector3 tip,Vector2 dir,out Transform shot){
        following=false;
        float elapsed=Charging?clock.Elapsed(Time.time):0;
        Power=Charging?clock.Level(Time.time):1;
        float drift=Braced && motion?Vector2.Distance(anchorPosition,motion.position):0;
        int priorArc=!Charging?glowSamples:0,priorChanges=!Charging?glowChanges:0;
        if(!Charging){
            if(!RapidHeld)maxDrift=0;
            glowSamples=glowChanges=alignedFrames=0;
            ringShift=0;previousGlow=null;
        }
        // Preserve the original anchor and constraint mask across shots.
        if(RapidHeld)HideGlow();
        else Cancel();
        impact.SetActive(false);
        // Clip the segment inside the weapon too, so a muzzle past a thin
        // wall cannot start a new beam on the far side.
        Vector2 path=tip-hero;
        float near=Trace(hero,path.normalized,path.magnitude);
        var start=tip-(Vector3)dir*Mathf.Min(dir.y==0?1.75f:.75f,Mathf.Max(0,Vector2.Dot(path,dir)));
        float limit=Reach(start,dir);
        if(near<path.magnitude-.001f){
            start=hero;
            limit=Mathf.Min(limit,near);
        }
        float length=Trace(start,dir,limit);
        var end=start+(Vector3)dir*length;
        end.z=hero.z-.003f;
        bool wall=length<limit-.001f || near<path.magnitude-.001f;
        shot=rail;
        if(length>.015f){
            // Asset convention: impact at the far end, local +X points back.
            impact.transform.SetPositionAndRotation(end,Rotation(dir));
            impact.transform.localScale=Vector3.one;
            rail.localRotation=Quaternion.identity;
            rail.localPosition=new Vector3(0,0,rail.localPosition.z);
            rail.localScale=BeamScale(length,railHeight);
            box.offset=new Vector2(.5f,0);
            box.size=new Vector2(1,box.size.y);
            box.enabled=true;
            rail.gameObject.SetActive(true);
            impact.SetActive(true);
            damage.SetDirection(Mathf.Repeat(Mathf.Atan2(dir.y,dir.x)*Mathf.Rad2Deg,360f));
            fired=Time.time;
            blade?.Frame(0,Power);
            expires=fired+.16f;
            following=near>=path.magnitude-.001f && Vector3.Dot(end-tip,dir)>.01f;
            strandStart=following?tip:start;
            strandEnd=end;
            if(light){
                light.localRotation=Quaternion.identity;
                light.localScale=ArtScale(Vector2.Distance(strandStart,end));
            }
            if(strands){
                strands.transform.SetPositionAndRotation(strandStart,Rotation(dir));
                bool venom=GlobalSettings.Gameplay.PoisonPouchTool.IsEquipped;
                if(poisonTrail)poisonTrail.gameObject.SetActive(venom);
                strands.gameObject.SetActive(true);
                if(venom && poisonTrail)poisonTrail.Play(true);
                strands.Play(false);
            }
        }
        return $"beam=True power={Power} braced={RapidHeld} drift={drift:F3} maxDrift={Mathf.Max(maxDrift,drift):F3} glowSamples={glowSamples} glowChanges={glowChanges} priorArc={priorArc}/{priorChanges} blade={blade!=null && Power>1} width={box.size.y*Mathf.Abs(rail.lossyScale.y):F3} artScale={(light?light.localScale.y:0f):F1} follow={following} arcFrames={alignedFrames} arcShift={ringShift:F3} charge={elapsed:F3} length={length:F2} wall={wall} tip={tip-hero} end={end-hero} active={rail.gameObject.activeInHierarchy} collider={box.enabled} prefabDamage={(rail.gameObject.activeInHierarchy?damage.GetDamageDealt():0)}";
    }
}
