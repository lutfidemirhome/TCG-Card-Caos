using System;
using System.Linq;
using System.Collections;
using UnityEngine;
using UnityEngine.AI;
using static UnityEngine.Mathf;

public partial class CoopShopQaPlayer{
    static float Ramp(float a,float b,float x)=>SmoothStep(0,1,InverseLerp(a,b,x));
    void Actor(int i,Vector3 p,float yaw,bool run=false){
        if(portrait){
            if(rolling=="welcome"||rolling=="cheer")p.x=2.18f+(p.x-2.18f)*.755f;
            if(rolling=="level")p.x-=(i-1.5f)*.60f;
            if(rolling=="pack"){
                p.x=2.18f+(p.x-2.18f)*.70f;
                p.z+=1.47f*Ramp(52,400,frameOfCue);
            }
        }
        stars[i].transform.SetPositionAndRotation(p,Quaternion.Euler(0,yaw,0));stars[i].RunEnabled=run;
    }
    IEnumerator Shot(string tag,int frames,Action<int,float> move,bool hud=false,int warm=22){
        Record("camera "+tag);
        for(int f=-warm;f<frames;f++){
            if(CabinetTutorialView.ConsumesInput && GamePause.IsPaused){var help=FindAnyObjectByType<CabinetTutorialView>();if(help)Invoke(help,"Dismiss");}
            if(filmCast!=null && (tag=="welcome"||tag=="cheer"||tag=="solo"||tag=="toss"))
                for(int i=0;i<4;i++)filmCast[i].Grin(3,tag=="solo"||tag=="toss"?64:90+8*heights[i]);
            rolling=tag;frameOfCue=f;move(f,Clamp01(f/(frames-1f)));shop.Tick();
            if(posePass!=null){var poseIndex=f;posePass.Apply=()=>FramePose(tag,poseIndex);}
            yield return null;
            if(f>=0 && f%step==0)Snap(tag,f,hud);
        }
    }
    IEnumerator Ensemble(){
        var dog=FindAnyObjectByType<ShopDogController>();dog.enabled=false;
        var nav=dog.GetComponent<NavMeshAgent>();if(nav)nav.enabled=false;
        var align=dog.GetComponent<ShopDogGroundAlignment>();if(align)align.enabled=false;
        dog.transform.position=V(-2.9f,.08f,-9);
        if(filter!="upper3"){
        yield return Shot("race",240,(f,t)=>{
            float z=-10.43f+f*.046f;
            for(int i=0;i<4;i++){
                float rise=Clamp01((f-44-i*18f)/48);
                float jump=4*rise*(1-rise)*1.06f;
                Actor(i,V(.14f+i*1.34f+.09f*Sin(i*2+t*5),.062f+jump,z-.64f*Abs(i-1.5f)+.16f*Sin(i*1.7f+t*5)),0,true);
            }
            Aim(V(2.22f+.78f*Cos(PI*t),.57f+1.15f*t,z+4.02f+.85f*t),V(2.12f,1.04f+.43f*Sin(t*PI),z-.45f),48-3*t);
        });
        if(filter=="race")yield break;
        yield return Shot("gallery",222,(f,t)=>{
            float z=-9+f*.04f;
            for(int i=0;i<4;i++) Actor(i,V(.25f+i*1.3f+.24f*Sin(i*2+t*4),.062f,z+.94f*Cos(i*2.51f)),0,true);
            Aim(V(2.18f+2.4f*Sin(PI*(t-.52f)),1.8f+6.7f*t,z-3.9f-1.6f*t),V(2.15f,1.95f-.75f*t,z+1.9f),62);
        });
        yield return Shot("stairs",240,(f,t)=>{
            for(int i=0;i<4;i++){
                float z=(i<2?1.06f:-.36f)+.032f*f;
                Actor(i,V(1.72f+i%2*.91f,.06f+4.244f*Clamp01((z-1.58f)/6.18f),z),0,true);
            }
            Aim(V(2.23f+2.3f*Sin(PI*t),1.45f+4.62f*t,-3.12f+6.1f*t),V(2.18f,1.65f+4.09f*t,1.45f+6.6f*t),55);
        });
        }
        yield return Shot("level",240,(f,t)=>{
            for(int i=0;i<4;i++){
                float x=-6.4f+i*1.9f+f*.041f;
                Actor(i,V(x,8.548f,8.23f+.2f*Sin(i*3.8f+t*5)),90,true);
            }
            Aim(V(-5.2f+12*t,10.53f+1.55f*t,2.91f-5.2f*t),V(-3.5f+9.7f*t,9.37f-1.64f*t,8.12f),51);
        });
        yield return Shot("summit",210,(f,t)=>{
            for(int i=0;i<4;i++)Actor(i,V(12.52f+.25f*Sin(i*3.7f+t*4),12.792f,2.4f+i*1.82f-f*.046f),180,true);
            Aim(V(12.46f-1.34f*t,14.45f+.5f*Sin(PI*t),-2.4f-8.42f*t),V(12.49f,13.92f,3.3f-9.25f*t),58);
        });
        for(int i=0;i<4;i++)Actor(i,V((i-1.5f)*1.66f+2.1f,.06f,-1+Cos(i*1.5f)),180);
        yield return Shot("dog",216,(f,t)=>{
            float z=-.52f-5.8f*(1-Pow(1-Clamp01((f+18)/156f),1.46f));
            dog.transform.SetPositionAndRotation(V(2.2f,.08f,z),Quaternion.Euler(0,180,0));
            if(f==-22||f==110||f==144)dog.ApplyAnimation((byte)(f<110?3:f<144?0:6),0,1,WrapMode.Loop);
            Aim(V(2.2f+.86f*Cos(t*PI*.83f),.42f+.15f*Cos(PI*t),z-2.74f+.96f*t),V(2.2f,.48f,z),41);
        });
        if(filter=="upper3")yield break;
        dog.transform.position=V(-2,.08f,5);
        var picks=map.Cards.Where(x=>shop.BotCanFetch(x.Key)).OrderBy(x=>x.Key).ToArray();
        var cards=picks.Where(x=>!x.Value.UsesPsaSlab).Take(24).ToArray();
        cards[6]=picks.First(x=>x.Value.UsesPsaSlab && x.Value.IsJapanesePsa);cards[7]=picks.First(x=>x.Value.UsesPsaSlab&&!x.Value.IsJapanesePsa);
        for(int i=0;i<4;i++)Actor(i,V(.12f+i*1.36f,.065f,-1.55f-.56f*Sin(i*1.9f)),168+i*9);
        for(int n=0;n<24;n++){
            var body=stars[n%3+1].transform;
            CoopCardFlights.ShowGround(cards[n].Value,body.position+V(-.45f+.114f*(n/3),.035f,-.84f+.18f*Sin(n)),Quaternion.identity);
        }
        yield return Shot("gather",228,(f,t)=>{
            for(int i=1;i<=3;i++){
                int a=f-9*i;
                if(a>=0&&a%23==0&&a/23<8){
                    var c=cards[3*(a/23)+i-1];
                    stars[i].ReachFor(c.Value.transform.position,.27f);
                    Check(shop.BotAction((ulong)i+1,CoopCardAction.Take,c.Key),"pickup "+i);
                }
            }
            Aim(V(1.2f+t*3.7f,.67f+.85f*t,-5.65f+.17f*Sin(t*PI)),V(2.45f+.64f*t,1.04f+.03f*t,-1.6f),51-6*t);
        });
        yield return Shot("fan",150,(f,t)=>{
            var hand=stars[2].Grip.position;
            Aim(hand+V(-.87f+.92f*t,.47f-.26f*t,-1.08f-.48f*t),hand+V(.08f,.16f,0),47);
        });
        yield return Shot("relay",192,(f,t)=>{
            for(int i=1;i<4;i++){
                int a=f-14*i;
                if(a>=0&&a%14==0&&a/14<8){
                    var c=cards[3*(7-a/14)+i-1];
                    stars[i].ReachFor(stars[i].transform.position+V(0,1,-2),.22f);
                    shop.BotThrow((ulong)i+1,c.Key,V((i-2)*.34f+Sin(a)*.12f,.24f,-1).normalized*PlayerCardHand.Instance.ThrowSpeed);
                }
            }
            Aim(V(3.8f-2.36f*t,.95f+.83f*t,-4.98f-3.84f*t),V(2.56f,1.18f,-1.84f-1.43f*t),55);
        });
    }
}
