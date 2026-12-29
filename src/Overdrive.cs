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
    ConfigEntry<bool> overdriveEnabled;
    HeroController boundHero;
    bool furyVisible,hadNativeRage;
    bool pendingBind;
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
            clockFrame=Time.frameCount;
            Logger.LogDebug($"overdrive {(refresh?"refresh":"begin")} t={Time.time:F3} hero={h.name} seconds={OverdriveCycle.Duration} gun={(selected?weapon:0)} ammo={magazine.Count}");
        }
        if(overdrive.Active)SetFury(selected);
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
        if(weapon==3 && (expired || overdrive.Active))held=false;
        overdrive.Stop();
        if(furyVisible)SetFury(false);
        if(!expired)pendingBind=false;
        if(!pendingBind)boundHero=null;
        ReleaseSupports();
    }

    void ReleaseSupports(){
        primaryFrame=-1;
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
                var direction=mount.PositionSupport(slot,aim,back,(float)overdrive.Elapsed);
                if(!overdrive.TryAssist(id,weapon,trigger))continue;
                int count=id==2?FireCycle.Pellets:1;
                int group=shots+1;
                for(int pellet=0;pellet<count;pellet++){
                    float spread=id==2?FireCycle.Spread(pellet,aim.x,aim.y,wall):id==4?UnityEngine.Random.Range(-2f,2f):0f;
                    var shot=mount.ShootSupport(direction,spread);
                    var mark=shot.GetComponent<GunShot>()??shot.gameObject.AddComponent<GunShot>();
                    mark.Arm(++shots,id,mount.Label,owner,group,false,false,1,true,true,aim.y);
                }
                volleys[id]++;
                if(volleys[id]<=2 || id==3)
                    Logger.LogDebug($"overdrive assist #{group} t={Time.time:F3} at={overdrive.Elapsed:F3} main={weapon} slot={slot} side={wall} weapon={mount.Label} rounds={count} aim={aim} dir={direction} ammo={magazine.Count}");
            }
        }catch(Exception e){
            // Losing a tool asset must never take away ordinary gun controls.
            EndOverdrive("support error");
            Logger.LogWarning("Silk Overdrive stopped: "+e);
        }
    }
}
