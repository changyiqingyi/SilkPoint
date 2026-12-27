using System;
namespace SilkPoint;

public static class GripFit
{
    // Rise quickly, then settle well before the next .30 s shot.
    public static float ShotPulse(float age){
        if(age<=0 || age>=.148f)return 0;
        float t=age<.024f?age/.024f:(.148f-age)/.124f;
        return t*t*(3f-2f*t);
    }
    public static bool VisibleDuringShot(float age,bool pressing) =>
        age>=0 && (age<.15f || (pressing && age<.36f));
    public static bool Follows(string frame) =>
        frame.StartsWith("idle",StringComparison.Ordinal) ||
        frame.StartsWith("to_idle",StringComparison.Ordinal) ||
        frame.StartsWith("evade_turn",StringComparison.Ordinal) ||
        frame.StartsWith("skid_to_run",StringComparison.Ordinal) ||
        frame.StartsWith("Hornet_skid",StringComparison.Ordinal) ||
        frame.StartsWith("Hornet_run",StringComparison.Ordinal) ||
        frame.StartsWith("Hornet_look",StringComparison.Ordinal) ||
        frame.StartsWith("jump_new",StringComparison.Ordinal) ||
        frame.StartsWith("Hornet_jump",StringComparison.Ordinal) ||
        frame.StartsWith("Hornet_hard_land",StringComparison.Ordinal) ||
        frame.StartsWith("soft_land",StringComparison.Ordinal);

    public static float Height(float center) => Math.Max(-1.13f,Math.Min(-.205f,center-.024f));

    // Local 64 px/unit. The lowest mask pixels are at -75, -81, -74,
    // -66, -50 and -42 in the curled start frames. Move along the chin
    // and flag the curl for aim clearance. All start frames use a front layer.
    public static (float x,float y,bool curl) StartPose(string frame){
        switch(frame){
            case "idle_to_run0000 1":return (.39f,-.49f,false);
            case "idle_to_run0001 1":return (.69f,-1.26f,true);
            case "idle_to_run0002 1":return (.72f,-1.32f,true);
            case "idle_to_run0003_new":return (.73f,-1.24f,true);
            case "idle_to_run0004_new":return (.69f,-1.15f,true);
            case "idle_to_run0005_new":return (.56f,-.99f,true);
            case "idle_to_run0006_new":return (.50f,-.92f,true);
            case "idle_to_run0003 1":return (.45f,-.84f,false);
            case "idle_to_run0004 1":return (.42f,-.69f,false);
            case "idle_to_run0005":return (.40f,-.59f,false);
            default:return default;
        }
    }
    // Keep the stock close on upright frames and give the mask extra room
    // during a deep lean. Never use the full aim sample as a grip coordinate.
    public static float UpperDiagonal(float reach) =>
        .22f+Math.Max(0f,Math.Min(.24f,(reach-.65f)*.30f));
}
