using System;
using System.Linq;
using System.Collections;
using UnityEngine;
using static UnityEngine.Mathf;

public partial class CoopShopQaPlayer {
    IEnumerator FirstPersonCards(){
        foreach (var avatar in stars) avatar.gameObject.SetActive(false);
        var dog=FindAnyObjectByType<ShopDogController>();
        if(dog)dog.gameObject.SetActive(false);
        var hand=PlayerCardHand.Instance;
        Vector3 origin=V(2.2f,.061f,-5.1f);
        PositionLead(origin,Vector3.forward);
        var available=map.Cards.Where(pair=>shop.BotCanFetch(pair.Key)).OrderBy(x=>x.Key).Select(pair=>pair.Value).ToArray();
        var cards=available.Where(c=>!c.UsesPsaSlab&&c.name.Contains("rare")).Take(7).ToArray();
        cards[2]=available.First(c=>c.UsesPsaSlab&&c.IsJapanesePsa);
        cards[5]=available.First(c=>c.UsesPsaSlab&&!c.IsJapanesePsa);
        for(int i=0;i<cards.Length;i++){
            var ground=origin+V((i-3)*.262f,.052f,1.27f+.19f*Cos(i*PI)+.067f*i);
            CoopCardFlights.ShowGround(cards[i],ground,Quaternion.Euler(0,-16+5*i,0));
        }
        yield return Shot("solo",165,(f,t)=>{
            float pan=Ramp(-19,143,f), raise=Ramp(107,171,f);
            Aim(origin+V(-.21f+.41f*pan,1.60f+.011f*Sin(t*PI*3),.24f*t),
                origin+V(-.95f+1.92f*pan,.062f+.47f*raise,1.33f+.33f*pan+.68f*raise),57);
            if(f>=5&&(f-5)%20==0&&f<=125){
                var card=cards[(f-5)/20];
                Check(hand.TryPickup(card),"FPS take "+card.name);
                Record($"pickup {f} {card.name} {hand.OccupiedHandSlots}");
            }
        });
        Check(hand.OccupiedHandSlots==7,"Seven cards collected");
        yield return Shot("toss",125,(f,t)=>{
            float pan=Ramp(-14,115,f);
            Aim(origin+V(-.14f+.23f*pan,1.60f,.29f+.44f*t),
                origin+V(-1.52f+3.07f*pan,1.74f+.42f*Sin(t*PI)-.92f*Ramp(83,134,f),4.78f),60);
            if(f>=9&&(f-9)%14==0&&f<=93){
                Check(hand.TryDropSelectedCard(),"FPS card throw");
                Record($"throw {f} {hand.OccupiedHandSlots}");
            }
        });
        Check(hand.OccupiedHandSlots==0,"All seven cards thrown");
    }
}
