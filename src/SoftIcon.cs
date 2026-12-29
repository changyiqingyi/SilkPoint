using System;
using UnityEngine;
using Object=UnityEngine.Object;

namespace SilkPoint;

// Make one private display copy. Derive the UV orientation from the actual
// packed sprite, so the inventory atlas and its sampling settings stay untouched.
internal sealed class SoftIcon
{
    public static readonly SoftIcon Forge=new(), Architect=new(), Weaver=new();
    public static readonly SoftIcon ForgeSupport=new(), ArchitectSupport=new();
    Sprite cached;
    Texture2D texture;
    static readonly int[] Weights={1,4,6,4,1};
    public static void Clear(){Forge.Release();Architect.Release();Weaver.Release();ForgeSupport.Release();ArchitectSupport.Release();}
    void Release(){
        if(cached)Object.Destroy(cached);
        if(texture)Object.Destroy(texture);
        cached=null;texture=null;
    }
    // The tight-packed inventory rectangle shares its corners with other icons.
    // Keep the connected silhouette of the Forge gun plus its antialiased fringe.
    static int Isolate(Color[] px,int w,int h){
        var labels=new int[px.Length];
        var queue=new int[px.Length];
        int group=0, largest=0, count=0;
        for(int i=0;i<px.Length;i++){
            if(labels[i]!=0 || px[i].a<.31f)continue;
            int tail=0;
            group++;
            void Add(int k){
                if(labels[k]!=0 || px[k].a<.31f)return;
                labels[k]=group;
                queue[tail++]=k;
            }
            Add(i);
            for(int j=0;j<tail;j++){
                int q=queue[j];
                if(q%w!=0)Add(q-1);
                if(q%w!=w-1)Add(q+1);
                if(q>=w)Add(q-w);
                if(q+w<px.Length)Add(q+w);
            }
            if(tail>count){largest=group;count=tail;}
        }
        if(count<px.Length/5)throw new InvalidOperationException("No gun silhouette");
        int removed=0;
        for(int i=0;i<px.Length;i++){
            if(labels[i]==largest)continue;
            if(labels[i]!=0)removed++;
            else{
                int x=i%w,y=i/w;
                bool fringe=false;
                for(int j=Math.Max(0,y-1);j<=Math.Min(h-1,y+1);j++)
                    for(int k=Math.Max(0,x-1);k<=Math.Min(w-1,x+1);k++)
                        if(labels[j*w+k]==largest)fringe=true;
                if(fringe)continue;
            }
            px[i]=Color.clear;
        }
        return removed;
    }
    public Vector2 Socket {get;private set;}
    public Vector2 Muzzle {get;private set;}
    static Color[] Fit(Color[] src,int w,int h,int pad,Vector2 grip,Barrel.Profile profile){
        int width=w+2*pad;
        var dst=new Color[width*(h+2*pad)];
        Color Read(int x,int y)=>x<0 || x>=w || y<0 || y>=h?Color.clear:src[y*w+x];
        for(int j=0;j<h+2*pad;j++)for(int i=0;i<width;i++){
            float dx=(i-pad+.5f-grip.x)/w,dy=(j-pad+.5f-grip.y)/w;
            if(profile!=null && Barrel.Axis(dx,dy).u>.40f){
                var axis=Barrel.Axis(dx,dy);
                var p=Barrel.Pixel(axis.u,profile.SourceV(axis.u,axis.v));
                dx=p.x;dy=p.y;
            }
            var uv=profile==null?Barrel.WeaverSource(dx,dy):Barrel.Source(dx,dy);
            float x=uv.x*w+grip.x-.5f,y=uv.y*w+grip.y-.5f;
            int a=Mathf.FloorToInt(x),b=Mathf.FloorToInt(y);
            var lower=Color.Lerp(Read(a,b),Read(a+1,b),x-a);
            var upper=Color.Lerp(Read(a,b+1),Read(a+1,b+1),x-a);
            dst[j*width+i]=Color.Lerp(lower,upper,y-b);
        }
        return dst;
    }
    public Sprite Get(Sprite icon){
        if(cached)return cached;
        var grip=new Vector2(icon.rect.width*.68f,icon.rect.height*.665f);
        var tip=new Vector2(icon.rect.width*.06f,icon.rect.height*.13f);
        Socket=(grip-icon.pivot)/icon.pixelsPerUnit;
        Muzzle=(tip-icon.pivot)/icon.pixelsPerUnit;
        try{
            int w=Mathf.RoundToInt(icon.rect.width),h=Mathf.RoundToInt(icon.rect.height);
            var source=icon.texture;
            var verts=icon.vertices;
            var uv=icon.uv;
            Vector2 extent=new Vector2((float)w/source.width,(float)h/source.height);
            Vector2 origin=Vector2.zero;
            bool found=false;
            foreach(float sx in new[]{1f,-1f})foreach(float sy in new[]{1f,-1f}){
                var size=new Vector2(sx*w/source.width,sy*h/source.height);
                Vector2 Offset(int i){
                    var px=verts[i]*icon.pixelsPerUnit+icon.pivot;
                    return uv[i]-new Vector2(px.x*size.x/w,px.y*size.y/h);
                }
                var start=Offset(0);
                bool ok=true;
                for(int i=1;i<uv.Length;i++)if((Offset(i)-start).sqrMagnitude>1e-9f){ok=false;break;}
                if(ok){extent=size;origin=start;found=true;}
            }
            if(!found)throw new InvalidOperationException("Unexpected UV layout");
            var old=RenderTexture.active;
            var rt=RenderTexture.GetTemporary(w,h,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            try{
                Graphics.Blit(source,rt,extent,origin);
                RenderTexture.active=rt;
                texture=new Texture2D(w,h,TextureFormat.RGBA32,false,false);
                texture.ReadPixels(new Rect(0,0,w,h),0,0,false);
            }finally{
                RenderTexture.active=old;
                RenderTexture.ReleaseTemporary(rt);
            }
            // Separable five-tap filter on premultiplied colours avoids dark fringes.
            var pixels=texture.GetPixels();
            int removed=Isolate(pixels,w,h);
            int solid=0;
            for(int i=0;i<pixels.Length;i++){
                var c=pixels[i]; if(c.a>.5f)solid++;
                pixels[i]=new Color(c.r*c.a,c.g*c.a,c.b*c.a,c.a);
            }
            if(solid<w*h/10 || solid>w*h*.92f)throw new InvalidOperationException("Unexpected icon coverage");
            bool weaver=this==Weaver;
            bool soften=!weaver && this!=ForgeSupport && this!=ArchitectSupport;
            var tmp=soften?new Color[pixels.Length]:null;
            for(int pass=0;soften && pass<2;pass++){
                for(int y=0;y<h;y++)for(int x=0;x<w;x++){
                    var sum=Color.clear;
                    for(int j=-2;j<=2;j++){
                        int xx=pass==0?x+j:x, yy=pass==1?y+j:y;
                        if(xx>=0 && xx<w && yy>=0 && yy<h)sum+=pixels[yy*w+xx]*Weights[j+2];
                    }
                    tmp[y*w+x]=sum/16f;
                }
                var swap=pixels;pixels=tmp;tmp=swap;
            }

            int pad=Mathf.CeilToInt(w*(weaver?.86f:.25f))+3;
            var profile=weaver?null:new Barrel.Profile();
            if(!weaver)for(int j=0;j<h;j++)for(int i=0;i<w;i++){
                if(pixels[j*w+i].a<.50f)continue;
                var p=Barrel.Forward((i+.5f-grip.x)/w,(j+.5f-grip.y)/w);
                var line=Barrel.Axis(p.x,p.y);
                profile.Add(line.u,line.v);
            }
            profile?.Calibrate((this==Forge || this==ForgeSupport));
            pixels=Fit(pixels,w,h,pad,grip,profile);
            // Use the final opaque leading edge and centre of its narrow lip.
            float front=0;
            float lip=0;
            int count=0;
            for(int pass=0;pass<2;pass++){
                for(int j=0;j<h+2*pad;j++)for(int i=0;i<w+2*pad;i++){
                    if(pixels[j*(w+2*pad)+i].a<.5f)continue;
                    var a=Barrel.Axis((i+.5f-pad-grip.x)/w,(j+.5f-pad-grip.y)/w);
                    if(Mathf.Abs(a.v)>.25f)continue;
                    if(pass==0)front=Mathf.Max(front,a.u);
                    else if(a.u>=front-.025f){lip+=a.v;count++;}
                }
            }
            w+=2*pad;h+=2*pad;
            Object.Destroy(texture);
            texture=new Texture2D(w,h,TextureFormat.RGBA32,false,false);
            for(int i=0;i<pixels.Length;i++){
                var c=pixels[i];
                if(c.a<=.0001f)continue;
                c=new Color(c.r/c.a,c.g/c.a,c.b/c.a,c.a);
                pixels[i]=c;
            }
            texture.SetPixels(pixels);texture.filterMode=FilterMode.Bilinear;
            texture.wrapMode=TextureWrapMode.Clamp;texture.Apply(false,true);
            cached=Sprite.Create(texture,new Rect(0,0,w,h),new Vector2((icon.pivot.x+pad)/w,(icon.pivot.y+pad)/h),icon.pixelsPerUnit,0,SpriteMeshType.FullRect);
            var delta=(tip-grip)/icon.rect.width;
            var end=weaver?Barrel.WeaverForward(delta.x,delta.y):Barrel.Forward(delta.x,delta.y);
            bool measured=count>=2 && front>.8f && front<(weaver?2.14f:1.24f);
            if(measured)end=Barrel.Pixel(front,lip/count);
            Muzzle=Socket+new Vector2(end.x,end.y)*icon.rect.width/icon.pixelsPerUnit;
            cached.name=icon.name+(weaver?"-stretch144-clean":"-slim80-clean")+removed+(measured?"-edge":"-estimate")+
                (weaver?"-native":((this==Forge || this==ForgeSupport)?"-guide":"-ridge")+profile.Peak.ToString("F3"));
            return cached;
        }catch(Exception e){
            Release();Debug.LogWarning("SilkPoint soft icon fallback "+e);
            return icon;
        }
    }
}
