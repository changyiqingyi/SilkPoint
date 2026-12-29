using System;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;


namespace SilkPoint;

public sealed partial class Plugin
{
    readonly OverdriveCycle overdrive=new();
    readonly SilkGun[] supports=new SilkGun[5];
    readonly int[] volleys=new int[5];
    readonly int[] huntTargets=new int[FireCycle.Pellets];
    ConfigEntry<bool> overdriveEnabled;
    ConfigEntry<float> supportScale;
    void BindSupportScale(){
        supportScale=Config.Bind("Overdrive","SupportScale",SupportLayout.DefaultScale,
            new ConfigDescription("副枪展开后的大小。1.0 为原尺寸，不改变枪口、弹道或判定。",
                new AcceptableValueRange<float>(1f,SupportLayout.MaxScale)));
    }
    HeroController boundHero;
    bool furyVisible,hadNativeRage;
    bool pendingBind,bindWithWeaver;
    readonly WeaverBell bell=new();
    PlayMakerFSM ownedBell;
    int bindRoom,clockFrame=-1,primaryFrame=-1;
    Vector2 primaryAim;

    [HarmonyPostfix,HarmonyPatch(typeof(HeroController),"BindCompleted")]
    static void AfterBind(HeroController __instance){
        if(!live || !live.isActiveAndEnabled || !live.overdriveEnabled.Value ||
            !__instance || __instance!=HeroController.UnsafeInstance)return;
        var state=__instance.cState;
        if(state==null || state.dead || state.transitioning || state.hazardDeath || state.hazardRespawning)return;
        int room=SceneManager.GetActiveScene().handle;
        if(live.boundHero!=__instance || live.bindRoom!=room)live.EndOverdrive("owner");
        live.boundHero=__instance;
        live.bindRoom=room;
        live.pendingBind=true;
        live.bindWithWeaver=live.selected && live.weapon==3;
        live.Logger.LogDebug($"overdrive bind completed t={Time.time:F3} room={room} gun={(live.selected?live.weapon:0)}");
    }

    [HarmonyPostfix,HarmonyPatch(typeof(HeroController),"BindInterrupted")]
    static void BindCancelled(HeroController __instance){
        if(live && live.isActiveAndEnabled && __instance==HeroController.UnsafeInstance && live.overdriveEnabled.Value)
            live.Logger.LogDebug($"overdrive bind interrupted t={Time.time:F3} active={live.overdrive.Active} remaining={live.overdrive.Remaining*OverdriveCycle.Duration:F2}");
    }

    bool Overloaded(HeroController h)=>overdrive.Active && h && h==boundHero;
    // Borrow only the native Fury screen effect. Its status is a set, not
    // a reference count, so never clear it while Beast still owns it.
    void SetFury(bool visible){
        var h=HeroController.UnsafeInstance;
        bool beast=h && h.WarriorState.IsInRageMode;
        if(visible && (!furyVisible || hadNativeRage && !beast)){
            StatusVignette.AddStatus(StatusVignette.StatusTypes.InRageMode);
        }else if(!visible && furyVisible && !beast){
            StatusVignette.RemoveStatus(StatusVignette.StatusTypes.InRageMode);
        }
        if(visible!=furyVisible || beast!=hadNativeRage)Logger.LogDebug($"overdrive vignette={visible} beast={beast} t={Time.time:F3}");
        furyVisible=visible;
        hadNativeRage=beast;
    }
    void SyncOverdrive(HeroController h){
        if(!overdrive.Active && !pendingBind)return;
        if(!overdriveEnabled.Value){EndOverdrive("disabled");return;}
        if(!h || h!=boundHero || h.cState==null || h.cState.dead || h.cState.hazardDeath ||
            h.cState.hazardRespawning || h.cState.transitioning || bindRoom!=SceneManager.GetActiveScene().handle){
            EndOverdrive("exit");return;
        }
        if(Time.timeScale<=0 || !Application.isFocused || h.cState.isPaused)return;
        // BindCompleted can arrive before the native recovery pose is released.
        if(pendingBind && !h.cState.isBinding && !h.cState.focusing && h.isActiveAndEnabled && h.CanInput()){
            pendingBind=false;
            bool refresh=overdrive.Active;
            if(refresh)Logger.LogDebug($"overdrive timer reset from={overdrive.Remaining*OverdriveCycle.Duration:F3} to=6 beast={h.WarriorState.IsInRageMode}");
            if(!refresh)Array.Clear(volleys,0,volleys.Length);
            overdrive.Begin();
            bell.Bind(bindWithWeaver && selected && weapon==3);
            clockFrame=Time.frameCount;
            Logger.LogDebug($"overdrive {(refresh?"refresh":"begin")} t={Time.time:F3} hero={h.name} seconds={OverdriveCycle.Duration} gun={(selected?weapon:0)} ammo={magazine.Count}");
        }
        if(overdrive.Active){
            SetFury(selected);
            SyncBell(h);
        }
        // A completed Bind in the last recovery frames has already earned
        // the refresh. Do not drop the vignette before control returns.
        if(!overdrive.Active || pendingBind || clockFrame==Time.frameCount)return;
        clockFrame=Time.frameCount;
        overdrive.Advance(Time.deltaTime);
        if(!overdrive.Active)EndOverdrive("elapsed",true);
    }
    void EndOverdrive(string reason,bool expired=false){
        if(overdrive.Active || expired){
            Logger.LogDebug($"overdrive end t={Time.time:F3} reason={reason} seconds={overdrive.Elapsed:F3} volleys={volleys[1]}/{volleys[2]}/{volleys[3]}/{volleys[4]} ammo={magazine.Count}");
            // Empty guns may have started firing for free. Stop their motor
            // before returning control to the ordinary empty-magazine check.
            if(weapon==4 && magazine.Count==0)gun?.CancelCharge();
        }
        // Holding the last rapid shot must not start a rooted charge on expiry.
        if(weapon==3 && (expired || overdrive.Active)){
            held=false;
            if(gun?.RapidWeaver==true)gun.EndRapid();
        }
        DropBell(reason);
        overdrive.Stop();
        if(furyVisible)SetFury(false);
        if(!expired)pendingBind=false;
        if(!pendingBind)boundHero=null;
        ReleaseSupports();
    }

    string bellState;
    int bellFrame;
    void SyncBell(HeroController h){
        if(!selected || weapon!=3){DropBell("switch");return;}
        if(!bell.Pending && !ownedBell)return;
        try{
            if(ownedBell){
                if(bellFrame==Time.frameCount)return;
                var state=ownedBell.ActiveStateName;
                if(!ownedBell.gameObject.activeSelf ||
                    state=="Burst" || state=="Burst 2" || state=="Disappear" ||
                    state=="Disappear 2" || state=="Ended" || state=="Disable"){
                    Logger.LogDebug($"weaverBell ended state={state} t={Time.time:F3}");
                    ownedBell=null;
                }else{
                    // Hit waits one frame before Burst spawns the visual.
                    if(state=="Hit" || state=="Hit 2")return;
                    if(state!=bellState || bell.Pending){
                        Logger.LogDebug($"weaverBell state={state} shielding={h.WillDoBellBindHit()} refresh={bell.Pending} t={Time.time:F3}");
                        bellState=state;
                    }
                    bell.Clear();
                    return;
                }
            }
            if(!bell.Pending)return;
            var fsm=h.bellBindFSM;
            if(!fsm || fsm.gameObject==h.gameObject){
                bell.Clear();
                Logger.LogWarning("weaverBell missing native Bell Bind object");
                return;
            }
            // Equipped Bell Bind can still be playing its native exit animation.
            // Never take over a shield we did not spawn.
            if(!bell.Claim(fsm.gameObject.activeSelf))return;
            ownedBell=fsm;
            bellState=null;
            bellFrame=Time.frameCount;
            fsm.gameObject.SetActive(true);
            Logger.LogDebug($"weaverBell start t={Time.time:F3} state={fsm.ActiveStateName}");
        }catch(Exception e){
            DropBell("error");
            Logger.LogWarning("weaverBell unavailable "+e);
        }
    }
    void DropBell(string reason){
        bell.Clear();
        var fsm=ownedBell;
        ownedBell=null;
        if(!fsm || !fsm.gameObject.activeSelf)return;
        try{
            // The native fade has its own HIT transition. End protection at
            // the deadline, then let the FSM retire its pooled bell and flags.
            var state=fsm.ActiveStateName;
            if(state=="Idle" || state=="Appear" || state=="Wait" || string.IsNullOrEmpty(state)){
                var shield=fsm.FsmVariables.FindFsmBool("Is Shielding");
                if(shield!=null)shield.Value=false;
                fsm.SendEvent("DISAPPEAR");
            }
            Logger.LogDebug($"weaverBell release reason={reason} state={state} t={Time.time:F3}");
        }catch(Exception e){Logger.LogWarning("weaverBell cleanup "+e);}
    }
    bool drivingStorm;
    void ReleaseSupports(){
        primaryFrame=-1;
        if(overdrive.Storm>0)Logger.LogDebug($"storm reset t={Time.time:F3} before={overdrive.Rate:F3} rate=1.000");
        drivingStorm=false;
        overdrive.Drive(0,false);
        for(int i=1;i<=4;i++){
            supports[i]?.Dispose();
            supports[i]=null;
        }

    }
    void UpdateSupports(bool show){
        try{
            bool justFired=primaryFrame==Time.frameCount;
            bool trigger=show && (justFired || held) && Free(owner) && owner.CanAttack() &&
                !owner.cState.isPaused && Application.isFocused && Time.timeScale>0;
            var controls=InputHandler.Instance;
            if(!controls || controls.inputActions==null){ReleaseSupports();return;}
            Vector2 aim=justFired?primaryAim:gun.Aim();

            bool hunt=weapon==1;
            double previous=overdrive.Storm;
            overdrive.Drive(weapon,trigger);
            bool driving=weapon==4 && trigger;
            if(drivingStorm!=driving || (previous!=overdrive.Storm && (overdrive.Storm==0 || overdrive.Storm==1)))
                Logger.LogDebug($"storm t={Time.time:F3} main={weapon} rate={overdrive.Rate:F2} held={trigger}");
            drivingStorm=driving;
            float back=gun.SupportSide();
            int wall=gun.Side;

            for(int id=1;id<=4;id++){
                // A previous Weaver burst still expires while that gun is in the hand.
                var mount=supports[id];
                mount?.TickSupport();
                if(id==weapon || !show){
                    mount?.HideSupport();
                    continue;
                }
                if(mount==null || !mount.Valid){
                    mount?.Dispose();
                    supports[id]=mount=new SilkGun(owner,id,true);
                }
                int slot=OverdriveCycle.Slot(weapon,id);
                float lead=id==3?overdrive.BeamLead(trigger):-1;
                bool firing=overdrive.TryAssist(id,weapon,trigger);
                var direction=mount.PositionSupport(slot,aim,back,(float)overdrive.Elapsed,hunt,firing,(float)overdrive.Storm,lead,supportScale.Value,out int target);
                if(!firing)continue;
                int count=id==2?FireCycle.Pellets:1;
                int group=shots+1;
                if(hunt && id==2)Array.Clear(huntTargets,0,huntTargets.Length);
                for(int pellet=0;pellet<count;pellet++){
                    float spread=id==2?FireCycle.Spread(pellet,aim.x,aim.y,wall):id==4?UnityEngine.Random.Range(-2f,2f):0f;
                    if(hunt && id==2 && wall==0)spread=ForgePath.HuntSpread(pellet);
                    var shot=mount.ShootSupport(direction,spread);
                    var mark=shot.GetComponent<GunShot>()??shot.gameObject.AddComponent<GunShot>();
                    mark.Arm(++shots,id,mount.Label,owner,group,false,false,1,true,true,aim.y,
                        hunt,hunt && id==2?huntTargets:null,pellet);
                }
                volleys[id]++;
                if(volleys[id]<=2 || id==3 || hunt || weapon==4)
                    Logger.LogDebug($"overdrive assist #{group} t={Time.time:F3} at={overdrive.Elapsed:F3} main={weapon} slot={slot} side={wall} weapon={mount.Label} rounds={count} aim={aim} dir={direction} ammo={magazine.Count} hunt={hunt} target={target} rate={overdrive.Rate:F3} scale={mount.SupportScale:F3} tipError={mount.SupportTipError:F5}");
            }
        }catch(Exception e){
            // Losing a tool asset must never take away ordinary gun controls.
            EndOverdrive("support error");
            Logger.LogWarning("Silk Overdrive stopped: "+e);
        }
    }
}
