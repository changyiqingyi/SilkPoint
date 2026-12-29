using System;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace SilkPoint;

// Same display lifecycle and sizing as the game's radial indicators.
// The gun has no binding, consumable amount, or cooldown segments.
public sealed class GunModeIcon : RadialHudIcon
{
    internal Sprite Art;
    internal bool NativeSize;
    protected override bool GetIsActive()=>Art!=null;
    protected override void GetAmounts(out int left,out int capacity){left=1;capacity=0;}
    protected override bool TryGetHudSprite(out Sprite sprite){sprite=Art;return NativeSize;}
    public override bool GetIsEmpty()=>false;
    protected override bool HasTargetChanged()=>true;
    protected override bool TryGetBarColour(out Color color){
        color=new Color(.83f,.65f,1f);
        return true;
    }
    protected override void SetIconColour(SpriteRenderer target,Color color){
        base.SetIconColour(target,Color.white);
        var scale=target.transform.localScale;
        target.transform.localScale=new Vector3(scale.x*1.09f,scale.y*1.09f,scale.z);
    }
    internal void Refresh()=>UpdateDisplay();
}

internal sealed class GunHud : IDisposable
{
    readonly BepInEx.Logging.ManualLogSource log;
    GameObject root;
    ToolHudIcon[] tools;
    Transform row;
    LayoutGroup layout;
    Image ring,ringBg;
    float lastStep=-1;
    SpriteRenderer glyph;
    int refreshFrame;
    bool retried;
    float retry;
    bool failed,reported;
    public GunHud(BepInEx.Logging.ManualLogSource logger){log=logger;}

    void Bind(Sprite art,bool nativeSize){
        var canvas=Object.FindAnyObjectByType<HudCanvas>();
        if(!canvas)return;
        tools=canvas.GetComponentsInChildren<ToolHudIcon>(true);
        var source=tools.FirstOrDefault(t=>t && t.name=="Tool Icon N" && t.gameObject.activeInHierarchy)
            ?? tools.FirstOrDefault(t=>t && t.gameObject.activeInHierarchy) ?? tools.FirstOrDefault();
        if(!source)return;
        row=source.transform.parent;
        layout=row.GetComponent<LayoutGroup>();
        // Stage inactive so the copy never subscribes to the real tool binding.
        var stage=new GameObject("SilkPoint HUD staging");
        stage.SetActive(false);
        try{
            root=Object.Instantiate(source.gameObject,stage.transform,false);
            root.name="SilkPoint mode";
            root.SetActive(false);
            var old=root.GetComponent<ToolHudIcon>();
            var radial=root.AddComponent<GunModeIcon>();
            radial.Art=art;
            radial.NativeSize=nativeSize;
            foreach(var field in typeof(RadialHudIcon).GetFields(BindingFlags.Instance|BindingFlags.NonPublic)){
                if(!field.IsDefined(typeof(SerializeField),false))continue;
                var value=field.GetValue(old);
                if(value is Component part && part && !part.transform.IsChildOf(root.transform))
                    throw new InvalidOperationException("External HUD reference "+field.Name);
                if(field.Name=="radialImage")ring=value as Image;
                if(field.Name=="radialImageBg")ringBg=value as Image;
                if(field.Name=="icon")glyph=value as SpriteRenderer;
                if(field.Name=="templateNotch"){
                    if(value is GameObject notch && notch && notch.transform.IsChildOf(root.transform)){
                        var parent=notch.transform.parent;
                        foreach(Transform sibling in parent)
                            if(sibling.name==notch.name || sibling.name==notch.name+"(Clone)")sibling.gameObject.SetActive(false);
                    }
                    continue;
                }
                field.SetValue(radial,value);
            }
            foreach(var script in root.GetComponentsInChildren<MonoBehaviour>(true)){
                if(script==radial || script is UnityEngine.EventSystems.UIBehaviour)continue;
                if(script)Object.DestroyImmediate(script);
            }
            foreach(var animator in root.GetComponentsInChildren<Animator>(true))animator.enabled=false;
            foreach(var image in root.GetComponentsInChildren<Graphic>(true))image.raycastTarget=false;
            int last=tools.Where(t=>t && t.transform.parent==row).Max(t=>t.transform.GetSiblingIndex());
            root.transform.SetParent(row,false);
            root.transform.SetSiblingIndex(last+1);
            root.SetActive(true);
            RefreshVisuals(radial);
            refreshFrame=Time.frameCount+2;
            reported=false;
            log.LogDebug($"gunHud native row={row.name} layout={(layout?layout.GetType().Name:"manual")} ring={ring!=null} icon={art.name}");
        }finally{Object.Destroy(stage);}
    }

    // Clear transient visibility inherited from the template without touching the shared row.
    void Reveal(Transform child){
        for(var t=child;t && t!=row;t=t.parent){
            if(!t.gameObject.activeSelf)t.gameObject.SetActive(true);
            if(t.TryGetComponent<CanvasGroup>(out var group))group.alpha=1f;
            var s=t.localScale;
            if(Mathf.Abs(s.x)<.001f || Mathf.Abs(s.y)<.001f)t.localScale=Vector3.one;
        }
    }
    void RefreshVisuals(GunModeIcon slot){
        if(glyph){
            Reveal(glyph.transform);
            glyph.enabled=true;
            glyph.forceRenderingOff=false;
        }
        if(ring){
            Reveal(ring.transform);
            ring.enabled=true;
            ring.canvasRenderer.SetAlpha(1f);
        }
        slot.Refresh();
        if(ring){
            ring.SetAllDirty();
            if(row is RectTransform rect)LayoutRebuilder.MarkLayoutForRebuild(rect);
        }
    }

    void Align(){
        // A stock layout group positions the new sibling. Some HUD variants
        // use explicit transforms instead. Match their local slot spacing.
        if(layout && layout.isActiveAndEnabled)return;
        Transform right=null,previous=null,first=null;
        foreach(var tool in tools){
            if(!tool || tool.transform.parent!=row)continue;
            var t=tool.transform;
            if(!first || t.localPosition.x<first.localPosition.x)first=t;
            if(!t.gameObject.activeSelf)continue;
            if(!right || t.localPosition.x>right.localPosition.x){previous=right;right=t;}
            else if(!previous || t.localPosition.x>previous.localPosition.x)previous=t;
        }
        if(!right){if(first)root.transform.localPosition=first.localPosition;return;}
        float step=previous?right.localPosition.x-previous.localPosition.x:0;
        if(step<=0 && ring){
            var r=ring.rectTransform;
            step=Mathf.Abs(row.InverseTransformVector(r.TransformVector(Vector3.right*r.rect.width)).x)*.948f;
        }
        if(step<=0)step=.72f;
        root.transform.localPosition=right.localPosition+Vector3.right*step;
    }
    Sprite icon;
    bool nativeSize;
    public void SetIcon(Sprite art,bool native){
        icon=art;nativeSize=native;
        if(root && root.TryGetComponent<GunModeIcon>(out var slot) && slot.Art!=art){
            slot.Art=art;slot.NativeSize=native;
            RefreshVisuals(slot);
        }
    }
    public void Draw(float fill,bool cannon){
        if(failed)return;
        try{
            // Visibility is inherited from the same Tool Icons row as the base game.
            if(!icon)return;
            if(!root){
                if(Time.unscaledTime<retry)return;
                retry=Time.unscaledTime+.5f;
                Bind(icon,nativeSize);
                if(!root)return;
            }
            if(!root.activeSelf)root.SetActive(true);
            if(refreshFrame>0 && Time.frameCount>=refreshFrame && root.activeInHierarchy){
                refreshFrame=0;
                RefreshVisuals(root.GetComponent<GunModeIcon>());
            }
            Align();
            // Override only the cloned radial in LateUpdate, after stock HUD updates.
            if(ring)ring.fillAmount=fill;
            if(ringBg)ringBg.fillAmount=1f-fill;

            if(ring && lastStep!=fill){
                lastStep=fill;
                if(cannon)log.LogDebug($"ammoRing t={Time.time:F3} count={Mathf.RoundToInt(fill*RosaryMagazine.Capacity)} fill={ring.fillAmount:F3} active={ring.isActiveAndEnabled}");
                else log.LogDebug($"chargeRing step={Mathf.RoundToInt(fill*WeaverCharge.Max)} fill={ring.fillAmount:F2} active={ring.isActiveAndEnabled} type={ring.type}");
            }
            if(!reported && Time.unscaledTime>retry && root.activeInHierarchy){
                var cam=GameCameras.instance.hudCamera;
                if(!cam)return;
                var slots=string.Join(" ",tools.Where(t=>t && t.gameObject.activeInHierarchy)
                    .Select(t=>t.name+"="+cam.WorldToScreenPoint(t.transform.position)));
                bool artVisible=glyph && glyph.isVisible && glyph.sprite && glyph.color.a>.01f;
                bool ringReady=ring && ring.isActiveAndEnabled && !ring.canvasRenderer.cull && ring.canvasRenderer.GetAlpha()>.01f && (fill<=.01f || ring.fillAmount>.01f);
                log.LogDebug($"gunHud screen {slots} gun={cam.WorldToScreenPoint(root.transform.position)} glyph={artVisible} ringReady={ringReady} scale={root.transform.lossyScale}");
                if(!retried && (!artVisible || !ringReady) && tools.Any(t=>t && t.gameObject.activeInHierarchy)){
                    retried=true;
                    root.SetActive(false);
                    Object.Destroy(root);
                    root=null;
                    retry=0;
                    return;
                }
                reported=true;
            }
        }catch(Exception e){failed=true;Dispose();log.LogWarning("Gun HUD disabled: "+e);}
    }
    public void Dispose(){
        if(root){root.SetActive(false);Object.Destroy(root);}
    }
}
