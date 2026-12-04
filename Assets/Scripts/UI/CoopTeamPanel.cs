using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class CoopTeamPanel : MonoBehaviour
{
    RectTransform panel;
    bool dirty;
    readonly RawImage[] microphones = new RawImage[CoopSession.Capacity];
    public static CoopTeamPanel Create(Transform parent)
    {
        var root = new GameObject("Co-op team", typeof(RectTransform), typeof(Image));
        var rect = (RectTransform)root.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        MenuAlbumArt.Dim(root.GetComponent<Image>());
        return root.AddComponent<CoopTeamPanel>();
    }
    void OnEnable() { dirty = true; CoopSession.Changed += Refresh; Localization.LanguageChanged += Refresh; }
    void OnDisable() { CoopSession.Changed -= Refresh; Localization.LanguageChanged -= Refresh; }
    void Refresh() => dirty = true;
    void Update()
    {
        var room = CoopSession.ShopRoster;
        if (room == null) return;
        var controls = room as ICoopRoomControls;
        if (!dirty)
        {
            if (room is ICoopVoiceSettings voiceSettings)
                for (int i = 0; i < room.Players.Count; i++)
                    if (microphones[i]) microphones[i].enabled = voiceSettings.IsSpeaking(room.Players[i]);
            return;
        }
        dirty = false;
        if (panel) { panel.gameObject.SetActive(false); Destroy(panel.gameObject); }
        bool isHost = controls != null && room.LocalId == controls.HostId;
        var invites = CoopSession.Rooms as ICoopRoomInvites;
        bool showInvites = controls != null && controls.AllowJoin && !string.IsNullOrEmpty(invites?.RoomCode);
        int actionRows = (room is ICoopVoiceSettings ? 1 : 0) + (isHost ? 1 : 0) + (showInvites ? 1 : 0);
        float height = 296 + 74 * room.Players.Count + 66 * actionRows;
        panel = Rect("Team", transform, 0, 0, 1000, height);
        MenuAlbumArt.ApplyCover(panel.gameObject.AddComponent<Image>(), "RoomBrowser", 1.85f);
        FitPanel();
        float top = height * .5f;
        Label(panel, Localization.Get("coop.team"), Color.white, 0, top - 55, 310, 46);
        float y = top - 163;
        for (int i = 0; i < room.Players.Count; i++)
        {
            ulong id = room.Players[i];
            var row = Rect("Member", panel, 0, y, 866, 68);
            var plate = row.gameObject.AddComponent<Image>();
            MenuAlbumArt.Apply(plate, "CharacterPlate", 2.6f);
            plate.raycastTarget = false;
            float nameWidth = id == room.LocalId ? 744 : isHost ? 368 : 572;
            var name = Label(row, CoopSession.SingleLineName(room.Members[i]), CoopPlayerColors.For(id, room.Players),
                -354 + nameWidth * .5f, 0, nameWidth, 32);
            name.alignment = TextAlignmentOptions.MidlineLeft;
            microphones[i] = CoopSpeakingHud.AddMicrophone(row, new Vector2(-384, 0), 29f);
            microphones[i].enabled = room is ICoopVoiceSettings speakers && speakers.IsSpeaking(id);
            if (id != room.LocalId && room is ICoopVoiceSettings voice)
                Button(voice.IsMuted(id) ? "coop.unmute" : "coop.mute", isHost ? 123 : 319, y,
                    184, () => voice.ToggleMute(id), voice.IsMuted(id) ? "Lime" : "Blue");
            if (id != room.LocalId && isHost)
                Button("coop.remove", 319, y, 184, () => controls.RemovePlayer(id));
            y -= 74;
        }
        if (room is ICoopVoiceSettings settings)
        {
            Button(settings.VoiceEnabled ? "coop.voice_on" : "coop.voice_off", 0, y, 720,
                () => settings.SetVoiceEnabled(!settings.VoiceEnabled), settings.VoiceEnabled ? "Lime" : "Blue");
            y -= 66;
        }
        if (isHost)
        {
            Button(controls.AllowJoin ? "coop.close_entries" : "coop.open_entries", 0, y, 570, controls.ToggleJoin);
            y -= 66;
        }
        if (showInvites)
        {
            Button("coop.copy", -183, y, 354, () => GUIUtility.systemCopyBuffer = invites.RoomCode);
            Button(LocalizationKeys.CoopInvite, 183, y, 354, CoopSession.Rooms.Invite);
        }
        Button(LocalizationKeys.CoopBack, 0, -top + 78, 300, () => gameObject.SetActive(false), "Orange");
    }

    void OnRectTransformDimensionsChange()
    {
        if (panel) FitPanel();
    }

    void FitPanel()
    {
        var area = ((RectTransform)transform).rect.size;
        if (area.x > 0 && area.y > 0)
            panel.localScale = Vector3.one * Mathf.Min(1f, area.x / (panel.sizeDelta.x + 40), area.y / (panel.sizeDelta.y + 40));
    }

    static RectTransform Rect(string name, Transform parent, float x, float y, float w, float h)
    {
        var t = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        t.SetParent(parent, false);
        t.sizeDelta = new Vector2(w,h); t.anchoredPosition = new Vector2(x,y);
        return t;
    }

    static TMP_Text Label(Transform parent, string value, Color color, float x, float y, float w, float size)
    {
        var text = Rect("Label", parent, x, y, w, size + 16).gameObject.AddComponent<TextMeshProUGUI>();
        UiMenuFont.ApplyControl(text);
        text.richText = false; text.raycastTarget = false;
        text.fontSizeMax = size; text.fontSizeMin = size * .6f; text.enableAutoSizing = true;
        text.alignment = TextAlignmentOptions.Center; text.overflowMode = TextOverflowModes.Ellipsis;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.color = color; text.text = value;
        return text;
    }

    void Button(string key, float x, float y, float w, Action action, string art = "Blue")
    {
        var rect = Rect(key, panel, x, y, w, 54);
        var image = rect.gameObject.AddComponent<Image>();
        MenuAlbumArt.Apply(image, art, 2.8f);
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(() => { action(); Refresh(); });
        Label(rect, Localization.Get(key), Color.white, 0, 0, w - 16, 28);
    }
}
