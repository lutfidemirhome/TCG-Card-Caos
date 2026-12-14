using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

public partial class CoopShopQaPlayer {
    readonly float[] stair=new float[10001];
    readonly SkinnedMeshRenderer[] footwear=new SkinnedMeshRenderer[4];
    readonly List<Vector3> solePoints=new List<Vector3>();
    Mesh soleShape;
    float Surface(float z)=>stair[Clamp(RoundToInt(z*1000),0,10000)];
    float BodyHeight(float z){
        float y=0;
        for(int k=-9;k<=9;k++)y+=Surface(z+k*.0103f);
        return y/19;
    }
    float Clearance(int i,float deck){
        var shoe=footwear[i];
        shoe.BakeMesh(soleShape,false);
        soleShape.GetVertices(solePoints);
        var m=Matrix4x4.TRS(shoe.transform.position,shoe.transform.rotation,Vector3.one);
        float bottom=99;
        foreach(var vertex in solePoints){
            var p=m.MultiplyPoint3x4(vertex);
            bottom=Min(bottom,p.y-(deck>0?deck:Surface(p.z)));
        }
        return bottom;
    }
    readonly float[] grounding=new float[4];
    void StairContact(int i,int frame,float deck=0){
        if(!soleShape)return;
        float raw=Clearance(i,deck);
        // Correct the residual from the animated shoe mesh after the gameplay IK pass.
        // Apply to the skeleton, leaving the next frame's locomotion sample unchanged.
        float lift=Max(.002f-raw,MoveTowards(grounding[i],0,.006f));
        grounding[i]=lift;
        filmCast[i].Bone(HumanBodyBones.Hips).position+=Vector3.up*lift;
        if(frame<0)return;
        var pos=stars[i].transform.position;
        float verified=Clearance(i,deck);
        File.AppendAllText(ResultPath(deck>0?rolling+"-contact.tsv":"contact.tsv"),FormattableString.Invariant($"{frame}\t{i}\t{pos.z:F4}\t{pos.y:F4}\t{verified:F5}\t{raw:F5}\n"));
    }
    void MeasureCast(){
        soleShape=new Mesh();
        for(int i=0;i<4;i++){
            var shoes=filmCast[i].rig.GetComponentsInChildren<SkinnedMeshRenderer>().Where(x=>x.enabled&&x.name.StartsWith("shoe",StringComparison.OrdinalIgnoreCase)).ToArray();
            Check(shoes.Length>0,"Footwear "+i);
            footwear[i]=shoes[0];
        }
    }
    IEnumerator ThirdStaircase(){
        InitCast();
        foreach(var a in stars)a.gameObject.SetActive(true);
        var area=FindAnyObjectByType<ShopDogArea>();
        var dog=FindAnyObjectByType<ShopDogController>();if(dog)dog.gameObject.SetActive(false);
        // Sample the actual steps. Bridge the tiny gap between the stringer and the deck.
        for(int j=0;j<stair.Length;j++){
            var z=.001f*j;
            float approx= .06f+4.244f*Clamp01((z-3.48f)/3.307f);
            if(!area.TryFootHeight(V(2.17f,0,z),approx,out stair[j]))stair[j]=stair[Max(0,j-1)];
        }
        Record($"Floor {Surface(2)} at 5 {Surface(5)} deck {Surface(8)}");
        Check(Abs(Surface(8)-4.304f)<.01f,"Stair landing");
        MeasureCast();
        yield return Shot("steps",270,(f,t)=>{
            for(int i=0;i<4;i++){
                float start=i<2?3.14f:1.18f;
                float z=start+(i<2?.0207f:.0238f)*f-(i%2)*.156f;
                Actor(i,V(1.705f+i%2*.945f,BodyHeight(z),z),0);
            }
            float rise=Ramp(3,244,f);
            Aim(V(3.62f+1.95f*Sin(t*PI*.63f),2.78f+4.6f*rise,-1.91f+6.58f*t-.62f*Sin(t*PI)),
                V(2.17f,1.22f+4.10f*rise,2.44f+5.51f*t),55);
        },false,38);
        Destroy(soleShape);
    }
}
