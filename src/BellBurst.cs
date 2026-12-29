using HarmonyLib;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

namespace SilkPoint;

public sealed partial class Plugin
{
    [HarmonyPrefix,HarmonyPatch(typeof(HeroController),"TakeDamage")]
    static void BeforeBellDamage(HeroController __instance,out int __state){
        __state=live && live.ownedBell && live.boundHero==__instance && __instance.WillDoBellBindHit()
            ?__instance.playerData.health:-1;
    }
    [HarmonyPostfix,HarmonyPatch(typeof(HeroController),"TakeDamage")]
    static void AfterBellDamage(HeroController __instance,int __state,int __2){
        if(__state<0 || !live || !live.ownedBell)return;
        live.Logger.LogDebug($"weaverBell contact t={Time.time:F3} incoming={__2} hp={__state}->{__instance.playerData.health} state={live.ownedBell.ActiveStateName}");
    }

    // Burst and Burst 2 use the same pooled prefab. Only touch the instance
    // returned to this particular Bell Bind FSM, never the shared asset.
    [HarmonyPostfix,HarmonyPatch(typeof(SpawnObjectFromGlobalPool),"OnEnter")]
    static void OnBellBurst(SpawnObjectFromGlobalPool __instance){
        if(!live || !live.ownedBell || __instance.Fsm!=live.ownedBell.Fsm)return;
        var prefab=__instance.gameObject?.Value;
        var go=__instance.storeObject?.Value;
        if(!go || go==prefab || !go.activeInHierarchy)return;
        if(__instance.State.Name!="Burst" && __instance.State.Name!="Burst 2")return;
        var quiet=go.GetComponent<QuietBellBurst>()??go.AddComponent<QuietBellBurst>();
        quiet.Mute();
        live.Logger.LogDebug($"weaverBell burst t={Time.time:F3} {quiet.Report}");
    }
}

internal sealed class QuietBellBurst : MonoBehaviour
{
    Collider2D hit;
    CameraControlAnimationEvents shake;
    bool hadHit,hadShake,muted;
    public string Report=>$"damager={hit && hit.enabled} shake={shake && shake.IsActive} found={hit!=null}/{shake!=null}";
    public void Mute(){
        if(muted)return;
        muted=true;
        var child=transform.Find("damager");
        hit=child?child.GetComponent<Collider2D>():null;
        shake=GetComponent<CameraControlAnimationEvents>();
        hadHit=hit && hit.enabled;
        hadShake=shake && shake.IsActive;
        if(hit)hit.enabled=false;
        if(shake)shake.IsActive=false;
    }
    void OnDisable(){
        if(!muted)return;
        muted=false;
        if(hit)hit.enabled=hadHit;
        if(shake)shake.IsActive=hadShake;
    }
}
