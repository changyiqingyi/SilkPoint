using System;

namespace SilkPoint;

// Recolour the original texels, retaining every alpha byte and all transparent space.
// Distance is measured from the source silhouette, never from a synthetic outline.
internal static class ForgeInk
{
    static float Smooth(float v){
        v=Math.Max(0,Math.Min(1,v));
        return v*v*(3-2*v);
    }
    static byte Tone(float blue,float white,float detail)=>
        (byte)Math.Min(255,Math.Max(0,blue*detail*(1-white)+255*white+.5f));

    public static void Recolour(byte[] rgba,int width,int height){
        if(width<=0 || height<=0 || rgba.Length!=width*height*4)throw new ArgumentException("Invalid Forge region");
        int n=width*height;
        var depth=new float[n];
        for(int i=0;i<n;i++){
            int x=i%width,y=i/width;
            depth[i]=rgba[4*i+3]<120?0:Math.Min(Math.Min(x+1,width-x),Math.Min(y+1,height-y));
        }
        // Two chamfer passes follow the real, asymmetric native streak.
        float peak=0;
        for(int step=1;step>=-1;step-=2){
            for(int i=step>0?0:n-1;i>=0 && i<n;i+=step){
                int x=i%width,j=i-step*width;
                if(x-step>=0 && x-step<width)depth[i]=Math.Min(depth[i],depth[i-step]+1);
                if(j>=0 && j<n){
                    depth[i]=Math.Min(depth[i],depth[j]+1);
                    if(x>0)depth[i]=Math.Min(depth[i],depth[j-1]+1.4142f);
                    if(x+1<width)depth[i]=Math.Min(depth[i],depth[j+1]+1.4142f);
                }
                if(step<0)peak=Math.Max(peak,depth[i]);
            }
        }
        if(peak==0)throw new InvalidOperationException("Empty Forge sprite");
        for(int i=0;i<n;i++){
            int k=i*4;
            if(rgba[k+3]==0)continue;
            float v=depth[i]/peak;
            float light=(rgba[k]+2*rgba[k+1]+rgba[k+2])/4f;
            float detail=.63f+.37f*light/215f;
            float sky=Smooth(v/.44f);
            float white=Smooth((v-.32f)/.39f)*(.78f+.22f*light/225f);
            rgba[k]=Tone(64+54*sky,white,detail);
            rgba[k+1]=Tone(123+64*sky,white,detail);
            rgba[k+2]=Tone(208+47*sky,white,detail);
        }
    }
}
