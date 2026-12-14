using System;
using System.IO;
using System.Linq;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Rendering;
using UnityEngine.AI;
using static UnityEngine.Mathf;

public partial class CoopShopQaPlayer
{
    public static readonly string[] Cast={"Ava","Liam","Mia","Noah"};
    int rate,step;
    bool portrait;
    string filter;
    Camera lens;
    CoopShopCards shop;
    CoopShopLayout map;
    CoopAvatarView[] stars;
    FirstPersonController player;
    RenderTexture film;
    Texture2D shot;
    static Vector3 V(float x,float y,float z)=>new Vector3(x,y,z);
    static Vector3 Mix(Vector3 a,Vector3 b,float t)=>Vector3.LerpUnclamped(a,b,t);
    void Aim(Vector3 p,Vector3 at,float fov=57){
        if(portrait)FramePortrait(ref p,ref at,ref fov);
        lens.transform.SetPositionAndRotation(p,Quaternion.LookRotation(at-p));lens.fieldOfView=fov;
    }
    void Overlay(ScriptableRenderContext context,Camera rendered){
        if(rendered!=lens)return;
        var list=context.CreateUIOverlayRendererList(lens,UISubset.UIToolkit_UGUI);
        using var cmds=new CommandBuffer();
        cmds.SetRenderTarget(film);cmds.ClearRenderTarget(RTClearFlags.DepthStencil,Color.clear,1,0);
        cmds.DrawRendererList(list);context.ExecuteCommandBuffer(cmds);context.Submit();
    }
    void Snap(string label,int n,bool hud=false,bool preview=false){
        if(n%step!=0)return;
        if(filter=="end2"&&label=="sync"&&!portrait)return;
        if(portrait){
            if(label=="line0"||label=="japan"||label=="victory"||label=="vista")return;
            if(label=="line1"||label=="power")hud=Argument("-tr-hud")=="yes";
            if(label=="sync"){
                foreach(var star in stars){
                    var tag=star.transform.Find("Player name");
                    var point=lens.WorldToViewportPoint(tag.position);
                    tag.localScale=Vector3.one*Ramp(.085f,.145f,Min(point.x,1-point.x));
                }
            }
        }
        if((step==1 && Argument("-tr-pixels")=="1440")||portrait){
            (int first,int length)=label switch {
                "race"=>(17,150),"gallery"=>(78,120),"line0"=>(116,90),"gather"=>(48,120),"fan"=>(54,90),
                "fit"=>(21,300),"pack"=>(11,420),"line1"=>(13,210),"slab"=>(13,210),"japan"=>(103,120),
                "line2"=>(136,60),"wall"=>(91,90),"power"=>(131,330),"relay"=>(13,120),"stairs"=>(40,150),
                "level"=>(63,120),"summit"=>(27,90),"dog"=>(21,180),"sync"=>(81,180),"vista"=>(100,90),
                "victory"=>(76,180),"close"=>(20,135),"cheer"=>(0,315),"solo"=>(4,150),"toss"=>(2,120),_=>(0,9999)};
            if(n<first-3||n>=first+length+3)return;
        }
        if(!film){
            int height=int.Parse(Argument("-tr-pixels")??"1440");
            film=new RenderTexture(portrait ? height*9/16 : height*16/9,height,24,RenderTextureFormat.ARGB32);
            lens.aspect=portrait ? 9f/16f : 16f/9f;
            shot=new Texture2D(film.width,film.height,TextureFormat.RGB24,false);
            Record($"rendering {film.width}x{film.height} @ {rate} step {step} {SystemInfo.graphicsDeviceName}");
        }
        if(hud)Canvas.ForceUpdateCanvases();
        if(preview)foreach(var c in FindObjectsByType<Camera>())if(c!=lens&&c.targetTexture)RenderPipeline.SubmitRenderRequest(c,new RenderPipeline.StandardRequest{destination=c.targetTexture});
        if(label=="sync"||label=="slab"||label=="japan")foreach(var glow in FindObjectsByType<CabinetCompletionEffect>())if(glow.isActiveAndEnabled)Invoke(glow,"LateUpdate");
        var prev=RenderTexture.active;
        if(hud)RenderPipelineManager.endCameraRendering+=Overlay;
        RenderPipeline.SubmitRenderRequest(lens,new RenderPipeline.StandardRequest{destination=film});
        if(hud)RenderPipelineManager.endCameraRendering-=Overlay;
        RenderTexture.active=film;
        shot.ReadPixels(new Rect(0,0,film.width,film.height),0,0,false);
        File.WriteAllBytes(ResultPath($"{label}_{n:D4}.jpg"),shot.EncodeToJPG(98));
        RenderTexture.active=prev;
    }
    string rolling;int frameOfCue;
    void NoteSound(string audioKey){if(rolling!=null)File.AppendAllText(ResultPath("sound.tsv"),rolling+"\t"+frameOfCue+"\t"+audioKey+"\n");}
    IEnumerator Shoot(){
        GameSoundEffects.CueRequested+=NoteSound;
        rate=int.Parse(Argument("-tr-rate"));step=int.Parse(Argument("-tr-step"));filter=Argument("-tr-filter");
        portrait=Argument("-tr-portrait")=="yes";
        Localization.SetLanguage(GameLanguage.English);
        yield return null;
        if(filter=="menu"){yield return Fashion();yield break;}
        yield return Enter("coop");
        BeginPhase("director",1700);
        QualitySettings.vSyncCount=0; QualitySettings.anisotropicFiltering=AnisotropicFiltering.ForceEnable; QualitySettings.globalTextureMipmapLimit=0; Application.targetFrameRate=-1; Time.captureFramerate=rate;
        var company=FindAnyObjectByType<CoopBotShop>();company.enabled=false;
        shop=CoopShopCards.Active;map=shop.BotLayout;
        player=FindAnyObjectByType<FirstPersonController>();player.enabled=false;
        player.GetComponent<CharacterController>().enabled=false;
        lens=Camera.main;
        if(portrait)PreparePortrait();
        Record($"player {player.transform.position} camera {lens.transform.position} {lens.transform.eulerAngles} {lens.fieldOfView} slots {map.Slots.Count}");
        var lead=new GameObject("Lead").AddComponent<CoopAvatarView>();
        stars=new[]{lead}.Concat(company.GetComponentsInChildren<CoopAvatarView>().OrderBy(a=>a.name)).ToArray();
        for(int i=0;i<4;i++){
            var s=stars[i];var nav=s.GetComponent<NavMeshAgent>(); if(nav)nav.enabled=false;
            s.transform.SetPositionAndRotation(V(.53f+i*1.08f,.06f,-1),Quaternion.Euler(0,180,0));
            var style=new CoopWardrobe().With(CoopStyleSlot.Hair,new[]{9,30,31,4}[i]);
            if(i==1)style=style.With(CoopStyleSlot.HairColor,1);
            if(i==3)style=style.With(CoopStyleSlot.Glasses,1).With(CoopStyleSlot.GlassesColor,1).With(CoopStyleSlot.HairColor,2);
            s.Configure(CoopAppearance.Encode(i,(i==0||i==3)?1:0),wardrobe:style);s.WalkingSpeed=player.WalkingSpeed;
            s.SetPlayerName(Cast[i],CoopPlayerColors.For((ulong)i+1,new ulong[]{1,2,3,4}),(ulong)i+1);
        }
        for(int j=0;j<15;j++){shop.Tick();yield return null;}
        if(filter=="pov3"){yield return FirstPersonCards();Record("end capture");yield break;}
        if(filter=="stair3"){yield return ThirdStaircase();Record("end capture");yield break;}
        if(filter=="upper3"){InitCast();MeasureCast();yield return Ensemble();Destroy(soleShape);Record("end capture");yield break;}
        if(filter=="checkarm"){InitCast();yield return Shot("welcome",68,(f,t)=>{for(int i=0;i<4;i++)Actor(i,V(.2f+i*1.31f,.06f,-8+f*.02f),0);Aim(V(2.2f,1.5f,-4+f*.02f),V(2.2f,1.2f,-8+f*.02f),48);});}else if(filter=="smiles"||filter=="welcome"||filter=="team2"||filter=="single")yield return Revised();else if(filter=="end2"||filter=="finish"||filter=="sync")yield return Finale();else if(filter=="display"||filter=="pack"||filter=="power"||filter=="test")yield return Collection();else if(filter=="team"||filter=="race") yield return Ensemble();else if(filter=="styles"){
            for(int k=0;k<9;k++){
                for(int i=0;i<4;i++){
                    var look=new CoopWardrobe().With(CoopStyleSlot.Hair,k*4+i+1>32?0:k*4+i+1);
                    stars[i].Configure(CoopAppearance.Encode(i,k==8?1:0),wardrobe:look);
                }
                Aim(V(2.15f,1.62f,-4.0f),V(2.15f,1.38f,-1),43);
                for(int j=0;j<5;j++)yield return null; Snap("hair"+k,0);
            }
        }else yield return Survey();
        Record("end capture");
    }
    IEnumerator Fashion(){
        BeginPhase("wardrobe");while (!VisibleButtons().Any(b=>b.name=="Button_Coop")) yield return null;Time.captureFramerate=rate;QualitySettings.vSyncCount=0;Application.targetFrameRate=-1;
        lens=Camera.main;
        VisibleButtons().First(b=>b.name=="Button_Coop").onClick.Invoke();
        for(int j=0;j<6;j++)yield return null;
        var lobby=FindAnyObjectByType<CoopLobbyPanel>();Invoke(lobby,"OpenWardrobe");
        for(int j=0;j<16;j++)yield return null;
        Button[] Parts()=>lobby.GetComponentsInChildren<Button>().Where(b=>b.isActiveAndEnabled&&b.IsInteractable()).ToArray();
        for(int i=0;i<360;i++){
            if(i==43||i==75||i==107)Parts().First(b=>Caption(b)=="›").onClick.Invoke();
            if(i==140)Parts().First(b=>b.name=="Customize character").onClick.Invoke();
            if(i%30==0) Record(i+":"+string.Join(",",Parts().Select(b=>b.name)));
            if(i==158||i==172||i==186)Parts().First(b=>b.name=="Next Hair")?.onClick.Invoke();
            if(i==200)Invoke(lobby,"SelectCategory",1);
            if(i==216||i==232||i==248)Invoke(lobby,"ChangePart",0,1);
            if(i==264)Invoke(lobby,"SelectCategory",2);
            if(i==276||i==292||i==308)Invoke(lobby,"ChangePart",0,1);
            var orbit=GameObject.Find("Portrait orbit");
            if(orbit)orbit.transform.localRotation=Quaternion.Euler(0,27*Sin(i*.028f),0);
            yield return null;
            Snap("fit",i,true,true);
        }
    }
    IEnumerator Survey(){
        File.WriteAllLines(ResultPath("slots.tsv"),map.SlotIds.Keys.Select(s=>$"{s.GetType().Name}\t{s.transform.position:F3}\t{s.transform.forward:F2}\t{s.name}\t{s.transform.parent?.name}\t{s.transform.parent?.parent?.name}"));
        var dog=FindAnyObjectByType<ShopDogController>();Record("dog "+dog.transform.position);
        var pos=new[]{V(2.2f,1.4f,-4.3f),V(2,3,-6),V(2,3,3),V(2,5,8),V(-8,10,2),V(12,14,4),V(-6,7,6),V(5,2,-7),V(2,1,-2)};
        var aim=new[]{V(2.2f,1.1f,-1),V(2,1,1),V(2,1,-4),V(2,2,-2),V(3,7,2),V(1,6,-3),V(2,4,4),V(1,1,0),V(2,5,4)};
        for(int i=0;i<pos.Length;i++){
            Aim(pos[i],aim[i],i==0?48:70);for(int j=0;j<4;j++)yield return null;Snap("probe"+i,0,i==1);
        }
    }
}
