using UnityEngine;
using Object=UnityEngine.Object;

namespace SilkPoint;

// World-space ribbons on the live projectile. Never recolour its shared atlas.
// Beam follows the moving visual pivot rather than the fixed damage collider.
internal sealed class ElementFx
{
    static Material material;
    static Texture2D strip;
    static bool warned;
    readonly Transform root,beam;
    readonly LineRenderer fire,poison;
    readonly Rigidbody2D body;
    readonly float length;
    readonly bool compact;
    readonly Vector3[] points=new Vector3[9];
    Vector3 origin;
    float started;
    bool dual;
    int power=1;

    public static void Release(){
        if(material)Object.Destroy(material);
        if(strip)Object.Destroy(strip);
    }
    static Material Ribbon(){
        if(material)return material;
        var shader=Shader.Find("Sprites/Default");
        if(!shader || !shader.isSupported)throw new System.InvalidOperationException("Missing Sprites/Default");
        strip=new Texture2D(2,64,TextureFormat.RGBA32,false);
        strip.wrapMode=TextureWrapMode.Clamp;
        strip.filterMode=FilterMode.Bilinear;
        for(int y=0;y<64;y++){
            float v=Mathf.Abs(2f*y/63f-1);
            float a=.48f*Mathf.Exp(-4*v*v)+.52f*Mathf.Exp(-45*v*v);
            var c=new Color(1,1,1,a*(1-Mathf.SmoothStep(0,1,(v-.75f)*4)));
            strip.SetPixel(0,y,c);strip.SetPixel(1,y,c);
        }
        strip.Apply(false,true);
        material=new Material(shader){name="SilkPoint elemental ribbon",mainTexture=strip};
        return material;
    }
    public static void Report(System.Exception error){
        if(warned)return;
        warned=true;
        Debug.LogWarning("SilkPoint elemental FX disabled: "+error);
    }
    public ElementFx(Transform projectile,int weapon){
        root=projectile;
        body=root.GetComponent<Rigidbody2D>();
        if(weapon==3)beam=root.parent.Find("SilkPoint beam art");
        var ink=beam?beam.GetComponentInChildren<SpriteRenderer>(true):root.GetComponent<Renderer>();
        compact=weapon!=3;
        length=weapon==4?.28f:weapon==2?.48f:.41f;
        var mat=Ribbon();
        fire=Make(ink,mat,true);
        poison=Make(ink,mat,false);
    }
    LineRenderer Make(Renderer ink,Material mat,bool hot){
        var go=new GameObject(hot?"SilkPoint flame":"SilkPoint venom"){layer=root.gameObject.layer};
        go.transform.SetParent(root,false);
        var line=go.AddComponent<LineRenderer>();
        line.enabled=false;
        line.sharedMaterial=mat;
        line.useWorldSpace=true;
        line.positionCount=points.Length;
        line.numCapVertices=3;
        line.numCornerVertices=2;
        if(ink){
            line.sortingLayerID=ink.sortingLayerID;
            line.sortingOrder=ink.sortingOrder+1;
        }
        var violet=GlobalSettings.Gameplay.PoisonPouchTintColour;
        Color core=hot?new Color(1,.87f,.34f):Color.Lerp(violet,new Color(1,.81f,1),.4f);
        Color edge=hot?new Color(1,.27f,.045f):violet;
        var g=new Gradient();
        g.SetKeys(new[]{new GradientColorKey(core,0),new GradientColorKey(edge,.35f),new GradientColorKey(beam?core:edge,1)},
            new[]{new GradientAlphaKey(.94f,0),new GradientAlphaKey(.88f,.45f),new GradientAlphaKey(beam?.75f:0,1)});
        line.colorGradient=g;
        return line;
    }
    public bool Visible=>(fire && fire.enabled) || (poison && poison.enabled);
    public void Hide(){
        if(fire)fire.enabled=false;
        if(poison)poison.enabled=false;
    }
    public void Begin(bool hot,bool venom,int strength){
        power=strength;
        origin=root.position;
        started=Time.time;
        dual=hot && venom;
        fire.enabled=hot;
        poison.enabled=venom;
        Draw();
    }
    public void Draw(){
        if(!fire || !poison || (!fire.enabled && !poison.enabled))return;
        float age=Time.time-started;
        var head=root.position;
        Vector3 tail;
        float fade=1;
        if(beam){
            if(age>=.15f){Hide();return;}
            head=beam.TransformPoint(Vector3.right);
            tail=beam.position;
            fade=1-Mathf.SmoothStep(0,1,(age-.05f)*10);
        }else{
            var delta=head-origin;
            if(compact){
                // Impact and shatter can keep the pooled object active after motion stops.
                if(!body || !body.simulated || body.linearVelocity.sqrMagnitude<1f){Hide();return;}
                delta=body.linearVelocity.normalized*Mathf.Min(delta.magnitude,length);
            }
            if(delta.sqrMagnitude<.0001f && body)delta=body.linearVelocity.normalized*.12f;
            tail=head-Vector3.ClampMagnitude(delta,length);
        }
        Vector3 normal=Vector3.Cross(Vector3.forward,tail-head).normalized;
        if(fire.enabled)Trace(fire,head,tail,normal,age,fade,1);
        if(poison.enabled)Trace(poison,head,tail,normal,age,fade,-1);
    }
    void Trace(LineRenderer line,Vector3 head,Vector3 tail,Vector3 normal,float age,float fade,int side){
        float width=(beam?.36f*power:compact?.16f:length*.23f)*fade;
        line.startWidth=width;
        line.endWidth=beam?width:width*.12f;
        for(int i=0;i<points.Length;i++){
            float t=(float)i/(points.Length-1);
            float wave=compact?0:Mathf.Sin(t*9-age*48)*.026f;
            float offset=beam?((dual?.17f:.09f)+wave)*power:(dual?(compact?.045f:.087f):0)+wave*t;
            points[i]=Vector3.Lerp(head,tail,t)+normal*(side*offset)-Vector3.forward*.004f;
        }
        line.SetPositions(points);
    }
}
