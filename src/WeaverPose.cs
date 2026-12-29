using System;
using UnityEngine;
using Object=UnityEngine.Object;

namespace SilkPoint;

// Sample the two native tool tracks without entering the consumable tool FSM.
// The normal hero animator keeps running under this temporary display.
internal sealed class WeaverPose : IDisposable
{
    readonly Transform hero;
    readonly MeshRenderer main;
    readonly GameObject root;
    readonly tk2dSprite body,weapon;
    readonly MeshRenderer bodyMesh,weaponMesh;
    readonly tk2dSpriteAnimationClip windBody,windGun,fireBody,fireGun;
    readonly Vector3 muzzle;
    public bool Visible {get;private set;}
    public float Duration=>Mathf.Max(fireBody.frames.Length/fireBody.fps,fireGun.frames.Length/fireGun.fps);
    public string Details=>$"nativePose={windBody.frames.Length}/{windGun.frames.Length}+{fireBody.frames.Length}/{fireGun.frames.Length} anchor={muzzle}";

    public WeaverPose(HeroController h,MeshRenderer original){
        hero=h.transform;
        main=original;
        var tools=hero.Find("Tool Effects");
        var lib=tools.Find("Tool Hornet").GetComponent<tk2dSpriteAnimator>().Library;
        var guns=tools.Find("WebShot Effects/Gun Sprite").GetComponent<tk2dSpriteAnimator>().Library;
        windBody=lib.GetClipByName("WebShot Antic W");
        windGun=guns.GetClipByName("WebShot Antic Gun Weaver");
        fireBody=lib.GetClipByName("WebShot Fire");
        fireGun=guns.GetClipByName("WebShot Fire Weaver");
        foreach(var clip in new[]{windBody,windGun,fireBody,fireGun}){
            if(clip?.frames==null || clip.frames.Length==0 || clip.fps<=0)throw new InvalidOperationException("Missing native WebShot track");
        }
        var cue=tools.Find("WebShot_antic_effect");
        muzzle=cue?cue.localPosition:new Vector3(-2,0,0);
        root=new GameObject("SilkPoint horizontal Weaver"){layer=h.gameObject.layer};
        root.transform.SetParent(hero,false);
        try{
            body=Layer("Tool Hornet",windBody);
            weapon=Layer("Gun Sprite",windGun);
            bodyMesh=body.GetComponent<MeshRenderer>();
            weaponMesh=weapon.GetComponent<MeshRenderer>();
            root.SetActive(false);
        }catch{Object.Destroy(root);throw;}
    }
    tk2dSprite Layer(string name,tk2dSpriteAnimationClip clip){
        var go=new GameObject(name){layer=root.layer};
        go.transform.SetParent(root.transform,false);
        var first=clip.frames[0];
        return tk2dBaseSprite.AddComponent<tk2dSprite>(go,first.spriteCollection,first.spriteId);
    }
    static void Sample(tk2dSprite sprite,tk2dSpriteAnimationClip clip,float time,bool charging){
        float i=charging?WeaverMotion.Frame(time,clip.frames.Length):time*clip.fps;
        var f=clip.frames[Mathf.Clamp(Mathf.FloorToInt(i),0,clip.frames.Length-1)];
        if(sprite.Collection!=f.spriteCollection || sprite.spriteId!=f.spriteId)
            sprite.SetSprite(f.spriteCollection,f.spriteId);
    }
    float Mirror(float x)=>x*hero.lossyScale.x>0?-1f:1f;
    float heldBrace,peakLean;
    public Vector3 Tip(float x){
        var point=new Vector3(muzzle.x+weapon.transform.localPosition.x,muzzle.y,-.003f);
        if(Visible && root.transform.localScale.x==Mirror(x))return root.transform.TransformPoint(point);
        point.x*=Mirror(x);
        return hero.TransformPoint(point);
    }
    public void Draw(float x,bool charging,float time,bool rapid){
        // Pivot the paired sprites about the feet. Never move the controller or its collider.
        if(rapid)heldBrace=WeaverMotion.RapidBrace(time);
        else if(charging)heldBrace=WeaverMotion.Brace(time);
        float brace=rapid || charging?heldBrace:heldBrace*(1-Mathf.SmoothStep(0,1,time/.085f));
        if(rapid && time<.03f && peakLean>1f){
            Plugin.TraceLock($"weaverPose t={Time.time:F3} swing={peakLean:F2}");
            peakLean=0;
        }
        if(rapid)peakLean=Mathf.Max(peakLean,1.85f*brace);
        float side=Mirror(x);
        var lean=Quaternion.Euler(0,0,-side*1.85f*brace);
        var foot=new Vector3(0,-1.48f,0);
        root.transform.localPosition=foot-lean*foot;
        root.transform.localRotation=lean;
        root.transform.localScale=new Vector3(side,1,1);
        if(!root.activeSelf)root.SetActive(true);
        weapon.transform.localPosition=rapid?Vector3.right*(.085f*GripFit.ShotPulse(time)):Vector3.zero;
        if(rapid){
            // The last wind-up frame holds the grip steady. Each new shot
            // resets time to zero without cycling the body through recovery.
            Sample(body,windBody,WeaverTiming.Windup,true);
            if(WeaverMotion.Flash(time,fireGun.frames.Length,fireGun.fps))
                Sample(weapon,fireGun,time,false);
            else Sample(weapon,windGun,WeaverTiming.Windup,true);
        }else{
            Sample(body,charging?windBody:fireBody,time,charging);
            Sample(weapon,charging?windGun:fireGun,time,charging);
        }
        bodyMesh.sortingLayerID=weaponMesh.sortingLayerID=main.sortingLayerID;
        bodyMesh.sortingOrder=main.sortingOrder;
        weaponMesh.sortingOrder=main.sortingOrder+1;
        main.forceRenderingOff=true;
        Visible=true;
    }
    public void Hide(){
        if(!Visible)return;
        if(main)main.forceRenderingOff=false;
        if(root)root.SetActive(false);
        heldBrace=peakLean=0;
        Visible=false;
    }
    public void Dispose(){
        Hide();
        if(root)Object.Destroy(root);
    }
}
