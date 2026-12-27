using System;
using System.Linq;
using HarmonyLib;
using HutongGames.PlayMaker.Actions;
using UnityEngine;
using Object=UnityEngine.Object;

namespace SilkPoint;

internal sealed class RosaryCannon : IDisposable
{
    public readonly RosaryCycle Cycle=new();
    readonly HeroController hero;
    readonly MeshRenderer main;
    readonly AudioSource speaker;
    readonly AudioClip pull;
    readonly ParticleSystem flash;
    readonly Vector3 point;
    readonly tk2dSpriteAnimationClip groundCharge,groundShoot,airCharge,airShoot;
    readonly GameObject model;
    readonly tk2dSprite sprite;
    readonly MeshRenderer mesh;
    public bool Visible {get;private set;}
    public bool Native=>model && sprite;
    public float Progress=>Mathf.Clamp01((Time.time-Cycle.Started)/RosaryCycle.Windup);
    public string Details=>$"rcPose={Native} rcFlash={flash!=null} point={point} windup={RosaryCycle.Windup} interval={RosaryCycle.Interval}";

    // Use the loaded variant even on saves with zero ammunition. Never change SavedData.
    public static Sprite Icon(HeroController h,out Sprite hud){
        var tool=h.toolsFSM.FsmStates.First(s=>s.Name=="Shoot Loop").Actions
            .OfType<GetToolEquipInfo>().Select(a=>a.Tool?.Value).OfType<ToolItemLerpStates>().FirstOrDefault();
        if(!tool)tool=Resources.FindObjectsOfTypeAll<ToolItemLerpStates>().First(t=>((Object)t).name=="Rosary Cannon");
        var full=AccessTools.Field(typeof(ToolItemLerpStates),"fullState")?.GetValue(tool);
        Sprite Read(string name)=>full==null?null:AccessTools.Field(full.GetType(),name)?.GetValue(full) as Sprite;
        hud=Read("HudSprite");
        if(!hud)hud=tool.HudSpriteBase;
        var art=Read("InventorySprite");
        return art?art:tool.InventorySpriteBase;
    }
    public RosaryCannon(HeroController h,AudioSource source){
        hero=h;
        speaker=source;
        main=h.GetComponent<MeshRenderer>();
        var tools=h.transform.Find("Tool Effects");
        var socket=tools.Find("Rosary Cannon Point");
        point=socket?socket.localPosition:new Vector3(-.432f,-.482f,0);
        var loop=tools.Find("Audio Loop Rosary Cannon")?.GetComponent<AudioSource>();
        if(loop && loop.clip && !speaker.clip){
            speaker.clip=loop.clip;
            speaker.loop=true;
            speaker.volume=.65f;
        }
        pull=h.toolsFSM.FsmStates.First(s=>s.Name=="RC Charge").Actions.OfType<PlayAudioEvent>()
            .Select(a=>a.audioClip?.Value as AudioClip).FirstOrDefault(a=>a);
        try{
            var fx=socket?socket.Find("Shoot Effect"):null;
            if(fx){
                var copy=Object.Instantiate(fx.gameObject,h.transform,false);
                copy.SetActive(false);
                flash=copy.GetComponent<ParticleSystem>();
                if(!flash)Object.Destroy(copy);
                var flip=copy.GetComponent<DeactivateOnParentScaleFlip>();
                if(flip)flip.enabled=false;
            }
            var lib=tools.Find("Tool Hornet").GetComponent<tk2dSpriteAnimator>().Library;
            groundCharge=lib.GetClipByName("Rosary Cannon Charge");
            airCharge=lib.GetClipByName("Rosary Cannon Air Charge");
            groundShoot=lib.GetClipByName("Rosary Cannon Shoot");
            airShoot=lib.GetClipByName("Rosary Cannon Air Shoot");
            if(new[]{groundCharge,airCharge,groundShoot,airShoot}.Any(c=>c?.frames==null || c.frames.Length==0))return;
            var f=groundCharge.frames[0];
            model=new GameObject("SilkPoint Rosary Cannon pose"){layer=h.gameObject.layer};
            model.transform.SetParent(h.transform,false);
            sprite=tk2dBaseSprite.AddComponent<tk2dSprite>(model,f.spriteCollection,f.spriteId);
            mesh=model.GetComponent<MeshRenderer>();
            model.SetActive(false);
        }catch{Dispose();throw;}
    }
    public bool Ready(){
        if(!Cycle.Charging && !Cycle.Running && pull)speaker.PlayOneShot(pull,.55f);
        return Cycle.Due(Time.time);
    }
    public void Release(){
        if(Cycle.Running && speaker && speaker.loop && speaker.isPlaying)speaker.Stop();
        Cycle.Release();
    }
    public void Cancel(){
        Release();
        Cycle.Cancel();
        if(speaker)speaker.Stop();
        if(flash)flash.gameObject.SetActive(false);
        Hide();
    }
    float Mirror(float x)=>x*hero.transform.lossyScale.x>0?-1f:1f;
    public Vector3 Tip(float x)=>hero.transform.TransformPoint(new Vector3(point.x*Mirror(x),point.y,-.003f));
    public void Draw(float x){
        bool air=!hero.cState.onGround;
        var clip=Cycle.Charging?(air?airCharge:groundCharge):(air?airShoot:groundShoot);
        float index=Cycle.Charging?Progress*clip.frames.Length:Mathf.Repeat((Time.time-Cycle.Started)*clip.fps,clip.frames.Length);
        var f=clip.frames[Mathf.Clamp((int)index,0,clip.frames.Length-1)];
        model.transform.localScale=new Vector3(Mirror(x),1,1);
        if(!model.activeSelf)model.SetActive(true);
        if(sprite.Collection!=f.spriteCollection || sprite.spriteId!=f.spriteId)sprite.SetSprite(f.spriteCollection,f.spriteId);
        mesh.sortingLayerID=main.sortingLayerID;
        mesh.sortingOrder=main.sortingOrder;
        main.forceRenderingOff=true;
        Visible=true;
    }
    public void Fired(Vector3 tip,Vector2 dir){
        Cycle.Fired(Time.time);
        if(speaker.clip){
            if(!speaker.loop)speaker.PlayOneShot(speaker.clip,.55f);
            else if(!speaker.isPlaying)speaker.Play();
        }
        if(flash){
            flash.gameObject.SetActive(false);
            var t=flash.transform;
            t.position=tip+(Vector3)dir*.11f;
            var local=hero.transform.InverseTransformVector(dir);
            t.localRotation=Quaternion.Euler(0,0,Mathf.Atan2(local.y,local.x)*Mathf.Rad2Deg-180);
            flash.gameObject.SetActive(true);
            flash.Play();
        }
    }
    public void Hide(){
        if(!Visible)return;
        if(main)main.forceRenderingOff=false;
        if(model)model.SetActive(false);
        Visible=false;
    }
    public void Dispose(){
        Cancel();
        if(model)Object.Destroy(model);
        if(flash)Object.Destroy(flash.gameObject);
    }
}
