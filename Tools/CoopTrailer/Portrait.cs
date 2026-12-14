using UnityEngine;
using System.Reflection;
using static UnityEngine.Mathf;

public partial class CoopShopQaPlayer{
    void PreparePortrait(){
        lens.aspect=9f/16f;
        var hand=PlayerCardHand.Instance;
        void Set(string field,float value)=>typeof(PlayerCardHand).GetField(field,BindingFlags.Instance|BindingFlags.NonPublic).SetValue(hand,value);
        Set("bottomClipPercent",.17f);
        Set("handDistance",.523f);
        Set("maxCardSpacing",.029f);
        Set("minCardSpacing",.015f);
        Set("radius",.21f);
        Set("maxFanAngle",29f);
    }
    void FramePortrait(ref Vector3 pos,ref Vector3 at, ref float fov){
        float n=frameOfCue;
        switch(rolling){
            case "welcome":{
                var lift=Ramp(177,410,n);
                pos.z+=(1-lift)*1.30f;
                pos.y+=.23f*(1-lift);
                at.x=2.18f;
                at.y-=.1f*(1-lift);
                fov=76+7*lift;
                break;
            }
            case "cheer":{
                float enter=Ramp(-6,203,n);
                pos.z-=1.39f*enter;
                pos.x=Lerp(pos.x,2.18f,enter*.87f);
                pos.y+=.18f*enter;
                fov=81-7*enter;
                break;
            }
            case "level":{
                float middle=-6.4f+2.85f+n*.041f;
                pos.x=middle-1.04f+2.15f*Ramp(53,202,n);
                pos.z=.59f-.34f*Ramp(62,180,n);
                at=V(middle,9.44f,8.23f);
                fov=70;
                break;
            }
            case "steps":fov=69;break;
            case "summit":fov=63;break;
            case "dog":fov=47;break;
            case "sync":{
                float z=-3.71f+2.02f*Ramp(113,166,n)+2.61f*Ramp(162,222,n);
                pos.x=-5.86f;
                pos.z-=.59f;
                pos.y+=.25f;
                at=V(-9.13f,1.28f,.42f*z+.58f*at.z-.16f*(1-Ramp(104,148,n)));
                fov=66;
                break;
            }
            case "power":fov=66;break;
            case "solo":case "toss":fov=62;break;
            case "pack":fov=60;break;
            case "slab":case "line1":case "line2":fov+=7;break;
        }
    }
}
