using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Authored Load Game overlay. Lists save slots; clicking one asks for confirm, Yes loads that save.
/// Layout and art live in MenuScene under Panel_LoadGame (edit in Hierarchy like other menu panels).
/// </summary>
public class LoadGamePanelView : MonoBehaviour
{
    const string MissingConfirmHint =
        "Panel_LoadConfirm not found under Panel_LoadGame. "
        + "Run: TCG Card Chaos → UI → Add Load Game Confirm Dialog";

    [SerializeField] GameObject root;
    [SerializeField] Button cancelButton;
    [SerializeField] ScrollRect scrollRect;
    [SerializeField] LoadGameSlotView[] slots;
    [SerializeField] LoadGameConfirmView confirmView;
    [SerializeField] GameObject emptyHint;

    string _pendingSlotId;
    bool _albumStyled;

    public bool IsOpen => root != null && root.activeSelf;

    void Awake()
    {
        if (cancelButton != null)
        {
            cancelButton.onClick.RemoveListener(Hide);
            cancelButton.onClick.AddListener(Hide);
        }

        EnsureCancelLabel();
        EnsureConfirmView();
        WireConfirmButtons();
        WireSlotClicks();

        if (confirmView != null)
            confirmView.Hide();
    }

    void OnEnable()
    {
        Localization.LanguageChanged += OnLanguageChanged;
    }

    void OnDisable()
    {
        Localization.LanguageChanged -= OnLanguageChanged;
    }

    void OnLanguageChanged()
    {
        if (IsOpen)
            RefreshSlotList();
    }

    void EnsureConfirmView()
    {
        if (confirmView == null)
            confirmView = GetComponentInChildren<LoadGameConfirmView>(true);

        if (confirmView == null)
            Debug.LogWarning("[LoadGamePanelView] " + MissingConfirmHint);
    }

    void EnsureTitle()
    {
        Transform title = transform.Find("Title");
        if (title == null)
            return;

        LocalizedText localized = title.GetComponent<LocalizedText>();
        if (localized == null)
            localized = title.gameObject.AddComponent<LocalizedText>();
        localized.SetKey(LocalizationKeys.LoadGameTitle);
    }

    void EnsureCancelLabel()
    {
        if (cancelButton == null)
            return;

        TMP_Text label = cancelButton.GetComponentInChildren<TMP_Text>(true);
        if (label == null)
        {
            var labelGo = new GameObject("Label", typeof(RectTransform));
            labelGo.transform.SetParent(cancelButton.transform, false);
            RectTransform labelRect = (RectTransform)labelGo.transform;
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(14f, 8f);
            labelRect.offsetMax = new Vector2(-14f, -10f);

            var tmp = labelGo.AddComponent<TextMeshProUGUI>();
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.fontSize = 36f;
            tmp.fontStyle = FontStyles.Normal;
            tmp.color = Color.white;
            tmp.raycastTarget = false;
            UiMenuFont.Apply(tmp);
            label = tmp;
        }

        label.fontStyle = FontStyles.Normal;

        LocalizedText localized = label.GetComponent<LocalizedText>();
        if (localized == null)
            localized = label.gameObject.AddComponent<LocalizedText>();

        if (string.IsNullOrEmpty(localized.Key))
            localized.SetKey(LocalizationKeys.LoadGameCancel);
        else if (string.IsNullOrEmpty(label.text))
            localized.SetKey(localized.Key);
    }

    void WireConfirmButtons()
    {
        if (confirmView == null)
            return;

        if (confirmView.YesButton != null)
        {
            confirmView.YesButton.onClick.RemoveListener(OnConfirmYes);
            confirmView.YesButton.onClick.AddListener(OnConfirmYes);
        }

        if (confirmView.NoButton != null)
        {
            confirmView.NoButton.onClick.RemoveListener(OnConfirmNo);
            confirmView.NoButton.onClick.AddListener(OnConfirmNo);
        }
    }

    void WireSlotClicks()
    {
        if (slots == null)
            return;

        for (int i = 0; i < slots.Length; i++)
        {
            LoadGameSlotView slot = slots[i];
            if (slot == null || slot.SelectButton == null)
                continue;

            LoadGameSlotView captured = slot;
            slot.SelectButton.onClick.RemoveAllListeners();
            slot.SelectButton.onClick.AddListener(() => OnSlotClicked(captured));
        }
    }

    void EnsureSlotsArray()
    {
        slots = SaveSlotListLayout.CollectInOrder(SaveSlotListLayout.FindContent(transform));
        if (slots.Length == 0)
            slots = GetComponentsInChildren<LoadGameSlotView>(true);
    }

    public void Show()
    {
        if (root != null)
            root.SetActive(true);
        else
            gameObject.SetActive(true);

        transform.SetAsLastSibling();
        if (!_albumStyled)
        {
            SaveSlotAlbumLayout.Apply(transform, cancelButton, confirmView);
            _albumStyled = true;
        }
        EnsureCancelLabel();
        EnsureTitle();
        HideConfirm();
        RefreshSlotList();
        RefreshScroll();
    }

    void RefreshScroll()
    {
        if (scrollRect == null)
            scrollRect = GetComponentInChildren<ScrollRect>(true);

        if (scrollRect == null || scrollRect.content == null)
            return;

        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(scrollRect.content);
        scrollRect.verticalNormalizedPosition = 1f;
    }

    public void Hide()
    {
        HideConfirm();
        _pendingSlotId = null;

        if (root != null)
            root.SetActive(false);
        else
            gameObject.SetActive(false);
    }

    void RefreshSlotList()
    {
        List<SaveSlotMetadata> saves = GameSaveStore.GetGroupedLoadSlots();
        if (saves == null)
            saves = new List<SaveSlotMetadata>();

        int saveCount = 0;
        int manualCount = 0;
        for (int i = 0; i < saves.Count; i++)
        {
            if (saves[i] != null && !string.IsNullOrEmpty(saves[i].slotId))
            {
                saveCount++;
                if (saves[i].slotType == SaveSlotType.Manual)
                    manualCount++;
            }
        }

        slots = SaveSlotListLayout.EnsureRows(transform, saveCount);
        if (slots == null || slots.Length == 0)
            EnsureSlotsArray();

        RefreshEmptyHint(saveCount);
        WireSlotClicks();
        if (slots == null || slots.Length == 0)
            return;

        Texture filledThumb = SaveGameArt.FilledSlotThumbnail;
        int viewIndex = 0;
        for (int i = 0; i < saves.Count; i++)
        {
            SaveSlotMetadata save = saves[i];
            if (save == null || string.IsNullOrEmpty(save.slotId))
                continue;
            if (viewIndex >= slots.Length)
                break;

            LoadGameSlotView slot = slots[viewIndex++];
            if (slot == null)
                continue;

            slot.gameObject.SetActive(true);
            slot.Bind(save, filledThumb);
        }

        for (int i = viewIndex; i < slots.Length; i++)
        {
            if (slots[i] == null)
                continue;

            slots[i].ClearBinding();
            slots[i].gameObject.SetActive(false);
        }

        SaveSlotListLayout.ShowLoadGroupHeaders(transform, slots, manualCount, saveCount - manualCount);
    }

    void RefreshEmptyHint(int saveCount)
    {
        EnsureEmptyHint();
        if (emptyHint != null)
            emptyHint.SetActive(saveCount <= 0);
    }

    void EnsureEmptyHint()
    {
        if (emptyHint != null)
            return;

        Transform existing = transform.Find("EmptyHint");
        if (existing != null)
        {
            emptyHint = existing.gameObject;
            return;
        }

        var hintGo = new GameObject("EmptyHint", typeof(RectTransform));
        hintGo.transform.SetParent(transform, false);
        var hintRect = (RectTransform)hintGo.transform;
        hintRect.anchorMin = new Vector2(0.5f, 0.5f);
        hintRect.anchorMax = new Vector2(0.5f, 0.5f);
        hintRect.pivot = new Vector2(0.5f, 0.5f);
        hintRect.anchoredPosition = new Vector2(0f, 20f);
        hintRect.sizeDelta = new Vector2(900f, 80f);

        var tmp = hintGo.AddComponent<TextMeshProUGUI>();
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.fontSize = 36f;
        tmp.color = Color.white;
        tmp.raycastTarget = false;
        UiMenuFont.Apply(tmp);

        var localized = hintGo.AddComponent<LocalizedText>();
        localized.SetKey(LocalizationKeys.LoadGameEmpty);
        emptyHint = hintGo;
    }

    void OnSlotClicked(LoadGameSlotView slot)
    {
        if (slot == null || string.IsNullOrEmpty(slot.BoundSlotId))
            return;

        _pendingSlotId = slot.BoundSlotId;
        if (confirmView != null)
            confirmView.Show();
        else
            Debug.LogWarning("[LoadGamePanelView] " + MissingConfirmHint);
    }

    void OnConfirmYes()
    {
        string slotId = _pendingSlotId;
        HideConfirm();
        _pendingSlotId = null;

        if (string.IsNullOrEmpty(slotId))
            return;

        GameSceneLoader.LoadSaveSlot(slotId);
    }

    void OnConfirmNo()
    {
        HideConfirm();
        _pendingSlotId = null;
    }

    void HideConfirm()
    {
        if (confirmView != null)
            confirmView.Hide();
    }

}
