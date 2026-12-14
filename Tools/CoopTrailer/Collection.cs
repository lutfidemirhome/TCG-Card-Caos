using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static UnityEngine.Mathf;

public partial class CoopShopQaPlayer{
    void PositionLead(Vector3 feet,Vector3 ahead){
        player.transform.SetPositionAndRotation(feet,Quaternion.LookRotation(new Vector3(ahead.x,0,ahead.z)));
    }
    IEnumerator Collection(){
        stars[0].gameObject.SetActive(false);
        var hand=PlayerCardHand.Instance;
        for(int i=1;i<4;i++)Actor(i,V(.24f+i*1.3f,.06f,1.2f+.32f*Cos(i)),180);
        MinorSkillProgress.Restore(new MinorSkillSaveRecord{unlockedSkillsMask=15});
        SkillProgress.Restore(new SkillSaveRecord{version=2,levels=new[]{10,5,9,9,8}});
        var packs=FindObjectsByType<WorldBoosterPack>().OrderBy(p=>p.transform.position.y).ThenBy(p=>p.transform.position.x).ToArray();
        if(filter=="pack"||filter=="test"){
            var pack=packs.OrderBy(p=>Vector3.Distance(p.transform.position,V(2,.1f,-3))).First();
            var pp=V(2.18f,.06f,-3.4f);
            PositionLead(pp,Vector3.forward);
            pack.SetGroundRestPosition(pp+V(0,.03f,1.01f));pack.SetGroundShowsBack(false);
            int reveal=-1;
            yield return Shot("pack",540,(f,t)=>{
                float up=Ramp(31,83,f);
                for(int i=1;i<=3;i++)Actor(i,V(-.21f+i*1.15f,.06f,2.7f-f*.009f+.35f*Cos(i)),180);
                Aim(pp+V(0,1.6f,0),pp+V(0,.04f+1.35f*up,1.01f+1.6f*up),60);
                if(f==24)Record("pickup pack "+hand.TryPickupPack(pack)+" "+pack.transform.position);
                if(f==84)Record("opening "+hand.TryOpenHeldPackFromInput());
                if(hand.IsAwaitingRevealCollect&&reveal==-1){Record("revealed "+f);reveal=f;}
                if(reveal>0&&f==reveal+53)hand.RequestRevealCollect();
            },false);
            if(filter=="pack"||filter=="test")yield break;
        }
        if(filter=="power"){
            var controller=FindAnyObjectByType<CardSkillController>();
            var prints=map.Cards.Values.Where(c=>!c.UsesPsaSlab&&c.Definition&&c.name.ToLowerInvariant().Contains("fire")&&CardShelfSeries.TryGetSeriesId(c.Definition,out _)).GroupBy(c=>{CardShelfSeries.TryGetSeriesId(c.Definition,out string series);return series;}).OrderByDescending(g=>g.Count()).First().OrderByDescending(c=>c.ShelfSlotNumber).ToArray();
            var start=V(2.17f,.061f,-4.75f);
            PositionLead(start,Vector3.forward);
            for(int i=0;i<prints.Length;i++)CoopCardFlights.ShowGround(prints[i],start+V((i%5-2)*.43f,.032f,.97f+i/5*.69f),Quaternion.identity);
            yield return Shot("power",570,(f,t)=>{
                float up=Ramp(49,110,f)-Ramp(199,252,f)+Ramp(369,420,f);
                float yaw=Sin(t*PI*3)*.36f;
                for(int i=1;i<=3;i++)Actor(i,V(.3f+i*1.21f,.06f,-9.38f),0);
                Aim(start+V(0,1.6f,0), start+V(yaw*1.43f,.04f+1.12f*up,1.32f+1.82f*up),60);
                if(f==17||f==40)Record("take "+hand.TryPickup(prints[f==17?1:0]));
                void Use(CardSkill skill){Record(f+" "+skill+" "+controller.Activate((int)skill)+" in hand "+hand.OccupiedHandSlots);}
                if(f==92) Use(CardSkill.ShelfGuide);
                if(f==165) Use(CardSkill.Insight);
                if(f==266) Use(CardSkill.Assemble);
                if(f==406) Use(CardSkill.Sort);
                if(f==476) Use(CardSkill.Autoshelving);
            },true);
            yield break;
        }
        var plan=PlanDisplays(map,packs);
        var assignments=plan.Where(k=>map.Cards.ContainsKey(k.Key)).ToDictionary(k=>k.Value,k=>map.Cards[k.Key]);
        var levels=assignments.Keys.OfType<CardShelfSlot>().GroupBy(x=>x.transform.parent).Where(g=>g.Count()>=8&&g.Count()==g.Key.GetComponentsInChildren<CardShelfSlot>().Length&&Abs(g.First().transform.position.y-1.34f)<.5f&&g.First().transform.position.z>9f).OrderBy(g=>g.Key.position.x).ToArray();
        var psas=assignments.Keys.OfType<PsaCabinetSlot>().GroupBy(x=>x.GetComponentInParent<PsaCabinet>()).Where(g=>g.Key).OrderBy(g=>g.Average(v=>v.transform.position.x)).ToArray();
        Record("complete regular candidates "+levels.Length+" psa "+psas.Length+" "+string.Join(" / ",psas.Take(5).Select(x=>x.Count()+" "+x.Key.transform.position+" "+x.Key.transform.forward)));
        var use=new List<Component>();
        foreach(var row in levels.GroupBy(g=>g.Key.parent).Select(g=>g.First()).OrderBy(g=>Abs(g.Average(x=>x.transform.position.x)-5.4f)).Take(4)){
            var line=row.OrderBy(x=>x.transform.position.x).ToArray();
            use.Add(line[line.Length/2]);
        }
        foreach(bool jp in new[]{false,true}){
            var target=psas.SelectMany(p=>p).Where(c=>assignments[c].IsJapanesePsa==jp&&!use.Any(x=>x.GetComponentInParent<PsaCabinet>()==c.GetComponentInParent<PsaCabinet>())).OrderBy(c=>Vector3.ProjectOnPlane(c.transform.position-c.GetComponentInParent<PsaCabinet>().transform.position,c.transform.forward).magnitude*100+Vector3.Distance(c.transform.position,V(2.2f,1,-4))).First();
            use.Add(target);
        }
        var updated=new HashSet<CardShelf>();
        foreach(var pair in assignments){
            if(use.Contains(pair.Key))continue;
            var p=pair.Key.transform.position;
            if(p.y>3.3f)continue;
            map.Slots[map.SlotIds[pair.Key]].Restore(pair.Value,updated);
        }
        foreach(var shelf in updated)CabinetSignCompleteOverlay.Refresh(shelf);
        for(int w=0;w<24;w++){shop.Tick();yield return null;}
        int k=0;
        foreach(var target in use){
            var card=assignments[target];bool slab=card.UsesPsaSlab;
            var spot=map.Slots[map.SlotIds[target]].Position;
            Vector3 outward=target.transform.forward;
            if(slab){
                var cab=target.GetComponentInParent<PsaCabinet>();
                var center=cab.GetComponentsInChildren<PsaCabinetSlot>().Aggregate(Vector3.zero,(a,b)=>a+b.transform.position)/cab.GetComponentsInChildren<PsaCabinetSlot>().Length;
                outward=target.transform.forward;((PsaCabinetSlot)target).GetPlacementPose(out _,out var rot);Record("psa "+spot+" center "+center+" rot "+rot.eulerAngles+" anchor "+target.transform.forward);
            }
            outward.y=0;outward.Normalize();
            var side=Vector3.Cross(Vector3.up,outward);
            var foot=spot+outward*1.32f;foot.y=.061f;
            var ground=foot-outward*.65f+V(0,.05f,0);
            var view=foot+V(0,1.49f,0);
            PositionLead(foot,-outward);
            CoopCardFlights.ShowGround(card,ground,Quaternion.identity);
            string label=slab?(card.IsJapanesePsa?"japan":"slab"):"line"+k;
            Record(label+" "+card.name+" at "+spot+" facing "+outward+" correct "+map.Slots[map.SlotIds[target]].CorrectFor(card));
            yield return Shot(label,304,(f,t)=>{
                float up=Ramp(43,105,f), push=Ramp(130,186,f),wide=Ramp(194,297,f);
                var cam=Mix(view+side*.12f,spot+outward*((slab?.79f:.84f)+wide*.78f)+V(0,.13f+.1f*wide,0)+side*(-.10f-.21f*wide),push);
                var at=Mix(ground+side*.04f,spot+V(0,slab?.068f:.062f,0),up);
                Aim(cam,at,57-8*up-6*push+10*wide);
                if(f==30)Record("hand pickup "+hand.TryPickup(card));
                if(f==142)Record("placement "+shop.RequestShelf(card,target));
            },k==1);
            Record("delivered "+(map.Slots[map.SlotIds[target]].Occupant==card));
            k++;
        }
        yield return Shot("wall",245,(f,t)=>{
            float x=4.67f+t*5.3f;
            Aim(V(x,1.25f+.57f*t,8.36f),V(x+1.45f-.92f*t,1.48f,9.75f),58);
        });
    }
}
