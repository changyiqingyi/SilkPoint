using System;
using System.Linq;
using BepInEx;
using HarmonyLib;
using HutongGames.PlayMaker.Actions;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SilkPoint;

[HarmonyPatch]
[BepInDependency("local.knightcrest",BepInDependency.DependencyFlags.SoftDependency)]
[BepInPlugin(Id, "SilkPoint", "1.1.8")]
public sealed partial class Plugin : BaseUnityPlugin
{
    const string Id="local.silkpoint";
    readonly FireCycle cycle=new();
    static Plugin live;
    internal static void TraceLock(string line){if(live)live.Logger.LogDebug(line);}
    Harmony patches;
    HeroController owner;
    SilkGun gun;
    GunHud hud;
    bool wasAttacking;
    string lastSprint;
    bool selected, held;
    int architectTrigger;
    int scene, shots;
    int weapon=1;
    readonly RosaryMagazine magazine=new();
    BepInEx.Configuration.ConfigEntry<int> remembered;
    BepInEx.Configuration.ConfigEntry<bool> rebalancedDamage;
    readonly Kick kick=new Kick();
    const string CrestId="local.knightcrest";
    Func<bool> steadyEquipped;
    void BindSteady(){
        try{
            if(!BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue(CrestId,out var kc) || !kc.Instance){
                Logger.LogInfo("Knight Crest absent, default gun recoil");
                return;
            }
            steadyEquipped=SteadyLink.Bind(kc.Instance.GetType().Assembly);
            if(steadyEquipped==null){
                Logger.LogInfo("KCSteady not present, default gun recoil");
                return;
            }
            Logger.LogInfo("KCSteady recoil integration ready");
        }catch(Exception e){Logger.LogWarning("KCSteady unavailable, default gun recoil: "+e.Message);}
    }
    bool IsSteady(){
        try{return steadyEquipped?.Invoke()??false;}
        catch(Exception e){
            steadyEquipped=null;
            Logger.LogWarning("KCSteady read failed, default gun recoil: "+e.Message);
            return false;
        }
    }
    internal static bool Braced(HeroController h)=>GunMode && live.weapon==3 && live.owner==h && live.gun?.WeaverBraced==true;
    [HarmonyPostfix,HarmonyPatch(typeof(HeroController),"UpdateMoveInput")]
    static void StopWalking(HeroController __instance){
        if(Braced(__instance))__instance.move_input=0;
    }
    [HarmonyPatch]
    static class BraceActions
    {
        internal static readonly string[] Names={"CanJump","CanDoubleJump","CanWallJump","CanDash","CanBackDash",
            "CanSprint","CanTryHarpoonDash","CanHarpoonDash","CanSuperJump","CanWallScramble"};
        [HarmonyTargetMethods]
        static System.Collections.Generic.IEnumerable<System.Reflection.MethodBase> Targets(){
            foreach(var name in Names)yield return AccessTools.Method(typeof(HeroController),name);
        }
        [HarmonyPostfix]
        static void Lock(HeroController __instance,ref bool __result){
            if(__result && Braced(__instance))__result=false;
        }
    }
    void Awake(){
        overdriveEnabled=Config.Bind("Overdrive","Enabled",true,"Silk Overdrive / 丝线过载. A successful Bind arms three supporting guns for six seconds.");
        rebalancedDamage=Config.Bind("Balance","RebalancedDamage",true,
            "Reduce Weaver kit scaling and support direct damage. 关闭后恢复 1.1.7 伤害。");
        BindSupportScale();
        remembered=Config.Bind("Input","LastWeapon",1,"1 Forge, 2 Architect, 3 Weaver, 4 Rosary");
        weapon=WeaponKeys.Choose(WeaponKeys.Toggle,false,remembered.Value);
        BindSteady();
        patches=new Harmony(Id);
        try {
            patches.PatchAll(typeof(Plugin));
            patches.PatchAll(typeof(BraceActions));
            if(patches.GetPatchedMethods().Count()!=20+BraceActions.Names.Length)throw new InvalidOperationException("Incomplete attack hooks");
            live=this;
            Logger.LogInfo("SilkPoint 1.1.8 ready | 丝线过载 enabled="+overdriveEnabled.Value+" rebalanced="+rebalancedDamage.Value+" supportScale="+supportScale.Value.ToString("F2")+" | Taunt Toggle / 1 Forge / 2 Architect / 3 Weaver / 4 Rosary | "+Application.version);
        }catch(Exception e){patches.UnpatchSelf();Logger.LogError(e);enabled=false;}
    }
    void OnDisable(){EndOverdrive("disable");ResetGun();}
    void OnDestroy(){
        if(live!=this)return;
        live=null;
        EndOverdrive("destroy");
        SoftIcon.Clear();ElementFx.Release();ForgeDrop.Release();
        patches?.UnpatchSelf();
        ResetGun();
    }
    void ReleaseVisual(){
        kick.Stop();
        gun?.Dispose();
        gun=null;
        owner=null;
    }
    void ResetGun(){
        DropBell("needle");
        ResetArsenal();
        selected=held=wasAttacking=false; ReleaseVisual();
        ReleaseSupports();
        hud?.Dispose();hud=null;
        lastSprint=null;
    }
    void Fail(Exception e){
        EndOverdrive("fault");
        ResetGun();
        Logger.LogError("Returned to needle: "+e);
    }
    // Input ownership survives the interval between disposing and rebuilding the visual.
    static bool GunMode=>live && live.isActiveAndEnabled && live.selected;
    static bool Active(HeroController h)=>GunMode && live.owner==h && live.gun!=null && live.gun.Valid;
    [HarmonyPostfix,HarmonyPatch(typeof(HeroController),"CanNailArt")]
    static void BlockArt(ref bool __result){
        if(GunMode)__result=false;
    }
    [HarmonyPostfix,HarmonyPatch(typeof(HeroController),"CanNailCharge")]
    static void BlockCharge(HeroController __instance,ref bool __result){
        if(GunMode)__result=false;
    }
    // Consume only attacks accepted by the game's own press/queue logic.
    [HarmonyPrefix,HarmonyPatch(typeof(HeroController),"DoAttack")]
    static bool Attack(HeroController __instance,ref bool ___attackQueuing){
        if(!GunMode)return true;
        try{
            ___attackQueuing=false;
            live.held=true;
            if(Active(__instance) && live.scene==SceneManager.GetActiveScene().handle)live.TryFire();
        }catch(Exception e){live.Fail(e);}
        return false;
    }
    // Direct melee entry and sprint input can run independently of DoAttack.
    [HarmonyPrefix,HarmonyPatch(typeof(HeroController),"Attack")]
    static bool DirectAttack(HeroController __instance){
        if(!GunMode || __instance!=HeroController.UnsafeInstance)return true;
        live.Logger.LogDebug($"meleeBlocked direct t={Time.time:F3} sprint={__instance.cState.isSprinting}");
        if(Active(__instance))live.held=true;
        return false;
    }
    [HarmonyPrefix,HarmonyPatch(typeof(ListenForAttack),"OnUpdate")]
    static bool SprintPress(ListenForAttack __instance)=>AllowListener(__instance);
    [HarmonyPrefix,HarmonyPatch(typeof(ListenForAttackV2),"OnUpdate")]
    static bool SprintPressV2(ListenForAttackV2 __instance)=>AllowListener(__instance);
    // Ground Sprint L/R and Turn Anim read the buffered action directly,
    // without ListenForAttack or HeroController.DoAttack.
    [HarmonyPrefix,HarmonyPatch(typeof(GetWasButtonPressedQueued),"DoAction")]
    static bool SprintQueued(GetWasButtonPressedQueued __instance){
        if(!GunMode || !(__instance.Button?.Value is GlobalEnums.HeroActionButton button) ||
            button!=GlobalEnums.HeroActionButton.ATTACK)return true;
        var h=HeroController.UnsafeInstance;
        if(!h || !h.sprintFSM || __instance.Fsm!=h.sprintFSM.Fsm)return true;
        if(h.IsPaused() || !__instance.IsActive.Value)return false;
        var input=InputHandler.Instance;
        if(input && input.GetWasButtonPressedQueued(button,true) && Active(h) &&
            Application.isFocused && Time.timeScale>0 && !h.cState.transitioning){
            live.held=true;
            live.Logger.LogDebug($"meleeBlocked queued t={Time.time:F3} sprint={h.sprintFSM.ActiveStateName} weapon={live.weapon}");
            try{live.TryFire();}catch(Exception e){live.Fail(e);}
        }
        __instance.StoreWasPressed.Value=false;
        __instance.Fsm.Event(__instance.NotPressedEvent);
        return false;
    }
    static bool AllowListener(HutongGames.PlayMaker.FsmStateAction action){
        if(!GunMode)return true;
        var h=HeroController.UnsafeInstance;
        if(!h || !h.sprintFSM || action.Fsm!=h.sprintFSM.Fsm)return true;
        var input=InputHandler.Instance;
        if(!input || input.inputActions?.Attack==null || !Application.isFocused || Time.timeScale<=0)return true;
        var key=input.inputActions.Attack;
        if(!key.IsPressed && !key.WasPressed && !key.WasReleased)return true;
        if(key.WasPressed && Active(h) && !h.cState.transitioning && !h.cState.isPaused){
            live.held=true;
            live.Logger.LogDebug($"meleeBlocked sprint t={Time.time:F3} state={h.sprintFSM.ActiveStateName} action={action.GetType().Name}");
        }
        return false;
    }
    static bool Free(HeroController h){
        var s=h.cState;
        return s!=null && !s.transitioning && !s.dead && !s.isCaptured && !s.isInCutsceneMovement &&
            !s.isToolThrowing && !s.isBinding && !s.casting && !s.isUsingSilkSkill && !s.focusing &&
            !s.recoiling && !s.mantling && !s.isHarpoonDashing && !s.dashing &&
            !s.nailCharging && h.CanInput() && !h.IsInputBlocked();
    }
    [HarmonyPrefix,HarmonyPatch(typeof(HeroController),"FixedUpdate")]
    static void BeginRebound(HeroController __instance){
        if(!live || !live.kick.Queued || !__instance || __instance.cState==null)return;
        try{
            var record=live.kick.BeginBounce(__instance,Active(__instance) && Free(__instance) && !__instance.cState.recoilFrozen);
            if(record!=null)live.Logger.LogDebug(record);
        }catch(Exception e){live.Fail(e);}
    }
    [HarmonyPostfix,HarmonyPatch(typeof(HeroController),"FixedUpdate")]
    static void PhysicsStep(HeroController __instance){
        if(!live || !__instance || __instance.cState==null)return;
        try{
            bool active=Active(__instance) && Free(__instance) && !__instance.cState.recoilFrozen;
            var sample=live.kick.Sample(__instance,active);
            if(sample!=null)live.Logger.LogDebug(sample);
            var msg=live.kick.Tick(__instance,active);
            if(msg!=null)live.Logger.LogDebug(msg);
        }catch(Exception e){live.Fail(e);}
    }
    struct DamageState {
        public bool Changed;
        public int Base;
        public float Mult;
        public NailElements Element;
        public NailImbuementConfig Imbue;
    }
    // Change the fields only while the game builds this direct hit. It keeps
    // its own tool, poison, damage tags and target-specific scaling.
    [HarmonyPrefix,HarmonyPatch(typeof(DamageEnemies),"DoDamage",new Type[]{typeof(GameObject),typeof(bool)})]
    static void Tune(DamageEnemies __instance,out DamageState __state){
        __state=default;
        if(!live || !live.isActiveAndEnabled)return;
        var s=GunShot.Find(__instance.gameObject);
        if(!s || s.Damager!=__instance)return;
        int level=s.Owner.playerData.ToolKitUpgrades;
        float bonus=__instance.RepresentingTool?level*GlobalSettings.Gameplay.ToolKitDamageIncrease:0;
        float fire=s.Fire?s.Fire.NailDamageMultiplier:1f;
        __state=new DamageState{Changed=true,Base=__instance.damageDealt,Mult=__instance.DamageMultiplier,
            Element=__instance.NailElement,Imbue=__instance.NailImbuement};
        __instance.damageDealt=GunBalance.Base(s.Weapon,level);
        // DamageStack sums (multiplier - 1) terms. Cancel just the cannon's
        // automatic kit term, since that weapon's table already contains it.
        __instance.DamageMultiplier=__state.Mult+GunBalance.Adjustment(s.Weapon,bonus,fire,live.rebalancedDamage.Value);
        if(s.Fire){
            __instance.NailElement=s.Element;
            __instance.NailImbuement=s.Fire;
        }
    }
    [HarmonyFinalizer,HarmonyPatch(typeof(DamageEnemies),"DoDamage",new Type[]{typeof(GameObject),typeof(bool)})]
    static void Restore(DamageEnemies __instance,DamageState __state){
        if(!__state.Changed || !__instance)return;
        __instance.damageDealt=__state.Base;
        __instance.DamageMultiplier=__state.Mult;
        __instance.NailElement=__state.Element;
        __instance.NailImbuement=__state.Imbue;
    }

    int halfPart;
    HeroController silkOwner;
    // Match the game's two explicit exclusions. Serialized encounters like
    // Phantom use valid values (1) not named in the current EnemyTypes enum.
    internal static bool CombatTarget(HealthManager target)=>
        target.EnemyType!=HealthManager.EnemyTypes.Shade &&
        target.EnemyType!=HealthManager.EnemyTypes.Armoured;
    int Reward(GunShot shot,HealthManager target,HitInstance hit){
        var hero=shot.Owner;
        if(shot.Support)return 0;
        if(!hero || hero!=HeroController.UnsafeInstance || hero.cState.dead || hero.cState.transitioning ||
            hit.DamageDealt<=0 || target.DoNotGiveSilk ||
            !CombatTarget(target))return 0;
        int amount=shot.Credit.Claim(shot.Weapon,target.GetInstanceID(),hit.IsFirstHit);
        if(shot.Volley!=null)amount=shot.Volley.Limit(amount);
        if(amount==0)return 0;
        var pd=hero.playerData;
        if(silkOwner!=hero){silkOwner=hero;halfPart=0;}
        if(pd.silk>=pd.CurrentSilkMax){halfPart=0;return 0;}
        halfPart+=amount;
        // AddSilkParts resets to zero when it reaches 3. Add one at a time
        // to preserve the remainder on a 2/3 or full-silk hit.
        while(halfPart>=2){
            halfPart-=2;
            hero.AddSilkParts(1);
            if(pd.silk>=pd.CurrentSilkMax){halfPart=0;break;}
        }
        return amount;
    }
    // Fire Nail uses delayed extra hits. DamageTag.OnHit only sees tag-based effects.
    [HarmonyPostfix,HarmonyPatch(typeof(HealthManager),"DoLagHits")]
    static void TraceLag(HealthManager __instance,LagHitOptions __0,HitInstance __1){
        if(!GunMode || __0==null || __0.DamageType!=LagHitDamageType.Flintstone)return;
        var s=GunShot.Find(__1.Source);
        if(s)live.Logger.LogDebug($"fireRequest #{s.Number} t={Time.time:F3} weapon={s.Label} target={__instance.name} id={__instance.GetInstanceID()} count={__0.HitCount} interval={__0.HitDelay} poison={__1.PoisonDamageTicks}");
    }
    [HarmonyPrefix,HarmonyPatch(typeof(HealthManager),"ApplyExtraDamage",new Type[]{typeof(HitInstance)})]
    static void BeforeExtra(int ___hp,out int __state){__state=___hp;}
    [HarmonyPostfix,HarmonyPatch(typeof(HealthManager),"ApplyExtraDamage",new Type[]{typeof(HitInstance)})]
    static void AfterExtra(HealthManager __instance,HitInstance __0,int ___hp,int __state){
        if(!GunMode || __state<=0 || (__0.NailElement!=NailElements.Fire && __0.NailElement!=NailElements.FireSalt))return;
        // A pooled source may already have been rearmed. Never credit its current shot.
        live.Logger.LogDebug($"fireExtra t={Time.time:F3} target={__instance.name} id={__instance.GetInstanceID()} source={(__0.Source?__0.Source.name:"expired")} element={__0.NailElement} raw={__0.DamageDealt} hpDelta={__state-___hp}");
    }
    [HarmonyPrefix,HarmonyPatch(typeof(DamageTag),"OnHit")]
    static void BeforeTick(ITagDamageTakerOwner __0,out int __state){
        __state=GunMode && __0 is HealthManager t && t?t.hp:0;
    }
    [HarmonyPostfix,HarmonyPatch(typeof(DamageTag),"OnHit")]
    static void AfterTick(DamageTag __instance,ITagDamageTakerOwner __0,int __state){
        if(__state<=0 || !GunMode || !(__0 is HealthManager t) || !t)return;
        live.Logger.LogDebug($"statusTick t={Time.time:F3} tag={__instance.name} element={__instance.NailElement} target={t.name} id={t.GetInstanceID()} hpDelta={__state-t.hp}");
    }
    [HarmonyPrefix,HarmonyPatch(typeof(HealthManager),"TakeDamage")]
    static void BeforeDamage(HealthManager __instance,ref HitInstance __0,int ___hp,out int __state){
        __state=___hp;
        if(!live || !live.isActiveAndEnabled)return;
        var s=GunShot.Find(__0.Source);
        if(!s || __0.AttackType!=s.Damager.attackType)return;
        // Only our Architect rounds bypass the native rapid-hit divisor.
        // Scale the rounded direct hit only. Do not multiply status ticks or silk.
        if(s.Weapon==3 && s.Power>1)__0.DamageDealt=WeaverCharge.Damage(__0.DamageDealt,s.Power);
        if(s.Weapon==2){
            __0.SpecialType &= ~SpecialTypes.RapidBullet;
            __0.DamageDealt=GunBalance.Pellet(__0.DamageDealt);
        }
        if(s.Support)__0.DamageDealt=OverdriveCycle.Damage(__0.DamageDealt,live.rebalancedDamage.Value);
        if(__0.IsFirstHit && __0.PoisonDamageTicks<=0 && GlobalSettings.Gameplay.PoisonPouchTool.Status.IsEquipped)
            __0.PoisonDamageTicks=Math.Max(1,s.Damager.PoisonDamageTicks);
    }
    [HarmonyPostfix,HarmonyPatch(typeof(HealthManager),"TakeDamage")]
    static void AfterDamage(HealthManager __instance,HitInstance __0,int ___hp,int __state){
        if(!live || !live.isActiveAndEnabled || __state<=0 || ___hp>=__state)return;
        try{
            var s=GunShot.Find(__0.Source);
            if(!s || s.Damager.attackType!=__0.AttackType)return;
            s.OnDirectHit();
            int gain=live.Reward(s,__instance,__0);
            if(s.Weapon==2 && s.Volley!=null && !s.Support && __0.IsFirstHit && __0.DamageDealt>0 && CombatTarget(__instance))
                live.ArchitectHit(s);
            var pd=s.Owner.playerData;
            live.Logger.LogDebug($"gunHit #{s.Number} weapon={s.Label} target={__instance.name} raw={__0.DamageDealt} power={s.Power} multiplier={__0.Multiplier:F3} hpDelta={__state-___hp} poison={__0.PoisonDamageTicks} fire={__0.NailElement} credit={gain}/6 overdrive={s.Overloaded} support={s.Support} silk={pd.silk}+{pd.silkParts}/3 half={live.halfPart} ribbonAfterHit={s.RibbonVisible} t={Time.time:F3} id={__instance.GetInstanceID()} tracking={s.Tracking} turn={s.Turned:F1} type={(int)__instance.EnemyType} noSilk={__instance.DoNotGiveSilk} first={__0.IsFirstHit}");
            if(!s.Support && live.selected && live.kick.Hit(s))live.Logger.LogDebug("down hit confirmed damage="+(__state-___hp));
        }catch(Exception e){live.Fail(e);}
    }

    // HitResponded runs only after the native responder accepted a hit.
    // Props have no HP delta. Never reward silk or convert a projectile into a nail attack.
    internal static void ObjectHit(GunShot s,DamageEnemies.HitResponse hit){
        if(!Active(s.Owner) || hit.HealthManager || !hit.Hit.IsFirstHit)return;
        var responder=hit.Responder as Component;
        if(!responder || !hit.Target)return;
        var go=responder.gameObject;
        // Shellwood Bounce Bloom has NonBouncer to suppress the ordinary nail response.
        // Its accepted BouncePod hit takes precedence. Do not replay its native effects.
        var block=go.GetComponent<NonBouncer>() ?? hit.Target.GetComponent<NonBouncer>();
        bool dedicated=responder is BouncePod || responder is BounceBalloon;
        bool blocked=block && block.active;
        bool spikeTink=false;
        if(responder is TinkEffect){
            var hazard=go.GetComponentInParent<DamageHero>() ?? hit.Target.GetComponentInParent<DamageHero>();
            bool spikes=(hazard && hazard.hazardType==GlobalEnums.HazardType.SPIKES) ||
                go.name=="Spike Collider" || go.GetComponentInParent<BasicSpikes>();
            spikeTink=Ballistics.SpikeTink(go.layer,block!=null,spikes);
        }
        bool generic=!dedicated && !blocked && (spikeTink || responder is BasicSpikes || responder is SpikeSlashReaction ||
            go.GetComponent<BounceShroom>() || go.GetComponent<BigBouncer>() ||
            go.CompareTag("Recoiler") || hit.Target.CompareTag("Recoiler"));
        bool allowed=Ballistics.AllowObject(dedicated,blocked,generic);
        bool bounced=allowed && live.kick.Hit(s,true);
        live.Logger.LogDebug($"downObject #{s.Number} group={s.Group} weapon={s.Label} target={go.name} type={responder.GetType().Name} dedicated={dedicated} nonBouncer={blocked} layer={go.layer} spikeTink={spikeTink} allowed={allowed} bounce={bounced} age={Time.time-s.FiredAt:F3} grounded={s.Owner.cState.onGround}");
    }
    void TryFire(){
        if((weapon!=4 && !cycle.Due(Time.time)) || !Free(owner) || !owner.CanAttack() || Time.timeScale<=0 || !Application.isFocused)return;
        SyncOverdrive(owner);
        bool boosted=Overloaded(owner);
        if(weapon==4 && magazine.Count==0 && !boosted)return;
        if(owner.cState.isPaused)return;
        if((!held && !gun.Charging) || !gun.StartOrReady(boosted && weapon==3))return;
        var aim=gun.Aim();
        int group=shots+1;
        int count=weapon==2?FireCycle.Pellets:1;
        int side=gun.Side;
        bool down=aim.y<0 && !owner.cState.onGround;
        var volley=weapon==2?new VolleyCredit(aim.x,aim.y,scene):null;
        int kit=owner.playerData.ToolKitUpgrades;
        for(int round=0;round<count;round++){
            float spread=weapon==4?UnityEngine.Random.Range(-2f,2f):weapon==2?FireCycle.Spread(round,aim.x,aim.y,side):0;
            var result=gun.Shoot(owner,aim,spread,out var shot,round==0);
            if(round==0){
                if(gun.RapidWeaver)kick.Stop();
                else kick.Fire(owner,aim,group,IsSteady(),weapon==2);
                if(weapon!=4)cycle.Fired(Time.time,weapon,boosted);
                else if(!boosted){
                    magazine.Spend();
                    if(magazine.Count==0)gun.ReleaseTrigger();
                }
            }
            if(boosted && round==0){
                overdrive.PrimaryFired(weapon);
                primaryFrame=Time.frameCount;
                primaryAim=aim;
            }
            shots++;
            var mark=shot.GetComponent<GunShot>()??shot.gameObject.AddComponent<GunShot>();
            mark.Arm(shots,weapon,gun.Label,owner,group,down,aim.x==0,gun.Power,boosted,false,aim.y);
            mark.Volley=volley;
            int panel=GunBalance.Panel(weapon,kit,kit*GlobalSettings.Gameplay.ToolKitDamageIncrease,rebalancedDamage.Value)*mark.Power;
            Logger.LogDebug($"shot #{shots} t={Time.time:F3} ground={owner.cState.onGround} {result} weapon={gun.Label} kit={kit} panel={panel} tagged={mark.Damager!=null} nativeElement={mark.NativeElement} pouch={mark.Pouch} fire={mark.Element} trail={mark.Trail} group={group} round={round+1} spread={spread} ammo={magazine.Count} overdrive={boosted}");
        }
    }
    void Update(){
        try{
            int key=Input.GetKeyDown(KeyCode.Alpha1)?1:Input.GetKeyDown(KeyCode.Alpha2)?2:
                Input.GetKeyDown(KeyCode.Alpha3)?3:Input.GetKeyDown(KeyCode.Alpha4)?4:0;
            // Observe the bound action without consuming it or calling the native taunt FSM.
            var controls=InputHandler.Instance;
            if(key==0 && controls && controls.inputActions?.Taunt?.WasPressed==true){
                var actor=HeroController.UnsafeInstance;
                if(actor && actor.isActiveAndEnabled && actor.cState!=null && Application.isFocused && Time.timeScale>0){
                    var state=actor.cState;
                    if(!state.dead && !state.isPaused && !state.transitioning && !state.isCaptured && !state.isInCutsceneMovement){
                        key=WeaponKeys.Toggle;
                        Logger.LogDebug($"tauntToggle ground={state.onGround} from={(selected?weapon:0)} to={(selected?0:weapon)}");
                    }
                }
            }
            int mode=WeaponKeys.Choose(key,selected,weapon);
            if(key!=0 && mode==0){
                ResetGun();
                Logger.LogDebug($"{key} Needle | last={weapon} shots={shots}");
                return;
            }
            if(halfPart!=0 && (!silkOwner || silkOwner.cState.dead || silkOwner.playerData.silk>=silkOwner.playerData.CurrentSilkMax))halfPart=0;
            if(!selected && key==0)return;
            if(selected && held){
                var keys=InputHandler.Instance;
                if(!Application.isFocused || (keys && keys.inputActions?.Attack?.IsPressed==false))held=false;
            }
            var h=HeroController.UnsafeInstance;
            if(!h || h.cState==null){if(gun!=null)ReleaseVisual();return;}
            if(h.cState.dead){halfPart=0;ResetGun();return;}
            if(!h.isActiveAndEnabled){gun?.CancelCharge();return;}
            int room=SceneManager.GetActiveScene().handle;
            if(key!=0){
                if(key!=WeaponKeys.Toggle && (!Free(h) || h.cState.attacking || Time.timeScale<=0))return;
                if(mode!=3)DropBell("switch");
                weapon=mode;
                selected=true;
            }
            if(key!=0 || h!=owner || scene!=room || gun==null || !gun.Valid){
                if(scene!=room || weapon!=2)ResetArsenal();
                ReleaseVisual();
                owner=h;
                scene=room;
                if(!Free(h))return;
                var input=InputHandler.Instance;
                held=held && input && input.inputActions?.Attack?.IsPressed==true && Application.isFocused;
                gun=new SilkGun(h,weapon);
                if(remembered.Value!=weapon)remembered.Value=weapon;
                hud??=new GunHud(Logger);
                hud.SetIcon(gun.ModeIcon,gun.NativeIcon);
                if(h.sprintFSM){
                    var listeners=h.sprintFSM.FsmStates.Where(s=>s.Actions.Any(a=>a is ListenForAttack || a is ListenForAttackV2)).Select(s=>s.Name);
                    Logger.LogDebug("sprintListeners "+string.Join(", ",listeners));
                }
                Logger.LogDebug($"gunReady room={room} held={held} charging={h.cState.nailCharging} t={Time.time:F3}");

                Logger.LogDebug($"{weapon} {gun.Label} | "+SceneManager.GetActiveScene().name+" "+gun.Description);
            }
        }catch(Exception e){Fail(e);}
    }
    void LateUpdate(){
        bool cannonMode=selected && weapon==4;
        var hero=HeroController.UnsafeInstance;
        SyncOverdrive(hero);
        if(magazine.Count<RosaryMagazine.Capacity && hero && hero.isActiveAndEnabled && hero.cState!=null &&
            !hero.cState.isPaused && !hero.cState.dead && !hero.cState.transitioning && Application.isFocused)
            magazine.Tick(Time.deltaTime,cannonMode && (held || gun?.Charging==true || gun?.Spraying==true));
        if(!selected)return;
        if(weapon==2)UpdateArsenal();
        hud?.Draw(cannonMode?magazine.Fill:weapon==2?ArsenalFill():(gun?.RingFill??1f),cannonMode);
        if(gun==null){ReleaseSupports();return;}
        try{
            if(!owner || !gun.Valid){ReleaseSupports();ReleaseVisual();return;}
            if(scene!=SceneManager.GetActiveScene().handle){ReleaseSupports();ReleaseVisual();return;}
            if(!owner.isActiveAndEnabled){ReleaseSupports();gun.CancelCharge();gun.Draw(false);return;}
            string sample=gun.Sample();
            if(sample!=null)Logger.LogDebug(sample);
            var wallReport=gun.WallReport(held);
            if(wallReport!=null)Logger.LogDebug(wallReport);
            var input=InputHandler.Instance;
            if(!input || input.inputActions?.Attack?.IsPressed!=true || !Application.isFocused || Time.timeScale<=0)held=false;
            else if(weapon==2 && !owner.cState.isPaused && Free(owner))held=true;
            int trigger=weapon==2?((input && input.inputActions?.Attack?.IsPressed==true?1:0)|(held?2:0)):0;
            if(trigger!=architectTrigger){
                architectTrigger=trigger;
                if(weapon==2)Logger.LogDebug($"architectTrigger t={Time.time:F3} pressed={(trigger&1)!=0} held={held} due={cycle.Due(Time.time)}");
            }
            if(gun.WeaverBraced)owner.ResetInputQueues();
            if(!held)gun.ReleaseTrigger();
            if((gun.Charging || gun.Spraying || gun.WeaverBraced) && (!Free(owner) || !owner.CanAttack() || !Application.isFocused || Time.timeScale<=0 || owner.cState.isPaused)){
                gun.CancelCharge();
            }
            if(held || gun.Charging)TryFire();
            if(!Overloaded(owner) && gun.RapidWeaver)gun.EndRapid();
            var state=owner.cState;
            string sprint=owner.sprintFSM?owner.sprintFSM.ActiveStateName:"";
            if((state.attacking && !wasAttacking) || (sprint!=lastSprint && (sprint.IndexOf("Attack",StringComparison.OrdinalIgnoreCase)>=0 || sprint.IndexOf("Slash",StringComparison.OrdinalIgnoreCase)>=0)))
                Logger.LogDebug($"meleeState t={Time.time:F3} attacking={state.attacking} sprint={sprint} held={held}");
            lastSprint=sprint;
            wasAttacking=state.attacking;
            bool show=!state.dead && !state.transitioning && !state.isCaptured && !state.isInCutsceneMovement &&
                !state.isToolThrowing && !state.casting && !state.isBinding && !state.isUsingSilkSkill &&
                !state.focusing && !state.recoiling && !state.isHarpoonDashing && !state.mantling &&
                !state.attacking && (owner.CanInput() || state.isPaused || state.dashing);
            gun.Draw(show);
            if(Overloaded(owner))UpdateSupports(show);
            var pose=gun.PoseReport();
            if(pose!=null)Logger.LogDebug(pose);
        }catch(Exception e){Fail(e);}
    }
}

internal sealed partial class SilkGun : IDisposable
{
    readonly GameObject prefab, visual;
    readonly HeroController hero;
    readonly tk2dBaseSprite actor;
    readonly SpriteRenderer renderer;
    readonly AudioSource sound;
    readonly MeshRenderer main;
    readonly float scale;
    bool starting;
    float nextWallReport;
    int lastObservedSide;

    string frameName=>actor.CurrentSprite?.name??"";
    float firedAt=-10f;
    Rigidbody2D sample;
    Vector2 start;
    int sampleCount;

    readonly RosaryCannon cannon;
    public bool Spraying=>cannon?.Cycle.Running==true;
    public int Power=>beam?.Power??1;
    public float RingFill=>beam?.RingFill??1f;
    public void ReleaseTrigger(){exitSide=0;cannon?.Release();beam?.Release();}
    bool firedOnWall;
    bool NativeSide(Vector2 dir)=>Ballistics.NativePose(dir.x,dir.y,OnWall,!Charging && firedOnWall);
    bool CannonSide(Vector2 dir)=>cannon?.Native==true && NativeSide(dir);
    readonly WeaverBeam beam;
    readonly WeaverPose pose;
    // Hold the native aiming frame and restart only the weapon track.
    public bool RapidWeaver{get;private set;}
    public bool WeaverBraced=>beam?.Braced==true;
    public void EndRapid(){
        beam?.Cancel();
        RapidWeaver=false;
        firedAt=-10f;
        beam?.HideGlow();
        pose?.Hide();
    }
    bool Horizontal(Vector2 dir)=>pose!=null && NativeSide(dir);
    public bool Charging=>beam?.Charging==true || cannon?.Cycle.Charging==true;
    public bool StartOrReady(bool rapid){
        if(cannon!=null)return cannon.Ready();
        if(beam==null)return true;
        if(beam.Braced && beam.RapidHeld!=rapid)beam.Cancel();
        RapidWeaver=rapid;
        if(!beam.Braced)beam.Begin(rapid);
        return rapid || beam.Ready;
    }
    public void CancelCharge(){
        if(RapidWeaver)EndRapid();
        else beam?.Cancel();
        cannon?.Cancel();
    }
    public bool IsBeam(GameObject source)=>beam!=null && beam.Owns(source);
    public bool Valid=>visual && (beam!=null?beam.Valid:prefab!=null) && actor && renderer && renderer.sprite;
    public string Description=>$"icon={renderer.sprite.name} barrel={(muzzle-socket).magnitude*scale:F3} frame={frameName} anchors={Anchors.Count} audio={sound.clip?.name} {beam?.Details} {pose?.Details} {cannon?.Details}";
    readonly Sprite modeIcon;
    readonly Vector2 socket,muzzle;
    public readonly string Label;
    readonly bool architect,rosary;
    static Sprite InventoryIcon(HeroController h,string label,out Sprite modeIcon){
        string toolName="WebShot "+label;
        var antic=h.toolsFSM.FsmStates.First(s=>s.Name=="WebShot Antic "+label[0]);
        var tool=antic.Actions.OfType<SetPoisonTintReadFromTool>().Select(a=>a.Tool?.Value).OfType<ToolItem>().FirstOrDefault();
        if(!tool || ((UnityEngine.Object)tool).name!=toolName)
            tool=Resources.FindObjectsOfTypeAll<ToolItem>().First(t=>((UnityEngine.Object)t).name==toolName);
        modeIcon=tool.HudSpriteBase;
        var icon=tool.InventorySpriteBase;
        return icon?icon:tool.HudSpriteBase;
    }
    public Sprite ModeIcon=>modeIcon?modeIcon:renderer.sprite;
    public bool NativeIcon=>modeIcon!=null;
    public SilkGun(HeroController h,int weapon,bool support=false){
        architect=weapon==2;
        bool weaver=weapon==3;
        rosary=weapon==4;
        Label=rosary?"Rosary":weaver?"Weaver":architect?"Architect":"Forge";

        hero=h;
        motion=h.GetComponent<Rigidbody2D>();
        actor=h.GetComponent<tk2dBaseSprite>();
        main=h.GetComponent<MeshRenderer>();
        var icon=rosary?RosaryCannon.Icon(h,out modeIcon):InventoryIcon(h,Label,out modeIcon);
        if(!icon || !actor || !main)throw new InvalidOperationException("Missing gun inventory sprite or hero renderer");

        var actions=h.toolsFSM.FsmStates.First(s=>s.Name==(rosary?"Shoot":weaver?"WebShot W Fire":architect?"WebShot A Fire":"WebShot F Fire")).Actions;
        if(!weaver){
            prefab=rosary?actions.OfType<SpawnProjectileV2>().Select(a=>a.Prefab.Value).First(o=>o && o.name=="Geo Small Projectile")
                :actions.OfType<SpawnObjectFromGlobalPool>().Select(a=>a.gameObject.Value).First(o=>o && o.name==(architect?"WebShot Bullet A":"WebShot Bullet"));
            if(!prefab.GetComponent<Rigidbody2D>())throw new InvalidOperationException("Missing bullet body");
        }
        var audio=rosary?actions.OfType<AudioPlaySimple>().FirstOrDefault()?.oneShotClip?.Value as AudioClip
            :actions.OfType<PlayAudioEvent>().FirstOrDefault()?.audioClip?.Value as AudioClip;
        visual=new GameObject((support?"SilkPoint Support ":"SilkPoint ")+Label){layer=h.gameObject.layer};
        try{
            visual.transform.SetParent(h.transform,false);
            renderer=visual.AddComponent<SpriteRenderer>();
            if(weaver || rosary){
                renderer.sprite=icon;
                Vector2 Point(float x,float y)=>(new Vector2(icon.rect.width*x,icon.rect.height*y)-icon.pivot)/icon.pixelsPerUnit;
                socket=rosary?Point(.71f,.69f):Point(.68f,.665f);
                muzzle=rosary?Point(.16f,.16f):Point(.06f,.13f);
            }else{
                var display=support?(architect?SoftIcon.ArchitectSupport:SoftIcon.ForgeSupport)
                    :(architect?SoftIcon.Architect:SoftIcon.Forge);
                renderer.sprite=display.Get(icon);
                socket=display.Socket;
                muzzle=display.Muzzle;
            }
            if(weaver && !support){
                try{pose=new WeaverPose(h,main);}
                catch(Exception e){Debug.LogWarning("SilkPoint native pose unavailable "+e);}
            }
            renderer.sortingLayerID=main.sortingLayerID;
            renderer.sortingOrder=main.sortingOrder+2;
            scale=icon.pixelsPerUnit*(.45f/64f)*(122f/icon.rect.width);
            sound=visual.AddComponent<AudioSource>();
            sound.playOnAwake=false;
            sound.clip=audio;
            if(rosary && !support)cannon=new RosaryCannon(h,sound);
            var source=h.GetComponent<AudioSource>();
            if(source)sound.outputAudioMixerGroup=source.outputAudioMixerGroup;
            if(weaver){
                var cue=h.toolsFSM.FsmStates.First(s=>s.Name=="WebShot Antic W").Actions.OfType<PlayAudioEvent>().FirstOrDefault()?.audioClip?.Value as AudioClip;
                beam=new WeaverBeam(h,sound,cue);
            }
            renderer.enabled=false;
        }catch{Dispose();throw;}
    }
    public void Dispose(){


        cannon?.Dispose();
        pose?.Dispose();
        beam?.Dispose();
        if(visual){visual.SetActive(false);UnityEngine.Object.Destroy(visual);}
    }
    public bool OnWall=>hero.cState.wallSliding || hero.cState.wallClinging;
    public int Side=>OnWall?WallSide:0;
    int WallSide=>hero.touchingWallL!=hero.touchingWallR ? (hero.touchingWallL?-1:1) : (hero.cState.facingRight?1:-1);
    // One grip in hero-local space. The stock inventory sprite is angled 42 degrees.
    // Translate the grip with the torso, not with the tip of the needle or horns.
    readonly Rigidbody2D motion;
    Vector2 lastShot;

    bool tucked;

    int strideFrame=-1;
    float stride;
    float Step=>stride*stride*(3f-2f*stride);
    void UpdateStride(){
        if(strideFrame==Time.frameCount)return;
        strideFrame=Time.frameCount;
        var input=InputHandler.Instance.inputActions;
        bool walking=input.Left.IsPressed!=input.Right.IsPressed && motion && Mathf.Abs(motion.linearVelocity.x)>.35f;
        if(!hero.cState.onGround || OnWall){stride=1;return;}
        stride=Mathf.MoveTowards(stride,walking?1f:0f,Time.deltaTime/(walking?.11f:.13f));
    }
    Vector2 Grip(float flip,Vector2 local){
        UpdateStride();
        var state=hero.cState;
        var name=frameName;
        const float outward=.16f;
        starting=false;
        if(OnWall){
            if(state.wallClinging || name.StartsWith("Tool_Wall_Cling"))
                return new Vector2(-flip*(.34f+outward),-.59f);
            return new Vector2(-flip*(.29f+outward),-.68f);
        }
        float x=Mathf.Lerp(.19f,.235f,Step),y=Mathf.Lerp(-.205f,-.50f,Step);
        if(state.isSprinting || state.dashing || name.StartsWith("Hornet_sprint")){
            x=.36f;y=-.89f;
        }else if(!state.onGround){
            x=.235f;y=-.52f;
        }
        float reach=.65f;
        if(GripFit.Follows(name) && Anchors.Body(name,out var center,out var forward)){
            y=GripFit.Height(center);
            reach=forward;
        }
        var startPose=GripFit.StartPose(name);
        if(startPose.x>0){
            starting=true;

            y=startPose.y;
            x=startPose.x-outward;
        }
        if(local.y>.1f){
            if(Mathf.Abs(local.x)>.1f){
                float diagonal=GripFit.UpperDiagonal(reach);
                x=startPose.curl ? Mathf.Max(x+.13f,.235f+diagonal) : x+diagonal;
                y-=.055f;
            }else{
                var clearance=Anchors.For(name,local,false,!state.onGround,out _);
                x=Mathf.Max(x+.24f,Mathf.Abs(clearance.x));
            }
        }
        return new Vector2(-flip*(x+outward),y);
    }
    Vector3 PositionGun(Vector2 dir,float recoil,float lift=0){
        var t=visual.transform;
        float sign=hero.transform.lossyScale.x<0?-1:1;
        var local=new Vector2(dir.x*sign,dir.y);
        float flip=local.x>0 || (local.x==0 && OnWall && WallSide*sign<0)?-1f:1f;
        var grip=Grip(flip,local);
        float close=0;
        if(!OnWall && Mathf.Abs(dir.x)>.5f){
            var probe=hero.transform.position+Vector3.up*Mathf.Max(grip.y,-.5f);
            var hit=Physics2D.Raycast(probe,Vector2.right*Mathf.Sign(dir.x),1.25f,1<<8);
            if(hit.collider)close=Mathf.Clamp01((1.24f-hit.distance)/.82f);
        }
        tucked=close>.1f;
        if(tucked)grip.x+=flip*close*.32f;
        float angle=Mathf.Atan2(local.y,local.x)*Mathf.Rad2Deg-(flip>0?180f:0f)-(42f+lift)*flip;
        t.localRotation=Quaternion.Euler(0,0,angle);
        t.localScale=new Vector3(scale*flip,scale,1);
        var shift=t.localRotation*Vector3.Scale(socket,t.localScale);
        var anchor=grip-local*recoil;
        shownGrip=anchor;
        t.localPosition=new Vector3(anchor.x,anchor.y,-.003f)-shift;
        return t.TransformPoint(muzzle);
    }

    public void Draw(bool show){
        beam?.Tick();
        float age=Time.time-firedAt;
        if(!show || !main || !main.enabled || (main.forceRenderingOff && pose?.Visible!=true && cannon?.Visible!=true)){
            renderer.enabled=false;
            cannon?.Hide();
            beam?.HideGlow();
            pose?.Hide();
            return;
        }
        bool pressing=InputHandler.Instance.inputActions.Attack.IsPressed;
        bool trackRapid=RapidWeaver && pressing && age>=.15f && WeaverMotion.ShowRapid(true,age);
        var shotAim=trackRapid?Aim():lastShot;
        if(cannon!=null){
            renderer.enabled=false;
            if(!Charging && !Spraying && age>=.14f){cannon.Hide();return;}
            var aim=Charging?Aim():lastShot;
            if(CannonSide(aim)){cannon.Draw(aim.x);return;}
            cannon.Hide();
        }else if(beam!=null){
            bool horizontal=Horizontal(lastShot);
            bool firing=!Charging && age>=0 && (RapidWeaver?WeaverMotion.ShowRapid(pressing,age):horizontal?age<pose.Duration:age<.15f);
            if(!Charging && !firing){renderer.enabled=false;beam.HideGlow();pose?.Hide();return;}
            Vector2 aim=Charging?Aim():shotAim;
            if(Horizontal(aim)){
                renderer.enabled=false;
                pose.Draw(aim.x,Charging,Charging?beam.Elapsed:age,RapidWeaver);
                var nativeTip=pose.Tip(aim.x);
                if(Charging)beam.AimAt(nativeTip,aim,main.sortingLayerID,main.sortingOrder+3);
                else{
                    if(RapidWeaver)beam.RapidAt(nativeTip,aim,main.sortingLayerID,main.sortingOrder+3,age,pressing);
                    if(age<.095f)beam.Align(nativeTip,aim,null);
                }
                return;
            }
            pose?.Hide();
        }else if(!GripFit.VisibleDuringShot(age,pressing) && !(architect && firedAt>=0 && pressing)){renderer.enabled=false;return;}
        renderer.enabled=true;
        float face=OnWall?-WallSide:hero.cState.facingRight?1:-1;
        var dir=Charging?Aim():(cannon!=null || beam!=null || age<(architect?.145f:.095f) || !pressing?shotAim:Aim());
        if(OnWall && dir.x*WallSide>0)dir.x=-dir.x;
        if(beam==null && cannon==null && !OnWall && age>=.095f && !pressing && dir.x*face<0)dir.x=-dir.x;
        float pulse=GripFit.ShotPulse(age);
        if(cannon!=null){
            PositionGun(dir,Charging?.09f*cannon.Progress:.065f*pulse);
        }else if(beam!=null){
            float pull=RapidWeaver?.085f*pulse:Charging?(.135f*Mathf.SmoothStep(0,1,beam.Progress)+.072f*WeaverMotion.Brace(beam.Elapsed)):.16f*pulse;
            var tip=PositionGun(dir,pull);
            if(Charging)beam.AimAt(tip,dir,main.sortingLayerID,main.sortingOrder+3);
            else{
                if(RapidWeaver)beam.RapidAt(tip,dir,main.sortingLayerID,main.sortingOrder+3,age,pressing);
                if(age<.095f)beam.Align(tip,dir,visual.transform);
            }
        }else PositionGun(dir,.095f*pulse,8f*pulse*(Mathf.Abs(dir.x)<.1f?.35f:1f));
        // Never swap layers partway through a running start.
        if(renderer.sortingLayerID!=main.sortingLayerID)renderer.sortingLayerID=main.sortingLayerID;
        int layer=main.sortingOrder+2;
        if(!OnWall && !starting && (hero.cState.dashing || hero.cState.isSprinting))layer=main.sortingOrder-1;
        if(renderer.sortingOrder!=layer)renderer.sortingOrder=layer;
    }
    Vector2 shownGrip;
    string lastPoseFrame;
    int poseCount,previousPose=-1;
    float nextPose;
    public string PoseReport(){
        if(!renderer.enabled || poseCount>=1200)return null;

        float age=Time.time-firedAt;

        int body=OnWall?4:!hero.cState.onGround?3:stride==0?0:stride==1?2:1;
        int pose=body;
        if(lastPoseFrame==frameName && previousPose==pose && (body!=1 || Time.time<nextPose))return null;
        lastPoseFrame=frameName; previousPose=pose;
        nextPose=Time.time+.04f;
        poseCount++;
        return $"pose t={Time.time:F3} frame={frameName} ground={hero.cState.onGround} step={Step:F2} age={age:F3} grip={shownGrip} front={renderer.sortingOrder>main.sortingOrder} order={renderer.sortingOrder}/{main.sortingOrder} visible={renderer.isVisible}";
    }
    public string Sample(){
        if(!sample || Time.time-firedAt<.065f)return null;
        var b=sample;
        sample=null;
        return $"flight id={b.gameObject.GetInstanceID()} active={b.gameObject.activeInHierarchy} delta={b.position-start} v={b.linearVelocity} damager={b.GetComponentInChildren<DamageEnemies>(true)!=null} gunBounds={renderer.bounds.size}";
    }
    int previousInput,exitSide;
    float leftWallAt=-10f;
    bool guardedExit;
    public string WallReport(bool held){
        int side=OnWall?WallSide:0;
        var keys=InputHandler.Instance.inputActions;
        if(!held || !keys.Attack.IsPressed || hero.cState.onGround || side!=0)exitSide=0;
        else if(lastObservedSide!=0){
            exitSide=lastObservedSide;
            leftWallAt=Time.time;
        }
        int input=(keys.Attack.IsPressed?4:0)+(keys.Left.IsPressed?2:0)+(keys.Right.IsPressed?1:0);
        if(side==lastObservedSide && (side==0 || (previousInput==input && Time.time<nextWallReport)))return null;
        previousInput=input;
        lastObservedSide=side;
        nextWallReport=Time.time+.25f;
        var i=InputHandler.Instance.inputActions;
        return $"wallState t={Time.time:F3} side={side} slide={hero.cState.wallSliding} cling={hero.cState.wallClinging} held={held} attack={i.Attack.IsPressed} x={(i.Right.IsPressed?1:0)-(i.Left.IsPressed?1:0)} y={(i.Up.IsPressed?1:0)-(i.Down.IsPressed?1:0)} ready={hero.CanAttack()} frame={frameName}";
    }
    public Vector2 Aim(){
        var input=InputHandler.Instance.inputActions;
        int x=(input.Right.IsPressed?1:0)-(input.Left.IsPressed?1:0);
        int y=(input.Up.IsPressed?1:0)-(input.Down.IsPressed?1:0);
        guardedExit=false;
        if(OnWall)x=Ballistics.WallX(x,y,WallSide);
        else if(Ballistics.GuardExit(exitSide,x,y,Time.time-leftWallAt,input.Attack.IsPressed,hero.cState.onGround)){
            // Preserve outward fire only while the former wall obstructs the muzzle.
            float reach=cannon!=null?.9f:beam!=null?2f:1.5f;
            if(Physics2D.Raycast(hero.transform.position,Vector2.right*x,reach,1<<8).collider){
                x=-exitSide;
                guardedExit=true;
            }
        }
        var a=Ballistics.Aim(x,y,hero.cState.onGround,hero.cState.facingRight);
        return new Vector2(a.x,a.y);
    }
    public string Shoot(HeroController h,Vector2 dir,float spread,out Transform shot,bool first){
        Vector3 origin=h.transform.position;
        bool attached=OnWall;
        int shotSide=attached?WallSide:0;

        firedOnWall=attached;
        lastShot=dir;
        Vector3 pos=Horizontal(dir)?pose.Tip(dir.x):CannonSide(dir)?cannon.Tip(dir.x):PositionGun(dir,0);
        if(Horizontal(dir) || CannonSide(dir))tucked=false;
        if(first && attached && dir.y<0 && Mathf.Abs(dir.x)<.01f){
            var cancel=AccessTools.Method(typeof(HeroController),"AttackCancelWallSlide");
            cancel?.Invoke(hero,null);

        }

        if(beam!=null){
            pos.z=origin.z;
            var info=beam.Fire(origin,pos,dir,out shot);
            firedAt=Time.time;
            if(sound.clip)sound.PlayOneShot(sound.clip,.65f);
            return $"frame={frameName} tucked={tucked} attached={attached} exitGuard={guardedExit} side={shotSide} aim={dir} nativePose={Horizontal(dir)} rapidHold={RapidWeaver} {info}";
        }
        pos.z=origin.z;
        Vector3 tip=pos;
        var body=LaunchRound(origin,ref pos,dir,spread,out shot,out bool wall);
        var bullet=shot.gameObject;
        if(sampleCount<12 || attached || wall){sample=body;start=pos;sampleCount++;}
        if(first && cannon==null && sound.clip)sound.PlayOneShot(sound.clip,architect?.82f:.65f);
        Vector2 gap=body.position-(Vector2)tip;
        var rc=cannon!=null?$"rcPose={CannonSide(dir)} bead={bullet.name} ":"";
        rc+=$"prefabDamage={bullet.GetComponentInChildren<DamageEnemies>(true)?.GetDamageDealt()} ";
        return $"{rc}frame={frameName} tucked={tucked} attached={attached} exitGuard={guardedExit} side={shotSide} aim={dir} id={bullet.GetInstanceID()} offset={pos-origin} tip={tip-origin} gap={gap.magnitude:F4} v={body.linearVelocity} wall={wall} active={bullet.activeInHierarchy}";
    }
    // Both mounts use the same stock projectile, terrain check and native velocity signal.
    Rigidbody2D LaunchRound(Vector3 origin,ref Vector3 pos,Vector2 dir,float spread,out Transform shot,out bool wall){
        Vector2 trajectory=Quaternion.Euler(0,0,spread)*(Vector3)dir;
        Vector2 path=pos-origin;
        var block=Physics2D.Raycast(origin,path.normalized,path.magnitude+.24f,1<<8);
        wall=block.collider;
        if(wall)pos=origin+(Vector3)path.normalized*Mathf.Max(0,block.distance-.32f);
        var bullet=ObjectPoolExtensions.Spawn(prefab,pos);
        if(!bullet)throw new InvalidOperationException("Bullet pool returned null");
        var body=bullet.GetComponent<Rigidbody2D>();
        if(!body){ObjectPoolExtensions.Recycle(bullet);throw new InvalidOperationException("Spawn missing body");}
        shot=bullet.transform;
        bullet.transform.rotation=Quaternion.Euler(0,0,Mathf.Atan2(trajectory.y,trajectory.x)*Mathf.Rad2Deg);
        if(rosary)bullet.transform.localScale=prefab.transform.localScale;
        body.linearVelocity=trajectory*(rosary?40f:architect?60f:45f);
        if(rosary){
            bullet.GetComponent<IProjectile>()?.VelocityWasSet();
            cannon?.Fired(pos,dir);
        }
        BlackThreadState.HandleDamagerSpawn(hero.gameObject,bullet);
        firedAt=Time.time;
        return body;
    }
}
