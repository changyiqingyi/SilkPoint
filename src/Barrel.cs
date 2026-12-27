using System;
namespace SilkPoint;

// Coordinates along the bore and across it, in units of original sprite width.
// The stock icon is angled 42 degrees. Both axes start at the unchanged grip.
public static class Barrel
{
    const float C=.743144825f,S=.669130606f;
    const float Lower=-.078f;
    public static (float u,float v) Axis(float x,float y)=>(-C*x-S*y,-S*x+C*y);
    public static (float x,float y) Pixel(float u,float v)=>(-C*u-S*v,-S*u+C*v);

    // Measure the visible edges in bore coordinates. Only v is remapped:
    // the longitudinal coordinate u and the grip remain fixed.
    public sealed class Profile
    {
        const int N=128;
        readonly float[] low=new float[N],high=new float[N],bias=new float[N],gain=new float[N];
        public float End {get;private set;}
        public float Peak {get;private set;}
        public Profile(){
            for(int i=0;i<N;i++){low[i]=1;high[i]=-1;gain[i]=1;}
        }
        public void Add(float u,float v){
            if(u<.36f || u>1.24f || Math.Abs(v)>.36f)return;
            End=Math.Max(End,u);
            int i=(int)(u*100);
            low[i]=Math.Min(low[i],v);
            high[i]=Math.Max(high[i],v);
        }
        // Forge reference crop: tip x=64, grip axis x=220, bore y=80.
        // The final stations stop before the lower metal claw branches off.
        static readonly int[] X={65,69,74,79,84,89,99,109,119,129,139,149,159};
        static readonly int[] Top={74,70,67,64,62,59,56,54,53,52,51,51,51};
        static readonly int[] Bottom={86,88,89,90,91,92,94,96,98,99,101,104,106};
        static float Guide(int[] edge,float q){
            float x=Math.Max(65f,Math.Min(159f,64f+156f*q));
            int j=1;
            while(j<X.Length-1 && x>X[j])j++;
            float t=(x-X[j-1])/(X[j]-X[j-1]);
            return (80f-edge[j-1]-(edge[j]-edge[j-1])*t)/156f;
        }
        (float mid,float thick) Section(int i,int radius){
            float l=0,h=0,weight=0;
            for(int j=Math.Max(0,i-radius);j<=i+radius && j<N;j++){
                if(high[j]<low[j])continue;
                float w=radius+1-Math.Abs(j-i);
                l+=w*low[j];h+=w*high[j];weight+=w;
            }
            if(weight==0)return (0,0);
            return ((h+l)/(2f*weight),(h-l)/weight);
        }
        public void Calibrate(bool forge){
            if(End<.80f)return;
            float baseline=Section((int)(End*63),7).mid;
            for(int i=40;i<N;i++){
                float u=(i+.5f)*.01f;
                float q=Math.Max(.025f,1f-u/End);
                float blend=Ease((u/End-.405f)/.16f);
                if(blend==0)continue;
                int station=Math.Min(i,(int)(End*97));
                var src=Section(station,forge?3:7);
                if(src.thick<.015f)continue;
                float center,ratio;
                if(forge){
                    float top=Guide(Top,q)*End,bottom=Guide(Bottom,q)*End;
                    center=(top+bottom)*.5f;
                    ratio=Math.Max(.68f,Math.Min(1.15f,(top-bottom)/src.thick));
                }else{
                    // Architect keeps its own silhouette. Remove slow curvature
                    // while retaining the individual ridges and tip profile.
                    center=src.mid+.75f*(baseline-src.mid);
                    ratio=.92f;
                }
                float delta=blend*Math.Max(-.09f,Math.Min(.09f,center-src.mid));
                gain[i]=1+blend*(ratio-1);
                bias[i]=delta+src.mid*(1-gain[i]);
                Peak=Math.Max(Peak,Math.Abs(delta));
            }
        }
        float At(float[] values,float u){
            float t=Math.Max(0,Math.Min(N-1,u*100-.5f));
            int i=Math.Min((int)t,N-2);
            return values[i]+(values[i+1]-values[i])*(t-i);
        }
        public float SourceV(float u,float v)=>(v-At(bias,u))/At(gain,u);
        public float DisplayV(float u,float v)=>v*At(gain,u)+At(bias,u);
    }
    // Approved 132px inventory icon. Keep the first 8px of the tip and
    // everything behind the next 46px rigid. Stretch only that 46px segment.
    const float WeaverRear=53.6f/132f, Run=46f/132f;
    public const float Extension=144f/132f;
    static float Ramp(float u,float span)=>Math.Max(0f,Math.Min(1f,(u-WeaverRear)/span));
    public static (float x,float y) WeaverForward(float x,float y){
        var (u,v)=Axis(x,y);
        return Pixel(u+Extension*Ramp(u,Run),v);
    }
    public static (float x,float y) WeaverSource(float x,float y){
        var (u,v)=Axis(x,y);
        return Pixel(u-Extension*Ramp(u,Run+Extension),v);
    }

    public const float Extra=.20f;
    static float Ease(float x){
        x=Math.Max(0f,Math.Min(1f,x));
        return x*x*(3f-2f*x);
    }
    static float Thickness(float u)=>1f-.20f*Ease((u-.12f)/.23f);
    static float Stretch(float v)=>Extra*Ease((v+.19f)/.13f);
    const float Rear=.22f,Tip=.75f;
    public static (float x,float y) Forward(float x,float y){
        float u=-C*x-S*y,v=-S*x+C*y;
        if(v>Lower)v=Lower+(v-Lower)*Thickness(u);
        u+=Stretch(v)*Math.Max(0f,Math.Min(1f,(u-Rear)/(Tip-Rear)));
        return (-C*u-S*v,-S*u+C*v);
    }
    public static (float x,float y) Source(float x,float y){
        float u=-C*x-S*y,v=-S*x+C*y;
        if(u<=.12f)return (x,y);
        float add=Stretch(v);
        if(u>Rear)u-=add*Math.Min(1f,(u-Rear)/(Tip-Rear+add));
        if(v>Lower)v=Lower+(v-Lower)/Thickness(u);
        return (-C*u-S*v,-S*u+C*v);
    }
}
