using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class CoopSkillUpgradeNotice : MonoBehaviour
{
    const float Duration = 4.5f;
    const float FadeIn = .16f;
    const float FadeOut = .25f;
    readonly Queue<(string name, Color color, int skill, int level)> pending = new();
    (string name, Color color, int skill, int level) current;
    CanvasGroup group;
    Image accent, icon;
    TMP_Text author, message;
    float elapsed;

    internal static void Show(ulong actor, int skill, int level)
    {
        var roster = CoopSession.ShopRoster;
        if (!CoopSession.InShop || roster == null || actor == roster.LocalId ||
            skill < 0 || skill >= SkillCatalog.Count || level < 2 || level > SkillCatalog.MaxLevel(skill)) return;

        for (int i = 0; i < roster.Players.Count && i < roster.Members.Count; i++)
        {
            if (roster.Players[i] != actor) continue;
            var hud = FindAnyObjectByType<InGameHudView>(FindObjectsInactive.Include);
            if (!hud) return;
            var view = hud.GetComponentInChildren<CoopSkillUpgradeNotice>(true);
            if (!view) view = Create(hud.transform);
            view.pending.Enqueue((CoopSession.SingleLineName(roster.Members[i]), CoopPlayerColors.For(actor, roster.Players), skill, level));
            if (!view.gameObject.activeSelf) view.Next();
            return;
        }
    }

    static CoopSkillUpgradeNotice Create(Transform hud)
    {
        var panel = new GameObject(nameof(CoopSkillUpgradeNotice), typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
        panel.SetActive(false);
        var rect = (RectTransform)panel.transform;
        rect.SetParent(hud, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, .5f);
        rect.anchoredPosition = Vector2.left * 16f;
        rect.sizeDelta = new Vector2(438f, 112f);
        var background = panel.GetComponent<Image>();
        background.color = new Color(.025f, .03f, .04f, .80f);
        background.raycastTarget = false;

        var view = panel.AddComponent<CoopSkillUpgradeNotice>();
        view.group = panel.GetComponent<CanvasGroup>();
        view.group.blocksRaycasts = view.group.interactable = false;
        view.accent = ImageAt("Accent", rect, 0f, 3f, 64f);
        view.icon = ImageAt("SkillIcon", rect, 17f, 44f, 44f);
        view.icon.preserveAspect = true;
        view.author = Label("Actor", rect, 8f, 39f, 25f);
        view.author.textWrappingMode = TextWrappingModes.NoWrap;
        view.message = Label("Message", rect, 40f, 105f, 22f);
        view.message.textWrappingMode = TextWrappingModes.Normal;
        return view;
    }

    static Image ImageAt(string name, RectTransform parent, float left, float width, float height)
    {
        var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        var r = image.rectTransform;
        r.SetParent(parent, false);
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, .5f);
        r.anchoredPosition = new Vector2(left, 0);
        r.sizeDelta = new Vector2(width, height);
        image.raycastTarget = false;
        return image;
    }

    static TMP_Text Label(string name, RectTransform parent, float top, float bottom, float size)
    {
        var label = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TMP_Text>();
        var r = label.rectTransform;
        r.SetParent(parent, false);
        r.anchorMin = Vector2.up;
        r.anchorMax = Vector2.one;
        r.offsetMin = new Vector2(76f, -bottom);
        r.offsetMax = new Vector2(-18f, -top);
        UiMenuFont.Apply(label);
        label.alignment = TextAlignmentOptions.MidlineLeft;
        label.richText = label.parseCtrlCharacters = label.raycastTarget = false;
        label.fontSizeMin = 17f;
        label.fontSizeMax = size;
        label.enableAutoSizing = true;
        label.overflowMode = TextOverflowModes.Ellipsis;
        return label;
    }

    void Next()
    {
        if (pending.Count == 0)
        {
            gameObject.SetActive(false);
            return;
        }
        current = pending.Dequeue();
        elapsed = group.alpha = 0f;
        author.text = current.name;
        author.color = accent.color = current.color;
        icon.sprite = SkillPanelView.Instance ? SkillPanelView.Instance.GetMainSkillIcon(current.skill) : null;
        icon.enabled = icon.sprite != null;
        if (gameObject.activeSelf) RefreshText();
        else gameObject.SetActive(true);
    }

    void OnEnable()
    {
        Localization.LanguageChanged += RefreshText;
        RefreshText();
    }
    void OnDisable() => Localization.LanguageChanged -= RefreshText;

    void RefreshText()
    {
        string skillName = Localization.Get("skills." + SkillCatalog.Keys[current.skill] + ".name");
        message.text = Localization.Format(LocalizationKeys.CoopSkillUpgraded, skillName, current.level);
    }

    void Update()
    {
        if (GamePause.IsPaused || WelcomePopupView.IsWaitingForStart || GameSceneLoader.IsLoading)
        {
            group.alpha = 0f;
            return;
        }
        elapsed += Time.unscaledDeltaTime;
        if (elapsed >= Duration) Next();
        else group.alpha = Mathf.Clamp01(Mathf.Min(elapsed / FadeIn, (Duration - elapsed) / FadeOut));
    }
}
