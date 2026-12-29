using UnityEngine;
using UnityEngine.SceneManagement;

namespace SilkPoint;

// Native pooled objects can later be thrown by the player. OnDisable ends
// ownership immediately so no delayed cleanup touches a subsequent throw.
internal sealed class BonusLifetime : MonoBehaviour
{
    public string Kind{get;private set;}
    public bool Live{get;private set;}
    int scene;
    float expires;
    public void Begin(string kind,int room){
        Kind=kind;
        scene=room;
        expires=Time.time+12f;
        Live=true;
        enabled=true;
    }
    void OnDisable(){Live=false;enabled=false;}
    void Update(){
        if(Live && (Time.time>=expires || SceneManager.GetActiveScene().handle!=scene))Expire();
    }
    public void Expire(){
        if(!Live)return;
        Live=false;
        if(TryGetComponent<ClockworkHatchling>(out var flier) && flier.isActiveAndEnabled)
            flier.ClearEffects();
        else ObjectPoolExtensions.Recycle(gameObject);
    }
}
