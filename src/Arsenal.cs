using System.Collections.Generic;
using HutongGames.PlayMaker.Actions;
using UnityEngine;
using HarmonyLib;
using UnityEngine.SceneManagement;

namespace SilkPoint;

public sealed partial class Plugin
{
    readonly ArsenalCycle arsenal=new();
    readonly Queue<(int group,Vector2 aim)> pendingTools=new();
    readonly List<(BonusTool tool,GameObject prefab)> toolPool=new();
    readonly System.Random draw=new();
    float toolFlash;
    int poolScene;
    bool triedPool;

    void ResetArsenal(){
        pendingTools.Clear();
        arsenal.Clear();
        toolFlash=0;
    }
    float ArsenalFill()=>Time.time<toolFlash || Overloaded(owner)?1f:arsenal.Progress/3f;

    void ArchitectHit(GunShot s){
        if(!selected || weapon!=2 || !owner || owner!=s.Owner || s.Volley.Room!=scene ||
           scene!=SceneManager.GetActiveScene().handle || owner.cState.dead || owner.cState.transitioning)return;
        bool boost=s.Overloaded && Overloaded(owner);
        int old=arsenal.Progress;
        bool trigger=arsenal.Hit(s.Volley,boost);
        if(!trigger && old==arsenal.Progress)return;
        Logger.LogDebug($"arsenalHit group={s.Group} boost={boost} step={arsenal.Progress} proc={trigger} t={Time.time:F3}");
        if(!trigger)return;
        toolFlash=Time.time+.17f;
        // Wait until LateUpdate so spawning cannot interfere with the damage callback.
        pendingTools.Enqueue((s.Group,new Vector2(s.Volley.AimX,s.Volley.AimY)));
    }

    // ObjectPool.Spawn activates the object before returning it. Intercept only
    // the matching reward during this synchronous call, never the equipped tool.
    [System.ThreadStatic] static string bonusRoot;
    [HarmonyPrefix,HarmonyPatch(typeof(ToolUsageCounter),"OnEnable")]
    static bool KeepToolStock(ToolUsageCounter __instance){
        if(bonusRoot==null || !BonusTool.Matches(bonusRoot,__instance.gameObject.name))return true;
        TraceLock("arsenalSkipUsage "+bonusRoot);
        return false;
    }
    [HarmonyPrefix,HarmonyPatch(typeof(ToolItemLimiter),"OnEnable")]
    static bool KeepPlacedTools(ToolItemLimiter __instance){
        if(bonusRoot==null || !BonusTool.Matches(bonusRoot,__instance.gameObject.name))return true;
        TraceLock("arsenalSeparateLimit "+bonusRoot);
        return false;
    }
    void FindTools(){
        triedPool=true;
        poolScene=scene;
        toolPool.Clear();
        var candidates=new Dictionary<string,GameObject>();
        void Read(GameObject o){
            if(o && !o.scene.IsValid() && !o.transform.parent && o.GetComponent<Rigidbody2D>())
                candidates[o.name]=o;
        }
        foreach(var state in owner.toolsFSM.FsmStates){
            foreach(var action in state.Actions){
                if(action is SpawnObjectFromGlobalPool spawn)Read(spawn.gameObject?.Value);
                if(action is SpawnProjectileV2 shot)Read(shot.Prefab?.Value);
                if(action is FlingObjectsFromGlobalPool fling)Read(fling.gameObject?.Value);
            }
        }
        foreach(var tool in BonusTool.All){
            var item=ToolItemManager.GetToolByName(tool.Item);
            if(item)Read(item.Usage.ThrowPrefab);
        }
        foreach(var tool in BonusTool.All){
            if(candidates.ContainsKey(tool.Root))continue;
            foreach(var rb in Resources.FindObjectsOfTypeAll<Rigidbody2D>())if(rb)Read(rb.gameObject);
            break;
        }
        foreach(var tool in BonusTool.All){
            if(!candidates.TryGetValue(tool.Root,out var prefab)){
                Logger.LogWarning($"arsenalMissing tool={tool.Name} reason=missingPrefab root={tool.Root}");
                continue;
            }
            // An unrecognised child counter could charge stock outside our guard.
            bool nested=false;
            foreach(var counter in prefab.GetComponentsInChildren<ToolUsageCounter>(true))
                if(counter.gameObject!=prefab)nested=true;
            if(nested){
                Logger.LogWarning($"arsenalMissing tool={tool.Name} reason=childUsageCounter");
                continue;
            }
            toolPool.Add((tool,prefab));
        }
        Logger.LogDebug($"arsenalPool room={scene} count={toolPool.Count} tools="+string.Join(",",toolPool.ConvertAll(x=>x.tool.Name+"/"+x.prefab.name)));
    }

    readonly List<BonusLifetime> leases=new();
    void TrackBonus(GameObject o,BonusTool tool){
        int limit=tool.Name=="Flier"?4:3;
        leases.RemoveAll(x=>!x || !x.Live);
        int count=0;
        BonusLifetime oldest=null;
        foreach(var entry in leases){
            if(entry.Kind!=tool.Name)continue;
            if(!oldest)oldest=entry;
            count++;
        }
        if(count>=limit && oldest)oldest.Expire();
        var lease=o.GetComponent<BonusLifetime>()??o.AddComponent<BonusLifetime>();
        lease.Begin(tool.Name,scene);
        leases.Add(lease);
    }

    void LaunchBonus(GameObject o,BonusTool tool,Vector2 dir){
        var body=o.GetComponent<Rigidbody2D>();
        float face=Mathf.Abs(dir.x)>.01f?Mathf.Sign(dir.x):owner.cState.facingRight?1:-1;
        var item=ToolItemManager.GetToolByName(tool.Item);
        if(item){
            var usage=item.Usage;
            if(usage.ScaleToHero && usage.ThrowPrefab){
                var scale=o.transform.localScale;
                scale.x=usage.ThrowPrefab.transform.localScale.x*face*(usage.FlipScale?1:-1);
                o.transform.localScale=scale;
            }
            if(usage.SetDamageDirection && o.TryGetComponent<DamageEnemies>(out var hit))
                hit.SetDirection(Mathf.Atan2(dir.y,dir.x)*Mathf.Rad2Deg);
        }
        if(tool.Speed>0){
            body.linearVelocity=dir*tool.Speed;
            o.GetComponent<IProjectile>()?.VelocityWasSet();
        }
        if(tool.Name=="Flier" || tool.Name=="Barb")TrackBonus(o,tool);
        BlackThreadState.HandleDamagerSpawn(owner.gameObject,o);
    }

    void UpdateArsenal(){
        if(!owner || !owner.isActiveAndEnabled || owner.cState.dead || owner.cState.transitioning ||
            scene!=SceneManager.GetActiveScene().handle){ResetArsenal();return;}
        if(owner.cState.isPaused || Time.timeScale<=0 || !Application.isFocused)return;
        try{
            if(!triedPool || poolScene!=scene)FindTools();
            if(pendingTools.Count==0)return;
            var request=pendingTools.Dequeue();
            if(toolPool.Count==0 || toolPool.Exists(x=>!x.prefab))FindTools();
            if(toolPool.Count==0){Logger.LogWarning("arsenal: no supported prefabs");return;}
            var chosen=toolPool[draw.Next(toolPool.Count)];
            var tool=chosen.tool;
            int count=tool.Count;
            var item=ToolItemManager.GetToolByName(tool.Item);
            int before=item?item.SavedData.AmountLeft:-1;
            Vector3 origin=owner.transform.position;
            origin.y-=.12f;
            int launched=0;
            for(int i=0;i<count;i++){
                float offset=(i-(count-1)*.5f)*(count==3?14f:12f);
                Vector2 dir=Quaternion.Euler(0,0,offset)*(Vector3)request.aim.normalized;
                var wall=Physics2D.Raycast(origin,dir,1.1f,1<<8);
                float reach=wall.collider?Mathf.Max(0,wall.distance-.28f):.80f;
                GameObject o;
                string previous=bonusRoot;
                try{
                    bonusRoot=tool.Root;
                    o=ObjectPoolExtensions.Spawn(chosen.prefab,origin+(Vector3)dir*reach);
                }finally{bonusRoot=previous;}
                if(!o)continue;
                LaunchBonus(o,tool,dir);
                launched++;
            }
            Logger.LogDebug($"arsenalFire group={request.group} tool={tool.Name} launched={launched}/{count} stock={before}->{(item?item.SavedData.AmountLeft:-1)} aim={request.aim} t={Time.time:F3}");
        }catch(System.Exception e){
            Logger.LogWarning("arsenal tool skipped: "+e);
        }
    }
}
