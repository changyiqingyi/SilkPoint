using UnityEngine;
using Object=UnityEngine.Object;

namespace SilkPoint;

// Keep the native tk2d renderer, material, mesh geometry, pivot, scale and sorting.
// Only remap UVs on a private copy to address the small recoloured atlas region.
internal sealed class ForgeDrop
{
    static readonly int MainTex=Shader.PropertyToID("_MainTex");
    static readonly bool[] reported=new bool[2];
    static Texture2D colour;
    static Texture atlas;
    static RectInt region;
    readonly MeshRenderer renderer;
    readonly MeshFilter filter;
    readonly MaterialPropertyBlock previous=new(),activeBlock=new();
    Mesh original,local;
    bool active;

    public ForgeDrop(Transform root){
        renderer=root.GetComponent<MeshRenderer>();
        filter=root.GetComponent<MeshFilter>();
    }
    public static void Release(){
        if(colour)Object.Destroy(colour);
        colour=null;atlas=null;
    }

    static Texture2D ReadRegion(Texture source,RectInt rect){
        var old=RenderTexture.active;
        var rt=RenderTexture.GetTemporary(rect.width,rect.height,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
        Texture2D image=null;
        try{
            var size=new Vector2((float)rect.width/source.width,(float)rect.height/source.height);
            var from=new Vector2((float)rect.x/source.width,(float)rect.y/source.height);
            Graphics.Blit(source,rt,size,from);
            RenderTexture.active=rt;
            image=new Texture2D(rect.width,rect.height,TextureFormat.RGBA32,false,false){
                name="SilkPoint native Forge RGB",filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp
            };
            image.ReadPixels(new Rect(0,0,rect.width,rect.height),0,0,false);
            byte[] data=image.GetRawTextureData();
            ForgeInk.Recolour(data,rect.width,rect.height);
            image.LoadRawTextureData(data);
            image.Apply(false,true);
            return image;
        }catch{
            if(image)Object.Destroy(image);
            throw;
        }finally{
            RenderTexture.active=old;
            RenderTexture.ReleaseTemporary(rt);
        }
    }
    void Prepare(Texture source,Mesh mesh){
        var uv=mesh.uv;
        if(uv.Length<3)throw new System.InvalidOperationException("Missing native Forge UVs");
        var lo=uv[0];var hi=lo;
        foreach(var p in uv){lo=Vector2.Min(lo,p);hi=Vector2.Max(hi,p);}
        // Original UVs have a sub-pixel inset. Preserve it and one texel of padding.
        int x=Mathf.Max(0,Mathf.RoundToInt(lo.x*source.width)-1);
        int y=Mathf.Max(0,Mathf.RoundToInt(lo.y*source.height)-1);
        int w=Mathf.Min(source.width,Mathf.RoundToInt(hi.x*source.width)+1)-x;
        int h=Mathf.Min(source.height,Mathf.RoundToInt(hi.y*source.height)+1)-y;
        if(w<4 || h<4 || w>512 || h>512)throw new System.InvalidOperationException("Unexpected native Forge region");
        var rect=new RectInt(x,y,w,h);
        if(!colour || atlas!=source || !region.Equals(rect)){
            var next=ReadRegion(source,rect);
            Release();
            colour=next;atlas=source;region=rect;
        }
        for(int i=0;i<uv.Length;i++)
            uv[i]=new Vector2((uv[i].x*source.width-x)/w,(uv[i].y*source.height-y)/h);
        if(local)Object.Destroy(local);
        local=Object.Instantiate(mesh);
        local.uv=uv;
        original=mesh;
    }
    public void Begin(int number,bool support){
        if(!renderer || !filter || !renderer.sharedMaterial || !filter.sharedMesh)return;
        var source=renderer.sharedMaterial.mainTexture;
        if(!source)return;
        if(!local || original!=filter.sharedMesh || source!=atlas || !colour)Prepare(source,filter.sharedMesh);
        renderer.GetPropertyBlock(previous);
        renderer.GetPropertyBlock(activeBlock);
        activeBlock.SetTexture(MainTex,colour);
        active=true;
        filter.sharedMesh=local;
        renderer.SetPropertyBlock(activeBlock);
        int slot=support?1:0;
        if(!reported[slot]){
            reported[slot]=true;
            Plugin.TraceLock($"forgeArt #{number} support={support} nativeRenderer=True alphaPreserved=True rect={region} vertices={local.vertexCount} hidden={renderer.forceRenderingOff}");
        }
    }
    public void Restore(){
        if(!active)return;
        active=false;
        if(filter && filter.sharedMesh==local)filter.sharedMesh=original;
        if(renderer)renderer.SetPropertyBlock(previous.isEmpty?null:previous);
    }
    public void Dispose(){
        Restore();
        if(local)Object.Destroy(local);
    }
}
