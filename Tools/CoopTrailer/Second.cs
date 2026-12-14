using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using static UnityEngine.Mathf;
[DefaultExecutionOrder(19000)]
public sealed class TrailerPose : MonoBehaviour{
    internal Action Apply;
    void LateUpdate(){var fn=Apply; Apply=null;fn?.Invoke();}
}
public partial class CoopShopQaPlayer {
    TrailerPose posePass;
    class PlayerTake{
        public Animator rig;
        public SkinnedMeshRenderer face;
        public Transform head,tag;
        public Transform Bone(HumanBodyBones b)=>rig.GetBoneTransform(b);
        public PlayerTake(CoopAvatarView s){
            rig=s.Model.GetComponentInChildren<Animator>();head=Bone(HumanBodyBones.Head);
            tag=s.transform.Find("Player name");
            face=rig.GetComponentsInChildren<SkinnedMeshRenderer>().First(o=>o.enabled&&o.name.Contains("_head."));
        }
        public void Shape(string name,float weight){
            var k=face.sharedMesh.GetBlendShapeIndex(name);
            if(k>=0)face.SetBlendShapeWeight(k,weight);
        }
        public void Grin(int type,float strength,float blink=0f){
            for(int i=1;i<=3;i++)Shape("happy_0"+i,i==type?strength:0);
            Shape("eyes_closed.01",blink);
        }
        static void BoneTo(Transform root,Transform child,Vector3 direction,float w){
            root.rotation=Quaternion.Slerp(Quaternion.identity,Quaternion.FromToRotation(child.position-root.position,direction),w)*root.rotation;
        }
        public void Wave(bool right,float u,float weight,float jump,float phase){
            var upper=Bone(right?HumanBodyBones.RightUpperArm:HumanBodyBones.LeftUpperArm);
            var forearm=Bone(right?HumanBodyBones.RightLowerArm:HumanBodyBones.LeftLowerArm);
            var wrist=Bone(right?HumanBodyBones.RightHand:HumanBodyBones.LeftHand);
            var mid=Bone(right?HumanBodyBones.RightMiddleProximal:HumanBodyBones.LeftMiddleProximal);
            var little=Bone(right?HumanBodyBones.RightLittleProximal:HumanBodyBones.LeftLittleProximal);
            var index=Bone(right?HumanBodyBones.RightIndexProximal:HumanBodyBones.LeftIndexProximal);
            Vector3 R=rig.transform.right*(right?1:-1),F=rig.transform.forward,U=Vector3.up;
            float wave=Sin(u*10.7f+phase);
            BoneTo(upper,forearm,R*.84f+U*(.52f+.33f*jump+.09f*Cos(u*5+phase))+F*.24f,weight);
            BoneTo(forearm,wrist,R*(.19f+.42f*wave)+U+F*.13f,weight);
            foreach(var finger in wrist.GetComponentsInChildren<Transform>()){
                if(finger==wrist||finger.name.Contains("_end")||!finger.name.StartsWith("CC_Base"))continue;
                var angles=finger.localEulerAngles;
                if(finger.name.Contains("Thumb")){angles.x*=.89f;angles.z=3;}
                else {angles.z=0;angles.x=0;}
                finger.localRotation=Quaternion.Slerp(finger.localRotation,Quaternion.Euler(angles),weight);
            }
            if(mid&&index&&little){
                Vector3 across=(index.position-little.position).normalized;
                Vector3 finger=(mid.position-wrist.position).normalized;
                Vector3 normal=Vector3.Cross(finger,across)*(right?1:-1);
                var a=Quaternion.LookRotation(normal,finger);
                var b=Quaternion.LookRotation(F+R*.12f,U+R*(.12f+.64f*Sin(u*10.7f+phase-.31f)));
                wrist.rotation=Quaternion.Slerp(wrist.rotation,b*Quaternion.Inverse(a)*wrist.rotation,weight);
            }
            if(jump>.001f){
                var shin=Bone(right?HumanBodyBones.LeftLowerLeg:HumanBodyBones.RightLowerLeg);
                shin.rotation=Quaternion.AngleAxis(32*jump,rig.transform.right)*shin.rotation;
            }
        }
    }
    PlayerTake[] filmCast;
    float[] heights=new float[4];
    void InitCast(){
        filmCast=stars.Select(s=>new PlayerTake(s)).ToArray();
        posePass=gameObject.AddComponent<TrailerPose>();
    }
    void FramePose(string tag,int n){
        if(filmCast==null)return;
        for(int i=0;i<4;i++){
            var a=filmCast[i];
            if(!stars[i].gameObject.activeSelf)continue;
            bool welcome=tag=="welcome",win=tag=="cheer";
            var timer=n/60f;
            if(welcome||win||tag=="portrait"){
                float weight=welcome?Ramp(-10,19,n-i*3)*(1-Ramp(175,226,n-i*3)):win?Ramp(139,187,n-i*3):1;
                a.head.rotation=Quaternion.AngleAxis(6f+4*heights[i],stars[i].transform.right)*a.head.rotation;
                a.Grin(3,88+8*heights[i]+4*Sin(timer*5+i),75*Max(0,1-Abs((n+i*44)%177-131)/4f));
                a.Wave(i>=2,timer,weight,heights[i],i*1.7f);
                if(win&&i==1)a.Wave(true,timer,weight*Ramp(165,192,n),0,1.78f);
            }
            if(tag=="solo"||tag=="toss")a.Grin(3,64);
            if(tag=="smile")a.Grin(1+n%3,100);
            // Plate in camera-facing space over this character's actual head. No cross-player stacking.
            float fade=welcome?1-Ramp(183,257,n):win?Ramp(72,141,n):1;
            if(tag=="solo"||tag=="toss"||tag=="smile")fade=0;
            if(tag=="steps"){StairContact(i,n);fade=.95f;}
            if(tag=="level"||tag=="summit")StairContact(i,n,tag=="level"?8.548f:12.792f);
            if(portrait){
                if(tag=="dog")fade=0;
                if(welcome||win||tag=="level")fade*=1.16f;
            }
            a.tag.localScale=Vector3.one*fade;
            a.tag.SetPositionAndRotation(a.head.position+Vector3.up*.12f+lens.transform.up*(.171f+.017f*(i==0?1:0)),lens.transform.rotation);
        }
    }
    IEnumerator Revised(){
        InitCast();
        var dog=FindAnyObjectByType<ShopDogController>();
        dog.enabled=false;var nav=dog.GetComponent<NavMeshAgent>();if(nav)nav.enabled=false;
        var align=dog.GetComponent<ShopDogGroundAlignment>();if(align)align.enabled=false;
        dog.transform.position=V(-3,.08f,2);
        if(filter=="smiles"){
            for(int i=0;i<4;i++){
                var h=filmCast[i].head;
                Aim(h.position+V(0,.084f,-.54f),h.position+V(0,.061f,0),38);
                for(int n=0;n<4;n++){
                        for(int j=0;j<8;j++){
                            filmCast[i].Grin(n,100);
                            yield return null;
                            filmCast[i].Grin(n,100);
                            if(j==6||j==7)Snap($"face{i}_{n}_{j}",0);
                        }
                    }
            }
            yield break;
        }
        if(filter!="single"){
            yield return Shot("welcome",420,(f,t)=>{
                float z=-10.47f+.026f*Min(f,213)+.003f*Max(0,f-213);
                for(int i=0;i<4;i++){
                    float u=Clamp01((f-27-13f*i)/47);
                    float v=Clamp01((f-117-9f*(3-i))/44);
                    float h=4*u*(1-u)+3.4f*v*(1-v);
                    heights[i]=h;
                    Actor(i,V(.22f+i*1.33f+.052f*Sin(i*2+t*5),.062f+h*.83f,z-.28f*Abs(i-1.5f)+.14f*Sin(i*2+t*6)),0);
                }
                float lift=Ramp(177,410,f),rise=Ramp(167,401,f);
                var cam=V(2.19f+.26f*Sin(t*PI*1.82f),1.34f+.29f*t,z+3.99f+.27f*Sin(t*5));
                var aim=V(2.2f,1.17f+.28f*Ramp(0,46,f),z-.13f);
                Aim(Mix(cam,V(2.18f,16.05f,-.7f),lift),Mix(aim,V(2.14f,3.48f,-6.15f),rise),48+26*lift);
            });
            if(filter=="welcome")yield break;
            yield return Shot("steps",150,(f,t)=>{
                for(int i=0;i<4;i++){
                    float z=(i<2?2.62f:.18f)+.033f*f;
                    Actor(i,V(1.67f+i%2*1.03f,.065f+4.244f*Clamp01((z-1.58f)/6.18f),z),0,true);
                }
                Aim(V(3.53f+2.05f*t,2.84f+3.73f*t,-2.83f+5.34f*t),V(2.21f,1.68f+3.39f*t,1.06f+5.14f*t),54);
            });
        }
        for(int i=0;i<4;i++)if(i!=2){Actor(i,V(-7,.06f,-9+i),0);stars[i].gameObject.SetActive(false);}
        Actor(2,V(2,.062f,-2),180);
        var set=map.Cards.Where(o=>shop.BotCanFetch(o.Key)).OrderBy(c=>c.Key).ToArray();
        var cards=set.Where(o=>!o.Value.UsesPsaSlab).Take(7).ToArray();
        cards[3]=set.First(o=>o.Value.UsesPsaSlab&&o.Value.IsJapanesePsa);
        cards[6]=set.First(o=>o.Value.UsesPsaSlab&&!o.Value.IsJapanesePsa);
        for(int n=0;n<7;n++)CoopCardFlights.ShowGround(cards[n].Value,V(1.45f+n*.17f,.095f,-2.74f+.18f*Cos(n*1.8f)),Quaternion.identity);
        yield return Shot("solo",165,(f,t)=>{
            if(f>=5&&(f-5)%20==0&&f<140){
                var item=cards[(f-5)/20]; stars[2].ReachFor(item.Value.transform.position,.235f);
                Check(shop.BotAction(3,CoopCardAction.Take,item.Key),"Mia pickup");
            }
            float a=Ramp(18,146,f);
            Aim(V(.51f+1.05f*t,1.17f+.31f*t,-3.91f+.36f*t),V(1.94f,.83f+.54f*a,-2.26f),55-10*a);
        });
        yield return Shot("toss",125,(f,t)=>{
            if(f>=9&&(f-9)%14==0&&f<105){
                var c=cards[6-(f-9)/14];
                stars[2].ReachFor(V(2.1f,1.48f,-4),.21f);
                Check(shop.BotThrow(3,c.Key,V(.22f*Sin(f),.16f,-1).normalized*PlayerCardHand.Instance.ThrowSpeed),"toss");
            }
            Aim(V(3.58f+.13f*t,1.18f+.28f*t,-3.76f-.84f*t),V(2,1.31f,-2.72f-.19f*t),50);
        });
    }
}
