using System;
namespace SilkPoint;

// Luminance curve in display-encoded RGB. Keep ink dark and reserve
// the brightest whites for specular edges. No alpha or geometry changes.
public static class Silver
{
    public static (float r,float g,float b) Map(float r,float g,float b){
        float y=Math.Max(0f,Math.Min(1f,.2126f*r+.7152f*g+.0722f*b));
        float tone=y<.18f?y*.88f:
            y<.50f?.1584f+(y-.18f)*1.255f:
            y<.82f?.56f+(y-.50f)*1.125f:
            .92f+(y-.82f)*(.08f/.18f);
        // A small red/blue bias counters the green cast in the gameplay camera.
        float shade=Math.Min(tone,1f-tone);
        return (tone+.026f*shade,tone,tone+.050f*shade);
    }
}
