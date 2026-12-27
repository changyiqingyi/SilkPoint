using UnityEngine;
using Object=UnityEngine.Object;

namespace SilkPoint;

// Parent X is muzzle-to-impact distance. Parent Y carries the charge multiplier.
// Use an independent renderer so the native group's very short fade cannot hide it.
internal sealed class WeaverBlade
{
    readonly Texture2D texture;
    readonly Sprite art;
    readonly SpriteRenderer ink;

    public WeaverBlade(Transform light,SpriteRenderer source,float height){
        const int w=256,h=128;
        texture=new Texture2D(w,h,TextureFormat.RGBA32,false){
            wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear
        };
        var pixels=new Color32[w*h];
        for(int x=0;x<w;x++){
            float t=(x+.5f)/w;
            float span=Mathf.Min(1,Mathf.Min(t*10,(1-t)*8));
            float envelope=.06f+.94f*Mathf.Sqrt(span);
            for(int y=0;y<h;y++){
                float v=(2f*(y+.5f)/h-1)/envelope;
                float d=Mathf.Abs(v);
                float core=Mathf.Exp(-d*d*92);
                float haze=.29f*Mathf.Exp(-d*d*5);
                float edge=.22f*Mathf.Exp(-Mathf.Pow((d-.93f)*55,2));
                float thread=.34f*Mathf.Exp(-Mathf.Pow((d-.29f-.09f*Mathf.Sin(10*t+v*3))*64,2));
                Color c=Color.Lerp(new Color(.79f,.69f,1),Color.white,Mathf.Clamp01(core+thread*2+edge*3));
                c.a=Mathf.Clamp01(core+haze+edge+thread)*Mathf.Clamp01(span*5)*Mathf.Clamp01((1-d)*22);
                pixels[y*w+x]=c;
            }
        }
        texture.SetPixels32(pixels);
        texture.Apply(false,true);
        art=Sprite.Create(texture,new Rect(0,0,w,h),new Vector2(.5f,.5f),w,0,SpriteMeshType.FullRect);
        var go=new GameObject("SilkPoint charged slash"){layer=source.gameObject.layer};
        go.transform.SetParent(light,false);
        go.transform.localPosition=new Vector3(.5f,0,-.002f);
        go.transform.localScale=new Vector3(1,height*w/h,1);
        ink=go.AddComponent<SpriteRenderer>();
        ink.sprite=art;
        ink.sortingLayerID=source.sortingLayerID;
        ink.sortingOrder=source.sortingOrder;
        ink.enabled=false;
    }
    public void Frame(float age,int power){
        if(!ink)return;
        ink.enabled=power>1 && age<.16f;
        float alpha=(.55f+.075f*power)*(1-Mathf.SmoothStep(0,1,(age-.055f)/.105f));
        ink.color=new Color(1,1,1,alpha);
    }
    public void Dispose(){
        if(ink)Object.Destroy(ink.gameObject);
        if(art)Object.Destroy(art);
        if(texture)Object.Destroy(texture);
    }
}
