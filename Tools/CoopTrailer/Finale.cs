using System;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using static UnityEngine.Mathf;

public partial class CoopShopQaPlayer{
    IEnumerator Finale(){
        var packs=FindObjectsByType<WorldBoosterPack>();
        var plan=PlanDisplays(map,packs);
        var targets=new[]{-5.18f,-3.62f,-1.75f,1.02f}.Select(z=>plan.Where(a=>map.Cards.ContainsKey(a.Key)&&a.Value is CardShelfSlot&&a.Value.transform.position.x< -9f).OrderBy(a=>Vector3.Distance(a.Value.transform.position,V(-9.65f,1.35f,z))).First()).ToArray();
        var signs=new HashSet<CardShelf>();
        foreach(var item in plan){
            if(targets.Any(p=>p.Key==item.Key))continue;
            var slot=map.Slots[map.SlotIds[item.Value]];
            var c=map.Resolve(item.Key,slot.Position);
            slot.Restore(c,signs);
        }
        foreach(var p in packs) if(map.PackId(p,out var g))map.ConsumePack(g);
        foreach(var s in signs) CabinetSignCompleteOverlay.Refresh(s);
        var dog=FindAnyObjectByType<ShopDogController>();dog.enabled=false;
        var nav=dog.GetComponent<NavMeshAgent>();if(nav)nav.enabled=false;
        var align=dog.GetComponent<ShopDogGroundAlignment>();if(align)align.enabled=false;
        dog.transform.position=V(4.3f,.08f,-2);
        for(int i=0;i<4;i++){
            var target=targets[i];
            var pos=target.Value.transform.position;
            Record("finale "+i+" "+pos+" "+map.Cards[target.Key].name);
            Actor(i,V(-8.34f,.06f,pos.z-.22f),-78);
            if(i>0)CoopCardFlights.ShowGround(map.Cards[target.Key],V(-8.98f,.09f,pos.z+.14f),Quaternion.identity);
        }
        for(int i=0;i<28;i++){shop.Tick();yield return null;}
        yield return Shot("sync",266,(f,t)=>{
            for(int i=1;i<4;i++){
                var target=targets[i];
                var c=map.Cards[target.Key];
                if(f==7+16*i){
                    stars[i].ReachFor(c.transform.position,.3f);
                    Check(shop.BotAction((ulong)i+1,CoopCardAction.Take,target.Key),"crew take "+i);
                }
                if(f==89+34*i){
                    stars[i].ReachFor(target.Value.transform.position,.32f);
                    Check(shop.BotAction((ulong)i+1,CoopCardAction.Shelve,target.Key,map.SlotIds[target.Value]),"crew place "+i);
                }
            }
            float slide=Ramp(111,258,f);
            float z=-4.30f+5.92f*slide;
            Aim(V(-7.14f+.12f*Cos(t*PI),1.95f+.52f*Sin(t*PI),z-1.48f),V(-9.52f,1.26f,z+.15f),60);
        });
        foreach(var item in targets.Skip(1))Check(map.Slots[map.SlotIds[item.Value]].Occupant==map.Cards[item.Key],"shelf seat");
        if(filter=="sync")yield break;var last=targets[0];map.Slots[map.SlotIds[last.Value]].Restore(map.Cards[last.Key],signs);
        Record("seated "+map.Slots.Values.Count(s=>s.Occupant));
        if(filter=="end2"){
            InitCast();
            yield return Shot("cheer",357,(f,t)=>{
                float enter=Ramp(-6,203,f);
                float z=-2.14f-1.08f*Ramp(79,199,f);
                for(int i=0;i<4;i++){
                    float a=Clamp01((f-183-6*i)/49f), b=Clamp01((f-262-4*(3-i))/44f);
                    float peak=4*a*(1-a)+3.65f*b*(1-b);
                    heights[i]=peak;
                    Actor(i,V(.21f+i*1.31f,.062f+peak*.77f,z+.10f*Cos(i*2.06f)),180+(i-1.5f)*4.1f);
                }
                if(f==-22||f==177||f==247)dog.ApplyAnimation((byte)(f==177?6:0),0,1,WrapMode.Loop);
                dog.transform.SetPositionAndRotation(V(2.16f,.08f,-4.02f),Quaternion.Euler(0,180,0));
                var eye=Mix(V(2.21f,15.87f,-9.25f),V(2.2f,1.48f,-7.41f),enter);
                eye+=V(.56f*Sin(t*PI*2),0,-.26f*Sin(t*PI));
                Aim(eye,Mix(V(2.1f,3.17f,-.92f),V(2.16f,1.39f,z),enter),72-24*enter);
            });
            if(portrait)yield return Shot("close",160,(f,t)=>{
                Aim(V(1.9f+1.3f*t,4.33f+1.5f*t,-9.8f-1.4f*t),V(2.18f,3.34f,1),69);
            });
            yield break;
        }
        yield return Shot("vista",264,(f,t)=>{
            for(int i=0;i<4;i++)Actor(i,V(.16f+i*1.31f,.062f,-5.95f+f*.023f+.61f*Sin(i*2.09f)),0);
            Aim(V(1.05f+2.61f*t,1.39f+10.61f*t,-10.5f+6.12f*t),V(2.18f,1.6f+3.55f*t,1.75f+1.98f*t),66);
        });
        yield return Shot("victory",270,(f,t)=>{
            float z=.75f-3.31f*Ramp(-16,155,f);
            for(int i=0;i<4;i++){
                float jump=Clamp01((f-143-9f*i)/46f);
                Actor(i,V(.08f+i*1.37f,.062f+3.96f*jump*(1-jump),z+.3f*Cos(i*2.06f)),180+(i-1.5f)*6);
            }
            if(f==-22||f==149)dog.ApplyAnimation((byte)(f<0?2:6),0,1,WrapMode.Loop);
            dog.transform.SetPositionAndRotation(V(2.1f,.08f,z-.94f),Quaternion.Euler(0,180,0));
            Aim(V(2.09f+.94f*Cos(t*PI),.82f+.57f*t,z-4.04f-1.8f*t),V(2.15f,1.16f+.34f*Ramp(100,162,f),z),46);
        });
        yield return Shot("close",248,(f,t)=>{
            Aim(V(1.9f+1.3f*t,4.33f+1.5f*t,-9.8f-1.4f*t),V(2.18f,3.34f,1),59);
        });
    }
}
