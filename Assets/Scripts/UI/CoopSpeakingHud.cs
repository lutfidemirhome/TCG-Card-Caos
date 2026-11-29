using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class CoopSpeakingHud : MonoBehaviour
{
    sealed class Row
    {
        public RectTransform Root;
        public TMP_Text Name, Score;
        public RawImage Mic;
        public string LastName;
        public int LastScore = -1;
    }

    readonly Row[] rows = new Row[CoopSession.Capacity];
    readonly int[] order = new int[CoopSession.Capacity];
    RectTransform board;
    TMP_Text heading, hint;
    bool captionsDirty = true;
    bool hadVoice;
    int lastCount = -1;
    bool expanded = true;
    float nextRefresh;
    static Texture2D microphone;

    public static RawImage AddMicrophone(Transform parent, Vector2 position, float size)
    {
        var image = new GameObject("Microphone", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
        image.rectTransform.SetParent(parent, false);
        image.rectTransform.anchoredPosition = position;
        image.rectTransform.sizeDelta = Vector2.one * size;
        if (!microphone) microphone = Resources.Load<Texture2D>("UI/CoopMic");
        image.texture = microphone;
        image.raycastTarget = false;
        return image;
    }

    void OnEnable() { captionsDirty = true; Localization.LanguageChanged += RefreshCaptions; }
    void OnDisable() => Localization.LanguageChanged -= RefreshCaptions;
    void RefreshCaptions() => captionsDirty = true;

    internal void ToggleExpanded()
    {
        expanded = !expanded;
        nextRefresh = 0;
    }

    void Update()
    {
        if (!GamePause.IsPaused && !WelcomePopupView.IsWaitingForStart && Input.GetKeyDown(KeyCode.L))
            ToggleExpanded();
        if (Time.unscaledTime < nextRefresh) return;
        nextRefresh = Time.unscaledTime + .1f;
        var roster = CoopSession.ShopRoster;
        int count = roster == null ? 0 : Mathf.Min(rows.Length, Mathf.Min(roster.Players.Count, roster.Members.Count));
        if (count == 0 || GamePause.IsPaused || WelcomePopupView.IsWaitingForStart || CoopShopCards.WaitingForShop)
        {
            if (board && board.gameObject.activeSelf) board.gameObject.SetActive(false);
            return;
        }
        if (!board) Build();
        if (!board.gameObject.activeSelf) board.gameObject.SetActive(true);
        var voice = roster as ICoopVoiceSettings;
        bool voiceOn = voice?.VoiceEnabled == true;
        if (captionsDirty || hadVoice != voiceOn)
        {
            heading.text = "[L] " + Localization.Get("coop.placed_cards");
            hint.text = voice == null ? string.Empty : Localization.Get(voiceOn ? "coop.hud_talk" : "coop.hud_muted");
            captionsDirty = false;
            hadVoice = voiceOn;
        }
        var shop = CoopShopCards.Active;
        for (int i = 0; i < count; i++)
        {
            int j = i;
            int score = shop?.CorrectPlacements(roster.Players[i]) ?? 0;
            while (j > 0 && (shop?.CorrectPlacements(roster.Players[order[j - 1]]) ?? 0) < score)
            {
                order[j] = order[j - 1];
                j--;
            }
            order[j] = i;
        }
        int visible = 0;
        for (int i = 0; i < count; i++)
        {
            int index = order[i];
            ulong id = roster.Players[index];
            bool speaking = voiceOn && voice.IsSpeaking(id);
            if (!expanded && !speaking) continue;
            var row = rows[visible++];
            string name = roster.Members[index];
            if (row.LastName != name)
            {
                row.LastName = name;
                row.Name.text = CoopSession.SingleLineName(name);
            }
            row.Name.color = CoopPlayerColors.For(id, roster.Players);
            int score = shop?.CorrectPlacements(id) ?? 0;
            if (row.LastScore != score) { row.Score.SetText("{0}", score); row.LastScore = score; }
            row.Mic.enabled = speaking;
        }
        if (visible != lastCount)
        {
            board.sizeDelta = new Vector2(328, 83 + 33 * visible);
            for (int i = 0; i < rows.Length; i++) rows[i].Root.gameObject.SetActive(i < visible);
            lastCount = visible;
        }
    }

    void Build()
    {
        board = Rect("Co-op standings", transform, Vector2.one, -16, -16, 328, 215);
        board.pivot = Vector2.one;
        var bg = board.gameObject.AddComponent<Image>();
        bg.color = new Color(.055f, .075f, .16f, .86f);
        bg.raycastTarget = false;
        heading = Text("Heading", board, 16, -21, 296, 48, 27);
        for (int i = 0; i < rows.Length; i++)
        {
            var row = rows[i] = new Row();
            row.Root = Rect("Player", board, Vector2.up, 0, -53 - 33 * i, 328, 33);
            row.Root.pivot = new Vector2(0, .5f);
            row.Name = Text("Name", row.Root, 39, -16, 210, 44, 26);
            row.Score = Text("Cards", row.Root, 251, -16, 60, 44, 26);
            row.Score.alignment = TextAlignmentOptions.MidlineRight;
            row.Mic = AddMicrophone(row.Root, new Vector2(-143, 0), 19);
        }
        hint = Text("Voice controls", board, 16, 17, 296, 39, 21);
        hint.rectTransform.anchorMin = hint.rectTransform.anchorMax = Vector2.zero;
        hint.color = new Color(.83f, .88f, 1f);
    }

    static RectTransform Rect(string name, Transform parent, Vector2 anchor, float x, float y, float w, float h)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = anchor;
        rect.sizeDelta = new Vector2(w, h);
        rect.anchoredPosition = new Vector2(x, y);
        return rect;
    }

    static TMP_Text Text(string name, Transform parent, float x, float y, float width, float height, float size)
    {
        var rect = Rect(name, parent, Vector2.up, x, y, width, height);
        rect.pivot = new Vector2(0, .5f);
        var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
        UiMenuFont.ApplyControl(text);
        text.fontSizeMin = size * .72f; text.fontSizeMax = size; text.enableAutoSizing = true;
        text.alignment = TextAlignmentOptions.MidlineLeft;
        text.richText = text.raycastTarget = false;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Ellipsis;
        return text;
    }
}
