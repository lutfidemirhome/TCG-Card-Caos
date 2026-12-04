using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public static class CabinetTutorialBuilder
{
    public const string Path = "Assets/Resources/UI/CabinetTutorial/CabinetTutorial.prefab";
    const string Art = "Assets/UI/CabinetTutorial/";
    [MenuItem("TCG Card Chaos/UI/Rebuild Cabinet Tutorial")]
    public static void Build()
    {
        Directory.CreateDirectory("Assets/Resources/UI/CabinetTutorial");
        var root = Rect("CabinetTutorial", null, Vector2.zero, Vector2.zero);
        Stretch(root);
        var panel = Rect("Panel", root, Vector2.zero, Vector2.zero); Stretch(panel);
        MenuAlbumArt.Dim(panel.gameObject.AddComponent<Image>());
        var body = Rect("Body", panel, Vector2.zero, new Vector2(1536, 984));
        MenuAlbumArt.ApplyCover(body.gameObject.AddComponent<Image>(), "Album", 2f);
        Text(body,"Title",new Vector2(0,438),new Vector2(298,68),48,"tutorial.cabinet.title").textWrappingMode = TextWrappingModes.NoWrap;
        Text(body,"NormalTitle",new Vector2(-365,344),new Vector2(625,62),40,"tutorial.cabinet.normal.title");
        Text(body,"GradedTitle",new Vector2(365,344),new Vector2(625,62),40,"tutorial.cabinet.graded.title");
        var normal = Text(body,"NormalText",new Vector2(-365,185),new Vector2(620,244),25,"tutorial.cabinet.normal.text");
        normal.alignment = TextAlignmentOptions.TopLeft;
        var graded = Text(body,"GradedText",new Vector2(365,185),new Vector2(620,244),25,"tutorial.cabinet.graded.text");
        graded.alignment = TextAlignmentOptions.TopLeft;
        MakeImage(body,"NormalCardsGuide",new Vector2(-365,-134),new Vector2(571,384),"NormalCardsGuide.png",true);
        MakeImage(body,"GradedCardsGuide",new Vector2(365,-134),new Vector2(571,384),"GradedCardsGuide.png",true);
        var button = Rect("Continue",body,new Vector2(0,-418),new Vector2(312,74));
        var buttonImage = button.gameObject.AddComponent<Image>(); MenuAlbumArt.Apply(buttonImage, "Lime", 2f);
        var click = button.gameObject.AddComponent<Button>(); click.targetGraphic = buttonImage;
        SkillPanelButtonFeedback.Ensure(click);
        var label = Text(button,"Label",Vector2.zero,new Vector2(278,58),36,"tutorial.cabinet.close");
        label.fontSharedMaterial = label.font.material; // Same preset as the pause menu Resume label.
        root.gameObject.AddComponent<CabinetTutorialView>();
        PrefabUtility.SaveAsPrefabAsset(root.gameObject,Path);
        Object.DestroyImmediate(root.gameObject);
        Debug.Log("[Cabinet Tutorial] Two-column illustrated tutorial rebuilt.");
    }
    static Sprite Sprite(string file) => AssetDatabase.LoadAssetAtPath<Sprite>(Art + file);
    static Image MakeImage(Transform parent,string name,Vector2 pos,Vector2 size,string file,bool aspect=false)
    {
        var image=Rect(name,parent,pos,size).gameObject.AddComponent<Image>();
        image.sprite=Sprite(file);image.preserveAspect=aspect;image.raycastTarget=false;return image;
    }
    static RectTransform Rect(string name,Transform parent,Vector2 pos,Vector2 size)
    {
        var r=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
        r.SetParent(parent,false);r.anchorMin=r.anchorMax=r.pivot=new Vector2(.5f,.5f);r.anchoredPosition=pos;r.sizeDelta=size;return r;
    }
    static void Stretch(RectTransform r) { r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.offsetMin=r.offsetMax=Vector2.zero; }
    static TMP_Text Text(Transform parent,string name,Vector2 pos,Vector2 size,float fontSize,string key)
    {
        var text=Rect(name,parent,pos,size).gameObject.AddComponent<TextMeshProUGUI>();
        text.font=UiMenuFont.Font;text.color=Color.white;text.fontSize=fontSize;
        text.fontSharedMaterial=UiMenuFont.OutlineThin;
        text.enableAutoSizing=true;text.fontSizeMax=fontSize;text.fontSizeMin=18;
        text.alignment=TextAlignmentOptions.Center;text.raycastTarget=false;
        text.gameObject.AddComponent<LocalizedText>().SetKey(key);return text;
    }
}
