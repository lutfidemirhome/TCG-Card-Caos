#if TCG_SILENT_QA && TCG_COOP_SIMULATION && UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.UI;

public partial class CoopShopQaPlayer
{
    IEnumerator BackgroundSteps()
    {
        // MenuScene is active while its startup overlay still intercepts pointer events.
        BeginPhase("waiting for the menu");
        while (!VisibleButtons().Any(button => button.name == "Button_Coop"))
            yield return new WaitForSecondsRealtime(0.1f);
        string[] steps = File.ReadAllLines(ResultPath("steps.txt"));
        for (int i = 0; i < steps.Length; i++)
        {
            string step = steps[i];
            BeginPhase(step);
            // Allow deferred Destroy, layout and button rebuilding after navigation.
            yield return null;
            yield return null;
            Canvas.ForceUpdateCanvases();
            string prefix = (i + 1).ToString("D2");
            if (step == "capture")
            {
                var preview = FindAnyObjectByType<CoopAvatarPreview>();
                while (preview && preview.isActiveAndEnabled && preview.IsAdjustingFrame) yield return null;
                SaveBackgroundFrame(ResultPath(prefix + ".png"));
            }
            else if (step == "buttons")
                File.WriteAllLines(ResultPath(prefix + "-buttons.txt"), VisibleButtons().Select(b => b.name + "\t" + Caption(b)));
            else if (step.StartsWith("click:", StringComparison.Ordinal))
            {
                string selector = step.Substring(6);
                var buttons = VisibleButtons().Where(b => b.name == selector || Caption(b) == selector).ToArray();
                Check(buttons.Length == 1, $"Expected one visible button '{selector}', found {buttons.Length}.");
                ClickButton(buttons[0], Center(buttons[0]));
            }
            else if (step.StartsWith("tap:", StringComparison.Ordinal))
            {
                string[] xy = step.Substring(4).Split(',');
                int x = int.Parse(xy[0]), y = int.Parse(xy[1]);
                Check(x >= 0 && x < Screen.width && y >= 0 && y < Screen.height, "Point is outside the game image.");
                var position = new Vector2(x, Screen.height - 1 - y);
                var pointer = new PointerEventData(EventSystem.current) { position = position };
                var hits = new List<RaycastResult>();
                var button = HitButton(pointer, hits);
                Check(button && button.IsInteractable(), $"No clickable button at {x},{y}.");
                ClickButton(button, position);
            }
            else if (step == "standings")
            {
                var shop = CoopShopCards.Active;
                var roster = CoopSession.ShopRoster;
                Check(shop != null && roster != null && roster.Players.Count == 4, "four shop players");
                while (roster.Players.Sum(id => shop.CorrectPlacements(id)) == 0) yield return null;
                yield return new WaitForSecondsRealtime(.25f);
                var hud = FindAnyObjectByType<CoopSpeakingHud>();
                hud.ToggleExpanded();
                yield return new WaitForSecondsRealtime(.15f);
                Check(!hud.GetComponentsInChildren<TMP_Text>().Any(t => t.name == "Name"), "quiet collapsed standings");
                hud.ToggleExpanded();
                yield return new WaitForSecondsRealtime(.15f);
                var labels = hud.GetComponentsInChildren<TMP_Text>();
                var title = labels.Single(t => t.name == "Heading" && t.transform.parent.name == "Co-op standings");
                title.ForceMeshUpdate();
                Check(!title.isTextTruncated && title.textInfo.characterInfo.Take(title.textInfo.characterCount).Any(c => c.isVisible),
                    "the standings title and L shortcut are visible");
                foreach (var name in roster.Members)
                    Check(labels.Any(label => label.text == name), "visible standings row: " + name);
                var scores = labels.Where(label => label.name == "Cards").Select(label => int.Parse(label.text)).ToArray();
                Check(scores.SequenceEqual(roster.Players.Select(shop.CorrectPlacements).OrderByDescending(n => n)), "ranked live totals");
            }
            else if (step == "pause")
                FindAnyObjectByType<InGamePauseView>(FindObjectsInactive.Include).Show();
            else if (step == "shop")
                yield return Enter("coop");
            else
                throw new ArgumentException("Unknown background step: " + step);
        }
    }

    static string Caption(Button button) => button.GetComponentInChildren<TMP_Text>()?.text ?? "";

    static Vector2 Center(Button button)
    {
        var rect = (RectTransform)button.transform;
        var canvas = button.GetComponentInParent<Canvas>().rootCanvas;
        var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        return RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center));
    }

    static Button HitButton(PointerEventData pointer, List<RaycastResult> hits)
    {
        hits.Clear();
        EventSystem.current.RaycastAll(pointer, hits);
        return hits.Count > 0 ? hits[0].gameObject.GetComponentInParent<Button>() : null;
    }

    static void ClickButton(Button button, Vector2 position)
    {
        var pointer = new PointerEventData(EventSystem.current) { position = position, button = PointerEventData.InputButton.Left };
        ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
    }

    // A modal overlay can cover an active, interactable button underneath.
    static IEnumerable<Button> VisibleButtons()
    {
        var events = EventSystem.current;
        Check(events, "No active UI EventSystem.");
        var hits = new List<RaycastResult>();
        var pointer = new PointerEventData(events);
        foreach (Button button in FindObjectsByType<Button>())
        {
            if (!button.IsInteractable()) continue;
            pointer.position = Center(button);
            if (HitButton(pointer, hits) == button)
                yield return button;
        }
    }

    // A batch player has no desktop backbuffer. Render the camera and overlay UI into a temporary texture.
    static void SaveBackgroundFrame(string path)
    {
        var camera = Camera.main;
        Check(camera, "No active main camera.");
        var previousActive = RenderTexture.active;
        var frame = RenderTexture.GetTemporary(Screen.width, Screen.height, 24, RenderTextureFormat.ARGB32);
        Texture2D pixels = null;
        void DrawOverlay(ScriptableRenderContext context, Camera rendered)
        {
            if (rendered != camera) return;
            var list = context.CreateUIOverlayRendererList(camera, UISubset.UIToolkit_UGUI);
            using var commands = new CommandBuffer();
            commands.SetRenderTarget(frame);
            commands.ClearRenderTarget(RTClearFlags.DepthStencil, Color.clear, 1, 0);
            commands.DrawRendererList(list);
            context.ExecuteCommandBuffer(commands);
            context.Submit();
        }
        try
        {
            Canvas.ForceUpdateCanvases();
            // Batch mode does not run the normal camera loop, including the wardrobe portrait.
            var previews = FindObjectsByType<RawImage>().Select(i => i.texture).OfType<RenderTexture>().ToList();
            foreach (var source in FindObjectsByType<Camera>())
                if (source != camera && source.targetTexture && previews.Contains(source.targetTexture))
                    RenderPipeline.SubmitRenderRequest(source, new RenderPipeline.StandardRequest { destination = source.targetTexture });
            RenderPipelineManager.endCameraRendering += DrawOverlay;
            RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = frame });
            RenderTexture.active = frame;
            pixels = new Texture2D(frame.width, frame.height, TextureFormat.RGB24, false);
            pixels.ReadPixels(new Rect(0, 0, frame.width, frame.height), 0, 0);
            pixels.Apply();
            File.WriteAllBytes(path, pixels.EncodeToPNG());
        }
        finally
        {
            RenderPipelineManager.endCameraRendering -= DrawOverlay;
            RenderTexture.active = previousActive;
            RenderTexture.ReleaseTemporary(frame);
            if (pixels) Destroy(pixels);
        }
    }
}
#endif
